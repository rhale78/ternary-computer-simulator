using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Storage;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>The complete system with the real shell. The image is built once; every test gets a disk of its own.</summary>
internal sealed class ShellSystem
{
    private static readonly Lazy<SystemBuildResult> Image = new(Build);

    /// <summary>The image itself, for tests that start machines in their own way.</summary>
    public static SystemBuildResult Built => Image.Value;

    private ShellSystem(HeadlessSession session, MemoryDisk disk)
    {
        Session = session;
        Disk = disk;
    }

    public HeadlessSession Session { get; }

    public MemoryDisk Disk { get; }

    public string Screen => Session.Screen;

    private static SystemBuildResult Build()
    {
        SystemBuildResult result = SystemBuilder.Build(LibraryHost.OsFolder);
        Assert.True(result.Bootable, result.ErrorText);
        return result;
    }

    /// <summary>Files are given as path and text (C source for an .EXE); an AUTOEXEC.BAT that clears the screen replaces the real one.</summary>
    public static ShellSystem Boot(params (string Path, string Text)[] files)
    {
        return Boot(null, files);
    }

    public static ShellSystem Boot(IHostFiles? host, params (string Path, string Text)[] files)
    {
        return Start(host, null, null, files);
    }

    /// <summary>With changes to the disk, and with something between the machine and the disk that watches it.</summary>
    public static ShellSystem Boot(Action<TfsVolume> prepare, Func<MemoryDisk, ISectorStore>? watch = null)
    {
        return Start(null, null, null, [], prepare, watch);
    }

    /// <summary>A computer without the upper RAM, where memory runs out sooner.</summary>
    public static ShellSystem BootSmall(params (string Path, string Text)[] files)
    {
        return Start(null, null, null, files, upperRam: false);
    }

    public static ShellSystem Boot(IHostFiles? host, Action<TfsVolume> prepare)
    {
        return Start(host, null, null, [], prepare);
    }

    public static ShellSystem BootWithProgram(string path, AssemblyOutput program)
    {
        return Start(null, path, program, []);
    }

    /// <summary>The clock and the frame counter follow the cycles of the machine, as at 5 MHz, and not the real time.</summary>
    public static ShellSystem BootInMachineTime(params (string Path, string Text)[] files)
    {
        return Start(null, null, null, files, time: new MachineTime());
    }

    /// <summary>In machine time as well, and the host shows this time at power-on. <see cref="Host"/> can move it.</summary>
    public static ShellSystem BootAt(DateTime start, params (string Path, string Text)[] files)
    {
        MachineTime time = new MachineTime { Start = new DateTimeOffset(start, TimeSpan.Zero) };
        ShellSystem system = Start(null, null, null, files, time: time);
        system.Host = time;
        return system;
    }

    public MachineTime? Host { get; private set; }

    internal sealed class MachineTime : TimeProvider
    {
        public Computer? Computer { get; set; }

        /// <summary>What the host showed at power-on. Without it, date and time are the real ones.</summary>
        public DateTimeOffset? Start { get; set; }

        public override TimeZoneInfo LocalTimeZone => Start is null ? base.LocalTimeZone : TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow()
        {
            return Start is DateTimeOffset start ? start + TimeSpan.FromSeconds(GetTimestamp() / 5_000_000.0) : base.GetUtcNow();
        }

        public override long TimestampFrequency => 5_000_000;

        public override long GetTimestamp()
        {
            return Computer?.Cpu.Cycles ?? 0;
        }
    }

