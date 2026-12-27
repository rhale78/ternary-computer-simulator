using System.Text.RegularExpressions;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>PING, TRACERT, IPCONFIG, NETSTAT and NSLOOKUP.</summary>
public sealed class InetToolsTests
{
    private const string Us = InetWire.Machine;

    private static NetworkGroup Pair()
    {
        NetworkGroup group = new(ShellSystem.Boot(), ShellSystem.Boot());
        foreach (ShellSystem system in group.Stations)
        {
            system.Session.RunFor(3_000_000);       // the kernel notices a cable after a quarter of a second at most
        }
        return group;
    }

    [Fact]
    public void Every_program_has_a_help_page_and_says_what_it_wants()
    {
        ShellSystem system = ShellSystem.Boot();
        foreach (string name in new[] { "PING", "TRACERT", "IPCONFIG", "NETSTAT", "NSLOOKUP" })
        {
            Assert.StartsWith(name, system.Run(name + " /?"));
        }
        Assert.Contains("TRACERT address", system.Run("tracert"));
        Assert.Contains("NSLOOKUP name", system.Run("nslookup"));
        Assert.Contains("IPCONFIG /SERIAL ON", system.Run("ipconfig x"));
        Assert.Contains("NETSTAT has no", system.Run("netstat x"));
        Assert.Contains("Nothing is plugged into the network socket", system.Run("ping 10.18.0.2"));
        Assert.Contains("Nothing is plugged into the network socket", system.Run("tracert 10.18.0.2"));
        Assert.Contains("Nothing is plugged into the network socket", system.Run("nslookup anna"));
        Assert.Contains("2 sent, 2 answered", system.Run("ping 127.0.0.1 2"));          // needs no cable
    }

    [Fact]
    public void Ping_takes_addresses_and_names()
    {
        NetworkGroup group = Pair();
        group.Run(2, "net name ANNA");
        string text = group.Run(1, "ping 10.18.0.2 2");
        Assert.Matches(new Regex(@"^10\.18\.0\.2 answers: 32 bytes there and back in \d+ ms, time to live 64$", RegexOptions.Multiline), text);
        Assert.Contains("2 sent, 2 answered", text);
        Assert.Contains("10.18.0.2 answers", group.Run(1, "ping anna 1"));
        Assert.Contains("Nobody here is called BERTA", group.Run(1, "ping BERTA"));
        Assert.Contains("10.18.0.77: nobody has that address", group.Run(1, "ping 10.18.0.77 1"));
        Assert.Contains("0.0.0.0: nobody has that address", group.Run(1, "ping 0.0.0.0 1"));
        Assert.Contains("No answer from 10.18.0.9", group.Run(1, "ping 10.18.0.9 1", 800_000_000));
        Assert.Contains("PING address", group.Run(1, "ping 10.18.0.2 0"));
        Assert.Contains("Stations have the numbers 1 to 13, not 14", group.Run(1, "ping 14"));
    }

    [Fact]
    public void Ping_says_what_the_gateway_says_and_believes_no_false_answer()
    {
        NetworkGroup group = Pair();
        group.Gateway = d => [Datagram.Icmp(InetWire.Gateway, Us, 3, 13, 0, 0, d.ToBytes()[..28])];
        Assert.Contains("10.18.0.254 says: the gateway does not allow that", group.Run(1, "ping 192.0.2.1 1"));
        group.Gateway = d =>
        [
            Datagram.Icmp("192.0.2.1", Us, 0, 0, d.Get(4), d.Get(6) + 1, d.Body[8..]),          // another question
            Datagram.Icmp("192.0.2.1", Us, 0, 0, d.Get(4), d.Get(6), new byte[32]),             // other data
            Datagram.Icmp("192.0.2.1", Us, 0, 0, d.Get(4), d.Get(6), d.Body[8..20]),            // cut
            Datagram.Icmp("192.0.2.7", Us, 0, 0, d.Get(4), d.Get(6), d.Body[8..]),              // somebody else
        ];
        Assert.Contains("1 sent, 0 answered", group.Run(1, "ping 192.0.2.1 1", 800_000_000));
    }

