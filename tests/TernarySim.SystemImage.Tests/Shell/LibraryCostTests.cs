using System.Text.RegularExpressions;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>What one call of a function costs that programs use all the time. LibraryModelTests and TextSpeedTests look at the answers.</summary>
public sealed class LibraryCostTests(ITestOutputHelper output)
{
    private const int Times = 2000;

    /// <summary>The functions in assembly against plain C, with what is easy to get wrong: ends, signs, prefixes, and numbers that are just too large.</summary>
    [Fact]
    public void They_answer_like_plain_C()
    {
        const string program = """
            #include <stdio.h>
            #include <stdlib.h>
            #include <string.h>
            #include <bits.h>
            int __strtol_rest(const char *s, char **end, int base);
            int __grow(int *a, int count, int by, int carry);
            static const char *texts[] = {
                "", "0", "-0", "+7", "12345", "-12345", "  42 rest", "193710244", "193710245", "-193710244", "-193710245", "193710239", "1937102440", "99999999999999",
                "0t1T0", "0T1", "0z1", "0x1F", "0x", "0b1", "0:", "-0x10", "--5", "+-5", "- 5", "\t5", "\n\r 6x", "9/", "/9", ":9", "0019371024", "00193710245", "abc", "-", "+", " ", "5-3", "1e5"
            };
            static int plain_bits(int n) { int r = 0, p = 1; n %= 262144; if (n < 0) n += 262144; for (; n; n /= 2, p *= 3) r += n % 2 * p; return r; }
            static int plain_int(int b) { int n = 0, p = 1; for (; b; p *= 2) { int rest = b >> 1; n += (b - rest * 3) * p; b = rest; } return n; }
            static int plain_grow(int *a, int count, int by, int carry) { for (; count--; a++) { int n = *a * by + carry; carry = n / 6561; *a = n - carry * 6561; } return carry; }
            static int wrong(const char *what, int i, int a, int b) { printf("%s %i: %i and %i\n", what, i, a, b); return exit(1), 0; }
            int main(void)
            {
                static const int edges[] = { 0, 1, -1, 15, 16, 255, 256, 65535, 65536, 262143, 262144, 262145, -131072, -131073, -262144, 193710244, -193710244 };
                int a[6], b[6];
                for (int i = 0; i < sizeof(texts) / sizeof(texts[0]); i++) for (int base = 0; base < 11; base += base ? 7 : 3) {
                    char *x = "x", *y = "y";
                    int one = strtol(texts[i], &x, base), two = __strtol_rest(texts[i], &y, base);
                    if (one != two || x != y || strtol(texts[i], NULL, base) != two) wrong(texts[i], base, one, two);
                }
                srand(5);
                for (int i = 0; i < 1500; i++) {
                    int n = i < 17 ? edges[i] : i % 3 ? rand() % 262144 : rand() - rand() / 2, m = rand() % 262144, by = i % 4 == 0 ? 10 : i % 4 == 1 ? 3 : rand() % 29524, x, y;
                    if (bits(n) != plain_bits(n)) wrong("bits", n, bits(n), plain_bits(n));
                    if (bits_int(bits(m)) != m) wrong("bits_int", m, bits_int(bits(m)), m);
                    if (bits_int(n) != plain_int(n)) wrong("bits_int of any word", n, bits_int(n), plain_int(n));
                    x = 0;
                    y = n % 262144 + (n < 0) * 262144;
                    for (int p = 1; p < 262144; p += p) x += (y / p + m / p) % 2 * p;
                    if (int_xor(n, m) != x || n >= 0 && bits_xor(bits(n), bits(m)) != bits(x)) wrong("int_xor", n, int_xor(n, m), x);
                    for (int k = 0; k < 6; k++) a[k] = b[k] = rand() % 4 ? rand() % 6561 : 6560 * (rand() % 2);
                    x = rand() % 3 ? 0 : rand() % by;
                    y = plain_grow(b, 1 + i % 6, by, x);
                    x = __grow(a, 1 + i % 6, by, x);
                    if (x != y || memcmp(a, b, sizeof(a))) wrong("grow", by, x, y);
                }
                printf("right");
                return 0;
            }
            """;
        Assert.Equal("right", LibraryHost.Run(program).Output);
    }

    /// <summary>Cycles for a call. Each limit is about a sixth above what was measured on 2027-01-01.</summary>
    [Theory]
    [InlineData("getc(f)", 45)]
    [InlineData("putc('x', g)", 56)]
    [InlineData("atoi(w)", 145)]
    [InlineData("strtol(w, &end, 10)", 135)]
    [InlineData("sprintf(c, \"%d\", n)", 560)]
    [InlineData("sprintf(c, \"%c\", 65)", 390)]
    [InlineData("sprintf(c, \"%09t\", n)", 630)]
    [InlineData("sprintf(c, \"%03z\", n)", 480)]
    [InlineData("sprintf(c, \"%-16s %10d  %s\", w, n, w)", 1090)]
    [InlineData("fprintf(g, \"%d\\n\", n)", 650)]
    [InlineData("sprintf(c, \"%.2f\", 1.5)", 4200)]
    [InlineData("atof(\"3.14159\")", 11200)]
    [InlineData("bits(n)", 140)]
    [InlineData("bits_int(0t110000111001)", 75)]
    [InlineData("int_xor(n, 99)", 320)]
    public void A_call_costs_little(string call, int most)
    {
        string program = $$"""
            #include <stdio.h>
            #include <stdlib.h>
            #include <bits.h>
            #include <dos.h>
            static char c[200], w[20] = "12345", *end;
            static int n = 12345;
            int main(void)
            {
                FILE *f = fopen("C:\\T\\IN", "r"), *g = fopen("C:\\T\\OUT", "w");
                int start, none;
                getc(f);
                putc('x', g);
                start = dos_millis();
                for (int i = 0; i < {{Times}}; i++) { }
                none = dos_millis() - start;
                start = dos_millis();
                for (int i = 0; i < {{Times}}; i++) { {{call}}; }
                printf("=%d", dos_millis() - start - none);
                return 0;
            }
            """;
        string shown = ShellSystem.Boot((@"C:\T\X.EXE", program), (@"C:\T\IN", new string('y', Times + 9))).Run(@"t\x", 4_000_000_000);
        double cycles = int.Parse(Regex.Match(shown, @"=(\d+)").Groups[1].Value) * 5000.0 / Times;
        output.WriteLine($"MEASURED {cycles,6:F0} {call}");
        Assert.True(cycles <= most, $"{call}: {cycles:F0} cycles, limit {most}");
    }

    /// <summary>Cycles for each character of a file, the start of the program included. With the old getc for each of them WC took 144 and FIND 102.</summary>
    [Theory]
    [InlineData(@"wc t\w.txt", "1500", 58)]
    [InlineData(@"find /c ""zebra"" t\w.txt", "0", 68)]
    public void Tools_do_not_read_one_character_at_a_time(string command, string expected, int most)
    {
        string text = string.Concat(Enumerable.Range(0, 1500).Select(i => $"line {i:D4} of a list to look at\n"));
        ShellSystem system = ShellSystem.Boot((@"C:\T\W.TXT", text));
        long start = system.Session.Computer.Cpu.Cycles;
        Assert.Contains(expected, system.Run(command));
        double cycles = (double)(system.Session.Computer.Cpu.Cycles - start) / text.Length;
        output.WriteLine($"MEASURED {cycles,6:F0} {command}");
        Assert.True(cycles <= most, $"{command}: {cycles:F0} cycles, limit {most}");
    }
}
