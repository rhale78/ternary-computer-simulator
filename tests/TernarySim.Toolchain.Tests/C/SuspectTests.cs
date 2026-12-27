using TernarySim.Toolchain.C;

namespace TernarySim.Toolchain.Tests.C;

/// <summary>Corners where an optimiser or a front end usually goes wrong. Written from the language description, not from the compiler.</summary>
public class SuspectTests
{
    [Fact]
    public void Leaving_a_loop_early_keeps_the_counter()
    {
        CProgram.ExpectMain("4 -1 3 7", """
            show(find("abcdefghij", 'e')); show(find("abcdefghij", 'z')); show(escape("abcdefghij", 'd'));
            int i; char *p = "abcdefghijk"; int r = 0;
            for (i = 0; i < 10; i++) { if (*p++ == 'h') { r = i; goto out; } }
            r = -5;
            out: show(r);
            """, """
            int find(char *p, int c) { int i; for (i = 0; i < 10; i++) { if (*p++ == c) { return i; } } return -1; }
            int escape(char *p, int c) { int i; for (i = 0; i < 10; i++) { if (*p++ == c) { goto found; } } i = 99; found: return i; }
            """);
    }

    [Fact]
    public void Copying_a_large_struct_changes_what_is_known_about_it()
    {
        CProgram.ExpectMain("5 1 7 1 0 9", """
            struct big s; struct big t;
            s.a = 5; show(s.a);
            fill(&other); s = other; show(s.a); show(s.g);
            t.a = 9; t = s; show(t.a);
            struct big u = { 0 }; show(u.a); u.a = 9; show(u.a);
            """, """
            struct big { int a, b, c, d, e, f, g, h; };
            struct big other;
            void fill(struct big *p) { p->a = 1; p->g = 7; }
            """);
    }

    [Fact]
    public void A_large_local_is_cleared_again_in_each_round()
    {
        CProgram.ExpectMain("0 3 0 3 0 3", """
            for (int i = 0; i < 3; i++) { struct big s = { 0 }; show(s.b); s.b = 3; show(s.b); }
            """, "struct big { int a, b, c, d, e, f, g, h; };");
    }

    [Fact]
    public void Structs_chosen_by_a_condition()
    {
        CProgram.ExpectMain("7 3 9 5 9", """
            struct tiny a = { 7 }, b = { 3 }, c;
            c = pick(1) ? a : b; show(c.c); c = pick(0) ? a : b; show(c.c);
            struct big s, t; s.a = 1; t.a = 2; s.h = 5;
            s.a = 9; show((pick(1) ? s : t).a); show((pick(1) ? s : t).h);
            struct big u; u = pick(1) ? s : t; show(u.a);
            """, "struct tiny { char c; }; struct big { int a, b, c, d, e, f, g, h; }; int pick(int n) { return n; }");
    }

    [Theory]
    [InlineData("int f(int *p) { return *(volatile int *)p + *(volatile int *)p; }", @"LD\s+\w, \[\w\]", 2)]
    [InlineData("char b[9]; void f() { *(volatile char *)b = 1; *(volatile char *)b = 1; }", "STT", 2)]
    [InlineData("struct d { int s; }; void f(struct d *p) { while (((volatile struct d *)p)->s) { } }", "LD ", 2)]
    public void A_cast_to_volatile_counts(string text, string access, int count)
    {
        CompilerOutput output = CProgram.Compile(text);
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        Assert.True(System.Text.RegularExpressions.Regex.Count(output.Assembly, access) >= count, output.Assembly);
    }

    [Fact]
    public void Text_in_a_struct_table_without_inner_braces()
    {
        CProgram.ExpectMain("ls1 cd2 x3 4", """
            for (int i = 0; i < 3; i++) { puts(table[i].name); show(table[i].id); }
            struct entry local[] = { "abc", 4 }; show(local[0].id);
            """, """
            struct entry { char name[8]; int id; };
            struct entry table[] = { "ls", 1, "cd", 2, "x", 3 };
            """);
    }

    [Fact]
    public void Joining_with_an_empty_argument()
    {
        CProgram.ExpectMain("3 5 7", """
            int a3 = 5; show(JOIN(, 3)); show(JOIN(a, 3)); show(0 + THREE(,7,));
            """, """
            #define JOIN(a, b) 0 + a ## b
            #define THREE(a, b, c) a ## b ## c
            """);
    }

    [Fact]
    public void Conditions_stop_at_the_first_answer()
    {
        CProgram.ExpectMain("1", """
            #if defined(NONE) && 10 / NONE > 1
                show(0);
            #elif 1 || 10 / NONE
                show(1);
            #endif
            """);
    }

    [Fact]
    public void Far_three_way_branches()
    {
        string part = string.Concat(Enumerable.Range(0, 960).Select(i => $"h = g <=> {i + 100000};\n"));
        CProgram.ExpectMain("1 2 3", "f(-1); show(k); f(0); show(k); f(1); show(k);",
            "int g, h, k; void f(int n) { branch (n) { neg: " + part + " k = 1; zero: k = 2; pos: k = 3; } }");
    }

