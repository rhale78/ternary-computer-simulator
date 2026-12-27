using System.Buffers.Binary;
using System.Text;

namespace TernarySim.Server.Network.Gateway;

/// <summary>A question of the machine for a name (RFC 1035), and the answers to it.</summary>
internal sealed class DnsMessage
{
    private const int HeaderLength = 12;
    private const int MaxLabel = 63;
    private const int MaxName = 255;
    private const int AddressRecord = 1;
    private const int Internet = 1;

    /// <summary>Seconds the machine may keep an answer. The policy remembers the address longer.</summary>
    private const uint Keep = 300;
    private const int NotFoundCode = 3;
    private const int FailedCode = 2;
    private const int RefusedCode = 5;

    private readonly byte[] _question;
    private readonly ushort _number;
    private readonly bool _recursion;

    private DnsMessage(ushort number, bool recursion, byte[] question, string? name, bool isForAddress)
    {
        _number = number;
        _recursion = recursion;
        _question = question;
        Name = name;
        IsForAddress = isForAddress;
    }

    /// <summary>The name with points between its parts, or null when it has characters that no host name has.</summary>
    public string? Name { get; }

    /// <summary>It asks for an IPv4 address and nothing else.</summary>
    public bool IsForAddress { get; }

    /// <returns>Null for everything that is not exactly one complete question.</returns>
    public static DnsMessage? Read(ReadOnlySpan<byte> bytes)
    {
        // An answer, another operation than a plain question, or a message that was cut.
        if (bytes.Length < HeaderLength || (bytes[2] & 0b1111_1010) != 0 || BinaryPrimitives.ReadUInt16BigEndian(bytes[4..]) != 1)
        {
            return null;
        }
        StringBuilder name = new StringBuilder();
        bool isPlain = true;
        int at = HeaderLength;
        while (true)
        {
            if (at >= bytes.Length || bytes[at] > MaxLabel || at + 1 + bytes[at] > bytes.Length || at - HeaderLength > MaxName)
            {
                return null;
            }
            int length = bytes[at++];
            if (length == 0)
            {
                break;
            }
            name.Append(name.Length > 0 ? "." : string.Empty);
            foreach (byte letter in bytes.Slice(at, length))
            {
                // A point inside a part would make another name of it.
                isPlain &= char.IsAsciiLetterOrDigit((char)letter) || letter is (byte)'-' or (byte)'_';
                name.Append((char)letter);
            }
            at += length;
        }
        if (at + 4 > bytes.Length)
        {
            return null;
        }
        bool isForAddress = BinaryPrimitives.ReadUInt16BigEndian(bytes[at..]) == AddressRecord && BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 2)..]) == Internet;
        return new DnsMessage(BinaryPrimitives.ReadUInt16BigEndian(bytes), (bytes[2] & 1) != 0, bytes[HeaderLength..(at + 4)].ToArray(), isPlain ? name.ToString() : null, isForAddress);
    }

    public byte[] Answer(IReadOnlyList<uint> addresses)
    {
        return Write(0, addresses);
    }

    public byte[] Refuse()
    {
        return Write(RefusedCode, []);
    }

    /// <summary>There is no such name.</summary>
    public byte[] NotFound()
    {
        return Write(NotFoundCode, []);
    }

    /// <summary>The name server of the host did not answer.</summary>
    public byte[] Fail()
    {
        return Write(FailedCode, []);
    }

    private byte[] Write(int code, IReadOnlyList<uint> addresses)
    {
        const int RecordLength = 16;
        byte[] bytes = new byte[HeaderLength + _question.Length + (RecordLength * addresses.Count)];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, _number);
        bytes[2] = (byte)(0x80 | (_recursion ? 1 : 0));
        bytes[3] = (byte)(0x80 | code);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6), (ushort)addresses.Count);
        _question.CopyTo(bytes, HeaderLength);
        int at = HeaderLength + _question.Length;
        foreach (uint address in addresses)
        {
            Span<byte> record = bytes.AsSpan(at, RecordLength);
            BinaryPrimitives.WriteUInt16BigEndian(record, 0xC000 + HeaderLength);    // the name stands in the question
            BinaryPrimitives.WriteUInt16BigEndian(record[2..], AddressRecord);
            BinaryPrimitives.WriteUInt16BigEndian(record[4..], Internet);
            BinaryPrimitives.WriteUInt32BigEndian(record[6..], Keep);
            BinaryPrimitives.WriteUInt16BigEndian(record[10..], 4);
            BinaryPrimitives.WriteUInt32BigEndian(record[12..], address);
            at += RecordLength;
        }
        return bytes;
    }
}
