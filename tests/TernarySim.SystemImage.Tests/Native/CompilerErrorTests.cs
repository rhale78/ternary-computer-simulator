using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain;
using TernarySim.Toolchain.C;
using Xunit;

namespace TernarySim.SystemImage.Tests.Native;

/// <summary>Both compilers say the same about the same mistake, in the same line.</summary>
public class CompilerErrorTests
{
    private static List<(int, bool, string)> Host(string text)
    {
        CompilerOutput output = TernCompiler.Compile(new SourceText("MAIN.C", text), new CompilerOptions
        {
            UnitName = "main",
            Include = (name, _) => File.Exists(Path.Combine(NativeTools.LibFolder, name)) ? new SourceText(name, File.ReadAllText(Path.Combine(NativeTools.LibFolder, name))) : null,
        });
        return [.. output.Diagnostics.Select(item => (item.Line, item.IsError, item.Message))];
    }

    private static NativeRun Native(string text)
    {
        NativeMachine machine = NativeTools.Machine(true);
        machine.Write("MAIN.C", text);
        return machine.Run(NativeTools.Cc, "MAIN.C", "-S");
    }

    [Theory]
    [InlineData("int f() { return x; }")]
    [InlineData("int f() { x = 1; x = 2; return y + x; }")]
    [InlineData("int f() { return g(1); }")]
    [InlineData("\nunsigned int n;")]
    [InlineData("unsigned n = 5;")]
    [InlineData("int n = 5U;")]
    [InlineData("int n = 12abc;")]
    [InlineData("int n = 0t12;")]
    [InlineData("int n = 0z9E;")]
    [InlineData("int n = 0x;")]
    [InlineData("int n = 193710245;")]
    [InlineData("int n = 99999999999999999999;")]
    [InlineData("int c = 'ab';")]
    [InlineData("int c = '';")]
    [InlineData("int c = 'a;\nint d;")]
    [InlineData("char *s = \"open;\nint a;")]
    [InlineData("char *s = \"\\q\";")]
    [InlineData("char *s = \"\\u{zz}\";")]
    [InlineData("int f() { int a; return 1 }")]
    [InlineData("int f() { int a = 1\n int b = 2; return a + b; }")]
    [InlineData("int f() { int a = 1; int a = 2; return a; }")]
    [InlineData("int f(int a) { return a; }\nint g() { return f(1, 2); }")]
    [InlineData("int f(int a, int b) { return a; }\nint g() { return f(1); }")]
    [InlineData("int p(int a, ...); int g() { return p(); }")]
    [InlineData("struct s { int a; }; int f(struct s *p) { return p->b; }")]
    [InlineData("struct s { int a; }; int f(struct s *p) { return p.a; }")]
    [InlineData("struct s { int a; } v; int f() { return v->a; }")]
    [InlineData("int f(int n) { return n.a; }")]
    [InlineData("int f(int n) { return n->a; }")]
    [InlineData("struct s { int a; }; int f(struct s p) { return 1; }")]
    [InlineData("struct s { int a; }; struct s f() { }")]
    [InlineData("struct s { int a; }; int g(int); int f() { struct s v; v.a = 1; return g(v); }")]
    [InlineData("struct s { int a; int a; };")]
    [InlineData("struct s { int a; };\nstruct s { int b; };")]
    [InlineData("struct s { struct s t; };")]
    [InlineData("struct s v;")]
    [InlineData("struct s { int a : 3; };")]
    [InlineData("struct s { int; };")]
    [InlineData("struct;")]
    [InlineData("int f() { break; }")]
    [InlineData("int f() { continue; }")]
    [InlineData("int f() { case 1: return 1; }")]
    [InlineData("int f() { 5 = 3; return 1; }")]
    [InlineData("int f() { int a[3]; int b[3]; a = b; return a[0]; }")]
    [InlineData("int f() { int a; a + 1 = 3; return a; }")]
    [InlineData("int f() { 5++; return 1; }")]
    [InlineData("int f(int n) { return &n + &5; }")]
    [InlineData("int f(int n) { switch (n) { case 1: case 1: return 2; } return 1; }")]
    [InlineData("int f(int n) { switch (n) { default: default: return 2; } return 1; }")]
    [InlineData("int f(int n) { switch (n) { case n: return 2; } return 1; }")]
    [InlineData("int f(int n) { branch (n) { neg: return 1; neg: return 2; } return 1; }")]
    [InlineData("int f(int n) { branch (n) { one: return 1; } return 1; }")]
    [InlineData("int f() { goto out; return 1; }")]
    [InlineData("int f() { out: out: return 1; }")]
    [InlineData("int f() { return 1 / 0; }")]
    [InlineData("int f(int n) { n %= 0; return n; }")]
    [InlineData("int n = f; ")]
    [InlineData("int m; int n = m; ")]
    [InlineData("int m; char n = &m; ")]
    [InlineData("int a[2] = { 1, 2, 3 };")]
    [InlineData("struct { int a; } v = { 1, 2 };")]
    [InlineData("char a[2] = \"abc\";")]
    [InlineData("int a[2] = 5;")]
    [InlineData("int a[-1];")]
    [InlineData("int a[];\nint b;")]
    [InlineData("int n; int a[n];")]
    [InlineData("void a[3];")]
    [InlineData("void v;")]
    [InlineData("int f() { void v; return 1; }")]
    [InlineData("int f(void a) { return 1; }")]
    [InlineData("int f(int) { return 1; }")]
    [InlineData("int f(5) { return 1; }")]
    [InlineData("int f(size n) { return 1; }")]
    [InlineData("int f(a, b) int a; { return 1; }")]
    [InlineData("int f(int n);\nchar f(int n) { return 1; }")]
    [InlineData("int f;\nint f() { return 1; }")]
    [InlineData("int f() { return 1; }\nint f() { return 2; }")]
    [InlineData("int n = 1;\nint n = 2;")]
    [InlineData("int n;\nchar n;")]
    [InlineData("static int f(); int g() { return f(); }")]
    [InlineData("typedef int t; int f() { return t; }")]
    [InlineData("int f() { return sizeof(void); }")]
    [InlineData("int f() { return (struct { int a; })5; }")]
    [InlineData("int f(void *p) { return *p; }")]
    [InlineData("int f(int n) { return *n; }")]
    [InlineData("struct s; int f(struct s *p) { return *p; }")]
    [InlineData("int f(int n) { return n(1); }")]
    [InlineData("void g(); int f(int n) { return g(); }")]
    [InlineData("void g(); int f(int n) { if (g()) return 1; return g() + 1; }")]
    [InlineData("struct s { int a; } v; int f(int n) { if (v) return 1; return !v; }")]
    [InlineData("int f(int *p, int *q) { return p + q; }")]
    [InlineData("int f(int *p) { p *= 2; return -p; }")]
    [InlineData("struct s { int a; } v; int f(int n) { return n ? v : 1; }")]
    [InlineData("int f() { return __trit(1); }")]
    [InlineData("int f() { return __cons; }")]
    [InlineData("int f(int n) { return __swap(n, 1); }")]
    [InlineData("int f(char *s) { return __swap(s, 1); }")]
    [InlineData("int f(int *p) { return __swap(p); }")]
    [InlineData("int f() { return __syscall(1, 2, 3, 4, 5, 6); }")]
    [InlineData("int f(int n) { va_list l; va_start(l, n); return va_arg(l, int); }")]
    [InlineData("int f() { asm(5); }")]
    [InlineData("int f() { if 1 return 2; return 3; }")]
    [InlineData("int f() { do { } return 3; }")]
    [InlineData("int f() { for (int i = 0, i < 3; i++) { } return 3; }")]
    [InlineData("int f() { return (1 + 2; }")]
    [InlineData("int f() { return 1 + ; }")]
    [InlineData("int f() { return a[1; }")]
    [InlineData("int f() { int struct; return 1; }")]
    [InlineData("int f() { foo bar; return 1; }")]
    [InlineData("foo bar;")]
    [InlineData("bar;")]
    [InlineData("int f() { return 1;")]
    [InlineData("int f() { while (1) { return 1; }\nint g() { return 2; }")]
    [InlineData("return 5;")]
    [InlineData("int f() { return x; }\nint g() { return y }\nint h() { return z; }\n")]
    [InlineData("int f() {\n  int a = 1;\n  a = b +;\n  a = = 2;\n  return c;\n}\n")]
    [InlineData("float f = 1e20;")]
    [InlineData("float f = 1.5x;")]
    [InlineData("int f(float x) { return x % 2; }")]
    [InlineData("int f(float x) { return 1 << x; }")]
    [InlineData("int f(float x) { return ~x; }")]
    [InlineData("int f(float x) { x &= 1; return x; }")]
    [InlineData("int f(int *p) { return p[1.5]; }")]
    [InlineData("int *f(float x) { return (int *)x; }")]
    [InlineData("int *f(float x) { return x; }")]
    [InlineData("float f(int *p) { return p; }")]
    [InlineData("int f(int *p, float x) { p += x; return *p; }")]
    [InlineData("int f(int *p, float x) { return p == x; }")]
    [InlineData("int f(int *p, float x) { return *(x ? p : x); }")]
    [InlineData("int f(float x) { switch (x) { case 1: return 2; } return 1; }")]
    [InlineData("int f(float x) { x %= 2; x <<= 1; x ^= x; return -x; }")]
    [InlineData("int f(int n) { n &= 1.5; n |= 2.; return n; }")]
    [InlineData("int f(float x) { return x.a + x->b + *x + x[1]; }")]
    [InlineData("enum { A = 1.5 }; int a[2.5];")]
    [InlineData("int f(int n) { switch (n) { case 1.5: return 2; } return 1; }")]
    [InlineData("int f(int *p, float x) { p = x; x = p; return p < x; }")]
    [InlineData("struct s { float a; } v; float f(float x) { x = v; return v + x; }")]
    [InlineData("float g(float *p); int f(int *p) { return g(1.5); }")]
    [InlineData("int n = 1.5e;\nfloat a = 1.2.3;\nfloat b = .5.;")]
    [InlineData("int f(float *p, float x) { x++; p *= 2; p += 1.0; 1.5++; return 1; }")]
    public void Errors(string text)
    {
        Same(text, true);
    }

