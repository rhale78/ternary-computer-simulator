using TernarySim.Core.Binary;
using TernarySim.Machine;
using TernarySim.Server.Network.Gateway;

namespace TernarySim.Server.Tests.Gateway;

/// <summary>Datagrams byte by byte. The known ones are from the RFCs or worked out by hand; damaged ones must be dropped, whatever is wrong with them.</summary>
public class PacketTests
{
    private const uint Machine = 0x0A120001;    // 10.18.0.1
    private const uint Far = 0x5DB8D822;        // 93.184.216.34

    /// <summary>The header that is worked out in many textbooks: its sum is B861.</summary>
    private const string KnownHeader = "45000073000040004011b861c0a80001c0a800c7";

    [Fact]
    public void The_sum_of_the_RFC_and_of_a_known_header()
    {
        // RFC 1071, 3: the words 0001 f203 f4f5 f6f7 have the sum ddf2, so the check sum is its complement.
        Assert.Equal(0x220D, InetSum.Of(Codings.FromHex("0001f203f4f5f6f7")));
        Assert.Equal(0, InetSum.Of(Codings.FromHex(KnownHeader)));
        Assert.Equal(0xFFFF - 0x0100, InetSum.Of([1]));    // an odd byte counts as the upper half of a word
    }

    [Theory]
    [InlineData("0.0.0.0", 0u)]
    [InlineData("10.18.0.254", 0x0A1200FEu)]
    [InlineData("255.255.255.255", 0xFFFFFFFFu)]
    public void Addresses_have_one_way_to_be_written(string text, uint address)
    {
        Assert.True(Ip4.TryParse(text, out uint read));
        Assert.Equal(address, read);
        Assert.Equal(text, Ip4.Text(address));
        Assert.Equal(address, Ip4.From(Ip4.ToHost(address)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1.2.3")]
    [InlineData("1.2.3.4.5")]
    [InlineData("1.2.3.256")]
    [InlineData("1.2.3.04")]
    [InlineData("1.2.3.0x4")]
    [InlineData("0177.0.0.1")]
    [InlineData("127.1")]
    [InlineData("2130706433")]
    [InlineData("0x7f000001")]
    [InlineData("1.2.3.4 ")]
    [InlineData(" 1.2.3.4")]
    [InlineData("1.2.3.+4")]
    [InlineData("1..2.3")]
    [InlineData("1.2.3.4.")]
    [InlineData("::ffff:1.2.3.4")]
    [InlineData("1.2.3.\u0664")]
    [InlineData("1.2.3.99999999999999999999")]
    public void Every_other_way_to_write_an_address_is_refused(string text)
    {
        Assert.False(Ip4.TryParse(text, out _));
    }

    [Fact]
    public void A_datagram_is_read_and_written()
    {
        byte[] bytes = new IpPacket(IpPacket.Udp, Machine, Far, 64, [1, 2, 3]).Write(7);
        Assert.Equal("45000017000740004011fae10a1200015db8d822010203", Codings.ToHex(bytes));
        // Whatever stands behind the total length is ignored.
        Assert.Equal(IpReading.Good, IpPacket.Read([.. bytes, 9, 9, 9], out IpPacket? packet));
        Assert.Equal((IpPacket.Udp, Machine, Far, (byte)64), (packet!.Protocol, packet.Source, packet.Destination, packet.TimeToLive));
        Assert.Equal(new byte[] { 1, 2, 3 }, packet.Content);
        Assert.Equal(bytes, packet.Raw);
    }

    [Fact]
    public void Options_in_the_header_are_skipped()
    {
        byte[] bytes = WithHeader(Codings.FromHex("4600001900000000400100000a1200015db8d82201010100aa"));
        Assert.Equal(IpReading.Good, IpPacket.Read(bytes, out IpPacket? packet));
        Assert.Equal(new byte[] { 0xAA }, packet!.Content);
    }

    [Fact]
    public void Every_changed_byte_of_the_header_is_noticed()
    {
        byte[] good = new IpPacket(IpPacket.Udp, Machine, Far, 64, new byte[20]).Write(7);
        for (int i = 0; i < 20; i++)
        {
            for (int bit = 0; bit < 8; bit++)
            {
                byte[] bad = [.. good];
                bad[i] ^= (byte)(1 << bit);
                Assert.NotEqual(IpReading.Good, IpPacket.Read(bad, out _));
            }
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("45")]
    [InlineData("4500001400000000400100000a1200015db8d8")]        // 19 bytes
    [InlineData("6500001400000000400100000a1200015db8d822")]      // version 6
    [InlineData("4400001400000000400100000a1200015db8d822")]      // a header of 16 bytes
    [InlineData("4600001400000000400100000a1200015db8d822")]      // a header longer than the datagram
    [InlineData("4f00001800000000400100000a1200015db8d82200000000")]
    [InlineData("4500001300000000400100000a1200015db8d822")]      // total length below the header
    [InlineData("4500001500000000400100000a1200015db8d822")]      // total length beyond what arrived
    [InlineData("4500ffff00000000400100000a1200015db8d822")]
    public void Wrong_lengths_are_dropped_even_with_a_right_sum(string hex)
    {
        byte[] bytes = Codings.FromHex(hex);
        Assert.Equal(IpReading.Damaged, IpPacket.Read(bytes.Length >= 20 ? WithHeader(bytes) : bytes, out IpPacket? packet));
        Assert.Null(packet);
    }

    [Theory]
    [InlineData("2000")]    // more follow
    [InlineData("0001")]    // begins at byte 8
    [InlineData("3fff")]
    public void Fragments_are_not_put_together(string flags)
    {
        byte[] bytes = WithHeader(Codings.FromHex($"450000180000{flags}401100000a1200015db8d82200000000"));
        Assert.Equal(IpReading.Fragment, IpPacket.Read(bytes, out _));
    }

    [Fact]
    public void What_is_longer_than_576_bytes_is_told_apart()
    {
        Assert.Equal(IpReading.Good, IpPacket.Read(new IpPacket(IpPacket.Udp, Machine, Far, 64, new byte[556]).Write(0), out _));
        Assert.Equal(IpReading.TooLong, IpPacket.Read(new IpPacket(IpPacket.Udp, Machine, Far, 64, new byte[557]).Write(0), out IpPacket? packet));
        Assert.Equal(Machine, packet!.Source);
    }

    [Fact]
    public void An_echo_is_read_and_answered()
    {
        byte[] bytes = Codings.FromHex("0800000000010009616263");
        IcmpMessage echo = new IcmpMessage(IcmpMessage.EchoRequest, 0, 0x00010009, "abc"u8.ToArray());
        Assert.Equal("08003393000100096162" + "63", Codings.ToHex(echo.Write()));
        IcmpMessage read = IcmpMessage.Read(echo.Write())!;
        Assert.Equal((IcmpMessage.EchoRequest, (byte)0, 0x00010009u, "abc"), (read.Type, read.Code, read.Rest, System.Text.Encoding.ASCII.GetString(read.Data)));
        Assert.Null(IcmpMessage.Read(bytes));
        Assert.Null(IcmpMessage.Read(echo.Write()[..7]));
    }

    [Fact]
    public void An_ICMP_error_quotes_the_header_and_eight_bytes()
    {
        IpPacket.Read(new IpPacket(IpPacket.Udp, Machine, Far, 1, [1, 2, 3, 4, 5, 6, 7, 8, 9]).Write(5), out IpPacket? cause);
        IcmpMessage error = IcmpMessage.About(cause!, IcmpMessage.Unreachable, IcmpMessage.Prohibited);
        Assert.Equal((IcmpMessage.Unreachable, (byte)13, 0u), (error.Type, error.Code, error.Rest));
        Assert.Equal(cause!.Raw[..28], error.Data);
        Assert.Equal(576u, IcmpMessage.About(cause, IcmpMessage.Unreachable, IcmpMessage.TooLong).Rest);
    }

    [Fact]
    public void UDP_with_its_sum()
    {
        UdpDatagram sent = new UdpDatagram(1025, 53, "hi!"u8.ToArray());
        byte[] bytes = sent.Write(Machine, Far);
        UdpDatagram read = UdpDatagram.Read(bytes, Machine, Far)!;
        Assert.Equal((1025, 53, "hi!"), (read.From, read.To, System.Text.Encoding.ASCII.GetString(read.Data)));
        // Somebody else's address does not fit the sum.
        Assert.Null(UdpDatagram.Read(bytes, Machine + 1, Far));
        for (int i = 0; i < bytes.Length; i++)
        {
            byte[] bad = [.. bytes];
            bad[i] ^= 4;
            Assert.Null(UdpDatagram.Read(bad, Machine, Far));
        }
        // 0 means that there is no sum.
        byte[] none = [.. bytes];
        none[6] = none[7] = 0;
        Assert.NotNull(UdpDatagram.Read(none, Machine, Far));
        // Bytes behind the length do not belong to it; a length that is too large or too small is no datagram.
        Assert.Equal(3, UdpDatagram.Read([.. bytes, 7], Machine, Far)!.Data.Length);
        foreach (byte length in (byte[])[0, 7, 12, 255])
        {
            byte[] bad = [.. none];
            bad[5] = length;
            Assert.Null(UdpDatagram.Read(bad, Machine, Far));
        }
        Assert.Null(UdpDatagram.Read(bytes[..7], Machine, Far));
    }

    /// <summary>A sum that comes out as 0 is sent as FFFF, because 0 says that there is none.</summary>
    [Fact]
    public void UDP_never_says_by_accident_that_there_is_no_sum()
    {
        for (int i = 0; i < 65536; i++)
        {
            byte[] bytes = new UdpDatagram(1, 2, [(byte)(i >> 8), (byte)i]).Write(Machine, Far);
            if (bytes[6] == 0xFF && bytes[7] == 0xFF)
            {
                Assert.NotNull(UdpDatagram.Read(bytes, Machine, Far));
                return;
            }
            Assert.False(bytes[6] == 0 && bytes[7] == 0);
        }
        Assert.Fail("No such sum came up.");
    }

    [Fact]
    public void TCP_with_its_flags_and_options()
    {
        TcpSegment sent = new TcpSegment(1025, 80, 0xFFFFFFFE, 0x01020304, TcpFlags.Syn | TcpFlags.Ack, 65535, []) { SegmentSize = 536 };
        byte[] bytes = sent.Write(Machine, Far);
        Assert.Equal(24, bytes.Length);
        Assert.Equal("02040218", Codings.ToHex(bytes[20..]));
        TcpSegment read = TcpSegment.Read(bytes, Machine, Far)!;
        Assert.Equal((1025, 80, 0xFFFFFFFEu, 0x01020304u), (read.From, read.To, read.Sequence, read.Acknowledged));
        Assert.Equal((TcpFlags.Syn | TcpFlags.Ack, 65535, 536), (read.Flags, read.Window, read.SegmentSize));
        TcpSegment data = new TcpSegment(1025, 80, 5, 6, TcpFlags.Ack | TcpFlags.Push, 1000, [1, 2, 3]);
        byte[] written = data.Write(Machine, Far);
        Assert.Equal(new byte[] { 1, 2, 3 }, TcpSegment.Read(written, Machine, Far)!.Data);
        Assert.Null(TcpSegment.Read(written, Machine, Far)!.SegmentSize);
        for (int i = 0; i < written.Length; i++)
        {
            byte[] bad = [.. written];
            bad[i] ^= 16;
            Assert.Null(TcpSegment.Read(bad, Machine, Far));
        }
        Assert.Null(TcpSegment.Read(written[..19], Machine, Far));
    }

    [Theory]
    [InlineData("01010204021800", 0, true, 536)]    // two fillers before it
    [InlineData("0101080a0000000100000002020405b4", 0, true, 1460)]    // after another option
    [InlineData("00020402180000", 0, true, null)]    // behind the end of the options
    [InlineData("0200000000", 0, true, null)]    // an option of length 0 would never end
    [InlineData("0201000000", 0, true, null)]
    [InlineData("02050218aa", 0, true, null)]
    [InlineData("01010102", 0, true, null)]    // cut off in the middle
    [InlineData("010102040218", 0, true, 536)]
    [InlineData("", 4, false, null)]    // the header is shorter than a header can be
    [InlineData("", 6, false, null)]    // and longer than what arrived
    public void TCP_options_cannot_lead_astray(string options, int words, bool good, int? size)
    {
        byte[] all = Codings.FromHex(options);
        byte[] padded = [.. all, .. new byte[(4 - (all.Length % 4)) % 4]];
        byte[] bytes = [.. new TcpSegment(1, 2, 3, 4, TcpFlags.Syn, 100, []).Write(Machine, Far), .. padded];
        bytes[12] = (byte)((words == 0 ? 5 + (padded.Length / 4) : words) << 4);
        bytes[16] = bytes[17] = 0;
        ushort sum = InetSum.Of(bytes, Machine, Far, IpPacket.Tcp);
        bytes[16] = (byte)(sum >> 8);
        bytes[17] = (byte)sum;
        TcpSegment? read = TcpSegment.Read(bytes, Machine, Far);
        Assert.Equal(good, read is not null);
        Assert.Equal(size, read?.SegmentSize);
    }

    [Fact]
    public void A_datagram_travels_in_a_frame()
    {
        byte[] datagram = new IpPacket(IpPacket.Udp, Ip4.Gateway, Machine, 64, new byte[556]).Write(1);
        short[] frame = GatewayFrame.Write(3, datagram);
        Assert.Equal(new short[] { 3, 14, 4, 4 }, frame[..4]);
        Assert.Equal(Codings.ToPacked(datagram), frame[4..^1]);
        Assert.Equal(NetworkPort.CheckOf(frame.AsSpan(..^1)), frame[^1]);
        Assert.True(frame.Length <= NetworkCable.MaxTrytes);
        Assert.Null(GatewayFrame.Read(frame));    // that one is for station 3
        short[] back = Frame(14, 3, 4, 4, Codings.ToPacked(datagram));
        Assert.Equal(datagram, GatewayFrame.Read(back)!.Value.Datagram);
        Assert.Equal(3, GatewayFrame.Read(back)!.Value.Station);
    }

    [Fact]
    public void Frames_that_are_something_else_are_dropped()
    {
        short[] data = Codings.ToPacked([1, 2, 3]);
        Assert.NotNull(GatewayFrame.Read(Frame(14, 3, 4, 4, data)));
        Assert.Null(GatewayFrame.Read(Frame(14, 3, 4, 5, data)));
        Assert.Null(GatewayFrame.Read(Frame(14, 3, 1, 4, data)));
        Assert.Null(GatewayFrame.Read(Frame(14, 14, 4, 4, data)));
        Assert.Null(GatewayFrame.Read(Frame(14, 0, 4, 4, data)));
        Assert.Null(GatewayFrame.Read(Frame(14, -3, 4, 4, data)));
        Assert.Null(GatewayFrame.Read(Frame(0, 3, 4, 4, data)));
        Assert.Null(GatewayFrame.Read(Frame(14, 3, 4, 4, data[..^1])));    // without its end
        Assert.Null(GatewayFrame.Read(Frame(14, 3, 4, 4, [])));
        Assert.Null(GatewayFrame.Read([]));
        Assert.Null(GatewayFrame.Read([14, 3, 4]));
        short[] wrong = Frame(14, 3, 4, 4, data);
        wrong[^1] ^= 1;
        Assert.Null(GatewayFrame.Read(wrong));
    }

    /// <summary>Nothing that arrives may throw.</summary>
    [Fact]
    public void Random_bytes_do_no_harm()
    {
        Random random = new Random(20261225);
        for (int i = 0; i < 20000; i++)
        {
            byte[] bytes = new byte[random.Next(0, 80)];
            random.NextBytes(bytes);
            if (bytes.Length >= 20 && i % 2 == 0)
            {
                bytes[0] = 0x45;
                bytes[2] = 0;
                bytes[3] = (byte)bytes.Length;
                WithHeader(bytes);
            }
            if (IpPacket.Read(bytes, out IpPacket? packet) == IpReading.Good)
            {
                IcmpMessage.About(packet!, IcmpMessage.TimeExceeded, 0).Write();
            }
            IcmpMessage.Read(bytes);
            UdpDatagram.Read(bytes, 1, 2);
            TcpSegment.Read(bytes, 1, 2);
        }
    }

    private static short[] Frame(short to, short from, short toPort, short fromPort, short[] data)
    {
        short[] frame = [to, from, toPort, fromPort, .. data];
        return [.. frame, NetworkPort.CheckOf(frame)];
    }

    /// <summary>Puts the right sum into the header.</summary>
    private static byte[] WithHeader(byte[] bytes)
    {
        bytes[10] = bytes[11] = 0;
        ushort sum = InetSum.Of(bytes.AsSpan(0, Math.Min(bytes.Length, Math.Max((bytes[0] & 15) * 4, 20))));
        bytes[10] = (byte)(sum >> 8);
        bytes[11] = (byte)sum;
        return bytes;
    }
}
