using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.C;
using TernarySim.Toolchain.Formats;
using Xunit;

namespace TernarySim.SystemImage.Tests.Native;

/// <summary>CC /B on the machine: the same checks, messages and switches as in the compiler on the host.</summary>
public sealed class CheckedCompilerTests
{
    private const string Headers = "#include <stdio.h>\n#include <stdlib.h>\n#include <string.h>\n";

    private static NativeMachine With(string text, out NativeRun compiler, params string[] switches)
    {
        NativeMachine machine = NativeTools.Machine(true);
        machine.Write("T.C", text);
        compiler = machine.Run(NativeTools.Cc, [.. switches, "T.C"]);
        return machine;
    }

    /// <summary>What a program does that was built with checks. Both compilers have to agree on it.</summary>
    private static (string Output, int Code) Run(string text)
    {
        AssemblyOutput host = ProgramBuilder.Build([new SourceText("T.C", text)], NativeTools.LibFolder, checks: _ => true);
        Assert.True(host.Success, string.Join('\n', host.Diagnostics));
        NativeMachine machine = With(text, out NativeRun compiler, "/B");
        Assert.True(compiler.ExitCode == 0, compiler.Output);
        Assert.True(ExecutableFile.Parse(machine.Read("T.EXE")).IsChecked);
        machine.Write("HOST.EXE", host.Program!.ToTrytes());
        NativeRun expected = machine.Run("HOST.EXE", "one");
        NativeRun actual = machine.Run("T.EXE", "one");
        Assert.Equal((expected.Output, expected.ExitCode), (actual.Output, actual.ExitCode));
        return (actual.Output, actual.ExitCode);
    }

    [Theory]
    [InlineData("10 is outside of the array: it has 10 elements, 0 to 9", "int a[10]; int main(int n, char **v) { int i = 8 + n;\n return /*!*/ a[i]; }")]
    [InlineData("-1 is outside of the array: it has 10 elements, 0 to 9", "int a[10]; int main(int n, char **v) { a[/*!*/ n - 3] = 5; return 0; }")]
    [InlineData("3 is outside of the array: it has 3 elements, 0 to 2", "int main(void) { char a[3]; int i; for (i = 0; i < 9; i++) {\n a[i] = 1; /*!*/ }\n return a[0]; }")]
    [InlineData("4 is outside of the array: it has 4 elements, 0 to 3", "struct s { int a; int t[4]; int b; } v; int f(struct s *p, int i) { return p->t[i]; /*!*/ }\nint main(void) { return f(&v, 3) + f(&v, 4); }")]
    [InlineData("4 is outside of the array: it has 4 elements, 0 to 3", "int m[3][4]; int f(int i, int k) { return m[i][k]; /*!*/ }\nint main(void) { return f(2, 3) + f(0, 4); }")]
    [InlineData("3 is outside of the array: it has 3 elements, 0 to 2", "int m[3][4]; int f(int i, int k) { return m[i][k]; /*!*/ }\nint main(void) { return f(2, 3) + f(3, 0); }")]
    [InlineData("6 is outside of the array: it has 6 elements, 0 to 5", "int f(int i) { return \"hello\"[i]; /*!*/ }\nint main(void) { return f(5) + f(6); }")]
    [InlineData("5 is outside of the array: it has 5 elements, 0 to 4", "int a[5]; int f(int i) { return i[a]; /*!*/ }\nint main(void) { return f(4) + f(5); }")]
    [InlineData("5 is outside of the array: it has 5 elements, 0 to 4", "int a[5]; int f(int i) { return ++a[i]; /*!*/ }\nint main(void) { return f(4) + f(5); }")]
    [InlineData("5 is outside of the array: it has 5 elements, 0 to 4", "extern int a[5]; int f(int i) { a[i] += 3; /*!*/ return 0; }\nint main(void) { return f(4) + f(5); } int a[5];")]
    [InlineData("6 is outside of the array: it has 5 elements, 0 to 4", "int a[5]; int *f(int i) { return &a[i]; /*!*/ }\nint main(void) { return f(5) - a + *f(6); }")]
    [InlineData("5 is outside of the array: it has 5 elements, 0 to 4", "struct p { int x; int y; } a[5]; int *f(int i) { return &a[i].y; /*!*/ }\nint main(void) { f(4); f(5); return 0; }")]
    [InlineData("7 is outside of the array: it has 2 elements, 0 to 1", "int a[2]; int next(void) { return 7; } int main(void) { a[next()] = next(); /*!*/ return 0; }")]
    [InlineData("9 is outside of the array: it has 5 elements, 0 to 4", "int a[5]; int main(void) { char c = 9; int x = 3; return x + a[c] * x; /*!*/ }")]
    [InlineData("2 is outside of the array: it has 1 element, 0", "int a[1]; int f(int i) { return a[i]; /*!*/ }\nint main(void) { return f(2); }")]
    public void WrongIndexStopsTheProgram(string index, string text)
    {
        int line = 4 + text[..text.IndexOf("/*!*/", StringComparison.Ordinal)].Count(c => c == '\n');
        Assert.Equal(($"T.C({line}): index {index}\n", 1), Run(Headers + text));
    }

