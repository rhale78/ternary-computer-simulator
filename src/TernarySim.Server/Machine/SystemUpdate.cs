using System.Globalization;
using TernarySim.Core;
using TernarySim.Storage;
using TernarySim.SystemImage;

namespace TernarySim.Server.Machine;

/// <summary>
/// Brings a disk to a new system. Files of the system are replaced, and those that no longer belong to it are deleted. A file of the user,
/// and one of the system that the user has changed, stays as it is. Without a record of the files (written since 2026-12-26) a change cannot
/// be seen: then every file of the system is replaced, as it always was, and only a few old ones are deleted, which are known by name.
/// </summary>
internal sealed class SystemUpdate
{
    /// <summary>Folders that belong to the system. Files with other names in them are the user's and stay.</summary>
    private static readonly string[] SystemFolders = [Store, @"C:\LIB", @"C:\BIN", @"C:\SAMPLES", @"C:\HELP", @"C:\BOOT"];

    /// <summary>The shared libraries. An old version is never deleted: programs of the user may have been built with it.</summary>
    private const string Store = @"C:\STORE";

    private const int FirstKernelSector = 55;
    private const int KernelSectors = 243;
    private const int SectorSize = 729;
    private const int LabelOffset = 31;
    private const int LabelLength = 16;

    /// <summary>Every text that QB had for its help. The program is called TB since 2026-12-26.</summary>
    private static readonly string[] QbHelp =
    [
        "742ed739df6eadb7829bbf3dd553a1ec", "f37f36cfe25e8730cc29bdf0cb07fd83", "171221e5a5d13498eb46fc6b892fc3bc", "a1df45ec0734044a34d91a5e72035314",
        "6bcd5ceb7326e26b5c1ee8c36c7fec38", "34e94a3d3d580de9daa704eb08889e00", "b875ca7c28e6ab4c1503630e0c2adcee",
    ];

    private readonly ISectorStore _system;
    private readonly ISectorStore _disk;
    private readonly TfsVolume _source;
    private readonly TfsVolume _target;
    private readonly SystemRecord? _record;
    private readonly List<string> _delete = new List<string>();
    private readonly List<(string Path, short[] Content, DateTime Stamp)> _write = new List<(string, short[], DateTime)>();
    private readonly List<string> _kept = new List<string>();

    /// <param name="system">The new system.</param>
    /// <param name="disk">The user's disk, or better a copy of it.</param>
    /// <param name="record">What the setups before have put on it, or null.</param>
    private SystemUpdate(ISectorStore system, ISectorStore disk, SystemRecord? record)
    {
        _system = system;
        _disk = disk;
        _source = TfsVolume.Open(system);
        _target = TfsVolume.Open(disk);
        _record = record is not null && record.HasKernel(Kernel(disk)) ? record : null;
    }

