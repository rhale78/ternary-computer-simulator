using System.Globalization;
using TernarySim.Core;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>math.h against the functions of .NET, which have twice as many digits.</summary>
public sealed class MathTests
{
    private const int Unit = 4_782_969;

    /// <summary>The distance between a float and its neighbour, for a value of this size.</summary>
    private static double Step(double value)
    {
        int word = 0;
        if (value != 0)
        {
            Assert.True(TernaryFloat.TryParse(Math.Abs(value).ToString("E17", CultureInfo.InvariantCulture), out word) || word != 0);
        }
        int exponent = (word - T3.Mask(word, 2_391_484)) / Unit;
        return word == 0 ? Math.Pow(3, -53) : Math.Pow(3, exponent - 13);
    }

    private static (double Input, double Output)[] Run(string call, IReadOnlyList<int> words)
    {
        string source = $$"""
            #include <stdio.h>
            #include <math.h>
            int w[] = { {{string.Join(", ", words)}} };
            int main(void) {
                for (int i = 0; i < {{words.Count}}; i++) { float x = *(float *)&w[i]; float y = {{call}}; printf("%d\n", *(int *)&y); }
                return 0;
            }
            """;
        string[] lines = LibraryHost.Run(source, 1_000_000_000).Output.Split('\n');
        return [.. words.Select((word, i) => (TernaryFloat.ToDouble(word), TernaryFloat.ToDouble(int.Parse(lines[i], CultureInfo.InvariantCulture))))];
    }

    private static List<int> Inputs(double low, double high, int count)
    {
        Random random = new(11);
        List<int> words = [];
        for (int i = 0; i < count; i++)
        {
            TernaryFloat.TryParse((low + (random.NextDouble() * (high - low))).ToString("E17", CultureInfo.InvariantCulture), out int word);
            words.Add(word);
        }
        return words;
    }

    public static TheoryData<string, double, double, double> Functions()
    {
        return new TheoryData<string, double, double, double>
        {
            // call, from, to, steps it may be wrong by
            { "sqrt(x)", 0, 10, 1 },
            { "sqrt(x)", 0, 1e19, 1 },
            { "cbrt(x)", -10, 10, 1 },
            { "cbrt(x)", -1e18, 1e18, 1 },
            { "log2(x)", 0, 3, 4 },
            { "log2(x)", 0, 1e15, 3 },
            { "log3(x)", 0, 3, 4 },
            { "log3(x)", 0, 1e15, 2 },
            { "exp(x)", -3, 3, 3 },
            { "exp(x)", -40, 44, 8 },
            { "log(x)", 0, 3, 3 },
            { "log(x)", 0, 1e15, 2 },
            { "log10(x)", 0, 1e5, 3 },
            { "sin(x)", -4, 4, 2 },
            { "cos(x)", -4, 4, 2 },
            { "sin(x)", -100, 100, 3 },
            { "tan(x)", -1.4, 1.4, 5 },
            { "atan(x)", -5, 5, 2 },
            { "atan(x)", -1e6, 1e6, 2 },
            { "asin(x)", -1, 1, 4 },
            { "acos(x)", -1, 1, 4 },
            { "pow(x, 2.5)", 0, 50, 11 },
            { "pow(2, x)", -10, 20, 5 },
            { "fabs(x)", -5, 5, 0 },
            { "floor(x)", -50, 50, 0 },
            { "ceil(x)", -50, 50, 0 },
            { "round(x)", -50, 50, 0 },
            { "trunc(x)", -50, 50, 0 },
            { "floor(x)", -1e9, 1e9, 0 },
            { "fmod(x, 3)", -1e6, 1e6, 0 },
        };
    }

