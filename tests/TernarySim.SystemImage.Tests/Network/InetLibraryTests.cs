using System.Text.Json;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>inet.h: addresses, names and UDP.</summary>
public sealed class InetLibraryTests
{
    private const string Head = """
        #include <stdio.h>
        #include <string.h>
        #include <stdlib.h>
        #include <dos.h>
        #include <inet.h>

        """;

    [Fact]
    public void Addresses_are_read_strictly()
    {
        (string output, int code) = LibraryHost.Run(Head + """
            int main(void) {
                static char *good[] = { "0.0.0.0", "10.18.0.254", "255.255.255.255", "001.02.3.4" };
                static char *bad[] = { "", "1", "1.2.3", "1.2.3.", "1.2.3.4.", "1.2.3.4.5", ".1.2.3", "1..2.3", "256.1.1.1", "1.2.3.0004", "1.2.3.-4", "1.2.3.4 ", " 1.2.3.4", "a.b.c.d", "1.2.3.4x", "99999999999.1.1.1" };
                char ip[4], text[16];
                for (int i = 0; i < 4; i++) {
                    int result = inet_address(good[i], ip);
                    printf("%d %s ", result, inet_text(ip, text));
                }
                for (int i = 0; i < 16; i++) {
                    memset(ip, 7, 4);
                    if (inet_address(bad[i], ip) || ip[0] != 7) printf("<%s>", bad[i]);
                }
                printf("%s, %s", inet_error(INET_REFUSED), inet_error(E_DISKFULL));
                return 0;
            }
            """);
        Assert.Equal(0, code);
        Assert.Equal("1 0.0.0.0 1 10.18.0.254 1 255.255.255.255 1 1.2.3.4 nobody listens at that port, The disk is full", output);
    }

    [Fact]
    public void Answers_of_name_servers()
    {
        List<int> data = [];
        List<JsonElement> all = InetCases.All("dnsAnswers");
        List<string> expected = [];
        foreach (JsonElement item in all)
        {
            byte[] bytes = InetCases.Bytes(item);
            data.AddRange([bytes.Length / 256, bytes.Length % 256, .. bytes.Select(b => (int)b)]);
            expected.Add(item.TryGetProperty("address", out JsonElement address) ? address.GetString()! : item.TryGetProperty("code", out JsonElement refused) ? refused.GetInt32() == 5 ? "-45" : "-46" : "none");
        }
        byte[] question = InetCases.Bytes(InetCases.Good("DNS question").GetProperty("udp"), "data");
        (string output, _) = LibraryHost.Run(Head + $$"""
            int __dns_answer(const char *d, int count, const char *q, int asked, char *ip);
            const char data[] = { {{string.Join(", ", data)}} };
            const char q[] = { {{string.Join(", ", question)}} };
            int main(void) {
                const char *p = data;
                for (int i = 0; i < {{all.Count}}; i++) {
                    char ip[4], text[16];
                    int count = p[0] * 256 + p[1];
                    int result = __dns_answer(p + 2, count, q, sizeof(q), ip);
                    if (result == 0) printf("%s ", inet_text(ip, text));
                    else printf(result == 1 ? "none " : "%d ", result);
                    p += 2 + count;
                }
                return 0;
            }
            """);
        string[] found = output.TrimEnd().Split(' ');
        for (int i = 0; i < all.Count; i++)
        {
            string name = all[i].GetProperty("name").GetString()!;
            // no address in it is as good as no such name
            Assert.True(found[i] == expected[i] || (expected[i] == "none" && found[i] == "-46"), $"{name}: {found[i]} and not {expected[i]}");
        }
    }

