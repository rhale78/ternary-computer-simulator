using System.Text;
using TernarySim.Toolchain.C;

namespace TernarySim.Toolchain.Tests;

/// <summary>Sources that are nested without sense get a message or a program, but never end the process.</summary>
public sealed class NestingTests
{
    private const int Deep = 100_000;

    private static string Times(int count, string text)
    {
        return new StringBuilder(text.Length * count).Insert(0, text, count).ToString();
    }

    private static string Numbered(int count, Func<int, string> line)
    {
        StringBuilder text = new();
        for (int i = 1; i <= count; i++)
        {
            text.Append(line(i)).Append('\n');
        }
        return text.ToString();
    }

    private static string InFunction(string body)
    {
        return "int g(int a);\nint f(int a, int *p) {\n" + body + "\nreturn a; }\n";
    }

    public static TheoryData<string> CShapes => [.. C.Keys];

    private static readonly Dictionary<string, Func<int, string>> C = new()
    {
        ["parentheses"] = n => InFunction("a = " + Times(n, "(") + "a" + Times(n, ")") + ";"),
        ["minus"] = n => InFunction("a = " + Times(n, "- ") + "a;"),
        ["not"] = n => InFunction("a = " + Times(n, "!") + "a;"),
        ["casts"] = n => InFunction("a = " + Times(n, "(int)") + "a;"),
        ["sizeof"] = n => InFunction("a = " + Times(n, "sizeof ") + "a;"),
        ["sum"] = n => InFunction("a = a" + Times(n, " + g(a)") + ";"),
        ["plain sum"] = n => InFunction("a = a" + Times(n, " + a") + ";"),
        ["and"] = n => InFunction("if (a" + Times(n, " && a") + ") { a = 1; }"),
        ["comma"] = n => InFunction("a = 1" + Times(n, ", a = 1") + ";"),
        ["assignment"] = n => InFunction(Times(n, "a = ") + "1;"),
        ["choice"] = n => InFunction("a = " + Times(n, "a ? 1 : ") + "2;"),
        ["choice in the middle"] = n => InFunction("a = " + Times(n, "a ? ") + "2" + Times(n, " : 1") + ";"),
        ["calls"] = n => InFunction("a = " + Times(n, "g(") + "a" + Times(n, ")") + ";"),
        ["index"] = n => InFunction("a = " + Times(n, "p[") + "0" + Times(n, "]") + ";"),
        ["blocks"] = n => InFunction(Times(n, "{") + Times(n, "}")),
        ["if"] = n => InFunction(Times(n, "if (a) ") + "a = 1;"),
        ["else if"] = n => InFunction("if (a) { a = 1; } " + Times(n, "else if (a) { a = 2; } ")),
        ["while"] = n => InFunction(Times(n, "while (a) ") + "a = 1;"),
        ["switch"] = n => InFunction(Times(n, "switch (a) ") + "a = 1;"),
        ["cases"] = n => InFunction("switch (a) {" + Numbered(n / 10, i => $"case {i}:") + "a = 1; }"),
        ["labels"] = n => InFunction(Numbered(n / 10, i => $"l{i}:") + "a = 1;"),
        ["many ifs"] = n => InFunction(Times(n / 50, "if (a) { a = g(a); }\n")),
        ["pointers"] = n => "int " + Times(n, "*") + "p;\nint " + Times(n, "*") + "p;",
        ["arrays"] = n => "int p" + Times(n, "[1]") + ";",
        ["declarator"] = n => "int " + Times(n, "(") + "p" + Times(n, ")") + ";",
        ["small declarator"] = _ => "int " + Times(60, "(") + "p" + Times(60, ")") + ";",
        ["function types"] = n => "int " + Times(n / 10, "(*") + "p" + Times(n / 10, ")(int)") + ";",
        ["parameter types"] = n => "int p" + Times(n, "(int (*q)") + Times(n, ")") + ";",
        ["structs"] = n => Times(n, "struct { ") + "int a; " + Times(n, "} b; "),
        ["unnamed structs"] = n => "struct s { " + Times(n, "struct { ") + "int a; " + Times(n, "}; ") + "} x;\nint f() { return x.a + x.zz; }",
        ["initialiser"] = n => "int a = " + Times(n, "{") + "1" + Times(n, "}") + ";",
        ["typedefs that double"] = _ => "typedef int t0(int);\n" + Numbered(60, i => $"typedef int t{i}(t{i - 1} *a, t{i - 1} *b);") + "t60 x; int x;",
        ["#if parentheses"] = n => "#if " + Times(n, "(") + "1" + Times(n, ")") + "\nint a;\n#endif\n",
        ["#if not"] = n => "#if " + Times(n, "!") + "1\nint a;\n#endif\n",
        ["macro in macro"] = n => "#define F(x) x\nint a = " + Times(n, "F(") + "1" + Times(n, ")") + ";",
        ["macro chain"] = n => "#define A0 1\n" + Numbered(n / 50, i => $"#define A{i} A{i - 1}") + $"int a = A{n / 50};",
    };

