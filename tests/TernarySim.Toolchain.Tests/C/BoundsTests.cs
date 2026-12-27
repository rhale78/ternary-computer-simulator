using TernarySim.Isa;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.C;

namespace TernarySim.Toolchain.Tests.C;

/// <summary>Index checks: CC /B. What is checked, what is not, and how a program switches it off.</summary>
public sealed class BoundsTests
{
    /// <summary>Instead of the library: says what the check found, and ends the program.</summary>
    private const string Failed = """
        void __bad_index(int index, int size, int line, char *file) {
            puts(file); putc('('); putn(line); puts("): "); putn(index); putc('/'); putn(size);
            __syscall(1, 1);
        }

        """;

    private static readonly int FirstLine = (CProgram.Prelude + Failed).Count(c => c == '\n') + 1;

    private static CompilerOutput Compile(string text, bool optimize = true, bool checks = true)
    {
        return TernCompiler.Compile(new SourceText("test.c", CProgram.Prelude + Failed + text), new CompilerOptions { Optimize = optimize, Bounds = checks });
    }

    private static CProgram.Result Run(string text, bool optimize, bool checks = true)
    {
        CompilerOutput compiled = Compile(text, optimize, checks);
        Assert.True(compiled.Success, string.Join('\n', compiled.Diagnostics));
        return CProgram.RunAssembly(compiled.Assembly);
    }

    private static void Expect(string output, int code, string text)
    {
        foreach (bool optimize in (bool[])[false, true])
        {
            CProgram.Result result = Run(text, optimize);
            Assert.Equal((output, code), (result.Output, result.ExitCode));
        }
    }

    /// <summary>The program with this body stops: index / number of elements.</summary>
    private static void Stops(string index, string text)
    {
        Expect($"test.c({FirstLine + text[..text.IndexOf("/*!*/", StringComparison.Ordinal)].Count(c => c == '\n')}): {index}", 1, text);
    }

    [Theory]
    [InlineData("10/10", "int a[10]; int main() { int i = 10;\n return /*!*/ a[i]; }")]
    [InlineData("-1/10", "int a[10]; int main(int n) { a[/*!*/ n - 1 - n] = 5; return 0; }")]
    [InlineData("3/3", "int main(int n) { char a[3]; int i; for (i = 0; i < 9; i++) {\n a[i] = 1; /*!*/ }\n return 0; }")]
    [InlineData("4/4", "struct s { int a; int t[4]; int b; } v; int f(struct s *p, int i) { return p->t[i]; /*!*/ }\nint main() { return f(&v, 3) + f(&v, 4); }")]
    [InlineData("4/4", "int m[3][4]; int f(int i, int k) { return m[i][k]; /*!*/ }\nint main() { return f(2, 3) + f(0, 4); }")]
    [InlineData("3/3", "int m[3][4]; int f(int i, int k) { return m[i][k]; /*!*/ }\nint main() { return f(2, 3) + f(3, 0); }")]
    [InlineData("6/6", "int f(int i) { return \"hello\"[i]; /*!*/ }\nint main() { return f(5) + f(6); }")]
    [InlineData("5/5", "int a[5]; int f(int i) { return i[a]; /*!*/ }\nint main() { return f(4) + f(5); }")]
    [InlineData("5/5", "int a[5]; int f(int i) { return ++a[i]; /*!*/ }\nint main() { return f(4) + f(5); }")]
    [InlineData("5/5", "extern int a[5]; int f(int i) { a[i] += 3; /*!*/ return 0; }\nint main() { return f(4) + f(5); } int a[5];")]
    [InlineData("6/5", "int a[5]; int *f(int i) { return &a[i]; /*!*/ }\nint main() { return f(5) - a + *f(6); }")]
    [InlineData("5/5", "struct p { int x; int y; } a[5]; int *f(int i) { return &a[i].y; /*!*/ }\nint main() { f(4); f(5); return 0; }")]
    [InlineData("7/2", "int a[2]; int next() { return 7; } int main() { a[next()] = next(); /*!*/ return 0; }")]
    [InlineData("9/5", "int a[5]; int main() { char c = 9; int x = 3; return x + a[c] * x; /*!*/ }")]
    public void WrongIndexStopsTheProgram(string index, string text)
    {
        Stops(index, text);
    }

    [Theory]
    [InlineData("int a[10]; int main() { int i; for (i = 0; i < 10; i++) { a[i] = i; } show(a[9]); show(&a[i] - a); return 0; }", "9 10 ")]
    // Memory whose size the compiler cannot know: parameters, pointers, sums.
    [InlineData("int a[10]; int f(int *p, int i) { return p[i]; } int main() { a[3] = 7; show(f(a + 5, -2)); show(*(a + 3)); return 0; }", "7 7 ")]
    [InlineData("int a[10]; int f(int p[2], int i) { return p[i]; } int main() { a[3] = 7; show(f(a, 3)); return 0; }", "7 ")]
    // An array of one at the end of a struct stands for as many as there is memory for.
    [InlineData("struct s { int n; char t[1]; }; char room[20]; int main() { struct s *p = (struct s *)room; int i = 5; p->t[i] = 4; show(room[7]); return 0; }", "4 ")]
    [InlineData("int a[3]; int main() { int i = 9; int ok = i < 3 && a[i]; show(ok); show(i < 3 ? a[i] : 8); i < 3 && a[i]; return 0; }", "0 8 ")]
    [InlineData("int a[3]; int main() { show(sizeof(a[7])); show(sizeof a / sizeof a[0]); return 0; }", "2 3 ")]
    [InlineData("int a[3]; int main() { int *end = &a[3]; int *last = &(a[3]); show(end - a); show(last - a); return 0; }", "3 3 ")]
    public void RightIndexAndUnknownSizePass(string text, string output)
    {
        Expect(output, 0, text);
    }

