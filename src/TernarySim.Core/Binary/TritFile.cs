using System.Buffers.Binary;

namespace TernarySim.Core.Binary;

/// <summary>What the trytes of a .TRB file are. Only a hint for people and programs: a reader still checks the values it uses.</summary>
public enum TritFileKind
{
    Trytes,
    Text,
    Bytes,
    Program,
}

/// <summary>
/// Trits in bytes, five each, and the file type .TRB (docs/spec/12-binary.md). Any trytes survive it, and damage is noticed.
/// </summary>
public static class TritFile
{
    public const string Extension = ".TRB";

    public const int HeadLength = 16;

    /// <summary>So many trytes that their bytes can still be counted in a word of the machine.</summary>
    public const int MostTrytes = 107_616_802;

    private const int Largest = 242;

    private static ReadOnlySpan<byte> Magic => "TRB1"u8;

    /// <summary>Bytes for so many trytes, without the head.</summary>
    public static int BytesFor(int trytes)
    {
        if (trytes is < 0 or > MostTrytes)
        {
            throw new ArgumentOutOfRangeException(nameof(trytes), trytes, $"A .TRB file holds at most {MostTrytes} trytes.");
        }
        return (trytes / 5 * 9) + (((trytes % 5 * 9) + 4) / 5);
    }

    /// <summary>Trytes in a file of this length, as far as its length tells.</summary>
    public static long TrytesIn(long fileLength)
    {
        return fileLength <= HeadLength ? 0 : (fileLength - HeadLength) * 5 / 9;
    }

    public static bool IsFor(string name)
    {
        return name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The bytes alone, without a head.</summary>
    public static byte[] Pack(ReadOnlySpan<short> trytes)
    {
        byte[] bytes = new byte[BytesFor(trytes.Length)];
        PackInto(trytes, bytes);
        return bytes;
    }

    /// <exception cref="InvalidDataException">A byte is above 242, the length does not fit, or something stands behind the end.</exception>
    public static short[] Unpack(ReadOnlySpan<byte> bytes, int trytes)
    {
        if (trytes is < 0 or > MostTrytes || bytes.Length != BytesFor(trytes))
        {
            throw new InvalidDataException("The length does not fit the number of trytes.");
        }
        short[] result = new short[trytes];
        int place = 1;
        int value = 0;
        int count = 0;
        foreach (byte one in bytes)
        {
            if (one > Largest)
            {
                throw new InvalidDataException($"The byte {one} stands for no trits.");
            }
            int rest = one;
            for (int i = 0; i < 5; i++)
            {
                int trit = (rest % 3) - 1;
                rest /= 3;
                if (count == trytes)
                {
                    if (trit != 0)
                    {
                        throw new InvalidDataException("There are trits behind the end.");
                    }
                    continue;
                }
                value += trit * place;
                place *= 3;
                if (place == T3.TryteMod)
                {
                    result[count++] = (short)value;
                    place = 1;
                    value = 0;
                }
            }
        }
        return result;
    }

    /// <summary>A whole file; its kind is told by <see cref="KindOf"/>.</summary>
    public static byte[] Write(ReadOnlySpan<short> trytes)
    {
        return Write(trytes, KindOf(trytes));
    }

    public static byte[] Write(ReadOnlySpan<short> trytes, TritFileKind kind)
    {
        byte[] file = new byte[HeadLength + BytesFor(trytes.Length)];
        Span<byte> data = file.AsSpan(HeadLength);
        PackInto(trytes, data);
        Magic.CopyTo(file);
        file[4] = (byte)kind;
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(8), trytes.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(12), Sums.Crc32(data));
        return file;
    }

    /// <summary>Reads a file. The memory it needs follows from the length of <paramref name="file"/> and not from what its head says.</summary>
    /// <exception cref="InvalidDataException">It is damaged, or something else.</exception>
    public static short[] Read(ReadOnlySpan<byte> file, out TritFileKind kind)
    {
        kind = TritFileKind.Trytes;
        if (!IsHead(file))
        {
            throw new InvalidDataException("This is no .TRB file.");
        }
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(file[8..]);
        ReadOnlySpan<byte> data = file[HeadLength..];
        if (count > MostTrytes || data.Length != BytesFor((int)count))
        {
            throw new InvalidDataException("The .TRB file is damaged: its length does not fit its head.");
        }
        if (Sums.Crc32(data) != BinaryPrimitives.ReadUInt32LittleEndian(file[12..]))
        {
            throw new InvalidDataException("The .TRB file is damaged: its check sum is wrong.");
        }
        short[] trytes = Unpack(data, (int)count);
        kind = (TritFileKind)file[4];
        return trytes;
    }

    /// <summary>Does it begin like a .TRB file?</summary>
    public static bool IsHead(ReadOnlySpan<byte> file)
    {
        return file.Length >= HeadLength && file.StartsWith(Magic) && file[4] <= (byte)TritFileKind.Program && file[5..8].IndexOfAnyExcept((byte)0) < 0;
    }

    /// <summary>What the content looks like. The same rule is in os/lib/binfile.c, so that both write the same file.</summary>
    public static TritFileKind KindOf(ReadOnlySpan<short> trytes)
    {
        if (trytes.Length >= 27 && trytes[0] == 'T' && trytes[1] == 'X' && trytes[2] == 1 && trytes[3] == 0)
        {
            return TritFileKind.Program;
        }
        bool text = true;
        bool bytes = true;
        foreach (short value in trytes)
        {
            text &= IsCharacter(value);
            bytes &= value is >= 0 and <= 255;
        }
        return text ? TritFileKind.Text : bytes ? TritFileKind.Bytes : TritFileKind.Trytes;
    }

    /// <summary>True for what stands in texts: tabulator, ends of lines and pages, and everything from the blank on except control characters.</summary>
    public static bool IsCharacter(int value)
    {
        return value is (>= 32 and < 127) or >= 160 or '\n' or '\r' or '\t' or '\f';
    }

    private static void PackInto(ReadOnlySpan<short> trytes, Span<byte> bytes)
    {
        int at = 0;
        int place = 1;
        int value = 0;
        foreach (short tryte in trytes)
        {
            // Counted from the lowest value a tryte has, every digit is a trit plus 1.
            int rest = tryte + T3.TryteMax;
            for (int i = 0; i < T3.TryteTrits; i++)
            {
                value += rest % 3 * place;
                rest /= 3;
                place *= 3;
                if (place == 243)
                {
                    bytes[at++] = (byte)value;
                    place = 1;
                    value = 0;
                }
            }
        }
        if (place > 1)
        {
            for (; place < 243; place *= 3)
            {
                value += place;
            }
            bytes[at] = (byte)value;
        }
    }
}
