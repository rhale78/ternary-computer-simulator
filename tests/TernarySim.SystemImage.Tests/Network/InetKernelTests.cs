using System.Text.Json;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>os/kernel/inet.c: what the machine does with datagrams, above all with those that somebody has damaged on purpose.</summary>
public sealed class InetKernelTests
{
    private const string Head = """
        #include <stdio.h>
        #include <string.h>
        #include <dos.h>
        static struct inetmsg m;
        static char self[4] = { 127, 0, 0, 1 }, peer[4] = { 10, 18, 0, 2 }, me[4] = { 10, 18, 0, 1 };

        """;

    private static InetWire Boot(params (string Name, string Body)[] programs)
    {
        return new InetWire(ShellSystem.Boot([.. programs.Select(p => ($@"C:\T\{p.Name}.EXE", Head + p.Body))]));
    }

    [Fact]
    public void An_echo_comes_back()
    {
        InetWire wire = Boot();
        foreach (JsonElement item in InetCases.All("good").Where(i => i.TryGetProperty("icmp", out JsonElement icmp) && icmp.GetProperty("type").GetInt32() == 8))
        {
            wire.Send(InetCases.Bytes(item));
            Datagram answer = wire.Receive();
            byte[] expected = InetCases.Bytes(item, "payload");
            Assert.Equal((1, InetWire.Machine, InetWire.Peer, 64), (answer.Protocol, answer.From, answer.To, answer.Ttl));
            Assert.Equal(0, answer.Body[0]);
            Assert.Equal(expected[4..], answer.Body[4..]);
        }
    }

    [Fact]
    public void Damaged_datagrams_get_no_answer_and_do_no_harm()
    {
        InetWire wire = Boot();
        foreach (JsonElement item in InetCases.All("dropped"))
        {
            wire.Send(InetCases.Bytes(item));
            Assert.True(wire.TryReceive(300_000) is null, item.GetProperty("name").GetString());
        }
        wire.AssertAlive();
    }

    [Fact]
    public void Too_long_ones_are_told_the_right_size()
    {
        InetWire wire = Boot();
        foreach (JsonElement item in InetCases.All("tooLong"))
        {
            byte[] sent = InetCases.Bytes(item);
            wire.Send(sent);
            Datagram answer = wire.Receive();
            Assert.Equal((1, 3, 4, 576), (answer.Protocol, answer.Body[0], answer.Body[1], answer.Get(6)));
            Assert.Equal(sent[..28], answer.Body[8..]);
        }
        wire.AssertAlive();
    }

    [Fact]
    public void Nobody_there()
    {
        InetWire wire = Boot();
        Datagram udp = Datagram.Udp(InetWire.Peer, InetWire.Machine, 5000, 6000, [1, 2, 3, 4, 5]);
        wire.Send(udp);
        Datagram answer = wire.Receive();
        Assert.Equal((1, 3, 3, InetWire.Peer), (answer.Protocol, answer.Body[0], answer.Body[1], answer.To));
        Assert.Equal(udp.ToBytes()[..28], answer.Body[8..]);

        wire.Send(new Datagram(InetWire.Peer, InetWire.Machine, 99, [1, 2, 3]));
        answer = wire.Receive();
        Assert.Equal((1, 3, 2, 8 + 23), (answer.Protocol, answer.Body[0], answer.Body[1], answer.Body.Length));

        // from outside, through the gateway
        wire.Send(udp with { From = "93.184.216.34", Protocol = 99 }, from: 14);
        answer = wire.Receive();
        Assert.Equal((1, 3, 2, "93.184.216.34"), (answer.Protocol, answer.Body[0], answer.Body[1], answer.To));

        // an error, and an answer that nobody has asked for, are never answered
        foreach (string name in new[] { "echo reply", "time exceeded", "port unreachable", "administratively prohibited" })
        {
            byte[] bytes = InetCases.Bytes(InetCases.Good(name));
            Datagram again = new(InetWire.Peer, InetWire.Machine, 1, bytes[20..]);
            wire.Send(again);
        }
        Assert.Null(wire.TryReceive());
    }

