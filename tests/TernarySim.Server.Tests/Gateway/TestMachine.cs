using System.Buffers.Binary;
using System.Text;
using System.Threading.Channels;
using Microsoft.Extensions.Logging.Abstractions;
using TernarySim.Core.Binary;
using TernarySim.Machine;
using TernarySim.Server.Network.Gateway;

namespace TernarySim.Server.Tests.Gateway;

/// <summary>A gateway and a machine at it, without a simulator between them: the test speaks IP.</summary>
internal sealed class TestMachine : IAsyncDisposable
{
    private readonly Lock _gate = new Lock();
    private readonly List<IpPacket> _heard = new List<IpPacket>();
    private readonly Dictionary<int, TestTcp> _connections = new Dictionary<int, TestTcp>();
    private readonly CancellationTokenSource _stop = new CancellationTokenSource();
    private readonly Channel<TcpSegment> _segments = Channel.CreateUnbounded<TcpSegment>();
    private readonly Task _ticking;
    private readonly Task _hearing;
    private readonly int _station;
    private Action<short[]>? _take;
    private int _port = 1024;

    public TestMachine(GatewayRules rules, int station = 1, TimeProvider? time = null, TestNetwork? network = null)
    {
        _station = station;
        Network = network ?? new TestNetwork();
        Time = time ?? TimeProvider.System;
        Log = new GatewayLog(Time);
        Policy = new GatewayPolicy(Network.IsOwnAddress, (int port) => port == 5117 || port == ClosedPort, Time);
        Gateway = new InternetGateway(Network, Policy, Log, Hear, (Action<short[]>? take) => _take = take, Time, NullLogger.Instance);
        Gateway.Apply(rules);
        _hearing = Task.Run(HearSegments);
        _ticking = Task.Run(async () =>
        {
            while (!_stop.IsCancellationRequested)
            {
                await Task.Delay(50);
                lock (_gate)
                {
                    foreach (TestTcp connection in _connections.Values)
                    {
                        connection.Tick();
                    }
                }
            }
        });
    }

    /// <summary>A port of this computer that a TernarySim has taken meanwhile.</summary>
    public volatile int ClosedPort;

    public TestNetwork Network { get; }

    public TimeProvider Time { get; }

    public GatewayLog Log { get; }

    public GatewayPolicy Policy { get; }

    public InternetGateway Gateway { get; }

    public uint Address => Ip4.OfStation(_station);

    /// <summary>What came for no connection, in order.</summary>
    public List<IpPacket> Heard
    {
        get
        {
            lock (_gate)
            {
                return [.. _heard];
            }
        }
    }

    public static GatewayRules Allow(params GatewayEntry[] entries)
    {
        return new GatewayRules(true, false, entries);
    }

    public void Send(byte protocol, uint to, byte[] content, byte timeToLive = 64, uint? from = null)
    {
        SendRaw(new IpPacket(protocol, from ?? Address, to, timeToLive, content).Write(1));
    }

    public void SendRaw(byte[] datagram, int? station = null)
    {
        short[] frame = [GatewayFrame.Station, (short)(station ?? _station), 4, 4, .. Codings.ToPacked(datagram)];
        _take?.Invoke([.. frame, NetworkPort.CheckOf(frame)]);
    }

    /// <param name="station">Another machine at the same switch.</param>
    public void SendUdp(int from, uint to, int port, byte[] data, int? station = null)
    {
        uint own = Ip4.OfStation(station ?? _station);
        SendRaw(new IpPacket(IpPacket.Udp, own, to, 64, new UdpDatagram(from, port, data).Write(own, to)).Write(1), station);
    }

    public void SendEcho(uint to, uint number, byte timeToLive = 64)
    {
        Send(IpPacket.Icmp, to, new IcmpMessage(IcmpMessage.EchoRequest, 0, number, "ping"u8.ToArray()).Write(), timeToLive);
    }

    /// <summary>A connection that has been asked for and may not be open yet.</summary>
    /// <param name="station">Another machine at the same switch.</param>
    public TestTcp Call(uint to, int port, int? station = null)
    {
        int own = ++_port;
        int from = station ?? _station;
        TestTcp connection = new TestTcp(own, port, (uint)Random.Shared.NextInt64(1L << 32), Time, (TcpSegment s) => SendRaw(new IpPacket(IpPacket.Tcp, Ip4.OfStation(from), to, 64, s.Write(Ip4.OfStation(from), to)).Write(1), from));
        lock (_gate)
        {
            _connections.Add(own, connection);
            connection.Connect();
        }
        return connection;
    }

    public async Task<TestTcp> Connect(uint to, int port, int? station = null)
    {
        TestTcp connection = Call(to, port, station);
        await Until(() => connection.Connected || connection.Reset);
        Assert.True(connection.Connected, "The connection was reset: " + Log.Read().FirstOrDefault());
        return connection;
    }