    [Theory]
    [InlineData("int a[10];\nint main() { return a[10]; }", 1, "index 10 is outside of the array: it has 10 elements, 0 to 9")]
    [InlineData("int a[10];\nint main() { return a[-1]; }", 1, "index -1 is outside of the array: it has 10 elements, 0 to 9")]
    [InlineData("int a[10];\nint main() { return *&a[11]; }", 1, "index 11 is outside of the array: it has 10 elements, 0 to 9")]
    [InlineData("int a[10];\nint main() { int *p = &a[10] + a[10]; return *p; }", 1, "index 10 is outside of the array: it has 10 elements, 0 to 9")]
    [InlineData("int a[1];\nint *p = &a[2];", 1, "index 2 is outside of the array: it has 1 element, 0")]
    [InlineData("int m[2][3];\nint main() {\n return m[1][3]; }", 2, "index 3 is outside of the array: it has 3 elements, 0 to 2")]
    [InlineData("struct p { int x; int y; } a[3];\nint main() { int *p = &a[3].x; return *p; }", 1, "index 3 is outside of the array: it has 3 elements, 0 to 2")]
    public void WrongConstantIndexIsAMistake(string text, int line, string message)
    {
        CompilerOutput output = Compile(text);
        Diagnostic mistake = Assert.Single(output.Diagnostics);
        Assert.Equal((FirstLine + line, true, message), (mistake.Line, mistake.IsError, mistake.Message));
        Assert.DoesNotContain(Compile(text, checks: false).Diagnostics, item => item.IsError);
    }

    [Theory]
    [InlineData("int f(int i) {\n#pragma bounds off\n int x = a[i];\n#pragma bounds on\n return x; }", 1)]
    [InlineData("#pragma bounds off function\nint f(int i) { return a[i]; }", 1)]
    [InlineData("int f(int i) { return UNCHECKED(a[i]); }", 1)]
    [InlineData("int f(int i) { UNCHECKED(a[i]) = 3; return UNCHECKED(a[i]); }", 2)]
    [InlineData("#define GET(i) a[i]\nint f(int i) {\n#pragma bounds off\n return GET(i);\n#pragma bounds on\n }", 1)]
    [InlineData("#pragma bounds off\n#pragma bounds off\nint f(int i) { return a[i]; }\n#pragma bounds on\n", 1)]
    public void TheSourceSwitchesChecksOff(string function, int places)
    {
        string text = "int a[5]; int room[9];\n" + function + "\nint main() { f(6); return 0; }\n";
        Expect("", 0, text);
        CompilerOutput output = Compile(text);
        Assert.Equal(places, output.BoundsOff);
        // The next function is checked again.
        Expect($"test.c({FirstLine + text.Count(c => c == '\n') + 1}): 6/5", 1, text.Replace("f(6)", "g(6)").Replace("int main", "int g(int);\nint main") + "int g(int i) { return a[i]; }");
    }

    [Fact]
    public void SwitchedOffInAnIncludedFileEndsWithIt()
    {
        IncludeLoader files = (_, _) => new SourceText("quick.h", "#pragma bounds off\nint a[3];\nstatic int get(int i) { return a[i]; }\n");
        CompilerOutput output = TernCompiler.Compile(new SourceText("test.c", "#include \"quick.h\"\nint f(int i) { return a[i]; }\nint g(int i) { return get(i); }"),
            new CompilerOptions { Bounds = true, Include = files });
        Assert.Equal(1, output.BoundsOff);
        Assert.Single(output.Assembly.Split('\n'), line => line.Contains("CALL") && line.Contains("__bounds"));
    }

    [Theory]
    [InlineData("#pragma bounds maybe\nint a;", "#pragma bounds takes on, off or off function")]
    [InlineData("int a;\n#pragma bounds off function\n", "no function follows this #pragma bounds off function")]
    public void SaysWhatIsWrongWithAPragma(string text, string message)
    {
        Assert.Equal(message, Assert.Single(Compile(text).Diagnostics).Message);
    }

    /// <summary>Without the switch there is not one tryte more, whatever the source says about checks.</summary>
    [Fact]
    public void WithoutTheSwitchNothingChanges()
    {
        const string Plain = "int a[5];\n\nint f(int i) { return a[i]; }\n\nint main() { return f(6); }";
        const string Marked = "int a[5];\n#pragma bounds off\nint f(int i) { return UNCHECKED(a[i]); }\n#pragma bounds on\nint main() { return f(6); }";
        string code = Compile(Plain, checks: false).Assembly;
        Assert.DoesNotContain("__bounds", code);
        static string Code(string text)
        {
            return string.Join('\n', text.Split('\n').Where(line => !line.StartsWith(';')));
        }
        Assert.Equal(Code(code), Code(Compile(Marked, checks: false).Assembly));
        Assert.Equal(0, Compile(Marked, checks: false).BoundsOff);
    }

    [Fact]
    public void TheSameIndexIsCheckedOnce()
    {
        CompilerOutput output = Compile("struct p { int x; int y; } a[5]; int f(int i) { a[i].x = a[i].y; a[i].y = 0; return a[i].x + a[2].y; }");
        string function = output.Assembly[output.Assembly.IndexOf(".func f\n", StringComparison.Ordinal)..];
        Assert.Single(function.Split('\n'), line => line.Contains("CALL") && line.Contains("__bounds"));
    }
}