    private static ShellSystem Start(IHostFiles? host, string? programPath, AssemblyOutput? program, (string Path, string Text)[] files, Action<TfsVolume>? prepare = null, Func<MemoryDisk, ISectorStore>? watch = null,
        MachineTime? time = null, bool upperRam = true, bool largeCache = true)
    {
        SystemBuildResult image = Image.Value;
        MemoryDisk disk = Copy(image.Disk);
        TfsVolume volume = TfsVolume.Open(disk);
        volume.WriteText(@"C:\AUTOEXEC.BAT", "@PATH C:\\BIN\n");
        volume.MakeDirectory(@"C:\T");
        foreach ((string path, string text) in files)
        {
            if (path.EndsWith(".EXE", StringComparison.Ordinal) && text.Contains("main(", StringComparison.Ordinal))
            {
                AssemblyOutput built = ProgramBuilder.Build([new SourceText("test.c", text)], Path.Combine(LibraryHost.OsFolder, "lib"));
                Assert.True(built.Success, string.Join('\n', built.Diagnostics));
                SystemBuilder.InstallProgram(volume, path, built);
                continue;
            }
            volume.WriteText(path, text);
        }
        if (program is not null)
        {
            SystemBuilder.InstallProgram(volume, programPath!, program);
        }
        prepare?.Invoke(volume);
        ShellSystem system = new(new HeadlessSession(image.Rom, watch is null ? disk : watch(disk), host, time, upperRam), disk);
        if (time is not null)
        {
            time.Computer = system.Session.Computer;
        }
        system.Session.Computer.LargeCache = largeCache && upperRam;
        system.Expect(@"C:\>");
        return system;
    }

    /// <summary>With the small or the large caches from the first instruction on.</summary>
    public static ShellSystem BootWithCaches(bool large, params (string Path, string Text)[] files)
    {
        return Start(null, null, null, files, largeCache: large);
    }

    public static ShellSystem BootAsShipped()
    {
        MemoryDisk disk = Copy(Image.Value.Disk);
        ShellSystem system = new(new HeadlessSession(Image.Value.Rom, disk), disk);
        system.Expect(@"C:\>");
        return system;
    }

    private static MemoryDisk Copy(MemoryDisk source)
    {
        MemoryDisk copy = new(source.SectorCount);
        short[] sector = new short[729];
        for (int i = 0; i < source.SectorCount; i++)
        {
            source.ReadSector(i, sector);
            copy.WriteSector(i, sector);
        }
        return copy;
    }

    public void Expect(string text, long maxCycles = 100_000_000)
    {
        if (!Session.RunUntilScreenContains(text, maxCycles))
        {
            Assert.Fail($"No '{text}' on the screen. Log: {Session.Log}\n{Screen}");
        }
    }

    /// <summary>
    /// Clears the screen, runs a command line and returns what it printed, up to the next prompt.
    /// The prompt is a control character away from anything a command prints: "C:\..." and ">" at the start of a line.
    /// </summary>
    public string Run(string command, long maxCycles = 400_000_000)
    {
        Session.Type("cls\n");
        bool Clear() => Lines().Count == 1 && IsPrompt(Lines()[0]);
        Assert.True(Session.RunUntil(_ => Session.KeysWaiting == 0 && Clear(), maxCycles), "The screen was not cleared:\n" + Screen);
        Session.Type(command + "\n");
        bool Finished()
        {
            List<string> lines = Lines();
            return Session.KeysWaiting == 0 && lines.Count > 1 && IsPrompt(lines[^1]);
        }
        Assert.True(Session.RunUntil(_ => Finished(), maxCycles), $"'{command}' did not end:\n{Screen}");
        List<string> all = Lines();
        int first = all.FindIndex(IsPromptWithText);
        return string.Join('\n', all.Skip(first + 1).Take(all.Count - first - 2));
    }

    private static bool IsPrompt(string line)
    {
        return line.Length > 3 && line[1] == ':' && line[2] == '\\' && line[^1] == '>';
    }

    private static bool IsPromptWithText(string line)
    {
        return line.Length > 3 && line[1] == ':' && line[2] == '\\' && line.Contains('>');
    }

    private List<string> Lines()
    {
        List<string> lines = [.. Screen.Split('\n')];
        while (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }
        return lines;
    }

    /// <summary>The disk from outside, after the kernel has written everything back.</summary>
    public TfsVolume CheckedVolume()
    {
        Session.RunFor(20_000_000);
        TfsVolume volume = TfsVolume.Open(Disk);
        Assert.Empty(volume.Check());
        return volume;
    }
}
