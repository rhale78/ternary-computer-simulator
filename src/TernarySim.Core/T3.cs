using System.Numerics;
using System.Runtime.CompilerServices;

namespace TernarySim.Core;

/// <summary>
/// Balanced ternary arithmetic on ordinary ints. Every word argument must already be in range
/// (-WordMax..WordMax); every result is. Tritwise operations work on two bit planes, one marking
/// the +1 trits and one marking the -1 trits, so a whole word is combined with a few binary instructions.
/// </summary>
public static class T3
{
    public const int TryteTrits = 9;
    public const int WordTrits = 18;
    public const int TryteMod = 19683;
    public const int TryteMax = 9841;
    public const int WordMod = 387420489;
    public const int WordMax = 193710244;

    /// <summary>Base-27 digits for -13..13.</summary>
    public const string Base27Digits = "MNPQRSTUVWXYZ0123456789ABCD";

    private const uint PlaneMask = (1u << WordTrits) - 1;

    private static readonly int[] Powers = BuildPowers();
    private static readonly ushort[] PlusPlane = new ushort[TryteMod];
    private static readonly ushort[] MinusPlane = new ushort[TryteMod];
    private static readonly int[] PlaneValue = new int[1 << TryteTrits];

    static T3()
    {
        for (int bits = 0; bits < PlaneValue.Length; bits++)
        {
            int value = 0;
            for (int i = 0; i < TryteTrits; i++)
            {
                if ((bits & (1 << i)) != 0)
                {
                    value += Powers[i];
                }
            }
            PlaneValue[bits] = value;
        }
        for (int value = -TryteMax; value <= TryteMax; value++)
        {
            int rest = value;
            int plus = 0;
            int minus = 0;
            for (int i = 0; i < TryteTrits; i++)
            {
                int trit = (((rest % 3) + 4) % 3) - 1;
                if (trit > 0)
                {
                    plus |= 1 << i;
                }
                else if (trit < 0)
                {
                    minus |= 1 << i;
                }
                rest = (rest - trit) / 3;
            }
            PlusPlane[value + TryteMax] = (ushort)plus;
            MinusPlane[value + TryteMax] = (ushort)minus;
        }
    }

    /// <summary>3 to the power n, for n from 0 to 18.</summary>
    public static int Pow3(int n)
    {
        return Powers[n];
    }

    public static int Wrap9(long value)
    {
        long rest = (value + TryteMax) % TryteMod;
        if (rest < 0)
        {
            rest += TryteMod;
        }
        return (int)rest - TryteMax;
    }

    public static int Wrap18(long value)
    {
        long rest = (value + WordMax) % WordMod;
        if (rest < 0)
        {
            rest += WordMod;
        }
        return (int)rest - WordMax;
    }

    /// <summary>The low tryte of a word.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Lo(int word)
    {
        return (int)((uint)(word + WordMax) % TryteMod) - TryteMax;
    }

