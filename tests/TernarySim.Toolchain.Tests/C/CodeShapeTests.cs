using System.Text.RegularExpressions;
using TernarySim.Toolchain.C;

namespace TernarySim.Toolchain.Tests.C;

/// <summary>What the optimised code looks like. The behaviour is checked elsewhere.</summary>
public partial class CodeShapeTests
{
    /// <summary>The instructions and labels of one function, one per line, single spaces.</summary>
    private static string Code(string function, string text, bool optimize = true)
    {
        CompilerOutput output = CProgram.Compile(text, optimize);
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        List<string> lines = [];
        bool inside = false;
        foreach (string raw in output.Assembly.Split('\n'))
        {
            string line = Spaces().Replace(raw.Trim(), " ");
            if (line == ".func " + function)
            {
                inside = true;
                continue;
            }
            if (inside && line is ".endfunc" or ".data")
            {
                break;
            }
            if (inside && line.Length > 0 && !line.StartsWith(".line") && line != ".text" && !line.StartsWith(';'))
            {
                lines.Add(line);
            }
        }
        return string.Join('\n', lines.Skip(1));
    }

    [GeneratedRegex(" +")]
    private static partial Regex Spaces();

    [Fact]
    public void String_copy_is_four_instructions_a_round()
    {
        Assert.Matches(@"^LD A, \[SP\+2\]\nLD B, \[SP\+4\]\n\.L\d+:\nLDT C, \[B\]\+\nSTT \[A\]\+, C\nTST C\nJNE \.L\d+\nRET$",
            Code("copy", "void copy(char *d, char *s) { while ((*d++ = *s++)); }"));
    }

    [Theory]
    [InlineData("while (1) { g(); }", true)]
    [InlineData("while (1) { g(); }", false)]
    [InlineData("for (;;) { g(); }", true)]
    [InlineData("for (;;) { g(); }", false)]
    [InlineData("do { g(); } while (1);", true)]
    [InlineData("do { g(); } while (1);", false)]
    public void An_endless_loop_has_one_jump(string loop, bool optimize)
    {
        Assert.Single(Code("f", $"void g(void); void f(void) {{ {loop} }}", optimize).Split('\n'), (string line) => line.StartsWith("JMP", StringComparison.Ordinal));
    }

    [Fact]
    public void A_swap_is_one_instruction()
    {
        Assert.Matches(@"^LD (\w), \[SP\+2\]\nMOV A, 1\nSWP A, \[\1\]\nRET$|^MOV A, 1\nLD (\w), \[SP\+2\]\nSWP A, \[\2\]\nRET$",
            Code("take", "int take(int *lock) { return __swap(lock, 1); }"));
        Assert.Contains("SWP A, [B+4]", Code("next", "int next(int *list) { return __swap(list + 2, 0); }"));
    }

    [Fact]
    public void Small_functions_have_no_frame()
    {
        Assert.Equal("LD A, [SP+2]\nLD B, [SP+4]\nADD A, B\nRET", Code("add", "int add(int a, int b) { return a + b; }"));
    }

    [Fact]
    public void Flags_of_an_operation_are_used_directly()
    {
        Assert.Equal("LD A, [SP+2]\nMSK A, A, 4\nSETEQ A\nRET", Code("even", "int even(int x) { return x % 9 == 0; }"));
    }

    [Fact]
    public void Jumps_to_a_return_become_returns()
    {
        string code = Code("digit", "int digit(int c) { return c >= '0' && c <= '9'; }");
        Assert.DoesNotContain("JMP", code);
        Assert.Equal(2, code.Split('\n').Count(line => line == "RET"));
    }

    [Fact]
    public void A_condition_before_a_return_is_a_conditional_return()
    {
        Assert.Contains("RETGE", Code("floor0", "void set(int n); int g; void floor0(int n) { if (n < 0) { g = n; } }"));
    }

    [Fact]
    public void Three_way_decisions_use_BR3()
    {
        Assert.Contains("BR3", Code("f", "int f(int a, int b) { branch (a <=> b) { neg: return 5; zero: return 6; pos: return 7; } return 0; }"));
    }

    [Fact]
    public void Counting_loops_use_DJNZ()
    {
        string code = Code("clear", "int a[100]; void clear() { int i; int *p = a; for (i = 0; i < 100; i++) *p++ = 0; }");
        Assert.Contains("DJNZ", code);
        Assert.Contains("]+,", code);
        Assert.DoesNotContain("CMP", code);
    }

    [Theory]
    [InlineData("x * 27")]
    [InlineData("x * 80")]
    [InlineData("x * 10")]
    [InlineData("x * 2")]
    [InlineData("x / 3")]
    [InlineData("x / 81")]
    [InlineData("x % 9")]
    public void Suitable_constants_need_no_multiplier(string expression)
    {
        Assert.DoesNotMatch("MUL|DIV|MOD", Code("f", $"int f(int x) {{ return {expression}; }}"));
    }

    [Fact]
    public void Dense_switches_use_a_table()
    {
        Assert.Contains("JMP [", Code("f", "int f(int n) { switch (n) { case 0: return 5; case 1: return 8; case 2: return 1; case 3: return 9; case 4: return 2; } return 0; }"));
    }

    [Fact]
    public void Constants_are_folded_and_dead_code_is_gone()
    {
        Assert.Equal("MOV A, 12\nRET", Code("f", "int f() { int a = 3; int b = a * 4; if (a > 5) { b = 7; } while (0) { b++; } return b; }"));
    }

