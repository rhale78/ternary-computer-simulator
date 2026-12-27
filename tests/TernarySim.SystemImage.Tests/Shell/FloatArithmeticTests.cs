using System.Text;
using TernarySim.Core;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>os/lib/float.c on the machine against exact fractions in C#: every result must have the same trits.</summary>
public sealed class FloatArithmeticTests
{
    private const int Unit = 4_782_969;

    private const string Declarations = """
        #include <stdio.h>
        #include <stdlib.h>
        int __fadd(int a, int b); int __fsub(int a, int b); int __fmul(int a, int b); int __fdiv(int a, int b);
        int __fcmp(int a, int b); int __fneg(int a); int __ffrom(int n); int __fint(int a);
        int __fread(const char *s, char **end);

        """;

    private static readonly int[] Corners =
    [
        0, TernaryFloat.Largest, TernaryFloat.Lowest, 1_594_323, -1_594_323, 797_162, 2_391_484, -797_162, -2_391_484,
        (-40 * Unit) + 797_162, (-40 * Unit) - 797_162, (13 * Unit) + 1_594_323, (17 * Unit) + 2_391_484, (14 * Unit) - 797_162,
    ];

    private static int RandomFloat(Random random)
    {
        int exponent = random.Next(3) switch
        {
            0 => random.Next(-40, 41),
            1 => random.Next(-3, 4),
            _ => random.Next(-15, 16),
        };
        return random.Next(8) == 0
            ? Corners[random.Next(Corners.Length)]
            : (exponent * Unit) + (random.Next(797_162, 2_391_485) * (random.Next(2) == 0 ? 1 : -1));
    }

    /// <param name="mathChip">With the chip U25, or with an empty socket: then float.c does it all.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ArithmeticGivesTheSameTritsAsExactFractions(bool mathChip)
    {
        Random random = new(7);
        (int A, int B)[] pairs = [.. Enumerable.Range(0, 1500).Select(_ => (RandomFloat(random), RandomFloat(random)))];
        // Neighbours, where nearly everything cancels out.
        (int A, int B)[] near = [.. pairs.Take(300).Select(pair => (pair.A, TernaryFloat.Negate(pair.A) + random.Next(-1, 2)))
            .Where(pair => Math.Abs(T3.Mask(pair.Item2, 2_391_484)) >= 797_162)];
        pairs = [.. pairs, .. near];
        string source = Declarations + $$"""
            int a[] = { {{string.Join(", ", pairs.Select(pair => pair.A))}} };
            int b[] = { {{string.Join(", ", pairs.Select(pair => pair.B))}} };
            int main(void) {
                for (int i = 0; i < {{pairs.Length}}; i++) {
                    int x = a[i];
                    int y = b[i];
                    printf("%d %d %d %d %d %d %d\n", __fadd(x, y), __fsub(x, y), __fmul(x, y), __fdiv(x, y), __fcmp(x, y), __fneg(x), __fint(x));
                }
                return 0;
            }
            """;
        string[] lines = LibraryHost.Run(source, 2_000_000_000, mathChip).Output.Split('\n');
        for (int i = 0; i < pairs.Length; i++)
        {
            (int x, int y) = pairs[i];
            string expected = string.Join(' ', TernaryFloat.Add(x, y), TernaryFloat.Subtract(x, y), TernaryFloat.Multiply(x, y),
                TernaryFloat.Divide(x, y), TernaryFloat.Compare(x, y), TernaryFloat.Negate(x), TernaryFloat.ToInt(x));
            Assert.True(expected == lines[i], $"{x} and {y}: expected {expected}, the machine says {lines[i]}");
        }
    }

