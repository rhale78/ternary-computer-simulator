namespace TernarySim.Core;

/// <summary>Binary numbers with one bit in each trit, 0 or 1. AND and OR of the processor are the binary ones for them; see os/lib/bits.h.</summary>
public static class CodedBinary
{
    public const int Bits = 18;
    public const int Min = -(1 << (Bits - 1));
    public const int Max = (1 << Bits) - 1;

    /// <summary>A negative number is taken in two's complement.</summary>
    public static int FromInt(int value)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, Max);
        ArgumentOutOfRangeException.ThrowIfLessThan(value, Min);
        int word = 0;
        for (int bit = Bits - 1; bit >= 0; bit--)
        {
            word = (word * 3) + ((value >> bit) & 1);
        }
        return word;
    }
}

/// <summary>Ternary-coded decimal: three trits per decimal digit, six digits in a word. See docs/spec/09-packed-text.md.</summary>
public static class CodedDecimal
{
    public const int Digits = 6;
    public const int Max = 999_999;

    public static int FromInt(int value)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, Max);
        ArgumentOutOfRangeException.ThrowIfLessThan(value, -Max);
        int word = 0;
        for (int place = 1; value != 0; place *= 27)
        {
            word += value % 10 * place;
            value /= 10;
        }
        return word;
    }

    /// <summary>
    /// The instructions DAA and DAS: put the digits right after an ordinary sum of two coded numbers with the same sign, or after
    /// a difference of such numbers. In a sum two digits make up to 19 with a carry; three trits hold 13 and turn negative above it,
    /// so a digit that is negative was too large as well.
    /// </summary>
    /// <param name="word">The sum or difference.</param>
    /// <param name="sign">The sign of the exact result, which the S flag holds after ADD, ADC, SUB and SBB.</param>
    /// <param name="afterSum">DAA if true, DAS if false.</param>
    /// <param name="over">The seventh digit, 1 or -1, or 0.</param>
    public static int Adjust(int word, int sign, bool afterSum, out int over)
    {
        word *= sign;
        int one = afterSum ? 1 : -1;
        int result = 0;
        int up = 0;
        bool wrong = false;
        for (int place = 1, i = 0; i < Digits; i++, place *= 27)
        {
            int digit = T3.Mask(word, 13);
            word = (word - digit) / 27;
            int sum = digit + up;
            wrong = afterSum ? digit < 0 || sum >= 10 : sum < 0;
            up = wrong && (digit >= 0 || !afterSum) ? one : 0;
            sum -= wrong ? 10 * one : 0;
            result += (sum < -13 ? sum + 27 : sum) * place;
        }
        over = wrong ? one * sign : 0;
        return result * sign;
    }

    /// <summary>The number. Digits above 9 and mixed signs, which no packed number has, count with their value.</summary>
    public static int ToInt(int word)
    {
        int value = 0;
        for (int place = 1; place <= 100_000; place *= 10)
        {
            int digit = T3.Mask(word, 13);
            value += digit * place;
            word = (word - digit) / 27;
        }
        return value;
    }
}