    private static double Exact(string call, double x)
    {
        return call switch
        {
            "sqrt(x)" => Math.Sqrt(x),
            "cbrt(x)" => Math.Cbrt(x),
            "log2(x)" => Math.Log2(x),
            "log3(x)" => Math.Log(x) / Math.Log(3),
            "exp(x)" => Math.Exp(x),
            "log(x)" => Math.Log(x),
            "log10(x)" => Math.Log10(x),
            "sin(x)" => Math.Sin(x),
            "cos(x)" => Math.Cos(x),
            "tan(x)" => Math.Tan(x),
            "atan(x)" => Math.Atan(x),
            "asin(x)" => Math.Asin(x),
            "acos(x)" => Math.Acos(x),
            "pow(x, 2.5)" => Math.Pow(x, 2.5),
            "pow(2, x)" => Math.Pow(2, x),
            "fabs(x)" => Math.Abs(x),
            "floor(x)" => Math.Floor(x),
            "ceil(x)" => Math.Ceiling(x),
            "round(x)" => Math.Round(x),
            "trunc(x)" => Math.Truncate(x),
            _ => Math.IEEERemainder(0, 1) + (x % 3),
        };
    }

    [Theory]
    [MemberData(nameof(Functions))]
    public void ResultsAreRightToTheLastPlaces(string call, double low, double high, double steps)
    {
        double worst = 0;
        double at = 0;
        foreach ((double input, double output) in Run(call, Inputs(low, high, 300)))
        {
            double exact = Exact(call, input);
            // A thousandth of a step is the rounding of the double beside it. Near a zero of sin or log the argument itself is only known to one step, so small results are measured as if they were 0.1.
            double unit = Step(Math.Max(Math.Abs(exact), call[0] is 's' or 'c' or 't' or 'l' or 'a' && !call.StartsWith("sqrt", StringComparison.Ordinal) && !call.StartsWith("ce", StringComparison.Ordinal) ? 0.1 : 0));
            double error = Math.Abs(output - exact) / unit;
            if (error > worst)
            {
                (worst, at) = (error, input);
            }
        }
        // Half a step is what rounding costs at best.
        Assert.True(worst <= (steps == 0 ? 1e-3 : steps + 0.5), $"{call} is wrong by {worst:F2} steps at {at}");
    }

    [Fact]
    public void SpecialValues()
    {
        (string output, _) = LibraryHost.Run("""
            #include <stdio.h>
            #include <math.h>
            #include <float.h>
            int main(void) {
                printf("%g %g %g %g ", sqrt(0), sqrt(49), sqrt(1e10), sqrt(-1));
                printf("%g %g %g ", exp(0), exp(100) == FLT_MAX ? 1.0 : 0, exp(-100));
                printf("%g %g ", log(1), log(0) == -FLT_MAX ? 1.0 : 0);
                printf("%g %g %g %g %g %g ", pow(2, 10), pow(-2, 3), pow(0, 0), pow(0, 2), pow(5, -1), pow(-8, 0.5));
                printf("%g %g %g %g ", atan2(1, 1), atan2(1, -1), atan2(-1, 0), atan2(0, -1));
                printf("%g %g %g %g ", sin(0), cos(0), sin(PI / 6), cos(PI));
                printf("%g %g %g %g ", floor(-0.5), ceil(-0.5), fmod(-7.5, 2), fmod(1, 0));
                printf("%d %d %d %g %g", FLT_RADIX, FLT_MANT_DIG, FLT_DIG, 1 + FLT_EPSILON - 1, FLT_MIN);
                return 0;
            }
            """);
        Assert.Equal("0 7 100000 0 1 1 0 0 1 1024 -8 1 0 0.2 0 0.785398 2.35619 -1.5708 3.14159 0 1 0.5 -1 -1 0 -1.5 0 3 14 6 6.27225e-07 4.11263e-20", output);
    }

