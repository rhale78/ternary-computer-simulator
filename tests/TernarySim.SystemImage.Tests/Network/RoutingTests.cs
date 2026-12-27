using System.Text.RegularExpressions;
using TernarySim.Machine;
using TernarySim.SystemImage.Tests.Link;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>A computer with a serial line and a network that passes datagrams on: docs/spec/13-internet.md, "From the line to the network and back".</summary>
public sealed class RoutingTests
{
    private const string A = "10.18.1.1";
    private const string OfLine = "10.18.1.2";                // the router, seen from A
    private const string OfNet = "10.18.0.1";                 // and seen from C
    private const string C = "10.18.0.2";

    /// <summary>A (3) -cable- B (1) -network- C (2). A has nothing in its network socket.</summary>
    private static NetworkGroup Three(bool route, bool via, params (string Path, string Text)[] files)
    {
        NetworkGroup group = new(ShellSystem.Boot(), ShellSystem.Boot(files), ShellSystem.Boot());
        ShellSystem a = group.Stations[2];
        NetworkGroup.CableOf(a).Station = 0;
        group.Serial = new LinkPair(a, group.Stations[0]);
        Assert.Contains("nobody has answered yet", group.Run(3, "ipconfig /serial on"));
        Assert.Contains("This is " + OfLine, group.Run(1, "ipconfig /serial on"));
        if (route)
        {
            Assert.Contains("passes TCP/IP on", group.Run(1, "ipconfig /route on"));
        }
        if (via)
        {
            Assert.Contains(OfNet, group.Run(2, "ipconfig /via " + OfNet));
        }
        return group;
    }

    /// <summary>TCP/IP frames on the network since the last look.</summary>
    private static List<Datagram> Listen(NetworkGroup group)
    {
        List<Datagram> seen = [];
        group.Route = frame =>
        {
            if (frame[2] == 4)
            {
                seen.Add(Datagram.Parse(Core.Binary.Codings.FromPacked(frame[4..^1])));
            }
            return [frame];
        };
        return seen;
    }

    // ------------------------------------------------------------------------------------------ three computers

    [Fact]
    public void Ping_and_tracert_find_the_way_there_and_back()
    {
        NetworkGroup group = Three(route: true, via: true);
        Assert.Contains("2 sent, 2 answered", group.Run(3, $"ping {C} 2"));
        Assert.Contains("2 sent, 2 answered", group.Run(2, $"ping {A} 2"));
        Assert.Matches($@"1( +\d+ ms){{3}}  {Regex.Escape(OfLine)}\s+2( +\d+ ms){{3}}  {Regex.Escape(C)}\s*$", group.Run(3, "tracert " + C, 800_000_000));
        Assert.Matches($@"1( +\d+ ms){{3}}  {Regex.Escape(OfNet)}\s+2( +\d+ ms){{3}}  {Regex.Escape(A)}\s*$", group.Run(2, "tracert " + A, 800_000_000));
        Assert.Contains("through the other side", group.Run(3, "ipconfig"));
        Assert.Matches(@"Passes on\s+yes, \d+ datagrams", group.Run(1, "ipconfig"));
        Assert.Matches(@"Serial line\s+of another computer: through 10\.18\.0\.1", group.Run(2, "ipconfig"));

        // Off again: nothing passes any more.
        Assert.Contains("nothing on", group.Run(1, "ipconfig /route off"));
        Assert.Contains("1 sent, 0 answered", group.Run(3, $"ping {C} 1", 800_000_000));
    }

    private static readonly string Poem = string.Concat(Enumerable.Range(1, 120).Select(i => $"Line {i} of the poem.\n"));

