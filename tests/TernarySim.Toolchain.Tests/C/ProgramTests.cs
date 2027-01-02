using TernarySim.Toolchain.C;

namespace TernarySim.Toolchain.Tests.C;

public class ProgramTests
{
    [Fact]
    public void Returns_the_result_of_main()
    {
        Assert.Equal(42, CProgram.Run("int main(void) { return 6 * 7; }", true).ExitCode);
        Assert.Equal(42, CProgram.Run("int main(void) { return 6 * 7; }", false).ExitCode);
    }

    [Fact]
    public void Locals_loops_and_conditions()
    {
        CProgram.ExpectMain("55 10 3", """
            int sum = 0;
            for (int i = 1; i <= 10; i++) { sum += i; }
            show(sum);
            int n = 0;
            while (n < 10) { n++; }
            show(n);
            int k = 0;
            do { k++; if (k == 3) break; } while (1);
            show(k);
            """);
    }

    /// <summary>A quotient and a remainder of the same numbers share a division, also when one of them changes the number.</summary>
    [Fact]
    public void Quotients_and_remainders_side_by_side()
    {
        CProgram.ExpectMain("1", """
            int wrong = 0;
            for (int n = -400; n <= 400; n += 7) {
                int m = n; int digit = m % 10; m /= 10;
                if (m != quotient(n, 10) || digit != n - 10 * m) wrong++;
                m = n; m %= 28; if (m != rest(n, 28)) wrong++;
                m = n; m /= -8; digit = n % -8; if (m != quotient(n, -8) || digit != rest(n, -8)) wrong++;
                m = n; digit = m / 82; m = m % 82 + m / 82 + m % 82; if (m != 2 * rest(n, 82) + quotient(n, 82) || digit != quotient(n, 82)) wrong++;
                m = n % 10; digit = n / 10; m += n % 10 + digit; if (m != 2 * rest(n, 10) + quotient(n, 10)) wrong++;
            }
            int large = 193710244; if (large / 10 != 19371024 || large % 10 != 4 || -large % 10 != -4) wrong++;
            show(wrong == 0);
            """, """
            int quotient(int a, int b) { return a / b; }
            int rest(int a, int b) { return a % b; }
            """);
    }

    /// <summary>*p++ changes p without being an assignment to it. Until 2027-01-01 the remainder came from the old quotient.</summary>
    [Fact]
    public void A_pointer_that_moves_on_between_quotient_and_remainder()
    {
        CProgram.ExpectMain("20000 0 20000 0 20001 8", """
            show(tens((int *)200008)); show(rest); show(any((int *)200008, 10)); show(rest); show(back((int *)200010, 10)); show(rest);
            """, """
            int s; int rest;
            int tens(int *p) { int q = (int)p / 10; s = *p++; rest = (int)p % 10; return q; }
            int any(int *p, int d) { int q = (int)p / d; s = *p++; rest = (int)p % d; return q; }
            int back(int *p, int d) { int q = (int)p / d; s = *--p; rest = (int)p % d; return q; }
            """);
    }

    [Fact]
    public void Functions_and_recursion()
    {
        CProgram.ExpectMain("120 21 7", """
            show(fact(5)); show(fib(8)); show(sub3(20, 8, 5));
            """, """
            int fact(int n) { return n <= 1 ? 1 : n * fact(n - 1); }
            int fib(int n) { if (n < 2) return n; return fib(n - 1) + fib(n - 2); }
            int sub3(int a, int b, int c) { return a - b - c; }
            """);
    }

    [Fact]
    public void Pointers_arrays_and_strings()
    {
        CProgram.ExpectMain("5 hello 3 4 9 2 1 30", """
            char *s = "hello";
            show(len(s));
            puts(s); putc(' ');
            int a[5] = { 1, 2, 3, 4 };
            int *p = a + 2;
            show(*p); show(p[1]);
            p[2] = 9; show(a[4]);
            show(p - a); show(&a[4] - &a[3]);
            char m[3][10];
            m[2][3] = 30; show(*(*(m + 2) + 3));
            """, "int len(char *s) { char *p = s; while (*p) p++; return p - s; }");
    }

    [Fact]
    public void Structs_and_unions()
    {
        CProgram.ExpectMain("5 1 2 4 1 2 4 11 3", """
            struct point p = { 1, 2, 3 };
            struct point q;
            show(sizeof(struct point));
            struct point *r = &q;
            p.c = 4;
            show(p.x); show(p.y); show(p.c);
            *r = p;
            show(r->x); show(q.y); show(r->c);
            union u u; u.i = 11 + 19683; show(u.c);
            struct node n1, n2; n1.next = &n2; n2.value = 3; n2.next = 0;
            show(n1.next->value);
            """, """
            struct point { int x; int y; char c; };
            union u { int i; char c; };
            struct node { int value; struct node *next; };
            """);
    }