    [Theory]
    [InlineData("int a[10]; int main(void) { int i; for (i = 0; i < 10; i++) { a[i] = i; } printf(\"%d %d\", a[9], &a[i] - a); return 0; }", "9 10")]
    [InlineData("int a[10]; int f(int *p, int i) { return p[i]; } int main(void) { a[3] = 7; printf(\"%d %d\", f(a + 5, -2), *(a + 3)); return 0; }", "7 7")]
    [InlineData("int a[10]; int f(int p[2], int i) { return p[i]; } int main(void) { a[3] = 7; printf(\"%d\", f(a, 3)); return 0; }", "7")]
    [InlineData("struct s { int n; char t[1]; }; char room[20]; int main(void) { struct s *p = (struct s *)room; int i = 5; p->t[i] = 4; printf(\"%d\", room[7]); return 0; }", "4")]
    [InlineData("int a[3]; int main(void) { int i = 9; int ok = i < 3 && a[i]; printf(\"%d %d\", ok, i < 3 ? a[i] : 8); return 0; }", "0 8")]
    [InlineData("int a[3]; int main(void) { printf(\"%d %d\", sizeof(a[7]), sizeof a / sizeof a[0]); return 0; }", "2 3")]
    [InlineData("int a[3]; int main(void) { int *end = &a[3]; int *last = &(a[3]); printf(\"%d %d\", end - a, last - a); return 0; }", "3 3")]
    // Many values wait in registers and on the stack while an index is looked at.
    [InlineData("int a[9]; int w(int x) { return (x % 9 + 9) % 9; } int f(int x) { return a[x] = x; } int main(void) { int i; int s = 0; for (i = 0; i < 9; i++) { s = s * 2 + (a[i] + (f(i) - a[f(8 - i)] * (i + a[w(a[i])]))) % 100; a[w(a[i])] += a[i]--; } printf(\"%d %d %d\", s, a[0], a[8]); return 0; }", null)]
    public void RightIndexAndUnknownSizePass(string text, string? output)
    {
        (string actual, int code) = Run(Headers + text);
        Assert.Equal((output ?? actual, 0), (actual, code));
        Assert.NotEqual("", actual);
    }

    [Theory]
    [InlineData("int a[10];\nint main() { return a[10]; }")]
    [InlineData("int a[10];\nint main() { return a[-1]; }")]
    [InlineData("int a[10];\nint main() { return *&a[11]; }")]
    [InlineData("int a[10];\nint main() { int *p = &a[10] + a[10]; return *p; }")]
    [InlineData("int a[1];\nint *p = &a[2];")]
    [InlineData("int m[2][3];\nint main() {\n return m[1][3]; }")]
    [InlineData("struct p { int x; int y; } a[3];\nint main() { int *p = &a[3].x; return *p; }")]
    [InlineData("int a[3];\nint main() { if (a[3]) {\n a[4] = 1; }\n return a[5]; }")]
    [InlineData("#pragma bounds maybe\nint a;")]
    [InlineData("int a;\n#pragma bounds off function\n")]
    public void MistakesAreTheSameAsOnTheHost(string text)
    {
        CompilerOutput host = TernCompiler.Compile(new SourceText("T.C", text), new CompilerOptions { UnitName = "t", Bounds = true });
        Assert.NotEmpty(host.Diagnostics);
        With(text, out NativeRun native, "-B", "-S");
        Assert.Equal(host.Diagnostics.Select(item => (item.Line, item.IsError, item.Message)).Order(), NativeTools.Messages(native.Output).Order());
    }