    /// <param name="system">The new system.</param>
    /// <param name="disk">The user's disk. When this fails it may be half changed, so it has to be a copy.</param>
    /// <param name="record">What the setups before have put on it, or null.</param>
    /// <param name="complete">False: some programs are missing in the new system because of a mistake in them, so nothing is deleted.</param>
    /// <returns>Files of the system that the user has changed, or that have the name of a file of the user.</returns>
    /// <exception cref="TfsException">There is no room, or something is in the way.</exception>
    public static IReadOnlyList<string> Run(ISectorStore system, ISectorStore disk, SystemRecord? record, bool complete)
    {
        SystemUpdate update = new SystemUpdate(system, disk, record);
        if (complete)
        {
            update.FindOld();
        }
        foreach (string folder in SystemFolders)
        {
            update.Look(folder, true);
        }
        update.Look(@"C:\", false);
        update.CheckRoom();
        update.Carry();
        return update._kept;
    }

    public static SystemRecord RecordOf(ISectorStore system)
    {
        SystemRecord record = new SystemRecord();
        record.AddKernel(Kernel(system));
        TfsVolume volume = TfsVolume.Open(system);
        foreach (string folder in SystemFolders)
        {
            AddFiles(volume, folder, true, record);
        }
        AddFiles(volume, @"C:\", false, record);
        return record;
    }

    public static bool HaveSameKernel(ISectorStore one, ISectorStore other)
    {
        return Kernel(one).AsSpan().SequenceEqual(Kernel(other));
    }

    private static void AddFiles(TfsVolume volume, string folder, bool system, SystemRecord record)
    {
        if (!volume.Exists(folder))
        {
            return;
        }
        foreach (TfsEntry entry in volume.List(folder))
        {
            string path = Join(folder, entry.Name);
            if (entry.IsDirectory && system)
            {
                AddFiles(volume, path, true, record);
            }
            else if (!entry.IsDirectory && (system || IsCommand(path)))
            {
                record.Add(path, volume.ReadFile(path));
            }
        }
    }

    private static string Join(string folder, string name)
    {
        return folder.TrimEnd('\\') + "\\" + name;
    }

    /// <summary>In the root only COMMAND is ours. The other files there are only given to a disk that does not have them.</summary>
    private static bool IsCommand(string path)
    {
        return path.StartsWith(@"C:\COMMAND.", StringComparison.OrdinalIgnoreCase);
    }

    private static short[] Kernel(ISectorStore store)
    {
        short[] kernel = new short[KernelSectors * SectorSize];
        for (int i = 0; i < KernelSectors; i++)
        {
            store.ReadSector(FirstKernelSector + i, kernel.AsSpan(i * SectorSize, SectorSize));
        }
        return kernel;
    }

    /// <summary>Finds the files that a setup before has put there and that the new system does not have.</summary>
    private void FindOld()
    {
        if (_record is not null)
        {
            foreach (string path in _record.Paths)
            {
                if (!path.StartsWith(Store + "\\", StringComparison.OrdinalIgnoreCase) && !_source.Exists(path) && FileAt(path) is { IsReadOnly: false } && _record.IsOurs(path, _target.ReadFile(path)))
                {
                    _delete.Add(path);
                }
            }
            return;
        }
        // The names of a program lay beside it until 2026-12-26. Now they would be those of another version.
        if (_source.Exists(@"C:\BIN"))
        {
            foreach (TfsEntry entry in _source.List(@"C:\BIN").Where((TfsEntry e) => e.Name.EndsWith(".EXE", StringComparison.OrdinalIgnoreCase)))
            {
                FindOldNames(entry.Name[..^4]);
            }
        }
        const string Qb = @"C:\BIN\QB.EXE";
        if (!_source.Exists(Qb) && FindOldNames("QB") is DateTime stamp && FileAt(Qb) is { IsReadOnly: false } qb && Math.Abs((qb.Stamp - stamp).TotalSeconds) <= 5)
        {
            // Both were written at the same moment, so this is not another program that took the place of ours.
            _delete.Add(Qb);
        }
        foreach (string path in (string[])[@"C:\HELP\QB.TXT", @"C:\HELP\QB.HLP"])
        {
            if (!_source.Exists(path) && FileAt(path) is { IsReadOnly: false } && QbHelp.Contains(SymbolFolder.MarkOf(_target.ReadFile(path))))
            {
                _delete.Add(path);
            }
        }
    }

    /// <returns>When the old symbols of this program were written, or null when there are none or they are the user's.</returns>
    private DateTime? FindOldNames(string program)
    {
        string path = $@"C:\BIN\{program}.SYM";
        if (_source.Exists(path) || FileAt(path) is not { IsReadOnly: false } old
            || !SourcesOf(path).Any((string source) => source.StartsWith($"bin/{program}/", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }
        _delete.Add(path);
        return old.Stamp;
    }

    /// <summary>The names of the sources in a symbol file, with slashes. The first ones can be parts of the C library.</summary>
    private string[] SourcesOf(string path)
    {
        return _target.ReadText(path).Split('\n')
            .Where((string line) => line.StartsWith("F ", StringComparison.Ordinal))
            .Select((string line) => line.TrimEnd('\r').Split(' ', 3))
            .Where((string[] parts) => parts.Length == 3)
            .Select((string[] parts) => parts[2].Replace('\\', '/'))
            .ToArray();
    }

    /// <summary>The user's file of this name, or null when there is none or it is a folder.</summary>
    private TfsEntry? FileAt(string path)
    {
        if (!_target.Exists(path))
        {
            return null;
        }
        int name = path.LastIndexOf('\\') + 1;
        TfsEntry entry = _target.List(path[..name]).First((TfsEntry e) => e.Name.Equals(path[name..], StringComparison.OrdinalIgnoreCase));
        return entry.IsDirectory ? null : entry;
    }

    /// <param name="folder">Folder of the new system.</param>
    /// <param name="system">True: replace files and go into subfolders. False: the root.</param>
    private void Look(string folder, bool system)
    {
        if (!_source.Exists(folder))
        {
            return;
        }
        foreach (TfsEntry entry in _source.List(folder))
        {
            string path = Join(folder, entry.Name);
            if (entry.IsDirectory)
            {
                if (system || !SystemFolders.Contains(path, StringComparer.OrdinalIgnoreCase))
                {
                    Look(path, system);
                }
                continue;
            }
            if (!_target.Exists(path))
            {
                _write.Add((path, _source.ReadFile(path), entry.Stamp));
                continue;
            }
            if (!system && !IsCommand(path))
            {
                continue;
            }
            short[] content = _source.ReadFile(path);
            short[] present = _target.ReadFile(path);
            if (present.AsSpan().SequenceEqual(content))
            {
                continue;
            }
            if (IsOfUser(path, present))
            {
                _kept.Add(path);
            }
            else
            {
                _write.Add((path, content, entry.Stamp));
            }
        }
    }

    private bool IsOfUser(string path, short[] present)
    {
        if (path.StartsWith(Store + "\\", StringComparison.OrdinalIgnoreCase))
        {
            // The checksum is the name of the file, so another content is damage.
            return false;
        }
        if (_record is not null)
        {
            return !_record.IsOurs(path, present);
        }
        // Symbols that name only other sources came from CC or ASM, and with them the program.
        string symbols = Path.ChangeExtension(path, ".SYM");
        string program = Path.GetFileNameWithoutExtension(path.Replace('\\', '/'));
        return path.StartsWith(@"C:\BIN\", StringComparison.OrdinalIgnoreCase) && path.EndsWith(".EXE", StringComparison.OrdinalIgnoreCase)
            && FileAt(symbols) is not null && SourcesOf(symbols) is { Length: > 0 } sources
            && !sources.Any((string source) => source.Contains($"bin/{program}/", StringComparison.OrdinalIgnoreCase));
    }

    private static int SectorsOf(int size)
    {
        return (size + SectorSize - 1) / SectorSize;
    }

    /// <exception cref="TfsException">There is not enough room.</exception>
    private void CheckRoom()
    {
        int needed = -_delete.Sum((string path) => SectorsOf(_target.SizeOf(path)));
        foreach ((string path, short[] content, DateTime _) in _write)
        {
            needed += SectorsOf(content.Length) - (_target.Exists(path) ? SectorsOf(_target.SizeOf(path)) : 0);
        }
        int missing = needed - _target.FreeSectors;
        // A damaged disk can look full. Writing to it then tells what is wrong.
        if (missing > 0 && _target.Check().Count == 0)
        {
            int trytes = ((missing * SectorSize) + 999) / 1000 * 1000;
            throw new TfsException(TfsException.DiskFull, string.Create(CultureInfo.InvariantCulture, $"The disk is full: {trytes:N0} trytes more must be free on it."));
        }
    }

    private void Carry()
    {
        CopyBootSectors();
        foreach (string path in _delete)
        {
            _target.Delete(path);
        }
        foreach (string folder in SystemFolders.Where((string f) => _source.Exists(f) && !_target.Exists(f)))
        {
            _target.MakeDirectory(folder);
        }
        foreach ((string path, short[] content, DateTime stamp) in _write)
        {
            _target.WriteFile(path, content, stamp, overOld: true);     // the disk is a copy
        }
    }

    private void CopyBootSectors()
    {
        short[] label = new short[SectorSize];
        _disk.ReadSector(0, label);
        short[] sector = new short[SectorSize];
        _system.ReadSector(0, sector);
        label.AsSpan(LabelOffset, LabelLength).CopyTo(sector.AsSpan(LabelOffset));
        TfsVolume.KeepSettings(label, sector);
        _disk.WriteSector(0, sector);
        for (int i = FirstKernelSector; i < FirstKernelSector + KernelSectors; i++)
        {
            _system.ReadSector(i, sector);
            _disk.WriteSector(i, sector);
        }
    }
}
