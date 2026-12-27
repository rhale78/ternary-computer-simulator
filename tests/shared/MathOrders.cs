using System.Numerics;
using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.Tests;

/// <summary>Numbers for the math chip, and what must come out: the result of the software and the word that STATUS shows.</summary>
internal static class MathOrders
{
    private const int Unit = 4_782_969;
    private const int Most = 2_391_484;
    private const int Least = 797_162;

    public static readonly int[] All =
        [MathDevice.Add, MathDevice.Subtract, MathDevice.Compare, MathDevice.Multiply, MathDevice.Divide, MathDevice.FromWhole, MathDevice.ToWhole, MathDevice.Round];

    /// <summary>All pairs of the special numbers first, then pairs by chance: near to each other, at both ends of the range, and with few trits.</summary>
    public static IEnumerable<(int A, int B)> Pairs(Random random, int count)
    {
        int[] exponents = [-40, -39, -27, -14, -13, -1, 0, 1, 12, 13, 14, 17, 18, 27, 39, 40];
        int[] mantissas = [Least, Least + 1, 1_594_323, 1_594_322, 1_594_324, 3_188_646 / 2, Most - 1, Most];
        int[] special = [0, .. exponents.SelectMany((int e) => mantissas.SelectMany((int m) => new[] { (e * Unit) + m, (e * Unit) - m }))];
        if (count > special.Length * special.Length)
        {
            foreach (int a in special)
            {
                foreach (int b in special)
                {
                    yield return (a, b);
                    count--;
                }
            }
        }
        while (count-- > 0)
        {
            int range = random.Next(3) switch { 0 => 40, 1 => 15, _ => 3 };
            int a = Number(random, 0, range);
            yield return (a, Number(random, random.Next(4) == 0 ? 0 : Math.Clamp((int)Math.Round((double)a / Unit), -37, 37), random.Next(3) == 0 ? 40 : 3));
        }
    }

    public static (int Result, int Status) Expect(int order, int a, int b)
    {
        (BigInteger an, BigInteger ad) = TernaryFloat.ToRatio(a);
        (BigInteger bn, BigInteger bd) = TernaryFloat.ToRatio(b);
        int result = order switch
        {
            MathDevice.Add => TernaryFloat.Add(a, b),
            MathDevice.Subtract => TernaryFloat.Subtract(a, b),
            MathDevice.Compare => TernaryFloat.Compare(a, b),
            MathDevice.Multiply => TernaryFloat.Multiply(a, b),
            MathDevice.Divide => TernaryFloat.Divide(a, b),
            MathDevice.FromWhole => TernaryFloat.FromInt(a),
            MathDevice.ToWhole => TernaryFloat.ToInt(a),
            _ => (int)BigInteger.Clamp(Nearest(an, ad), -T3.WordMax, T3.WordMax),
        };
        bool byNothing = order == MathDevice.Divide && bn.IsZero;
        (BigInteger n, BigInteger d) = order switch
        {
            MathDevice.Add => ((an * bd) + (bn * ad), ad * bd),
            MathDevice.Subtract => ((an * bd) - (bn * ad), ad * bd),
            MathDevice.Multiply => (an * bn, ad * bd),
            MathDevice.Divide => (an * bd, ad * BigInteger.Abs(bn)),
            MathDevice.ToWhole or MathDevice.Round => (an, ad),
            _ => (BigInteger.Zero, BigInteger.One),
        };
        bool whole = order is MathDevice.ToWhole or MathDevice.Round;
        // The largest number, and half a step of its last trit.
        BigInteger limit = whole ? (2 * (BigInteger)T3.WordMax) + 1 : ((2 * (BigInteger)Most) + 1) * BigInteger.Pow(3, 27);
        bool tooLarge = !byNothing && 2 * BigInteger.Abs(n) > limit * d;
        bool tooSmall = !byNothing && !whole && result == 0 && !n.IsZero;
        int sign = whole || order == MathDevice.Compare ? Math.Sign(result) : TernaryFloat.Sign(result);
        return (result, sign + (tooLarge ? 3 : tooSmall ? -3 : 0) + (byNothing ? 9 : 0) - MathDevice.StateTrit);
    }

    /// <summary>Every fraction of three has a nearest whole number.</summary>
    private static BigInteger Nearest(BigInteger n, BigInteger d)
    {
        return ((2 * BigInteger.Abs(n)) + d) / (2 * d) * n.Sign;
    }

    private static int Number(Random random, int exponent, int range)
    {
        int mantissa = random.Next(4) switch
        {
            0 => (int)Math.Pow(3, random.Next(14)) * random.Next(1, 30),
            1 => Most - random.Next(5),
            2 => Least + random.Next(5),
            _ => random.Next(Least, Most + 1),
        };
        mantissa = Math.Min(mantissa, Most);
        while (mantissa < Least)
        {
            mantissa *= 3;
        }
        if (mantissa > Most)
        {
            mantissa = Most;
        }
        int place = Math.Clamp(exponent + random.Next(-range, range + 1), -40, 40);
        return random.Next(50) == 0 ? 0 : (place * Unit) + (random.Next(2) == 0 ? mantissa : -mantissa);
    }
}
