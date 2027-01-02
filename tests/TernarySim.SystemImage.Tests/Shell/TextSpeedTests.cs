using System.Text.RegularExpressions;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>The functions of string.h, ctype.h and stdio.h that nearly every program uses: the same answers as plain loops, and what they cost.</summary>
public sealed class TextSpeedTests(ITestOutputHelper output)
{
    private const string Head = """
        #include <stdio.h>
        #include <string.h>
        #include <stdlib.h>
        #include <ctype.h>
        #include <dos.h>
        static char a[600], b[600], c[600];

        """;

    /// <summary>Random texts with few different letters, so that they are often equal for a while, of both cases and with letters beyond ASCII.</summary>
    [Fact]
    public void They_answer_like_plain_loops()
    {
        string program = Head + """
            static const int letters[] = { 'a', 'A', 'b', 'B', 'z', 'Z', '[', '`', '{', '@', 224, 192, 945, 913, 1104, 1024, 127, 128, -5, 9841, '\n', ' ' };
            static int up(int x) { return toupper(x); }
            static int sign(int x) { return x <=> 0; }
            static int wrong(const char *what, int i) { printf("%s %d\n", what, i); return exit(1), 0; }
            static int compare(const char *p, const char *q, int n, int fold, int zero)
            {
                for (int i = 0; i < n; i++) {
                    int x = fold ? up(p[i]) : p[i], y = fold ? up(q[i]) : q[i];
                    if (x != y) return x - y;
                    if (zero && p[i] == 0) return 0;
                }
                return 0;
            }
            int main(void)
            {
                srand(7);
                for (int round = 0; round < 1500; round++) {
                    int length = rand() % 5 == 0 ? rand() % 500 : rand() % 12, set = 1 + rand() % 22, n = rand() % (length + 4), value, at, all;
                    for (int i = 0; i < length; i++) {
                        a[i] = letters[rand() % set];
                        b[i] = rand() % 30 ? a[i] : letters[rand() % set];
                        if (rand() % 3 == 0 && a[i] >= 'a' && a[i] <= 'z') b[i] = a[i] - 32;
                    }
                    a[length] = b[length] = 0;
                    if (rand() % 4 == 0) b[rand() % (length + 1)] = 0;
                    if (strcmp(a, b) != compare(a, b, 600, 0, 1)) wrong("strcmp", round);
                    if (strncmp(a, b, n) != compare(a, b, n, 0, 1)) wrong("strncmp", round);
                    if (stricmp(a, b) != compare(a, b, 600, 1, 1)) wrong("stricmp", round);
                    if (strnicmp(a, b, n) != compare(a, b, n, 1, 1)) wrong("strnicmp", round);
                    if (memcmp(a, b, n) != compare(a, b, n, 0, 0)) wrong("memcmp", round);
                    value = letters[rand() % 22];
                    for (at = 0; at < length && a[at] != value; at++) { }
                    if (strchr(a, value) != (at < length ? a + at : NULL) || strchr(a, 0) != a + length) wrong("strchr", round);
                    if (n > length) n = length;
                    if (memchr(a, value, n) != (at < n ? a + at : NULL)) wrong("memchr", round);
                    c[0] = value; c[1] = 0;
                    if (strcspn(a, c) != at) wrong("strcspn", round);
                    c[1] = letters[rand() % 22]; c[2] = 0;
                    for (all = 0; all < length && a[all] != c[0] && a[all] != c[1]; all++) { }
                    if (strcspn(a, c) != all) wrong("strcspn of two", round);
                    for (all = 0; all < length && (a[all] == c[0] || a[all] == c[1]); all++) { }
                    if (strspn(a, c) != all) wrong("strspn", round);
                }
                if (strncmp("a", "b", 0) || strnicmp("a", "b", 0) || memcmp("a", "b", 0) || memchr("a", 'a', 0) || strncmp("a", "b", -3)) wrong("nothing", 0);
                if (memchr("abc", 'a' + 19683, 3) || strchr("abc", 'a' + 19683)) wrong("no tryte is that large", 0);
                for (int i = -300; i < 1300; i++) {
                    int capital = i >= 'a' && i <= 'z' || i >= 224 && i <= 254 && i != 247 || i >= 945 && i <= 969 && i != 962 || i >= 1072 && i <= 1103 ? i - 32 : i >= 1104 && i <= 1119 ? i - 80 : i;
                    if (toupper(i) != capital || capital != i && tolower(capital) != i || i < 65 && tolower(i) != i) wrong("toupper", i);
                }
                printf("right");
                return 0;
            }
            """;
        Assert.Equal("right", ShellSystem.Boot((@"C:\T\X.EXE", program)).Run(@"t\x", 4_000_000_000).Trim());
    }

