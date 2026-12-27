using System.Buffers.Binary;

namespace TernarySim.Core.Binary;

/// <summary>How a text is written in bytes.</summary>
public enum TextCode
{
    Utf8,
    Utf16,
    Utf16BigEnd,
    Latin1,
    Cp437,
}

/// <summary>What could not be taken over and is a question mark now.</summary>
/// <param name="Broken">Places where the bytes are no character.</param>
/// <param name="Foreign">Characters that the other side does not have: above 9841 on the machine, or not in the code page.</param>
/// <param name="First">Where the first of both stood, or -1.</param>
public readonly record struct TextLoss(int Broken, int Foreign, int First)
{
    public static readonly TextLoss None = new(0, 0, -1);

    public int Count => Broken + Foreign;
}

/// <summary>Texts of the binary world to and from characters of the machine, one per tryte.</summary>
public static class ByteText
{
    private const short Unknown = (short)'?';

    /// <summary>The upper half of the code page of the first PCs.</summary>
    private const string Upper437 =
        "\u00C7\u00FC\u00E9\u00E2\u00E4\u00E0\u00E5\u00E7\u00EA\u00EB\u00E8\u00EF\u00EE\u00EC\u00C4\u00C5"
        + "\u00C9\u00E6\u00C6\u00F4\u00F6\u00F2\u00FB\u00F9\u00FF\u00D6\u00DC\u00A2\u00A3\u00A5\u20A7\u0192"
        + "\u00E1\u00ED\u00F3\u00FA\u00F1\u00D1\u00AA\u00BA\u00BF\u2310\u00AC\u00BD\u00BC\u00A1\u00AB\u00BB"
        + "\u2591\u2592\u2593\u2502\u2524\u2561\u2562\u2556\u2555\u2563\u2551\u2557\u255D\u255C\u255B\u2510"
        + "\u2514\u2534\u252C\u251C\u2500\u253C\u255E\u255F\u255A\u2554\u2569\u2566\u2560\u2550\u256C\u2567"
        + "\u2568\u2564\u2565\u2559\u2558\u2552\u2553\u256B\u256A\u2518\u250C\u2588\u2584\u258C\u2590\u2580"
        + "\u03B1\u00DF\u0393\u03C0\u03A3\u03C3\u00B5\u03C4\u03A6\u0398\u03A9\u03B4\u221E\u03C6\u03B5\u2229"
        + "\u2261\u00B1\u2265\u2264\u2320\u2321\u00F7\u2248\u00B0\u2219\u00B7\u221A\u207F\u00B2\u25A0\u00A0";

    /// <summary>What cannot be a character of the machine becomes a question mark and is counted.</summary>
    public static short[] Decode(ReadOnlySpan<byte> bytes, TextCode code, out TextLoss loss)
    {
        short[] text = new short[bytes.Length];
        int count = 0;
        int broken = 0;
        int foreign = 0;
        int first = -1;
        for (int at = 0; at < bytes.Length;)
        {
            int start = at;
            int point = code switch
            {
                TextCode.Utf8 => NextUtf8(bytes, ref at),
                TextCode.Utf16 or TextCode.Utf16BigEnd => NextUtf16(bytes, code == TextCode.Utf16BigEnd, ref at),
                TextCode.Cp437 when bytes[at] >= 128 => Upper437[bytes[at++] - 128],
                _ => bytes[at++],
            };
            if (point is < 0 or > T3.TryteMax)
            {
                broken += point < 0 ? 1 : 0;
                foreign += point < 0 ? 0 : 1;
                first = first < 0 ? start : first;
                point = Unknown;
            }
            text[count++] = (short)point;
        }
        loss = new TextLoss(broken, foreign, first);
        return text[..count];
    }

