using System.Text;
using TernarySim.Core;

namespace TernarySim.Toolchain.Formats;

/// <summary>
/// The .LIB layout of docs/spec/14-shared-libraries.md: a 36-tryte header, the shared part, the first values of the variables, then tables. Everything in
/// it counts from 0; the kernel adds where the two parts are.
/// </summary>
public sealed class LibraryFile
{
    public const int HeaderSize = 36;
    public const int FormatVersion = 1;
    public const int NameSize = 9;

    public const int DigestSize = 16;

    /// <summary>One record of a library in use, without its three lists.</summary>
    public const int UseSize = 22 + DigestSize;

    private const int ChecksumAt = 16;
    private const int BodySizeAt = 32;
    private const int ChecksumFactor = 31;

    public required string Name { get; init; }

    /// <summary>Three numbers, for example 1.0.0.</summary>
    public required string Version { get; init; }

    /// <summary>Code and constants. The first word is the base word.</summary>
    public required short[] Shared { get; init; }

    /// <summary>The first values of the variables.</summary>
    public required short[] Values { get; init; }

    /// <summary>Trytes of variables behind them that begin as 0.</summary>
    public int ZeroSize { get; init; }

    public int VariablesSize => Values.Length + ZeroSize;

    /// <summary>Words in the shared part that hold an address of the shared part.</summary>
    public int[] Relocations { get; init; } = [];

    /// <summary>Words among the first values that hold an address of the shared part.</summary>
    public int[] SharedAddresses { get; init; } = [];

    /// <summary>Words among the first values that hold the address of a variable.</summary>
    public int[] OwnAddresses { get; init; } = [];

    /// <summary>Libraries that this one needs. Places count through the shared part and then the first values.</summary>
    public IReadOnlyList<LibraryUse> Libraries { get; init; } = [];

    /// <summary>Tells two libraries apart that have the same name and version. It finds mix-ups and damage and is quick, so the kernel looks at it.</summary>
    public int Checksum => Sum(Lay());