    /// <summary>Compiled once, the same program uses the chip when there is one. It writes down which way each operator has gone.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheOperatorsAskTheChipWhenThereIsOne(bool mathChip)
    {
        const string Source = """
            #include <stdio.h>
            int main(void) {
                float a = 10;
                float b = 4;
                int marks = 0;
                __out(145, 0); a = a + b; marks = marks * 10 + (__in(145) != 0);
                __out(145, 0); a = a - b; marks = marks * 10 + (__in(145) != 0);
                __out(145, 0); a = a * b; marks = marks * 10 + (__in(145) != 0);
                __out(145, 0); a = a / b; marks = marks * 10 + (__in(145) != 0);
                __out(145, 0); marks = marks * 10 + (a < b) + (__in(145) != 0);
                printf("%d %d\n", marks, (int)a);
                return 0;
            }
            """;
        Assert.Equal(mathChip ? "11110 10\n" : "0 10\n", LibraryHost.Run(Source, mathChip: mathChip).Output);
    }

    [Fact]
    public void WholeNumbersBecomeTheNearestFloat()
    {
        Random random = new(8);
        int[] numbers = [0, 1, -1, 13, T3.WordMax, -T3.WordMax, 2_391_484, 2_391_485, 2_391_486, 797_161, 797_162,
            .. Enumerable.Range(0, 400).Select(i => random.Next(-T3.WordMax, T3.WordMax + 1) / (int)Math.Pow(3, i % 18))];
        string source = Declarations + $$"""
            int a[] = { {{string.Join(", ", numbers)}} };
            int main(void) { for (int i = 0; i < {{numbers.Length}}; i++) { printf("%d\n", __ffrom(a[i])); } return 0; }
            """;
        string[] lines = LibraryHost.Run(source, 500_000_000).Output.Split('\n');
        Assert.Equal(numbers.Select(n => TernaryFloat.FromInt(n).ToString()), lines.Take(numbers.Length));
    }

    [Fact]
    public void DecimalTextIsReadToTheLastTrit()
    {
        Random random = new(9);
        List<string> texts = ["0", "1", "0.5", ".5", "5.", "1.5", "4.5", "13.5", "0.1", "1e3", "1E-3", "-2.5e+2", "18236498188585393201", "1e19", "4e-20", "1e-21", "1e-400",
            "0.00000000000000000000000000000001", "100000000000000000000e-20", "797161.5", "797161.50000000000000000000000000000001", "2391484.5", "1.4999999999999999999999999999999999999"];
        for (int i = 0; i < 150; i++)
        {
            StringBuilder text = new();
            int digits = random.Next(1, 30);
            int point = random.Next(0, digits + 1);
            for (int k = 0; k < digits; k++)
            {
                text.Append(k == point ? "." : "").Append((char)('0' + random.Next(10)));
            }
            texts.Add((i % 2 == 0 ? "-" : "") + text + (i % 3 == 0 ? "e" + random.Next(-25, Math.Max(-24, 19 - point)) : ""));
        }
        // Exact halves between two floats: the hard case.
        texts.AddRange(Enumerable.Range(0, 20).Select(_ => random.Next(797_162, 2_391_484) + ".5"));
        string source = Declarations + $$"""
            char *t[] = { {{string.Join(", ", texts.Select(text => "\"" + text + "\""))}} };
            int main(void) {
                for (int i = 0; i < {{texts.Count}}; i++) { char *end; int x = __fread(t[i], &end); printf("%d %d\n", x, *end); }
                return 0;
            }
            """;
        string[] lines = LibraryHost.Run(source, 500_000_000).Output.Split('\n');
        for (int i = 0; i < texts.Count; i++)
        {
            TernaryFloat.TryParse(texts[i], out int word);
            Assert.True($"{word} 0" == lines[i], $"{texts[i]}: expected {word} 0, the machine says {lines[i]}");
        }
    }

    [Theory]
    [InlineData("1.5abc", 3)]
    [InlineData("  12e", 4)]
    [InlineData("12e+", 2)]
    [InlineData("1.2.3", 3)]
    [InlineData("abc", 0)]
    [InlineData(".", 0)]
    [InlineData("-", 0)]
    [InlineData("-.e5", 0)]
    public void ReadingStopsWhereTheNumberEnds(string text, int used)
    {
        (string output, _) = LibraryHost.Run(Declarations + $$"""
            int main(void) { char *s = "{{text}}"; char *end; __fread(s, &end); printf("%d", end - s); return 0; }
            """);
        Assert.Equal(used.ToString(), output);
    }
}