    [Theory]
    [InlineData("#include \"nope.h\"\nint a;")]
    [InlineData("#include nope\nint a;")]
    [InlineData("#error stop here")]
    [InlineData("#warning careful\nint a;")]
    [InlineData("#if 1\nint a;")]
    [InlineData("#if 0\nint a;")]
    [InlineData("#endif\n#else\n#elif 1\nint a;")]
    [InlineData("#if 1\n#else\n#else\n#endif\nint a;")]
    [InlineData("#if\n#endif\nint a;")]
    [InlineData("#if (1\n#endif\nint a;")]
    [InlineData("#if 1 +\n#endif\nint a;")]
    [InlineData("#if 1 / 0\n#endif\nint a;")]
    [InlineData("#if \"a\"\n#endif\nint a;")]
    [InlineData("#ifdef\n#endif\nint a;")]
    [InlineData("#define\nint a;")]
    [InlineData("#define A 1\n#define A 2\nint a;")]
    [InlineData("#define A 1\n#define A 1\nint a;")]
    [InlineData("#define F(a, b) a\nint n = F(1);")]
    [InlineData("#define F(a) a\nint n = F(1, 2);")]
    [InlineData("#define F(a) a\nint n = F(1;\nint m;")]
    [InlineData("#define F(a, 5) a\nint n;")]
    [InlineData("#define F(a a\nint n;")]
    [InlineData("#define J(a, b) a ## b\nint n = J(+, 3);")]
    [InlineData("#frob\nint a;")]
    [InlineData("int f() { /* never closed")]
    [InlineData("int a; $ ` int b;")]
    [InlineData("#if 1.5\nint a;\n#endif\nint b;")]
    public void Preprocessor_errors(string text)
    {
        Same(text, null);
    }