    /// <summary>Asks the gateway for a name and gives back the code of the answer and the addresses in it.</summary>
    public async Task<(int Code, uint[] Addresses)> Ask(string name, short type = 1)
    {
        int port = ++_port;
        int before = Heard.Count;
        SendUdp(port, Ip4.Gateway, 53, Question(name, type));
        UdpDatagram? answer = null;
        await Until(() =>
        {
            answer = Heard.Skip(before).Where((IpPacket p) => p.Protocol == IpPacket.Udp && p.Source == Ip4.Gateway)
                .Select((IpPacket p) => UdpDatagram.Read(p.Content, p.Source, p.Destination)!).FirstOrDefault((UdpDatagram d) => d.To == port);
            return answer is not null;
        });
        byte[] data = answer!.Data;
        Assert.Equal(0x4321, BinaryPrimitives.ReadUInt16BigEndian(data));
        Assert.Equal(0x8180, BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(2)) & 0xFFF0);
        int count = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(6));
        int end = Question(name, type).Length;
        Assert.Equal(Question(name, type)[12..], data[12..end]);
        uint[] addresses = new uint[count];
        for (int i = 0; i < count; i++)
        {
            Assert.Equal("c00c00010001", Codings.ToHex(data.AsSpan(end + (16 * i), 6)));
            Assert.Equal(4, BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(end + (16 * i) + 10)));
            addresses[i] = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(end + (16 * i) + 12));
        }
        Assert.Equal(end + (16 * count), data.Length);
        return (data[3] & 15, addresses);
    }

    public static byte[] Question(string name, short type = 1)
    {
        List<byte> bytes = [0x43, 0x21, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0];
        foreach (string label in name.Split('.'))
        {
            byte[] letters = Encoding.Latin1.GetBytes(label);
            bytes.Add((byte)letters.Length);
            bytes.AddRange(letters);
        }
        bytes.AddRange([0, (byte)(type >> 8), (byte)type, 0, 1]);
        return [.. bytes];
    }

    /// <summary>The first ICMP message that came, and who sent it.</summary>
    public async Task<(uint From, IcmpMessage Message)> NextIcmp(int skip = 0)
    {
        IpPacket? found = null;
        await Until(() => (found = Heard.Where((IpPacket p) => p.Protocol == IpPacket.Icmp).Skip(skip).FirstOrDefault()) is not null);
        return (found!.Source, IcmpMessage.Read(found.Content)!);
    }

    public static async Task Until(Func<bool> condition, int seconds = 15)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(seconds);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < end, "It did not happen.");
            await Task.Delay(10);
        }
    }

    /// <summary>Everything sent before this has been handled when it returns.</summary>
    public async Task Settle()
    {
        uint number = (uint)Random.Shared.NextInt64(1L << 32);
        SendEcho(Ip4.Gateway, number);
        await Until(() => Heard.Any((IpPacket p) => p.Protocol == IpPacket.Icmp && p.Source == Ip4.Gateway && IcmpMessage.Read(p.Content)!.Rest == number));
        lock (_gate)
        {
            _heard.RemoveAll((IpPacket p) => p.Protocol == IpPacket.Icmp && p.Source == Ip4.Gateway && IcmpMessage.Read(p.Content)!.Rest == number);
        }
    }

    public T With<T>(Func<T> look)
    {
        lock (_gate)
        {
            return look();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        await _ticking;
        await Gateway.DisposeAsync();
        _segments.Writer.TryComplete();
        await _hearing;
    }

    private async Task HearSegments()
    {
        await foreach (TcpSegment segment in _segments.Reader.ReadAllAsync())
        {
            lock (_gate)
            {
                if (_connections.TryGetValue(segment.To, out TestTcp? connection))
                {
                    connection.In(segment);
                }
            }
        }
    }

    private void Hear(short[] frame)
    {
        Assert.Equal(new short[] { 14, 4, 4 }, frame[1..4]);
        Assert.True(frame.Length <= NetworkCable.MaxTrytes);
        Assert.Equal(NetworkPort.CheckOf(frame.AsSpan(..^1)), frame[^1]);
        Assert.Equal(IpReading.Good, IpPacket.Read(Codings.FromPacked(frame.AsSpan(4..^1)), out IpPacket? packet));
        // The machine would drop anything else, see the contract.
        Assert.Equal(Ip4.OfStation(frame[0]), packet!.Destination);
        Assert.True(packet.Source == Ip4.Gateway || !Ip4.IsSimulated(packet.Source));
        if (packet.Protocol == IpPacket.Tcp)
        {
            TcpSegment segment = TcpSegment.Read(packet.Content, packet.Source, packet.Destination)!;
            Assert.NotNull(segment);
            // Not under the lock of the gateway, as in the simulator: there it arrives on another thread, and in order.
            _segments.Writer.TryWrite(segment);
            return;
        }
        lock (_gate)
        {
            _heard.Add(packet);
        }
    }
}