    [Fact]
    public void Compound_assignment_evaluates_its_target_once()
    {
        CProgram.ExpectMain("1 1 12 3 2 25 13 6 2", """
            int i = 0; int a[5] = { 1, 2, 3, 4, 5 };
            a[next()] += 10; show(calls); show(a[0]); show(a[1]); show(a[2]);
            int *p = a; *p++ += 24; show(p - a + 1); show(a[0]);
            char s[4] = { 5, 6, 7 }; char *q = s; *q++ += 8; show(s[0]); show(*q); 
            i = 1; a[i++] = 7; show(i);
            """, "int calls; int next() { return ++calls; }");
    }

    [Fact]
    public void Arguments_with_effects_and_nested_calls()
    {
        CProgram.ExpectMain("321 6 66 1 2 3", """
            show(f(1, f(0, 0, 2) / 100 , 3)); int n = 3; show(f(n--, 0, 0) * 2); show(f(f(6, 0, 0), 6, 0));
            show(first); show(second); show(third);
            """, """
            int first = 1, second = 2, third = 3;
            int f(int a, int b, int c) { return a + b * 10 + c * 100; }
            """);
    }

    [Fact]
    public void Words_wrap_around()
    {
        CProgram.ExpectMain("-193710244 193710244 1 1 0 1 -193710244 1 -1 1", """
            int max = 193710244; int min = -max; int x = max;
            x++; show(x); x--; show(x);
            show(max > min); show(max - min < 0 || max > 0); show(max < min); show(min < max);
            int y = max; y += 1; show(y);
            show(max <=> min); show(min <=> max); show(max - min == -1);
            """);
    }

    [Fact]
    public void Compares_use_the_exact_difference()
    {
        CProgram.ExpectMain("1 0 1 0 1 1 10 30", """
            int a = big(1), b = big(-1);
            show(a > b); show(a < b); show(b < a); show(a == b); show(a != b); show(a - b < 0);
            show(b <=> a ?? 10 : 20 : 30); show(a <=> b ?? 10 : 20 : 30);
            """, "int big(int s) { return s * 193710244; }");
    }

    [Fact]
    public void Narrowing_happens_on_every_store()
    {
        CProgram.ExpectMain("-9841 -9840 -9841 -1 0 1 -9841 -9841 -1 2 -9841 1", """
            int n = 9842; char c = n; show(c); char d[2] = { n + 1, 9842 }; show(d[0]); show(d[1]);
            trit t = n = 5; show(t); t = 6; show(t); t = 7; show(t);
            struct s { char c; trit t; } s = { 9842, 5 }; show(s.c); s.c = 9841; s.c++; show(s.c); show(s.t);
            show(narrow(2)); show(narrow(9842)); show(toTrit(4));
            """, "char narrow(int n) { return n; } trit toTrit(int n) { return n; }");
    }

    [Fact]
    public void Values_of_narrow_assignments()
    {
        CProgram.ExpectMain("-9841 -9841 -9841 9841 -1 -1 1", """
            char c; char m[2]; int n = 9842; int r;
            r = c = n; show(r); r = m[1] = n; show(r); r = (c = 9841, ++c); show(r);
            c = 9841; r = c++; show(r);
            trit t = 1; r = ++t; show(r); show(t); trit k = 1; r = k++; show(r);
            """);
    }

    [Fact]
    public void Pointer_arithmetic_counts_elements()
    {
        CProgram.ExpectMain("3 6 15 2 5 4 -3 2 1 10 1", """
            int a[6]; int *p = a, *q = &a[3]; show(q - p); show((char *)q - (char *)p);
            struct odd o[5]; struct odd *r = o; r += 3; show((char *)r - (char *)o);
            r--; show(r - o); struct odd *s = &o[4]; show((s - o) + 1); show(s - &o[0]); show(o - &o[3]);
            struct triple t[3]; show(&t[2] - t); show(&t[2] > &t[1]);
            show((char *)&t[1].b[1] - (char *)&t[0].b[0] ); int (*row)[3] = grid; row++; show((*row)[0]);
            """, "struct odd { int i; char c; int j; }; struct triple { int a; int b[3]; }; int grid[2][3] = { { 0, 0, 0 }, { 1, 2, 3 } };");
    }

    [Fact]
    public void Struct_assignment_through_pointers()
    {
        CProgram.ExpectMain("3 4 3 4 30 5 6 1", """
            struct p a[4]; struct p *w = a; struct p v = { 3, 4 }; struct p *r = &v;
            *w++ = *r; *w++ = *r; show(a[0].x); show(a[1].y); show((w - 1)->x); show(w[-1].y);
            r->x = 30; *w = v; show(a[2].x);
            struct box b, *n = &b; n->q = a[0]; n->q.x = 5; n->q.y = n->q.x + 1; v = n->q; show(v.x); show(v.y);
            a[3] = a[2] = a[0]; show(a[3].x == 3 && a[2].x == 3 && a[3].y == 4);
            """, "struct p { int x, y; }; struct box { int id; struct p q; };");
    }

