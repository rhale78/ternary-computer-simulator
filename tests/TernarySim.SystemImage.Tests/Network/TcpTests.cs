using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>inettcp.c between two computers, on good and on bad wires.</summary>
public sealed class TcpTests
{
    private const string Head = """
        #include <stdio.h>
        #include <string.h>
        #include <stdlib.h>
        #include <dos.h>
        #include <inet.h>
        static struct tcp t;
        static char a[20000], b[20000];
        static char peer[4] = { 10, 18, 0, 1 };
        static void fill(void) { srand(5); for (int i = 0; i < 20000; i++) a[i] = rand() % 256; }

        """;

    private static string Server(string body, int port = 80)
    {
        return Head + $$"""
            int main(void) {
                int listener = tcp_listen({{port}});
                fill();
                printf("ready\n");
                if (tcp_accept(listener, &t, -1) == 1) {
                    {{body}}
                }
                printf("end\n");
                return 0;
            }
            """;
    }

    private static string Client(string body, int port = 80)
    {
        return Head + $$"""
            int main(void) {
                int result = tcp_connect(&t, peer, {{port}}, 60000);
                fill();
                if (result < 0) { printf("%s", inet_error(result)); return 1; }
                {{body}}
                return 0;
            }
            """;
    }

    private static (string Client, string Server, NetworkGroup Group) Talk(string server, string client, Func<short[], IEnumerable<short[]>>? route = null, long cycles = 4_000_000_000)
    {
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\S.EXE", Server(server))), ShellSystem.Boot((@"C:\T\C.EXE", Client(client)))) { Route = route };
        group.Stations[0].Session.Type("\\t\\s\n");
        group.Expect(1, "ready");
        string shown = group.Run(2, @"\t\c", cycles);
        group.Expect(1, "end", cycles);
        return (shown, group.Stations[0].Screen.Split("ready\n")[1].Split("end")[0], group);
    }

    private const string SendAll = """printf("%d ", tcp_write(&t, a, 20000));""";
    private const string TakeAll = """
        {
            int all = 0, n;
            while ((n = tcp_read(&t, b + all, 1 + all % 700)) > 0) all += n;
            printf("%d %d %d ", n, all, memcmp(a, b, 20000));
        }
        """;
    private const string Close = """printf("%d %d %d.\n", tcp_close(&t), t.repeats > 0, t.late > 0);""";

    [Fact]
    public void Both_ways_and_an_end()
    {
        (string client, string server, _) = Talk(TakeAll + SendAll + Close, SendAll + """printf("%d ", tcp_end(&t));""" + TakeAll + Close);
        Assert.Equal("20000 0 0 20000 0 0 0 0.", client);
        Assert.Equal("0 20000 0 20000 0 0 0.\n", server);
    }

    [Theory]
    [InlineData("lost")]
    [InlineData("doubled")]
    [InlineData("reordered")]
    [InlineData("damaged")]
    [InlineData("everything")]
    public void On_a_bad_wire_everything_still_arrives(string what)
    {
        Random random = new(what.Length);
        List<short[]> held = [];
        IEnumerable<short[]> Route(short[] frame)
        {
            int dice = random.Next(what == "everything" ? 12 : 6);
            bool Is(string kind, int number) => what == kind ? dice == 0 : what == "everything" && dice == number;
            List<short[]> result = [];
            if (Is("lost", 1))
            {
                return result;
            }
            if (Is("damaged", 2))
            {
                // the check of the chip is right again: only the sums of TCP/IP can see it
                short[] copy = frame[..^1];
                copy[random.Next(4, copy.Length)] = (short)random.Next(1, 9841);
                frame = InetWire.WithCheck(copy);
            }
            if (Is("reordered", 3))
            {
                held.Add(frame);
                return result;
            }
            result.Add(frame);
            if (Is("doubled", 4))
            {
                result.Add([.. frame]);
            }
            if (held.Count > 0 && random.Next(3) == 0)
            {
                result.AddRange(held);
                held.Clear();
            }
            return result;
        }

        (string client, string server, _) = Talk(TakeAll + SendAll + """printf("%d ", tcp_close(&t));""", SendAll + """printf("%d ", tcp_end(&t));""" + TakeAll + """printf("%d ", tcp_close(&t));""", Route);
        Assert.Equal("20000 0 0 20000 0 0", client.TrimEnd());
        Assert.Equal("0 20000 0 20000 0", server.TrimEnd());
    }