    [Fact]
    public void Structs_of_every_size_are_copied()
    {
        CProgram.ExpectMain("1 3 4 60 0 59 7 8", """
            struct small a = { 1 }, b; b = a; show(b.c);
            struct odd c = { 3, 4 }, d; d = c; show(d.i); show(d.c);
            struct big e, f; int i;
            for (i = 0; i < 60; i++) { e.a[i] = i; }
            f = e; show(sizeof f.a / sizeof f.a[0]); show(f.a[0]); show(f.a[59]);
            struct odd list[3]; list[1].i = 7; list[1].c = 8;
            list[2] = list[1]; list[0] = list[2];
            show(list[0].i); show(list[0].c);
            """, "struct small { char c; }; struct odd { int i; char c; }; struct big { int a[60]; };");
    }

    [Fact]
    public void Initialisers_for_arrays_structs_and_globals()
    {
        CProgram.ExpectMain("1 2 3 0 4 5 6 abc 4 3 x 9 10 0 7 two 42 -1", """
            int i, j;
            for (i = 0; i < 2; i++) for (j = 0; j < 4; j++) if (i * 4 + j < 7) show(grid[i][j]);
            puts(text); putc(' '); show(sizeof(text)); show(sizeof(exact)); putc(exact[0]); putc(' ');
            show(list[1].x); show(list[1].y); show(list[2].x); show(*where);
            puts(names[1]); putc(' '); show(call(41)); show(minus);
            """, """
            int grid[2][4] = { { 1, 2, 3 }, 4, 5, 6 };
            char text[] = "abc";
            char exact[3] = "xyz";
            struct p { int x, y; } list[3] = { { 7, 8 }, 9, 10 };
            int *where = &list[0].x;
            char *names[] = { "one", "two", "three" };
            int next(int n) { return n + 1; }
            int (*call)(int) = next;
            trit minus = -1;
            """);
    }

    [Fact]
    public void Local_initialisers_are_fresh_in_every_round()
    {
        CProgram.ExpectMain("1 2 0 0 12 1 2 0 0 12 k 3 n", """
            for (int i = 0; i < 2; i++) {
                int a[4] = { 1, 2 };
                struct p b = { i, { a[1], 10 } };
                show(a[0]); show(a[1]); show(a[2]); show(a[3]); show(b.q[0] + b.q[1]);
                a[0] = a[1] = a[2] = a[3] = 99;
            }
            char word[] = "kn"; char wide[5] = "n";
            putc(word[0]); putc(' '); show(sizeof(word)); putc(wide[0] + wide[4]);
            putc(' ');
            """, "struct p { int x; int q[2]; };");
    }

    [Fact]
    public void Static_locals_and_scopes()
    {
        CProgram.ExpectMain("1 2 3 10 5 7 5", """
            show(count()); show(count()); show(count()); show(other());
            int x = 5; show(x);
            { int x = 7; show(x); }
            show(x);
            """, """
            int count() { static int n; return ++n; }
            int other() { static int n = 9; n++; return n; }
            """);
    }

    [Fact]
    public void Equal_strings_are_stored_once()
    {
        CProgram.ExpectMain("1 0", """
            char *a = "same text"; char *b = "same" " text"; char *c = "other";
            show(a == b); show(a == c);
            """);
    }

    [Fact]
    public void Ternary_operators()
    {
        CProgram.ExpectMain("-1 0 1 4 -5 13 -1 0 1 10 20 30 -14 2 -14 1 -1 0", """
            int a = 3, b = 4;
            show(a <=> b); show(a <=> 3); show(b <=> a);
            show(a & 5 | 4); show(~5);
            show(202 @ 0t111);
            show(__trit(2, 0)); show(__trit(1, 1)); show(__trit(2, 1));
            int i;
            for (i = -1; i <= 1; i++) show(i ?? 10 : 20 : 30);
            show(0t-111); show(0t+-); show(0t11-0t1T0-0t1T0*2);
            trit t = 7; show(t); t = 8; show(t); t = 9; show(t);
            """);
    }