    [Fact]
    public void PowersOfTheBaseHaveExactLogarithmsAndRoots()
    {
        (string output, _) = LibraryHost.Run("""
            #include <stdio.h>
            #include <math.h>
            #include <float.h>
            int main(void) {
                float three = 1; float two = 1; int wrong = 0;
                for (int i = 0; i <= 40; i++) {
                    if (log3(three) != i || log3(1 / three) != -i) wrong++;
                    three *= 3;
                }
                for (int i = 0; i <= 22; i++) {
                    if (log2(two) != i || log2(1 / two) != -i) wrong++;
                    two *= 2;
                }
                for (int i = -150; i <= 150; i++) if (cbrt(i * i * i) != i) wrong++;
                printf("%d %g %g %g %g", wrong, cbrt(0), cbrt(0.001), cbrt(-2.25 * 1.5), log2(0) == -FLT_MAX && log3(0) == -FLT_MAX ? 1.0 : 0);
                printf(" %g %g", log2(-1), log3(-1));
                return 0;
            }
            """);
        Assert.Equal("0 0 0.1 -1.5 1 0 0", output);
    }

    /// <summary>matrix.h: rows one behind the other, and the largest number of a column goes to the top before a division.</summary>
    [Fact]
    public void MatricesAreMultipliedTurnedAndSolved()
    {
        (string output, _) = LibraryHost.Run("""
            #include <stdio.h>
            #include <matrix.h>
            static void show(const float *a, int rows, int cols) {
                for (int i = 0; i < rows * cols; i++) printf("%g%s", a[i], i % cols == cols - 1 ? ";" : " ");
                printf("\n");
            }
            int main(void) {
                float a[4] = { 3, 1, 3, 2 };
                float b[6] = { 1, 0, 2, 0, -1, 1 };
                float c[6];
                float d[4];
                float numbers[2] = { 5, 7 };
                float swap[4] = { 0, 1, 1, 0 };
                float flat[4] = { 1, 2, 2, 4 };
                mat_mul(c, a, b, 2, 2, 3); show(c, 2, 3);
                mat_turn(c, b, 2, 3); show(c, 3, 2);
                printf("%g %g %g\n", mat_det(a, 2), mat_det(swap, 2), mat_det(flat, 2));
                printf("%d ", mat_invert(d, a, 2)); show(d, 2, 2);
                printf("%d ", mat_invert(d, swap, 2)); show(d, 2, 2);
                printf("%d ", mat_solve(a, numbers, 2, 1)); show(numbers, 2, 1);
                printf("%d %d\n", mat_solve(flat, numbers, 2, 1), mat_invert(d, flat, 2));
                mat_unit(d, 2); show(d, 2, 2);
                return 0;
            }
            """);
        Assert.Equal("3 -1 7;3 -2 8;\n1 0;0 -1;2 1;\n3 -1 0\n1 0.666667 -0.333333;-1 1;\n1 0 1;1 0;\n1 1;2;\n0 0\n1 0;0 1;\n", output);
    }

    /// <summary>Random equations of ten unknowns: what comes out, put in again, gives the numbers on the right.</summary>
    [Fact]
    public void ALargeSystemOfEquationsIsSolvedWell()
    {
        (string output, _) = LibraryHost.Run("""
            #include <stdio.h>
            #include <stdlib.h>
            #include <math.h>
            #include <string.h>
            #include <matrix.h>
            #define N 10
            int main(void) {
                static float a[N * N], kept[N * N], x[N], right[N], back[N];
                float worst = 0;
                srand(1958);
                for (int round = 0; round < 5; round++) {
                    for (int i = 0; i < N * N; i++) kept[i] = a[i] = rand() % 100 / 9.0;
                    for (int i = 0; i < N; i++) x[i] = right[i] = rand() % 100;
                    if (!mat_solve(a, x, N, 1)) return 1;
                    mat_mul(back, kept, x, N, N, 1);
                    for (int i = 0; i < N; i++) if (fabs(back[i] - right[i]) > worst) worst = fabs(back[i] - right[i]);
                }
                printf("%d", worst < 0.02);
                return 0;
            }
            """);
        Assert.Equal("1", output);
    }
}
