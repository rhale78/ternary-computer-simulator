using System.Buffers.Binary;

namespace TernarySim.Server.Network.Gateway;

[Flags]
internal enum TcpFlags
{
    None = 0,
    Fin = 1,
    Syn = 2,
    Reset = 4,
    Push = 8,
    Ack = 16,
}

/// <summary>One TCP segment (RFC 9293), without the IP header around it.</summary>
internal sealed record TcpSegment(int From, int To, uint Sequence, uint Acknowledged, TcpFlags Flags, int Window, byte[] Data)
{
    private const int HeaderLength = 20;
    private const byte EndOfOptions = 0;
    private const byte Filler = 1;
    private const byte SizeOption = 2;
    private const int SizeLength = 4;
    private const TcpFlags Known = TcpFlags.Fin | TcpFlags.Syn | TcpFlags.Reset | TcpFlags.Push | TcpFlags.Ack;

    /// <summary>The largest segment its sender takes, if it says so. Of all options only this one is used.</summary>
    public int? SegmentSize { get; init; }

    /// <summary>What it uses up of the sequence numbers: its data, and one each for its beginning and its end.</summary>
    public int Length => Data.Length + (Flags.HasFlag(TcpFlags.Syn) ? 1 : 0) + (Flags.HasFlag(TcpFlags.Fin) ? 1 : 0);

    /// <returns>Null when it is damaged.</returns>
    public static TcpSegment? Read(ReadOnlySpan<byte> bytes, uint source, uint destination)
    {
        if (bytes.Length < HeaderLength)
        {
            return null;
        }
        int header = (bytes[12] >> 4) * 4;
        if (header < HeaderLength || header > bytes.Length || InetSum.Of(bytes, source, destination, IpPacket.Tcp) != 0)
        {
            return null;
        }
        return new TcpSegment(
            BinaryPrimitives.ReadUInt16BigEndian(bytes),
            BinaryPrimitives.ReadUInt16BigEndian(bytes[2..]),
            BinaryPrimitives.ReadUInt32BigEndian(bytes[4..]),
            BinaryPrimitives.ReadUInt32BigEndian(bytes[8..]),
            (TcpFlags)bytes[13] & Known,
            BinaryPrimitives.ReadUInt16BigEndian(bytes[14..]),
            bytes[header..].ToArray())
        {
            SegmentSize = FindSize(bytes[HeaderLength..header]),
        };
    }

    public byte[] Write(uint source, uint destination)
    {
        int header = HeaderLength + (SegmentSize is null ? 0 : SizeLength);
        byte[] bytes = new byte[header + Data.Length];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, (ushort)From);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2), (ushort)To);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4), Sequence);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), Acknowledged);
        bytes[12] = (byte)(header / 4 << 4);
        bytes[13] = (byte)Flags;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(14), (ushort)Window);
        if (SegmentSize is int size)
        {
            bytes[HeaderLength] = SizeOption;
            bytes[HeaderLength + 1] = SizeLength;
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(HeaderLength + 2), (ushort)size);
        }
        Data.CopyTo(bytes, header);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(16), InetSum.Of(bytes, source, destination, IpPacket.Tcp));
        return bytes;
    }

    private static int? FindSize(ReadOnlySpan<byte> options)
    {
        int at = 0;
        while (at < options.Length && options[at] != EndOfOptions)
        {
            if (options[at] == Filler)
            {
                at++;
                continue;
            }
            if (at + 1 >= options.Length || options[at + 1] < 2 || at + options[at + 1] > options.Length)
            {
                return null;
            }
            if (options[at] == SizeOption && options[at + 1] == SizeLength)
            {
                return BinaryPrimitives.ReadUInt16BigEndian(options[(at + 2)..]);
            }
            at += options[at + 1];
        }
        return null;
    }
}