    [Theory]
    [InlineData("int f(int i) {\n#pragma bounds off\n int x = a[i];\n#pragma bounds on\n return x; }", 1)]
    [InlineData("#pragma bounds off function\nint f(int i) { return a[i]; }", 1)]
    [InlineData("int f(int i) { UNCHECKED(a[i]) = 3; return UNCHECKED(a[i]); }", 2)]
    [InlineData("#define GET(i) a[i]\nint f(int i) {\n#pragma bounds off\n return GET(i);\n#pragma bounds on\n }", 1)]
    [InlineData("#pragma bounds off\n#pragma bounds off\nint f(int i) { return a[i]; }\n#pragma bounds on\n", 1)]
    public void TheSourceSwitchesChecksOff(string function, int places)
    {
        string text = ("struct { int a[5]; int room[9]; } v;\n" + function + "\nint g(int i) { return a[i]; }\nint main(void) { f(6); return g(5); }\n").Replace("a[i]", "v.a[i]");
        Assert.Equal(1, Run(text).Code);
        With(text, out NativeRun compiler, "/B");
        Assert.Contains($"CC: index checks are switched off in {places} place{(places == 1 ? "" : "s")}.", compiler.Output);
        NativeMachine unchecked_ = With(text.Replace("g(5)", "0"), out _, "/B");
        Assert.Equal(0, unchecked_.Run("T.EXE").ExitCode);
    }

    [Fact]
    public void AnIncludedFileSwitchesOnlyItselfOff()
    {
        NativeMachine machine = NativeTools.Machine(true);
        machine.Write("QUICK.H", "#pragma bounds off\nint a[3];\nstatic int get(int i) { return a[i]; }\n");
        machine.Write("T.C", "#include \"quick.h\"\nint f(int i) { return a[i]; }\nint main(int n, char **v) { get(4); return f(n + 2); }");
        NativeRun compiler = machine.Run(NativeTools.Cc, "/B", "T.C");
        Assert.True(compiler.ExitCode == 0, compiler.Output);
        Assert.Equal("T.C(2): index 3 is outside of the array: it has 3 elements, 0 to 2\n", machine.Run("T.EXE").Output);
    }

    /// <summary>A mistake in a header is told with the name of the header, and two sources do not get into each other's way.</summary>
    [Fact]
    public void EveryFileHasItsOwnName()
    {
        NativeMachine machine = NativeTools.Machine(true);
        machine.Write("GET.H", "extern int a[3];\nstatic int get(int i) { return a[i]; }\n");
        machine.Write("ONE.C", "#include \"get.h\"\nint two(int);\nint main(int n, char **v) { return n == 1 ? get(3) : n == 2 ? two(4) : a[n]; }");
        machine.Write("TWO.C", "#include \"get.h\"\nint a[3]; int two(int i) {\n\n return i == 4 ? a[i] : get(i); }");
        NativeRun compiler = machine.Run(NativeTools.Cc, "/B", "ONE.C", "TWO.C");
        Assert.True(compiler.ExitCode == 0, compiler.Output);
        Assert.StartsWith("GET.H(2): index 3 ", machine.Run("ONE.EXE").Output, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("TWO.C(4): index 4 ", machine.Run("ONE.EXE", "x").Output);
        Assert.StartsWith("ONE.C(3): index 3 ", machine.Run("ONE.EXE", "x", "y").Output);
    }

    [Theory]
    [InlineData("char *a = malloc(20); a[20] = 0; free(a);", "was written behind its end")]
    [InlineData("char *a = malloc(20); free(a); free(a);", "a block was freed twice")]
    [InlineData("char *a = strdup(\"abc\"); a[-1] = 5;", "was written before its start")]
    public void TheHeapIsCheckedToo(string body, string message)
    {
        foreach (string[] switches in (string[][])[["/B"], []])
        {
            string header = switches.Length == 0 ? "#include <heap.h>\n" : "";
            NativeMachine machine = With(Headers + header + "int main(void) { " + body + " return 0; }", out NativeRun compiler, switches);
            Assert.True(compiler.ExitCode == 0, compiler.Output);
            NativeRun run = machine.Run("T.EXE");
            Assert.Contains(message, run.Output);
            Assert.Equal(1, run.ExitCode);
            Assert.Equal(switches.Length > 0, ExecutableFile.Parse(machine.Read("T.EXE")).IsChecked);
        }
    }

    [Fact]
    public void WithoutTheSwitchNothingChanges()
    {
        const string Plain = "int a[5];\n\nint f(int i) { return a[i]; }\n\nint main(void) { return f(6); }";
        const string Marked = "int a[5];\n#pragma bounds off\nint f(int i) { return UNCHECKED(a[i]); }\n#pragma bounds on\nint main(void) { return f(6); }";
        byte[] plain = Bytes(Plain);
        Assert.Equal(plain, Bytes(Marked));
        byte[] Bytes(string text)
        {
            NativeMachine machine = With(text, out NativeRun compiler);
            Assert.Equal((0, "T.EXE: 145 trytes\n"), (compiler.ExitCode, compiler.Output));
            ExecutableFile program = ExecutableFile.Parse(machine.Read("T.EXE"));
            Assert.False(program.IsChecked);
            return [.. program.ToTrytes().SelectMany(tryte => BitConverter.GetBytes((int)tryte))];
        }
    }
}
