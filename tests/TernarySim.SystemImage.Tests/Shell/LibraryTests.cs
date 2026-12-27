using TernarySim.Core;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>The C library, on a bare machine.</summary>
public sealed class LibraryTests
{
    private static string OutputOf(string body, string top = "")
    {
        string source = $$"""
            #include <stdio.h>
            #include <stdlib.h>
            #include <string.h>
            #include <ctype.h>
            #include <setjmp.h>
            #include <time.h>
            #include <dos.h>
            #include <expr.h>
            {{top}}
            int main(int argc, char **argv) {
            {{body}}
                return 0;
            }
            """;
        (string output, int code) = LibraryHost.Run(source);
        Assert.Equal(0, code);
        return output;
    }

    [Fact]
    public void Main_GetsItsArguments_AndItsResultIsTheExitCode()
    {
        (string output, int code) = LibraryHost.Run("""
            #include <stdio.h>
            int main(int argc, char **argv) { printf("%d %s", argc, argv[0]); return 7; }
            """);
        Assert.Equal("1 TEST", output);
        Assert.Equal(7, code);
    }

    [Theory]
    [InlineData("%d|%5d|%-5d|%05d|%+d", "42,42,42,42,42", "42|   42|42   |00042|+42")]
    [InlineData("%d|%5d|%-5d|%05d|% d", "-42,-42,-42,-42,42", "-42|  -42|-42  |-0042| 42")]
    [InlineData("%d %d", "193710244,-193710244", "193710244 -193710244")]
    [InlineData("%x %X %o %b", "255,255,8,5", "ff FF 10 101")]
    [InlineData("%s|%6s|%-6s|%.2s|%.*s", "\"abc\",\"abc\",\"abc\",\"abc\",1,\"abc\"", "abc|   abc|abc   |ab|a")]
    [InlineData("%c%c%%", "'a','\\u{2550}'", "a\u2550%")]
    [InlineData("%t %t %t %09t", "6,-6,0,5", "1T0 T10 0 0000001TT")]
    [InlineData("%z %z %z %03z", "67,-13,13,1", "2D M D 001")]
    [InlineData("%*d|%-*d|%.3d", "4,7,4,7,7", "   7|7   |007")]
    [InlineData("%q %d", "3", "%q 3")]
    public void Printf_Formats(string format, string arguments, string expected)
    {
        Assert.Equal(expected, OutputOf($"printf(\"{format}\", {arguments});"));
    }

    [Fact]
    public void Printf_AgreesWithTheHostOnRandomNumbers()
    {
        Random random = new(5);
        List<int> numbers = [.. Enumerable.Range(0, 40).Select(_ => random.Next(-193_710_244, 193_710_245))];
        string list = string.Join(',', numbers);
        string output = OutputOf("for (int i = 0; i < 40; i++) printf(\"%d %t\\n\", n[i], n[i]);", $"int n[] = {{ {list} }};");
        string expected = string.Concat(numbers.Select(n => $"{n} {Trits(n)}\n"));
        Assert.Equal(expected, output);
    }

    private static string Trits(int value)
    {
        string text = "";
        do
        {
            int digit = T3.GetTrit(value, 0);
            text = "T01"[digit + 1] + text;
            value = (value - digit) / 3;
        }
        while (value != 0);
        return text;
    }

    [Fact]
    public void Snprintf_CutsAndCounts()
    {
        Assert.Equal("10 abcd|5 12345", OutputOf("""
            char small[5];
            char large[27];
            int n = snprintf(small, 5, "%s", "abcdefghij");
            printf("%d %s|", n, small);
            n = sprintf(large, "%d", 12345);
            printf("%d %s", n, large);
            """));
    }