    [Fact]
    public void Names_of_neighbours_and_of_the_Internet()
    {
        const string Program = Head + """
            int main(int argc, char **argv) {
                char ip[4], text[16];
                int result = inet_resolve(argv[1], ip);
                printf(result ? "%s" : inet_text(ip, text), inet_error(result));
                return 0;
            }
            """;
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\R.EXE", Program)), ShellSystem.Boot());
        group.Run(2, "net name ANNA");
        group.Run(1, "net name BERT");
        Assert.Equal("10.18.0.2", group.Run(1, @"\t\r anna"));
        Assert.Equal("10.18.0.1", group.Run(1, @"\t\r Bert"));
        Assert.Equal("10.18.0.13", group.Run(1, @"\t\r 13"));
        Assert.Equal("127.0.0.1", group.Run(1, @"\t\r localhost"));
        Assert.Equal("nobody has that name", group.Run(1, @"\t\r CARLA"));
        Assert.Equal("no answer", group.Run(1, @"\t\r example.org"));
        Assert.Equal("nobody has that name", group.Run(1, @"\t\r a..b"));

        List<Datagram> asked = [];
        group.Gateway = datagram =>
        {
            asked.Add(datagram);
            byte[] question = datagram.Body[8..];
            byte[] answer = [question[0], question[1], 0x81, 0x80, 0, 1, 0, 1, 0, 0, 0, 0, .. question[12..], 0xc0, 12, 0, 1, 0, 1, 0, 0, 0, 9, 0, 4, 93, 184, 216, 34];
            byte[] wrong = [.. answer];
            wrong[0]++;
            wrong[^1] = 99;
            return [
                Datagram.Udp(InetWire.Peer, InetWire.Machine, 53, datagram.Get(0), wrong) with { From = "8.8.8.8" },
                Datagram.Udp(InetWire.Gateway, InetWire.Machine, 53, datagram.Get(0), wrong),
                Datagram.Udp(InetWire.Gateway, InetWire.Machine, 53, datagram.Get(0), answer),
            ];
        };
        Assert.Equal("93.184.216.34", group.Run(1, @"\t\r www.Example.org"));
        Datagram only = Assert.Single(asked);
        Assert.Equal((17, "10.18.0.254", 53), (only.Protocol, only.To, only.Get(2)));
        Assert.Equal("\u0003www\u0007Example\u0003org\0\0\u0001\0\u0001", System.Text.Encoding.Latin1.GetString(only.Body[20..]));
        Assert.Equal([1, 0, 0, 1, 0, 0, 0, 0, 0, 0], only.Body[10..20]);

        group.Gateway = datagram => [Datagram.Icmp(InetWire.Gateway, InetWire.Machine, 3, 13, 0, 0, datagram.ToBytes()[..28])];
        Assert.Equal("the gateway does not allow that", group.Run(1, @"\t\r example.org"));
    }

    [Fact]
    public void A_program_can_stop_what_waits()
    {
        const string Program = Head + """
            static int until;
            static int stop(void) { return dos_millis() >= until; }
            int main(void) {
                static struct tcp t;
                char ip[4] = { 127, 0, 0, 1 };
                int from = dos_millis();
                int result;
                tcp_listen(4000);
                inet_break = stop;
                until = from + 300;
                result = tcp_connect(&t, ip, 4000, 5000);
                printf("%d %d ", result, dos_millis() - from < 600);
                from = dos_millis();
                until = from + 300;
                result = inet_resolve("example.org", ip);
                printf("%d %d", result, dos_millis() - from < 600);
                return 0;
            }
            """;
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\R.EXE", Program)), ShellSystem.Boot());
        Assert.Equal("-11 1 -11 1", group.Run(1, @"\t\r"));
    }

    [Fact]
    public void Udp_between_two_computers()
    {
        const string Server = Head + """
            int main(void) {
                int h = udp_open(4000), port, n;
                char ip[4], text[16];
                static char data[600];
                printf("ready\n");
                n = udp_receive(h, ip, &port, data, 600, -1);
                printf("%d from %s: %s\n", n, inet_text(ip, text), data);
                udp_send(h, ip, port, "and back", 9);
                udp_close(h);
                return 0;
            }
            """;
        const string Client = Head + """
            int main(void) {
                int h = udp_open(0), port = 0, n;
                char ip[4] = { 10, 18, 0, 1 }, text[16];
                static char data[600];
                printf("%d ", udp_send(h, ip, 4000, "hello", 6));
                memset(data, 5, 600);
                n = udp_receive(h, ip, &port, data, 4, 3000);
                printf("%d %.4s %d %s:%d ", n, data, data[4], inet_text(ip, text), port);
                printf("%d ", udp_receive(h, ip, &port, data, 4, 100));
                printf("%d ", udp_send(h, ip, 4001, data, 549));
                udp_send(h, ip, 4001, data, 0);
                n = udp_receive(h, ip, &port, data, 4, 3000);
                printf("%d %s:%d", n, inet_text(ip, text), port);
                return 0;
            }
            """;
        NetworkGroup group = new(ShellSystem.Boot((@"C:\T\S.EXE", Server)), ShellSystem.Boot((@"C:\T\C.EXE", Client)));
        group.Stations[0].Session.Type("\\t\\s\n");
        group.Expect(1, "ready");
        Assert.Equal("0 4 and  5 10.18.0.1:4000 -41 -13 -42 10.18.0.1:4001", group.Run(2, @"\t\c"));
        Assert.Contains("6 from 10.18.0.2: hello", group.Stations[0].Screen);
    }
}
