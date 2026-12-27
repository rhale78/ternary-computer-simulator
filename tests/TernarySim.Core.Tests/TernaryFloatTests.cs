using System.Numerics;

namespace TernarySim.Core.Tests;

/// <summary>The number format of float in Tern C: 14 trits of mantissa, 4 trits of exponent, in one word.</summary>
public sealed class TernaryFloatTests
{
    private const int Unit = 4_782_969; // 3^14, one step of the exponent

    private static int Parse(string text)
    {
        Assert.True(TernaryFloat.TryParse(text, out int word), text);
        return word;
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("0.000", 0)]
    [InlineData("1", 1_594_323)]
    [InlineData("1.0", 1_594_323)]
    [InlineData("3", 1_594_323 + Unit)]
    [InlineData("9.", 1_594_323 + (2 * Unit))]
    [InlineData("0.5", 2_391_484 - Unit)]
    [InlineData(".5e0", 2_391_484 - Unit)]
    [InlineData("5E-1", 2_391_484 - Unit)]
    [InlineData("1.5", 2_391_484)]
    [InlineData("2", 1_062_882 + Unit)]
    [InlineData("1e3", 2_187_000 + (6 * Unit))]
    [InlineData("1e-30", 0)]
    [InlineData("1e-999999999999", 0)]
    [InlineData("0e999999999999", 0)]
    public void DecimalTextBecomesTheNearestWord(string text, int word)
    {
        Assert.Equal(word, Parse(text));
    }

    [Fact]
    public void AThirdIsExactAndAHalfIsNot()
    {
        int third = TernaryFloat.Divide(Parse("1"), Parse("3"));
        Assert.Equal((BigInteger.One, new BigInteger(3)), Reduced(third));
        Assert.Equal(Parse("1"), TernaryFloat.Multiply(third, Parse("3")));
        Assert.NotEqual((BigInteger.One, new BigInteger(2)), Reduced(Parse("0.5")));
        Assert.True(TernaryFloat.ToDouble(Parse("0.5")) < 0.5);
    }

    private static (BigInteger, BigInteger) Reduced(int word)
    {
        (BigInteger n, BigInteger d) = TernaryFloat.ToRatio(word);
        BigInteger common = BigInteger.GreatestCommonDivisor(n, d);
        return (n / common, d / common);
    }

    [Fact]
    public void TheLargestNumberIsTheWordWithAPlusInEveryTrit()
    {
        Assert.Equal(T3.WordMax, TernaryFloat.Largest);
        Assert.Equal(1.8236e19, TernaryFloat.ToDouble(TernaryFloat.Largest), 1e15);
        Assert.Equal(TernaryFloat.Largest, TernaryFloat.Multiply(TernaryFloat.Largest, Parse("2")));
        Assert.Equal(TernaryFloat.Lowest, TernaryFloat.Multiply(TernaryFloat.Largest, Parse("-2")));
        Assert.False(TernaryFloat.TryParse("1e20", out int word));
        Assert.Equal(TernaryFloat.Largest, word);
        Assert.False(TernaryFloat.TryParse("-1e999999999999", out word));
        Assert.Equal(TernaryFloat.Lowest, word);
    }

    [Fact]
    public void DividingByZeroGivesTheLargestNumberAndNoTrap()
    {
        Assert.Equal(TernaryFloat.Largest, TernaryFloat.Divide(Parse("1"), 0));
        Assert.Equal(TernaryFloat.Lowest, TernaryFloat.Divide(Parse("-1"), 0));
        Assert.Equal(0, TernaryFloat.Divide(0, 0));
    }

    [Fact]
    public void WholeNumbersUpToFourteenTritsAreExact()
    {
        foreach (int value in (int[])[1, -1, 2, 100, 2_391_484, -2_391_484, 1000 * 729])
        {
            Assert.Equal(value, TernaryFloat.ToInt(TernaryFloat.FromInt(value)));
        }
        Assert.Equal(T3.WordMax, TernaryFloat.ToInt(TernaryFloat.Largest));
    }

    [Theory]
    [InlineData("2.9", 2)]
    [InlineData("-2.9", -2)]
    [InlineData("0.9", 0)]
    [InlineData("-0.9", 0)]
    [InlineData("12345.6", 12345)]
    public void TurningIntoAWholeNumberCutsTheFractionOff(string text, int whole)
    {
        Assert.Equal(whole, TernaryFloat.ToInt(Parse(text)));
    }

    [Fact]
    public void EveryResultIsTheNearestNumberThereIs()
    {
        Random random = new(18);
        for (int i = 0; i < 20_000; i++)
        {
            int a = RandomFloat(random);
            int b = RandomFloat(random);
            (BigInteger an, BigInteger ad) = TernaryFloat.ToRatio(a);
            (BigInteger bn, BigInteger bd) = TernaryFloat.ToRatio(b);
            CheckNearest((an * bd) + (bn * ad), ad * bd, TernaryFloat.Add(a, b));
            CheckNearest(an * bn, ad * bd, TernaryFloat.Multiply(a, b));
            CheckNearest(bn.Sign < 0 ? -an * bd : an * bd, ad * BigInteger.Abs(bn), TernaryFloat.Divide(a, b));
            Assert.Equal((an * bd).CompareTo(bn * ad), Math.Sign(TernaryFloat.Compare(a, b)));
            Assert.Equal(0, TernaryFloat.Add(a, TernaryFloat.Negate(a)));
        }
    }

    /// <summary>Exponents in the middle, so that no result leaves the range.</summary>
    private static int RandomFloat(Random random)
    {
        int mantissa = random.Next(797_162, 2_391_485) * (random.Next(2) == 0 ? 1 : -1);
        return (random.Next(-9, 10) * Unit) + mantissa;
    }

    /// <summary>The two neighbours of a result must not be closer to the exact value.</summary>
    private static void CheckNearest(BigInteger numerator, BigInteger denominator, int result)
    {
        BigInteger Error(int word)
        {
            // All floats here are multiples of 3^-53, so this compares whole numbers.
            (BigInteger n, BigInteger d) = TernaryFloat.ToRatio(word);
            return BigInteger.Abs((n * (BigInteger.Pow(3, 60) / d) * denominator) - (numerator * BigInteger.Pow(3, 60)));
        }
        if (result == 0)
        {
            Assert.True(numerator.IsZero);
            return;
        }
        BigInteger error = Error(result);
        Assert.True(error <= Error(Next(result, 1)) && error <= Error(Next(result, -1)), $"{numerator}/{denominator} became {result}");
    }

    private static int Next(int word, int step)
    {
        int mantissa = T3.Mask(word, 2_391_484);
        int exponent = word - mantissa;
        mantissa += step;
        return Math.Abs(mantissa) switch
        {
            > 2_391_484 => exponent + Unit + (Math.Sign(mantissa) * 797_162),
            < 797_162 => exponent - Unit + (Math.Sign(mantissa) * 2_391_484),
            _ => exponent + mantissa,
        };
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("e5")]
    [InlineData("1e")]
    [InlineData("1e+")]
    [InlineData("1.2.3")]
    [InlineData("1x")]
    public void WhatIsNoNumberIsRefused(string text)
    {
        Assert.False(TernaryFloat.TryParse(text, out _));
    }
}