    [Fact]
    public void A_segment_for_nobody_is_reset()
    {
        InetWire wire = Boot();
        (int Flags, uint Sequence, uint Acknowledgement, int Data)[] cases =
        [
            (2, 0xffffffff, 0, 0), (16, 5, 0x80000000, 0), (24, 5, 77, 9), (1, 0xfffffff0, 0, 20), (0, 9, 9, 0), (18, 1, 2, 0), (17, 8, 8, 8), (63 - 4, 1, 1, 1),
        ];
        foreach ((int flags, uint sequence, uint acknowledgement, int data) in cases)
        {
            wire.Send(Datagram.Tcp(InetWire.Peer, InetWire.Machine, 40000, 80, sequence, acknowledgement, flags, new byte[data]));
            Datagram answer = wire.Receive();
            Assert.Equal((6, InetWire.Peer, 80, 40000, 20), (answer.Protocol, answer.To, answer.Get(0), answer.Get(2), answer.Body.Length));
            if ((flags & 16) != 0)
            {
                Assert.Equal((4, acknowledgement), (answer.Flags, answer.Get4(4)));
            }
            else
            {
                uint length = (uint)data + (uint)(flags & 1) + (uint)((flags >> 1) & 1);
                Assert.Equal((20, 0u, sequence + length), (answer.Flags, answer.Get4(4), answer.Get4(8)));
            }
        }
        wire.Send(Datagram.Tcp(InetWire.Peer, InetWire.Machine, 40000, 80, 1, 2, 4, []));
        wire.Send(Datagram.Tcp(InetWire.Peer, InetWire.Machine, 40000, 80, 1, 2, 20, []));
        Assert.Null(wire.TryReceive());
    }

    [Fact]
    public void Addresses_that_cannot_be_true_and_questions_to_everybody()
    {
        InetWire wire = Boot();
        Datagram echo = Datagram.Icmp(InetWire.Peer, InetWire.Machine, 8, 0, 1, 1, []);
        foreach ((string from, int station) in new[] { ("10.18.0.3", 2), ("8.8.8.8", 2), ("127.0.0.1", 2), ("10.18.0.1", 1), ("0.0.0.0", 14), ("255.255.255.255", 14), ("10.18.0.2", 14), ("10.18.0.255", 0), ("224.0.0.1", 14), ("10.18.0.1", 14) })
        {
            wire.Send(echo with { From = from }, from: station);
        }
        foreach (string to in new[] { "10.18.0.2", "127.0.0.1", "8.8.8.8", "0.0.0.0", "10.18.0.0", "224.0.0.1" })
        {
            wire.Send(echo with { To = to });
        }
        foreach (string to in new[] { "10.18.0.255", "255.255.255.255" })
        {
            wire.Send(echo with { To = to }, to: 0);
            wire.Send(echo with { To = to, Protocol = 99 }, to: 0);
            wire.Send(Datagram.Udp(InetWire.Peer, to, 1, 2, []), to: 0);
            wire.Send(Datagram.Tcp(InetWire.Peer, to, 1, 2, 0, 0, 2, []), to: 0);
        }
        Assert.Null(wire.TryReceive());
        wire.AssertAlive();
    }