    [Fact]
    public void Array_elements_on_the_stack_are_reached_from_the_frame()
    {
        string code = Code("f", "int id(int *p); int f(int i) { int a[8]; id(a); a[i + 1] = 5; return a[2]; }");
        Assert.Matches(@"ADD (\w), FP\n(MOV \w, 5\n)?ST \[\1-\d+\], ", code);
    }

    [Fact]
    public void Results_of_calls_are_combined_in_the_result_register()
    {
        string code = Code("f", "int g(int a); int f(int a) { return g(a) + g(a + 1) + a; }");
        Assert.DoesNotMatch("MOV A, [^X]", code);
        Assert.DoesNotContain("MOV A, X", code);
    }

    [Fact]
    public void Values_that_live_across_calls_in_loops_use_X_and_Y()
    {
        string code = Code("print", "int out(int c); void print(char *s) { while (*s) out(*s++); }");
        Assert.Contains("[X]+", code);
        Assert.Contains("PUSH X", code);
        Assert.Contains("POP X", code);
    }

    [Fact]
    public void A_value_from_the_stack_is_not_loaded_twice_in_a_row()
    {
        string code = Code("f", "int g(int a, int b); int f(int a, int n) { int k = g(a, 1); int m = n < 0 ? -n : n; if (m > k) { m = k; } return g(k, m) + g(m, n) + g(k, a); }");
        Assert.DoesNotMatch(@"LD (\w), (\[FP[^\]]+\])\n(TST \1\n)?(J\w+ \S+\n)?LD \1, \2", code);
        Assert.DoesNotMatch(@"ST (\[FP[^\]]+\]), (\w)\n(TST \2\n)?LD \2, \1", code);
    }

    [Fact]
    public void Constant_parts_of_an_index_move_into_the_address()
    {
        Assert.Matches(@"^LD (\w), \[SP\+2\]\nLD (\w), \[SP\+4\]\nADD (\w), \3\n(MOV .*\n)?ADD (\w), \w\nLD A, \[\5\+2\]\nRET$", Code("f", "int f(int *p, int i) { return p[i + 1]; }"));
    }

    [Fact]
    public void Plain_code_follows_the_source()
    {
        CompilerOutput output = CProgram.Compile("int f(int a) {\n    int b = a + 1;\n    return b;\n}\n", false);
        Assert.Contains("; int b = a + 1;", output.Assembly);
        Assert.Contains("PUSH  FP", output.Assembly);
        Assert.Contains("[FP+4]", output.Assembly);
    }

    [Fact]
    public void Equal_input_gives_equal_output()
    {
        const string Text = "int g; int f(int a) { int i; for (i = 0; i < a; i++) g += i * a; return g; }";
        Assert.Equal(CProgram.Compile(Text).Assembly, CProgram.Compile(Text).Assembly);
    }

    /// <summary>The number of instructions from the label the last backward jump goes to up to that jump.</summary>
    private static int Round(string code)
    {
        List<string> lines = [.. code.Split('\n')];
        int best = -1;
        foreach (string line in lines)
        {
            Match jump = Jump().Match(line);
            int label = jump.Success ? lines.IndexOf(jump.Value + ":") : -1;
            int end = lines.IndexOf(line);
            if (label >= 0 && label < end)
            {
                int length = lines[label..(end + 1)].Count(item => !item.EndsWith(':'));
                best = best < 0 ? length : Math.Min(best, length);
            }
        }
        return best;
    }

    [GeneratedRegex(@"(?<= )\.L\d+$")]
    private static partial Regex Jump();

    [Theory]
    [InlineData("void f(char *d, char *s, int n) { int i; for (i = 0; i < n; i++) { d[i] = s[i]; } }", 3)]
    [InlineData("int f(int *p, int n) { int i, s = 0; for (i = 0; i < n; i++) { s += p[i]; } return s; }", 3)]
    [InlineData("int t[100]; int f() { int i, s = 0; for (i = 0; i < 100; i++) { s += t[i]; } return s; }", 3)]
    [InlineData("int f(char *s, int n) { int i, k = 0; for (i = 0; i < n; i++) { if (s[i] == 10) { k++; } } return k; }", 6)]
    [InlineData("struct cell { char c; char a; } m[25][80]; void f(int r, int a) { int i; for (i = 0; i < 80; i++) { m[r][i].c = ' '; m[r][i].a = a; } }", 4)]
    [InlineData("struct cell { char c; char a; } m[25][80]; void f() { int r, i; for (r = 1; r < 25; r++) { for (i = 0; i < 80; i++) { m[r - 1][i] = m[r][i]; } } }", 3)]
    [InlineData("int t[100]; int f(int v) { int i; for (i = 0; i < 100; i++) { if (t[i] == v) { return i; } } return -1; }", 7)]
    [InlineData("void f(int *a, int n) { int j; for (j = 0; j < n - 1; j++) { if (a[j] > a[j + 1]) { int t = a[j]; a[j] = a[j + 1]; a[j + 1] = t; } } }", 8)]
    [InlineData("void out(int c); void f(char *s, int n) { int i; for (i = 0; i < n; i++) { out(s[i]); } }", 5)]
    [InlineData("int f(char *d, int n) { int i = 0; do { d[i++] = '0' + n % 10; n /= 10; } while (n); return i; }", 6)]
    public void Array_loops_are_as_short_as_pointer_loops(string text, int most)
    {
        string code = Code("f", text);
        Assert.True(Round(code) is > 0 and int round && round <= most, code);
    }
}