    /// <summary>Lines of all lengths around the buffer of a file and around the room of the caller, with fgets and with getc.</summary>
    [Fact]
    public void Lines_come_whole()
    {
        string program = Head + """
            int main(void)
            {
                static char all[40000];
                static char line[1700];
                int length = 0, at = 0;
                FILE *f = fopen("C:\\T\\F", "w");
                srand(3);
                for (int i = 0; i < 120; i++) {
                    int n = i % 3 == 0 ? rand() % 1600 : rand() % 60;
                    while (n-- > 0) all[length++] = rand() % 50 ? 33 + rand() % 90 : 0;
                    if (i < 119) all[length++] = '\n';
                }
                fwrite(all, 1, length, f);
                fclose(f);
                f = fopen("C:\\T\\F", "r");
                while (at < length) {
                    int room = rand() % 4 ? 1700 : 2 + rand() % 100, n = 0;
                    line[0] = 55;
                    if (rand() % 5 == 0) {
                        if (getc(f) != all[at++]) { printf("getc at %d", at); return 1; }
                        continue;
                    }
                    if (fgets(line, room, f) != line) { printf("fgets at %d", at); return 1; }
                    while (n < room - 1 && at + n < length && (n == 0 || all[at + n - 1] != '\n')) n++;
                    if (memcmp(line, all + at, n) || line[n]) { printf("line at %d", at); return 1; }
                    at += n;
                    if (ftell(f) != at) { printf("ftell at %d", at); return 1; }
                }
                if (fgets(line, 50, f) || !feof(f) || line[0] == 55) { printf("end"); return 1; }
                printf("right");
                return 0;
            }
            """;
        Assert.Equal("right", ShellSystem.Boot((@"C:\T\X.EXE", program)).Run(@"t\x", 4_000_000_000).Trim());
    }

    /// <summary>The short way of printf against the long one, which %i and %u take: into strings that are too short, into files, with all widths and flags.</summary>
    [Fact]
    public void Printf_has_two_ways_with_one_answer()
    {
        string program = Head + """
            static const int values[] = { 0, 1, -1, 9, 10, -10, 12345, -12345, 193710244, -193710244, 999999, 1000000 };
            static const char *texts[] = { "", "a", "README.TXT", "a text that is longer than every width in here", NULL };
            static char format[2][40], out[2][200];
            int main(void)
            {
                static const char *flags[] = { "", "-", "0", "-0" };
                FILE *f[2] = { fopen("C:\\T\\A", "w"), fopen("C:\\T\\B", "w") };
                int n[2], x, y;
                for (int flag = 0; flag < 4; flag++) for (int width = -1; width < 15; width++) for (int v = 0; v < 12; v++) for (int size = 200; size > 0; size -= size > 20 ? 185 : 3) {
                    for (int way = 0; way < 2; way++) {
                        if (width < 0) sprintf(format[way], "<%%%s%c>", flags[flag], way ? 'i' : 'd'); else sprintf(format[way], "<%%%s%i%c>", flags[flag], width, way ? 'i' : 'd');
                        memset(out[way], 'x', 200);
                        n[way] = snprintf(out[way], size, format[way], values[v]);
                        if (size == 200) fprintf(f[way], format[way], values[v]);
                    }
                    if (n[0] != n[1] || memcmp(out[0], out[1], 200)) { printf("%s of %i in %i: %s and %s", format[0], values[v], size, out[0], out[1]); return 1; }
                }
                for (int v = 0; v < 5; v++) for (int width = 0; width < 14; width++) for (int most = -1; most < 12; most++) for (int left = 0; left < 2; left++) {
                    const char *s = texts[v] ? texts[v] : "(null)";
                    int length = strlen(s), at = 0;
                    if (most >= 0 && length > most) length = most;
                    if (most < 0) sprintf(format[0], "%%%s%is", left ? "-" : "", width); else sprintf(format[0], "%%%s%i.%is", left ? "-" : "", width, most);
                    if (width == 0) { if (left) continue; if (most < 0) strcpy(format[0], "%s"); else sprintf(format[0], "%%.%is", most); }
                    memset(out[1], 0, 200);
                    if (!left) while (at < width - length) out[1][at++] = ' ';
                    memcpy(out[1] + at, s, length);
                    at += length;
                    while (at < width) out[1][at++] = ' ';
                    if (sprintf(out[0], format[0], texts[v]) != at || strcmp(out[0], out[1])) { printf("%s: %s and %s", format[0], out[0], out[1]); return 1; }
                }
                fclose(f[0]); fclose(f[1]);
                f[0] = fopen("C:\\T\\A", "r"); f[1] = fopen("C:\\T\\B", "r");
                do { x = getc(f[0]); y = getc(f[1]); } while (x == y && x != EOF);
                printf(x == y ? "right" : "the files differ");
                return 0;
            }
            """;
        Assert.Equal("right", ShellSystem.Boot((@"C:\T\X.EXE", program)).Run(@"t\x", 4_000_000_000).Trim());
    }