    [Theory]
    [InlineData("int f() { int a; return 1; }")]
    [InlineData("int f() { int a = 5; int b; b = 1; { int c; } return 1; }")]
    [InlineData("int f(int a) { if (a = 1) { return 2; } return 3; }")]
    [InlineData("int f(int a) { while (a = 1) { a--; } return 3; }")]
    [InlineData("int f(int a) { if (a) { return 2; } }")]
    [InlineData("int f(int a) { while (1) { if (a) break; } }")]
    [InlineData("int f(int a) { switch (a) { case 1: return 2; } }")]
    [InlineData("int f(int a) { a == 2; return a; }")]
    [InlineData("int f(int a) { a; 5; a + 1, a; return a; }")]
    [InlineData("int f(int *p) { int n = p; return n; }")]
    [InlineData("int f(int *p) { char *s = p; p = 5; return *s; }")]
    [InlineData("int f(int *p, int n) { return p == n; }")]
    [InlineData("int f(int *p, char *q) { return p - (int *)q + (q ? p : 5); }")]
    [InlineData("int *f(int n) { return n; }")]
    [InlineData("int f(int n) { return; }")]
    [InlineData("int g(char *s); int f(int n) { return g(n) + g(&n); }")]
    [InlineData("int main() { }")]
    [InlineData("int n = 5L;")]
    [InlineData("int n = 089;")]
    [InlineData("int f(int a) { while (1) { if (a++ > 3) return a; } }")]
    [InlineData("int f(int a) { if ((a = 1)) { return 2; } return 3; }")]
    [InlineData("int f(int a) { branch (a) { neg: return 1; zero: return 2; pos: return 3; } }")]
    [InlineData("void f(int unused) { (void)0; }")]
    [InlineData("#include <stdio.h>\n#include <string.h>\nint main() { char *p = strlen(\"a\"); puts(5); return p; }")]
    [InlineData("int n = 1.5;")]
    [InlineData("int n = 1e5;")]
    [InlineData("float n;\ndouble d;")]
    [InlineData("float f(float x) { return x / 0; }")]
    [InlineData("float f(float x) { x /= 0.0; return 1.0 / 0; }")]
    [InlineData("int g(int n); int f(char c) { c = 2.5; c = 2.0; g(7.25); return 0.1; }")]
    [InlineData("int f(float x) { x + 1; -x; x == 2; x; return (int)2.5; }")]
    [InlineData("int f(float x) { if (x = 1) { return 2; } return 3; }")]
    [InlineData("int f(int *p, float *q) { p = q; q = p; return p == q; }")]
    public void Warnings(string text)
    {
        Same(text, false);
    }

