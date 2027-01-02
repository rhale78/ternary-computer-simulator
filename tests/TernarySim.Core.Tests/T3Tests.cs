using TernarySim.Core;

namespace TernarySim.Core.Tests;

public sealed class T3Tests
{
    private const int Iterations = 2000;

    [Theory]
    [InlineData(0, 0)]
    [InlineData(9841, 9841)]
    [InlineData(9842, -9841)]
    [InlineData(-9842, 9841)]
    [InlineData(19683, 0)]
    [InlineData(-19683, 0)]
    public void Wrap9_KeepsTheLowNineTrits(long value, int expected)
    {
        Assert.Equal(expected, T3.Wrap9(value));
    }

    [Theory]
    [InlineData(193710244L, 193710244)]
    [InlineData(193710245L, -193710244)]
    [InlineData(-193710245L, 193710244)]
    [InlineData(387420489L, 0)]
    public void Wrap18_KeepsTheLowEighteenTrits(long value, int expected)
    {
        Assert.Equal(expected, T3.Wrap18(value));
    }

    [Fact]
    public void ToTrits_And_FromTrits_RoundTrip()
    {
        Random random = new Random(1);
        sbyte[] trits = new sbyte[18];
        for (int i = 0; i < Iterations; i++)
        {
            int value = NextWord(random);
            T3.ToTrits(value, trits);
            Assert.All(trits, (sbyte t) => Assert.InRange(t, (sbyte)-1, (sbyte)1));
            Assert.Equal(value, T3.FromTrits(trits));
            Assert.Equal(trits[7], T3.GetTrit(value, 7));
        }
    }

    [Fact]
    public void LoHiJoin_SplitAWordIntoTwoTrytes()
    {
        Random random = new Random(2);
        for (int i = 0; i < Iterations; i++)
        {
            int value = NextWord(random);
            int lo = T3.Lo(value);
            int hi = T3.Hi(value);
            Assert.InRange(lo, -T3.TryteMax, T3.TryteMax);
            Assert.InRange(hi, -T3.TryteMax, T3.TryteMax);
            Assert.Equal(value, T3.Join(lo, hi));
        }
    }

    [Fact]
    public void TritwiseOperations_MatchATritByTritReference()
    {
        Random random = new Random(3);
        for (int i = 0; i < Iterations; i++)
        {
            int a = NextWord(random);
            int b = NextWord(random);
            Assert.Equal(Naive(a, b, (int x, int y) => Math.Min(x, y)), T3.Min(a, b));
            Assert.Equal(Naive(a, b, (int x, int y) => Math.Max(x, y)), T3.Max(a, b));
            Assert.Equal(Naive(a, b, (int x, int y) => x * y), T3.Mask(a, b));
            Assert.Equal(Enumerable.Range(0, 18).Sum((int i) => T3.GetTrit(a, i) * T3.GetTrit(b, i)), T3.Dot(a, b));
            Assert.Equal(Naive(a, b, (int x, int y) => x == y ? x : 0), T3.Consensus(a, b));
            Assert.Equal(Naive(a, b, (int x, int y) => (x + y + 4) % 3 - 1), T3.Sum(a, b));
            Assert.Equal(Naive(a, 0, (int x, int _) => x == -1 ? 1 : -1), T3.Nti(a));
            Assert.Equal(Naive(a, 0, (int x, int _) => x == 1 ? -1 : 1), T3.Pti(a));
        }
    }

    [Theory]
    [InlineData(5, 1, 15)]
    [InlineData(5, -1, 2)]
    [InlineData(4, -1, 1)]
    [InlineData(-5, -1, -2)]
    [InlineData(1, 13, 1594323)]
    [InlineData(1, 14, 0)]
    public void Shl_MultipliesOrDividesByPowersOfThree(int value, int count, int expected)
    {
        Assert.Equal(expected, T3.Shl(value, count));
    }

    [Fact]
    public void Shl_And_Rol_MatchATritByTritReference()
    {
        Random random = new Random(4);
        for (int i = 0; i < Iterations; i++)
        {
            int value = NextWord(random);
            int n = random.Next(-13, 14);
            sbyte[] source = new sbyte[18];
            sbyte[] shifted = new sbyte[18];
            sbyte[] rotated = new sbyte[18];
            T3.ToTrits(value, source);
            for (int t = 0; t < 18; t++)
            {
                int target = t + n;
                if (target >= 0 && target < 18)
                {
                    shifted[target] = source[t];
                }
                rotated[((target % 18) + 18) % 18] = source[t];
            }
            Assert.Equal(T3.FromTrits(shifted), T3.Shl(value, n));
            Assert.Equal(T3.FromTrits(shifted), T3.Shr(value, -n));
            Assert.Equal(T3.FromTrits(rotated), T3.Rol(value, n));
        }
    }

    [Theory]
    [InlineData(193710244, 1, 0, -193710244, 1)]
    [InlineData(-193710244, -1, 0, 193710244, -1)]
    [InlineData(2, 3, 1, 6, 0)]
    [InlineData(2, 3, -1, 4, 0)]
    public void Add_ReportsTheSignedCarry(int a, int b, int carryIn, int expected, int expectedCarry)
    {
        int sum = T3.Add(a, b, carryIn, out int carry);
        Assert.Equal(expected, sum);
        Assert.Equal(expectedCarry, carry);
    }

    [Theory]
    [InlineData(5, 4, "001TT")]
    [InlineData(-5, 4, "00T11")]
    public void ToTernary_PrintsMostSignificantTritFirst(int value, int lastTrits, string expectedTail)
    {
        string text = T3.ToTernary(value, 9);
        Assert.Equal(9, text.Length);
        Assert.EndsWith(expectedTail[^lastTrits..], text);
    }

    [Theory]
    [InlineData(0, "000")]
    [InlineData(13, "00D")]
    [InlineData(-1, "00Z")]
    [InlineData(-13, "00M")]
    [InlineData(14, "01M")]
    [InlineData(9841, "DDD")]
    [InlineData(-9841, "MMM")]
    public void ToBase27_UsesOneDigitPerThreeTrits(int value, string expected)
    {
        Assert.Equal(expected, T3.ToBase27(value, 3));
    }

    [Theory]
    [InlineData("42", 42)]
    [InlineData("-42", -42)]
    [InlineData("0t1T0", 6)]
    [InlineData("0t-+", -2)]
    [InlineData("0t+T0", 6)]
    [InlineData("0z01M", 14)]
    [InlineData("0zDDD", 9841)]
    [InlineData("0x1F", 31)]
    public void TryParse_ReadsEveryLiteralForm(string text, int expected)
    {
        Assert.True(T3.TryParse(text, out int value));
        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0t12")]
    [InlineData("0t1-0")]
    [InlineData("0tT+")]
    [InlineData("0zO")]
    [InlineData("12a")]
    public void TryParse_RejectsMalformedLiterals(string text)
    {
        Assert.False(T3.TryParse(text, out int _));
    }

    private static int NextWord(Random random)
    {
        return random.Next(-T3.WordMax, T3.WordMax + 1);
    }

    private static int Naive(int a, int b, Func<int, int, int> operation)
    {
        long result = 0;
        long weight = 1;
        long x = a;
        long y = b;
        for (int i = 0; i < 18; i++)
        {
            int tx = (int)(((x % 3) + 4) % 3) - 1;
            int ty = (int)(((y % 3) + 4) % 3) - 1;
            result += operation(tx, ty) * weight;
            weight *= 3;
            x = (x - tx) / 3;
            y = (y - ty) / 3;
        }
        return (int)result;
    }
}
