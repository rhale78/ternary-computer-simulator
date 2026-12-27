using System.Buffers.Binary;

namespace TernarySim.Server.Network.Gateway;

internal enum IpReading
{
    Good,

    /// <summary>To be dropped without an answer.</summary>
    Damaged,

    /// <summary>A part of a datagram. Nobody puts them together here.</summary>
    Fragment,

    /// <summary>In order, but longer than <see cref="IpPacket.MaxLength"/>.</summary>
    TooLong,
}

/// <summary>One IPv4 datagram (RFC 791).</summary>
internal sealed record IpPacket(byte Protocol, uint Source, uint Destination, byte TimeToLive, byte[] Content)
{
    public const byte Icmp = 1;
    public const byte Tcp = 6;
    public const byte Udp = 17;

    /// <summary>The longest datagram in the simulated network, header included.</summary>
    public const int MaxLength = 576;
    public const int HeaderLength = 20;

    private const int DontFragment = 0x4000;
    private const int FragmentBits = 0x3FFF;

    /// <summary>The datagram as it arrived, without anything behind its end. Empty for one that was made here.</summary>
    public byte[] Raw { get; private init; } = [];

    public static IpReading Read(ReadOnlySpan<byte> bytes, out IpPacket? packet)
    {
        packet = null;
        if (bytes.Length < HeaderLength || bytes[0] >> 4 != 4)
        {
            return IpReading.Damaged;
        }
        int header = (bytes[0] & 15) * 4;
        int length = BinaryPrimitives.ReadUInt16BigEndian(bytes[2..]);
        if (header < HeaderLength || length < header || length > bytes.Length || InetSum.Of(bytes[..header]) != 0)
        {
            return IpReading.Damaged;
        }
        packet = new IpPacket(
            bytes[9], BinaryPrimitives.ReadUInt32BigEndian(bytes[12..]), BinaryPrimitives.ReadUInt32BigEndian(bytes[16..]), bytes[8], bytes[header..length].ToArray())
        {
            Raw = bytes[..length].ToArray(),
        };
        if ((BinaryPrimitives.ReadUInt16BigEndian(bytes[6..]) & FragmentBits) != 0)
        {
            return IpReading.Fragment;
        }
        return length > MaxLength ? IpReading.TooLong : IpReading.Good;
    }

    public byte[] Write(ushort number)
    {
        byte[] bytes = new byte[HeaderLength + Content.Length];
        bytes[0] = 0x45;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2), (ushort)bytes.Length);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4), number);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6), DontFragment);
        bytes[8] = TimeToLive;
        bytes[9] = Protocol;
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(12), Source);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(16), Destination);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(10), InetSum.Of(bytes.AsSpan(0, HeaderLength)));
        Content.CopyTo(bytes, HeaderLength);
        return bytes;
    }
}
