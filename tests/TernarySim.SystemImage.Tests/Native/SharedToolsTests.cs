using TernarySim.Core;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Native;

/// <summary>ASM and CC with /SHARED, on the machine: programs that use the shared libraries of docs/spec/14-shared-libraries.md.</summary>
public sealed class SharedToolsTests(ITestOutputHelper output)
{
    private static SharedLibrarySet Libraries => SharedLibraryBuilder.BuildAll(LibraryHost.OsFolder);

    /// <summary>Calls, addresses, variables, constants, other names, and both ways to jump.</summary>
    private const string Everything = """
                .equ  show, printf
                .equ  again, errno
                .func main
        main:   PUSH  X
                MOV   A, text
                PUSH  A
                CALL  show
                CALL  printf
                ADD   SP, 2
                LD    B, [errno]
                LD    C, [again]
                MOV   D, strlen
                MOV   E, strlen+1
                MOV   A, 1
                TST   B
                JNE   puts
                CALL.L puts
                POP   X
                RET
                .endfunc
                .data
        text:   .asciz "hello\n"
        list:   .word strcmp, main, errno, text+2, strcmp-strlen
        """;

    private static int[] WordsAt(ExecutableFile program, int[] places, bool relative = false)
    {
        return [.. places.Select(place => T3.Join(program.Image[place], program.Image[place + 1]) + (relative ? place : 0)).Order()];
    }

    /// <summary>The same parts, the same places that wait for a library, and the same numbers there as from the assembler of the host.</summary>
    [Fact]
    public void ASM_writes_the_same_program_as_the_host()
    {
        AssemblyOutput host = ProgramBuilder.Build([new SourceText("T.ASM", Everything)], NativeTools.LibFolder, shared: Libraries.Libraries);
        Assert.True(host.Success, string.Join('\n', host.Diagnostics));
        NativeMachine machine = NativeTools.Machine();
        machine.Write("T.ASM", Everything);
        NativeRun run = machine.Run(NativeTools.Asm, "T.ASM", "/SHARED");
        Assert.True(run.ExitCode == 0, run.Output);
        ExecutableFile native = ExecutableFile.Parse(machine.Read("T.EXE"));
        ExecutableFile expected = host.Program!;
        // The host puts the start code first and ASM last, so the two are compared part by part. What stands at the places is the same in any order.
        foreach (Func<LibraryUse, int[]> places in new Func<LibraryUse, int[]>[] { use => use.Addresses, use => use.Variables })
        {
            Assert.Equal(WordsAt(expected, places(expected.Libraries[0])), WordsAt(native, places(native.Libraries[0])));
        }
        // A call holds the distance from the place behind it.
        Assert.Equal(WordsAt(expected, expected.Libraries[0].Calls, relative: true), WordsAt(native, native.Libraries[0].Calls, relative: true));
        Assert.Equal(expected.Image.Length, native.Image.Length);
        LibraryUse theirs = Assert.Single(expected.Libraries);
        LibraryUse ours = Assert.Single(native.Libraries);
        Assert.Equal((theirs.Name, theirs.Version, theirs.Checksum, theirs.VariablesSize), (ours.Name, ours.Version, ours.Checksum, ours.VariablesSize));
        Assert.Equal(theirs.Digest, ours.Digest);
        Assert.Equal((theirs.Calls.Length, theirs.Addresses.Length, theirs.Variables.Length), (ours.Calls.Length, ours.Addresses.Length, ours.Variables.Length));
        Assert.Equal(expected.Relocations.Length, native.Relocations.Length);
    }

    [Theory]
    [InlineData("_start: BR3 printf, printf", "another library")]
    [InlineData("_start: CALL.I printf", "another library")]
    [InlineData("_start: MOV A, printf-errno", "different parts")]
    [InlineData("_start: MOV A, printf-_start", "different parts")]
    [InlineData("_start: RET\n .bss\n .space printf", "plain constant")]
    [InlineData("_start: CALL prinft", "'prinft' is not defined")]
    public void What_the_loader_cannot_do_is_an_error(string text, string expected)
    {
        NativeMachine machine = NativeTools.Machine();
        machine.Write("T.ASM", text + "\n");
        NativeRun run = machine.Run(NativeTools.Asm, "T.ASM", "/SHARED");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains(expected, run.Output, StringComparison.Ordinal);
        Assert.False(machine.Exists("T.EXE"));
    }

    [Theory]
    [InlineData("int main(void) { return 0; } int puts(const char *s) { return 1; }", "'puts' is in a shared library, too")]
    [InlineData("int errno; int main(void) { return 0; }", "'errno' is in a shared library, too")]
    public void A_program_cannot_replace_a_function_of_a_shared_library(string text, string expected)
    {
        NativeMachine machine = NativeTools.Machine(true);
        machine.Write("T.C", text + "\n");
        NativeRun run = machine.Run(NativeTools.Cc, "T.C", "/SHARED");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains(expected, run.Output, StringComparison.Ordinal);
        Assert.Equal(0, machine.Run(NativeTools.Cc, "T.C").ExitCode);
    }