    [Theory]
    [MemberData(nameof(CShapes))]
    public void Deep_C_gets_an_answer(string shape)
    {
        string source = C[shape](Deep);
        CompileInChild.Run("c", source);
        CompileInChild.Run("c0", source);
    }

    public static TheoryData<string> AssemblyShapes => [.. Assembly.Keys];

    private static readonly Dictionary<string, string> Assembly = new()
    {
        ["parentheses"] = "_start: MOV A, " + Times(Deep, "(") + "1" + Times(Deep, ")"),
        ["minus"] = "_start: MOV A, " + Times(Deep, "-") + "1",
        ["sum"] = "_start: MOV A, 1" + Times(Deep, "+_start-_start"),
        ["constant chain"] = "_start: MOV A, a" + Deep + "\n.equ a0, 1\n" + Numbered(Deep, i => $".equ a{i}, a{i - 1}"),
        ["constants that double"] = "_start: NOP\nend: MOV A, a150\n.equ a0, end-end\n" + Numbered(150, i => $".equ a{i}, a{i - 1}+a{i - 1}"),
        ["macro in itself"] = ".macro M\nM\n.endm\n_start: M\n",
    };

    [Theory]
    [MemberData(nameof(AssemblyShapes))]
    public void Deep_assembly_gets_an_answer(string shape)
    {
        CompileInChild.Run("asm", Assembly[shape]);
    }

    [Theory]
    [InlineData("parentheses", "more than 1000 things are nested inside each other here")]
    [InlineData("blocks", "more than 1000 things are nested inside each other here")]
    [InlineData("declarator", "more than 1000 things are nested inside each other here")]
    [InlineData("pointers", "this type is made of more than 1000 others")]
    [InlineData("sum", "function 'f' uses too many values at the same time")]
    public void The_message_names_the_limit_and_the_place(string shape, string expected)
    {
        CompilerOutput output = TernCompiler.Compile(new SourceText("deep.c", C[shape](2000)), new CompilerOptions());
        Assert.False(output.Success);
        Diagnostic only = Assert.Single(output.Diagnostics, message => message.IsError);
        Assert.Contains(expected, only.Message);
        Assert.Equal("deep.c", only.File);
        Assert.InRange(only.Line, 1, 3);
    }

    [Theory]
    [InlineData("parentheses", 900)]
    [InlineData("calls", 300)]
    [InlineData("blocks", 900)]
    [InlineData("if", 200)]
    [InlineData("else if", 1500)]
    [InlineData("cases", 20_000)]
    [InlineData("sum", 100)]
    [InlineData("plain sum", 1500)]
    [InlineData("choice", 300)]
    public void Generous_nesting_still_compiles(string shape, int count)
    {
        foreach (bool optimize in (bool[])[true, false])
        {
            CompilerOutput output = TernCompiler.Compile(new SourceText("deep.c", C[shape](count)), new CompilerOptions { Optimize = optimize });
            Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        }
    }
}
