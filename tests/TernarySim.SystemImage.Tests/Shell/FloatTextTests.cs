using System.Globalization;
using System.Numerics;
using System.Text;
using TernarySim.Core;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>Floats as text: %f, %e and %g of printf against exact decimal expansions, and sscanf, strtod and atof.</summary>
public sealed class FloatTextTests
{
    private const int Unit = 4_782_969;

    private static string Print(string statements)
    {
        return LibraryHost.Run("#include <stdio.h>\n#include <stdlib.h>\n#include <string.h>\nint main(void) {\n" + statements + "\nreturn 0; }").Output;
    }

    [Theory]
    [InlineData("%f", "1.5", "1.500000")]
    [InlineData("%f", "0", "0.000000")]
    [InlineData("%f", "0.1", "0.100000")]
    [InlineData("%.2f", "3.14159", "3.14")]
    [InlineData("%.0f", "2.7", "3")]
    [InlineData("%.0f", "0.7", "1")]
    [InlineData("%.0f", "0.2", "0")]
    [InlineData("%.1f", "0.99", "1.0")]
    [InlineData("%.3f", "999.9999", "1000.000")]
    [InlineData("%8.2f|", "-1.25", "   -1.25|")]
    [InlineData("%-8.2f|", "1.25", "1.25    |")]
    [InlineData("%08.2f|", "-1.25", "-0001.25|")]
    [InlineData("%+.1f", "2", "+2.0")]
    [InlineData("% .1f", "2", " 2.0")]
    [InlineData("%.3e", "12345", "1.234e+04")]
    [InlineData("%.2E", "0.00015", "1.50E-04")]
    [InlineData("%e", "0", "0.000000e+00")]
    [InlineData("%.0e", "25", "2e+01")]
    [InlineData("%.0e", "35", "4e+01")]
    [InlineData("%.1e", "9.96", "1.0e+01")]
    [InlineData("%g", "0.1", "0.1")]
    [InlineData("%g", "100000", "100000")]
    [InlineData("%g", "1e6", "1e+06")]
    [InlineData("%g", "0.0001", "0.0001")]
    [InlineData("%g", "0.00001", "1e-05")]
    [InlineData("%g", "2.5", "2.5")]
    [InlineData("%g", "0", "0")]
    [InlineData("%.3g", "1234", "1.23e+03")]
    [InlineData("%G", "1e-9", "1E-09")]
    [InlineData("%lf", "0.5", "0.500000")]
    public void PrintfShowsFloatsAsCDoes(string format, string value, string expected)
    {
        Assert.Equal(expected, Print($"printf(\"{format}\", (float){value});"));
    }

    [Fact]
    public void EveryDigitIsRightAndTheLastOneIsRounded()
    {
        Random random = new(10);
        List<(int Word, int Precision)> items = [(TernaryFloat.Largest, 0), (TernaryFloat.Largest, 3), ((-40 * Unit) + 797_162, 30)];
        for (int i = 0; i < 300; i++)
        {
            int exponent = i % 3 == 0 ? random.Next(-40, 41) : random.Next(-8, 14);
            items.Add(((exponent * Unit) + (random.Next(797_162, 2_391_485) * (random.Next(2) == 0 ? 1 : -1)), random.Next(0, 12)));
        }
        string source = $$"""
            #include <stdio.h>
            int w[] = { {{string.Join(", ", items.Select(item => item.Word))}} };
            int p[] = { {{string.Join(", ", items.Select(item => item.Precision))}} };
            int main(void) {
                for (int i = 0; i < {{items.Count}}; i++) { float x = *(float *)&w[i]; printf("%.*f %.*e\n", p[i], x, p[i], x); }
                return 0;
            }
            """;
        string[] lines = LibraryHost.Run(source, 500_000_000).Output.Split('\n');
        for (int i = 0; i < items.Count; i++)
        {
            (int word, int precision) = items[i];
            string expected = Fixed(word, precision) + " " + Scientific(word, precision);
            Assert.True(expected == lines[i], $"{word} with {precision} places: expected {expected}, the machine says {lines[i]}");
        }
    }