    [Fact]
    public void Telnet_and_ftp_go_through_the_router()
    {
        NetworkGroup group = Three(route: true, via: true, (@"C:\W\POEM.TXT", Poem));
        ShellSystem client = group.Stations[2];
        group.Stations[1].Session.Type("cls\ntelnetd\n");
        group.Expect(2, ", port 23: ");
        client.Session.Type($"cls\ntelnet {C}\n");
        group.Expect(3, "EXIT ends it.\nC:\\");
        client.Session.Type("ipconfig\n");
        group.Expect(3, "Address        " + C);
        client.Session.Type("exit\n");
        group.Expect(3, "The other side has closed the connection");
        group.Stations[1].Session.Press('C', ctrl: true);
        long later = group.Stations[1].Session.Computer.Cpu.Cycles + 25_000_000;
        group.RunUntil(() => group.Stations[1].Session.Computer.Cpu.Cycles > later);

        group.Stations[1].Session.Type("cls\nftpd c:\\w\n");
        group.Expect(2, "Ctrl+C ends it");
        client.Session.Type($"cls\ncd \\t\nftp {C}\n");
        group.Expect(3, "ftp>");
        client.Session.Type("get POEM.TXT\n");
        group.Expect(3, "C:\\T\\POEM.TXT, " + Poem.Length + " trytes", 1_000_000_000);
        client.Session.Type("quit\n");
        group.Expect(3, "221 ");
        later = client.Session.Computer.Cpu.Cycles + 30_000_000;
        group.RunUntil(() => client.Session.Computer.Cpu.Cycles > later);
        Assert.Equal(Poem, client.CheckedVolume().ReadText(@"C:\T\POEM.TXT"));
    }

    [Fact]
    public void While_it_is_off_nothing_passes()
    {
        NetworkGroup group = Three(route: false, via: true);
        List<Datagram> seen = Listen(group);
        Assert.Contains("1 sent, 0 answered", group.Run(3, $"ping {C} 1", 800_000_000));
        Assert.DoesNotContain(A, group.Run(3, $"telnet {C}", 1_000_000_000).Replace("telnet", ""));
        Assert.Empty(seen);
        Assert.Contains("1 sent, 0 answered", group.Run(2, $"ping {A} 1", 800_000_000));
        Assert.NotEmpty(seen);                                 // it came to B
        Assert.All(seen, datagram => Assert.Equal((C, A), (datagram.From, datagram.To)));       // which did not answer
        Assert.Contains("2 sent, 2 answered", group.Run(3, $"ping {OfLine} 2"));
        Assert.DoesNotContain("Passes on", group.Run(1, "ipconfig"));
    }

    /// <summary>Who has not said /VIA is not reached: it takes the datagram for forged.</summary>
    [Fact]
    public void A_station_that_does_not_know_the_router_hears_nothing_from_the_line()
    {
        NetworkGroup group = Three(route: true, via: false);
        List<Datagram> seen = Listen(group);
        Assert.Contains("1 sent, 0 answered", group.Run(3, $"ping {C} 1", 800_000_000));
        Datagram only = Assert.Single(seen);
        Assert.Equal((A, C, 63), (only.From, only.To, only.Ttl));
        Assert.Contains("1 with an address that cannot be true", group.Run(2, "netstat"));
    }

    [Fact]
    public void The_switches_say_what_they_do_and_refuse_nonsense()
    {
        ShellSystem system = ShellSystem.Boot();
        NetworkGroup.CableOf(system).Station = 1;
        Assert.DoesNotContain("Passes on", system.Run("ipconfig"));
        Assert.Contains("Whoever holds the other end", system.Run("ipconfig /route on"));
        Assert.Contains("Passes on", system.Run("ipconfig"));
        Assert.Contains("nothing on", system.Run("ipconfig /route off"));
        foreach (string wrong in (string[])["10.18.0.1", "10.18.0.14", "10.18.0.254", "10.18.1.2", "192.0.2.1", "x", "10.18.0.0"])
        {
            Assert.Contains("another station", system.Run("ipconfig /via " + wrong));
        }
        Assert.DoesNotContain("through", system.Run("ipconfig"));
        system.Run("ipconfig /via 10.18.0.3");
        Assert.Contains("through 10.18.0.3", system.Run("ipconfig"));
        system.Run("ipconfig /via off");
        Assert.DoesNotContain("through", system.Run("ipconfig"));
        Assert.Contains("IPCONFIG /ROUTE", system.Run("ipconfig /route"));
    }

