using TernarySim.Toolchain.C;

namespace TernarySim.Toolchain.Tests.C;

public class DiagnosticTests
{
    private static string Report(string text)
    {
        CompilerOutput output = CProgram.Compile(text);
        return string.Join('\n', output.Diagnostics);
    }

    [Theory]
    [InlineData("int f() { return x; }", "test.c(1): error: 'x' is not declared")]
    [InlineData("int f() { return g(1); }", "test.c(1): error: function 'g' is not declared; add its #include or a prototype such as int g(int x);")]
    [InlineData("\nunsigned int n;", "test.c(2): error: there is no 'unsigned' in balanced ternary")]
    [InlineData("int n = 5U;", "no unsigned numbers")]
    [InlineData("float f = 1e20;", "'1e20' is too large for a float (at most 1.8e19)")]
    [InlineData("float f = 1.5x;", "'1.5x' is not a number")]
    [InlineData("int f(float x) { return x % 2; }", "'%' needs whole numbers, not 'float' and 'int'; fmod(a, b) works on floats")]
    [InlineData("int f(float x) { return 1 << x; }", "'<<' needs whole numbers, not 'int' and 'float'")]
    [InlineData("int f(float x) { return ~x; }", "unary ~ needs a whole number, not 'float'")]
    [InlineData("int f(float x) { x &= 1; return x; }", "'&' needs whole numbers, not 'float' and 'int'")]
    [InlineData("int f(int *p) { return p[1.5]; }", "'+' does not work on 'int *' and 'float'")]
    [InlineData("int *f(float x) { return (int *)x; }", "cannot convert 'float' to 'int *'")]
    [InlineData("int *f(float x) { return x; }", "return: 'float' cannot be converted to 'int *'")]
    [InlineData("float f(int *p) { return p; }", "return: 'int *' cannot be converted to 'float'")]
    [InlineData("int f(int *p, float x) { p += x; return *p; }", "'+=' does not work on a pointer")]
    [InlineData("int f(int *p, float x) { return p == x; }", "'==' does not work on 'int *' and 'float'")]
    [InlineData("int f(int *p, float x) { return *(x ? p : x); }", "the choices have types that do not go together: 'int *' and 'float'")]
    [InlineData("int f(float x) { switch (x) { case 1: return 2; } return 1; }", "switch needs a whole number, not 'float'")]
    [InlineData("int f(int x) { switch (x) { case 1.5: return 2; } return 1; }", "a case value must be a whole number")]
    [InlineData("int a[2.0];", "an array length must be a whole number")]
    [InlineData("#if 1.5\nint a;\n#endif", "#if needs whole numbers, not 1.5")]
    [InlineData("int f() { int a; return 1 }", "found '}'")]
    [InlineData("int f() { int a = 1; int a = 2; return a; }", "'a' is already declared in line 1")]
    [InlineData("int f(int a) { return a; } int g() { return f(1, 2); }", "f takes 1 argument, not 2")]
    [InlineData("struct s { int a; }; int f(struct s *p) { return p->b; }", "has no member 'b'")]
    [InlineData("struct s { int a; }; int f(struct s p) { return 1; }", "struct")]
    [InlineData("int f() { break; }", "break outside a loop or switch")]
    [InlineData("int f() { 5 = 3; return 1; }", "needs a variable on its left side")]
    [InlineData("int f(int n) { switch (n) { case 1: case 1: return 2; } return 1; }", "case 1 appears twice")]
    [InlineData("int f() { goto out; return 1; }", "goto to 'out', but there is no such label")]
    [InlineData("int f() { return 1 / 0; }", "division by zero")]
    [InlineData("int f(int n) { return __swap(n, 1); }", "__swap needs the address of a word")]
    [InlineData("int f(char *s) { return __swap(s, 1); }", "__swap needs the address of a word")]
    [InlineData("int n = f; ", "'f' is not declared")]
    [InlineData("int a[2] = { 1, 2, 3 };", "too many values: the array has 2 elements")]
    [InlineData("#include \"nope.h\"\nint a;", "cannot find the include file \"nope.h\"")]
    [InlineData("#error stop here", "#error stop here")]
    [InlineData("#if 1\nint a;", "test.c(1): error: this #if has no #endif")]
    [InlineData("int f() { /* never closed", "this /* comment never ends")]
    [InlineData("char *s = \"open;\nint a;", "test.c(1): error:")]
    public void Errors_name_the_place_and_the_reason(string text, string expected)
    {
        string report = Report(text);
        Assert.Contains(expected, report);
        Assert.Contains("error", report);
    }

    [Theory]
    [InlineData("int f() { int a; return 1; }", "variable 'a' is never used")]
    [InlineData("int f(int a) { if (a = 1) { return 2; } return 3; }", "this condition assigns with =")]
    [InlineData("int f(int a) { if (a) { return 2; } }", "function 'f' can end without return and a value")]
    [InlineData("int f(int a) { a == 2; return a; }", "this statement does nothing with its value")]
    [InlineData("int f(int *p) { int n = p; return n; }", "add a cast if that is meant")]
    [InlineData("int n = 1.5;", "initialiser: the fraction of this number is cut off; add a cast if that is meant")]
    [InlineData("int f() { return 3 / 2.0; }", "return: the fraction of this number is cut off; add a cast if that is meant")]
    [InlineData("float f(float x) { return x / 0; }", "dividing a float by zero gives the largest number")]
    public void Warnings_do_not_stop_the_compiler(string text, string expected)
    {
        CompilerOutput output = CProgram.Compile(text);
        Assert.True(output.Success);
        Diagnostic only = Assert.Single(output.Diagnostics);
        Assert.False(only.IsError);
        Assert.Contains(expected, only.Message);
    }

