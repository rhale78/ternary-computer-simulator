using System.Net;
using System.Net.Sockets;
using System.Text;
using TernarySim.Server.Network.Gateway;

namespace TernarySim.Server.Tests.Gateway;

/// <summary>What becomes of the datagrams of the machine outside, and of the answers.</summary>
public class TranslationTests
{
    private const uint Far = 0x5DB8D822;     // 93.184.216.34
    private const uint Other = 0x5DB8D823;
    private const uint Home = 0xC0A80101;    // 192.168.1.1
    private const string FarText = "93.184.216.34";

    [Fact]
    public async Task A_connection_carries_data_both_ways_and_ends_in_order()
    {
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, [80])));
        using LocalServer server = LocalServer.Echo();
        machine.Network.Servers[(Far, 80)] = server.Port;
        TestTcp tcp = await machine.Connect(Far, 80);
        byte[] data = new byte[150_000];
        new Random(1).NextBytes(data);
        machine.With(() =>
        {
            tcp.Send(data);
            tcp.Finish();
            return true;
        });
        await TestMachine.Until(() => machine.With(() => tcp.PeerFinished && tcp.AllAcknowledged));
        Assert.Equal(data, tcp.Received);
        Assert.False(tcp.Reset);
        await TestMachine.Until(() => !machine.Log.Read()[0].Open);
        GatewayLogEntry entry = Assert.Single(machine.Log.Read());
        Assert.Equal((true, "tcp", FarText, 80, 150_000L, 150_000L, (string?)null), (entry.Allowed, entry.Protocol, entry.Address, entry.Port, entry.Sent, entry.Received, entry.Reason));
        Assert.Equal(0, machine.Gateway.Connections);
    }

    [Fact]
    public async Task What_is_not_allowed_gets_a_reset_and_never_leaves()
    {
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, [80])));
        foreach ((uint address, int port) in new[] { (Far, 81), (Other, 80), (Home, 80), (0x7F000001u, 80), (Ip4.Gateway, 80), (Ip4.Gateway, 22) })
        {
            TestTcp tcp = machine.Call(address, port);
            await TestMachine.Until(() => machine.With(() => tcp.Reset));
        }
        Assert.Empty(machine.Network.Tried);
        Assert.Equal(4, machine.Log.Read().Count);    // the gateway itself is not the outside
        Assert.All(machine.Log.Read(), (GatewayLogEntry e) => Assert.False(e.Allowed));
        Assert.Contains("port 81", machine.Log.Read()[3].Reason);
    }

    [Fact]
    public async Task A_refused_and_a_broken_connection_look_like_that_to_the_machine()
    {
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, null)));
        TestTcp refused = machine.Call(Far, 81);
        await TestMachine.Until(() => machine.With(() => refused.Reset));
        Assert.False(refused.Connected);
        Assert.Equal("Nobody answered.", machine.Log.Read()[0].Reason);
        using LocalServer server = new LocalServer(async (TcpClient client) =>
        {
            await client.GetStream().ReadExactlyAsync(new byte[3]);
            client.Client.Close(0);    // a reset, not an end in order
        });
        machine.Network.Servers[(Far, 80)] = server.Port;
        TestTcp broken = await machine.Connect(Far, 80);
        machine.With(() =>
        {
            broken.Send("bye"u8.ToArray());
            return true;
        });
        await TestMachine.Until(() => machine.With(() => broken.Reset));
        await TestMachine.Until(() => machine.Log.Read()[0].Reason == "The other side broke off.");
    }

    [Fact]
    public async Task When_the_machine_breaks_off_so_does_the_host()
    {
        int gone = 0;
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, null)));
        using LocalServer server = LocalServer.Quiet(() => Interlocked.Increment(ref gone));
        machine.Network.Servers[(Far, 80)] = server.Port;
        TestTcp tcp = await machine.Connect(Far, 80);
        machine.With(() =>
        {
            tcp.Abort();
            return true;
        });
        await TestMachine.Until(() => Volatile.Read(ref gone) == 1 && machine.Gateway.Connections == 0);
        Assert.Equal("The machine broke off.", machine.Log.Read()[0].Reason);
    }

    /// <summary>The server ends first, while the machine still has something to say.</summary>
    [Fact]
    public async Task Half_a_connection_is_a_connection()
    {
        TaskCompletionSource<string> late = new TaskCompletionSource<string>();
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, null)));
        using LocalServer server = new LocalServer(async (TcpClient client) =>
        {
            NetworkStream stream = client.GetStream();
            await stream.WriteAsync("first"u8.ToArray());
            client.Client.Shutdown(SocketShutdown.Send);
            late.SetResult(await new StreamReader(stream).ReadToEndAsync());
        });
        machine.Network.Servers[(Far, 80)] = server.Port;
        TestTcp tcp = await machine.Connect(Far, 80);
        await TestMachine.Until(() => machine.With(() => tcp.PeerFinished));
        Assert.Equal("first"u8.ToArray(), tcp.Received);
        machine.With(() =>
        {
            tcp.Send("and last"u8.ToArray());
            tcp.Finish();
            return true;
        });
        Assert.Equal("and last", await late.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        await TestMachine.Until(() => machine.With(() => tcp.AllAcknowledged) && machine.Gateway.Connections == 0);
    }

    [Fact]
    public async Task A_name_leads_to_the_address_it_was_checked_with()
    {
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry("example.org", [80])));
        using LocalServer server = LocalServer.Echo();
        machine.Network.Servers[(Far, 80)] = server.Port;
        machine.Network.Names["example.org"] = [Far];
        TestTcp early = machine.Call(Far, 80);
        await TestMachine.Until(() => machine.With(() => early.Reset));    // nobody has asked for the name yet
        Assert.Equal((0, Far), ((await machine.Ask("Example.ORG")).Code, (await machine.Ask("example.org")).Addresses.Single()));
        // The name service has other news now. The connection goes where the check was made for.
        machine.Network.Names["example.org"] = [Home];
        await machine.Connect(Far, 80);
        Assert.Equal((5, 0), ((await machine.Ask("example.org")).Code, (await machine.Ask("example.org")).Addresses.Length));
        TestTcp home = machine.Call(Home, 80);
        await TestMachine.Until(() => machine.With(() => home.Reset));
        Assert.DoesNotContain(machine.Network.Tried, (string t) => t.Contains("192.168"));
        Assert.Contains(machine.Log.Read(), (GatewayLogEntry e) => e is { Protocol: "tcp", Name: "example.org", Allowed: true });
        Assert.Contains(machine.Log.Read(), (GatewayLogEntry e) => e is { Protocol: "dns", Name: "example.org", Allowed: false } && e.Reason!.Contains("192.168.1.1"));
    }

    [Fact]
    public async Task Names_that_are_not_allowed_or_not_there()
    {
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry("*.example.org", null)));
        machine.Network.Names["dead.example.org"] = null;
        machine.Network.Names["evil.example.net"] = [Far];
        Assert.Equal(5, (await machine.Ask("evil.example.net")).Code);
        Assert.Equal(5, (await machine.Ask("example.org")).Code);
        Assert.Equal(5, (await machine.Ask("2130706433")).Code);
        Assert.Equal(5, (await machine.Ask("127.0.0.1")).Code);
        Assert.Equal(5, (await machine.Ask("localhost")).Code);
        Assert.Equal(5, (await machine.Ask("a\0b.example.org")).Code);
        Assert.Equal(5, (await machine.Ask("www.example.org", 28)).Code);    // AAAA
        Assert.Empty(machine.Network.Tried);
        Assert.Equal(3, (await machine.Ask("none.example.org")).Code);
        Assert.Equal(2, (await machine.Ask("dead.example.org")).Code);
        // A label with a point inside is not two labels.
        byte[] trick = [0x43, 0x21, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 13, .. "x.example.org"u8, 0, 0, 1, 0, 1];
        Assert.Equal(5, DnsMessage.Read(trick)!.Refuse()[3] & 15);
        Assert.Null(DnsMessage.Read(trick)!.Name);
    }

    /// <summary>What is no question gets no answer or "I do not understand", and never throws.</summary>
    [Fact]
    public void Damaged_questions()
    {
        byte[] good = TestMachine.Question("example.org");
        Assert.Equal("example.org", DnsMessage.Read(good)!.Name);
        for (int length = 0; length < good.Length; length++)
        {
            Assert.Null(DnsMessage.Read(good[..length]));
        }
        Assert.Null(DnsMessage.Read([.. good[..2], 0x81, .. good[3..]]));    // an answer
        Assert.Null(DnsMessage.Read([.. good[..12], 0xC0, 0x0C, 0, 1, 0, 1]));    // points to itself
        Assert.Null(DnsMessage.Read([.. good[..5], 2, .. good[6..]]));    // two questions
        Random random = new Random(3);
        for (int i = 0; i < 20_000; i++)
        {
            byte[] bad = [.. good];
            bad[random.Next(bad.Length)] = (byte)random.Next(256);
            bad[random.Next(bad.Length)] = (byte)random.Next(256);
            DnsMessage.Read(bad)?.Refuse();
        }
    }

    [Fact]
    public async Task UDP_goes_out_and_comes_back()
    {
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, [123])));
        using UdpClient server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        machine.Network.Servers[(Far, 123)] = ((IPEndPoint)server.Client.LocalEndPoint!).Port;
        machine.SendUdp(5000, Far, 123, "one"u8.ToArray());
        UdpReceiveResult first = await server.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("one", Encoding.ASCII.GetString(first.Buffer));
        await server.SendAsync("answer"u8.ToArray(), first.RemoteEndPoint);
        await server.SendAsync(new byte[549], first.RemoteEndPoint);    // more than fits into a datagram here
        await server.SendAsync(new byte[548], first.RemoteEndPoint);
        // Somebody else, who only knows the port, is not let in.
        using (UdpClient stranger = new UdpClient())
        {
            await stranger.SendAsync("evil"u8.ToArray(), first.RemoteEndPoint);
        }
        await TestMachine.Until(() => machine.Heard.Count >= 2);
        UdpDatagram[] answers = [.. machine.Heard.Select((IpPacket p) => UdpDatagram.Read(p.Content, p.Source, p.Destination)!)];
        Assert.Equal([6, 548], answers.Select((UdpDatagram d) => d.Data.Length));
        Assert.All(machine.Heard, (IpPacket p) => Assert.Equal(Far, p.Source));
        Assert.Equal((123, 5000), (answers[0].From, answers[0].To));
        // The same pair of ports keeps its port at the host; another one gets another.
        machine.SendUdp(5000, Far, 123, "two"u8.ToArray());
        machine.SendUdp(5001, Far, 123, "three"u8.ToArray());
        Assert.Equal(first.RemoteEndPoint, (await server.ReceiveAsync()).RemoteEndPoint);
        Assert.NotEqual(first.RemoteEndPoint, (await server.ReceiveAsync()).RemoteEndPoint);
        Assert.Equal(2, machine.Gateway.Flows);
    }

    [Fact]
    public async Task UDP_that_goes_nowhere_is_answered_by_ICMP()
    {
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, null)));
        machine.SendUdp(5000, Other, 123, "x"u8.ToArray());
        (uint from, IcmpMessage message) = await machine.NextIcmp();
        Assert.Equal((Ip4.Gateway, IcmpMessage.Unreachable, IcmpMessage.Prohibited), (from, message.Type, message.Code));
        Assert.Empty(machine.Network.Tried);
        machine.SendUdp(5000, Ip4.Gateway, 99, "x"u8.ToArray());
        Assert.Equal((IcmpMessage.Unreachable, IcmpMessage.NoPort), await Kind(machine, 1));
        // A port of this computer that nobody has: the host is told so, and passes it on.
        using (UdpClient unused = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
        {
            machine.Network.Servers[(Far, 123)] = ((IPEndPoint)unused.Client.LocalEndPoint!).Port;
        }
        machine.SendUdp(5000, Far, 123, "x"u8.ToArray());
        Assert.Equal((IcmpMessage.Unreachable, IcmpMessage.NoPort), await Kind(machine, 2));
        machine.Send(99, Far, [1, 2, 3]);
        Assert.Equal((IcmpMessage.Unreachable, IcmpMessage.NoProtocol), await Kind(machine, 3));
    }

    [Fact]
    public async Task UDP_ends_after_a_minute_of_silence()
    {
        TestClock clock = new TestClock();
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, null)), time: clock);
        using UdpClient server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        machine.Network.Servers[(Far, 123)] = ((IPEndPoint)server.Client.LocalEndPoint!).Port;
        machine.SendUdp(5000, Far, 123, "x"u8.ToArray());
        await TestMachine.Until(() => machine.Gateway.Flows == 1);
        clock.Now += TimeSpan.FromSeconds(59);
        await Task.Delay(200);
        Assert.Equal(1, machine.Gateway.Flows);
        clock.Now += TimeSpan.FromSeconds(2);
        await TestMachine.Until(() => machine.Gateway.Flows == 0);
        Assert.False(machine.Log.Read()[0].Open);
    }

    [Fact]
    public async Task Sixteen_UDP_flows_for_one_station()
    {
        TestClock clock = new TestClock();
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, null)), time: clock);
        using UdpClient server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        machine.Network.Servers[(Far, 123)] = ((IPEndPoint)server.Client.LocalEndPoint!).Port;
        for (int port = 5000; port < 5016; port++)
        {
            machine.SendUdp(port, Far, 123, "x"u8.ToArray());
        }
        await TestMachine.Until(() => machine.Gateway.Flows == 16);
        for (int i = 0; i < 16; i++)
        {
            await server.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(10));
        }
        clock.Now += TimeSpan.FromSeconds(10);
        machine.SendUdp(5016, Far, 123, "x"u8.ToArray());
        await TestMachine.Until(() => machine.Log.Read().Any((GatewayLogEntry entry) => entry.Reason == Reasons.TooManyOfOne));
        Assert.Equal(16, machine.Gateway.Flows);
        machine.SendUdp(5000, Far, 123, "y"u8.ToArray());        // those that are open go on
        Assert.Equal("y"u8.ToArray(), (await server.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(10))).Buffer);
        machine.SendUdp(5000, Far, 123, "z"u8.ToArray(), 2);     // and another machine still finds a place
        await TestMachine.Until(() => machine.Gateway.Flows == 17);
    }

    [Fact]
    public async Task Pings_with_their_time_to_live()
    {
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, [80])));
        // Two routers, then the target.
        machine.Network.Pinged = (Permit permit, int left) => left switch
        {
            1 => new PingAnswer(IcmpMessage.TimeExceeded, 0, Home, 64),
            2 => new PingAnswer(IcmpMessage.TimeExceeded, 0, Other, 60),
            _ => new PingAnswer(IcmpMessage.EchoReply, 0, permit.Address, 55),
        };
        for (byte left = 1; left <= 4; left++)
        {
            machine.SendEcho(Far, 100u + left, left);
            await TestMachine.Until(() => machine.Heard.Count == left);
        }
        Assert.Equal([Ip4.Gateway, Home, Other, Far], machine.Heard.Select((IpPacket p) => p.Source));
        IcmpMessage[] messages = [.. machine.Heard.Select((IpPacket p) => IcmpMessage.Read(p.Content)!)];
        Assert.All(messages[..3], (IcmpMessage m) => Assert.Equal((IcmpMessage.TimeExceeded, (byte)0), (m.Type, m.Code)));
        // The quoted datagram ends with the number of the echo, by which TRACERT knows it again.
        Assert.Equal(102, messages[1].Data[^1]);
        Assert.Equal((IcmpMessage.EchoReply, 104u, "ping"), (messages[3].Type, messages[3].Rest, Encoding.ASCII.GetString(messages[3].Data)));
        Assert.Equal(54, machine.Heard[3].TimeToLive);
        Assert.Equal(["ping 93.184.216.34 1", "ping 93.184.216.34 2", "ping 93.184.216.34 3"], machine.Network.Tried);
        Assert.Equal(3, Assert.Single(machine.Log.Read()).Times);
        // Not in the list, and no answer at all.
        machine.SendEcho(Other, 1);
        await TestMachine.Until(() => machine.Heard.Count == 5);
        Assert.Equal((IcmpMessage.Unreachable, IcmpMessage.Prohibited), await Kind(machine, 4));
        machine.Network.Pinged = (Permit _, int _) => null;
        machine.SendEcho(Far, 1);
        await machine.Settle();
        Assert.Equal(5, machine.Heard.Count);
    }

    /// <summary>A router in the real network could have an address of the simulated one. The machine must not mistake it for a neighbour.</summary>
    [Theory]
    [InlineData(0x0A120003u)]
    [InlineData(0x7F000001u)]
    [InlineData(0u)]
    [InlineData(0xE0000001u)]
    public async Task Nobody_outside_speaks_with_an_address_from_inside(uint router)
    {
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, [80])));
        machine.Network.Pinged = (Permit _, int _) => new PingAnswer(IcmpMessage.TimeExceeded, 0, router, 64);
        machine.SendEcho(Far, 1, 5);
        Assert.Equal(Ip4.Gateway, (await machine.NextIcmp()).From);
    }

    [Fact]
    public async Task Time_to_live_ends_at_the_gateway_for_every_protocol()
    {
        await using TestMachine machine = new TestMachine(new GatewayRules(true, true, []));
        machine.Send(IpPacket.Udp, Far, new UdpDatagram(1, 33434, [1]).Write(machine.Address, Far), 1);
        machine.Send(IpPacket.Tcp, Far, new TcpSegment(1, 80, 1, 0, TcpFlags.Syn, 100, []).Write(machine.Address, Far), 1);
        machine.SendEcho(Far, 1, 0);
        await TestMachine.Until(() => machine.Heard.Count == 3);
        Assert.All(machine.Heard, (IpPacket p) => Assert.Equal((Ip4.Gateway, IcmpMessage.TimeExceeded), (p.Source, IcmpMessage.Read(p.Content)!.Type)));
        Assert.Empty(machine.Network.Tried);
    }

    [Fact]
    public async Task Bad_datagrams_are_dropped_and_long_ones_refused()
    {
        await using TestMachine machine = new TestMachine(new GatewayRules(true, true, []));
        byte[] good = new IpPacket(IpPacket.Udp, machine.Address, Far, 64, new UdpDatagram(1, 2, [1]).Write(machine.Address, Far)).Write(1);
        machine.SendRaw([.. good[..^1], (byte)(good[^1] + 1)]);    // the sum of UDP
        machine.SendRaw([.. good[..8], 63, .. good[9..]]);          // the sum of IP
        machine.SendRaw(good[..^1]);
        machine.Send(IpPacket.Udp, Far, new UdpDatagram(1, 2, [1]).Write(machine.Address + 1, Far), from: machine.Address + 1);
        machine.Send(IpPacket.Tcp, Far, [1, 2, 3]);
        machine.Send(IpPacket.Icmp, Far, [8, 0, 0, 0, 0, 0, 0, 0]);
        machine.Send(IpPacket.Icmp, Far, new IcmpMessage(IcmpMessage.Unreachable, 3, 0, new byte[28]).Write());    // no error about an error
        await machine.Settle();
        Assert.Empty(machine.Heard);
        Assert.Empty(machine.Network.Tried);
        machine.Send(IpPacket.Udp, Far, new UdpDatagram(1, 2, new byte[549]).Write(machine.Address, Far));
        (uint _, IcmpMessage message) = await machine.NextIcmp();
        Assert.Equal((IcmpMessage.Unreachable, IcmpMessage.TooLong, 576u), (message.Type, message.Code, message.Rest));
    }

    [Fact]
    public async Task Off_cuts_everything_at_once()
    {
        int gone = 0;
        GatewayRules rules = TestMachine.Allow(new GatewayEntry(FarText, null), new GatewayEntry("93.184.216.35", null));
        await using TestMachine machine = new TestMachine(rules);
        using LocalServer server = LocalServer.Quiet(() => Interlocked.Increment(ref gone));
        using UdpClient udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        machine.Network.Servers[(Far, 80)] = server.Port;
        machine.Network.Servers[(Other, 80)] = server.Port;
        machine.Network.Servers[(Far, 123)] = ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
        TestTcp first = await machine.Connect(Far, 80);
        TestTcp second = await machine.Connect(Other, 80);
        machine.SendUdp(5, Far, 123, [1]);
        await TestMachine.Until(() => machine.Gateway.Flows == 1);
        // Taking an entry away ends what it had opened, and nothing else.
        machine.Gateway.Apply(rules with { Entries = [rules.Entries[1]] });
        await TestMachine.Until(() => Volatile.Read(ref gone) == 1 && machine.Gateway is { Connections: 1, Flows: 0 });
        await TestMachine.Until(() => machine.With(() => first.Reset));
        Assert.False(machine.With(() => second.Reset));
        machine.Gateway.Apply(rules with { On = false });
        await TestMachine.Until(() => Volatile.Read(ref gone) == 2 && machine.Gateway.Connections == 0);
        Assert.All(machine.Log.Read(), (GatewayLogEntry e) => Assert.Equal((false, "The settings of the gateway were changed."), (e.Open, e.Reason)));
        int tried = machine.Network.Tried.Count;
        machine.SendUdp(6, Far, 123, [1]);
        await Task.Delay(100);
        Assert.Equal(tried, machine.Network.Tried.Count);
    }

    /// <summary>A connection that is still being opened when the user switches off must not come to life afterwards.</summary>
    [Fact]
    public async Task Off_also_cuts_what_is_only_beginning()
    {
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, null)));
        machine.Network.Silent[Far] = true;
        TestTcp tcp = machine.Call(Far, 80);
        await TestMachine.Until(() => machine.Gateway.Connections == 1 && !machine.Network.Tried.IsEmpty);
        machine.Gateway.Apply(GatewayRules.Default);
        await TestMachine.Until(() => machine.Gateway.Connections == 0 && !machine.Log.Read()[0].Open);
        Assert.False(tcp.Connected);
    }

    [Fact]
    public async Task Thirty_two_connections_and_not_one_more()
    {
        TestClock clock = new TestClock();
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, null)), time: clock);
        using LocalServer server = LocalServer.Quiet();
        machine.Network.Servers[(Far, 80)] = server.Port;
        List<TestTcp> open = new List<TestTcp>();
        for (int i = 0; i < 32; i++)
        {
            open.Add(await machine.Connect(Far, 80, 1 + (i % 3)));
            clock.Now += TimeSpan.FromSeconds(0.2);
        }
        TestTcp more = machine.Call(Far, 80, 4);
        await TestMachine.Until(() => machine.With(() => more.Reset));
        Assert.Equal("Too many are open at the same time.", machine.Log.Read()[0].Reason);
        Assert.Equal(32, server.Accepted);
        machine.With(() =>
        {
            open[5].Abort();
            return true;
        });
        await TestMachine.Until(() => machine.Gateway.Connections == 31);
        await machine.Connect(Far, 80);
    }

    /// <summary>One machine cannot take the way out from all others.</summary>
    [Fact]
    public async Task Sixteen_connections_for_one_station()
    {
        TestClock clock = new TestClock();
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, null)), time: clock);
        using LocalServer server = LocalServer.Quiet();
        machine.Network.Servers[(Far, 80)] = server.Port;
        for (int i = 0; i < 16; i++)
        {
            await machine.Connect(Far, 80);
            clock.Now += TimeSpan.FromSeconds(0.2);
        }
        TestTcp more = machine.Call(Far, 80);
        await TestMachine.Until(() => machine.With(() => more.Reset || more.Connected));
        Assert.True(more.Reset);
        Assert.Equal("This station has too many open at the same time.", machine.Log.Read()[0].Reason);
        await machine.Connect(Far, 80, 2);
    }

    /// <summary>Questions above the limit are dropped. They must not count for ever.</summary>
    [Fact]
    public async Task After_too_many_slow_names_others_are_answered_again()
    {
        TestClock clock = new TestClock();
        TaskCompletionSource answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry("*.example.org", null)), time: clock);
        for (int i = 0; i < 40; i++)
        {
            machine.Network.Slow[$"n{i}.example.org"] = answer.Task;
            machine.SendUdp(3000 + i, Ip4.Gateway, 53, TestMachine.Question($"n{i}.example.org"));
            await machine.Settle();
            clock.Now += TimeSpan.FromSeconds(0.1);
        }
        await TestMachine.Until(() => machine.Network.Tried.Count == 16);
        answer.SetResult();
        await TestMachine.Until(() => machine.Heard.Count == 16);
        machine.Network.Names["www.example.org"] = [Far];
        Assert.Equal(Far, (await machine.Ask("www.example.org")).Addresses.Single());
    }

    /// <summary>To the machine a name with a private address looks like one that is not in the list.</summary>
    [Fact]
    public async Task What_a_name_leads_to_at_home_is_not_told()
    {
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry("example.org", null)));
        machine.Network.Names["example.org"] = [Home];
        Assert.Equal((5, 0), ((await machine.Ask("example.org")).Code, (await machine.Ask("example.org")).Addresses.Length));
        Assert.Equal((5, 0), ((await machine.Ask("example.net")).Code, (await machine.Ask("example.net")).Addresses.Length));
    }

    /// <summary>The user switches off at the very moment in which a ping is being checked.</summary>
    [Fact]
    public async Task No_ping_leaves_after_off()
    {
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, null)));
        int checks = 0;
        machine.Network.Checking = () =>
        {
            if (Interlocked.Increment(ref checks) == 1)
            {
                machine.Gateway.Apply(GatewayRules.Default);
            }
        };
        machine.SendEcho(Far, 1);
        await TestMachine.Until(() => Volatile.Read(ref checks) > 0);
        await Task.Delay(200);
        Assert.Empty(machine.Network.Tried);
    }

    /// <summary>What is open to a port of this computer ends when a TernarySim takes that port.</summary>
    [Fact]
    public async Task A_port_that_becomes_closed_is_cut()
    {
        const string own = "192.168.1.5";
        const uint ownAddress = 0xC0A80105;
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(own, [80, 81]), new GatewayEntry(FarText, [80])));
        machine.Network.Own = ownAddress;
        using LocalServer server = LocalServer.Quiet();
        using UdpClient udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        machine.Network.Servers[(ownAddress, 80)] = machine.Network.Servers[(ownAddress, 81)] = machine.Network.Servers[(Far, 80)] = server.Port;
        TestTcp cut = await machine.Connect(ownAddress, 80);
        TestTcp other = await machine.Connect(ownAddress, 81);
        TestTcp far = await machine.Connect(Far, 80);
        machine.Network.Servers[(ownAddress, 80)] = ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
        machine.SendUdp(5000, ownAddress, 80, [1]);
        await TestMachine.Until(() => machine.Gateway.Flows == 1);
        machine.ClosedPort = 80;
        await TestMachine.Until(() => machine.With(() => cut.Reset) && machine.Gateway is { Connections: 2, Flows: 0 });
        Assert.False(machine.With(() => other.Reset || far.Reset));
    }

    /// <summary>A mistake nobody has thought of costs one connection, not its place.</summary>
    [Fact]
    public async Task An_unexpected_failure_frees_the_place()
    {
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, null)));
        using LocalServer server = LocalServer.Quiet();
        machine.Network.Servers[(Far, 80)] = server.Port;
        machine.Network.Opened = (IHostConnection _) => throw new InvalidOperationException("made for the test");
        TestTcp tcp = machine.Call(Far, 80);
        await TestMachine.Until(() => machine.With(() => tcp.Reset) && machine.Gateway.Connections == 0);
        await TestMachine.Until(() => machine.Log.Read()[0] is { Open: false, Reason: "The gateway made a mistake." });
    }

    /// <summary>The end of a connection can be a message that has to be written, and a server that does not read can hold that up.</summary>
    [Fact]
    public async Task Off_does_not_wait_for_an_end_that_cannot_be_sent()
    {
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, null)));
        int gone = 0;
        using LocalServer server = LocalServer.Quiet(() => Interlocked.Increment(ref gone));
        machine.Network.Servers[(Far, 80)] = server.Port;
        StuckEnd? stuck = null;
        machine.Network.Opened = (IHostConnection connection) => stuck = new StuckEnd(connection);
        TestTcp tcp = await machine.Connect(Far, 80);
        machine.With(() =>
        {
            tcp.Finish();
            return true;
        });
        await TestMachine.Until(() => stuck!.IsAsked);
        machine.Gateway.Apply(GatewayRules.Default);
        await TestMachine.Until(() => machine.Gateway.Connections == 0 && Volatile.Read(ref gone) == 1);
    }

    [Fact]
    public async Task Sixteen_at_once_and_then_eight_a_second()
    {
        TestClock clock = new TestClock();
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, null)), time: clock);
        using LocalServer server = LocalServer.Quiet();
        using UdpClient udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        machine.Network.Servers[(Far, 80)] = server.Port;
        machine.Network.Servers[(Far, 123)] = ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
        for (int i = 0; i < 10; i++)
        {
            await machine.Connect(Far, 80);
        }
        for (int i = 0; i < 10; i++)
        {
            machine.SendUdp(3000 + i, Far, 123, [1]);
        }
        await machine.Settle();
        // 10 connections and 6 flows made 16. The other flows were refused.
        Assert.Equal((10, 6), (machine.Gateway.Connections, machine.Gateway.Flows));
        GatewayLogEntry refused = machine.Log.Read().Single((GatewayLogEntry e) => !e.Allowed);
        Assert.Equal((4, "Too many new ones in a short time."), (refused.Times, refused.Reason));
        clock.Now += TimeSpan.FromSeconds(1);
        for (int i = 0; i < 12; i++)
        {
            machine.SendUdp(4000 + i, Far, 123, [1]);
        }
        await machine.Settle();
        Assert.Equal(14, machine.Gateway.Flows);
    }

    [Fact]
    public async Task Thirty_two_flows_and_ten_pings_a_second()
    {
        TestClock clock = new TestClock();
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, null)), time: clock);
        using UdpClient udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        machine.Network.Servers[(Far, 123)] = ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
        for (int i = 0; i < 40; i++)
        {
            machine.SendUdp(3000 + i, Far, 123, [1], 1 + (i % 3));
            await machine.Settle();
            clock.Now += TimeSpan.FromSeconds(0.2);
        }
        Assert.Equal(32, machine.Gateway.Flows);
        for (int i = 0; i < 50; i++)
        {
            machine.SendEcho(Far, 1);
        }
        await machine.Settle();
        Assert.Equal(10, machine.Network.Tried.Count((string t) => t.StartsWith("ping", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Five_minutes_of_silence_end_a_connection()
    {
        TestClock clock = new TestClock();
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, null)), time: clock);
        using LocalServer server = LocalServer.Quiet();
        machine.Network.Servers[(Far, 80)] = server.Port;
        TestTcp tcp = await machine.Connect(Far, 80);
        clock.Now += TimeSpan.FromMinutes(4.9);
        await Task.Delay(200);
        Assert.False(machine.With(() => tcp.Reset));
        clock.Now += TimeSpan.FromMinutes(0.2);
        await TestMachine.Until(() => machine.With(() => tcp.Reset) && machine.Gateway.Connections == 0);
        Assert.Equal("Nothing was said for too long.", machine.Log.Read()[0].Reason);
    }

    /// <summary>512 KB a second, all connections together, after a first piece at once.</summary>
    [Fact]
    public async Task The_speed_is_limited()
    {
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, null)));
        using LocalServer server = new LocalServer(async (TcpClient client) => await client.GetStream().WriteAsync(new byte[400_000]));
        machine.Network.Servers[(Far, 80)] = server.Port;
        long start = TimeProvider.System.GetTimestamp();
        TestTcp tcp = await machine.Connect(Far, 80);
        await TestMachine.Until(() => machine.With(() => tcp.PeerFinished));
        Assert.Equal(400_000, tcp.Received.Count);
        Assert.InRange(TimeProvider.System.GetElapsedTime(start).TotalSeconds, 0.6, 10);
    }

    /// <summary>A server that takes nothing: the machine is stopped by the window, and the host does not collect what it cannot get rid of.</summary>
    [Fact]
    public async Task What_the_outside_does_not_take_stays_in_the_machine()
    {
        TaskCompletionSource goOn = new TaskCompletionSource();
        long taken = 0;
        await using TestMachine machine = new TestMachine(TestMachine.Allow(new GatewayEntry(FarText, null)));
        using LocalServer server = new LocalServer(async (TcpClient client) =>
        {
            client.ReceiveBufferSize = 8192;
            await goOn.Task;
            byte[] buffer = new byte[65536];
            int length;
            while ((length = await client.GetStream().ReadAsync(buffer)) > 0)
            {
                Interlocked.Add(ref taken, length);
            }
        });
        machine.Network.Servers[(Far, 80)] = server.Port;
        TestTcp tcp = await machine.Connect(Far, 80);
        machine.With(() =>
        {
            tcp.Send(new byte[1_000_000]);
            tcp.Finish();
            return true;
        });
        await Task.Delay(1500);
        Assert.False(machine.With(() => tcp.AllAcknowledged));
        goOn.SetResult();
        await TestMachine.Until(() => Interlocked.Read(ref taken) == 1_000_000, 30);
    }

    private static async Task<(byte Type, byte Code)> Kind(TestMachine machine, int index)
    {
        IcmpMessage message = (await machine.NextIcmp(index)).Message;
        return (message.Type, message.Code);
    }

    private sealed class StuckEnd(IHostConnection inner) : IHostConnection
    {
        private volatile bool _isAsked;

        public bool IsAsked => _isAsked;

        public Stream Stream => inner.Stream;

        public Task EndSending()
        {
            _isAsked = true;
            return new TaskCompletionSource().Task;
        }

        public void Dispose()
        {
            inner.Dispose();
        }
    }
}