    /// <summary>Frames of port 4 that are no packing at all, and pieces of good datagrams with some trytes changed.</summary>
    [Fact]
    public void Random_frames_do_no_harm()
    {
        InetWire wire = Boot(("U", """
            int main(void) {
                int u = dos_inetopen(INET_UDP, 4000, NULL, 0), t = dos_inetopen(INET_TCP, 80, NULL, 0), count = 0;
                dos_inetstate(t, TCP_LISTEN);
                printf("open\n");
                while (1) {
                    if (dos_inetrecv(u, &m, 100) == 1) count++;
                    if (m.length < 0 || m.length > INET_DATA) printf("length!\n");
                    if (dos_inetrecv(t, &m, 0) == 1 && m.length < 20) printf("length!\n");
                }
                return 0;
            }
            """));
        wire.System.Session.Type("\\t\\u\n");
        wire.System.Expect("open");
        Random random = new(18);
        byte[][] good = [.. InetCases.All("good").Concat(InetCases.All("dropped")).Concat(InetCases.All("tooLong")).Select(i => InetCases.Bytes(i))];
        for (int i = 0; i < 1500; i++)
        {
            short[] frame;
            if (i % 3 == 0)
            {
                frame = [1, 2, 4, 4, .. Enumerable.Range(0, random.Next(360)).Select(_ => (short)random.Next(-9841, 9842))];
            }
            else
            {
                byte[] bytes = [.. good[random.Next(good.Length)]];
                if (i % 3 == 1 && bytes.Length > 0)
                {
                    for (int k = random.Next(4); k >= 0; k--)
                    {
                        bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
                    }
                    if (bytes.Length >= 20)
                    {
                        // a right sum, so that the damage gets further
                        Datagram whole = new(InetWire.Peer, InetWire.Machine, bytes[9], bytes[20..]);
                        byte[] again = whole.ToBytes();
                        again.AsSpan(0, 12).CopyTo(bytes);
                        again.AsSpan(12, 8).CopyTo(bytes.AsSpan(12));
                    }
                }
                frame = InetWire.Frame(bytes, 2, 1);
                if (i % 3 == 2)
                {
                    frame = InetWire.WithCheck(frame[..random.Next(1, frame.Length)]);
                }
                else
                {
                    frame = frame[..^1];
                }
            }
            wire.Send(i % 3 == 2 ? frame : InetWire.WithCheck(frame));
            wire.System.Session.RunFor(random.Next(60_000));
            while (NetworkGroup.CableOf(wire.System).TryTakeSent(out _))
            {
            }
        }
        wire.AssertAlive();
        Assert.DoesNotContain("length!", wire.System.Screen);
        Assert.DoesNotContain("PANIC", wire.System.Session.Log);
    }

    /// <summary>Frames as fast as the wire takes them. A program that computes must still get a fair part of the time.</summary>
    [Fact]
    public void A_flood_does_not_stop_the_computer()
    {
        const string Work = """
            int main(void) {
                int x = 1, t = dos_millis();
                for (int i = 0; i < 300000; i++) x = x * 7 + i;
                printf("%d worked %d\n", x, dos_millis() - t);
                return 0;
            }
            """;
        InetWire wire = Boot(("W", Work));
        long Measure(bool flood)
        {
            wire.System.Session.Type("cls\n\\t\\w\n");
            byte[] echo = Datagram.Icmp(InetWire.Peer, InetWire.Machine, 8, 0, 1, 1, new byte[500]).ToBytes();
            short[] frame = InetWire.Frame(echo, 2, 1);
            for (long cycles = 0; cycles < 400_000_000; cycles += 20_000)
            {
                while (flood && NetworkGroup.CableOf(wire.System).Waiting < 9)
                {
                    wire.Send(frame);
                }
                wire.System.Session.RunFor(20_000);
                while (NetworkGroup.CableOf(wire.System).TryTakeSent(out _))
                {
                }
                int at = wire.System.Screen.IndexOf("worked ", StringComparison.Ordinal);
                if (at >= 0 && wire.System.Screen.TrimEnd().EndsWith('>'))
                {
                    return long.Parse(wire.System.Screen[(at + 7)..].Split('\n')[0]);
                }
            }
            Assert.Fail("The program did not end.\n" + wire.System.Screen);
            return 0;
        }

        long alone = Measure(false);
        long flooded = Measure(true);
        Assert.True(flooded < alone * 5, $"{alone} ms alone, {flooded} ms in the flood");
        wire.AssertAlive();
    }

