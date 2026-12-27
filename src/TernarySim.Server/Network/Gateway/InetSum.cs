namespace TernarySim.Server.Network.Gateway;

/// <summary>The check sum of IP, ICMP, UDP and TCP (RFC 1071). Over something that carries its right sum it comes out as 0.</summary>
internal static class InetSum
{
    public static ushort Of(ReadOnlySpan<byte> bytes)
    {
        return Of(bytes, 0);
    }

    /// <summary>For UDP and TCP, whose sum also covers the addresses, the protocol and the length.</summary>
    public static ushort Of(ReadOnlySpan<byte> bytes, uint source, uint destination, byte protocol)
    {
        return Of(bytes, (source >> 16) + (source & 0xFFFF) + (destination >> 16) + (destination & 0xFFFF) + protocol + (uint)bytes.Length);
    }

    private static ushort Of(ReadOnlySpan<byte> bytes, uint sum)
    {
        for (int i = 0; i < bytes.Length; i++)
        {
            sum += i % 2 == 0 ? (uint)bytes[i] << 8 : bytes[i];
        }
        while (sum > 0xFFFF)
        {
            sum = (sum >> 16) + (sum & 0xFFFF);
        }
        return (ushort)~sum;
    }
}
