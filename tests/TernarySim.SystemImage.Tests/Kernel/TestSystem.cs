using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Storage;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>
/// Boots the real BIOS and kernel with a tiny shell and small C programs that use nothing but system calls,
/// so these tests do not depend on the C library or on COMMAND.EXE.
/// </summary>
internal sealed partial class TestSystem
{
    /// <summary>One line of the process table: struct proc in kernel.h.</summary>
    public const int ProcessSize = 306;

    /// <summary>Entry code and helpers that every test program gets.</summary>
    private const string Start = """
        _start: PUSH  B
                PUSH  A
                CALL  main
                MOV   B, A
                MOV   A, 1
                INT   33
        """;

    private const string Helpers = """
        #include <sys.h>
        int length(char *s) { int n = 0; while (s[n]) n++; return n; }
        void print(char *s) { __syscall(SYS_WRITE, 1, s, length(s), 0); }
        void number(int n) {
            char text[14];
            int i = 13;
            int negative = n < 0;
            if (negative) n = -n;
            text[13] = 0;
            do { text[--i] = '0' + n % 10; n /= 10; } while (n);
            if (negative) text[--i] = '-';
            print(&text[i]);
        }
        void say(char *what, int n) { print(what); print("="); number(n); print("\n"); }
        """;

    private const string HelperHeader = """
        #include <sys.h>
        int length(char *s); void print(char *s); void number(int n); void say(char *what, int n);

        """;

    /// <summary>Reads a line, splits it at spaces and runs C:\NAME.EXE. A line that ends in &amp; does not wait.</summary>
    private const string Shell = """
        int main(int argc, char **argv) {
            char line[200];
            char path[40];
            char *args[20];
            struct coninfo c;
            __syscall(SYS_CONINFO, &c, CON_NO_PAGE, 0, 0);
            if (argc > 1) { print("first shell "); print(argv[1]); print("\n"); }
            for (;;) {
                print("ready"); number(c.console); print(">");
                int n = __syscall(SYS_READ, 0, line, 199, 0);
                if (n <= 1) continue;
                line[n - 1] = 0;
                int background = 0;
                if (line[n - 2] == '&') { background = 1; line[n - 2] = 0; }
                int count = 0;
                char *p = line;
                while (*p) {
                    while (*p == ' ') *p++ = 0;
                    if (*p) args[count++] = p;
                    while (*p && *p != ' ') p++;
                }
                args[count] = NULL;
                if (count == 0) continue;
                if (args[0][0] == 'q' && args[0][1] == 0) return 5;
                char *start = "C:\\";
                char *end = ".EXE";
                int k = 0;
                for (int i = 0; start[i]; i++) path[k++] = start[i];
                for (int i = 0; args[0][i]; i++) path[k++] = args[0][i];
                for (int i = 0; i < 5; i++) path[k++] = end[i];
                int pid = __syscall(SYS_SPAWN, path, args, background, NULL);
                if (pid < 0) { say("spawn failed", pid); continue; }
                if (!background) say("exit", __syscall(SYS_WAIT, pid, 0, 0, 0));
            }
        }
        """;

    private static readonly Lazy<(AssemblyOutput Rom, AssemblyOutput Boot, AssemblyOutput Kernel)> Base = new(BuildBase);
    private static readonly Lazy<AssemblyOutput> ShellProgram = new(() => Compile("shell.c", Shell));

    private TestSystem(HeadlessSession session, MemoryDisk disk)
    {
        Session = session;
        Disk = disk;
    }

    public static string OsFolder { get; } = FindOs();

    public HeadlessSession Session { get; }

    public MemoryDisk Disk { get; }

    public string Screen => Session.Screen;

    public static SymbolFile KernelSymbols => Base.Value.Kernel.Symbols!;

    /// <summary>Starts the machine and waits for the first prompt.</summary>
    public static TestSystem Boot(params (string Name, string Source)[] programs)
    {
        return Boot(19683, null, programs);
    }

    public static TestSystem Boot(int sectors, IHostFiles? host, params (string Name, string Source)[] programs)
    {
        return Boot(sectors, host, null, null, programs);
    }

    /// <summary>With files of its own on the disk, and with something between the machine and the disk that watches it.</summary>
    public static TestSystem Boot(int sectors, IHostFiles? host, Action<TfsVolume>? prepare, Func<MemoryDisk, ISectorStore>? watch, params (string Name, string Source)[] programs)
    {
        return Boot(sectors, host, prepare, watch, true, programs);
    }

    /// <summary>A computer without the upper RAM.</summary>
    public static TestSystem BootSmall(params (string Name, string Source)[] programs)
    {
        return Boot(19683, null, null, null, false, programs);
    }

    private static TestSystem Boot(int sectors, IHostFiles? host, Action<TfsVolume>? prepare, Func<MemoryDisk, ISectorStore>? watch, bool upperRam, (string Name, string Source)[] programs)
    {
        (AssemblyOutput rom, AssemblyOutput boot, AssemblyOutput kernel) = Base.Value;
        MemoryDisk disk = new(sectors);
        TfsVolume volume = TfsVolume.Format(disk, "TEST");
        SystemBuilder.InstallSystem(volume, boot, kernel);
        SystemBuilder.InstallProgram(volume, @"C:\COMMAND.EXE", ShellProgram.Value);
        foreach ((string name, string source) in programs)
        {
            SystemBuilder.InstallProgram(volume, $@"C:\{name}.EXE", Compile(name + ".c", source));
        }
        prepare?.Invoke(volume);
        TestSystem system = new(new HeadlessSession(rom.Program!.Image, watch is null ? disk : watch(disk), host, upperRam: upperRam), disk);
        system.Expect("ready0>");
        return system;
    }