    [Fact]
    public void Tracert_shows_the_computers_on_the_way()
    {
        NetworkGroup group = Pair();
        group.Gateway = d => d.Ttl switch
        {
            1 => [Datagram.Icmp(InetWire.Gateway, Us, 11, 0, 0, 0, d.ToBytes()[..28])],
            2 => [],
            3 => [Datagram.Icmp("198.51.100.9", Us, 11, 0, 0, 0, d.ToBytes()[..28])],
            _ => [Datagram.Icmp(d.To, Us, 0, 0, d.Get(4), d.Get(6), d.Body[8..], 55)],
        };
        string text = group.Run(1, "tracert 192.0.2.1", 2_000_000_000);
        string[] lines = [.. text.Split('\n').Select(l => Regex.Replace(l.Trim(), @"\d+ ms", "N ms")).Select(l => Regex.Replace(l, " +", " "))];
        Assert.Contains("1 N ms N ms N ms 10.18.0.254", lines);
        Assert.Contains("2 * * * no answer", lines);
        Assert.Contains("3 N ms N ms N ms 198.51.100.9", lines);
        Assert.Contains("4 N ms N ms N ms 192.0.2.1", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith('5'));
        Assert.Matches("(?m)^ 1 .* 10\\.18\\.0\\.2$", group.Run(1, "tracert 10.18.0.2"));

        group.Gateway = d => [Datagram.Icmp(InetWire.Gateway, Us, 3, 13, 0, 0, d.ToBytes()[..28])];
        Assert.Contains("10.18.0.254 says: the gateway does not allow that", group.Run(1, "tracert 192.0.2.1"));
    }

    [Fact]
    public void Ipconfig_shows_the_links()
    {
        ShellSystem alone = ShellSystem.Boot();
        Assert.Contains("nothing is plugged in", alone.Run("ipconfig"));
        Assert.Contains("127.0.0.1", alone.Run("ipconfig"));
        string text = Pair().Run(2, "ipconfig");
        Assert.Matches(@"Address\s+10\.18\.0\.2\n", text);
        Assert.Matches(@"Mask\s+255\.255\.255\.0\n", text);
        Assert.Matches(@"Gateway\s+10\.18\.0\.254\n", text);
        Assert.Matches(@"Names\s+10\.18\.0\.254\n", text);
    }

    [Fact]
    public void Netstat_shows_ports_connections_and_counters()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\S.EXE", """
            #include <stdio.h>
            #include <stdlib.h>
            #include <dos.h>
            #include <inet.h>
            int main(void) {
                static struct tcp a, b;
                char self[4] = { 127, 0, 0, 1 }, *argv[2] = { "NETSTAT", NULL };
                int l = tcp_listen(80);
                udp_open(4000);
                udp_send(udp_open(4001), self, 4000, "x", 1);
                udp_send(udp_open(4002), self, 9, "x", 1);
                dos_sleep(100);
                return spawnv(P_WAIT, "C:\\BIN\\NETSTAT.EXE", argv);
            }
            """));
        string text = system.Run("\\t\\s");
        Assert.Matches(@"(?m)^TCP\s+80\s+anybody\s+LISTEN\s+0\s+\d+ S$", text);
        Assert.Matches(@"(?m)^UDP\s+4000\s+anybody\s+-\s+1\s+\d+ S$", text);
        Assert.Matches(@"(?m)^UDP\s+4002\s+anybody\s+-\s+1\s+\d+ S$", text);
        Assert.Matches(@"1 for a port that nobody has", text);
        Assert.Contains("Nobody uses a port", ShellSystem.Boot().Run("netstat"));
    }

    [Fact]
    public void Nslookup_asks_neighbours_and_the_gateway()
    {
        NetworkGroup group = Pair();
        group.Run(2, "net name ANNA");
        Assert.Matches(@"^ANNA\s+10\.18\.0\.2$", group.Run(1, "nslookup ANNA"));
        Assert.Equal("BERTA: nobody has that name", group.Run(1, "nslookup BERTA"));
        group.Gateway = d => [Datagram.Udp(InetWire.Gateway, Us, 53, d.Get(0),
            [d.Body[8], d.Body[9], 0x81, 0x80, 0, 1, 0, 1, 0, 0, 0, 0, .. d.Body[20..], 0xc0, 12, 0, 1, 0, 1, 0, 0, 0, 9, 0, 4, 192, 0, 2, 5])];
        Assert.Matches(@"^example\.org\s+192\.0\.2\.5\na\.test\s+192\.0\.2\.5$", group.Run(1, "nslookup example.org a.test"));
        group.Gateway = d => [Datagram.Udp(InetWire.Gateway, Us, 53, d.Get(0), [d.Body[8], d.Body[9], 0x81, 0x85, 0, 1, 0, 0, 0, 0, 0, 0, .. d.Body[20..]])];
        Assert.Equal("example.org: the gateway does not allow that", group.Run(1, "nslookup example.org"));
    }
}