    public static byte[] Encode(ReadOnlySpan<short> text, TextCode code, out TextLoss loss)
    {
        byte[] bytes = new byte[checked(text.Length * 3)];
        int count = 0;
        int foreign = 0;
        int first = -1;
        for (int i = 0; i < text.Length; i++)
        {
            int c = text[i];
            int one = code switch
            {
                TextCode.Latin1 => c < 256 ? c : -1,
                TextCode.Cp437 => c < 128 ? c : Place437(c),
                _ => c,
            };
            if (one < 0)
            {
                foreign++;
                first = first < 0 ? i : first;
                one = Unknown;
            }
            switch (code)
            {
                case TextCode.Utf16:
                    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(count), (ushort)one);
                    count += 2;
                    break;
                case TextCode.Utf16BigEnd:
                    BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(count), (ushort)one);
                    count += 2;
                    break;
                case TextCode.Utf8 when one >= 0x800:
                    bytes[count++] = (byte)(0xE0 + (one >> 12));
                    bytes[count++] = (byte)(0x80 + ((one >> 6) & 63));
                    bytes[count++] = (byte)(0x80 + (one & 63));
                    break;
                case TextCode.Utf8 when one >= 0x80:
                    bytes[count++] = (byte)(0xC0 + (one >> 6));
                    bytes[count++] = (byte)(0x80 + (one & 63));
                    break;
                default:
                    bytes[count++] = (byte)one;
                    break;
            }
        }
        loss = new TextLoss(0, foreign, first);
        return bytes[..count];
    }

    /// <summary>The byte order mark at the start: which code it stands for, and how long it is. 0 without one.</summary>
    public static int MarkLength(ReadOnlySpan<byte> bytes, out TextCode code)
    {
        code = TextCode.Utf8;
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            return 3;
        }
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || bytes.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
        {
            code = bytes[0] == 0xFF ? TextCode.Utf16 : TextCode.Utf16BigEnd;
            return 2;
        }
        return 0;
    }

    /// <summary>Is this the beginning of a text in UTF-8 without 0 bytes? A character may be cut off at the end when more follows.</summary>
    public static bool LooksLikeText(ReadOnlySpan<byte> bytes, bool moreFollows)
    {
        for (int at = 0; at < bytes.Length;)
        {
            if (bytes[at] == 0)
            {
                return false;
            }
            int start = at;
            if (NextUtf8(bytes, ref at) < 0)
            {
                // Everything up to the end belongs to the start of one character, and that needs more bytes.
                return moreFollows && at == bytes.Length && at - start < 4 && Needs(bytes[start]) > at - start;
            }
        }
        return true;
    }

    private static int Place437(int c)
    {
        int place = c <= 0xFFFF ? Upper437.IndexOf((char)c) : -1;
        return place < 0 ? -1 : place + 128;
    }

    private static int Needs(byte first)
    {
        return first switch
        {
            >= 0xC2 and <= 0xDF => 2,
            >= 0xE0 and <= 0xEF => 3,
            >= 0xF0 and <= 0xF4 => 4,
            _ => 1,
        };
    }

    /// <summary>One code point, or -1. A broken character ends before the first byte that cannot belong to it, as in browsers.</summary>
    private static int NextUtf8(ReadOnlySpan<byte> bytes, ref int at)
    {
        byte first = bytes[at++];
        if (first < 0x80)
        {
            return first;
        }
        int needs = Needs(first);
        if (needs == 1)
        {
            return -1;
        }
        int point = first & (0x7F >> needs);
        int least = first == 0xE0 ? 0xA0 : first == 0xF0 ? 0x90 : 0x80;
        int most = first == 0xED ? 0x9F : first == 0xF4 ? 0x8F : 0xBF;
        while (--needs > 0)
        {
            if (at >= bytes.Length || bytes[at] < least || bytes[at] > most)
            {
                return -1;
            }
            point = (point << 6) + (bytes[at++] & 63);
            least = 0x80;
            most = 0xBF;
        }
        return point;
    }

    private static int NextUtf16(ReadOnlySpan<byte> bytes, bool bigEnd, ref int at)
    {
        if (at + 1 >= bytes.Length)
        {
            at = bytes.Length;
            return -1;
        }
        int unit = Unit(bytes, at, bigEnd);
        at += 2;
        if (unit is < 0xD800 or > 0xDFFF)
        {
            return unit;
        }
        if (unit > 0xDBFF || at + 1 >= bytes.Length || Unit(bytes, at, bigEnd) is not (>= 0xDC00 and <= 0xDFFF))
        {
            return -1;
        }
        int low = Unit(bytes, at, bigEnd);
        at += 2;
        return 0x10000 + ((unit - 0xD800) << 10) + low - 0xDC00;
    }

    private static int Unit(ReadOnlySpan<byte> bytes, int at, bool bigEnd)
    {
        return bigEnd ? BinaryPrimitives.ReadUInt16BigEndian(bytes[at..]) : BinaryPrimitives.ReadUInt16LittleEndian(bytes[at..]);
    }
}
