using System.Globalization;
using System.Numerics;

namespace TernarySim.Core;

/// <summary>
/// The float of Tern C, in one word: the low 14 trits are the mantissa m, the high 4 trits the exponent e, and the value
/// is m / 3^13 * 3^e. The first trit of m is never 0, except in the number 0, which is the word 0. So every value has one
/// form, m reaches from 797162 to 2391484 and the largest number is the word with a + in every trit.
/// <para>
/// This class works with exact fractions and rounds once at the end. It is what the compiler uses for constants, and what
/// the library of the machine (os/lib/float.c) is measured against; both must give the same trits.
/// </para>
/// <para>
/// There is no infinity: a result that is too large becomes the largest number, and dividing by zero gives that, too.
/// Results halfway between two numbers go to the one nearer to zero.
/// </para>
/// </summary>
public static class TernaryFloat
{
    public const int MantissaTrits = 14;
    public const int MaxExponent = 40;
    public const int Largest = T3.WordMax;

    /// <summary>The largest number with a minus: only the mantissa is turned round, so this is not the lowest word.</summary>
    public const int Lowest = Largest - (2 * MaxMantissa);

    /// <summary>3^14, one step of the exponent.</summary>
    private const int Unit = 4_782_969;

    /// <summary>14 trits, all +.</summary>
    private const int MaxMantissa = 2_391_484;

    private const int PointTrits = MantissaTrits - 1;

    /// <summary>Texts with more decimal places than this before or after the first digit are beyond the range anyway.</summary>
    private const int MaxDecimalExponent = 60;

    /// <summary>The value as a fraction; the denominator is a power of three.</summary>
    public static (BigInteger Numerator, BigInteger Denominator) ToRatio(int word)
    {
        int mantissa = T3.Mask(word, MaxMantissa);
        int power = ((word - mantissa) / Unit) - PointTrits;
        return power >= 0
            ? (mantissa * BigInteger.Pow(3, power), BigInteger.One)
            : (mantissa, BigInteger.Pow(3, -power));
    }

    /// <summary>The nearest number to a fraction. The denominator must be positive.</summary>
    public static int FromRatio(BigInteger numerator, BigInteger denominator)
    {
        if (numerator.IsZero)
        {
            return 0;
        }
        BigInteger size = BigInteger.Abs(numerator);
        int exponent = PointTrits;
        // Now the value is size / denominator * 3^(exponent - 13). Move the point until the whole part has 14 trits.
        while (2 * size <= ((2 * (BigInteger)MaxMantissa) + 1) / 3 * denominator)
        {
            size *= 3;
            exponent--;
        }
        while (2 * size > ((2 * (BigInteger)MaxMantissa) + 1) * denominator)
        {
            denominator *= 3;
            exponent++;
        }
        BigInteger mantissa = BigInteger.DivRem(size, denominator, out BigInteger rest);
        if (2 * rest > denominator)
        {
            mantissa++;
        }
        int word = exponent > MaxExponent ? Largest : exponent < -MaxExponent ? 0 : (exponent * Unit) + (int)mantissa;
        return numerator.Sign < 0 ? Negate(word) : word;
    }

    public static int Add(int a, int b)
    {
        (BigInteger an, BigInteger ad) = ToRatio(a);
        (BigInteger bn, BigInteger bd) = ToRatio(b);
        return FromRatio((an * bd) + (bn * ad), ad * bd);
    }

    public static int Subtract(int a, int b)
    {
        return Add(a, Negate(b));
    }

    public static int Multiply(int a, int b)
    {
        (BigInteger an, BigInteger ad) = ToRatio(a);
        (BigInteger bn, BigInteger bd) = ToRatio(b);
        return FromRatio(an * bn, ad * bd);
    }