    /// <summary>WIN opens no terminal for a program with windows, and finds out in the header. What puts it there is in the library now.</summary>
    [Theory]
    [InlineData("#include <gui.h>\nint main(void) { return gui_start(); }\n", true)]
    [InlineData("#include <graph.h>\nint main(void) { return gr_get(0, 0); }\n", false)]
    public void A_program_that_opens_windows_says_so_in_its_header(string text, bool windows)
    {
        AssemblyOutput host = ProgramBuilder.Build([new SourceText("t.c", text)], NativeTools.LibFolder, shared: Libraries.Libraries);
        Assert.True(host.Success, string.Join('\n', host.Diagnostics));
        NativeMachine machine = NativeTools.Machine(true);
        machine.Write("T.C", text);
        NativeRun run = machine.Run(NativeTools.Cc, "T.C", "/SHARED");
        Assert.True(run.ExitCode == 0, run.Output);
        ExecutableFile native = ExecutableFile.Parse(machine.Read("T.EXE"));
        Assert.Contains("GUI", native.Libraries.Select(use => use.Name));
        Assert.Equal((windows, windows), (host.Program!.HasWindows, native.HasWindows));
    }

    /// <summary>The header of a program says the same with its libraries inside and outside.</summary>
    [Theory]
    [InlineData("music")]
    [InlineData("logic")]
    [InlineData("edit")]
    [InlineData("basic")]
    public void Shared_libraries_change_nothing_else_in_the_header(string program)
    {
        string folder = Path.Combine(LibraryHost.OsFolder, "bin", program);
        string[] files = Directory.Exists(folder) ? [.. Directory.GetFiles(folder, "*.c").Order(StringComparer.Ordinal)] : [folder + ".c"];
        SourceText[] sources = [.. files.Select(file => new SourceText(file, File.ReadAllText(file)))];
        AssemblyOutput[] built = [.. new[] { null, Libraries.Libraries }.Select(shared => ProgramBuilder.Build(sources, NativeTools.LibFolder, new AssemblerOptions { Include = ProgramBuilder.LibraryIncludes(NativeTools.LibFolder) }, shared: shared))];
        Assert.All(built, output => Assert.True(output.Success, string.Join('\n', output.Diagnostics)));
        ExecutableFile[] headers = [.. built.Select(output => output.Program!)];
        Assert.NotEmpty(headers[1].Libraries);
        Assert.Equal((headers[0].HasWindows, headers[0].IsTrusted, headers[0].StackSize), (headers[1].HasWindows, headers[1].IsTrusted, headers[1].StackSize));
    }

    /// <summary>What CC does not see: assembly, and names that a header gives away with .equ.</summary>
    [Theory]
    [InlineData("T.ASM", "main: RET\nmalloc: RET\n", "'malloc' is in a shared library, too")]
    [InlineData("T.ASM", "main: RET\nmine: RET\n .equ free, mine\n", "'free' is in a shared library, too")]
    [InlineData("T.C", "#include <heap.h>\nint main(void) { free(malloc(3)); return 0; }\n", "is in a shared library, too")]
    public void ASM_sees_every_way_to_replace_a_function(string file, string text, string expected)
    {
        NativeMachine machine = NativeTools.Machine(true);
        machine.Write(file, text);
        string tool = file == "T.C" ? NativeTools.Cc : NativeTools.Asm;
        NativeRun run = machine.Run(tool, file, "/SHARED");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains(expected, run.Output, StringComparison.Ordinal);
        Assert.False(machine.Exists("T.EXE"));
        NativeRun complete = machine.Run(tool, file);
        Assert.True(complete.ExitCode == 0, complete.Output);
    }

    /// <summary>A list that was cut off or belongs to other libraries must not become a program that jumps anywhere.</summary>
    [Theory]
    [InlineData("printf 40 120\n")]
    [InlineData("printf -4 120\n")]
    [InlineData("printf 19683 120\n")]
    public void A_damaged_list_of_names_is_refused(string index)
    {
        NativeMachine machine = NativeTools.Machine();
        machine.Write(@"C:\LIB\SHARED.IDX", index);
        machine.Write("T.ASM", "_start: CALL printf\n RET\n");
        NativeRun run = machine.Run(NativeTools.Asm, "T.ASM", "/SHARED");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("do not belong together", run.Output, StringComparison.Ordinal);
        Assert.False(machine.Exists("T.EXE"));
    }

    [Fact]
    public void Checks_and_shared_libraries_do_not_go_together()
    {
        NativeMachine machine = NativeTools.Machine(true);
        machine.Write("T.C", "int main(void) { return 0; }\n");
        NativeRun run = machine.Run(NativeTools.Cc, "T.C", "/SHARED", "/B");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("/B brings a malloc of its own", run.Output, StringComparison.Ordinal);
    }