    [Fact]
    public void Datagrams_go_to_the_program_that_has_the_port()
    {
        InetWire wire = Boot(("U", """
            int main(void) {
                int h = dos_inetopen(INET_UDP, 4000, NULL, 0);
                printf("open %d\n", h > 0);
                for (int i = 0; i < 4; i++) {
                    if (dos_inetrecv(h, &m, -1) != 1) return 1;
                    printf("%d.%d.%d.%d:%d error %d ttl %d, %d bytes", m.ip[0], m.ip[1], m.ip[2], m.ip[3], m.port, m.error, m.ttl, m.length);
                    printf(" %d..%d\n", m.data[0], m.data[m.length - 1]);
                    if (i == 0) {
                        memcpy(m.data, "answer", 6);
                        m.length = 6;
                        m.ttl = 9;
                        printf("sent %d\n", dos_inetsend(h, &m));
                    }
                }
                return 0;
            }
            """));
        wire.System.Session.Type("\\t\\u\n");
        wire.System.Expect("open 1");
        byte[] data = [.. Enumerable.Range(0, 548).Select(i => (byte)(255 - i))];
        wire.Send(Datagram.Udp(InetWire.Peer, InetWire.Machine, 65535, 4000, data));
        wire.System.Expect("10.18.0.2:65535 error 0 ttl 64, 548 bytes 255..220");
        Datagram answer = wire.Receive();
        Assert.Equal((17, 4000, 65535, 9), (answer.Protocol, answer.Get(0), answer.Get(2), answer.Ttl));
        Assert.Equal("answer"u8.ToArray(), answer.Body[8..]);
        wire.System.Expect("sent 0");

        wire.Send(Datagram.Udp("93.184.216.34", InetWire.Machine, 53, 4000, [1]), from: 14);
        wire.System.Expect("93.184.216.34:53 error 0 ttl 64, 1 bytes 1..1");
        wire.Send(Datagram.Udp(InetWire.Peer, "10.18.0.255", 7, 4000, [2]), to: 0);
        wire.System.Expect("10.18.0.2:7 error 0 ttl 64, 1 bytes 2..2");

        byte[] quoted = Datagram.Udp(InetWire.Machine, "93.184.216.34", 4000, 99, [1, 2, 3]).ToBytes()[..28];
        wire.Send(Datagram.Icmp(InetWire.Gateway, InetWire.Machine, 3, 13, 0, 0, quoted), from: 14);
        wire.System.Expect("10.18.0.254:99 error 781 ttl 64, 28 bytes 69..");
    }

    [Fact]
    public void An_error_about_something_else_reaches_nobody()
    {
        InetWire wire = Boot(("U", """
            int main(void) {
                int h = dos_inetopen(INET_UDP, 4000, NULL, 0);
                printf("open\n");
                printf("came %d\n", dos_inetrecv(h, &m, 2000));
                return 0;
            }
            """));
        wire.System.Session.Type("\\t\\u\n");
        wire.System.Expect("open");
        byte[] quoted = Datagram.Udp(InetWire.Machine, InetWire.Peer, 4000, 99, [1, 2, 3]).ToBytes();
        byte[][] wrong =
        [
            quoted[..27], quoted[..20], [], [.. quoted[..12], 10, 18, 0, 3, .. quoted[16..]], [0x46, .. quoted[1..28]], [0x4f, .. quoted[1..]], [0x65, .. quoted[1..]],
            Datagram.Udp(InetWire.Machine, InetWire.Peer, 4001, 99, [1, 2, 3]).ToBytes(), [.. quoted[..9], 6, .. quoted[10..]],
        ];
        foreach (byte[] quote in wrong)
        {
            wire.Send(Datagram.Icmp(InetWire.Peer, InetWire.Machine, 3, 3, 0, 0, quote));
        }
        wire.System.Expect("came 0");
    }

    /// <summary>
    /// The other side remembers a connection for a while. If the next one had the same port, its SYN would look like an old one
    /// half of the time, and the program would wait in vain. A computer remembers at most 27.
    /// </summary>
    [Fact]
    public void A_free_port_is_not_one_that_was_used_a_moment_ago()
    {
        InetWire wire = Boot(("P", """
            static int last[27];
            int main(void) {
                int again = 0;
                for (int i = 0; i < 4000; i++) {
                    struct inetport p;
                    int h = dos_inetopen(INET_UDP, 0, NULL, 0);
                    dos_inetinfo(INET_PORTS, 0, &p);
                    for (int k = 0; k < 27; k++) again += last[k] == p.port;
                    last[i % 27] = p.port;
                    dos_close(h);
                }
                printf("%d again\n", again);
                return 0;
            }
            """));
        wire.System.Session.Type("\\t\\p\n");
        wire.System.Expect(" again");
        Assert.Contains("\n0 again", wire.System.Screen);
    }

