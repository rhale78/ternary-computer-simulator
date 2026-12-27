using System.Security.Cryptography;
using System.Text;
using TernarySim.Core;
using TernarySim.Storage;
using TernarySim.SystemImage;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Server.Machine;

/// <summary>What the machine starts from. Problem is a text for the user when something could not be built.</summary>
public sealed record InstalledSystem(short[] Rom, SymbolFile RomSymbols, SymbolFile KernelSymbols, string DiskPath, bool Rebuilt, string? Problem);

/// <summary>
/// Keeps the ROM and drive C in the data folder up to date with the os folder. A rebuild replaces the files of the
/// system and leaves everything else on the disk alone.
/// </summary>
public sealed class SystemSetup(string osFolder, string dataFolder, Func<string, SystemBuildResult> build)
{
    private readonly string _systemFolder = SystemFolder(dataFolder);
    private readonly string _diskPath = Path.Combine(dataFolder, "disk.tfs");

    /// <summary>Which system is installed, or null when the next start builds it again anyway.</summary>
    public static string? StampOf(string dataFolder)
    {
        string path = StampPath(SystemFolder(dataFolder));
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    /// <summary>
    /// The next start builds the system again, unless this one is installed. For a disk that was replaced by an older one:
    /// its system files are old too, while the ROM and the symbols beside it are not. With the same system there is nothing
    /// to repair, and building again would only undo what the user changed in the system folders.
    /// </summary>
    public static void BuildAgainUnless(string dataFolder, string? stamp)
    {
        if (stamp is null || stamp != StampOf(dataFolder))
        {
            File.Delete(StampPath(SystemFolder(dataFolder)));
            ForgetFiles(dataFolder);
        }
    }

    /// <summary>
    /// For a drive that was replaced by another one: the record of the files tells nothing about it, and an old version of a file must
    /// not pass for one that the user has changed. The next update then replaces every file of the system.
    /// </summary>
    public static void ForgetFiles(string dataFolder)
    {
        File.Delete(RecordPath(SystemFolder(dataFolder)));
    }

    /// <summary>The folder that has the symbols of the system: those of the programs are in a folder of their own in it.</summary>
    public static string SystemFolder(string dataFolder)
    {
        return Path.Combine(dataFolder, "system");
    }

    private bool HasSystem => File.Exists(Path.Combine(_systemFolder, "rom.bin")) && File.Exists(_diskPath);

    /// <returns>Null when nothing was ever built and the build fails now.</returns>
    public InstalledSystem? Prepare(out string? problem)
    {
        Directory.CreateDirectory(_systemFolder);
        problem = null;
        string stamp = ComputeStamp();
        string stampPath = StampPath(_systemFolder);
        bool present = HasSystem;
        if (present && File.Exists(stampPath) && File.ReadAllText(stampPath) == stamp)
        {
            return Load(false, null);
        }
        SystemBuildResult result = build(osFolder);
        string errors = string.Join('\n', result.Diagnostics.Where((Diagnostic d) => d.IsError).Take(10).Select((Diagnostic d) => d.ToString()));
        if (!result.Success && !result.Bootable)
        {
            problem = "The system in the os folder could not be built:\n" + errors;
            return present ? Load(false, problem + "\nThe last good one is used.") : null;
        }
        // Before the disk: names that nobody asks for do no harm, missing ones do.
        SymbolFolder.Write(_systemFolder, result.Programs);
        string? damage = null;
        if (File.Exists(_diskPath))
        {
            try
            {
                damage = Update(result);
            }
            catch (TfsException e) when (present && IsNoDamage(e))
            {
                // Without a stamp the next start tries again.
                problem = $"The new system files could not be put on drive C. {e.Message} Drive C is unchanged, and the system from before is used. Solve that, then start TernarySim again.";
                return Load(false, problem);
            }
        }
        else
        {
            DiskFile.Create(_diskPath, result.Disk);
            SystemUpdate.RecordOf(result.Disk).Save(RecordPath(_systemFolder));
        }
        TryteFile.Write(Path.Combine(_systemFolder, "rom.bin"), result.Rom);
        File.WriteAllText(Path.Combine(_systemFolder, "rom.sym"), result.RomSymbols.ToText());
        File.WriteAllText(Path.Combine(_systemFolder, "kernel.sym"), result.KernelSymbols.ToText());
        problem = result.Success ? damage : string.Join('\n', new[] { damage, "Some programs could not be built:\n" + errors }.Where((string? p) => p is not null));
        if (result.Success)
        {
            File.WriteAllText(stampPath, stamp);
        }
        return Load(true, problem);
    }

    private static string RecordPath(string systemFolder)
    {
        return Path.Combine(systemFolder, "files.txt");
    }

    private static string StampPath(string systemFolder)
    {
        return Path.Combine(systemFolder, "stamp.txt");
    }

    private InstalledSystem Load(bool rebuilt, string? problem)
    {
        return new InstalledSystem(
            TryteFile.Read(Path.Combine(_systemFolder, "rom.bin")),
            SymbolFile.Parse(File.ReadAllText(Path.Combine(_systemFolder, "rom.sym"))),
            SymbolFile.Parse(File.ReadAllText(Path.Combine(_systemFolder, "kernel.sym"))),
            _diskPath,
            rebuilt,
            problem);
    }

    /// <summary>Whether a disk is sound, but has no room for a file or has something else in its place.</summary>
    private static bool IsNoDamage(TfsException error)
    {
        return error.Code is TfsException.DiskFull or TfsException.Denied or TfsException.AlreadyExists or TfsException.IsADirectory or TfsException.NotADirectory;
    }

    /// <summary>Works on a copy in memory, so a disk that cannot take the new system stays as it is.</summary>
    /// <returns>What the user must know: files were left as they are, or the disk was damaged and had to be replaced. Null when there is nothing to say.</returns>
    private string? Update(SystemBuildResult result)
    {
        MemoryDisk disk;
        IReadOnlyList<string> kept;
        string recordPath = RecordPath(_systemFolder);
        SystemRecord? before = SystemRecord.Load(recordPath);
        SystemRecord record = SystemUpdate.RecordOf(result.Disk);
        try
        {
            disk = MemoryDisk.Load(_diskPath);
            kept = SystemUpdate.Run(result.Disk, disk, before, result.Success);
        }
        catch (Exception e) when (e is InvalidDataException || (e is TfsException error && !(HasSystem && IsNoDamage(error))))
        {
            // Never throw a user's disk away: keep it under another name and start with a fresh one.
            string aside = _diskPath + $".damaged-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Move(_diskPath, aside);
            DiskFile.Create(_diskPath, result.Disk);
            record.Save(recordPath);
            return $"Drive C was damaged ({e.Message}) and has been replaced by a new one without your files. The old one is kept as {aside}.";
        }
        if (before is not null)
        {
            // If the computer goes off between the two files, the record still knows the old and the new content.
            SystemRecord both = SystemUpdate.RecordOf(result.Disk);
            both.AddAll(before, onlyMissing: false);
            both.Save(recordPath);
            if (!result.Success)
            {
                record.AddAll(before, onlyMissing: true);
            }
        }
        DiskFile.Create(_diskPath, disk);
        record.Save(recordPath);
        const int MostNames = 5;
        return kept.Count == 0
            ? null
            : "The system on drive C is new. These files of it were changed by you, or were yours before, so they stay as they are: "
                + string.Join(", ", kept.Take(MostNames)) + (kept.Count > MostNames ? $" and {kept.Count - MostNames} more." : ".");
    }

    /// <summary>
    /// For a drive from a backup: the ROM and the symbols beside it belong to the present system, so a backup of another
    /// one gets the files of the present one. With the same kernel there is nothing to do.
    /// </summary>
    internal static void Modernise(ISectorStore present, ISectorStore backup)
    {
        if (!SystemUpdate.HaveSameKernel(present, backup))
        {
            SystemUpdate.Run(present, backup, null, true);
        }
    }

    /// <summary>Covers every file under os and the exact build of the tools that turn it into a system.</summary>
    private string ComputeStamp()
    {
        StringBuilder text = new StringBuilder();
        foreach (Type tool in (Type[])[typeof(SystemBuilder), typeof(SourceText), typeof(TfsVolume), typeof(T3), typeof(Isa.InstructionSet)])
        {
            text.AppendLine(tool.Module.ModuleVersionId.ToString());
        }
        if (Directory.Exists(osFolder))
        {
            foreach (string file in Directory.GetFiles(osFolder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                FileInfo info = new FileInfo(file);
                text.AppendLine($"{Path.GetRelativePath(osFolder, file)} {info.Length} {info.LastWriteTimeUtc.Ticks}");
            }
        }
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