    /// <summary>The high tryte of a word.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Hi(int word)
    {
        return (int)((uint)(word + WordMax) / TryteMod) - TryteMax;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Join(int lo, int hi)
    {
        return lo + (hi * TryteMod);
    }

    /// <summary>Splits a word into its +1 and -1 bit planes, trit 0 in bit 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ToPlanes(int word, out uint plus, out uint minus)
    {
        uint shifted = (uint)(word + WordMax);
        uint hi = shifted / TryteMod;
        uint lo = shifted - (hi * TryteMod);
        plus = PlusPlane[lo] | ((uint)PlusPlane[hi] << TryteTrits);
        minus = MinusPlane[lo] | ((uint)MinusPlane[hi] << TryteTrits);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int FromPlanes(uint plus, uint minus)
    {
        int lo = PlaneValue[plus & 511] - PlaneValue[minus & 511];
        int hi = PlaneValue[(plus >> TryteTrits) & 511] - PlaneValue[(minus >> TryteTrits) & 511];
        return lo + (hi * TryteMod);
    }

    /// <summary>Writes the trits of a word, lowest first. The span length sets how many.</summary>
    public static void ToTrits(int value, Span<sbyte> destination)
    {
        ToPlanes(value, out uint plus, out uint minus);
        for (int i = 0; i < destination.Length; i++)
        {
            destination[i] = (sbyte)((int)((plus >> i) & 1) - (int)((minus >> i) & 1));
        }
    }

    public static int FromTrits(ReadOnlySpan<sbyte> trits)
    {
        int value = 0;
        for (int i = trits.Length - 1; i >= 0; i--)
        {
            value = (value * 3) + trits[i];
        }
        return value;
    }

    public static int GetTrit(int value, int index)
    {
        ToPlanes(value, out uint plus, out uint minus);
        return (int)((plus >> index) & 1) - (int)((minus >> index) & 1);
    }

    /// <summary>Tritwise minimum (AND).</summary>
    public static int Min(int a, int b)
    {
        ToPlanes(a, out uint pa, out uint na);
        ToPlanes(b, out uint pb, out uint nb);
        return FromPlanes(pa & pb, na | nb);
    }

    /// <summary>Tritwise maximum (OR).</summary>
    public static int Max(int a, int b)
    {
        ToPlanes(a, out uint pa, out uint na);
        ToPlanes(b, out uint pb, out uint nb);
        return FromPlanes(pa | pb, na & nb);
    }

    /// <summary>Tritwise product (MSK): a mask trit keeps, clears or negates.</summary>
    public static int Mask(int a, int b)
    {
        ToPlanes(a, out uint pa, out uint na);
        ToPlanes(b, out uint pb, out uint nb);
        return FromPlanes((pa & pb) | (na & nb), (pa & nb) | (na & pb));
    }

    /// <summary>The sum of the 18 tritwise products (DOT), -18 to 18.</summary>
    public static int Dot(int a, int b)
    {
        ToPlanes(a, out uint pa, out uint na);
        ToPlanes(b, out uint pb, out uint nb);
        return BitOperations.PopCount((pa & pb) | (na & nb)) - BitOperations.PopCount((pa & nb) | (na & pb));
    }

    /// <summary>Tritwise consensus: the trit where both agree, else 0.</summary>
    public static int Consensus(int a, int b)
    {
        ToPlanes(a, out uint pa, out uint na);
        ToPlanes(b, out uint pb, out uint nb);
        return FromPlanes(pa & pb, na & nb);
    }

    /// <summary>Tritwise sum modulo 3, without carries (XOR).</summary>
    public static int Sum(int a, int b)
    {
        ToPlanes(a, out uint pa, out uint na);
        ToPlanes(b, out uint pb, out uint nb);
        uint za = ~(pa | na);
        uint zb = ~(pb | nb);
        uint plus = (pa & zb) | (za & pb) | (na & nb);
        uint minus = (na & zb) | (za & nb) | (pa & pb);
        return FromPlanes(plus, minus);
    }

    /// <summary>Negative ternary inverter on every trit: + where the input is -, else -.</summary>
    public static int Nti(int a)
    {
        ToPlanes(a, out uint _, out uint minus);
        return FromPlanes(minus, ~minus & PlaneMask);
    }

    /// <summary>Positive ternary inverter on every trit: - where the input is +, else +.</summary>
    public static int Pti(int a)
    {
        ToPlanes(a, out uint plus, out uint _);
        return FromPlanes(~plus & PlaneMask, plus);
    }

    /// <summary>The low three trits of a shift count, -13..13.</summary>
    public static int ShiftCount(int count)
    {
        int rest = (count + 13) % 27;
        if (rest < 0)
        {
            rest += 27;
        }
        return rest - 13;
    }

    /// <summary>Shifts left by the low three trits of the count; a negative count shifts right and rounds to nearest.</summary>
    public static int Shl(int value, int count)
    {
        int n = ShiftCount(count);
        return n >= 0 ? Wrap18((long)value * Powers[n]) : DropLowTrits(value, -n);
    }

    public static int Shr(int value, int count)
    {
        int n = ShiftCount(count);
        return n <= 0 ? Wrap18((long)value * Powers[-n]) : DropLowTrits(value, n);
    }

    public static int Rol(int value, int count)
    {
        int n = ((ShiftCount(count) % WordTrits) + WordTrits) % WordTrits;
        if (n == 0)
        {
            return value;
        }
        ToPlanes(value, out uint plus, out uint minus);
        plus = ((plus << n) | (plus >> (WordTrits - n))) & PlaneMask;
        minus = ((minus << n) | (minus >> (WordTrits - n))) & PlaneMask;
        return FromPlanes(plus, minus);
    }

    /// <summary>Adds two words and a carry trit. The carry out is non-zero exactly when the sum does not fit.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Add(int a, int b, int carryIn, out int carryOut)
    {
        int sum = a + b + carryIn;
        if (sum > WordMax)
        {
            carryOut = 1;
            return sum - WordMod;
        }
        if (sum < -WordMax)
        {
            carryOut = -1;
            return sum + WordMod;
        }
        carryOut = 0;
        return sum;
    }

    /// <summary>Prints trits as T, 0 and 1, most significant first.</summary>
    public static string ToTernary(int value, int trits)
    {
        Span<char> text = stackalloc char[trits];
        ToPlanes(value, out uint plus, out uint minus);
        for (int i = 0; i < trits; i++)
        {
            bool isPlus = ((plus >> i) & 1) != 0;
            bool isMinus = ((minus >> i) & 1) != 0;
            text[trits - 1 - i] = isPlus ? '1' : isMinus ? 'T' : '0';
        }
        return new string(text);
    }

    /// <summary>Prints one character per three trits, most significant first.</summary>
    public static string ToBase27(int value, int digits)
    {
        Span<char> text = stackalloc char[digits];
        int rest = value;
        for (int i = digits - 1; i >= 0; i--)
        {
            int digit = ShiftCount(rest);
            text[i] = Base27Digits[digit + 13];
            rest = (rest - digit) / 27;
        }
        return new string(text);
    }

    /// <summary>
    /// Reads 42, -42, 0t1T0, 0z01M or 0x1F. In 0t+-0 the digits are signs; they are digits only in a literal that starts
    /// with one, because 0t1-1 is a subtraction.
    /// </summary>
    public static bool TryParse(string text, out int value)
    {
        value = 0;
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }
        bool negative = text[0] == '-';
        ReadOnlySpan<char> body = negative ? text.AsSpan(1) : text.AsSpan();
        int radix = 10;
        if (body.Length > 2 && body[0] == '0')
        {
            char prefix = char.ToLowerInvariant(body[1]);
            radix = prefix == 't' ? 3 : prefix == 'z' ? 27 : prefix == 'x' ? 16 : 10;
            if (radix != 10)
            {
                body = body[2..];
            }
        }
        if (body.Length == 0)
        {
            return false;
        }
        bool signDigits = body[0] is '+' or '-';
        long result = 0;
        foreach (char raw in body)
        {
            if ((raw is '+' or '-' && !signDigits) || !TryDigit(char.ToUpperInvariant(raw), radix, out int digit))
            {
                return false;
            }
            result = (result * radix) + digit;
            if (Math.Abs(result) > WordMod)
            {
                return false;
            }
        }
        if (Math.Abs(result) > WordMax)
        {
            return false;
        }
        value = (int)(negative ? -result : result);
        return true;
    }

    private static bool TryDigit(char c, int radix, out int digit)
    {
        switch (radix)
        {
            case 3:
                digit = c is '1' or '+' ? 1 : c is 'T' or '-' ? -1 : 0;
                return c is '0' or '1' or '+' or 'T' or '-';
            case 27:
                digit = Base27Digits.IndexOf(c) - 13;
                return digit >= -13;
            case 16:
                digit = c is >= '0' and <= '9' ? c - '0' : c is >= 'A' and <= 'F' ? c - 'A' + 10 : -1;
                return digit >= 0;
            default:
                digit = c - '0';
                return c is >= '0' and <= '9';
        }
    }

    private static int DropLowTrits(int value, int n)
    {
        long divisor = Powers[n];
        long shifted = value + ((divisor - 1) / 2);
        long quotient = shifted / divisor;
        if (shifted % divisor < 0)
        {
            quotient--;
        }
        return (int)quotient;
    }

    private static int[] BuildPowers()
    {
        int[] powers = new int[WordTrits + 1];
        powers[0] = 1;
        for (int i = 1; i < powers.Length; i++)
        {
            powers[i] = powers[i - 1] * 3;
        }
        return powers;
    }
}