    [Fact]
    public void Aliases_are_respected()
    {
        CProgram.ExpectMain("8 5 3 9 6 4", """
            int x = 3; int *p = &x; *p = 8; show(x);
            int a[3] = { 1, 2, 3 }; int *q = a; a[1] = 4; q[1] = 5; show(a[1]);
            g = 3; show(g); int *r = &g; g = 1; *r = 9; show(g);
            g = 5; bump(); show(g);
            char *c = (char *)&x; x = 0; c[0] = 4; show(x);
            """, "int g; void bump() { g++; }");
    }

    [Fact]
    public void Switches_fall_through_and_jump_into_loops()
    {
        CProgram.ExpectMain("123 23 3 d3 0 5 28 55", """
            for (int i = 1; i < 5; i++) { switch (i) { case 1: putc('1'); case 2: putc('2'); case 3: putc('3'); break; default: putc('d'); case 9: putc('3'); } putc(' '); }
            switch (5) { } show(0); switch (3) { default: show(5); }
            show(duff(28)); show(duff(55));
            """, """
            int duff(int count) {
                int n = 0; int rounds = (count + 7) / 8;
                switch (count % 8) {
                    case 0: do { n++; case 7: n++; case 6: n++; case 5: n++; case 4: n++; case 3: n++; case 2: n++; case 1: n++; } while (--rounds > 0);
                }
                return n;
            }
            """);
    }

    [Fact]
    public void Variable_arguments_of_every_type()
    {
        CProgram.ExpectMain("5 ab -1 9 5 ab 7 9 1 2 3 4 5 6", """
            all(4, 5, "ab", (trit)-1, 'a' - 88); all2(4, 5, "ab", 7, 9); many(6, 1, 2, 3, 4, 5, 6);
            """, """
            void all(int n, ...) { va_list v; va_start(v, n); show(va_arg(v, int)); puts(va_arg(v, char *)); putc(' '); show(va_arg(v, trit)); show(va_arg(v, char)); va_end(v); }
            void inner(va_list v) { show(va_arg(v, int)); puts(va_arg(v, char *)); putc(' '); show(va_arg(v, int)); show(va_arg(v, int)); }
            void all2(int n, ...) { va_list v; va_start(v, n); inner(v); va_end(v); }
            void many(int n, ...) { va_list v; int i; va_start(v, n); for (i = 0; i < n; i++) { show(va_arg(v, int)); } va_end(v); }
            """.Trim());
    }

    [Fact]
    public void Many_live_values_across_calls()
    {
        CProgram.ExpectMain("91 -44 285", """
            int a = id(1), b = id(2), c = id(3), d = id(4), e = id(5), f = id(6), g = id(7), h = id(8), i = id(9), j = id(10), k = id(11), l = id(12), m = id(13);
            show(a + b + c + d + e + f + g + h + i + j + k + l + m);
            show(id(a) - (id(b) + (id(c) + (id(d) + (id(e) + (id(f) + (id(g) + (id(h) + (id(i) + id(1)))))))))); 
            show(a*a + (b*b + (c*c + (d*d + (e*e + (f*f + (g*g + (h*h + i*i))))))));
            """, "int id(int n) { return n; }");
    }

    [Fact]
    public void Side_effects_of_conditions()
    {
        CProgram.ExpectMain("3 0 1 2 2 1 0 6 1 0", """
            int i = 0; while (i++ < 2) { } show(i);
            int x = 0; if (x && ++i) { } show(x); if (x == 0 || ++i) { x = 1; } show(x);
            i = 2; int y = i > 1 ? i : i++; show(y); show(i);
            y = (i -= 1) == 1 && (i -= 1) == 0; show(y); show(i);
            int k = 5; k = k++ > 4 ? k : 0; show(k);
            show(!!k); show(!k);
            """);
    }

    /// <summary>A text whose value is not used once made the compiler call itself until its stack was full.</summary>
    [Fact]
    public void Text_without_a_use()
    {
        CProgram.ExpectMain("98 2", """
            "x"; ("%d\n", show(98)); char *p = ("a", "b"); show(*p - 96);
            """);
    }

    [Fact]
    public void Shifts_of_every_kind()
    {
        CProgram.ExpectMain("4782969 0 1 -1 1 1 9 3 27 1", """
            int n = 1; int c = 14; show(n << 14); show(n << 18); show(4782969 >> 14); show(-4782969 >> 14);
            show(n << 27); show(5 >> 2); n <<= 2; show(n); n >>= 1; show(n); c = 2; n <<= c; show(n); n >>= 3; show(n);
            """.Replace("show(n << 27); ", "show((n << 17) >> 17); "));
    }
}