    [Theory]
    [InlineData("42", 0, 42)]
    [InlineData("-42", 0, -42)]
    [InlineData("0t1T0", 0, 6)]
    [InlineData("0t+-0", 0, 6)]
    [InlineData("0t1+1", 0, 1)]
    [InlineData("-0t1-1", 0, -1)]
    [InlineData("1-1", 3, 1)]
    [InlineData("+T0", 3, 6)]
    [InlineData("0z2D", 0, 67)]
    [InlineData("0z01M", 0, 14)]
    [InlineData("0x1F", 0, 31)]
    [InlineData("1T0", 3, 6)]
    [InlineData("T", 3, -1)]
    [InlineData("ff", 16, 255)]
    [InlineData("  12abc", 10, 12)]
    [InlineData("0", 0, 0)]
    public void Strtol_ReadsEveryLiteral(string text, int numberBase, int expected)
    {
        Assert.Equal(expected.ToString(), OutputOf($"printf(\"%d\", strtol(\"{text}\", NULL, {numberBase}));"));
    }

    [Fact]
    public void Itoa_UndoesStrtol()
    {
        Assert.Equal("ok", OutputOf("""
            int bases[] = { 2, 3, 8, 10, 16, 27 };
            char text[36];
            int bad = 0;
            srand(9);
            for (int i = 0; i < 100; i++) {
                int n = rand() - rand();
                for (int b = 0; b < 6; b++) {
                    if (strtol(itoa(n, text, bases[b]), NULL, bases[b]) != n) { bad++; }
                }
            }
            printf(bad ? "bad %d" : "ok", bad);
            """));
    }

    [Fact]
    public void Strings()
    {
        Assert.Equal("11 hello world|-1 0 1|0|wor|ld|HELLO|b:c:|3|(null)", OutputOf("""
            char a[27];
            strcpy(a, "hello");
            strcat(a, " world");
            printf("%d %s|", strlen(a), a);
            printf("%d %d %d|", strcmp("a", "b"), strcmp("ab", "ab"), strcmp("b", "a"));
            printf("%d|", stricmp("Hello", "hELLO"));
            printf("%.3s|%s|", strstr(a, "wor"), strrchr(a, 'l'));
            a[5] = 0;
            printf("%s|", strupr(a));
            strcpy(a, ",b,,c");
            for (char *p = strtok(a, ","); p; p = strtok(NULL, ",")) { printf("%s:", p); }
            printf("|%d|%s", strcspn("abc=1", "="), strchr("abc", 'x'));
            """));
    }

    [Fact]
    public void Memory_BlocksOfEveryLengthAreCopiedAndMoved()
    {
        Assert.Equal("ok", OutputOf("""
            int bad = 0;
            for (int n = 0; n < 40; n++) {
                for (int i = 0; i < 60; i++) { a[i] = i + 1; b[i] = 0; }
                memcpy(b, a, n);
                for (int i = 0; i < 60; i++) { bad += b[i] != (i < n ? i + 1 : 0); }
                memmove(a + 3, a, n);
                for (int i = 0; i < n; i++) { bad += a[i + 3] != i + 1; }
                bad += a[n + 3] != n + 4;
                memmove(a, a + 3, n);
                for (int i = 0; i < n; i++) { bad += a[i] != i + 1; }
                memset(b, -9841, n);
                for (int i = 0; i < 60; i++) { bad += b[i] != (i < n ? -9841 : 0); }
            }
            printf(bad ? "bad %d" : "ok", bad);
            """, "char a[60]; char b[60];"));
    }

    [Fact]
    public void Malloc_BlocksDoNotOverlap_AndAreReused()
    {
        Assert.Equal("ok reused", OutputOf("""
            int bad = 0;
            srand(3);
            for (int round = 0; round < 400; round++) {
                int i = rand() % 40;
                if (p[i]) {
                    for (int k = 0; k < size[i]; k++) { bad += p[i][k] != i; }
                    if (round % 3) { free(p[i]); p[i] = NULL; continue; }
                    int larger = size[i] + rand() % 100;
                    p[i] = realloc(p[i], larger);
                    for (int k = 0; k < size[i]; k++) { bad += p[i][k] != i; }
                    size[i] = larger;
                } else {
                    size[i] = rand() % 300 + 1;
                    p[i] = malloc(size[i]);
                }
                memset(p[i], i, size[i]);
            }
            printf(bad ? "bad %d" : "ok", bad);
            char *one = malloc(20);
            free(one);
            if (malloc(20) == one) { printf(" reused"); }
            """, "char *p[40]; int size[40];"));
    }

