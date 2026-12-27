using System.Runtime.CompilerServices;
using System.Text.Json;
using TernarySim.Core.Binary;
using TernarySim.Server.Network.Gateway;

namespace TernarySim.Server.Tests.Gateway;

/// <summary>tests/shared/inet-cases.json: the same datagrams that the machine is tested with.</summary>
public class SharedCases
{
    private static readonly JsonElement Cases = Load();

    [Fact]
    public void Good_datagrams_mean_what_the_file_says()
    {
        foreach (JsonElement one in Cases.GetProperty("good").EnumerateArray())
        {
            string name = Text(one, "name");
            Assert.True(IpPacket.Read(Hex(one, "hex"), out IpPacket? packet) == IpReading.Good, name);
            Assert.Equal((Address(one, "from"), Address(one, "to")), (packet!.Source, packet.Destination));
            Assert.Equal((Number(one, "ttl"), Number(one, "protocol")), (packet.TimeToLive, packet.Protocol));
            Assert.Equal(Text(one, "payload"), Codings.ToHex(packet.Content));
            if (one.TryGetProperty("icmp", out JsonElement icmp))
            {
                IcmpMessage message = IcmpMessage.Read(packet.Content)!;
                Assert.Equal((Number(icmp, "type"), Number(icmp, "code")), (message.Type, message.Code));
                if (icmp.TryGetProperty("sequence", out _))
                {
                    Assert.Equal(((uint)Number(icmp, "id") << 16) + (uint)Number(icmp, "sequence"), message.Rest);
                }
                if (icmp.TryGetProperty("data", out _))
                {
                    Assert.Equal(Text(icmp, "data"), Codings.ToHex(message.Data));
                }
                Assert.Equal(packet.Content, message.Write());
            }
            if (one.TryGetProperty("udp", out JsonElement udp))
            {
                UdpDatagram datagram = UdpDatagram.Read(packet.Content, packet.Source, packet.Destination)!;
                Assert.Equal((Number(udp, "fromPort"), Number(udp, "toPort"), Text(udp, "data")), (datagram.From, datagram.To, Codings.ToHex(datagram.Data)));
            }
            if (one.TryGetProperty("tcp", out JsonElement tcp))
            {
                TcpSegment segment = TcpSegment.Read(packet.Content, packet.Source, packet.Destination)!;
                Assert.Equal((Number(tcp, "fromPort"), Number(tcp, "toPort"), Number(tcp, "window")), (segment.From, segment.To, segment.Window));
                Assert.Equal((tcp.GetProperty("sequence").GetUInt32(), tcp.GetProperty("acknowledgement").GetUInt32()), (segment.Sequence, segment.Acknowledged));
                Assert.Equal(Text(tcp, "data"), Codings.ToHex(segment.Data));
                Assert.Equal(Number(tcp, "mss"), segment.SegmentSize ?? 0);
                Assert.Equal(Text(tcp, "flags"), Flags(segment.Flags));
            }
        }
    }

    [Fact]
    public void Damaged_datagrams_are_dropped()
    {
        foreach (JsonElement one in Cases.GetProperty("dropped").EnumerateArray())
        {
            IpReading reading = IpPacket.Read(Hex(one, "hex"), out IpPacket? packet);
            bool taken = reading == IpReading.Good && packet!.Protocol switch
            {
                IpPacket.Icmp => IcmpMessage.Read(packet.Content) is not null,
                IpPacket.Udp => UdpDatagram.Read(packet.Content, packet.Source, packet.Destination) is not null,
                IpPacket.Tcp => TcpSegment.Read(packet.Content, packet.Source, packet.Destination) is not null,
                _ => true,
            };
            Assert.False(taken, Text(one, "name"));
            Assert.Equal(Text(one, "why") == "fragment", reading == IpReading.Fragment);
        }
        foreach (JsonElement one in Cases.GetProperty("tooLong").EnumerateArray())
        {
            Assert.Equal(IpReading.TooLong, IpPacket.Read(Hex(one, "hex"), out _));
        }
    }

    [Fact]
    public void Sums_and_packing_are_the_same_on_both_sides()
    {
        foreach (JsonElement one in Cases.GetProperty("sums").EnumerateArray())
        {
            Assert.Equal(Number(one, "sum"), InetSum.Of(Hex(one, "hex")));
        }
        foreach (JsonElement one in Cases.GetProperty("packed").EnumerateArray())
        {
            short[] trytes = [.. one.GetProperty("trytes").EnumerateArray().Select((JsonElement t) => t.GetInt16())];
            Assert.Equal(trytes, GatewayFrame.Write(2, Hex(one, "hex"))[4..^1]);
        }
    }

    public static JsonElement Load([CallerFilePath] string here = "")
    {
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "shared", "inet-cases.json"))).RootElement;
    }

    private static string Flags(TcpFlags flags)
    {
        (TcpFlags Flag, string Name)[] names = [(TcpFlags.Syn, "SYN"), (TcpFlags.Fin, "FIN"), (TcpFlags.Reset, "RST"), (TcpFlags.Push, "PSH"), (TcpFlags.Ack, "ACK")];
        return string.Join(' ', names.Where(((TcpFlags Flag, string Name) one) => flags.HasFlag(one.Flag)).Select(((TcpFlags Flag, string Name) one) => one.Name));
    }

    private static string Text(JsonElement one, string name)
    {
        return one.GetProperty(name).GetString()!;
    }

    private static int Number(JsonElement one, string name)
    {
        return one.GetProperty(name).GetInt32();
    }

    private static byte[] Hex(JsonElement one, string name)
    {
        return Codings.FromHex(Text(one, name));
    }

    private static uint Address(JsonElement one, string name)
    {
        Assert.True(Ip4.TryParse(Text(one, name), out uint address));
        return address;
    }
}