    /// <summary>Cycles for each of 200 characters, the call included.</summary>
    [Fact]
    public void Each_character_costs_a_few_cycles()
    {
        (string Call, double Most)[] calls =
        [
            ("strncmp(a, b, 200)", 10), ("stricmp(a, b)", 11), ("stricmp(a, c)", 32), ("memcmp(a, b, 200)", 6), ("memchr(a, 'z', 200)", 7), ("strchr(a, 'z')", 8),
            ("strcspn(a, \"\\n\")", 14), ("for (int k = 0; k < 200; k++) sum += toupper(a[k])", 40), ("fgets(line, 300, f)", 30),
            // One line of a directory, and 20 short copies.
            ("sprintf(line, \"%-16s %10d  %04d-%02d-%02d\\n\", \"README.TXT\", 12345, 2027, 1, 2)", 19), ("for (int k = 0; k < 20; k++) memcpy(line, a, k)", 9), ("for (int k = 0; k < 20; k++) memset(line, 0, k)", 8),
        ];
        string body = string.Concat(calls.Select((c, i) => $"start = dos_millis();\nfor (int i = 0; i < 500; i++) {{ {c.Call}; }}\nprintf(\"{i}=%d\\n\", dos_millis() - start);\n"));
        string program = Head + """
            int main(void)
            {
                static char line[300];
                int start, sum = 0;
                FILE *f = fopen("C:\\T\\LINES", "w");
                for (int i = 0; i < 200; i++) a[i] = b[i] = 'a' + i % 25, c[i] = 'A' + i % 25;
                for (int i = 0; i < 500; i++) fputs(a, f), fputs("\n", f);
                fclose(f);
                f = fopen("C:\\T\\LINES", "r");

            """ + body + "return sum == 1;\n}\n";
        string shown = ShellSystem.Boot((@"C:\T\X.EXE", program)).Run(@"t\x", 4_000_000_000);
        List<string> slow = [];
        foreach (Match m in Regex.Matches(shown, @"(\d+)=(\d+)"))
        {
            (string call, double most) = calls[int.Parse(m.Groups[1].Value)];
            double cycles = int.Parse(m.Groups[2].Value) * 5000.0 / 500 / 200;
            output.WriteLine($"MEASURED {cycles,6:F1} {call}");
            if (cycles > most)
            {
                slow.Add($"{call}: {cycles:F1}, limit {most}");
            }
        }
        Assert.Equal(calls.Length, Regex.Count(shown, @"\d+=\d+"));
        Assert.True(slow.Count == 0, string.Join('\n', slow));
    }
}