    [Fact]
    public void Ternary_builtins()
    {
        CProgram.ExpectMain("1 -1 -1 1 1 -1 -1 1 0 -1 2 15", """
            int n = -1, z = 0, p = 1;
            show(__nti(n) @ 1); show(__nti(z) @ 1); show(__nti(p) @ 1);
            show(__pti(n) @ 1); show(__pti(z) @ 1); show(__pti(p) @ 1);
            show(__dot(p, n)); show(__cons(p, p)); show(__cons(p, n)); show(__cons(n, n));
            show(__mulh(100000000, 8));
            show(__in(5));
            """);
    }

    [Fact]
    public void Swap_gives_back_the_old_word_and_leaves_the_new_one()
    {
        CProgram.Expect("7 5 5 9 9 3 21 4 22 21 4 1 0 2 1 ", """
            int shared = 7;
            struct pair { int a; int *p; } both;
            int take(int *lock) { return __swap(lock, 1); }
            int main() {
                show(__swap(&shared, 5)); show(shared);
                int x = 9, old = __swap(&shared, x);
                show(old); show(shared); show(x);
                int own = 3;
                x = __swap(&own, x + 12); show(x); show(own);
                int row[4]; int i = 2;
                row[i] = 4;
                show(__swap(&row[i], own + 1)); show(row[2]); show(own);
                __swap(&row[i], 4); show(row[2]);
                both.a = 0; both.p = &both.a;
                x = 1; show(x); show(take(both.p));
                x = 2; x = __swap(&x, x); show(x);
                both.a = 1; show(take(&both.a));
                return 0;
            }
            """);
    }

    [Fact]
    public void System_calls_pass_their_arguments_in_registers()
    {
        CProgram.ExpectMain("54327 2 77", """
            int two = 2;
            show(__syscall(7, two, 3, 4, 5)); show(two); show(__syscall(57, two, 0, 0, 0));
            """);
    }

    [Fact]
    public void Division_and_shift_round_differently()
    {
        CProgram.ExpectMain("2 -2 2 3 -3 0 -2 -2 8 -8", """
            int a = 8, b = -8;
            show(a / 3); show(b / 3); show(a % 3); show(a >> 1); show(b >> 1);
            show(1 >> 1); show(b % 3); show(b % -3);
            show(a << 15 >> 15); show(b * 1);
            """);
    }

    [Fact]
    public void Long_shifts()
    {
        CProgram.ExpectMain("0 43046721 1 0 0", """
            int one = 1;
            show(one << 18); show(one << 16); show(43046721 >> 16); show((one << 16) >> 18); show(one >> 40);
            """);
    }

    [Fact]
    public void Branch_statement()
    {
        CProgram.ExpectMain("n z p other 5", """
            int i;
            for (i = -1; i < 2; i++) {
                branch (i <=> 0) { neg: putc('n'); zero: putc('z'); pos: { putc('p'); } }
                putc(' ');
            }
            branch (5) { neg: puts("bad "); zero: puts("bad "); }
            branch (-5) { pos: puts("bad "); neg: puts("other "); }
            i = 0;
            while (1) { branch (i - 5) { zero: break; neg: i++; continue; } }
            show(i);
            """);
    }

    [Fact]
    public void Switch_as_table_and_as_tree()
    {
        CProgram.ExpectMain("10 11 12 13 14 99 99 3 4 0 1 2 -7 6", """
            int i;
            for (i = 0; i < 7; i++) show(dense(i));
            show(sparse(1000)); show(sparse(-1000)); show(sparse(5)); show(sparse(0)); show(sparse(77)); show(sparse(-19000)); 
            show(through(1));
            """, """
            int dense(int n) { switch (n) { case 0: return 10; case 1: return 11; case 2: return 12; case 3: return 13; case 4: return 14; default: return 99; } }
            int sparse(int n) {
                int r;
                switch (n) {
                    case 1000: r = 3; break;
                    case -1000: r = 4; break;
                    case 0: r = 1; break;
                    case 77: r = 2; break;
                    case -19000: r = -7; break;
                    case 19000: r = 5; break;
                    default: r = 0;
                }
                return r;
            }
            int through(int n) { int r = 0; switch (n) { case 1: r += 1; case 2: r += 2; case 3: r += 3; break; case 4: r = 50; } return r; }
            """);
    }

    [Fact]
    public void Function_pointers_and_tables()
    {
        CProgram.ExpectMain("7 3 10 25", """
            int i;
            for (i = 0; i < 3; i++) show(table[i](5, 2));
            show(apply(square, 5));
            """, """
            typedef int (*binary)(int, int);
            int add(int a, int b) { return a + b; }
            int sub(int a, int b) { return a - b; }
            int mul(int a, int b) { return a * b; }
            int square(int a) { return a * a; }
            binary table[3] = { add, sub, &mul };
            int apply(int (*f)(int), int n) { return (*f)(n); }
            """);
    }

