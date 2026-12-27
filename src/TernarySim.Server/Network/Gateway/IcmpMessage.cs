using System.Buffers.Binary;

namespace TernarySim.Server.Network.Gateway;

/// <summary>One ICMP message (RFC 792).</summary>
/// <param name="Rest">The second word of the header: number and sequence of an echo, the longest length with "too long", otherwise 0.</param>
internal sealed record IcmpMessage(byte Type, byte Code, uint Rest, byte[] Data)
{
    public const byte EchoReply = 0;
    public const byte Unreachable = 3;
    public const byte EchoRequest = 8;
    public const byte TimeExceeded = 11;

    /// <summary>Codes of <see cref="Unreachable"/>.</summary>
    public const byte NoNetwork = 0;
    public const byte NoHost = 1;
    public const byte NoProtocol = 2;
    public const byte NoPort = 3;
    public const byte TooLong = 4;
    public const byte Prohibited = 13;

    private const int HeaderLength = 8;

    /// <returns>Null when it is damaged.</returns>
    public static IcmpMessage? Read(ReadOnlySpan<byte> bytes)
    {
        return bytes.Length < HeaderLength || InetSum.Of(bytes) != 0
            ? null
            : new IcmpMessage(bytes[0], bytes[1], BinaryPrimitives.ReadUInt32BigEndian(bytes[4..]), bytes[HeaderLength..].ToArray());
    }

    /// <summary>An error about a datagram that arrived. It quotes the header and the first 8 bytes behind it, so that the sender knows which one is meant.</summary>
    public static IcmpMessage About(IpPacket cause, byte type, byte code)
    {
        int quoted = Math.Min(cause.Raw.Length - cause.Content.Length + 8, cause.Raw.Length);
        uint rest = type == Unreachable && code == TooLong ? (uint)IpPacket.MaxLength : 0;
        return new IcmpMessage(type, code, rest, cause.Raw[..quoted]);
    }

    public byte[] Write()
    {
        byte[] bytes = new byte[HeaderLength + Data.Length];
        bytes[0] = Type;
        bytes[1] = Code;
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4), Rest);
        Data.CopyTo(bytes, HeaderLength);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2), InetSum.Of(bytes));
        return bytes;
    }
}