    // ------------------------------------------------------------------------------------------ one router, and datagrams of every kind

    private static (InetWire Net, SerialWire Line) Router()
    {
        ShellSystem system = ShellSystem.Boot();
        InetWire net = new(system);
        SerialWire line = SerialWire.Connected(system);
        system.Session.Type("ipconfig /route on\n");
        for (int i = 0; i < 20; i++)
        {
            line.TryFrame(200_000);
        }
        Assert.Contains("passes TCP/IP on", system.Screen);
        return (net, line);
    }

    private static Datagram? Hear(InetWire net, SerialWire line, bool onLine)
    {
        // Both must go on: a line without hellos goes down.
        for (int i = 0; i < 30; i++)
        {
            Datagram? datagram = onLine ? line.TryReceive(100_000) : net.TryReceive(80_000);
            if (datagram is not null)
            {
                return datagram;
            }
            if (!onLine)
            {
                line.TryFrame(20_000);
            }
        }
        return null;
    }

    [Fact]
    public void Only_the_time_to_live_changes_on_the_way()
    {
        (InetWire net, SerialWire line) = Router();
        Datagram[] there =
        [
            Datagram.Icmp(A, C, 8, 0, 5, 6, [1, 2, 3], ttl: 64), Datagram.Udp(A, C, 1000, 2000, [.. new byte[548]]),
            Datagram.Tcp(A, C, 1000, 23, 7, 0, 2, [], options: [2, 4, 2, 24]), Datagram.Icmp(A, C, 8, 0, 5, 6, [], ttl: 2),
        ];
        foreach (Datagram datagram in there)
        {
            line.Send(datagram);
            Datagram? passed = Hear(net, line, onLine: false);
            Assert.NotNull(passed);
            Assert.Equal(datagram.Ttl - 1, passed.Ttl);
            Assert.Equal((A, C, datagram.Protocol), (passed.From, passed.To, passed.Protocol));
            Assert.Equal(datagram.Body, passed.Body);
        }
        net.Send(Datagram.Udp(C, A, 2000, 1000, [9, 8]));
        Datagram? back = Hear(net, line, onLine: true);
        Assert.NotNull(back);
        Assert.Equal((C, A, 63), (back.From, back.To, back.Ttl));
        net.AssertAlive();
        line.AssertAlive();
    }

    /// <summary>The time is over, or there is no way: the sender hears it from the address that he can see.</summary>
    [Fact]
    public void Who_cannot_be_served_hears_why_but_never_about_an_error()
    {
        (InetWire net, SerialWire line) = Router();
        (Datagram Sent, int Type, int Code)[] fromLine =
        [
            (Datagram.Icmp(A, C, 8, 0, 5, 6, [], ttl: 1), 11, 0), (Datagram.Icmp(A, C, 8, 0, 5, 6, [], ttl: 0), 11, 0),
            (Datagram.Icmp(A, "10.18.0.254", 8, 0, 5, 6, []), 3, 13), (Datagram.Udp(A, "192.0.2.1", 5, 6, []), 3, 13),         // the gateway and the Internet
            (Datagram.Icmp(A, OfNet, 8, 0, 5, 6, []), 3, 1),                                                                   // the router has another address on this side
        ];
        foreach ((Datagram sent, int type, int code) in fromLine)
        {
            line.Send(sent);
            Datagram? answer = Hear(net, line, onLine: true);
            Assert.NotNull(answer);
            Assert.Equal((sent.To == OfNet ? OfNet : OfLine, A, type, code), (answer.From, answer.To, (int)answer.Body[0], (int)answer.Body[1]));
            Assert.Equal(sent.ToBytes()[..28], answer.Body[8..36]);
            Assert.Null(net.TryReceive(200_000));
        }
        net.Send(Datagram.Icmp(C, A, 8, 0, 5, 6, [], ttl: 1));
        Datagram? over = Hear(net, line, onLine: false);
        Assert.NotNull(over);
        Assert.Equal((OfNet, C, 11), (over.From, over.To, (int)over.Body[0]));

        line.Send(Datagram.Icmp(A, C, 11, 0, 0, 0, Datagram.Icmp(C, A, 8, 0, 1, 1, []).ToBytes(), ttl: 1));                    // an error about an error
        Assert.Null(Hear(net, line, onLine: true));
        line.Send(Datagram.Udp(A, C, 1, 2, [.. new byte[549]]));
        Datagram? tooLong = Hear(net, line, onLine: true);
        Assert.NotNull(tooLong);
        Assert.Equal((OfLine, 3, 4), (tooLong.From, (int)tooLong.Body[0], (int)tooLong.Body[1]));
    }