    /// <summary>The reader does nothing for a while. The writer must stop at the end of the window, and go on afterwards, also when the message about new room gets lost.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_slow_reader_is_not_overrun(bool lose)
    {
        int small = 0;
        IEnumerable<short[]> Route(short[] frame)
        {
            // from station 1 to 2 without data: ACKs. Some behind the first ones are lost.
            return lose && frame[0] == 2 && frame.Length < 40 && ++small is > 9 and < 14 ? [] : [frame];
        }

        (string client, string server, _) = Talk("""
            {
                int all = 0, n;
                dos_sleep(3000);
                while (all < 20000 && (n = tcp_read(&t, b + all, 700)) > 0) { all += n; dos_sleep(all % 7000 < 700 ? 1500 : 20); }
                printf("%d %d ", all, memcmp(a, b, 20000));
            }
            """ + """printf("%d ", tcp_close(&t));""", SendAll + """printf("%d ", tcp_close(&t));""", Route);
        Assert.Equal("20000 0", client.TrimEnd());
        Assert.Equal("20000 0 0", server.TrimEnd());
    }

    /// <summary>More bytes than the numbers go before they are counted anew. The source of the library is compiled with a small limit for that.</summary>
    [Fact]
    public void Long_connections_count_anew()
    {
        const string Small = "#define REBASE 9000\n#include <inettcp.c>\n";
        string many = """
            for (int i = 0; i < 8; i++) {
                if (tcp_write(&t, a, 20000) != 20000) printf("bad");
            }
            printf("%d %d ", tcp_end(&t), t.acked < 20000);
            """;
        string take = """
            {
                int good = 1, n = 1;
                for (int i = 0; i < 8; i++) {
                    int all = 0;
                    while (all < 20000 && (n = tcp_read(&t, b + all, 20000 - all)) > 0) all += n;
                    if (all != 20000 || memcmp(a, b, 20000)) good = 0;
                }
                printf("%d %d %d ", good, tcp_read(&t, b, 1), t.taken < 20000);
            }
            """;
        int count = 0;
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\S.EXE", Small + Server(take + many))), ShellSystem.Boot((@"C:\T\C.EXE", Small + Client(many + take))))
        {
            Route = frame => ++count % 50 == 0 ? [] : [frame],
        };
        group.Stations[0].Session.Type("\\t\\s\n");
        group.Expect(1, "ready");
        Assert.Equal("0 1 1 0 1", group.Run(2, @"\t\c", 8_000_000_000).TrimEnd());
        group.Expect(1, "1 0 1 0 1");
    }

    [Fact]
    public void Nobody_there()
    {
        NetworkGroup group = new(ShellSystem.Boot(), ShellSystem.Boot((@"C:\T\C.EXE", Head + """
            int main(void) {
                printf("%s; ", inet_error(tcp_connect(&t, peer, 80, 5000)));
                peer[3] = 9;
                printf("%s; ", inet_error(tcp_connect(&t, peer, 80, 1500)));
                printf("%d %d %d %d; ", tcp_read(&t, b, 5), tcp_write(&t, b, 5), tcp_end(&t), tcp_close(&t));
                peer[3] = 99;
                printf("%s; ", inet_error(tcp_connect(&t, peer, 80, 3000)));
                memcpy(peer, "\u{8}\u{8}\u{8}\u{8}", 4);
                printf("%s", inet_error(tcp_connect(&t, peer, 80, 1500)));
                return 0;
            }
            """)))
        {
            Gateway = datagram => [Datagram.Icmp(InetWire.Gateway, InetWire.Peer, 3, 13, 0, 0, datagram.ToBytes()[..28])],
        };
        Assert.Equal("nobody listens at that port; no answer; -4 -4 -4 -4; nobody has that address; the gateway does not allow that", group.Run(2, @"\t\c").Replace("\n", ""));
    }

    [Fact]
    public void Numbers_that_are_no_bytes_are_refused()
    {
        (string client, _, _) = Talk("tcp_close(&t);", """a[7] = 256; printf("%d ", tcp_write(&t, a, 9)); a[7] = -1; printf("%d ", tcp_write(&t, a, 9)); printf("%d", tcp_close(&t));""");
        Assert.Equal("-13 -13 0", client);
    }