    /// <summary>Two computers must never keep each other busy with complaints about complaints.</summary>
    [Theory]
    [InlineData(3)]
    [InlineData(11)]
    [InlineData(12)]
    public void An_error_never_gets_an_error_back(int type)
    {
        InetWire wire = Boot();
        wire.Send(Datagram.Icmp(InetWire.Peer, InetWire.Machine, type, 0, 0, 0, new byte[560]));
        Assert.Null(wire.TryReceive());
        wire.AssertAlive();
    }

    /// <summary>Nine wait at a port, and the ports that nobody reads leave room for the others.</summary>
    [Fact]
    public void Queues_have_an_end()
    {
        InetWire wire = Boot(("U", """
            int main(void) {
                int h[12], n = 0;
                for (int i = 0; i < 12; i++) h[i] = dos_inetopen(INET_UDP, 4000 + i, NULL, 0);
                printf("open\n");
                dos_sleep(4000);
                for (int i = 0; i < 12; i++) {
                    for (n = 0; dos_inetrecv(h[i], &m, 0) == 1; n++);
                    printf("%d ", n);
                }
                printf("fetched\n");
                return 0;
            }
            """));
        wire.System.Session.Type("\\t\\u\n");
        wire.System.Expect("open");
        for (int port = 0; port < 12; port++)
        {
            for (int i = 0; i < 15; i++)
            {
                wire.Send(Datagram.Udp(InetWire.Peer, InetWire.Machine, 1, 4000 + port, new byte[500]));
                wire.System.Session.RunFor(40_000);
            }
        }
        wire.AssertAlive();
        wire.System.Expect("fetched");
        string line = wire.System.Screen.Split('\n').Single(l => l.Contains("fetched"));
        int[] counts = [.. line.Split(' ')[..12].Select(int.Parse)];
        Assert.Equal(9, counts[0]);
        Assert.All(counts, count => Assert.InRange(count, 1, 9));
    }

    [Fact]
    public void What_programs_may_not_do()
    {
        InetWire wire = Boot(("BAD", """
            #define SAY(x) printf("%d ", x)
            int main(void) {
                static char wrong[4] = { 1, 2, 3, 256 };
                int h, t;
                SAY(dos_inetopen(5, 0, NULL, 0));
                SAY(dos_inetopen(INET_UDP, -1, NULL, 0));
                SAY(dos_inetopen(INET_UDP, 65536, NULL, 0));
                SAY(dos_inetopen(INET_UDP, 1, (char *)-800000, 1));
                SAY(dos_inetopen(INET_UDP, 1, peer, 65536));
                SAY(dos_inetopen(INET_TCP, 0, wrong, 5));
                SAY(dos_netopen(4));
                printf("\n");
                h = dos_inetopen(INET_UDP, 4000, NULL, 0);
                SAY(dos_inetopen(INET_UDP, 4000, NULL, 0));
                t = dos_inetopen(INET_TCP, 4000, NULL, 0);
                SAY(t > 0);
                SAY(dos_read(h, m.data, 5));
                SAY(dos_write(h, m.data, 5));
                SAY(dos_netsend(h, (struct netmsg *)&m));
                SAY(dos_inetsend(0, &m));
                SAY(dos_inetsend(h, (struct inetmsg *)0));
                SAY(dos_inetsend(h, (struct inetmsg *)-700000));
                SAY(dos_inetrecv(h, (struct inetmsg *)-700000, 0));
                SAY(dos_inetinfo(INET_COUNTS, 0, (void *)-700000));
                SAY(dos_inetinfo(INET_PORTS, -1, &m));
                SAY(dos_inetinfo(7, 0, &m));
                SAY(dos_inetstate(h, TCP_LISTEN));
                SAY(dos_inetstate(t, 11));
                printf("\n");
                memcpy(m.ip, peer, 4);
                m.port = 9;
                m.length = 549; SAY(dos_inetsend(h, &m));
                m.length = -1; SAY(dos_inetsend(h, &m));
                m.length = 5;
                m.data[2] = 256; SAY(dos_inetsend(h, &m));
                m.data[2] = -1; SAY(dos_inetsend(h, &m));
                m.data[2] = 0;
                m.port = 0; SAY(dos_inetsend(h, &m));
                m.port = 65536; SAY(dos_inetsend(h, &m));
                m.port = 9;
                m.ttl = 256; SAY(dos_inetsend(h, &m));
                m.ttl = 0;
                m.ip[1] = 256; SAY(dos_inetsend(h, &m));
                m.ip[1] = 18;
                m.ip[3] = 77; SAY(dos_inetsend(h, &m));
                m.ip[3] = 2;
                m.length = 19; SAY(dos_inetsend(t, &m));
                m.length = 20; SAY(dos_inetsend(t, &m));
                m.data[12] = 96; SAY(dos_inetsend(t, &m));
                printf("\n");
                m.length = 5; SAY(dos_inetsend(h, &m));
                return 0;
            }
            """));
        string shown = wire.System.Run(@"\t\bad");
        Assert.Equal("-13 -13 -13 -13 -13 -13 -13\n-3 1 -5 -5 -4 -4 -13 -13 -13 -13 -13 -13 -13 -13\n-13 -13 -13 -13 -13 -13 -13 -13 -2 -13 -13 -13\n0",
            string.Join('\n', shown.Split('\n').Select(l => l.TrimEnd())));
        Assert.Equal(17, wire.Receive().Protocol);
        Assert.Null(wire.TryReceive());
    }