    public static int Divide(int a, int b)
    {
        (BigInteger an, BigInteger ad) = ToRatio(a);
        (BigInteger bn, BigInteger bd) = ToRatio(b);
        if (bn.IsZero)
        {
            return an.Sign < 0 ? Lowest : an.IsZero ? 0 : Largest;
        }
        return FromRatio(an * bd * bn.Sign, ad * BigInteger.Abs(bn));
    }

    /// <summary>-1, 0 or 1.</summary>
    public static int Compare(int a, int b)
    {
        (BigInteger an, BigInteger ad) = ToRatio(a);
        (BigInteger bn, BigInteger bd) = ToRatio(b);
        return (an * bd).CompareTo(bn * ad);
    }

    /// <summary>Only the mantissa changes its sign, not the exponent.</summary>
    public static int Negate(int word)
    {
        return word - (2 * T3.Mask(word, MaxMantissa));
    }

    /// <summary>-1, 0 or 1.</summary>
    public static int Sign(int word)
    {
        return Math.Sign(T3.Mask(word, MaxMantissa));
    }

    public static int FromInt(int value)
    {
        return FromRatio(value, BigInteger.One);
    }

    /// <summary>Cuts the fraction off. What is too large for a word becomes the largest one.</summary>
    public static int ToInt(int word)
    {
        (BigInteger numerator, BigInteger denominator) = ToRatio(word);
        return (int)BigInteger.Clamp(numerator / denominator, -T3.WordMax, T3.WordMax);
    }

    public static double ToDouble(int word)
    {
        (BigInteger numerator, BigInteger denominator) = ToRatio(word);
        return (double)numerator / (double)denominator;
    }

    /// <summary>
    /// The nearest number to a decimal text such as 12, 1.5, .5 or -6.02e23. False when it is no number, and also when it
    /// is too large; then the word is the largest number.
    /// </summary>
    public static bool TryParse(string text, out int word)
    {
        word = 0;
        int at = 0;
        bool negative = text.StartsWith('-');
        if (negative || text.StartsWith('+'))
        {
            at++;
        }
        BigInteger digits = BigInteger.Zero;
        int count = 0;
        int places = 0;
        bool point = false;
        for (; at < text.Length && (char.IsAsciiDigit(text[at]) || (text[at] == '.' && !point)); at++)
        {
            if (text[at] == '.')
            {
                point = true;
                continue;
            }
            digits = (digits * 10) + (text[at] - '0');
            count++;
            places += point ? 1 : 0;
        }
        if (count == 0)
        {
            return false;
        }
        BigInteger exponent = BigInteger.Zero;
        if (at < text.Length)
        {
            string rest = text[(at + 1)..];
            if (text[at] is not ('e' or 'E') || !BigInteger.TryParse(rest, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent))
            {
                return false;
            }
        }
        if (digits.IsZero)
        {
            return true;
        }
        exponent -= places;
        BigInteger magnitude = exponent + digits.ToString(CultureInfo.InvariantCulture).Length;
        if (magnitude < -MaxDecimalExponent)
        {
            return true;
        }
        BigInteger sign = negative ? BigInteger.MinusOne : BigInteger.One;
        if (magnitude > MaxDecimalExponent)
        {
            word = negative ? Lowest : Largest;
            return false;
        }
        word = exponent.Sign >= 0
            ? FromRatio(sign * digits * BigInteger.Pow(10, (int)exponent), BigInteger.One)
            : FromRatio(sign * digits, BigInteger.Pow(10, (int)-exponent));
        // The largest number is also what anything beyond it becomes; only its own text is no mistake.
        return word is not (Largest or Lowest) || IsLargest(digits, (int)exponent);
    }

    private static bool IsLargest(BigInteger digits, int exponent)
    {
        BigInteger limit = ((2 * (BigInteger)MaxMantissa) + 1) * BigInteger.Pow(3, MaxExponent - PointTrits);
        BigInteger twice = 2 * digits;
        return exponent >= 0 ? twice * BigInteger.Pow(10, exponent) <= limit : twice <= limit * BigInteger.Pow(10, -exponent);
    }
}
