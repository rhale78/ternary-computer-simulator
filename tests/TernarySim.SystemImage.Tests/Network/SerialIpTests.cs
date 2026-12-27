using System.Text.RegularExpressions;
using TernarySim.Machine;
using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Link;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>TCP/IP over the serial line: docs/spec/13-internet.md, "Over the serial line".</summary>
public sealed class SerialIpTests
{
    private const string One = "10.18.1.1";
    private const string Two = "10.18.1.2";

    /// <summary>The left one is switched on first, so it is side 1.</summary>
    private static LinkPair Pair((string Path, string Text)[] left, (string Path, string Text)[] right)
    {
        LinkPair pair = new(ShellSystem.Boot(left), ShellSystem.Boot(right));
        Assert.Contains("nobody has answered yet", pair.Left.Run("ipconfig /serial on"));
        pair.Left.Session.RunFor(15_000_000);
        pair.Right.Session.Type("ipconfig /serial on\n");
        pair.Expect(pair.Right, Two);
        return pair;
    }

    private static string Run(LinkPair pair, ShellSystem where, string command, long cycles = 2_000_000_000)
    {
        where.Session.Type("cls\n" + command + "\n");
        pair.RunUntil(() => where.Session.KeysWaiting == 0 && Regex.IsMatch(where.Screen, Regex.Escape(command) + @"[^\0]*\nC:\\[^\n]*>\s*$"), cycles);
        return where.Screen;
    }

    private static string Text(ShellSystem system, string path) => string.Concat(system.CheckedVolume().ReadFile(path).Select(c => (char)c));

    /// <summary>What the disk holds at this moment. The computer does not run meanwhile, so the line stays up.</summary>
    private static string TextNow(ShellSystem system, string path)
    {
        TfsVolume volume = TfsVolume.Open(system.Disk);
        Assert.Empty(volume.Check());
        return string.Concat(volume.ReadFile(path).Select((short c) => (char)c));
    }

    // ------------------------------------------------------------------------------------------ on and off

