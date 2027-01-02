using TernarySim.Core;
using System.Text.RegularExpressions;
using TernarySim.Toolchain.C;

namespace TernarySim.Toolchain.Tests.C;

/// <summary>What the optimised code looks like. The behaviour is checked elsewhere.</summary>
public partial class CodeShapeTests
{
    /// <summary>The instructions and labels of one function, one per line, single spaces.</summary>
    private static string Code(string function, string text, bool optimize = true, int inline = 0)
    {
        CompilerOutput output = CProgram.Compile(text, optimize, inline: inline);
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

    /// <summary>The remainder comes from the quotient, whichever of the two is written first. With a divisor of many trits that is not worth it.</summary>
    [Theory]
    [InlineData("int f(int n, char *s) { do { *s++ = '0' + n % 10; n /= 10; } while (n); return *s; }", 1, 0)]
    [InlineData("int g(int a, int b); int f(int n) { return g(n / 10, n % 10); }", 1, 0)]
    [InlineData("int g(int a, int b, int c); int f(int n) { return g(n % 10, n / 10, n % 10); }", 1, 0)]
    [InlineData("int g(int a, int b); int f(int n) { return g(n / 60, n % 60); }", 1, 1)]
    [InlineData("int g(int a, int b); int f(int n) { int q = n / 10; n++; return g(q, n % 10); }", 1, 1)]
    [InlineData("int f(int n) { return n % 10; }", 0, 1)]
    public void A_quotient_and_its_remainder_need_one_division(string text, int divisions, int remainders)
    {
        string code = Code("f", text);
        Assert.Equal((divisions, remainders), (Regex.Count(code, @"\bDIV "), Regex.Count(code, @"\bMOD ")));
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
    [InlineData("int f(char *d, int n) { int i = 0; do { d[i++] = '0' + n % 10; n /= 10; } while (n); return i; }", 10)]
    public void Array_loops_are_as_short_as_pointer_loops(string text, int most)
    {
        string code = Code("f", text);
        Assert.True(Round(code) is > 0 and int round && round <= most, code);
    }

    // ---- -O2 ----

    private static readonly int Usual = new CompilerOptions().InlineSize;

    [Fact]
    public void A_tiny_function_is_written_where_it_is_called()
    {
        const string text = "static int near(int c) { return c >= 3 && c <= 5; } int f(int a) { return near(a) ? 7 : 8; }";
        Assert.Contains("CALL near", Code("f", text));
        string code = Code("f", text, inline: Usual);
        Assert.DoesNotContain("CALL", code);
        Assert.DoesNotContain("PUSH", code);
    }

    /// <summary>What keeps its call: a loop, an array, the address of a parameter, a function that calls itself, and too much of anything.</summary>
    [Theory]
    [InlineData("int g(int n) { int s = 0; while (n) s += n--; return s; }")]
    [InlineData("int h(int *p); int g(int n) { return h(&n); }")]
    [InlineData("int g(int n) { char a[3]; a[n] = n; return a[0]; }")]
    [InlineData("int g(int n) { return n ? g(n - 1) + n : 0; }")]
    [InlineData("int g(int n) { asm(\"NOP\"); return n; }")]
    [InlineData("int g(int n, ...) { va_list a; va_start(a, n); return va_arg(a, int); }")]
    [InlineData("int x[9]; int g(int n) { x[0] = n; x[1] = n; x[2] = n; x[3] = n; x[4] = n; x[5] = n; x[6] = n; x[7] = n; x[8] = n; x[0] += n; x[1] += n; x[2] += n; return n; }")]
    public void Other_functions_keep_their_call(string function)
    {
        Assert.Matches("(CALL|JMP) g", Code("f", function + " int f(int a) { return g(a) + 1; }", inline: Usual));
    }

    /// <summary>A char takes only the low tryte of what it is given, also when there is no stack between.</summary>
    [Fact]
    public void An_argument_still_becomes_a_char()
    {
        const string text = "int wide(); static int low(char c) { return c + 1; } int main() { int big = 19683 * 5 + 7; show(low(big)); show(((int (*)(int))low)(big)); return 0; }";
        Assert.Equal("8 8 ", CProgram.Run(CProgram.Prelude + text, true, inline: Usual).Output);
    }

    [Fact]
    public void The_last_call_is_a_jump()
    {
        const string text = "int g(int a, int b); int f(int a, int b) { return g(a, b + 1); }";
        Assert.Contains("CALL g", Code("f", text));
        Assert.Matches(@"^LD (\w), \[SP\+4\]\nADD \1, \1, 1\nST \[SP\+4\], \1\nJMP g$", Code("f", text, inline: Usual));
        Assert.Equal("JMP g", Code("f", "int g(int a, int b); int f(int a, int b) { return g(a, b); }", inline: Usual));
        Assert.DoesNotContain("PUSH FP", Code("f", "int g(int a); int f(int a) { return a > 5 ? g(a) : a; }", inline: Usual));
    }

    /// <summary>Arguments that change places, more of them than the function has itself, a result that is still changed, and an address in the own frame.</summary>
    [Theory]
    [InlineData("int g(int a, int b); int f(int a, int b) { return g(b, a); }")]
    [InlineData("int g(int a, int b); int f(int a) { return g(a, a); }")]
    [InlineData("int g(int a); int f(int a) { return g(a) + 1; }")]
    [InlineData("int g(int a); char f(int a) { return g(a); }")]
    [InlineData("int g(int *a); int f(int a) { int x = a; return g(&x); }")]
    [InlineData("int g(int *a); int f(int a) { return g(&a); }")]
    [InlineData("int setjmp(int *where); int g(int a); int place[9]; int f(int a) { if (setjmp(place)) { return a; } return g(a + 1); }")]
    public void Some_last_calls_stay_calls(string text)
    {
        Assert.Contains("CALL g", Code("f", text, inline: Usual));
    }

    /// <summary>The own argument is still in its place on the stack only when nothing else has become of it: a new value, or a char out of a word.</summary>
    [Theory]
    [InlineData("15 ", "void g(int a) { show(a); if (a == 99) { g(1); } } void f(int a, int b) { a = b * 3; g(a); }", "((void (*)(int, int))f)(100, 5)")]
    [InlineData("15 5 ", "void g(int a, int b) { show(a); show(b); if (a == 99) { g(1, 2); } } void f(int a, int b) { a = b * 3; g(a, b); }", "((void (*)(int, int))f)(100, 5)")]
    [InlineData("7 ", "void g(int a) { show(a); if (a == 99) { g(1); } } void f(char c) { g(c); }", "((void (*)(int))f)(19683 * 5 + 7)")]
    [InlineData("9 4 ", "void g(int a, int b) { show(a); show(b); if (a == 99) { g(1, 2); } } void f(int a, int b) { if (b > 3) { a = 9; } g(a, b); }", "((void (*)(int, int))f)(100, 4)")]
    public void A_last_call_gets_the_newest_arguments(string expected, string functions, string call)
    {
        // Through a pointer, so that nothing is written in place.
        CProgram.Expect(expected, functions + " int main() { int (*it)() = (int (*)())f; " + call.Replace("f)", "it)", StringComparison.Ordinal) + "; return 0; }");
    }

    /// <summary>A function that is just small enough for the compiler must not become too large because tiny ones are written into it.</summary>
    [Fact]
    public void A_very_large_function_keeps_its_calls()
    {
        string Large(int count)
        {
            return "static int twice(int n) { return n > 5 ? n + n : n; }\nint f(int a, int b) {\n" + string.Concat(Enumerable.Repeat("if (a > b) { a = a - b + 1; } else { b = b - a * 3; }\n", count))
                + string.Concat(Enumerable.Repeat("a += twice(b);\n", 200)) + "return a; }\nint main() { show(f(1, 2)); return 0; }";
        }
        bool Fits(int count, int inline)
        {
            return CProgram.Compile(CProgram.Prelude + Large(count), true, null, inline).Success;
        }
        // The largest one that the ordinary level takes.
        int low = 3_200;
        int high = 3_600;
        Assert.True(Fits(low, 0) && !Fits(high, 0));
        while (high - low > 200)
        {
            int middle = (low + high) / 2;
            (low, high) = Fits(middle, 0) ? (middle, high) : (low, middle);
        }
        Assert.True(Fits(low, Usual), $"{low} statements fit without -O2 and not with it.");
    }

    /// <summary>Quotient and remainder come from one DIVM, 20 cycles and not 40.</summary>
    [Theory]
    [InlineData("int f(int n, int d, int *r) { *r = n % d; return n / d; }")]
    [InlineData("int f(int n, int d) { return n / d + n % d; }")]
    [InlineData("int f(int n, int d) { int s = 0; while (n) { s += n % d; n /= d; } return s; }")]
    [InlineData("int f(int n) { return n / 1234567 * 5 - n % 1234567; }")]
    public void One_division_gives_both_results(string text)
    {
        string code = Code("f", text, inline: Usual);
        Assert.Single(code.Split('\n'), line => line.StartsWith("DIV", StringComparison.Ordinal) || line.StartsWith("MOD", StringComparison.Ordinal));
        Assert.Contains("DIVM ", code);
        Assert.DoesNotContain("DIVM", Code("f", text));
    }

    /// <summary>Other numbers, or a number that changes in between, are two divisions.</summary>
    [Theory]
    [InlineData("int f(int n, int d, int e) { return n / d + n % e; }")]
    [InlineData("int f(int n, int d) { int q = n / d; n += 5; return q + n % d; }")]
    [InlineData("int f(int n, int d) { int q = n / d; d += 5; return q + n % d; }")]
    [InlineData("int s; int f(int *p, int d) { int q = (int)p / d; s = *p++; return q + (int)p % d; }")]
    [InlineData("int s; int f(int *p, int n) { int q = n / (int)p; s = *p++; return q + n % (int)p; }")]
    public void Two_divisions_stay_two(string text)
    {
        Assert.DoesNotContain("DIVM", Code("f", text, inline: Usual));
    }

    [Fact]
    public void Both_results_are_right_for_all_signs_and_with_few_registers_left()
    {
        int[] numbers = [0, 1, -1, 7, -7, 20, 1000, -1000, 193_710_244, -193_710_244, 1_234_567];
        int[] divisors = [1, -1, 3, 7, -7, 81, 1000, -1234, 193_710_244];
        string expected = "";
        foreach (int n in numbers)
        {
            foreach (int d in divisors)
            {
                int q = n / d;
                int r = n % d;
                expected += $"{q} {r} {T3.Wrap18((long)q + r + (2 * n) + (3 * d) + 10)} ";
            }
        }
        CProgram.Expect(expected, "int ns[11] = { " + string.Join(", ", numbers) + " }; int ds[9] = { " + string.Join(", ", divisors) + """
             }; int q, r;
            void both(int n, int d) { r = n % d; q = n / d; }
            int many(int n, int d, int a, int b, int c, int e) { int x = n / d; int y = n % d; return x + y + (n + d) * 2 + d + a + b + c + e; }
            int main() {
                for (int i = 0; i < 11; i++) for (int k = 0; k < 9; k++) { both(ns[i], ds[k]); show(q); show(r); show(many(ns[i], ds[k], 1, 2, 3, 4)); }
                return 0;
            }
            """);
    }

    [Fact]
    public void Something_useful_fills_the_cycle_after_a_load()
    {
        const string text = "int f(int *p, int a) { int x = p[0]; int y = a * 3; return x + 5 + y; }";
        string[] lines = Code("f", text, inline: Usual).Split('\n');
        for (int i = 0; i + 1 < lines.Length; i++)
        {
            Match load = LoadLine().Match(lines[i]);
            Assert.False(load.Success && lines[i + 1].Contains(load.Groups[1].Value, StringComparison.Ordinal) && i + 2 < lines.Length && i > 1, string.Join('\n', lines));
        }
    }

    [GeneratedRegex(@"^LDT? (\w),")]
    private static partial Regex LoadLine();
}