    private static string Fixed(int word, int places)
    {
        (BigInteger n, BigInteger d) = TernaryFloat.ToRatio(word);
        string digits = Round(BigInteger.Abs(n) * BigInteger.Pow(10, places), d).ToString(CultureInfo.InvariantCulture).PadLeft(places + 1, '0');
        return (n.Sign < 0 ? "-" : "") + digits[..^places] + (places > 0 ? "." + digits[^places..] : "");
    }

    private static string Scientific(int word, int places)
    {
        (BigInteger n, BigInteger d) = TernaryFloat.ToRatio(word);
        BigInteger size = BigInteger.Abs(n);
        int power = 25;
        while (size * BigInteger.Pow(10, 30) < d * BigInteger.Pow(10, power + 30))
        {
            power--;
        }
        BigInteger digits = Scale(size, d, places - power);
        if (digits == BigInteger.Pow(10, places + 1))
        {
            power++;
            digits /= 10;
        }
        string text = digits.ToString(CultureInfo.InvariantCulture);
        return (n.Sign < 0 ? "-" : "") + text[0] + (places > 0 ? "." + text[1..] : "") + $"e{(power < 0 ? '-' : '+')}{Math.Abs(power):00}";
    }

    private static BigInteger Scale(BigInteger n, BigInteger d, int power)
    {
        return power >= 0 ? Round(n * BigInteger.Pow(10, power), d) : Round(n, d * BigInteger.Pow(10, -power));
    }

    /// <summary>To the nearest, halves to the even one.</summary>
    private static BigInteger Round(BigInteger n, BigInteger d)
    {
        BigInteger whole = BigInteger.DivRem(n, d, out BigInteger rest);
        int half = (2 * rest).CompareTo(d);
        return half > 0 || (half == 0 && !whole.IsEven) ? whole + 1 : whole;
    }

    [Fact]
    public void ProgramsWithoutFloatsDoNotCarryTheCodeForThem()
    {
        int plain = LibraryHost.Compile("#include <stdio.h>\nint main(void) { printf(\"%d\\n\", 5); return 0; }").Image.Length;
        int real = LibraryHost.Compile("#include <stdio.h>\nint main(void) { printf(\"%g\\n\", 5.0); return 0; }").Image.Length;
        Assert.True(real > plain + 500, $"{plain} and {real} trytes");
        // An int where a float belongs: nothing sensible can be shown, so the format stays visible.
        Assert.Equal("%f", Print("printf(\"%f\", 5);"));
    }

    [Fact]
    public void ScanfReadsFloats()
    {
        Assert.Equal("3 1.500 -20.000 7 x", Print("""
            float a = 0; float b = 0; int n = 0; char w[9];
            int count = sscanf(" 1.5,-2e1 7x", "%f,%lf %d%s", &a, &b, &n, w);
            printf("%d %.3f %.3f %d %s", count - 1, a, b, n, w);
            """));
        Assert.Equal("1 1.20 34.5 0", Print("""
            float a; float b;
            int count = sscanf("1.234.5", "%3f%*f", &a);
            sscanf("1.234.5", "%*3f%g", &b);
            printf("%d %.2f %.1f %d", count, a, b, sscanf("abc", "%f", &a));
            """));
    }

    [Fact]
    public void StrtodAndAtof()
    {
        Assert.Equal("2.50|kg -4.00 0.00 1.823649e+19 -13", Print("""
            char *end;
            float x = strtod("2.5kg", &end);
            printf("%.2f|%s %.2f %.2f ", x, end, atof(" -4"), atof("none"));
            errno = 0; x = strtod("1e30", NULL);
            printf("%e %d", x, errno);
            """.Insert(0, "extern int errno;\n")));
    }
}