    [Theory]
    [InlineData("int f(int a) { if ((a = 1)) { return 2; } return 3; }")]
    [InlineData("int f(int a) { while (1) { if (a++ > 3) return a; } }")]
    [InlineData("int f(int a) { switch (a) { case 1: return 1; default: return 2; } }")]
    [InlineData("int f(int a) { branch (a) { neg: return 1; zero: return 2; pos: return 3; } }")]
    [InlineData("int main() { }")]
    [InlineData("void f(int unused) { (void)0; }")]
    [InlineData("char *f() { return 0; } int g(char *s) { return s != 0 && *s; }")]
    public void Good_code_gets_no_message(string text)
    {
        Assert.Equal("", Report(text));
    }

    [Fact]
    public void The_compiler_goes_on_after_an_error()
    {
        string[] lines = Report("int f() { return x; }\nint g() { return y }\nint h() { return z; }\n").Split('\n');
        Assert.Equal(["test.c(1)", "test.c(2)", "test.c(3)"], lines.Select(line => line.Split(':')[0]).Distinct());
    }

    [Fact]
    public void Errors_in_a_header_name_the_header()
    {
        CompilerOutput output = CProgram.Compile("#include \"a.h\"\nint b;\n", true, (name, _) => new SourceText(name, "\nint c = q;\n"));
        Assert.Equal("a.h", Assert.Single(output.Diagnostics).File);
        Assert.Equal(2, output.Diagnostics[0].Line);
    }

    [Fact]
    public void A_flood_of_errors_is_cut_off()
    {
        CompilerOutput output = CProgram.Compile(string.Concat(Enumerable.Range(0, 100).Select(i => $"int f{i}() {{ return x{i}; }}\n")));
        Assert.False(output.Success);
        Assert.InRange(output.Diagnostics.Count, 20, 22);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("int")]
    [InlineData("int f(")]
    [InlineData("struct s {")]
    [InlineData("int f() { if (")]
    [InlineData("int f() { switch (1) { case")]
    [InlineData("#define X(\nX(")]
    [InlineData("#define F(a) a\nF(")]
    [InlineData("int a[] = {")]
    [InlineData("typedef")]
    [InlineData("int f() { return (((((")]
    [InlineData("'")]
    [InlineData("\"")]
    [InlineData("0t")]
    [InlineData("int a = 0z9;")]
    [InlineData("int a = 99999999999999999999;")]
    [InlineData("}}}}")]
    [InlineData("int f() { } } int g() { return 1; }")]
    [InlineData("struct s { struct s t; };")]
    [InlineData("int f() { sizeof; }")]
    [InlineData("enum { A = B };")]
    [InlineData("int f() { a.b.c(); }")]
    [InlineData("branch (1) { }")]
    [InlineData("#include")]
    [InlineData("#if (\n#endif")]
    [InlineData("#")]
    [InlineData("typedef int f(int); f g { return 1; }")]
    [InlineData("int f() { int x[]; return x[0]; }")]
    [InlineData("int f() { return sizeof(struct none); }")]
    [InlineData("int f() { case 1: default: ; }")]
    [InlineData("int f() { switch (1) { default: default: ; } }")]
    [InlineData("int a[-1]; int b[0]; int c[99999999];")]
    [InlineData("int f() { char *s = { 1, 2 }; int n = {}; }")]
    [InlineData("struct s { int a; } x = 5; struct s y = { { 1 }, 2 };")]
    [InlineData("int f() { int a[3]; a = a; a++; &5; *5; f = 1; f++; }")]
    [InlineData("int f() { return f ? f : 0 + &f; }")]
    [InlineData("#define A(x) #y\n#define B ##\n#define C(x) x ##\nint a = A(1) B C(2);")]
    [InlineData("int f(int a, int a) { return (struct s)a; }")]
    [InlineData("void v; void f() { return 1; } int g() { return f(); } int h() { f() + 1; }")]
    [InlineData("int f() { branch (1) { neg: neg: } }")]
    [InlineData("int f() { int i; for (;;) int j; if (1) int k; }")]
    [InlineData("extern int n[]; int f() { return sizeof n; }")]
    [InlineData("int f() { asm(5); asm(\"X\" \"Y\"); __trit(1); __syscall(); va_start(1, 2); va_arg(1, 2); }")]
    [InlineData("union u { int a; char b[3]; } u = { 1, 2 };")]
    [InlineData("int x = 1 / 0 % 0; int y = 5 % 0; int z = x ? 1 : 2;")]
    [InlineData("$ ` @")]
    public void Broken_input_is_reported_and_never_crashes(string text)
    {
        CompilerOutput output = CProgram.Compile(text);
        Assert.Equal(output.Success, !output.Diagnostics.Any(item => item.IsError));
    }
}