    /// <summary>
    /// The first half of the SHA-256 of the file, two bytes for a tryte as on the host and on the network. A program keeps it for each of its libraries, and
    /// STORE looks at it before it takes a file from elsewhere: a checksum of 18 trits can be forged, this cannot.
    /// </summary>
    public byte[] Digest
    {
        get
        {
            short[] trytes = ToTrytes();
            byte[] bytes = new byte[2 * trytes.Length];
            for (int i = 0; i < trytes.Length; i++)
            {
                System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(2 * i), trytes[i]);
            }
            return System.Security.Cryptography.SHA256.HashData(bytes)[..DigestSize];
        }
    }

    public static LibraryFile From(string name, string version, ExecutableFile built)
    {
        int text = built.TextSize;
        return new LibraryFile
        {
            Name = name,
            Version = version,
            Shared = built.Image[..text],
            Values = built.Image[text..],
            ZeroSize = built.BssSize,
            Relocations = built.Relocations,
            SharedAddresses = [.. built.SharedAddresses.Select(place => place - text)],
            OwnAddresses = [.. built.OwnAddresses.Select(place => place - text)],
            Libraries = built.Libraries,
        };
    }

    public short[] ToTrytes()
    {
        short[] file = Lay();
        PutWord(file, ChecksumAt, Sum(file));
        return file;
    }

    /// <summary>Everything but the checksum, which is 0.</summary>
    private short[] Lay()
    {
        int size = HeaderSize + Shared.Length + Values.Length + (2 * (Relocations.Length + SharedAddresses.Length + OwnAddresses.Length)) + Libraries.Sum(SizeOf);
        short[] file = new short[size];
        file[0] = (short)'T';
        file[1] = (short)'L';
        PutWord(file, 2, FormatVersion);
        PutName(file, 4, Name, Version);
        int position = 18;
        foreach (int value in (ReadOnlySpan<int>)[Shared.Length, Values.Length, ZeroSize, Relocations.Length, SharedAddresses.Length, OwnAddresses.Length, Libraries.Count])
        {
            PutWord(file, position, value);
            position += 2;
        }
        PutWord(file, BodySizeAt, size - HeaderSize);
        Shared.CopyTo(file, HeaderSize);
        Values.CopyTo(file, HeaderSize + Shared.Length);
        position = HeaderSize + Shared.Length + Values.Length;
        PutWords(file, ref position, Relocations);
        PutWords(file, ref position, SharedAddresses);
        PutWords(file, ref position, OwnAddresses);
        PutUses(file, ref position, Libraries);
        return file;
    }

    /// <summary>Reads and checks a library. Anything behind it is ignored, so sector padding is harmless.</summary>
    /// <exception cref="InvalidDataException">The file is not a valid library.</exception>
    public static LibraryFile Parse(ReadOnlySpan<short> trytes)
    {
        if (trytes.Length < HeaderSize || trytes[0] != 'T' || trytes[1] != 'L')
        {
            throw new InvalidDataException("Not a library: the file does not start with the TL header.");
        }
        if (GetWord(trytes, 2) != FormatVersion)
        {
            throw new InvalidDataException($"Library format version {GetWord(trytes, 2)} is not supported; expected {FormatVersion}.");
        }
        (string name, string version) = GetName(trytes, 4);
        int[] sizes = new int[7];
        for (int i = 0; i < sizes.Length; i++)
        {
            sizes[i] = GetWord(trytes, 18 + (2 * i));
            if (sizes[i] < 0)
            {
                throw new InvalidDataException("Damaged library: the header holds a negative size.");
            }
        }
        int position = HeaderSize;
        short[] shared = Take(trytes, ref position, sizes[0]);
        short[] values = Take(trytes, ref position, sizes[1]);
        LibraryFile library = new()
        {
            Name = name,
            Version = version,
            Shared = shared,
            Values = values,
            ZeroSize = sizes[2],
            Relocations = GetWords(trytes, ref position, sizes[3], shared.Length),
            SharedAddresses = GetWords(trytes, ref position, sizes[4], values.Length),
            OwnAddresses = GetWords(trytes, ref position, sizes[5], values.Length),
            Libraries = GetUses(trytes, ref position, sizes[6], shared.Length + values.Length),
        };
        if (GetWord(trytes, BodySizeAt) != position - HeaderSize)
        {
            throw new InvalidDataException("Damaged library: the parts have another size than the header says.");
        }
        short[] file = trytes[..position].ToArray();
        int checksum = GetWord(file, ChecksumAt);
        PutWord(file, ChecksumAt, 0);
        if (Sum(file) != checksum)
        {
            throw new InvalidDataException("Damaged library: the checksum is wrong.");
        }
        return library;
    }

    private static int Sum(ReadOnlySpan<short> file)
    {
        int sum = 0;
        foreach (short tryte in file)
        {
            sum = T3.Wrap18(((long)sum * ChecksumFactor) + tryte);
        }
        return sum;
    }

    // ---- shared with programs ----

    /// <summary>What a program says about a library that it uses, as it stands in the file.</summary>
    public static short[] RecordOf(LibraryUse use)
    {
        short[] record = new short[SizeOf(use)];
        int position = 0;
        PutUses(record, ref position, [use]);
        return record;
    }

    internal static int SizeOf(LibraryUse use)
    {
        return UseSize + (2 * (use.Calls.Length + use.Addresses.Length + use.Variables.Length));
    }

    internal static void PutUses(short[] file, ref int position, IReadOnlyList<LibraryUse> uses)
    {
        foreach (LibraryUse use in uses)
        {
            PutName(file, position, use.Name, use.Version);
            position += 12;
            foreach (int value in (ReadOnlySpan<int>)[use.Checksum, use.VariablesSize, use.Calls.Length, use.Addresses.Length, use.Variables.Length])
            {
                PutWord(file, position, value);
                position += 2;
            }
            foreach (byte part in use.Digest)
            {
                file[position++] = part;
            }
            PutWords(file, ref position, use.Calls);
            PutWords(file, ref position, use.Addresses);
            PutWords(file, ref position, use.Variables);
        }
    }

    internal static LibraryUse[] GetUses(ReadOnlySpan<short> trytes, ref int position, int count, int imageSize)
    {
        List<LibraryUse> uses = [];
        for (int i = 0; i < count; i++)
        {
            if (position + UseSize > trytes.Length)
            {
                throw new InvalidDataException("Damaged file: the list of libraries is longer than the file.");
            }
            (string name, string version) = GetName(trytes, position);
            int at = position + 12;
            (int checksum, int variables, int calls, int addresses, int own) = (GetWord(trytes, at), GetWord(trytes, at + 2), GetWord(trytes, at + 4), GetWord(trytes, at + 6), GetWord(trytes, at + 8));
            if (variables < 0 || calls < 0 || addresses < 0 || own < 0)
            {
                throw new InvalidDataException($"Damaged file: the record of the library {name} holds a negative size.");
            }
            byte[] digest = new byte[DigestSize];
            for (int k = 0; k < digest.Length; k++)
            {
                short part = trytes[at + 10 + k];
                digest[k] = part is >= 0 and <= byte.MaxValue ? (byte)part : throw new InvalidDataException($"Damaged file: the digest of the library {name} has a part that is no byte.");
            }
            position += UseSize;
            uses.Add(new LibraryUse
            {
                Name = name,
                Version = version,
                Checksum = checksum,
                Digest = digest,
                VariablesSize = variables,
                Calls = GetWords(trytes, ref position, calls, imageSize),
                Addresses = GetWords(trytes, ref position, addresses, imageSize),
                Variables = GetWords(trytes, ref position, own, imageSize),
            });
        }
        return [.. uses];
    }

    private static void PutName(short[] file, int at, string name, string version)
    {
        string[] numbers = version.Split('.');
        if (name.Length is 0 or > NameSize || !name.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c)))
        {
            throw new InvalidDataException($"The name of a library is 1 to {NameSize} capital letters and digits, not '{name}'.");
        }
        if (numbers.Length != 3)
        {
            throw BadVersion(version);
        }
        for (int i = 0; i < name.Length; i++)
        {
            file[at + i] = (short)name[i];
        }
        for (int i = 0; i < numbers.Length; i++)
        {
            if (!int.TryParse(numbers[i], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number) || number > T3.TryteMax)
            {
                throw BadVersion(version);
            }
            file[at + NameSize + i] = (short)number;
        }
    }

    private static InvalidDataException BadVersion(string version)
    {
        return new InvalidDataException($"The version of a library is three numbers from 0 to {T3.TryteMax} with points between them, not '{version}'.");
    }

    private static (string Name, string Version) GetName(ReadOnlySpan<short> trytes, int at)
    {
        StringBuilder name = new();
        for (int i = 0; i < NameSize && trytes[at + i] != 0; i++)
        {
            int c = trytes[at + i];
            if (c is not ((>= 'A' and <= 'Z') or (>= '0' and <= '9')))
            {
                throw new InvalidDataException("Damaged file: the name of a library has other characters than capital letters and digits.");
            }
            name.Append((char)c);
        }
        ReadOnlySpan<short> version = trytes.Slice(at + NameSize, 3);
        if (name.Length == 0 || version[0] < 0 || version[1] < 0 || version[2] < 0)
        {
            throw new InvalidDataException("Damaged file: a library has no name, or a negative version.");
        }
        return (name.ToString(), $"{version[0]}.{version[1]}.{version[2]}");
    }

    private static short[] Take(ReadOnlySpan<short> trytes, ref int position, int count)
    {
        if (count > trytes.Length - position)
        {
            throw new InvalidDataException("Damaged library: the header promises more than the file has.");
        }
        short[] part = trytes.Slice(position, count).ToArray();
        position += count;
        return part;
    }

    /// <summary>Places of words in an image of this size.</summary>
    private static int[] GetWords(ReadOnlySpan<short> trytes, ref int position, int count, int imageSize)
    {
        if (count > (trytes.Length - position) / 2)
        {
            throw new InvalidDataException("Damaged file: a list of addresses is longer than the file.");
        }
        int[] words = new int[count];
        for (int i = 0; i < count; i++)
        {
            words[i] = GetWord(trytes, position);
            position += 2;
            if (words[i] < 0 || words[i] + 2 > imageSize)
            {
                throw new InvalidDataException($"Damaged file: an address is at {words[i]}, outside the image of {imageSize} trytes.");
            }
        }
        return words;
    }

    private static void PutWords(short[] file, ref int position, int[] words)
    {
        foreach (int word in words)
        {
            PutWord(file, position, word);
            position += 2;
        }
    }

    private static int GetWord(ReadOnlySpan<short> trytes, int index)
    {
        return T3.Join(trytes[index], trytes[index + 1]);
    }

    private static void PutWord(short[] trytes, int index, int value)
    {
        trytes[index] = (short)T3.Lo(value);
        trytes[index + 1] = (short)T3.Hi(value);
    }
}