    [Fact]
    public void Qsort_AndBsearch()
    {
        Assert.Equal("sorted found missing abc ACE bee", OutputOf("""
            for (int i = 0; i < 300; i++) { n[i] = rand() % 100 - 50; }
            qsort(n, 300, sizeof(int), numbers);
            int ok = 1;
            for (int i = 1; i < 300; i++) { ok = ok && n[i - 1] <= n[i]; }
            qsort(n, 300, sizeof(int), numbers);
            for (int i = 1; i < 300; i++) { ok = ok && n[i - 1] <= n[i]; }
            printf(ok ? "sorted" : "wrong");
            printf(bsearch(&n[77], n, 300, sizeof(int), numbers) ? " found" : " lost");
            int no = 999;
            printf(bsearch(&no, n, 300, sizeof(int), numbers) ? " found" : " missing");
            char *s[] = { "bee", "ACE", "abc" };
            qsort(s, 3, sizeof(char *), words);
            printf(" %s %s %s", s[0], s[1], s[2]);
            """, """
            int n[300];
            int numbers(const void *a, const void *b) { return *(int *)a - *(int *)b; }
            int words(const void *a, const void *b) { return stricmp(*(char **)a, *(char **)b); }
            """));
    }

    [Fact]
    public void Sscanf_TakesValuesOut()
    {
        Assert.Equal("5: 12 -7 6 word x|1|-9842", OutputOf("""
            int a, b, c;
            char w[9];
            char x;
            int found = sscanf("12, -7 1T0 word x", "%d, %d %t %s %c", &a, &b, &c, w, &x);
            printf("%d: %d %d %d %s %c|", found, a, b, c, w, x);
            printf("%d|", sscanf("5 q", "%d %d", &a, &b));
            printf("%d", sscanf("", "%d", &a));
            """));
    }

    [Fact]
    public void Setjmp_JumpsBackOutOfNestedCalls()
    {
        Assert.Equal("start back 5", OutputOf("""
            int keep = 5;
            printf("start");
            if (setjmp(place) == 0) { deep(9); }
            printf(" back %d", keep);
            """, "jmp_buf place; void deep(int n) { if (n == 0) { longjmp(place, 1); } deep(n - 1); }"));
    }

    [Fact]
    public void Exit_RunsAtexitFunctionsBackwards_AndFlushes()
    {
        (string output, int code) = LibraryHost.Run("""
            #include <stdio.h>
            #include <stdlib.h>
            void one(void) { printf("1"); }
            void two(void) { printf("2"); }
            int main(void) { atexit(one); atexit(two); printf("0"); exit(3); return 0; }
            """);
        Assert.Equal("021", output);
        Assert.Equal(3, code);
    }

    [Fact]
    public void Environment_IsSetChangedAndRemoved()
    {
        Assert.Equal("(null) one two (null) C=3", OutputOf("""
            printf("%s", getenv("A"));
            setenv("A", "one");
            printf(" %s", getenv("a"));
            setenv("A", "two");
            setenv("C", "3");
            printf(" %s", getenv("A"));
            setenv("A", NULL);
            printf(" %s %s", getenv("A"), envstring(0));
            """));
    }

    [Fact]
    public void Time_ConvertsBothWays()
    {
        Assert.Equal("Thu Jan 01 00:00:00 2026\nThu Feb 29 12:30:45 2024\nSun Mar 01 00:00:00 2026\n60 ok", OutputOf("""
            int t = 0;
            printf("%s", asctime(localtime(&t)));
            struct tm m;
            memset(&m, 0, sizeof(m));
            m.tm_year = 124; m.tm_mon = 1; m.tm_mday = 29; m.tm_hour = 12; m.tm_min = 30; m.tm_sec = 45;
            t = mktime(&m);
            printf("%s", asctime(localtime(&t)));
            t = 59 * 86400;
            printf("%s", asctime(localtime(&t)));
            printf("%d ", localtime(&t)->tm_yday + 1);
            int bad = 0;
            for (int i = -190000000; i < 190000000; i += 7654321) { m = *localtime(&i); bad += mktime(&m) != i; }
            printf(bad ? "bad" : "ok");
            """));
    }