    [Fact]
    public void Variable_arguments()
    {
        CProgram.ExpectMain("6 0 abx", """
            show(sum(3, 1, 2, 3)); show(sum(0)); join("ab", 'x');
            putc(' ');
            """, """
            int sum(int n, ...) { va_list a; int s = 0; va_start(a, n); while (n--) s += va_arg(a, int); va_end(a); return s; }
            void join(char *first, ...) { va_list a; va_start(a, first); puts(first); putc(va_arg(a, char)); va_end(a); }
            """);
    }

    [Fact]
    public void Assembly_statements()
    {
        CProgram.ExpectMain("25 8", """
            show(twice(5)); show(global);
            """, """
            int global = 3;
            int twice(int n) {
                asm("LD A, [FP+4]\nMUL A, A\nST [FP+4], A");
                asm("LD A, [global]\nADD A, A, 5\nST [global], A");
                return n;
            }
            """, library: false);
    }

    [Fact]
    public void Names_that_are_registers()
    {
        CProgram.ExpectMain("1 2 3 6", """
            show(a); show(X); show(sp()); int b = a + X + sp(); show(b);
            """, "int a = 1; int X = 2; int sp() { return 3; }");
    }

    [Fact]
    public void Goto_comma_and_side_effects()
    {
        CProgram.ExpectMain("3 4 5 1 0 1 2 6", """
            int i = 0, j;
            again: if (++i < 3) goto again;
            show(i);
            j = (i++, i); show(j);
            int a[3] = { 5, 6, 7 }; int *p = a;
            show(*p++);
            show(p - a);
            i = 0;
            show(i && ++i); show(i == 0 || ++i); 
            i += 1 + (i ? 5 : 1); show(i);
            show(*p);
            """);
    }

    [Fact]
    public void Enums_typedefs_and_sizeof()
    {
        CProgram.ExpectMain("0 5 6 1 2 2 20 1 2", """
            typedef int numbers[10];
            show(RED); show(GREEN); show(BLUE); show(sizeof(char)); show(sizeof(int)); show(sizeof(char *)); show(sizeof(numbers)); show(sizeof(trit)); show(sizeof 1);
            """, "enum colour { RED, GREEN = 5, BLUE };");
    }

    [Fact]
    public void Pointers_to_pointers_and_negative_indexes()
    {
        CProgram.ExpectMain("3 9 2 1", """
            int a[4] = { 1, 2, 3, 4 }; int *p = &a[3]; int **q = &p;
            show(p[-1]); **q = 9; show(a[3]); (*q) -= 2; show(*p); show(p > a);
            """);
    }

    [Fact]
    public void Volatile_reads_are_not_merged()
    {
        CompilerOutput output = CProgram.Compile("volatile int flag; int f() { int a = flag; int b = flag; flag = 1; flag = 2; return a + b; }");
        Assert.True(output.Success);
        Assert.Equal(2, output.Assembly.Split('\n').Count(line => line.Contains("LD ") && line.Contains("[flag]")));
        Assert.Equal(2, output.Assembly.Split('\n').Count(line => line.Contains("ST ") && line.Contains("[flag]")));
    }

    [Fact]
    public void More_values_than_registers()
    {
        CProgram.ExpectMain("300 78", """
            show(many(1, 2, 3, 4)); int s = 0;
            for (int i = 0; i < 3; i++) for (int j = 0; j < 4; j++) s += i * 4 + j + (s < 0);
            show(s + 12);
            """, """
            int id(int n) { return n; }
            int many(int a, int b, int c, int d) {
                int e = id(a + b), f = id(b + c), g = id(c + d), h = id(d + a), i = id(e + f), j = id(g + h), k = id(i + j), l = id(k + a);
                return (a + b + c + d + e + f + g + h + i + j + k + l) * 0 + 300 + (l - k - a);
            }
            """);
    }

    [Fact]
    public void Chars_and_trits_keep_their_size()
    {
        CProgram.ExpectMain("-9841 1 -9841 -1", """
            char c = 9841; c++; show(c);
            trit t = 0; t--; t--; show(t);
            char d[2]; d[0] = 9842; d[1] = 5; show(d[0]);
            show((trit)5);
            """);
    }

    [Fact]
    public void Text_is_unicode()
    {
        CProgram.ExpectMain("\u2550\u00e9 9552 3", """
            puts("\u{2550}é "); show('\u{2550}'); show(sizeof("é═"));
            """);
    }
}
