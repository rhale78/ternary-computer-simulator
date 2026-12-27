using System.Numerics;

namespace TernarySim.Core.Binary;

/// <summary>What became of a real number on its way to the other side.</summary>
public enum RealResult
{
    /// <summary>The nearest value.</summary>
    Number,

    /// <summary>Too large. The result is the largest number, or infinity in the binary formats.</summary>
    Large,

    /// <summary>Nearer to 0 than to the smallest number, so it is 0 now.</summary>
    Small,

    /// <summary>It was infinite. The result is the largest number.</summary>
    Infinite,

    /// <summary>It was no number (NaN). The result is 0.</summary>
    NotANumber,
}

/// <summary>A binary format of IEEE 754.</summary>
/// <param name="Size">In bytes.</param>
/// <param name="Precision">Bits of the mantissa, the hidden one included.</param>
/// <param name="Least">Exponent of the smallest number that has all of them.</param>
public sealed record RealFormat(int Size, int Precision, int Least)
{
    public static readonly RealFormat Half = new(2, 11, -14);
    public static readonly RealFormat Single = new(4, 24, -126);
    public static readonly RealFormat Double = new(8, 53, -1022);
}

/// <summary>Whole and real numbers in bytes. Everything is exact and rounds once at the end.</summary>
public static class Numbers
{
    /// <summary>1 to 8 bytes.</summary>
    public static BigInteger ReadInteger(ReadOnlySpan<byte> bytes, bool signed, bool bigEndian)
    {
        return new BigInteger(bytes, !signed, bigEndian);
    }

