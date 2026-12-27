using System.Text;

namespace TernarySim.Core.Binary;

/// <summary>Bytes written with characters or packed into trytes. Every reader refuses what is not complete.</summary>
public static class Codings
{
    private const string Digits64 = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    private const int HexLine = 64;
    private const int Base64Line = 76;
    private const int EndMark = 16384;

    /// <summary>Lower case, 32 bytes in a line. Without lines when <paramref name="lines"/> is false.</summary>
    public static string ToHex(ReadOnlySpan<byte> bytes, bool lines = false)
    {
        string all = Convert.ToHexStringLower(bytes);
        return lines ? InLines(all, HexLine) : all;
    }

    /// <summary>Blanks and ends of lines may stand between two bytes.</summary>
    public static byte[] FromHex(string text)
    {
        List<byte> bytes = [];
        for (int i = 0; i < text.Length; i++)
        {
            if (IsSpace(text[i]))
            {
                continue;
            }
            if (!char.IsAsciiHexDigit(text[i]) || i + 1 >= text.Length || !char.IsAsciiHexDigit(text[i + 1]))
            {
                throw new InvalidDataException($"Character {i} is no hexadecimal byte.");
            }
            bytes.Add((byte)((Convert.ToInt32(text[i].ToString(), 16) << 4) + Convert.ToInt32(text[i + 1].ToString(), 16)));
            i++;
        }
        return [.. bytes];
    }

    /// <summary>With = at the end; 76 characters in a line, or no lines.</summary>
    public static string ToBase64(ReadOnlySpan<byte> bytes, bool lines = false)
    {
        string all = Convert.ToBase64String(bytes);
        return lines ? InLines(all, Base64Line) : all;
    }

    /// <summary>Blanks and ends of lines are skipped. The = at the end must be there, and bits that no byte uses must be 0.</summary>
    public static byte[] FromBase64(string text)
    {
        List<byte> bytes = [];
        int bits = 0;
        int count = 0;
        int ends = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (IsSpace(text[i]))
            {
                continue;
            }
            int digit = Digits64.IndexOf(text[i]);
            if (text[i] == '=' && count + ends is 2 or 3 && count >= 2)
            {
                ends++;
                continue;
            }
            if (digit < 0 || ends > 0)
            {
                throw new InvalidDataException($"Character {i} does not belong into base 64.");
            }
            bits = (bits << 6) + digit;
            if (++count == 4)
            {
                bytes.AddRange([(byte)(bits >> 16), (byte)(bits >> 8), (byte)bits]);
                bits = 0;
                count = 0;
            }
        }
        if (count > 0)
        {
            int unused = count == 2 ? 4 : 2;
            if (count + ends != 4 || (bits & ((1 << unused) - 1)) != 0)
            {
                throw new InvalidDataException("The end of the base 64 is missing or damaged.");
            }
            bits >>= unused;
            if (count == 3)
            {
                bytes.Add((byte)(bits >> 8));
            }
            bytes.Add((byte)bits);
        }
        return [.. bytes];
    }

    /// <summary>The packing <c>bytes</c> of docs/spec/09-packed-text.md, with its end.</summary>
    public static short[] ToPacked(ReadOnlySpan<byte> bytes)
    {
        List<short> trytes = new((bytes.Length / 7 * 4) + 5);
        for (int at = 0; at < bytes.Length; at += 7)
        {
            int length = Math.Min(7, bytes.Length - at);
            ulong group = 0;
            for (int i = 0; i < 7; i++)
            {
                group = (group << 8) + (i < length ? bytes[at + i] : 0ul);
            }
            for (int i = 0; i < Trytes(length); i++)
            {
                trytes.Add(Tryte(1 + (int)((group >> (42 - (14 * i))) & 16383)));
            }
        }
        trytes.Add(bytes.Length % 7 == 0 ? (short)0 : Tryte(EndMark + (bytes.Length % 7)));
        return [.. trytes];
    }

    /// <summary>The end must be the last tryte. Marks for repeated groups and other packings are refused: a few trytes could stand for millions of bytes.</summary>
    public static byte[] FromPacked(ReadOnlySpan<short> trytes)
    {
        List<byte> bytes = [];
        Span<int> pieces = stackalloc int[4];
        int count = 0;
        bool full = false;
        for (int i = 0; i < trytes.Length; i++)
        {
            int code = trytes[i] < 0 ? trytes[i] + T3.TryteMod : trytes[i];
            bool last = i == trytes.Length - 1;
            if (last && code == 0 && count == 0)
            {
                return [.. bytes];
            }
            if (last && code is > EndMark and < EndMark + 7 && count > 0 && Trytes(code - EndMark) == count)
            {
                pieces[count..].Clear();
                Take(pieces, 7, bytes);
                return Without(bytes, 7 - (code - EndMark));
            }
            if (last && code == EndMark + 6 && full)
            {
                return Without(bytes, 1);    // six bytes need as many trytes as seven
            }
            if (code is 0 or > EndMark)
            {
                throw new InvalidDataException($"Tryte {i} has no meaning in packed bytes.");
            }
            pieces[count++] = code - 1;
            full = false;
            if (count == 4)
            {
                Take(pieces, 7, bytes);
                count = 0;
                full = true;
            }
        }
        throw new InvalidDataException("The packed bytes have no end.");
    }

    private static int Trytes(int bytes)
    {
        return ((8 * bytes) + 13) / 14;
    }

    private static short Tryte(int code)
    {
        return (short)(code > T3.TryteMax ? code - T3.TryteMod : code);
    }

    /// <summary>The last group had fewer bytes. The places behind them must be 0.</summary>
    private static byte[] Without(List<byte> bytes, int unused)
    {
        if (bytes[^unused..].Exists(one => one != 0))
        {
            throw new InvalidDataException("There is something behind the end of the packed bytes.");
        }
        return [.. bytes[..^unused]];
    }

    private static void Take(ReadOnlySpan<int> pieces, int length, List<byte> bytes)
    {
        ulong group = 0;
        foreach (int piece in pieces)
        {
            group = (group << 14) + (ulong)piece;
        }
        for (int i = 0; i < length; i++)
        {
            bytes.Add((byte)(group >> (48 - (8 * i))));
        }
    }

    private static bool IsSpace(char c)
    {
        return c is ' ' or '\n' or '\r' or '\t';
    }

    private static string InLines(string all, int length)
    {
        StringBuilder text = new(all.Length + (all.Length / length) + 1);
        for (int at = 0; at < all.Length; at += length)
        {
            text.Append(all, at, Math.Min(length, all.Length - at)).Append('\n');
        }
        return text.ToString();
    }
}
