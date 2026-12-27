using System.Text;
using TernarySim.Core;

namespace TernarySim.Storage;

/// <summary>Text on the machine: one Unicode code point per tryte, lines ended by a plain \n.</summary>
public static class TryteText
{
    private const char ByteOrderMark = '\uFEFF';

    /// <summary>CR LF becomes LF, a leading byte order mark is dropped, and code points above 9841 become '?'.</summary>
    public static short[] Encode(string text)
    {
        ReadOnlySpan<char> rest = text.AsSpan();
        if (rest.Length > 0 && rest[0] == ByteOrderMark)
        {
            rest = rest[1..];
        }
        short[] result = new short[rest.Length];
        int count = 0;
        for (int i = 0; i < rest.Length; i++)
        {
            char c = rest[i];
            if (c == '\r' && i + 1 < rest.Length && rest[i + 1] == '\n')
            {
                continue;
            }
            if (char.IsHighSurrogate(c) && i + 1 < rest.Length && char.IsLowSurrogate(rest[i + 1]))
            {
                i++;
            }
            result[count++] = c <= T3.TryteMax ? (short)c : (short)'?';
        }
        return count == result.Length ? result : result[..count];
    }

    public static string Decode(ReadOnlySpan<short> trytes)
    {
        StringBuilder text = new(trytes.Length);
        foreach (short value in trytes)
        {
            text.Append(value >= 0 ? (char)value : '?');
        }
        return text.ToString();
    }
}
