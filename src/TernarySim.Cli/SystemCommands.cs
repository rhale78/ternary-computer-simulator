using System.Diagnostics;
using System.Globalization;
using TernarySim.Core;
using TernarySim.Storage;
using TernarySim.SystemImage;

namespace TernarySim.Cli;

/// <summary>The commands around the whole machine: build and run.</summary>
internal static class SystemCommands
{
    public const string DiskName = "disk.tfs";
    public const string RomName = "rom.trytes";

    public const string BuildUsage =
        """
        tern build [os folder] [-o folder]

          Writes disk.tfs, rom.trytes, kernel.sym, rom.sym and the folder symbols with the names
          of the programs in \BIN and of COMMAND. Default folder: artifacts/system
        """;

    public const string RunUsage =
        BareCommand.Usage + "\n\n" +
        """
        tern run [disk.tfs] [--type text]... [--until text] [--seconds n] [--share folder] [--write] [--rom file]
                     [--small-cache] [--large-guard]

          Starts the machine, types, waits, and prints the text screen.
          --type     a line to type at the prompt, Enter included; may be repeated
          --until    stop once this text is on the screen, also if it already was; exit code 1 when it never is
          --seconds  give up after this much time on the machine's 5 MHz clock, default 20
          --share    a folder on this computer to use as drive H:
          --write    keep changes to the disk image; otherwise the machine works on a copy
          --rom      the ROM; default rom.trytes beside the image, or built from the os folder
          --small-cache  caches of 729 trytes each, for the RAM only, instead of 2,187
          --large-guard  the page guard with 81 entries instead of 27
          Without an image the system is built in memory first.
        """;

    private const long CyclesPerSecond = 5_000_000;

    public static int Build(IReadOnlyList<string> arguments, TextWriter output, TextWriter errors)
    {
        CommandArguments parsed = CommandArguments.Parse(arguments, [], ["-o"]).Expect(0, 1);
        string source = SourceFolders.FindOs(parsed.At(0));
        string target = parsed.Value("-o") ?? Path.Combine(Path.GetDirectoryName(source)!, "artifacts", "system");
        SystemBuildResult? system = BuildSystem(source, errors);
        if (system is null)
        {
            return 1;
        }
        Directory.CreateDirectory(target);
        TryteFile.Write(Path.Combine(target, RomName), system.Rom);
        DiskFile.Create(Path.Combine(target, DiskName), system.Disk);
        File.WriteAllText(Path.Combine(target, "kernel.sym"), system.KernelSymbols.ToText());
        File.WriteAllText(Path.Combine(target, "rom.sym"), system.RomSymbols.ToText());
        SymbolFolder.Write(target, system.Programs);
        output.WriteLine($"{target}: ROM {system.Rom.Length} trytes, {TfsVolume.Open(system.Disk).FreeSectors} sectors free on the disk");
        return system.Success ? 0 : 1;
    }

    public static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter errors)
    {
        if (arguments.Contains("--bare"))
        {
            return BareCommand.Run(arguments, output, errors);
        }
        CommandArguments parsed = CommandArguments.Parse(arguments, ["--write", "--small-cache", "--large-guard"], ["--type", "--until", "--seconds", "--share", "--rom"]).Expect(0, 1);
        double seconds = 20;
        if (parsed.Value("--seconds") is string text
            && (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) || seconds is not (> 0 and < 1e9)))
        {
            throw new UsageException($"--seconds needs a positive number, not '{text}'.");
        }
        string? image = parsed.At(0);
        if (image is null && parsed.Has("--write"))
        {
            throw new UsageException("--write needs a disk image.");
        }

        string? romFile = parsed.Value("--rom");
        if (romFile is null && image is not null)
        {
            string beside = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(image))!, RomName);
            romFile = File.Exists(beside) ? beside : null;
        }
        SystemBuildResult? system = null;
        if (image is null || romFile is null)
        {
            system = BuildSystem(SourceFolders.FindOs(null), errors);
            if (system is null)
            {
                return 1;
            }
        }
        short[] rom = romFile is null ? system!.Rom : TryteFile.Read(romFile);
        using DiskFile? file = image is not null && parsed.Has("--write") ? new DiskFile(image) : null;
        ISectorStore disk = file ?? (ISectorStore)(image is null ? system!.Disk : MemoryDisk.Load(image));
        using HostFolder? share = parsed.Value("--share") is string folder ? new HostFolder(folder) : null;

        HeadlessSession session = new(rom, disk, share);
        session.Computer.LargeCache = !parsed.Has("--small-cache");
        session.Computer.LargeGuard = parsed.Has("--large-guard");
        long end = (long)(seconds * CyclesPerSecond);
        long Left()
        {
            return Math.Max(0, end - session.Computer.Cpu.Cycles);
        }

        Stopwatch watch = Stopwatch.StartNew();
        bool good = true;
        IReadOnlyList<string> lines = parsed.Values("--type");
        if (lines.Count > 0)
        {
            good = session.RunUntilScreenContains(">", Left());
            if (!good)
            {
                errors.WriteLine("tern: the prompt did not appear.");
            }
            foreach (string line in good ? lines : [])
            {
                session.Type(line + "\n");
            }
        }
        string? until = parsed.Value("--until");
        if (good && until is not null)
        {
            good = session.RunUntilScreenContains(until, Left());
            if (!good)
            {
                errors.WriteLine($"tern: '{until}' did not appear.");
            }
        }
        else if (good)
        {
            session.RunUntil(_ => false, Left());
        }
        if (file is not null)
        {
            // TernDOS writes its disk cache back a moment after the last change.
            session.RunUntil(_ => false, 3 * CyclesPerSecond);
        }
        output.WriteLine(string.Join(Environment.NewLine, session.Screen.Split('\n').Select(row => row.TrimEnd())).TrimEnd());
        CpuState cpu = session.Computer.Cpu;
        errors.WriteLine($"[{cpu.Instructions:N0} instructions, {cpu.Cycles:N0} cycles, {watch.Elapsed.TotalSeconds:F2} s]");
        return good ? 0 : 1;
    }

    private static SystemBuildResult? BuildSystem(string osFolder, TextWriter errors)
    {
        SystemBuildResult result = SystemBuilder.Build(osFolder);
        SourceFolders.Print(result.Diagnostics, errors);
        foreach (string program in result.FailedPrograms)
        {
            errors.WriteLine($"tern: {program} is missing from the disk because it did not compile.");
        }
        return result.Success || result.Bootable ? result : null;
    }
}
