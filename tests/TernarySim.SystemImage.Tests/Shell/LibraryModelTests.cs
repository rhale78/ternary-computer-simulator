using System.Numerics;
using System.Text;
using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>The C library against models in C#, on random input.</summary>
public sealed class LibraryModelTests
{
    private const int IntMax = 193_710_244;
    private const string Base27 = "MNPQRSTUVWXYZ0123456789ABCD";

    private static readonly int[] Corners = [0, 1, -1, 13, -13, 14, 9841, -9841, 9842, IntMax, -IntMax, IntMax - 1];

    private static int Number(Random random)
    {
        return random.Next(4) switch
        {
            0 => Corners[random.Next(Corners.Length)],
            1 => random.Next(-50, 51),
            _ => random.Next(-IntMax, IntMax + 1),
        };
    }

    private static string C(string text)
    {
        return "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\t", "\\t") + "\"";
    }

    private static string Balanced(int value, int trits, string digits)
    {
        StringBuilder text = new();
        do
        {
            int digit = 0;
            for (int i = trits - 1; i >= 0; i--)
            {
                digit = (digit * 3) + T3.GetTrit(value, i);
            }
            text.Insert(0, digits[digit + (digits.Length / 2)]);
            value = (value - digit) / digits.Length;
        }
        while (value != 0);
        return text.ToString();
    }

    private static string Radix(int value, int numberBase)
    {
        int rest = Math.Abs(value);
        string text = "";
        do
        {
            text = "0123456789abcdef"[rest % numberBase] + text;
            rest /= numberBase;
        }
        while (rest != 0);
        return text;
    }

    /// <summary>What standard C asks for; %t and %z are balanced, so their digits carry the sign.</summary>
    private static string Format(string flags, int width, int precision, char letter, int value)
    {
        bool balanced = letter is 't' or 'z';
        string digits = letter switch
        {
            't' => Balanced(value, 1, "T01"),
            'z' => Balanced(value, 3, Base27),
            'x' => Radix(value, 16),
            'X' => Radix(value, 16).ToUpperInvariant(),
            'o' => Radix(value, 8),
            'b' => Radix(value, 2),
            _ => Radix(value, 10),
        };
        string sign = balanced ? "" : value < 0 ? "-" : flags.Contains('+') ? "+" : flags.Contains(' ') ? " " : "";
        if (precision == 0 && value == 0)
        {
            digits = "";
        }
        digits = digits.PadLeft(Math.Max(precision, 0), '0');
        if (flags.Contains('0') && !flags.Contains('-') && precision < 0)
        {
            digits = digits.PadLeft(Math.Max(0, width - sign.Length), '0');
        }
        string text = sign + digits;
        return flags.Contains('-') ? text.PadRight(width) : text.PadLeft(width);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Printf_AgreesWithAModel(int seed)
    {
        Random random = new(seed);
        StringBuilder rows = new();
        StringBuilder expected = new();
        for (int i = 0; i < 400; i++)
        {
            string flags = string.Concat("-0+ ".Where(_ => random.Next(3) == 0));
            int width = random.Next(2) == 0 ? 0 : random.Next(1, 25);
            int precision = random.Next(3) == 0 ? random.Next(0, 12) : -1;
            char letter = "dduxXobtz"[random.Next(9)];
            letter = letter == 'u' ? 'i' : letter;
            int value = Number(random);
            string format = "%" + flags + (width > 0 ? width.ToString() : "") + (precision >= 0 ? "." + precision : "") + letter;
            rows.Append($"{{ {C(format)}, {value} }},");
            expected.Append($"{format} {value} [{Format(flags, width, precision, letter, value)}]\n");
        }
        string source = $$"""
            #include <stdio.h>
            struct row { char *format; int value; };
            struct row rows[] = { {{rows}} { NULL, 0 } };
            int main(void) {
                for (struct row *r = rows; r->format; r++) {
                    printf("%s %d [", r->format, r->value);
                    printf(r->format, r->value);
                    printf("]\n");
                }
                return 0;
            }
            """;
        Assert.Equal(expected.ToString(), LibraryHost.Run(source).Output);
    }

    private static int DigitValue(char c, int numberBase)
    {
        if (numberBase == 3)
        {
            return c switch { '1' or '+' => 1, '0' => 0, 'T' or 't' or '-' => -1, _ => 99 };
        }
        c = char.ToUpperInvariant(c);
        if (numberBase == 27)
        {
            int at = Base27.IndexOf(c);
            return at < 0 ? 99 : at - 13;
        }
        int value = char.IsAsciiDigit(c) ? c - '0' : char.IsAsciiLetterUpper(c) ? c - 'A' + 10 : 99;
        return value < numberBase ? value : 99;
    }

    /// <summary>strtol as standard C describes it: what does not fit becomes the nearest number that does.</summary>
    private static (int Value, int End) ToNumber(string s, int numberBase)
    {
        int at = 0;
        while (at < s.Length && s[at] is ' ' or '\t')
        {
            at++;
        }
        bool negative = false;
        if (numberBase != 3 && at < s.Length && s[at] is '-' or '+')
        {
            negative = s[at++] == '-';
        }
        if (at + 2 < s.Length && s[at] == '0')
        {
            int found = char.ToLowerInvariant(s[at + 1]) switch { 't' => 3, 'z' => 27, 'x' => 16, _ => 0 };
            if (found != 0 && (numberBase == 0 || (numberBase == found && found != 3)) && DigitValue(s[at + 2], found) != 99)
            {
                numberBase = found;
                at += 2;
            }
        }
        numberBase = numberBase == 0 ? 10 : numberBase;
        int first = at;
        BigInteger value = 0;
        // A ternary number is written with T01 or, when it starts with a sign, with signs; "1-1" is not one number.
        bool signs = at < s.Length && s[at] is '-' or '+';
        while (at < s.Length && DigitValue(s[at], numberBase) != 99 && (signs || s[at] is not ('-' or '+')))
        {
            value = (value * numberBase) + DigitValue(s[at++], numberBase);
        }
        if (at == first)
        {
            return (0, 0);
        }
        value = BigInteger.Clamp(negative ? -value : value, -IntMax, IntMax);
        return ((int)value, at);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void Strtol_AgreesWithAModel(int seed)
    {
        Random random = new(seed);
        StringBuilder rows = new();
        StringBuilder expected = new();
        int[] bases = [0, 0, 0, 3, 27, 10, 16, 2, 8, 36];
        string[] starts = ["", " ", "\t ", "-", "+", "0t", "0T", "0z", "0x", "-0t", "-0z", "+0x", "0", "--"];
        string[] alphabets = ["0123456789", "T01", "+-0", "0123456789ABCDEFabcdef", Base27, "0123456789xyzT -+"];
        for (int i = 0; i < 400; i++)
        {
            string alphabet = alphabets[random.Next(alphabets.Length)];
            string text = starts[random.Next(starts.Length)] +
                string.Concat(Enumerable.Range(0, random.Next(0, 22)).Select(_ => alphabet[random.Next(alphabet.Length)]));
            int numberBase = bases[random.Next(bases.Length)];
            (int value, int end) = ToNumber(text, numberBase);
            rows.Append($"{{ {C(text)}, {numberBase} }},");
            expected.Append($"'{text}' {numberBase}: {value} {end}\n");
        }
        string source = $$"""
            #include <stdio.h>
            #include <stdlib.h>
            struct row { char *text; int base; };
            struct row rows[] = { {{rows}} { NULL, 0 } };
            int main(void) {
                for (struct row *r = rows; r->text; r++) {
                    char *end;
                    int value = strtol(r->text, &end, r->base);
                    printf("'%s' %d: %d %d\n", r->text, r->base, value, end - r->text);
                }
                return 0;
            }
            """;
        Assert.Equal(expected.ToString(), LibraryHost.Run(source).Output);
    }

    [Fact]
    public void Qsort_AgreesWithAModel_ForElementsOfEverySize()
    {
        Assert.Equal("ok", LibraryHost.Run("""
            #include <stdio.h>
            #include <stdlib.h>
            #include <string.h>
            char a[2000];
            int size;
            int compare(const void *x, const void *y) { return *(char *)x - *(char *)y; }
            int main(void) {
                int bad = 0;
                for (int round = 0; round < 120; round++) {
                    int count = rand() % 60;
                    int range = rand() % 30 + 1;
                    int sum = 0;
                    size = rand() % 30 + 1;
                    for (int i = 0; i < count; i++) {
                        a[i * size] = rand() % range;
                        sum += a[i * size];
                        for (int k = 1; k < size; k++) { a[i * size + k] = a[i * size] + k; }
                    }
                    a[count * size] = 1234;
                    qsort(a, count, size, compare);
                    for (int i = 0; i < count; i++) {
                        sum -= a[i * size];
                        if (i && a[i * size] < a[(i - 1) * size]) { bad++; }
                        for (int k = 1; k < size; k++) { bad += a[i * size + k] != a[i * size] + k; }
                    }
                    bad += sum != 0 || a[count * size] != 1234;
                }
                printf(bad ? "bad %d" : "ok", bad);
                return 0;
            }
            """).Output);
    }

    /// <summary>
    /// Random malloc, calloc, realloc and free on the real kernel, with a pattern in every block. Afterwards the
    /// block list of the kernel is walked from outside, and the program must not have kept any large block.
    /// </summary>
    [Fact]
    public void Malloc_SurvivesRandomUse_AndTheKernelHeapStaysWhole()
    {
        AssemblyOutput program = ProgramBuilder.Build([new SourceText("test.c", """
            #include <stdio.h>
            #include <stdlib.h>
            #include <string.h>
            #include <dos.h>
            #define SLOTS 90
            char *p[SLOTS];
            int size[SLOTS];
            int bad;
            void check(int i, int count) {
                for (int k = 0; k < count; k++) {
                    if (p[i][k] != (i * 100 + k) % 9841) { bad++; return; }
                }
            }
            void paint(int i) {
                for (int k = 0; k < size[i]; k++) { p[i][k] = (i * 100 + k) % 9841; }
            }
            int some_size(void) {
                switch (rand() % 4) {
                case 0: return rand() % 20;
                case 1: return 9 * (rand() % 30) + rand() % 3 - 1;
                case 2: return rand() % 300;
                }
                return rand() % 3000;
            }
            int main(void) {
                struct meminfo before, after;
                char *first = malloc(1);
                dos_meminfo(&before);
                for (int round = 0; round < 2500; round++) {
                    int i = rand() % SLOTS;
                    int wanted = some_size();
                    if (p[i] == NULL) {
                        int cleared = rand() % 2;
                        p[i] = cleared ? calloc(wanted, 1) : malloc(wanted);
                        for (int k = 0; cleared && k < wanted; k++) { bad += p[i][k] != 0; }
                    } else {
                        check(i, size[i]);
                        if (rand() % 2) {
                            free(p[i]);
                            p[i] = NULL;
                            continue;
                        }
                        p[i] = realloc(p[i], wanted);
                        check(i, wanted < size[i] ? wanted : size[i]);
                    }
                    if (p[i] == NULL) { bad += 1000; break; }
                    size[i] = wanted;
                    paint(i);
                }
                for (int i = 0; i < SLOTS; i++) {
                    if (p[i]) { check(i, size[i]); free(p[i]); }
                }
                dos_meminfo(&after);
                printf("bad %d, kept %d\n", bad, (before.free - after.free) / 2187);
                printf("%d", malloc(190000000) == NULL && calloc(100000, 100000) == NULL && first != NULL);
                getchar();
                return 0;
            }
            """)], Path.Combine(LibraryHost.OsFolder, "lib"));
        Assert.True(program.Success, string.Join('\n', program.Diagnostics));
        ShellSystem system = ShellSystem.BootWithProgram(@"C:\T\TEST.EXE", program);
        system.Session.Type("\\t\\test\n");
        system.Expect("bad ", 400_000_000);
        system.Session.RunFor(1_000_000);
        System.Text.RegularExpressions.Match result = System.Text.RegularExpressions.Regex.Match(system.Screen, @"bad (\d+), kept (\d+)\n1");
        Assert.True(result.Success, system.Screen);
        Assert.Equal("0", result.Groups[1].Value);
        Assert.InRange(int.Parse(result.Groups[2].Value), 0, 25);          // small blocks stay with the program
    }
}
