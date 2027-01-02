using TernarySim.Core;
using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Edit;

/// <summary>
/// The real kernel and shell with EDIT on the disk and nothing else in C:\BIN, so that a broken neighbour cannot
/// stop these tests. Every test gets a disk of its own.
/// </summary>
internal sealed class EditSystem
{
    private static readonly string EditFolder = Path.Combine(LibraryHost.OsFolder, "bin", "edit");
    private static readonly string LibFolder = Path.Combine(LibraryHost.OsFolder, "lib");

    private static readonly Lazy<(AssemblyOutput Rom, AssemblyOutput Boot, AssemblyOutput Kernel, AssemblyOutput Command)> Base = new(BuildBase);
    private static readonly Lazy<AssemblyOutput> Editor = new(() => Checked(SystemBuilder.BuildProgram(EditSources(), LibFolder)));

    private EditSystem(HeadlessSession session, MemoryDisk disk)
    {
        Session = session;
        Disk = disk;
    }

    public HeadlessSession Session { get; }

    public MemoryDisk Disk { get; }

    public string Screen => Session.Screen;

    public string[] Rows => Screen.Split('\n');

    public static AssemblyOutput EditorProgram => Editor.Value;

    public static string[] EditSources()
    {
        return [.. Directory.GetFiles(EditFolder, "*.c").Order(StringComparer.Ordinal)];
    }

    private static (AssemblyOutput, AssemblyOutput, AssemblyOutput, AssemblyOutput) BuildBase()
    {
        string os = LibraryHost.OsFolder;
        return (
            Checked(SystemBuilder.BuildRom(os)),
            Checked(SystemBuilder.BuildBoot(os)),
            Checked(SystemBuilder.BuildKernel(os)),
            Checked(SystemBuilder.BuildProgram([.. Directory.GetFiles(Path.Combine(os, "command"), "*.c").Order(StringComparer.Ordinal)], LibFolder)));
    }

    private static AssemblyOutput Checked(AssemblyOutput output)
    {
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        return output;
    }

    /// <summary>A test program, linked with some of the editor's own files.</summary>
    public static AssemblyOutput BuildWith(string source, params string[] editorFiles)
    {
        List<SourceText> sources = [new SourceText(Path.Combine(EditFolder, "unit_test.c"), source)];
        foreach (string file in editorFiles)
        {
            string path = Path.Combine(EditFolder, file);
            sources.Add(new SourceText(path, File.ReadAllText(path)));
        }
        return Checked(ProgramBuilder.Build(sources, LibFolder));
    }

    public static EditSystem Boot(Action<TfsVolume>? prepare = null, IHostFiles? host = null, Func<MemoryDisk, ISectorStore>? watch = null)
    {
        MemoryDisk disk = new(19683);
        TfsVolume volume = TfsVolume.Format(disk, "EDITTEST");
        SystemBuilder.InstallSystem(volume, Base.Value.Boot, Base.Value.Kernel);
        SystemBuilder.InstallStore(volume, TernarySim.Toolchain.SharedLibraryBuilder.BuildAll(Path.GetDirectoryName(LibFolder)!));
        SystemBuilder.InstallProgram(volume, @"C:\COMMAND.EXE", Base.Value.Command);
        volume.WriteText(@"C:\AUTOEXEC.BAT", "@PATH C:\\BIN\n");
        volume.MakeDirectory(@"C:\T");
        volume.MakeDirectory(@"C:\BIN");
        prepare?.Invoke(volume);
        EditSystem system = new(new HeadlessSession(Base.Value.Rom.Program!.Image, watch is null ? disk : watch(disk), host), disk);
        system.Expect(@"C:\>");
        return system;
    }

    /// <summary>Boots and starts EDIT with these arguments; the files are written first.</summary>
    public static EditSystem Start(string arguments, params (string Path, string Text)[] files)
    {
        return Start(arguments, null, files);
    }

    public static EditSystem Start(string arguments, Action<TfsVolume>? prepare, params (string Path, string Text)[] files)
    {
        return Start(arguments, prepare, null, files);
    }

    public static EditSystem Start(string arguments, Action<TfsVolume>? prepare, Func<MemoryDisk, ISectorStore>? watch, params (string Path, string Text)[] files)
    {
        EditSystem system = Boot(volume =>
        {
            SystemBuilder.InstallProgram(volume, @"C:\BIN\EDIT.EXE", Editor.Value);
            string help = Path.Combine(LibraryHost.OsFolder, "disk", "HELP", "EDIT.HLP");
            if (File.Exists(help))
            {
                volume.WriteText(@"C:\HELP\EDIT.HLP", File.ReadAllText(help).Replace("\r\n", "\n"));
            }
            foreach ((string path, string text) in files)
            {
                volume.WriteFile(path, Raw(text));
            }
            prepare?.Invoke(volume);
        }, null, watch);
        system.Session.Type($"EDIT {arguments}\n");
        system.Expect("Help");
        system.Settle();
        return system;
    }

    /// <summary>One tryte for each character. WriteText of the volume would take the CR out of CR LF.</summary>
    private static short[] Raw(string text)
    {
        return [.. text.Select(c => (short)c)];
    }

    public void Expect(string text, long maxCycles = 200_000_000)
    {
        if (!Session.RunUntilScreenContains(text, maxCycles))
        {
            Assert.Fail($"No '{text}' on the screen. Log: {Session.Log}\n{Screen}");
        }
    }

    /// <summary>Runs until all keys are used and the machine has been idle for a moment.</summary>
    public void Settle(long maxCycles = 400_000_000)
    {
        Assert.True(Session.RunUntil(s => s.KeysWaiting == 0, maxCycles), "The keys were not read:\n" + Screen);
        Session.RunFor(1_000_000);
    }

    public EditSystem Type(string text)
    {
        Session.Type(text);
        Settle();
        return this;
    }

    public EditSystem Press(int code, char character = '\0', bool shift = false, bool ctrl = false, bool alt = false)
    {
        Session.Press(code, character, shift, ctrl, alt);
        Settle();
        return this;
    }

    public TfsVolume CheckedVolume()
    {
        Session.RunFor(20_000_000);
        TfsVolume volume = TfsVolume.Open(Disk);
        Assert.Empty(volume.Check());
        return volume;
    }

    /// <summary>Runs a program from C:\T and returns what it printed, up to the next prompt.</summary>
    public static string RunUnit(AssemblyOutput program, long maxCycles = 2_000_000_000)
    {
        EditSystem system = Boot(volume => SystemBuilder.InstallProgram(volume, @"C:\T\UNIT.EXE", program));
        system.Session.Type("C:\\T\\UNIT > C:\\T\\OUT.TXT\n");
        system.Session.Type("ECHO finished\n");
        bool ended = system.Session.RunUntil(s => s.KeysWaiting == 0 && s.Screen.Contains("\nfinished"), maxCycles);
        Assert.True(ended, system.Session.Log + system.Screen);
        return system.CheckedVolume().ReadText(@"C:\T\OUT.TXT");
    }
}
