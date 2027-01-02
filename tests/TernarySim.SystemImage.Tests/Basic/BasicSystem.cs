using TernarySim.Core;
using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Basic;

/// <summary>The real kernel and shell with BASIC.EXE on the disk, and nothing else in C:\BIN unless a test asks for it.</summary>
internal sealed class BasicSystem
{
    private static readonly string Os = LibraryHost.OsFolder;
    private static readonly string LibFolder = Path.Combine(Os, "lib");

    private static readonly Lazy<(AssemblyOutput Rom, AssemblyOutput Boot, AssemblyOutput Kernel, AssemblyOutput Command, AssemblyOutput Basic)> Base = new(BuildBase);

    private readonly MemoryDisk _disk;

    private BasicSystem(HeadlessSession session, MemoryDisk disk)
    {
        Session = session;
        _disk = disk;
    }

    public HeadlessSession Session { get; }

    public string Screen => Session.Screen;

    public static string TestFolder => Path.Combine(Path.GetDirectoryName(Os)!, "tests", "TernarySim.SystemImage.Tests", "Basic");

    public static string SampleFolder => Path.Combine(Os, "samples");

    private static (AssemblyOutput, AssemblyOutput, AssemblyOutput, AssemblyOutput, AssemblyOutput) BuildBase()
    {
        return (
            Checked(SystemBuilder.BuildRom(Os)),
            Checked(SystemBuilder.BuildBoot(Os)),
            Checked(SystemBuilder.BuildKernel(Os)),
            BuildProgram("command"),
            BuildProgram(Path.Combine("bin", "basic")));
    }

    /// <summary>All sources of a folder below os, as one program.</summary>
    public static AssemblyOutput BuildProgram(string folder)
    {
        string[] files = [.. Directory.GetFiles(Path.Combine(Os, folder)).Where(file => Path.GetExtension(file) is ".c" or ".asm").Order(StringComparer.Ordinal)];
        return Checked(SystemBuilder.BuildProgram(files, LibFolder));
    }

    private static AssemblyOutput Checked(AssemblyOutput output)
    {
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        return output;
    }

    public static BasicSystem Boot(params (string Path, string Text)[] files)
    {
        return Boot(null, files);
    }

    public static BasicSystem Boot(Action<TfsVolume>? prepare, params (string Path, string Text)[] files)
    {
        MemoryDisk disk = new(19683);
        TfsVolume volume = TfsVolume.Format(disk, "BASICTEST");
        SystemBuilder.InstallSystem(volume, Base.Value.Boot, Base.Value.Kernel);
        SystemBuilder.InstallStore(volume, TernarySim.Toolchain.SharedLibraryBuilder.BuildAll(Path.GetDirectoryName(LibFolder)!));
        SystemBuilder.InstallProgram(volume, @"C:\COMMAND.EXE", Base.Value.Command);
        volume.WriteText(@"C:\AUTOEXEC.BAT", "@PATH C:\\BIN\n@CD \\T\n");
        volume.MakeDirectory(@"C:\T");
        volume.MakeDirectory(@"C:\BIN");
        volume.MakeDirectory(@"C:\HELP");
        volume.WriteText(@"C:\HELP\BASIC.TXT", File.ReadAllText(Path.Combine(Os, "disk", "HELP", "BASIC.TXT")).Replace("\r\n", "\n"));
        SystemBuilder.InstallProgram(volume, @"C:\BIN\BASIC.EXE", Base.Value.Basic);
        foreach ((string path, string text) in files)
        {
            volume.WriteText(path, text.Replace("\r\n", "\n"));
        }
        prepare?.Invoke(volume);
        BasicSystem system = new(new HeadlessSession(Base.Value.Rom.Program!.Image, disk), disk);
        system.Expect(@"C:\T>");
        return system;
    }

    /// <summary>Runs until the text is on the screen, or fails with the screen in the message.</summary>
    public BasicSystem Expect(string text, long maxCycles = 100_000_000)
    {
        if (!Session.RunUntilScreenContains(text, maxCycles))
        {
            Assert.Fail($"No '{text}' on the screen. Log: {Session.Log}\n{Screen}");
        }
        return this;
    }

    /// <summary>Types a line and lets the machine work until it waits again.</summary>
    public BasicSystem Type(string text, long rest = 3_000_000)
    {
        Session.Type(text);
        Assert.True(Session.RunUntil(s => s.KeysWaiting == 0, 1_000_000_000), "The keys were not read:\n" + Screen);
        Session.RunFor(rest);
        return this;
    }

    public BasicSystem Press(int code, char character = '\0', bool ctrl = false)
    {
        Session.Press(code, character, ctrl: ctrl);
        Session.RunUntil(s => s.KeysWaiting == 0);
        Session.RunFor(3_000_000);
        return this;
    }

    public BasicSystem CtrlC()
    {
        return Press('C', '\u0003', ctrl: true);
    }

    /// <summary>What the disk holds, after the kernel has written its cache back.</summary>
    public TfsVolume CheckedVolume()
    {
        Session.RunFor(20_000_000);
        TfsVolume volume = TfsVolume.Open(_disk);
        Assert.Empty(volume.Check());
        return volume;
    }

    /// <summary>
    /// Runs many programs one after the other and returns what each printed, errors included. A program NAME reads its
    /// input from NAME.in when that is among them.
    /// </summary>
    public static Dictionary<string, string> RunAll(IReadOnlyList<(string Name, string Text)> programs, long maxCycles = 6_000_000_000, string options = "")
    {
        HashSet<string> inputs = [.. programs.Where(p => p.Name.EndsWith(".in", StringComparison.Ordinal)).Select(p => p.Name[..^3])];
        List<(string, string)> files = [];
        List<string> names = [];
        string batch = "@ECHO OFF\n";
        foreach ((string name, string text) in programs)
        {
            if (name.EndsWith(".in", StringComparison.Ordinal))
            {
                files.Add(($@"C:\T\{name[..^3]}.IN", text));
                continue;
            }
            names.Add(name);
            files.Add(($@"C:\T\{name}.BAS", text));
            batch += $"BASIC {options}{name}.BAS{(inputs.Contains(name) ? $" < {name}.IN" : string.Empty)} > {name}.OUT 2>&1\nECHO exit %ERRORLEVEL% >> {name}.OUT\n";
        }
        files.Add((@"C:\T\ALL.BAT", batch + "ECHO All programs have run.\n"));
        BasicSystem system = Boot([.. files]);
        system.Session.Type("ALL\n");
        system.Expect("All programs have run.\n", maxCycles);
        TfsVolume volume = system.CheckedVolume();
        return names.ToDictionary(name => name, name => volume.ReadText($@"C:\T\{name}.OUT"));
    }
}
