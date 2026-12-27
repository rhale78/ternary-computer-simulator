using System.Text;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.C;

namespace TernarySim.Toolchain.Tests;

/// <summary>Short sources that ask for endless work or memory get a message instead.</summary>
public sealed class GrowthTests
{
    private const int Count = 60;

    private static string Numbered(int count, Func<int, string> line)
    {
        StringBuilder text = new();
        for (int i = 1; i <= count; i++)
        {
            text.Append(line(i)).Append('\n');
        }
        return text.ToString();
    }

    public static TheoryData<string> Shapes => [.. Sources.Keys];

    private static readonly Dictionary<string, (string Kind, string Text, string Message)> Sources = new()
    {
        ["macros that double"] = ("c", "#define A0 1+1\n" + Numbered(Count, i => $"#define A{i} A{i - 1}+A{i - 1}") + $"int a = A{Count};", "macros make more than"),
        ["macros that double their argument"] = ("c", Numbered(Count, i => $"#define F{i}(x) {(i == 1 ? "x x" : $"F{i - 1}(x) F{i - 1}(x)")}") + $"int a = F{Count}(1);", "macros make more than"),
        ["names that double"] = ("c", "#define P(x) x##x\n#define Q(x) P(x)\n#define A0 aaaaaaaa\n" + Numbered(Count, i => $"#define A{i} Q(A{i - 1})") + $"int A{Count};", "macros make more than"),
        ["text that doubles"] = ("c", "#define S(x) #x #x\n#define Q(x) S(x)\n#define A0 aaaaaaaa\n" + Numbered(Count, i => $"#define A{i} Q(A{i - 1})") + $"char *a = A{Count};", "macros make more than"),
        ["one large function"] = ("c", "int g(int a);\nint f(int a) {\n" + Numbered(20_000, _ => "a = a * 5 + g(a);") + "return a; }", "is too large"),
        ["one large function, not optimised"] = ("c0", "int g(int a);\nint f(int a) {\n" + Numbered(20_000, _ => "a = a * 5 + g(a);") + "return a; }", "is too large"),
        ["struct members that double"] = ("c", "typedef struct { int a; } t0;\n" + Numbered(Count, i => $"typedef struct {{ t{i - 1}; t{i - 1}; }} t{i};") + $"int f(t{Count} *p) {{ return p->b; }}", ""),
        ["assembler macros that double"] = ("asm", ".macro M0\nNOP\n.endm\n" + Numbered(30, i => $".macro M{i}\nM{i - 1}\nM{i - 1}\n.endm") + "_start: M30\n", "characters of assembly"),
        ["assembler arguments that double"] = ("asm", ".macro M0 a\n.tryte \\a\n.endm\n" + Numbered(30, i => $".macro M{i} a\nM{i - 1} \\a+\\a+\\a+\\a\n.endm") + "_start: M30 1\n", "characters of assembly"),
        ["constants that double"] = ("asm", "_start: NOP\nend: MOV A, a150\n.equ a0, end-end\n" + Numbered(150, i => $".equ a{i}, a{i - 1}+a{i - 1}"), "steps"),
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void A_short_source_cannot_ask_for_endless_work(string shape)
    {
        (string kind, string text, string expected) = Sources[shape];
        Assert.Contains(expected, CompileInChild.Run(kind, text));
    }

    /// <summary>
    /// The loop optimizer looks at every loop several times. Each look used to go through the whole function: 500 loops took 37 times the work
    /// of 125 and 31 seconds of processor time. Now it is 8 times and 4 seconds.
    /// </summary>
    /// <remarks>2026-12-26: measured as work of a process of its own. It was time on the clock before, which a busy computer stretches.</remarks>
    [Fact]
    public void Hundreds_of_loops_in_one_function_are_no_trouble()
    {
        double few = WorkFor(125);
        double many = WorkFor(500);
        Assert.True(many < 18 * few, $"125 loops took {few:0.00} s of processor time, 500 took {many:0.00} s.");
        Assert.True(many < 16, $"500 loops took {many:0.0} s of processor time.");
    }

    private static double WorkFor(int loops)
    {
        string text = "int a[20], b[20];\nint f(int n) {\nint s = 0;\n" + Numbered(loops, i => $"for (int i = 0; i < n; i++) a[i] += b[i] * {(i % 5) + 1} + s;\ns += a[{i % 9}];") + "return s;\n}\n";
        (string messages, TimeSpan time) = CompileInChild.Measure("c", text);
        Assert.Equal("", messages);
        return time.TotalSeconds;
    }

    [Fact]
    public void Files_that_include_themselves_twice_stop()
    {
        SourceText again = new("again.h", "#include \"again.h\"\n#include \"again.h\"\n");
        CompilerOutput c = TernCompiler.Compile(new SourceText("a.c", again.Text), new CompilerOptions { Include = (_, _) => again });
        Assert.Contains(c.Diagnostics, message => message.Message.Contains("include"));
        SourceText assembly = new("again.asm", ".include \"again.asm\"\n.include \"again.asm\"\n");
        AssemblyOutput asm = Assembler.Assemble([assembly], new AssemblerOptions { Include = (_, _) => assembly });
        Assert.False(asm.Success);
    }

    [Fact]
    public void Work_can_be_stopped_from_outside()
    {
        using CancellationTokenSource stop = new();
        stop.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => TernCompiler.Compile(new SourceText("a.c", "int f() { return 1; }"), new CompilerOptions { Stop = stop.Token }));
        Assert.ThrowsAny<OperationCanceledException>(() => Assembler.Assemble([new SourceText("a.asm", "_start: NOP")], new AssemblerOptions { Stop = stop.Token }));
        Assert.ThrowsAny<OperationCanceledException>(() => ProgramBuilder.Build([new SourceText("a.c", "int main() { return 1; }")], ".", new AssemblerOptions { Stop = stop.Token }, false));
    }
}
