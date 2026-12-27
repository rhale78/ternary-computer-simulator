using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain.Asm;
using Xunit;

namespace TernarySim.SystemImage.Tests.Native;

/// <summary>Programs that are large, odd or at the edge of what fits: translated correctly or refused with a clear message.</summary>
public class LimitTests
{
    private static NativeMachine With(params (string Name, string Text)[] files)
    {
        NativeMachine machine = NativeTools.Machine(true);
        foreach ((string name, string text) in files)
        {
            machine.Write(name, text);
        }
        return machine;
    }

    private static string Many(int count, Func<int, string> text)
    {
        return string.Concat(Enumerable.Range(0, count).Select(text));
    }

    /// <summary>Compiles and runs a program, natively and from the host compiler, and compares the two.</summary>
    private static string SameAsHost(string text)
    {
        string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".c");
        File.WriteAllText(path, text);
        AssemblyOutput host;
        try
        {
            host = SystemBuilder.BuildProgram([path], NativeTools.LibFolder);
        }
        finally
        {
            File.Delete(path);
        }
        Assert.True(host.Success, string.Join('\n', host.Diagnostics));
        NativeMachine machine = With(("MAIN.C", text));
        machine.Write("HOST.EXE", host.Program!.ToTrytes());
        machine.MaxCycles = 500_000_000;
        NativeRun compiler = machine.Run(NativeTools.Cc, "MAIN.C");
        Assert.True(compiler.ExitCode == 0, compiler.Output);
        NativeRun expected = machine.Run("HOST.EXE");
        NativeRun actual = machine.Run("MAIN.EXE");
        Assert.Equal(expected.Output, actual.Output);
        Assert.Equal(expected.ExitCode, actual.ExitCode);
        return actual.Output;
    }

    /// <summary>A long line of operators is not nested: it needs no more registers or stack than a short one.</summary>
    [Fact]
    public void Expressions_of_thousands_of_terms()
    {
        string[] operators = [" + ", " - ", " ^ ", " * ", " & "];
        string text = "#include <stdio.h>\nint g = 5; char t[] = \"abc\"; int one(void) { return ++g; }\n"
            + "int sum(int n) { return n" + Many(3000, (int i) => "\n+ n") + "; }\n"
            + "int own(int n) { int k = 3; for (int i = 0; i < 2; i++) { k = k" + Many(1500, (int i) => i % 700 == 9 ? "\n+ k * 2" : "\n+ n") + "; } return k; }\n"
            + "int mixed(int n) { int k = 7; return n" + Many(2000, (int i) => operators[i % 5] + (i % 7) switch
            {
                0 => "n", 1 => (i + 3).ToString(), 2 => "t[n % 3]", 3 => "(k + n * 2)", 4 => i % 3 == 0 ? "one()" : "g", 5 => "(char)(n * 999)", _ => "k",
            } + "\n") + "; }\n"
            + "int all(int n) { return n" + Many(3000, (int i) => "\n&& n") + "; }\n"
            + "int any(int n) { if (n == 1" + Many(3000, (int i) => $"\n|| n == {i}") + ") { return 1; } return 0; }\n"
            + "int none(int n) { if (!(n == 1" + Many(1000, (int i) => $"\n|| n == {i}") + ")) { return 1; } return 0; }\n"
            + "int list(int n) { int k = 0; k++" + Many(3000, (int i) => "\n, k += n") + "; return k; }\n"
            + "int main(void) { printf(\"%d %d %d %d\\n\", sum(2), own(4), mixed(11), g); printf(\"%d %d %d %d\\n\", all(3), all(0), any(2999), any(-4));\n"
            + "printf(\"%d %d %d\\n\", none(5), none(1000), list(2)); return 0; }\n";
        string[] lines = SameAsHost(text).Split('\n');
        Assert.StartsWith("6002 ", lines[0]);
        Assert.Equal(["1 0 1 0", "0 1 6001", ""], lines[1..]);
    }

    /// <summary>The distance between the cases does not fit in a word, so it must not look like a small table.</summary>
    [Fact]
    public void Cases_at_both_ends_of_a_word()
    {
        Assert.Equal("1 2 0 3 4 5 6\n", SameAsHost("""
            #include <stdio.h>
            int f(int n)
            {
                switch (n) {
                case -193710244: return 1;
                case -193710243: return 2;
                case 0: return 3;
                case 7: return 4;
                case 193710243: return 5;
                case 193710244: return 6;
                }
                return 0;
            }
            int main(void)
            {
                printf("%d %d %d %d %d %d %d\n", f(-193710244), f(-193710243), f(5), f(0), f(7), f(193710243), f(193710244));
                return 0;
            }
            """));
    }

    /// <summary>Both halves of ## can be longer than any fixed buffer.</summary>
    [Fact]
    public void Pasted_tokens_may_be_long()
    {
        string left = new string('l', 90);
        string right = new string('r', 200);
        string zeros = new string('0', 80);
        Assert.Equal("5 6 81 8 12\n", SameAsHost($$"""
            #include <stdio.h>
            #define JOIN(a, b) a ## b
            #define TWICE(a) a ## a
            int {{left}}{{right}} = 5;
            int {{right}}{{right}} = 6;
            int x{{right}}2 = 8;
            int main(void)
            {
                printf("%d %d %d %d %d\n", JOIN({{left}}, {{right}}), TWICE({{right}}), JOIN(0x0, {{zeros}}51), JOIN(x{{right}}, 2), JOIN(1, 2));
                return 0;
            }
            """));
    }

    [Fact]
    public void A_switch_with_seven_hundred_cases()
    {
        SameAsHost("#include <stdio.h>\nint f(int n) { switch (n) {\n" + Many(700, i => $"case {(i * 37) - 9000}: return {i};\n")
            + "} return -1; }\nint main(void) { int s = 0; for (int i = -9001; i < 17000; i += 6) s = s * 2 + f(i); printf(\"%d %d\\n\", s, f(37 * 699 - 9000)); return 0; }");
    }

    /// <summary>The text of a large local variable is copied, not stored letter by letter: that took 4 trytes of code for each.</summary>
    [Fact]
    public void Large_local_structs_with_text_and_changing_values()
    {
        Assert.Equal("minus -4 tail2 0 -9 minus3\n", SameAsHost("""
            #include <stdio.h>
            struct record { char name[300]; int x; char text[200]; int more[3]; };
            int f(int n)
            {
                branch (n) {
                neg: {
                    struct record a = { "minus", n, "tail" };
                    struct record b = { "minus2", n * 2, "tail2", { 0, n - 5 } };
                    struct record c = { "minus3", n, "tail3" };
                    struct record d = { "minus4", n + 1, "tail4" };
                    struct record e = { "minus5", n + 1, "tail5" };
                    printf("%s %d %s %d %d %s\n", a.name, a.x, b.text, a.more[1] + d.name[299] + e.text[199], b.more[1], c.name);
                    return d.x;
                }
                pos: return 1;
                }
                return 0;
            }
            int main(void) { return f(-4) + f(3) + f(0) == -2 ? 0 : 1; }
            """));
    }

    [Fact]
    public void A_help_text_of_two_hundred_strings()
    {
        SameAsHost("#include <stdio.h>\nchar *help =\n" + Many(200, i => $"    \"line {i} of a help text that is as long as such lines usually are\\n\"\n")
            + ";\nint main(void) { printf(\"%s\", help); return 0; }");
    }

    [Fact]
    public void Assembly_of_two_hundred_strings()
    {
        Assert.Equal("200\n", SameAsHost("#include <stdio.h>\nint n;\nint main(void) { asm(" + Many(200, _ => "\"LD A, [@n]\"\n\"ADD A, 1\"\n\"ST [@n], A\"\n")
            + "); printf(\"%d\\n\", n); return 0; }"));
    }

    [Fact]
    public void A_line_of_twenty_thousand_characters()
    {
        SameAsHost("#include <stdio.h>\nint a[] = { " + Many(4000, i => $"{i}, ") + "};\n"
            + "int main(void) { int s = 0; for (int i = 0; i < 4000; i++) s += a[i]; printf(\"%d %d\\n\", s, __LINE__); return 0; }");
    }

    [Fact]
    public void A_text_of_five_thousand_characters()
    {
        SameAsHost("#include <stdio.h>\n#include <string.h>\nint main(void) { char *s = \"" + new string('x', 5000) + "\"; printf(\"%d\\n\", strlen(s)); return 0; }");
    }

    [Fact]
    public void A_table_of_twenty_thousand_numbers()
    {
        SameAsHost("#include <stdio.h>\nint a[] = {\n" + Many(20000, i => i % 10 == 9 ? $"{i * 7},\n" : $"{i * 7}, ") + "};\n"
            + "int main(void) { int s = 0; for (int i = 0; i < 20000; i++) s ^= a[i]; printf(\"%d %d\\n\", s, sizeof a); return 0; }");
    }

    /// <summary>The memory of plain numbers in a table is used again, but not that of what is declared among them.</summary>
    [Fact]
    public void Declarations_inside_of_a_table_stay()
    {
        SameAsHost("""
            #include <stdio.h>
            int main(void)
            {
                int a[] = { sizeof(struct pair { int x; char y; }), 2, sizeof(enum { FIVE = 5 }), FIVE, 7, 8, 9, 10 };
                struct pair p = { 3, 4 };
                int b[] = { 1, 2, 3, 4, FIVE, 6, 7, 8, 9 };
                for (int i = 0; i < 8; i++) printf("%d ", a[i] + b[i]);
                printf("%d %d %d\n", p.x, p.y, FIVE);
                return 0;
            }
            """);
    }

    [Fact]
    public void An_unknown_name_in_a_table_is_reported_once()
    {
        NativeRun compiler = With(("MAIN.C", "int main(void)\n{\n    int n = who;\n    int m = n;\n    char *p = &m;\n    return m + who + *p;\n}\n")).Run(NativeTools.Cc, "MAIN.C");
        Assert.Equal([(3, true, "'who' is not declared"), (5, false, "initialiser: 'int *' used as 'char *'; add a cast if that is meant")], NativeTools.Messages(compiler.Output));
    }

    [Fact]
    public void Files_that_include_each_other_are_told_so()
    {
        NativeMachine machine = With(("MAIN.C", "#include \"one.h\"\nint main(void) { return 0; }\n"), ("ONE.H", "int a;\n#include \"two.h\"\n"), ("TWO.H", "#include \"one.h\"\n"));
        NativeRun compiler = machine.Run(NativeTools.Cc, "MAIN.C");
        Assert.Equal(1, compiler.ExitCode);
        Assert.Contains("error: files include each other in a circle at", compiler.Output);
    }

    [Fact]
    public void Thirty_headers_inside_each_other()
    {
        List<(string, string)> files = [("MAIN.C", "#include <stdio.h>\n#include \"h0.h\"\nint main(void) { printf(\"%d %d\\n\", V, __LINE__); return a0 + a29; }\n")];
        for (int i = 0; i < 30; i++)
        {
            files.Add(($"H{i}.H", (i < 29 ? $"#include \"h{i + 1}.h\"\n" : "#define V 77\n") + $"int a{i} = {i};\n"));
        }
        NativeMachine machine = With([.. files]);
        NativeRun compiler = machine.Run(NativeTools.Cc, "MAIN.C");
        Assert.True(compiler.ExitCode == 0, compiler.Output);
        NativeRun run = machine.Run("MAIN.EXE");
        Assert.Equal("77 3\n", run.Output);
        Assert.Equal(29, run.ExitCode);
    }

    /// <summary>EDIT looks for file(line): error: so nothing may stand before it.</summary>
    [Fact]
    public void Limits_are_reported_like_mistakes()
    {
        foreach (string text in (string[])[Many(40, _ => "#if 1\n"), "int main(void) " + Many(200, _ => "{\n"), Many(30000, _ => "\n") + "int a;\n"])
        {
            NativeRun compiler = With(("MAIN.C", text)).Run(NativeTools.Cc, "MAIN.C");
            Assert.Equal(1, compiler.ExitCode);
            Assert.Matches(@"(?m)^MAIN\.C\(\d+\): error: ", compiler.Output);
        }
    }

    [Fact]
    public void A_program_without_main()
    {
        NativeMachine machine = With(("MAIN.C", "#include <stdio.h>\nint mian(void) { return 0; }\n"));
        NativeRun compiler = machine.Run(NativeTools.Cc, "MAIN.C");
        Assert.Equal(1, compiler.ExitCode);
        Assert.Matches(@"^MAIN\.C\(\d+\): error: .*main", compiler.Output);
        Assert.False(machine.Exists("MAIN.EXE"));
    }

    [Fact]
    public void Main_may_come_from_assembly()
    {
        NativeMachine machine = With(("PART.C", "int five(void) { return 5; }"), ("MAIN.ASM", "main: CALL five\n RET\n"));
        NativeRun compiler = machine.Run(NativeTools.Cc, "PART.C", "MAIN.ASM", "-o", "P.EXE");
        Assert.True(compiler.ExitCode == 0, compiler.Output);
        Assert.Equal(5, machine.Run("P.EXE").ExitCode);
    }

    [Fact]
    public void A_variable_in_a_line_with_a_mistake_is_not_called_unused()
    {
        NativeRun compiler = With(("MAIN.C", "int main(void)\n{\n    int n = = 5;\n    int m = m;\n    int k;\n    return n;\n}\n")).Run(NativeTools.Cc, "MAIN.C");
        Assert.Equal([(3, true, "an expression was expected, found '='"), (5, false, "variable 'k' is never used")], NativeTools.Messages(compiler.Output));
    }

    [Theory]
    [InlineData("#include <stdio.h>\nint a = b;", 0)]
    [InlineData("#include <stdio.h>\nint main(void) { return 0; }", 9000)]
    public void Nothing_is_left_behind_when_the_second_file_fails(string second, int room)
    {
        NativeMachine machine = With(("ONE.C", "int one(void) { return 1; }" + Many(room / 40, i => $"int x{i}(void) {{ return {i}; }}\n")), ("TWO.C", second));
        if (room > 0)
        {
            machine.DiskRoom = room;
        }
        Assert.Equal(1, machine.Run(NativeTools.Cc, "ONE.C", "TWO.C").ExitCode);
        Assert.Equal(["ONE.C", "TWO.C"], machine.Files.Where(file => file.StartsWith(@"C:\T\", StringComparison.Ordinal)).Select(file => file[(file.LastIndexOf('\\') + 1)..]).Order());
    }

    /// <summary>
    /// The program that was built before stays until the new one and its symbols are complete. On drive C the system
    /// takes care of that; drive H empties a file as soon as it is opened for writing.
    /// </summary>
    [Theory]
    [InlineData("P.ASM", "_start: JMP.I far\n.space 10000\nfar: NOP")]
    [InlineData("P.ASM", "_start: NOP\n.data\nMANY")]
    [InlineData("P.ASM", "_start: NOP\n.data\n.space 20000", 9000)]
    [InlineData("P.ASM", "_start: NOP\nlabel: NOP", 40)]
    [InlineData("P.C", "int main(void) { return nothing; }")]
    [InlineData("P.C", "int main(void) { return 3; }", 150)]
    [InlineData("P.C", "int other(void) { return 3; }")]
    [InlineData("P.C", "int main(void) { return nothing; }", int.MaxValue, "-S")]
    [InlineData("P.C", "int main(void) { return 3; }", 20, "-S")]
    [InlineData("P.C", "#include <stdio.h>\n#include \"NOSUCH.H\"", int.MaxValue, "-S")]
    public void A_build_that_fails_keeps_the_program_from_before(string source, string text, int room = int.MaxValue, params string[] options)
    {
        text = text.Replace("MANY", Many(25, i => $"a{i}: .tryte a{i}\n"));
        foreach (string folder in (string[])[@"C:\T\", @"H:\T\"])
        {
            NativeMachine machine = NativeTools.Machine(true);
            machine.Folder = folder;
            machine.Write("P.ASM", "_start: MOV A, 1\n MOV B, 7\n INT 33\n");
            Assert.Equal(0, machine.Run(NativeTools.Asm, "P.ASM").ExitCode);
            string symbols = machine.ReadText("P.SYM");
            machine.Write(source, text);
            string assembly = machine.ReadText("P.ASM");
            string[] files = [.. machine.Files.Order()];
            machine.DiskRoom = room;
            NativeRun run = machine.Run(source == "P.C" ? NativeTools.Cc : NativeTools.Asm, [source, .. options]);
            Assert.True(run.ExitCode == 1, $"{folder}: {run.ExitCode}, {run.Output}");
            Assert.Equal(files, machine.Files.Order());
            Assert.Equal(symbols, machine.ReadText("P.SYM"));
            Assert.Equal(assembly, machine.ReadText("P.ASM"));
            Assert.Equal(7, machine.Run("P.EXE").ExitCode);
        }
    }

    [Theory]
    [InlineData(@"C:\T\")]
    [InlineData(@"H:\T\")]
    public void A_listing_that_does_not_fit_is_not_left_half_done(string folder)
    {
        NativeMachine machine = NativeTools.Machine();
        machine.Folder = folder;
        machine.Write("P.ASM", "_start: MOV A, 1\n MOV B, 7\n INT 33\n" + Many(200, i => $"; {i}\n"));
        machine.DiskRoom = 500;
        NativeRun run = machine.Run(NativeTools.Asm, "P.ASM", "-l", "P.LST");
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("disk is full", run.Output);
        Assert.False(machine.Exists("P.LST"));
        Assert.Equal(7, machine.Run("P.EXE").ExitCode);
    }

    /// <summary>And a build that works puts the new one in its place, on both drives, and leaves nothing else.</summary>
    [Theory]
    [InlineData(@"C:\T\")]
    [InlineData(@"H:\T\")]
    public void A_build_that_works_replaces_the_program(string folder)
    {
        NativeMachine machine = NativeTools.Machine(true);
        machine.Folder = folder;
        machine.Write("P.ASM", "_start: MOV A, 1\n MOV B, 7\n INT 33\n");
        Assert.Equal(0, machine.Run(NativeTools.Asm, "P.ASM", "-l", "P.LST").ExitCode);
        machine.Write("P.C", "int main(void) { return 3; }");
        Assert.Equal(0, machine.Run(NativeTools.Cc, "P.C", "-S").ExitCode);
        Assert.Equal(7, machine.Run("P.EXE").ExitCode);
        Assert.Contains("main", machine.ReadText("P.ASM"));
        Assert.Equal(0, machine.Run(NativeTools.Cc, "P.C").ExitCode);
        Assert.Equal(3, machine.Run("P.EXE").ExitCode);
        Assert.Contains("main", machine.ReadText("P.SYM"));
        Assert.Equal(["P.ASM", "P.C", "P.EXE", "P.LST", "P.SYM"], machine.Files.Where(file => file.StartsWith(folder, StringComparison.Ordinal)).Select(file => file[folder.Length..]).Order());
    }

    [Theory]
    [InlineData(NativeTools.Cc, "MAIN.C", "-o", "main.c")]
    [InlineData(NativeTools.Cc, "MAIN.C", "-S", "-o", "main.c")]
    [InlineData(NativeTools.Asm, "PART.ASM", "-o", "part.asm")]
    [InlineData(NativeTools.Asm, "PART.ASM", "-l", @"C:\T\part.asm")]
    public void A_source_is_never_overwritten(string tool, params string[] arguments)
    {
        NativeMachine machine = With(("MAIN.C", "int main(void) { return 0; }"), ("PART.ASM", "_start: NOP\n"));
        NativeRun run = machine.Run(tool, arguments);
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("source", run.Output);
        Assert.Equal("int main(void) { return 0; }", machine.ReadText("MAIN.C"));
        Assert.Equal("_start: NOP\n", machine.ReadText("PART.ASM"));
    }

    /// <summary>Any amount of memory and disk gives either the program or a message, never a crash.</summary>
    [Fact]
    public void Too_little_memory_or_disk_is_always_an_honest_message()
    {
        string text = File.ReadAllText(Path.Combine(LibraryHost.OsFolder, "samples", "HELLO.C"));
        Parallel.For(0, 60, i =>
        {
            NativeMachine machine = With(("MAIN.C", text));
            if (i < 40)
            {
                machine.MemoryTop = 60_000 + (3_100 * i);
            }
            else
            {
                machine.DiskRoom = 100 * (i - 40) * (i - 40);
            }
            NativeRun run = machine.Run(NativeTools.Cc, "MAIN.C");
            if (run.ExitCode == 0)
            {
                Assert.True(machine.Exists("MAIN.EXE") && machine.Exists("MAIN.SYM"));
            }
            else
            {
                Assert.Contains(i < 40 ? "not enough memory" : "disk is full", run.Output);
                Assert.False(machine.Exists("MAIN.EXE"), $"run {i} failed and left a program");
            }
            Assert.False(machine.Exists("MAIN.$$$"));
        });
    }

    [Fact]
    public void Assembly_lines_may_be_long()
    {
        NativeMachine machine = With(("MAIN.ASM", "_start: LD B, [last]\n MOV A, 1\n INT 33\n.data\n.word " + Many(5000, i => $"{i}, ") + "7\nlast: .word 42\n"));
        NativeRun run = machine.Run(NativeTools.Asm, "MAIN.ASM", "-l", "MAIN.LST");
        Assert.True(run.ExitCode == 0, run.Output);
        Assert.Equal(42, machine.Run("MAIN.EXE").ExitCode);
        Assert.Matches(@"(?m)^\d+\s+42\s+0\s+6  last: \.word 42$", machine.ReadText("MAIN.LST"));
    }

    /// <summary>A small program can jump far as well: into its .bss, where it has loaded code, or out of itself.</summary>
    [Theory]
    [InlineData("JMP far", 3)]
    [InlineData("DJNZ B, far", 3)]
    [InlineData("JNE _start-9900", 3)]
    [InlineData("JMP _start-9800", 2)]
    public void Jumps_out_of_a_small_program(string jump, int length)
    {
        NativeMachine machine = With(("MAIN.ASM", $"_start: {jump}\n.bss\n.space 9900\nfar: .space 1\n"));
        Assert.Equal(0, machine.Run(NativeTools.Asm, "MAIN.ASM").ExitCode);
        short[] program = machine.Read("MAIN.EXE");
        Assert.Equal(length, program[6]);
    }

    [Theory]
    [InlineData(".equ __stack, foo\n_start: NOP\n", "'foo' is not defined")]
    [InlineData(".equ __stack, __stack+1\n_start: NOP\n", "is defined by itself")]
    [InlineData(".equ __stack, -5\n_start: NOP\n", "__stack")]
    [InlineData("_start: NOP\n.equ __stack, _start\n", "__stack")]
    [InlineData("_start: NOP\n.equ __trusted, 2\n", "__trusted takes 0 to 1, not 2")]
    [InlineData("", "nothing")]
    [InlineData("; only a comment\n", "nothing")]
    [InlineData(".macro AGAIN\n AGAIN\n.endm\n_start: AGAIN\n", "Does AGAIN use itself?")]
    public void Odd_assembly_is_refused(string text, string part)
    {
        NativeMachine machine = With(("MAIN.ASM", text));
        NativeRun run = machine.Run(NativeTools.Asm, "MAIN.ASM");
        Assert.Equal(1, run.ExitCode);
        Assert.Contains(part, run.Output);
        Assert.Matches(@"(?m)^MAIN\.ASM\(\d+\): error: ", run.Output);
        Assert.False(machine.Exists("MAIN.EXE"));
    }
}
