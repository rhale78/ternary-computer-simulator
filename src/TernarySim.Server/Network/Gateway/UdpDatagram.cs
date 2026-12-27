using System.Buffers.Binary;

namespace TernarySim.Server.Network.Gateway;

/// <summary>One UDP datagram (RFC 768), without the IP header around it.</summary>
internal sealed record UdpDatagram(int From, int To, byte[] Data)
{
    public const int HeaderLength = 8;
    public const int MaxData = IpPacket.MaxLength - IpPacket.HeaderLength - HeaderLength;

    /// <returns>Null when it is damaged.</returns>
    public static UdpDatagram? Read(ReadOnlySpan<byte> bytes, uint source, uint destination)
    {
        if (bytes.Length < HeaderLength)
        {
            return null;
        }
        int length = BinaryPrimitives.ReadUInt16BigEndian(bytes[4..]);
        if (length < HeaderLength || length > bytes.Length)
        {
            return null;
        }
        bool hasSum = BinaryPrimitives.ReadUInt16BigEndian(bytes[6..]) != 0;
        if (hasSum && InetSum.Of(bytes[..length], source, destination, IpPacket.Udp) != 0)
        {
            return null;
        }
        return new UdpDatagram(
            BinaryPrimitives.ReadUInt16BigEndian(bytes), BinaryPrimitives.ReadUInt16BigEndian(bytes[2..]), bytes[HeaderLength..length].ToArray());
    }

    public byte[] Write(uint source, uint destination)
    {
        byte[] bytes = new byte[HeaderLength + Data.Length];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, (ushort)From);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2), (ushort)To);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4), (ushort)bytes.Length);
        Data.CopyTo(bytes, HeaderLength);
        ushort sum = InetSum.Of(bytes, source, destination, IpPacket.Udp);
        // 0 would say that there is no sum. FFFF is the same number in this arithmetic.
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6), sum == 0 ? (ushort)0xFFFF : sum);
        return bytes;
    }
}