    /// <summary>False when the number does not fit; then nothing is written.</summary>
    public static bool TryWriteInteger(BigInteger value, Span<byte> bytes, bool signed, bool bigEndian)
    {
        BigInteger range = BigInteger.One << (8 * bytes.Length);
        BigInteger least = signed ? -range / 2 : BigInteger.Zero;
        if (value < least || value >= least + range)
        {
            return false;
        }
        BigInteger rest = value.Sign < 0 ? value + range : value;
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[bigEndian ? bytes.Length - 1 - i : i] = (byte)(rest & 255);
            rest >>= 8;
        }
        return true;
    }

    /// <summary>The nearest float of the machine (<see cref="TernaryFloat"/>).</summary>
    public static RealResult ReadReal(ReadOnlySpan<byte> bytes, bool bigEndian, out int word)
    {
        RealResult result = Split(bytes, bigEndian, out bool negative, out BigInteger mantissa, out int exponent);
        if (result != RealResult.Number)
        {
            word = result == RealResult.NotANumber ? 0 : negative ? TernaryFloat.Lowest : TernaryFloat.Largest;
            return result;
        }
        (BigInteger top, BigInteger bottom) = Scale(negative ? -mantissa : mantissa, 2, exponent);
        word = TernaryFloat.FromRatio(top, bottom);
        // The largest float reaches up to 3^41 / 2.
        if (2 * BigInteger.Abs(top) > BigInteger.Pow(3, 41) * bottom)
        {
            return RealResult.Large;
        }
        return word == 0 && !top.IsZero ? RealResult.Small : RealResult.Number;
    }

    /// <summary>A float of the machine as the nearest number of a binary format.</summary>
    public static RealResult WriteReal(int word, Span<byte> bytes, bool bigEndian)
    {
        (BigInteger top, BigInteger bottom) = TernaryFloat.ToRatio(word);
        return Write(top, bottom, bytes, bigEndian);
    }

    /// <summary>
    /// The number as digits * base^exponent, with as many digits as fit below <paramref name="most"/> and no zeros at the end.
    /// </summary>
    /// <param name="exact">False when it was rounded.</param>
    public static RealResult ReadWide(ReadOnlySpan<byte> bytes, bool bigEndian, int numberBase, BigInteger most, out BigInteger digits, out int exponent, out bool exact)
    {
        exponent = 0;
        digits = 0;
        exact = true;
        RealResult result = Split(bytes, bigEndian, out bool negative, out BigInteger mantissa, out int power);
        if (result != RealResult.Number || mantissa.IsZero)
        {
            return result;
        }
        (BigInteger top, BigInteger bottom) = Scale(mantissa, 2, power);
        while (top > most * bottom)
        {
            bottom *= numberBase;
            exponent++;
        }
        while (!(top % bottom).IsZero && top * numberBase <= most * bottom)
        {
            top *= numberBase;
            exponent--;
        }
        digits = BigInteger.DivRem(top, bottom, out BigInteger rest);
        exact = rest.IsZero;
        digits += 2 * rest > bottom ? 1 : 0;
        while (!digits.IsZero && (digits % numberBase).IsZero)
        {
            digits /= numberBase;
            exponent++;
        }
        digits = negative ? -digits : digits;
        return result;
    }

    /// <summary>digits * base^exponent as the nearest number of a binary format.</summary>
    public static RealResult WriteWide(BigInteger digits, int numberBase, int exponent, Span<byte> bytes, bool bigEndian)
    {
        // Beyond this no exponent makes a difference, and the powers would get long.
        exponent = Math.Clamp(exponent, -1200, 1200);
        (BigInteger top, BigInteger bottom) = Scale(digits, numberBase, exponent);
        return Write(top, bottom, bytes, bigEndian);
    }

    private static RealFormat FormatOf(int size)
    {
        return size switch
        {
            2 => RealFormat.Half,
            4 => RealFormat.Single,
            8 => RealFormat.Double,
            _ => throw new ArgumentException("A real number has 2, 4 or 8 bytes."),
        };
    }

    private static (BigInteger Top, BigInteger Bottom) Scale(BigInteger value, int numberBase, int exponent)
    {
        return exponent >= 0 ? (value * BigInteger.Pow(numberBase, exponent), BigInteger.One) : (value, BigInteger.Pow(numberBase, -exponent));
    }

    private static RealResult Split(ReadOnlySpan<byte> bytes, bool bigEndian, out bool negative, out BigInteger mantissa, out int exponent)
    {
        RealFormat format = FormatOf(bytes.Length);
        BigInteger all = ReadInteger(bytes, false, bigEndian);
        BigInteger hidden = BigInteger.One << (format.Precision - 1);
        negative = !(all >> ((8 * format.Size) - 1)).IsZero;
        mantissa = all & (hidden - 1);
        int most = (1 << ((8 * format.Size) - format.Precision)) - 1;
        exponent = (int)((all >> (format.Precision - 1)) & most);
        if (exponent == most)
        {
            return mantissa.IsZero ? RealResult.Infinite : RealResult.NotANumber;
        }
        mantissa += exponent > 0 ? hidden : 0;
        exponent = Math.Max(exponent, 1) - 1 + format.Least - format.Precision + 1;
        return RealResult.Number;
    }

    /// <summary>The nearest one; of two that are equally near, the even one, as every binary machine does it.</summary>
    private static RealResult Write(BigInteger top, BigInteger bottom, Span<byte> bytes, bool bigEndian)
    {
        RealFormat format = FormatOf(bytes.Length);
        BigInteger size = BigInteger.Abs(top);
        BigInteger infinity = (((BigInteger.One << ((8 * format.Size) - format.Precision)) - 1) << (format.Precision - 1));
        BigInteger all = 0;
        if (!size.IsZero)
        {
            // 2^exponent is the highest power that is not above the number.
            int exponent = (int)(size.GetBitLength() - bottom.GetBitLength());
            exponent -= Compare(size, bottom, exponent) < 0 ? 1 : 0;
            exponent = Math.Max(exponent, format.Least);
            int shift = format.Precision - 1 - exponent;
            size <<= Math.Max(shift, 0);
            bottom <<= Math.Max(-shift, 0);
            BigInteger mantissa = BigInteger.DivRem(size, bottom, out BigInteger rest);
            int half = (2 * rest).CompareTo(bottom);
            mantissa += half > 0 || (half == 0 && !mantissa.IsEven) ? 1 : 0;
            // The hidden bit adds 1 to the exponent by itself, and so does a mantissa that was rounded up to the next power.
            all = mantissa + ((BigInteger)(exponent - format.Least) << (format.Precision - 1));
        }
        RealResult result = all >= infinity ? RealResult.Large : all.IsZero && !top.IsZero ? RealResult.Small : RealResult.Number;
        all = BigInteger.Min(all, infinity);
        all += top.Sign < 0 ? BigInteger.One << ((8 * format.Size) - 1) : 0;
        TryWriteInteger(all, bytes, false, bigEndian);
        return result;
    }

    private static int Compare(BigInteger top, BigInteger bottom, int exponent)
    {
        return (top << Math.Max(-exponent, 0)).CompareTo(bottom << Math.Max(exponent, 0));
    }
}
