using TernarySim.Core.Binary;
using TernarySim.Machine;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>A datagram as the tests see it: read and written by code of their own, from the RFCs.</summary>
internal sealed record Datagram(string From, string To, int Protocol, byte[] Body, int Ttl = 64)
{
    public int Get(int at) => (Body[at] * 256) + Body[at + 1];

    public uint Get4(int at) => ((uint)Get(at) << 16) + (uint)Get(at + 2);

    public byte[] ToBytes()
    {
        byte[] head = [0x45, 0, (byte)((20 + Body.Length) >> 8), (byte)(20 + Body.Length), 0, 9, 0x40, 0, (byte)Ttl, (byte)Protocol, 0, 0, .. Address(From), .. Address(To)];
        Put(head, 10, Sum(head));
        return [.. head, .. Body];
    }

    /// <summary>Everything about it has to be right, or the machine has sent something wrong.</summary>
    public static Datagram Parse(byte[] bytes)
    {
        Assert.True(bytes.Length is >= 20 and <= 576, $"{bytes.Length} bytes");
        Assert.Equal(0x45, bytes[0]);
        Assert.Equal(bytes.Length, (bytes[2] * 256) + bytes[3]);
        Assert.Equal(0, Sum(bytes[..20]));
        Datagram result = new(string.Join('.', bytes[12..16]), string.Join('.', bytes[16..20]), bytes[9], bytes[20..], bytes[8]);
        byte[] summed = result.Protocol == 1 ? result.Body : [.. result.Pseudo(), .. result.Body];
        Assert.Equal(0, Sum(summed));
        return result;
    }

    public static Datagram Icmp(string from, string to, int type, int code, int id, int sequence, byte[] data, int ttl = 64)
    {
        byte[] body = [(byte)type, (byte)code, 0, 0, (byte)(id >> 8), (byte)id, (byte)(sequence >> 8), (byte)sequence, .. data];
        Put(body, 2, Sum(body));
        return new Datagram(from, to, 1, body, ttl);
    }

    public static Datagram Udp(string from, string to, int fromPort, int toPort, byte[] data)
    {
        byte[] body = [(byte)(fromPort >> 8), (byte)fromPort, (byte)(toPort >> 8), (byte)toPort, (byte)((8 + data.Length) >> 8), (byte)(8 + data.Length), 0, 0, .. data];
        return new Datagram(from, to, 17, body).Sealed(6);
    }

    public static Datagram Tcp(string from, string to, int fromPort, int toPort, uint sequence, uint acknowledgement, int flags, byte[] data, int window = 4288, byte[]? options = null)
    {
        options ??= [];
        byte[] body = [(byte)(fromPort >> 8), (byte)fromPort, (byte)(toPort >> 8), (byte)toPort, .. Four(sequence), .. Four(acknowledgement),
            (byte)((5 + (options.Length / 4)) * 16), (byte)flags, (byte)(window >> 8), (byte)window, 0, 0, 0, 0, .. options, .. data];
        return new Datagram(from, to, 6, body).Sealed(16);
    }

    public int Flags => Body[13];

    public byte[] TcpData => Body[(Body[12] / 16 * 4)..];

    private Datagram Sealed(int at)
    {
        int sum = Sum([.. Pseudo(), .. Body]);
        Put(Body, at, sum == 0 && Protocol == 17 ? 65535 : sum);
        return this;
    }

    private byte[] Pseudo() => [.. Address(From), .. Address(To), 0, (byte)Protocol, (byte)(Body.Length >> 8), (byte)Body.Length];

    private static byte[] Four(uint n) => [(byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n];

    private static byte[] Address(string text) => [.. text.Split('.').Select(byte.Parse)];

    private static void Put(byte[] bytes, int at, int value)
    {
        bytes[at] = (byte)(value >> 8);
        bytes[at + 1] = (byte)value;
    }

    private static int Sum(byte[] bytes)
    {
        int sum = 0;
        for (int i = 0; i < bytes.Length; i++)
        {
            sum += i % 2 == 0 ? bytes[i] * 256 : bytes[i];
        }
        while (sum > 65535)
        {
            sum = (sum & 65535) + (sum >> 16);
        }
        return 65535 - sum;
    }
}

/// <summary>One computer, station 1, whose cable ends in the test: it can be any other station and the gateway.</summary>
internal sealed class InetWire
{
    public const string Machine = "10.18.0.1";
    public const string Peer = "10.18.0.2";
    public const string Gateway = "10.18.0.254";

    public InetWire(ShellSystem system)
    {
        System = system;
        NetworkGroup.CableOf(system).Station = 1;
        system.Session.RunFor(3_000_000);           // now the kernel has noticed the cable
    }

    public ShellSystem System { get; }

    public static short[] Frame(byte[] datagram, int from, int to)
    {
        return WithCheck([(short)to, (short)from, 4, 4, .. Codings.ToPacked(datagram)]);
    }

    public static short[] WithCheck(short[] frame)
    {
        return [.. frame, NetworkPort.CheckOf(frame)];
    }

    public void Send(short[] frame)
    {
        Assert.True(NetworkGroup.CableOf(System).Receive(frame));
    }

    public void Send(byte[] datagram, int from = 2, int to = 1)
    {
        Send(Frame(datagram, from, to));
    }

    public void Send(Datagram datagram, int from = 2, int to = 1)
    {
        Send(datagram.ToBytes(), from, to);
    }

    /// <summary>The next datagram that the machine sends, or null when none comes in time.</summary>
    public Datagram? TryReceive(long cycles = 5_000_000)
    {
        for (long gone = 0; gone <= cycles; gone += 20_000)
        {
            while (NetworkGroup.CableOf(System).TryTakeSent(out short[]? frame))
            {
                Assert.Equal(1, frame[1]);
                if (frame[2] == 4)
                {
                    Assert.Equal(4, frame[3]);
                    Datagram datagram = Datagram.Parse(Codings.FromPacked(frame[4..^1]));
                    Assert.Equal(StationOf(datagram.To), frame[0]);
                    return datagram;
                }
            }
            System.Session.RunFor(20_000);
        }
        return null;
    }

    public Datagram Receive(long cycles = 50_000_000)
    {
        Datagram? datagram = TryReceive(cycles);
        Assert.True(datagram is not null, "No datagram came.\n" + System.Screen);
        return datagram;
    }

    /// <summary>The machine still answers.</summary>
    public void AssertAlive()
    {
        while (TryReceive(2_000_000) is not null)
        {
        }
        Send(Datagram.Icmp(Peer, Machine, 8, 0, 77, 78, [1, 2, 3]));
        Datagram answer = Receive();
        Assert.Equal((1, Machine, Peer), (answer.Protocol, answer.From, answer.To));
        Assert.Equal((0, 77, 78, 11), (answer.Body[0], answer.Get(4), answer.Get(6), answer.Body.Length));
    }

    public static int StationOf(string address)
    {
        string[] parts = address.Split('.');
        return address == "255.255.255.255" ? 0 : !address.StartsWith("10.18.0.", StringComparison.Ordinal) ? 14 : parts[3] switch { "255" => 0, "254" => 14, _ => int.Parse(parts[3]) };
    }
}