    [Fact]
    public void A_server_that_crashes_is_noticed()
    {
        (string client, _, _) = Talk("""tcp_puts(&t, "hello"); tcp_wait(&t, 1000); printf("end\n"); *(int *)0 = 1;""", """
            printf("%d ", tcp_read(&t, b, 500));
            printf("%d ", tcp_read(&t, b, 500));
            printf("%d %d ", tcp_write(&t, a, 5), tcp_end(&t));
            printf("%d", tcp_close(&t));
            """);
        Assert.Equal("5 -43 -43 -43 -43", client);
    }

    [Fact]
    public void When_the_cable_is_pulled_the_writer_gives_up()
    {
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\S.EXE", Server("tcp_read(&t, b, 9); while (tcp_read(&t, b, 9999) > 0);"))), ShellSystem.Boot((@"C:\T\C.EXE", Client("""
            int n;
            tcp_puts(&t, "hello");
            printf("talking\n");
            t.patience = 20000;
            while ((n = tcp_write(&t, a, 20000)) > 0);
            printf("%s %d", inet_error(n), tcp_close(&t) < 0);
            """))));
        group.Stations[0].Session.Type("\\t\\s\n");
        group.Expect(1, "ready");
        group.Stations[1].Session.Type("\\t\\c\n");
        group.Expect(2, "talking");
        NetworkGroup.CableOf(group.Stations[0]).Station = 0;
        group.Expect(2, "no answer 1", 4_000_000_000);
    }

    [Fact]
    public void Lines()
    {
        (string client, _, _) = Talk("""tcp_puts(&t, "one\r\n\ntwo and more\nrest"); tcp_close(&t);""", """
            char line[6];
            for (int i = 0; i < 5; i++) { int n = tcp_gets(&t, line, 6); printf("%d<%s>", n, line); }
            tcp_close(&t);
            """);
        Assert.Equal("1<one>1<>1<two a>1<rest>0<>", client);
    }

    [Fact]
    public void A_server_serves_one_after_the_other_and_through_the_loopback()
    {
        ShellSystem system = ShellSystem.Boot(
            (@"C:\T\S.EXE", Head + """
                int main(void) {
                    int listener = tcp_listen(80);
                    for (int i = 0; i < 3 && tcp_accept(listener, &t, 60000) == 1; i++) {
                        char line[80];
                        tcp_gets(&t, line, 80);
                        tcp_puts(&t, "you said ");
                        tcp_puts(&t, line);
                        tcp_close(&t);
                    }
                    return 0;
                }
                """),
            (@"C:\T\C.EXE", Head + """
                int main(int argc, char **argv) {
                    char self[4] = { 127, 0, 0, 1 };
                    int n = tcp_connect(&t, self, 80, 5000);
                    if (n < 0) { printf("%s", inet_error(n)); return 1; }
                    tcp_puts(&t, argv[1]);
                    tcp_puts(&t, "\n");
                    while ((n = tcp_read(&t, b, 100)) > 0) printf("%.*s", n, b);
                    printf(" %d", tcp_close(&t));
                    return 0;
                }
                """));
        system.Run("\\t\\s &");
        for (int i = 0; i < 3; i++)
        {
            Assert.StartsWith($"you said {i} 0", system.Run($"\\t\\c {i}"));
        }
        Assert.Contains("nobody listens", system.Run("\\t\\c 4"));
    }

    [Fact]
    public void The_first_number_cannot_be_guessed()
    {
        InetWire wire = new(ShellSystem.Boot((@"C:\T\C.EXE", Head + """
            int main(void) {
                peer[3] = 2;
                for (int i = 0; i < 12; i++) tcp_connect(&t, peer, 80, 50);
                return 0;
            }
            """)));
        wire.System.Session.Type("\\t\\c\n");
        List<uint> numbers = [];
        HashSet<int> ports = [];
        for (int i = 0; i < 12; i++)
        {
            Datagram syn = wire.Receive();
            Assert.Equal(2, syn.Flags);
            numbers.Add(syn.Get4(4));
            ports.Add(syn.Get(0));
        }
        Assert.Equal(12, ports.Count);
        // Two of eleven may share one of 4,096 steps by chance, about once in 75 runs.
        Assert.InRange(numbers.Zip(numbers.Skip(1), (one, two) => (two - one) >> 20).Distinct().Count(), 9, 11);
        Assert.True(numbers.Max() > 0x80000000 && numbers.Min() < 0x80000000);
    }
}