    [Theory]
    [InlineData("*.C", "HELLO.C", true)]
    [InlineData("*.c", "HELLO.C", true)]
    [InlineData("*.C", "HELLO.CC", false)]
    [InlineData("*.*", "README", true)]
    [InlineData("*", "A.B", true)]
    [InlineData("H?LLO.*", "HELLO.TXT", true)]
    [InlineData("*L*O*", "HELLO", true)]
    [InlineData("A*B*C", "AXXBYYBC", true)]
    [InlineData("?", "", false)]
    [InlineData("HELLO", "HELL", false)]
    public void PathMatch(string pattern, string name, bool expected)
    {
        Assert.Equal(expected ? "1" : "0", OutputOf($"printf(\"%d\", path_match(\"{pattern}\", \"{name}\"));"));
    }

    [Fact]
    public void Paths_AreTakenApartAndJoined()
    {
        Assert.Equal(@"B.TXT .TXT C:\A\ C:\A\B C:\X []", OutputOf("""
            char p[PATH_MAX];
            printf("%s %s ", path_name("C:\\A\\B.TXT"), path_extension("C:\\A.B\\B.TXT"));
            path_folder("C:\\A\\B.TXT", p);
            printf("%s ", p);
            path_join(p, p, "B");
            printf("%s ", p);
            path_join(p, "C:\\", "X");
            printf("%s [%s]", p, path_extension("C:\\A.B\\C"));
            """));
    }

    [Theory]
    [InlineData("1 + 2 * 3", "7 ")]
    [InlineData("(1 + 2) * 3", "9 ")]
    [InlineData("-(4 - 10) / 4", "1 ")]
    [InlineData("0t1T0 + 0z1", "7 ")]
    [InlineData("0t1+1", "2 ")]
    [InlineData("0t1-0t1+0t+-0", "6 ")]
    [InlineData("1 << 4", "81 ")]
    [InlineData("100 >> 2", "11 ")]
    [InlineData("2 <=> 5", "-1 ")]
    [InlineData("14 @ 4", "-4 ")]
    [InlineData("10 % 4 == 2", "1 ")]
    [InlineData("5 / 0", "0 division by zero")]
    [InlineData("(5", "5 a ) is missing")]
    [InlineData("5 +", "5 something is missing at the end")]
    [InlineData("x", "0 unknown name")]
    [InlineData("193710244 - 1", "193710243 ")]
    [InlineData("193710245", "193710244 this number does not fit into 18 trits")]
    [InlineData("--5", "5 ")]
    public void Expression(string text, string expected)
    {
        Assert.Equal(expected, OutputOf($$"""
            const char *p = "{{text}}";
            char *error = "";
            int value;
            char *none = NULL;
            value = expression(&p, &none, NULL);
            printf("%d %s", value, none ? none : error);
            """));
    }

    /// <summary>A word counts 193,710,244 seconds, a little more than 2242 days.</summary>
    [Theory]
    [InlineData("2026, 1, 1, 0, 0, 0", "0 2026-01-01 00:00:00 Thu 001")]
    [InlineData("2025, 12, 31, 23, 59, 59", "-1 2025-12-31 23:59:59 Wed 365")]
    [InlineData("2032, 2, 21, 0, 24, 4", "193710244 2032-02-21 00:24:04 Sat 052")]
    [InlineData("2019, 11, 11, 23, 35, 56", "-193710244 2019-11-11 23:35:56 Mon 315")]
    [InlineData("2028, 14, 1, 25, 61, 61", "97466521 2029-02-02 02:02:01 Fri 033")]
    [InlineData("2027, -1, 0, 0, 0, -1", "26179199 2026-10-30 23:59:59 Fri 303")]
    [InlineData("2032, 1, 52, 0, 0, 0", "193708800 2032-02-21 00:00:00 Sat 052")]
    public void Mktime_WorksUpToTheEndsOfAWord(string fields, string expected)
    {
        Assert.Equal(expected, OutputOf($$"""
            int f[] = { {{fields}} };
            struct tm t;
            char text[40];
            t.tm_year = f[0] - 1900; t.tm_mon = f[1] - 1; t.tm_mday = f[2];
            t.tm_hour = f[3]; t.tm_min = f[4]; t.tm_sec = f[5];
            int seconds = mktime(&t);
            strftime(text, 40, "%Y-%m-%d %H:%M:%S %a %j", &t);
            printf("%d %s", seconds, text);
            """));
    }