    /// <summary>All test programs of the compiler: built on the machine, run by TernDOS, with the library in the program and without.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Programs_do_the_same_with_a_shared_library(int third)
    {
        string folder = Path.Combine(LibraryHost.OsFolder, "..", "tests", "TernarySim.SystemImage.Tests", "Native", "Programs");
        string[] files = [.. Directory.GetFiles(folder, "*.c").Order(StringComparer.Ordinal).Where((_, i) => i % 3 == third)];
        ShellSystem shell = ShellSystem.Boot([.. files.Select(file => ($@"C:\P\{Path.GetFileNameWithoutExtension(file).ToUpperInvariant()}.C", File.ReadAllText(file).ReplaceLineEndings("\n")))]);
        shell.Run(@"cd \p");
        foreach (string file in files)
        {
            string name = Path.GetFileNameWithoutExtension(file).ToUpperInvariant();
            (string complete, long first, int size) = Try(shell, name, "");
            (string shared, long second, int smaller) = Try(shell, name, " /shared");
            output.WriteLine($"{name,-14} {size,6} {smaller,6} trytes   {first / 5000,6} {second / 5000,6} ms to compile");
            Assert.Equal(complete, shared);
            Assert.True(smaller < size, name);
        }
    }

    private static (string Output, long Cycles, int Size) Try(ShellSystem shell, string name, string option)
    {
        long before = shell.Session.Computer.Cpu.Cycles;
        string messages = shell.Run($"cc {name}.C{option}", 4_000_000_000);
        long cycles = shell.Session.Computer.Cpu.Cycles - before;
        Assert.DoesNotContain("error", messages, StringComparison.Ordinal);
        shell.Run($"{name} one two > OUT.TXT", 4_000_000_000);
        string code = shell.Run("echo %errorlevel%");
        Storage.TfsVolume volume = shell.CheckedVolume();
        return (volume.ReadText(@"C:\P\OUT.TXT") + code, cycles, volume.ReadFile($@"C:\P\{name}.EXE").Length);
    }

    /// <summary>The largest programs there are for it: CC and ASM themselves, and what they write is the same as from the originals.</summary>
    [Fact]
    public void CC_and_ASM_can_be_built_this_way()
    {
        string bin = Path.Combine(LibraryHost.OsFolder, "bin");
        (string, string)[] files = [.. ((string[])["cc", "asm"]).SelectMany(name => Directory.GetFiles(Path.Combine(bin, name), "*.?")
            .Select(file => ($@"C:\{name.ToUpperInvariant()}\{Path.GetFileName(file).ToUpperInvariant()}", File.ReadAllText(file).ReplaceLineEndings("\n")))),
            (@"C:\P\P.C", File.ReadAllText(Path.Combine(bin, "find", "find.c")).ReplaceLineEndings("\n"))];
        ShellSystem shell = ShellSystem.Boot(files);
        foreach (string name in (string[])["cc", "asm"])
        {
            shell.Run($@"cd \{name}");
            string sources = string.Join(' ', Directory.GetFiles(Path.Combine(bin, name), "*.c").Select(file => Path.GetFileName(file)));
            string messages = shell.Run($@"cc {sources} /shared -o c:\p\{name}2.exe", 20_000_000_000);
            Assert.DoesNotContain("error", messages, StringComparison.Ordinal);
        }
        shell.Run(@"cd \p");
        shell.Run("cc p.c -S -o old.asm", 4_000_000_000);
        shell.Run("cc2 p.c -S -o new.asm", 4_000_000_000);
        shell.Run("asm old.asm /shared", 4_000_000_000);
        shell.Run("asm2 new.asm /shared", 4_000_000_000);
        Storage.TfsVolume volume = shell.CheckedVolume();
        Assert.Equal(volume.ReadText(@"C:\P\OLD.ASM"), volume.ReadText(@"C:\P\NEW.ASM"));
        Assert.Equal(volume.ReadFile(@"C:\P\OLD.EXE"), volume.ReadFile(@"C:\P\NEW.EXE"));
        output.WriteLine($"CC {volume.ReadFile(@"C:\P\CC2.EXE").Length}, ASM {volume.ReadFile(@"C:\P\ASM2.EXE").Length}, FIND {volume.ReadFile(@"C:\P\NEW.EXE").Length} trytes");
    }

    /// <summary>For EDIT and TIDE, which start CC by themselves.</summary>
    [Fact]
    public void SET_SHARED_makes_it_the_rule()
    {
        ShellSystem shell = ShellSystem.Boot((@"C:\P\A.C", "#include <stdio.h>\nint main(void) { puts(\"good day\"); return 0; }\n"));
        shell.Run(@"cd \p");
        shell.Run("set shared=on");
        int Libraries()
        {
            Assert.Equal("good day", shell.Run("a").Trim());
            return ExecutableFile.Parse(shell.CheckedVolume().ReadFile(@"C:\P\A.EXE")).Libraries.Count;
        }
        shell.Run("cc a.c");
        Assert.Equal(1, Libraries());
        shell.Run("cc a.c /complete");
        Assert.Equal(0, Libraries());
        shell.Run("cc a.c /b");
        Assert.Equal(0, Libraries());
    }
}
