using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;
using Xunit;

namespace TernarySim.SystemImage.Tests.Native;

/// <summary>
/// CC.EXE compiles the programs in the folder Programs on the machine itself. What they print and return has to be the
/// same as when the compiler on the host built them.
/// </summary>
public class CompilerTests
{
    private static readonly string Folder = Path.Combine(LibraryHost.OsFolder, "..", "tests", "TernarySim.SystemImage.Tests", "Native", "Programs");

    public static TheoryData<string> Programs()
    {
        return new TheoryData<string>(Directory.GetFiles(Folder, "*.c").Select(file => Path.GetFileNameWithoutExtension(file)!).Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Programs))]
    public void Programs_do_the_same_as_from_the_host_compiler(string name)
    {
        string path = Path.Combine(Folder, name + ".c");
        AssemblyOutput host = SystemBuilder.BuildProgram([path], NativeTools.LibFolder);
        Assert.True(host.Success, string.Join('\n', host.Diagnostics));
        NativeMachine machine = NativeTools.Machine(true);
        machine.Write("HOST.EXE", host.Program!.ToTrytes());
        machine.Write("NATIVE.C", File.ReadAllText(path));
        NativeRun expected = machine.Run("HOST.EXE", "one", "two");
        Assert.NotEqual("", expected.Output);

        NativeRun compiler = machine.Run(NativeTools.Cc, "NATIVE.C");
        Assert.True(compiler.ExitCode == 0, compiler.Output);
        Assert.Equal([], NativeTools.Messages(compiler.Output));
        NativeRun actual = machine.Run("NATIVE.EXE", "one", "two");

        Assert.Equal(expected.Output, actual.Output);
        Assert.Equal(expected.ExitCode, actual.ExitCode);
        Assert.Contains(SymbolFile.Parse(machine.ReadText("NATIVE.SYM")).Symbols, symbol => symbol.Name == "main");
        Assert.False(machine.Exists("NATIVE.$$$"));
        Assert.False(machine.Exists("NATIVE.ASM"));
    }

    [Fact]
    public void VariablesHaveTheirDeclaredTypesInTheSymbolFile()
    {
        string fields = string.Concat(Enumerable.Range(0, 30).Select((int i) => $"int w{i}; char c{i}; "));
        NativeMachine machine = With(("T.C", $$"""
            struct person { char name[10]; int age; float size[2]; struct person *friend; };
            union both { int whole; char half[2]; };
            int count = 3;
            float ratio = 0.5;
            char name[12] = "Ada";
            int grid[3][4];
            int *next = &count;
            struct person people[5] = { { "Bob", 1 } };
            struct { int kind; union both value; } cell = { 1 };
            struct { {{fields}} } big[2];
            int main(void) { return count + (ratio > 1.0) + name[0] + grid[0][0] + *next + people[1].age + cell.kind + big[0].w0; }
            """));
        NativeRun run = machine.Run(NativeTools.Cc, "T.C");
        Assert.True(run.ExitCode == 0, run.Output);
        SymbolFile symbols = SymbolFile.Parse(machine.ReadText("T.SYM"));
        string TypeOf(string name)
        {
            TypeRecord type = Assert.Single(symbols.Types, (TypeRecord type) => type.Offset == symbols.Find(name));
            return $"{type.Repeat} x {string.Join(", ", type.Groups.Select((TypeGroup group) => $"{group.Kind.Name()} {group.Count}"))}";
        }
        Assert.Equal("1 x word 1", TypeOf("count"));
        Assert.Equal("1 x float 1", TypeOf("ratio"));
        Assert.Equal("1 x char 12", TypeOf("name"));
        Assert.Equal("1 x word 12", TypeOf("grid"));
        Assert.Equal("1 x pointer 1", TypeOf("next"));
        Assert.Equal("5 x char 10, word 1, float 2, pointer 1", TypeOf("people"));
        Assert.Equal("1 x word 1, tryte 2", TypeOf("cell"));
        Assert.StartsWith("2 x word 1, char 1, word 1", TypeOf("big"));
        Assert.EndsWith("word 1, tryte 61", TypeOf("big"));
    }

    private static NativeMachine With(params (string Name, string Text)[] files)
    {
        NativeMachine machine = NativeTools.Machine(true);
        foreach ((string name, string text) in files)
        {
            machine.Write(name, text);
        }
        return machine;
    }

    /// <summary>The tools on the host have -O0. Taken for -o 0, it would write a program called 0.</summary>
    [Theory]
    [InlineData("-O0")]
    [InlineData("-O2")]
    public void ASwitchForTheOptimiserIsNoNameForTheProgram(string option)
    {
        NativeMachine machine = With(("MAIN.C", "int main(void) { return 0; }\n"));
        NativeRun compiler = machine.Run(NativeTools.Cc, option, "MAIN.C");
        Assert.Equal(0, compiler.ExitCode);
        Assert.Contains("optimiser", compiler.Output);
        Assert.Contains("MAIN.EXE: ", compiler.Output);
    }

    [Fact]
    public void Switches_choose_names_folders_and_definitions()
    {
        NativeMachine machine = With(
            ("MAIN.C", "#include <stdio.h>\n#include \"size.h\"\nint main() { printf(\"%d %d %s\\n\", SIZE, LEVEL + ONE, WORD); return 0; }"),
            (@"C:\INC\SIZE.H", "#define SIZE 12\n"));
        NativeRun compiler = machine.Run(NativeTools.Cc, "main", "-I", @"C:\INC", "-DLEVEL=3 * 2", "-D", "ONE", "-D", "WORD=\"text\"", "-o", "PROG");
        Assert.True(compiler.ExitCode == 0, compiler.Output);
        Assert.Equal("12 7 text\n", machine.Run("PROG.EXE").Output);
        Assert.False(machine.Exists("MAIN.EXE"));
    }

    [Fact]
    public void Switch_S_stops_at_the_assembly()
    {
        NativeMachine machine = With(("MAIN.C", "int main() { return 7; }"));
        Assert.Equal(0, machine.Run(NativeTools.Cc, "MAIN.C", "-S").ExitCode);
        Assert.Contains("main:", machine.ReadText("MAIN.ASM"));
        Assert.False(machine.Exists("MAIN.EXE"));
        Assert.Equal(0, machine.Run(NativeTools.Cc, "MAIN.C", "-S", "-o", "OTHER.TXT").ExitCode);
        Assert.Contains("main:", machine.ReadText("OTHER.TXT"));
    }

    [Fact]
    public void Several_files_make_one_program()
    {
        NativeMachine machine = With(
            ("ONE.C", "#include <stdio.h>\nint two(int); int six(void); static int n = 1; static char *text(void) { return \"one\"; }\n"
                + "int shared = 5;\nint main() { printf(\"%s %d %d %d\\n\", text(), two(n), six(), shared); return n; }"),
            ("TWO.C", "extern int shared; static int n = 2; static char *text(void) { return \"one\"; }\n"
                + "int two(int k) { shared += *text() == 'o'; return n + k; }"),
            ("SIX.ASM", "six: MOV A, 6\n RET\n"));
        NativeRun compiler = machine.Run(NativeTools.Cc, "ONE.C", "TWO.C", "SIX.ASM");
        Assert.True(compiler.ExitCode == 0, compiler.Output);
        Assert.Equal("one 3 6 5\n", machine.Run("ONE.EXE").Output);
        Assert.True(machine.Exists("SIX.ASM"));
    }

    [Fact]
    public void A_static_name_of_the_library_belongs_to_the_program()
    {
        NativeMachine machine = With(("MAIN.C",
            "#include <stdio.h>\nstatic int strlen(char *s) { return 77; }\nint main() { printf(\"%5s %d\\n\", \"abc\", strlen(\"\")); return 0; }"));
        NativeRun compiler = machine.Run(NativeTools.Cc, "MAIN.C");
        Assert.True(compiler.ExitCode == 0, compiler.Output);
        Assert.Equal("  abc 77\n", machine.Run("MAIN.EXE").Output);
    }

    /// <summary>The function a program has to stay in, and the program: the loop is always on line 2.</summary>
    public static TheoryData<string, string> Endless()
    {
        return new TheoryData<string, string>
        {
            { "main", "int main(void) {\nwhile (1) { } }" },
            { "main", "int main(void) {\nfor (;;); }" },
            { "main", "int main(void) {\ndo { } while (1); }" },
            { "main", "int main(void) {\nagain: goto again; }" },
            { "main", "int main(void) {\nfor (;;) { while (1) { } } }" },
            { "main", "int n; int main(void) { n = 5;\nwhile (1); }" },
            { "main", "int main(void) { int n = 0;\nwhile (1) { n++; } }" },
            { "main", "int main(int argc, char **argv) { char line[9];\nfor (;;) { line[argc] = 1; } }" },
            { "main", "int main(int argc, char **argv) { if (argc > 5) { return 1; }\nfor (;;) { } }" },
            { "main", "int main(int argc, char **argv) { if (argc > 5) { for (;;) { } } else {\nfor (;;) { } } }" },
            { "main", "int main(int argc, char **argv) {\nwhile (argc) { } return 0; }" },
            { "main", "int main(int argc, char **argv) {\ndo { } while (argc); return 0; }" },
            { "stop", "void stop(void) {\nfor (;;) { } }\nint main(void) { stop(); return 0; }" },
            { "stop", "void stop(void); int main(void) { stop(); return 0; } void stop(void) {\nfor (;;) { } }" },
        };
    }

    /// <summary>
    /// The JMP of a loop is held back until something follows it. Nothing followed the last one of a function, so it came
    /// behind .endfunc or not at all, and the program ran on into the code that happened to stand there.
    /// </summary>
    [Theory]
    [MemberData(nameof(Endless))]
    public void An_endless_loop_never_ends(string function, string text)
    {
        NativeMachine machine = With(("MAIN.C", text));
        NativeRun compiler = machine.Run(NativeTools.Cc, "MAIN.C");
        Assert.True(compiler.ExitCode == 0, compiler.Output);
        machine.MaxCycles = 1_000_000;
        InvalidOperationException stop = Assert.Throws<InvalidOperationException>(() => machine.Run("MAIN.EXE"));
        Assert.Matches($@"^MAIN\.EXE stopped with Budget at \d+ \({function}, \d+\) \(.*MAIN\.C, 2\)", stop.Message);
    }

    [Fact]
    public void An_endless_loop_at_the_very_end_is_left_with_return()
    {
        NativeMachine machine = With(("MAIN.C", "int find(int n); int main(void) { return find(3); }\nint find(int n) { while (1) { if (n > 10) { return n; } n++; } }"));
        NativeRun compiler = machine.Run(NativeTools.Cc, "MAIN.C");
        Assert.True(compiler.ExitCode == 0, compiler.Output);
        machine.MaxCycles = 1_000_000;
        Assert.Equal(11, machine.Run("MAIN.EXE").ExitCode);
    }

    [Fact]
    public void The_jump_of_an_endless_loop_stands_inside_its_function()
    {
        NativeMachine machine = With(("MAIN.C", "int main(void) { while (1) { } }"));
        Assert.Equal(0, machine.Run(NativeTools.Cc, "MAIN.C", "-S").ExitCode);
        Assert.EndsWith("\tJMP\t.L1\n\t.endfunc\n", machine.ReadText("MAIN.ASM"));
    }

    /// <summary>A loop with a real condition begins with a jump to its test. Without one there is nothing to jump to.</summary>
    [Theory]
    [InlineData("while (1) { f(); }", 1)]
    [InlineData("while (2 > 1) { f(); }", 1)]
    [InlineData("for (; 1;) { f(); }", 1)]
    [InlineData("for (;;) { f(); }", 1)]
    [InlineData("do { f(); } while (1);", 1)]
    [InlineData("do { f(); } while (0);", 0)]
    [InlineData("while (0) { f(); }", 1)]
    public void An_endless_loop_has_one_jump(string loop, int jumps)
    {
        NativeMachine machine = With(("MAIN.C", $"void f(void); int main(void) {{ {loop} }}"));
        Assert.Equal(0, machine.Run(NativeTools.Cc, "MAIN.C", "-S").ExitCode);
        string text = machine.ReadText("MAIN.ASM");
        Assert.True(jumps == text.Split("\tJMP\t").Length - 1, text);
    }

    /// <summary>Behind .endfunc the jump belonged to no function, so it stayed when the function was left out.</summary>
    [Fact]
    public void Nothing_stays_of_an_endless_loop_in_a_function_that_nobody_calls()
    {
        NativeMachine machine = With(
            ("ONE.C", "void unused(void) { for (;;) { } }\nint main(void) { return 3; }"),
            ("TWO.C", "int main(void) { return 3; }"));
        Assert.Equal(0, machine.Run(NativeTools.Cc, "ONE.C").ExitCode);
        Assert.Equal(0, machine.Run(NativeTools.Cc, "TWO.C").ExitCode);
        Assert.Equal(machine.Read("TWO.EXE"), machine.Read("ONE.EXE"));
    }

    /// <summary>The held back jump came behind the lines of asm, under a label that does not know its target.</summary>
    [Fact]
    public void Lines_of_assembly_can_follow_a_function_that_ends_with_an_endless_loop()
    {
        NativeMachine machine = With(("MAIN.C", "void stop(void) { for (;;) { } }\nasm(\"six: MOV A, 6\\n RET\");\nint six(void);\nint main(int argc) { if (argc > 5) { stop(); } return six(); }"));
        NativeRun compiler = machine.Run(NativeTools.Cc, "MAIN.C");
        Assert.True(compiler.ExitCode == 0, compiler.Output);
        Assert.Equal(6, machine.Run("MAIN.EXE").ExitCode);
    }

    [Fact]
    public void Errors_leave_no_program_and_no_temporary_file()
    {
        NativeMachine machine = With(("MAIN.C", "int main() { return x; }"));
        NativeRun compiler = machine.Run(NativeTools.Cc, "MAIN.C");
        Assert.Equal(1, compiler.ExitCode);
        Assert.Contains("(1): error: 'x' is not declared\n", compiler.Output);
        Assert.False(machine.Exists("MAIN.EXE"));
        Assert.False(machine.Exists("MAIN.$$$"));
    }

    [Fact]
    public void Undefined_functions_are_reported_at_their_line_of_C()
    {
        NativeMachine machine = With(("MAIN.C", "int missing(int n);\n\nint main() {\n    return missing(1);\n}\n"));
        NativeRun compiler = machine.Run(NativeTools.Cc, "MAIN.C");
        Assert.Equal(1, compiler.ExitCode);
        Assert.Equal("MAIN.C(4): error: 'missing' is not defined.\n", compiler.Output);
    }

    [Fact]
    public void Missing_memory_is_an_honest_message()
    {
        NativeMachine machine = With(("MAIN.C", "#include <stdio.h>\nint main() { return 0; }"));
        machine.MemoryTop = 140_000;
        NativeRun compiler = machine.Run(NativeTools.Cc, "MAIN.C");
        Assert.Equal(1, compiler.ExitCode);
        Assert.Contains("There is not enough memory.", compiler.Output);
    }

    [Theory]
    [InlineData()]
    [InlineData("-x", "MAIN.C")]
    [InlineData("NOFILE.C")]
    [InlineData("-o")]
    public void Wrong_use_is_explained(params string[] arguments)
    {
        NativeRun compiler = NativeTools.Machine(true).Run(NativeTools.Cc, arguments);
        Assert.Equal(1, compiler.ExitCode);
        Assert.StartsWith("CC", compiler.Output);
    }

    public static TheoryData<string> Deep()
    {
        string Many(string text) => string.Concat(Enumerable.Repeat(text, 3000));
        return
        [
            "int main() { return " + Many("(") + "1" + Many(")") + "; }",
            "int main(int argc) {\n" + Many("if (argc)\n") + " return 1; return 0; }",
            "int main(int n) { return n" + Many("\n+ (n") + Many(")") + "; }",
            "int main(int n) { if (n" + Many("\n&& (n") + Many(")") + ") return 1; return 0; }",
            "int " + Many("(") + "a" + Many(")") + ";",
            "int main(int n) { return " + Many("-\n") + "n; }",
        ];
    }

    [Theory]
    [MemberData(nameof(Deep))]
    public void What_is_nested_too_deeply_is_an_error_and_not_a_crash(string text)
    {
        NativeRun compiler = With(("MAIN.C", text)).Run(NativeTools.Cc, "MAIN.C", "-S");
        Assert.Equal(1, compiler.ExitCode);
        Assert.Contains(": error: ", compiler.Output);
    }

    [Fact]
    public void Two_hundred_parentheses_and_operators_are_fine()
    {
        string Many(string text) => string.Concat(Enumerable.Repeat(text, 200));
        NativeMachine machine = With(("MAIN.C", "int main(int n) { return " + Many("(") + "n" + Many(" + 1)") + Many(" + n") + "; }"));
        NativeRun compiler = machine.Run(NativeTools.Cc, "MAIN.C");
        Assert.True(compiler.ExitCode == 0, compiler.Output);
        Assert.Equal(401, machine.Run("MAIN.EXE").ExitCode);
    }
}