    [Fact]
    public void What_is_forged_or_for_everybody_is_not_passed_on()
    {
        (InetWire net, SerialWire line) = Router();
        foreach ((string from, string to) in ((string, string)[])[(C, "10.18.0.3"), (OfLine, C), ("192.0.2.1", C), ("127.0.0.1", C), ("10.18.1.0", C),
            (A, "10.18.0.255"), (A, "255.255.255.255"), (A, "127.0.0.1"), (A, "10.18.0.14"), (A, "224.0.0.1"), (A, "10.18.1.3")])
        {
            line.Send(Datagram.Icmp(from, to, 8, 0, 1, 2, [1]));
            Assert.Null(net.TryReceive(300_000));
            Assert.Null(line.TryReceive(300_000));
        }
        foreach ((string from, string to, int station) in ((string, string, int)[])[("10.18.0.3", A, 2), (A, A, 2), (OfLine, A, 2), ("192.0.2.1", A, 14), ("10.18.0.254", A, 14),
            (C, A, 14), (C, "10.18.1.3", 2), (C, "10.18.1.0", 2)])
        {
            net.Send(Datagram.Icmp(from, to, 8, 0, 1, 2, [1]), station);
            Assert.Null(net.TryReceive(300_000));
            Assert.Null(line.TryReceive(300_000));
        }
        net.Send(InetWire.Frame(Datagram.Icmp(C, A, 8, 0, 1, 2, [1]).ToBytes(), 2, 0));        // a frame for every station
        Assert.Null(net.TryReceive(300_000));
        Assert.Null(line.TryReceive(300_000));
        line.AssertAlive();
        net.AssertAlive();
    }

    /// <summary>The line is slow. What comes faster than it can carry is lost, and the router goes on living.</summary>
    [Fact]
    public void A_flood_from_the_network_does_not_stop_the_router()
    {
        (InetWire net, SerialWire line) = Router();
        for (int i = 0; i < 120; i++)
        {
            net.Send(Datagram.Udp(C, A, 1, 2, [.. new byte[500]]));
            line.TryFrame(20_000);
        }
        int came = 0;
        while (line.TryReceive(3_000_000) is not null)
        {
            came++;
        }
        Assert.InRange(came, 9, 100);
        net.AssertAlive();
        line.AssertAlive();
        Assert.Contains("TernDOS", line.System.Run("ver"));
    }

    [Fact]
    public void Without_the_line_the_sender_hears_that_there_is_no_way()
    {
        (InetWire net, SerialWire line) = Router();
        line.Cable.Plug = SerialPlug.None;
        line.System.Session.RunFor(40_000_000);
        while (net.TryReceive(100_000) is not null)
        {
        }
        net.Send(Datagram.Icmp(C, A, 8, 0, 1, 2, [1]));
        Datagram answer = net.Receive();
        Assert.Equal((OfNet, C, 3, 1), (answer.From, answer.To, (int)answer.Body[0], (int)answer.Body[1]));
    }
}