    /// <summary>Runs until the text is on the visible screen, or fails with the screen in the message.</summary>
    public void Expect(string text, long maxCycles = 60_000_000)
    {
        if (!Session.RunUntilScreenContains(text, maxCycles))
        {
            Assert.Fail($"No '{text}' on the screen. {Describe()}");
        }
    }

    /// <summary>
    /// Types a command and waits until the program has ended with this exit code. The end is taken from the
    /// events for the debugger: the screen may still show the exit code of the command before.
    /// </summary>
    public void Run(string command, int exitCode = 0, long maxCycles = 200_000_000)
    {
        int? pid = null;
        bool ended = false;
        void Follow(ProgramNotice notice)
        {
            if (notice.Kind == ProgramEventKind.Loaded)
            {
                pid ??= notice.Pid;
            }
            ended |= notice.Kind == ProgramEventKind.Ended && notice.Pid == pid;
        }

        Session.Type(command);
        Session.RunUntil(s => s.KeysWaiting == 0, 50_000_000);
        Session.Computer.System.ProgramEvent += Follow;
        Session.Type("\n");
        Session.RunUntil(_ => ended, maxCycles);
        Session.Computer.System.ProgramEvent -= Follow;
        Assert.True(ended, $"'{command}' has not ended. {Describe()}");
        Session.RunFor(200_000);        // now the shell prints the code
        string code = ExitCode().Matches(Screen).LastOrDefault()?.Groups[1].Value ?? "nothing";
        Assert.True(code == exitCode.ToString(CultureInfo.InvariantCulture), $"'{command}' should end with {exitCode}.\n{Screen}");
    }

    [GeneratedRegex(@"exit=(-?\d+)\n")]
    private static partial Regex ExitCode();

    /// <summary>Everything a failed test wants to know: processor, processes, locks, log and screen.</summary>
    public string Describe()
    {
        CpuState cpu = Session.Computer.Cpu;
        StringBuilder text = new();
        text.Append($"PC {cpu.Pc} {KernelSymbols.SymbolAt(cpu.Pc - SystemBuilder.KernelBase)}, EPC {cpu.Epc}, cause {cpu.Cause}, SP {cpu.Registers[0]}, POST {Session.Computer.System.PostCode}, log: {Session.Log}\n");
        int table = KernelAddress("proctab");
        for (int line = table; line < table + (27 * ProcessSize); line += ProcessSize)
        {
            if (Word(line + 4) != 0)
            {
                string name = Session.Computer.Memory.ReadText(Word(line + 14));
                text.Append($"pid {Word(line)} {name}: parent {Word(line + 2)}, state {Word(line + 4)}, sleeps on {Word(line + 16)}, lock {Word(line + 18)}, killed {Word(line + 24)}\n");
            }
        }
        int locks = KernelAddress("locktab");
        for (int line = locks; line < locks + (9 * 27); line += 27)
        {
            if (Word(line + 20) != 0)
            {
                text.Append($"{Session.Computer.Memory.ReadText(line)}: held {Session.Computer.Memory.ReadTryte(line + 26)} by {Word(line + 16)}, waiting {Word(line + 18)}, taken {Word(line + 20)}\n");
            }
        }
        return text.Append(Session.Screen).ToString();
    }

    /// <summary>Waits until the kernel has written its cache back, then checks the disk from outside.</summary>
    public TfsVolume CheckedVolume()
    {
        Session.RunFor(20_000_000);
        TfsVolume volume = TfsVolume.Open(Disk);
        Assert.Empty(volume.Check());
        return volume;
    }

    public int KernelAddress(string symbol)
    {
        return SystemBuilder.KernelBase + KernelSymbols.Find(symbol)!.Value;
    }

    public int Word(int address)
    {
        return Session.Computer.Memory.ReadWord(address);
    }

    public static AssemblyOutput Compile(string name, string source)
    {
        AssemblyOutput output = ProgramBuilder.Build(
            [new SourceText("start.asm", Start), new SourceText("helpers.c", Helpers), new SourceText(name, HelperHeader + source)],
            Path.Combine(OsFolder, "lib"),
            null,
            withRuntime: false);
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        return output;
    }

    private static (AssemblyOutput Rom, AssemblyOutput Boot, AssemblyOutput Kernel) BuildBase()
    {
        AssemblyOutput rom = SystemBuilder.BuildRom(OsFolder);
        AssemblyOutput boot = SystemBuilder.BuildBoot(OsFolder);
        AssemblyOutput kernel = SystemBuilder.BuildKernel(OsFolder);
        foreach (AssemblyOutput output in (AssemblyOutput[])[rom, boot, kernel])
        {
            Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        }
        return (rom, boot, kernel);
    }

    private static string FindOs()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !Directory.Exists(Path.Combine(folder.FullName, "os", "kernel")))
        {
            folder = folder.Parent;
        }
        return Path.Combine(folder?.FullName ?? throw new DirectoryNotFoundException("os folder"), "os");
    }
}
