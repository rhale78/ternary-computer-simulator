using System.Text;
using TernarySim.Isa;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.C;

namespace TernarySim.Toolchain.Tests.C;

/// <summary>Builds programs against a small library made for these tests.</summary>
public sealed class ProgramBuilderTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("terncc").FullName;

    public ProgramBuilderTests()
    {
        Write("crt0.asm", "_start: PUSH B\n PUSH A\n CALL main\n MOV B, A\n MOV A, 1\n INT 33\n .func fast\nfast: LD A, [SP+2]\n MUL A, A, 10\n RET\n .endfunc\n");
        Write("out.h", "#ifndef OUT_H\n#define OUT_H\nvoid putc(int c);\nvoid puts(char *s);\nint fast(int n);\n#endif\n");
        Write("out.c", "#include \"out.h\"\nstatic int count;\nvoid putc(int c) { count++; __out(99, c); }\nstatic void each(char *s) { while (*s) putc(*s++); }\nvoid puts(char *s) { each(s); }\n");
        Write("big.c", "int table[2000] = { 1 };\nint unwanted() { return table[5]; }\n");
        Write("needy.c", "#include \"out.h\"\nint needy() { puts(\"needy\"); return 4; }\n");
        Write("only.asm", " .func shout\nshout: MOV A, 33\n OUT 99, A\n RET\n .endfunc\n");
    }

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    private void Write(string name, string text)
    {
        File.WriteAllText(Path.Combine(_folder, name), text);
    }

    private AssemblyOutput Build(params (string Name, string Text)[] files)
    {
        return ProgramBuilder.Build([.. files.Select(file => new SourceText(file.Name, file.Text))], _folder);
    }

    private static string Run(AssemblyOutput built)
    {
        Assert.True(built.Success, string.Join('\n', built.Diagnostics));
        MiniCpu cpu = MiniCpu.Load(built.Program!, 5000, built.Symbols);
        StringBuilder output = new();
        cpu.PortWrite = (_, value) => output.Append((char)value);
        cpu.Interrupt = (machine, _) => machine.Stop(machine[Reg.B]);
        int exit = cpu.Run();
        return $"{output}={exit}";
    }

    [Fact]
    public void Adds_the_start_code_and_the_library_files_that_are_needed()
    {
        AssemblyOutput built = Build(("main.c", "#include <out.h>\nint main() { puts(\"hi\"); return fast(4); }"));
        Assert.Equal("hi=40", Run(built));
        Assert.True(built.Program!.Image.Length < 200, $"{built.Program.Image.Length} trytes: the unused library file must stay out");
        Assert.Null(built.Symbols!.Find("table"));
    }

    [Fact]
    public void Library_files_may_need_each_other_and_assembly()
    {
        Assert.Equal("needy!=4", Run(Build(("main.c", "int needy(); void shout(); int main() { int r = needy(); shout(); return r; }"))));
    }

    [Fact]
    public void Private_names_of_different_files_do_not_meet()
    {
        Assert.Equal("ab=6", Run(Build(
            ("main.c", "#include <out.h>\nstatic int count = 1; static void each() { putc('a'); count++; }\nint other(); int main() { each(); return count + other(); }"),
            ("other.c", "#include <out.h>\nstatic int count = 3; static void each() { putc('b'); count++; }\nint other() { each(); return count; }"))));
    }

    [Fact]
    public void A_program_can_replace_a_library_function()
    {
        Assert.Equal("*=0", Run(Build(("main.c", "#include <out.h>\nvoid puts(char *s) { putc('*'); }\nint main() { puts(\"hello\"); return 0; }"))));
    }

    /// <summary>The library is made with -O2. If putc were written inside puts there, this program would not get what it asks for.</summary>
    [Fact]
    public void The_library_uses_the_replacement_too()
    {
        Assert.Equal("bc=0", Run(Build(("main.c", "#include <out.h>\nvoid putc(int c) { __out(99, c + 1); }\nint main() { puts(\"ab\"); return 0; }"))));
    }

    [Fact]
    public void Assembly_sources_are_passed_through()
    {
        Assert.Equal("=9", Run(Build(("main.c", "int nine(); int main() { return nine(); }"), ("nine.asm", "nine: MOV A, 9\n RET\n"))));
    }

    [Fact]
    public void A_missing_function_is_reported_with_its_name()
    {
        AssemblyOutput built = Build(("main.c", "int nowhere(); int main() { return nowhere(); }"));
        Assert.False(built.Success);
        Assert.Contains(built.Diagnostics, item => item.IsError && item.Message.Contains("nowhere"));
    }

    [Fact]
    public void Errors_of_all_files_are_reported_together()
    {
        AssemblyOutput built = Build(("a.c", "int a() { return x; }"), ("b.c", "int b() { return y; }"));
        Assert.False(built.Success);
        Assert.Equal(["a.c", "b.c"], built.Diagnostics.Where(item => item.IsError).Select(item => item.File));
    }

    [Fact]
    public void Without_runtime_only_the_headers_are_used()
    {
        AssemblyOutput built = ProgramBuilder.Build(
            [new SourceText("start.asm", "_start: CALL begin\n HLT\n"), new SourceText("begin.c", "#include <out.h>\nvoid putc(int c) { __out(99, c); }\nvoid begin() { putc('k'); }")],
            _folder, new AssemblerOptions { AbsoluteBase = 0 }, withRuntime: false);
        Assert.True(built.Success, string.Join('\n', built.Diagnostics));
        Assert.Null(built.Symbols!.Find("puts"));
    }

    [Fact]
    public void A_changed_library_file_is_compiled_again()
    {
        (string, string) main = ("main.c", "int needy(); int main() { return needy(); }");
        Assert.Equal("needy=4", Run(Build(main)));
        Write("needy.c", "int needy() { return 5555; }\n");
        Assert.Equal("=5555", Run(Build(main)));
    }

    [Fact]
    public void The_whole_library_as_one_file()
    {
        CompilerOutput library = ProgramBuilder.CompileLibrary(_folder);
        Assert.True(library.Success);
        Assert.Contains("puts:", library.Assembly);
        Assert.Contains("shout:", library.Assembly);
        Assert.DoesNotContain("_start:", library.Assembly);
        CompilerOutput program = CProgram.Compile("int needy(); int main() { return needy(); }");
        AssemblyOutput built = Assembler.Assemble(
            [new SourceText("crt0.asm", File.ReadAllText(Path.Combine(_folder, "crt0.asm"))), new SourceText("main.asm", program.Assembly), new SourceText("LIBC.ASM", library.Assembly)],
            new AssemblerOptions());
        Assert.Equal("needy=4", Run(built));
    }

    [Fact]
    public void Lines_of_the_source_are_in_the_symbols()
    {
        AssemblyOutput built = Build(("main.c", "int main() {\n int a = __in(1);\n return a;\n}\n"));
        Assert.NotEmpty(built.Symbols!.OffsetsOfLine("main.c", 2));
    }
}