    /// <summary>What a beginner might write: several mistakes, and both compilers have to find their way after each of them.</summary>
    [Fact]
    public void A_longer_program_with_many_mistakes()
    {
        Same(Mistakes, true);
    }

    private const string Mistakes = """
        #include <stdio.h>
        #define LIMIT 10

        struct item { int size; char name[LIMIT]; };

        int total(struct item *items, int count)
        {
            int sum = 0
            for (int i = 0; i < count; i++) {
                sum += items[i].sise;
            }
            return sum;
        }

        void clear(struct item *item)
        {
            item.size = 0;
            strcpy(item->name, "none");
            return 1;
        }

        int main(void)
        {
            struct item items[LIMIT];
            int unused;
            char *text = 5;
            if (items[0].size = 3) {
                printf("%d\n", total(items));
            }
            for (int i = 0; i < LIMIT; i++ {
                clear(items[i]);
            }
            while (text) {
                text = text->next;
            }
            retrun 0;
        }
        """;

    private static void Same(string text, bool? fails)
    {
        List<(int, bool, string)> host = Host(text);
        NativeRun run = Native(text);
        Assert.Equal(host, NativeTools.Messages(run.Output));
        Assert.Equal(host.Any(item => item.Item2) ? 1 : 0, run.ExitCode);
        Assert.True(fails is null || run.ExitCode == (fails.Value ? 1 : 0), run.Output);
    }

    /// <summary>A variable whose first value has a mistake in it is not blamed a second time.</summary>
    [Theory]
    [InlineData("int f() { int a[3] = { 1, , 2 };\nreturn 1; }")]
    [InlineData("int f() {\nstatic int a[] = { 1, break, 2 };\nreturn a[0]; }")]
    [InlineData("int a[] = { 1, break, 2 };\nint b;")]
    [InlineData("int f() {\nint n = = 5;\nint k = 1;\nreturn 0; }")]
    public void One_mistake_in_a_first_value_is_one_message(string text)
    {
        Same(text, true);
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
    [InlineData("}}}}")]
    [InlineData("int f() { } } int g() { return 1; }")]
    [InlineData("int f() { sizeof; }")]
    [InlineData("enum { A = B };")]
    [InlineData("int f() { a.b.c(); }")]
    [InlineData("branch (1) { }")]
    [InlineData("#include")]
    [InlineData("#if (\n#endif")]
    [InlineData("#")]
    [InlineData("$ ` @")]
    public void Broken_text_is_reported_and_stops_nothing(string text)
    {
        NativeRun run = Native(text);
        Assert.Equal(NativeTools.Messages(run.Output).Any(item => item.IsError) ? 1 : 0, run.ExitCode);
        Assert.Equal(Host(text).Any(item => item.Item2) ? 1 : 0, run.ExitCode);
    }

    [Fact]
    public void Twenty_errors_are_enough()
    {
        NativeRun run = Native(string.Concat(Enumerable.Range(0, 100).Select(i => $"int f{i}() {{ return x{i}; }}\n")));
        Assert.Equal(1, run.ExitCode);
        Assert.Equal(20, NativeTools.Messages(run.Output).Count);
        Assert.Contains("CC stops here", run.Output);
    }

    [Fact]
    public void Mistakes_in_a_header_name_the_header()
    {
        NativeMachine machine = NativeTools.Machine(true);
        machine.Write("PART.H", "int a;\nint b = q;\n");
        machine.Write("MAIN.C", "#include \"part.h\"\nint main() { return a; }\n");
        NativeRun run = machine.Run(NativeTools.Cc, "MAIN.C");
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("part.h(2): error: 'q' is not declared\n", run.Output);
    }
}