    [Fact]
    public void Without_a_cable_the_computer_can_talk_to_itself()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\L.EXE", Head + """
            int main(void) {
                int a = dos_inetopen(INET_UDP, 4000, NULL, 0), b = dos_inetopen(INET_UDP, 0, NULL, 0), e = dos_inetopen(INET_ICMP, 0, NULL, 0);
                memcpy(m.ip, self, 4);
                m.port = 4000;
                m.length = 3;
                m.data[0] = 200;
                printf("%d ", dos_inetsend(b, &m));
                m.length = 0;
                printf("%d ", dos_inetrecv(a, &m, 1000));
                printf("%d %d ", m.length, m.data[0]);
                m.data[0] = 201;
                m.ip[3] = 77;
                printf("%d ", dos_inetsend(a, &m));
                printf("%d ", dos_inetrecv(b, &m, 1000));
                printf("%d.%d ", m.data[0], m.ip[0]);
                m.port = 9;
                printf("%d ", dos_inetsend(e, &m));
                printf("%d ", dos_inetrecv(e, &m, 1000));
                printf("%d %d ", m.port, m.error);
                m.port = 5000;
                dos_inetsend(b, &m);
                printf("%d ", dos_inetrecv(b, &m, 1000));
                printf("%d %d ", m.port, m.error);
                memcpy(m.ip, peer, 4);
                printf("%d", dos_inetsend(b, &m));
                return 0;
            }
            """));
        Assert.Equal("0 1 3 200 0 1 201.127 0 1 9 0 1 5000 771 -1", system.Run(@"\t\l"));
    }

    /// <summary>The kernel has seen the numbers that went by, so it can end what a program leaves behind.</summary>
    private const string Talker = """
        int main(int argc, char **argv) {
            int t = dos_inetopen(INET_TCP, 80, NULL, 0), c, state = argv[1][0] - '0';
            dos_inetstate(t, TCP_LISTEN);
            printf("open\n");
            while (dos_inetrecv(t, &m, -1) != 1);
            c = dos_inetopen(INET_TCP, 80, m.ip, m.port);
            dos_inetstate(c, TCP_SYN_RECEIVED);
            memset(m.data, 0, 20);
            m.data[4] = m.data[5] = m.data[6] = 255;
            m.data[7] = 250;                        /* SYN: the next one is ...251 */
            m.data[11] = 101;
            m.data[12] = 80;
            m.data[13] = 18;
            m.length = 20;
            dos_inetsend(c, &m);
            dos_inetrecv(c, &m, -1);
            printf("[%d]\n", m.length);
            m.data[4] = m.data[5] = m.data[6] = 255;
            m.data[7] = 251;
            m.data[8] = m.data[9] = m.data[10] = 0;
            m.data[12] = 80;
            m.data[13] = 16;
            m.data[11] = 106;
            m.length = 30;
            dos_inetsend(c, &m);                    /* 10 bytes: over the end of the numbers */
            dos_inetstate(c, state == 9 ? TCP_TIME_WAIT : TCP_ESTABLISHED);
            printf("talking\n");
            if (state == 1) *(int *)0 = 1;
            if (state == 2) while (1);
            return 0;
        }
        """;

    private static InetWire Talk(string how)
    {
        InetWire wire = Boot(("T", Talker));
        wire.System.Session.Type($"\\t\\t {how}\n");
        wire.System.Expect("open");
        wire.Send(Datagram.Tcp(InetWire.Peer, InetWire.Machine, 40000, 80, 9, 8, 16, []));          // no SYN: a listener does not want it
        Assert.Equal(4, wire.Receive().Flags);
        wire.Send(Datagram.Tcp(InetWire.Peer, InetWire.Machine, 40000, 80, 100, 0, 2, []));
        Datagram answer = wire.Receive();
        Assert.Equal((18, 0xfffffffa, 101u), (answer.Flags, answer.Get4(4), answer.Get4(8)));
        wire.Send(Datagram.Tcp(InetWire.Peer, InetWire.Machine, 40001, 80, 101, 0xfffffffb, 16, []));      // somebody else
        Assert.Equal(4, wire.Receive().Flags);
        wire.Send(Datagram.Tcp(InetWire.Peer, InetWire.Machine, 40000, 80, 101, 0xfffffffb, 24, [1, 2, 3, 4, 5]));
        Datagram data = wire.Receive();
        Assert.Equal((16, 0xfffffffb, 10), (data.Flags, data.Get4(4), data.TcpData.Length));
        wire.System.Expect("talking");
        return wire;
    }

    [Theory]
    [InlineData("0")]       // it ends without a word
    [InlineData("1")]       // it crashes
    [InlineData("2")]       // it is ended with Ctrl+C
    public void The_connections_of_a_program_that_dies_are_reset(string how)
    {
        InetWire wire = Talk(how);
        if (how == "2")
        {
            Assert.Null(wire.TryReceive());
            wire.System.Session.Press(67, ctrl: true);
        }
        Datagram reset = wire.Receive();
        Assert.Equal((20, 80, 40000, 5u, 106u, 20), (reset.Flags, reset.Get(0), reset.Get(2), reset.Get4(4), reset.Get4(8), reset.Body.Length));
        Assert.Null(wire.TryReceive());
    }

    [Fact]
    public void The_kernel_keeps_the_end_of_a_connection()
    {
        InetWire wire = Talk("9");
        Assert.Null(wire.TryReceive());
        Datagram fin = Datagram.Tcp(InetWire.Peer, InetWire.Machine, 40000, 80, 105, 5, 17, []);
        wire.Send(fin);                                                                     // the last ACK was lost: once more
        Datagram answer = wire.Receive();
        Assert.Equal((16, 5u, 106u), (answer.Flags, answer.Get4(4), answer.Get4(8)));
        wire.Send(Datagram.Tcp(InetWire.Peer, InetWire.Machine, 40000, 80, 106, 5, 16, []));
        wire.Send(Datagram.Tcp(InetWire.Peer, InetWire.Machine, 40000, 80, 106, 5, 4, []));
        Assert.Null(wire.TryReceive());
        wire.Send(Datagram.Tcp(InetWire.Peer, InetWire.Machine, 40000, 80, 50, 0, 2, []));          // an old SYN
        Assert.Equal(16, wire.Receive().Flags);
        wire.Send(Datagram.Tcp(InetWire.Peer, InetWire.Machine, 40000, 80, 5000, 0, 2, []));        // a new one: the old connection is forgotten
        answer = wire.Receive();
        Assert.Equal((20, 5001u), (answer.Flags, answer.Get4(8)));
        wire.AssertAlive();
    }

    [Fact]
    public void The_rest_of_a_connection_is_forgotten_in_the_end()
    {
        InetWire wire = Talk("9");
        wire.System.Session.RunFor(160_000_000);        // 32 seconds
        wire.Send(Datagram.Tcp(InetWire.Peer, InetWire.Machine, 40000, 80, 105, 5, 17, []));
        Assert.Equal(4, wire.Receive().Flags);
    }
}