    [Theory]
    [InlineData("2032, 2, 21, 0, 24, 5")]
    [InlineData("2019, 11, 11, 23, 35, 55")]
    [InlineData("2033, 1, 1, 0, 0, 0")]
    [InlineData("2000, 1, 1, 0, 0, 0")]
    [InlineData("2038, 1, 19, 3, 14, 7")]
    [InlineData("1900, 1, 1, 0, 0, 0")]
    [InlineData("193710244, 1, 1, 0, 0, 0")]
    [InlineData("2026, 193710244, 1, 0, 0, 0")]
    [InlineData("2026, 1, -193710244, 0, 0, 0")]
    [InlineData("2026, 1, 1, 193710244, 193710244, 193710244")]
    [InlineData("2026, 1, 1, 0, 0, -193710244")]
    public void Mktime_RefusesTimesThatDoNotFit(string fields)
    {
        Assert.Equal("-1 -13 same", OutputOf($$"""
            int f[] = { {{fields}} };
            struct tm t;
            struct tm before;
            memset(&t, 0, sizeof(t));
            t.tm_year = f[0] - 1900; t.tm_mon = f[1] - 1; t.tm_mday = f[2];
            t.tm_hour = f[3]; t.tm_min = f[4]; t.tm_sec = f[5];
            t.tm_wday = 77;
            before = t;
            int seconds = mktime(&t);
            printf("%d %d %s", seconds, errno, memcmp(&t, &before, sizeof(t)) ? "changed" : "same");
            """));
    }

    [Fact]
    public void Fclose_SaysWhyItFailed()
    {
        Assert.Equal("1 1", OutputOf("""
            FILE *f = fopen("C:\\T\\X.TXT", "w");
            int handle = f->handle;
            dos_close(handle);
            int expected = dos_close(handle);
            errno = 0;
            int result = fclose(f);
            printf("%d %d", result == EOF, errno == expected && errno < 0);
            """));
    }

    [Fact]
    public void Localtime_UndoesMktime_NearTheLimits()
    {
        Assert.Equal("ok", OutputOf("""
            int starts[] = { -193710244, -193708900, -86402, -2, 86397, 63071998, 193708700, 193710241 };
            int bad = 0;
            for (int i = 0; i < 8; i++) {
                for (int k = 0; k < 4; k++) {
                    int n = starts[i] + k;
                    struct tm t = *localtime(&n);
                    if (t.tm_hour < 0 || t.tm_hour > 23 || t.tm_min < 0 || t.tm_sec < 0 || mktime(&t) != n) { bad++; }
                }
            }
            printf(bad ? "bad %d" : "ok", bad);
            """));
    }

    [Fact]
    public void Output_WithoutMemoryForABuffer_StillAppears()
    {
        Assert.Equal("7|   abc|xy\nputs\nerr", OutputOf("""
            for (int size = 100000; size > 0; size /= 3) {
                while (malloc(size)) { }
            }
            printf("%d|%6s|", 7, "abc");
            putchar('x');
            fwrite("y\n", 1, 2, stdout);
            puts("puts");
            fprintf(stderr, "%s", "err");
            """));
    }

    [Fact]
    public void Expression_RefusesEndlessNesting()
    {
        // Every level needs stack, and a program has only 6561 trytes of it.
        Assert.Equal("7 |too many levels|too many levels", OutputOf("""
            char text[480];
            char *error = "";
            const char *p = "((((((((((((((((7))))))))))))))))";
            printf("%d %s|", expression(&p, &error, NULL), error);
            memset(text, '(', 479);
            p = text;
            expression(&p, &error, NULL);
            printf("%s|", error);
            memset(text, '-', 479);
            p = text;
            error = NULL;
            expression(&p, &error, NULL);
            printf("%s", error);
            """));
    }

    [Fact]
    public void SmallProgram_StaysSmall()
    {
        int size = LibraryHost.Compile("int main(void) { return 0; }").Image.Length;
        Assert.True(size < 400, $"An empty program takes {size} trytes.");
    }
}