    [Fact]
    public void It_is_off_until_somebody_switches_it_on_and_says_what_it_does()
    {
        ShellSystem system = ShellSystem.Boot();
        SerialCable cable = LinkPair.CableOf(system);
        cable.Plug = SerialPlug.Cable;
        Assert.DoesNotContain("SERIAL", system.Run("ipconfig"));
        Assert.DoesNotContain("erial", system.Run("netstat"));
        system.Session.RunFor(20_000_000);
        Assert.False(cable.TryTakeSent(out _));
        Assert.Contains("serial line is not on", system.Run("ping 10.18.1.1"));

        Assert.Contains("nobody has answered yet", system.Run("ipconfig /serial on"));
        Assert.Matches(@"SERIAL\n\s+nobody answers", system.Run("ipconfig"));
        Assert.Contains("Serial line: on, nobody answers", system.Run("netstat"));
        Assert.Contains("nobody answers on the serial line", system.Run("ping 10.18.1.1"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("on already", system.Run("ipconfig /serial on"));

        Assert.Contains("off", system.Run("ipconfig /serial off"));
        Assert.DoesNotContain("SERIAL", system.Run("ipconfig"));
        Assert.Contains("off", system.Run("ipconfig /serial off"));
        Assert.Contains("IPCONFIG /SERIAL ON", system.Run("ipconfig /serial"));
        Assert.Contains("IPCONFIG /SERIAL ON", system.Run("ipconfig /x"));
    }

    [Fact]
    public void The_port_belongs_to_a_program_or_to_tcp_ip()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\HOLD.EXE", """
            #include <dos.h>
            int main(void) { return dos_open("COM1", O_RDWR) < 0 ? 1 : dos_sleep(5000); }
            """));
        LinkPair.CableOf(system).Plug = SerialPlug.Cable;
        system.Run("ipconfig /serial on");
        Assert.Contains("IPCONFIG /SERIAL OFF", system.Run("link test"));
        system.Run("ipconfig /serial off");
        system.Run(@"\t\hold &");
        system.Session.RunFor(1_000_000);
        Assert.Contains("HOLD has the serial port", system.Run("ipconfig /serial on"));
        system.Session.RunFor(30_000_000);
        system.Session.Type("\n");                               // the shell says that HOLD has ended
        system.Session.RunFor(2_000_000);
        Assert.Contains("nobody has answered yet", system.Run("ipconfig /serial on"));
    }

    [Fact]
    public void A_plug_that_sends_everything_back_is_no_other_computer()
    {
        ShellSystem system = ShellSystem.Boot();
        LinkPair.CableOf(system).Plug = SerialPlug.Loopback;
        system.Run("ipconfig /serial on");
        system.Session.RunFor(30_000_000);
        Assert.Matches(@"SERIAL\n\s+nobody answers", system.Run("ipconfig"));
    }

    // ------------------------------------------------------------------------------------------ two computers and one cable

    [Fact]
    public void Two_computers_find_each_other_and_answer()
    {
        LinkPair pair = Pair([], []);
        Assert.Matches(@"SERIAL\n\s+Address\s+10\.18\.1\.1\n\s+Mask\s+255\.255\.255\.252\n\s+Other side\s+10\.18\.1\.2\n", Run(pair, pair.Left, "ipconfig"));
        Assert.Contains("Serial line: 10.18.1.1 talks with 10.18.1.2", Run(pair, pair.Left, "netstat"));
        Assert.Contains("2 sent, 2 answered", Run(pair, pair.Left, "ping 10.18.1.2 2"));
        Assert.Contains("2 sent, 2 answered", Run(pair, pair.Right, "ping 10.18.1.1 2"));
        Assert.Contains("1 sent, 1 answered", Run(pair, pair.Right, "ping 10.18.1.2 1"));           // itself
        Assert.Contains("nobody has that address", Run(pair, pair.Left, "ping 10.18.1.3 1"));

        // The other side is switched off, and later comes back: who stayed keeps the address.
        Run(pair, pair.Right, "ipconfig /serial off");
        pair.RunUntil(() => pair.Left.Session.Computer.Cpu.Cycles > 0 && Run(pair, pair.Left, "ipconfig").Contains("nobody answers"), 100_000_000);
        pair.Right.Session.Type("cls\nipconfig /serial on\n");
        pair.Expect(pair.Right, Two);
        Assert.Contains("1 sent, 1 answered", Run(pair, pair.Right, "ping 10.18.1.1 1"));
    }

    private static readonly string Poem = string.Concat(Enumerable.Range(1, 200).Select(i => $"Line {i} of the poem.\n"));

    [Fact]
    public void Ftp_and_telnet_work_over_the_cable_alone()
    {
        LinkPair pair = Pair([(@"C:\W\POEM.TXT", Poem)], [(@"C:\T\MINE.TXT", "mine\n")]);
        pair.Left.Session.Type("cls\nftpd c:\\w /w\n");
        pair.Expect(pair.Left, "Ctrl+C ends it");
        Assert.Contains(One, pair.Left.Screen);
        ShellSystem client = pair.Right;
        client.Session.Type("cd \\t\nftp 10.18.1.1\n");
        pair.Expect(client, "ftp>");
        client.Session.Type("get POEM.TXT\n");
        pair.Expect(client, "C:\\T\\POEM.TXT, " + Poem.Length + " trytes", 1_000_000_000);
        client.Session.Type("put MINE.TXT\n");
        pair.Expect(client, "6 bytes sent", 1_000_000_000);
        client.Session.Type("quit\n");
        pair.Expect(client, "221 ");
        pair.RunUntil(() => client.Session.KeysWaiting == 0 && client.Screen.TrimEnd().EndsWith("C:\\T>", StringComparison.Ordinal));
        long later = pair.Left.Session.Computer.Cpu.Cycles + 30_000_000;      // the disk; both run, or the line would be down
        pair.RunUntil(() => pair.Left.Session.Computer.Cpu.Cycles > later);
        pair.Left.Session.Press('C', ctrl: true);
        // 2026-12-26: nobody runs alone here. CheckedVolume lets one computer run for four seconds, and five without a hello bring the line down. It is up again after 24 ms, but not always, and then TELNET failed.
        later = pair.Left.Session.Computer.Cpu.Cycles + 25_000_000;
        pair.RunUntil(() => pair.Left.Session.Computer.Cpu.Cycles > later);
        Assert.Equal(Poem, TextNow(client, @"C:\T\POEM.TXT"));
        Assert.Equal("mine\n", TextNow(pair.Left, @"C:\W\MINE.TXT"));

        pair.Left.Session.Type("cls\ntelnetd\n");
        pair.Expect(pair.Left, ", port 23: ");                               // not "Ctrl+C ends it", which FTPD has said too
        Assert.Contains(One + ", port 23", pair.Left.Screen);
        client.Session.Type("cls\ntelnet 10.18.1.1\n");
        pair.Expect(client, "EXIT ends it.\nC:\\");
        client.Session.Type("type \\w\\mine.txt\n");
        pair.Expect(client, "mine\n");
        client.Session.Type("exit\n");
        pair.Expect(client, "The other side has closed the connection");
    }

    private const string Get = """
        #include <stdio.h>
        #include <string.h>
        #include <dos.h>
        #include <inet.h>
        static struct tcp t;
        static char b[600];
        int main(int argc, char **argv)
        {
            char ip[4];
            int n, all = 0, start = dos_millis();
            FILE *f = fopen("C:\\T\\OUT.TXT", "w");
            inet_address(argv[1], ip);
            n = tcp_connect(&t, ip, 80, 60000);
            if (n < 0) { printf("no connection: %s\n", inet_error(n)); return 1; }
            tcp_puts(&t, "GET /POEM.TXT HTTP/1.0\r\n\r\n");
            while ((n = tcp_read(&t, b, 600)) > 0) { fwrite(b, 1, n, f); all += n; }
            fclose(f);
            printf("end %d after %d bytes, %d ms\n", n, all, dos_millis() - start);
            return 0;
        }
        """;

    /// <summary>Lost, changed and doubled characters, in both directions: TCP notices and sends again.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(700)]
    public void Httpd_serves_over_a_line_good_or_bad(int often)
    {
        LinkPair pair = Pair([(@"C:\W\POEM.TXT", Poem)], [(@"C:\T\GET.EXE", Get)]);
        pair.Left.Session.Type("cls\nhttpd c:\\w\n");
        pair.Expect(pair.Left, "Ctrl+C ends it");
        Assert.Contains("http://10.18.1.1/", pair.Left.Screen);
        Random random = new(5);
        if (often > 0)
        {
            pair.Disturb = trits => random.Next(often) != 0 ? trits : random.Next(3) switch { 0 => null, 1 => trits + 27, _ => SerialCable.Frame((short)random.Next(-9841, 9842)) };
        }
        string text = Run(pair, pair.Right, @"\t\get 10.18.1.1", 4_000_000_000);
        Assert.Contains("end 0 after", text);
        Assert.EndsWith("\n\n" + Poem, Text(pair.Right, @"C:\T\OUT.TXT").Replace("\r", ""));
        if (often == 0)
        {
            int ms = int.Parse(Regex.Match(text, @"(\d+) ms").Groups[1].Value);
            Assert.InRange(ms, 1, 4000);
        }
    }

    // ------------------------------------------------------------------------------------------ whatever may come

    private static int Strange(ShellSystem system) => int.Parse(Regex.Match(system.Run("netstat"), @"(\d+) with an address that cannot be true").Groups[1].Value);

    [Fact]
    public void Only_the_other_side_is_heard_and_only_for_this_computer()
    {
        SerialWire wire = SerialWire.Connected(ShellSystem.Boot());
        wire.AssertAlive();
        (string From, string To)[] wrong =
        [
            ("10.18.1.2", "10.18.1.2"), ("10.18.1.3", "10.18.1.2"), ("10.18.1.0", "10.18.1.2"), ("127.0.0.1", "10.18.1.2"), ("10.18.0.14", "10.18.1.2"), ("10.18.0.254", "10.18.1.2"), ("192.0.2.1", "10.18.1.2"), ("0.0.0.0", "10.18.1.2"),
            ("10.18.1.1", "10.18.1.1"), ("10.18.1.1", "10.18.1.3"), ("10.18.1.1", "127.0.0.1"), ("10.18.1.1", "255.255.255.255"), ("10.18.1.1", "10.18.0.254"), ("10.18.1.1", "192.0.2.1"), ("10.18.1.1", "10.18.0.255"),
        ];
        foreach ((string from, string to) in wrong)
        {
            wire.Send(Datagram.Icmp(from, to, 8, 0, 1, 2, [1, 2, 3]));
            Datagram? answer = wire.TryReceive(2_000_000);
            Assert.True(answer is null, $"{from} to {to} was answered");
        }
        wire.AssertAlive();
        Assert.Equal(wrong.Length, Strange(wire.System));
    }

    /// <summary>The other side may be a router. It is believed for the stations as long as we have no other way to them (2026-12-26).</summary>
    [Fact]
    public void A_station_behind_the_other_side_is_heard_only_without_a_network_of_our_own()
    {
        SerialWire wire = SerialWire.Connected(ShellSystem.Boot());
        Datagram question = Datagram.Icmp("10.18.0.3", Two, 8, 0, 1, 2, [1, 2, 3]);
        wire.Send(question);
        Datagram? answer = wire.TryReceive();
        Assert.NotNull(answer);
        Assert.Equal((Two, "10.18.0.3", 0), (answer.From, answer.To, (int)answer.Body[0]));
        NetworkGroup.CableOf(wire.System).Station = 1;
        wire.System.Session.RunFor(1_000_000);
        wire.Send(question);
        Assert.Null(wire.TryReceive());
        Assert.Equal(1, Strange(wire.System));
    }

    /// <summary>The network cannot pretend to be the line, and nothing for the line goes out to the network.</summary>
    [Fact]
    public void The_network_and_the_line_are_kept_apart()
    {
        ShellSystem system = ShellSystem.Boot();
        InetWire net = new(system);
        SerialWire line = SerialWire.Connected(system);
        foreach (int station in (int[])[2, 14])
        {
            foreach ((string from, string to) in ((string, string)[])[(One, InetWire.Machine), (One, Two), (InetWire.Peer, Two)])
            {
                net.Send(Datagram.Icmp(from, to, 8, 0, 1, 2, [1]), station);
                system.Session.RunFor(500_000);
            }
        }
        Assert.Null(net.TryReceive(3_000_000));
        Assert.Null(line.TryReceive(3_000_000));
        net.AssertAlive();
        line.AssertAlive();
        Assert.Equal(6, Strange(system));
        // Also when nobody answers any more, or when it is off, the gateway does not hear of these addresses.
        system.Session.RunFor(40_000_000);
        Assert.Contains("nobody answers on the serial line", system.Run("ping 10.18.1.1 1"), StringComparison.OrdinalIgnoreCase);
        system.Run("ipconfig /serial off");
        system.Run("ping 10.18.1.1 1");
        Assert.Null(net.TryReceive(1_000_000));
    }

    [Fact]
    public void Nonsense_on_the_line_does_no_harm()
    {
        SerialWire wire = SerialWire.Connected(ShellSystem.Boot());
        Random random = new(3);
        short[] good = Core.Binary.Codings.ToPacked(Datagram.Icmp(One, Two, 8, 0, 1, 2, [1, 2, 3]).ToBytes());

        // A frame that never ends
        wire.Raw(SerialWire.Mark);
        for (int i = 0; i < 40; i++)
        {
            wire.Raw([.. Enumerable.Repeat((short)5, 100)]);
            wire.System.Session.RunFor(100_000);
        }
        // It ends at the next mark, and what follows is heard.
        wire.AssertAlive();

        // The other side stops in the middle, and begins again.
        wire.Raw([SerialWire.Mark, .. good[..5]]);
        wire.System.Session.RunFor(5_000_000);
        wire.AssertAlive();

        // Marks only, empty frames, hellos that are too short or too long, or whose sum is wrong
        wire.Raw([.. Enumerable.Repeat(SerialWire.Mark, 200)]);
        short[] hello = SerialWire.HelloFrame(1, 2, 3, 4);
        wire.Send(hello[..1]);
        wire.Send(hello[..5]);
        wire.Send([.. hello, 1]);
        wire.Send([.. hello[..5], (short)(hello[5] + 1)]);
        wire.Send([SerialWire.Hello, -1, -1, -1, -1, -4]);
        wire.AssertAlive();

        // One character twice, or one missing: no answer, and no harm to the next frame.
        for (int k = 0; k < good.Length; k++)
        {
            wire.Send([.. good[..k], good[k], .. good[k..]]);
            wire.Send([.. good[..k], .. good[(k + 1)..]]);
            Assert.Null(wire.TryReceive(300_000));
        }
        wire.AssertAlive();

        for (int i = 0; i < 60; i++)
        {
            wire.Send([.. Enumerable.Range(0, random.Next(1, 400)).Select(_ => (short)random.Next(-9841, 9842))]);
            short[] near = [.. good];
            near[random.Next(near.Length)] = (short)random.Next(-9841, 9842);
            wire.Send(near);
            wire.System.Session.RunFor(400_000);
        }
        wire.System.Session.RunFor(5_000_000);
        wire.SayHello(5000, 77, 0, 0);                       // whatever that did to the link, it comes back
        short[] last = wire.NextHello();
        wire.SayHello(5000, 77, last[1], last[2]);
        last = wire.NextHello();
        wire.SayHello(5000, 77, last[1], last[2]);
        wire.System.Session.RunFor(500_000);
        wire.AssertAlive();
        Assert.Contains("TernDOS", wire.System.Run("ver"));
    }

    private const string Flood = """
        #include <stdio.h>
        #include <stdlib.h>
        #include <dos.h>
        #include <inet.h>
        int main(int argc, char **argv)
        {
            static struct inetmsg m;
            static char ip[4] = { 10, 18, 1, 1 };
            int h = dos_inetopen(INET_UDP, 5000, NULL, 0);
            int result = 0, i;
            for (i = 0; i < atoi(argv[1]) && result == 0; i++) {
                for (int j = 0; j < 4; j++) m.ip[j] = ip[j];
                m.port = 6000;
                m.length = 500;
                m.data[0] = i % 256;
                result = dos_inetsend(h, &m);
            }
            printf("sent %d, result %d\n", i, result);
            return 0;
        }
        """;

    /// <summary>A program that sends faster than the line waits, and takes nothing away from the network.</summary>
    [Fact]
    public void A_full_queue_makes_the_sender_wait_and_loses_nothing()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\FLOOD.EXE", Flood));
        InetWire net = new(system);
        SerialWire wire = SerialWire.Connected(system);
        system.Session.Type("\\t\\flood 40\n");
        List<int> numbers = [];
        while (wire.TryReceive(6_000_000) is Datagram datagram)
        {
            Assert.Equal((17, Two, One, 508), (datagram.Protocol, datagram.From, datagram.To, datagram.Body.Length));
            numbers.Add(datagram.Body[8]);
            if (numbers.Count == 5)
            {
                net.AssertAlive();
            }
        }
        Assert.Equal(Enumerable.Range(0, 40), numbers);
        Assert.Contains("sent 40, result 0", system.Screen);
    }

    [Fact]
    public void A_program_that_waits_for_the_line_can_be_stopped_and_one_whose_line_goes_away_hears_of_it()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\FLOOD.EXE", Flood));
        SerialWire wire = SerialWire.Connected(system);
        system.Session.Type("\\t\\flood 400\n");
        system.Session.RunFor(4_000_000);
        system.Session.Press('C', ctrl: true);
        system.Session.RunFor(2_000_000);
        Assert.EndsWith("C:\\>", system.Screen.TrimEnd());
        Assert.DoesNotContain("result", system.Screen);
        wire.AssertAlive();

        system.Session.Type("cls\n\\t\\flood 400\n");
        system.Session.RunFor(2_000_000);
        wire.Cable.Plug = SerialPlug.None;
        system.Session.RunFor(60_000_000);
        Assert.Matches(@"sent \d+, result -1\n", system.Screen);
    }
}
