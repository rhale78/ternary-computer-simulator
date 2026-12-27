using TernarySim.Server.Network.Gateway;
using TernarySim.Server.Web;

namespace TernarySim.Server.Tests.Gateway;

/// <summary>What programs in the machine may reach. Everything here is decided without a network.</summary>
public class PolicyTests
{
    private const int OwnPort = 5117;
    private const string OwnAddress = "192.168.1.20";
    private const string OwnPublicAddress = "93.184.216.99";
    private const string Public = "93.184.216.34";

    private readonly TestClock _clock = new TestClock();

    [Fact]
    public void Without_a_word_of_the_user_nothing_is_reachable()
    {
        Assert.False(GatewayRules.Default.On);
        Assert.False(GatewayRules.Default.AnyPublic);
        Assert.Empty(GatewayRules.Default.Entries);
        GatewayPolicy off = Policy(GatewayRules.Default);
        AssertRefused(off, Public, 80, "is off");
        GatewayPolicy on = Policy(GatewayRules.Default with { On = true });
        AssertRefused(on, Public, 80, "not in the list");
        Assert.Contains("not in the list", on.MayAsk("example.org"));
        Assert.Contains("is off", off.MayAsk("example.org"));
    }

    [Fact]
    public void Off_means_off_whatever_is_listed()
    {
        GatewayPolicy policy = Policy(new GatewayRules(false, true, [new GatewayEntry(Public, null), new GatewayEntry("example.org", null)]));
        AssertRefused(policy, Public, 80, "is off");
        Assert.NotNull(policy.MayAsk("example.org"));
        Assert.Empty(policy.Accept("example.org", [Address(Public)]));
    }

    /// <summary>First and last address of every range that is not public, and their neighbours that are.</summary>
    [Theory]
    [InlineData("0.0.0.0", "0.255.255.255", null, "1.0.0.0")]
    [InlineData("10.0.0.0", "10.255.255.255", "9.255.255.255", "11.0.0.0")]
    [InlineData("100.64.0.0", "100.127.255.255", "100.63.255.255", "100.128.0.0")]
    [InlineData("127.0.0.0", "127.255.255.255", "126.255.255.255", "128.0.0.0")]
    [InlineData("169.254.0.0", "169.254.255.255", "169.253.255.255", "169.255.0.0")]
    [InlineData("172.16.0.0", "172.31.255.255", "172.15.255.255", "172.32.0.0")]
    [InlineData("192.0.0.0", "192.0.0.255", "191.255.255.255", "192.0.1.0")]
    [InlineData("192.0.2.0", "192.0.2.255", "192.0.1.255", "192.0.3.0")]
    [InlineData("192.88.99.0", "192.88.99.255", "192.88.98.255", "192.88.100.0")]
    [InlineData("192.168.0.0", "192.168.255.255", "192.167.255.255", "192.169.0.0")]
    [InlineData("198.18.0.0", "198.19.255.255", "198.17.255.255", "198.20.0.0")]
    [InlineData("198.51.100.0", "198.51.100.255", "198.51.99.255", "198.51.101.0")]
    [InlineData("203.0.113.0", "203.0.113.255", "203.0.112.255", "203.0.114.0")]
    [InlineData("224.0.0.0", "239.255.255.255", "223.255.255.255", null)]
    [InlineData("240.0.0.0", "255.255.255.255", null, null)]
    public void Any_public_address_means_public(string first, string last, string? before, string? after)
    {
        GatewayPolicy policy = Policy(new GatewayRules(true, true, []));
        foreach (string address in (string[])[first, last])
        {
            foreach (GatewayProtocol protocol in Enum.GetValues<GatewayProtocol>())
            {
                Assert.Null(policy.Check(protocol, Address(address), 80).Permit);
            }
        }
        foreach (string? address in (string?[])[before, after])
        {
            if (address is not null)
            {
                AssertAllowed(policy, address, 80);
            }
        }
    }

    [Theory]
    [InlineData("192.168.1.1")]
    [InlineData("10.0.0.1")]
    [InlineData("172.16.5.5")]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("100.64.0.1")]
    [InlineData("239.1.2.3")]
    [InlineData("203.0.113.9")]
    [InlineData("240.0.0.1")]
    [InlineData(OwnAddress)]
    [InlineData(OwnPublicAddress)]
    public void Addresses_that_are_not_public_need_an_entry_with_the_exact_address(string address)
    {
        AssertRefused(Policy(new GatewayRules(true, true, [])), address, 80, "needs an entry of its own");
        GatewayPolicy listed = Policy(new GatewayRules(true, false, [new GatewayEntry(address, [80])]));
        AssertAllowed(listed, address, 80);
        AssertRefused(listed, address, 81, "");
        AssertRefused(listed, Ip4.Text(Address(address) + 1), 80, "");
    }

    /// <summary>A name in the list is no way to a private address: whoever runs the name service of that name could point it there.</summary>
    [Fact]
    public void A_name_that_leads_to_a_private_address_opens_nothing()
    {
        foreach (string address in (string[])["192.168.1.1", "127.0.0.1", "169.254.169.254", OwnAddress, OwnPublicAddress, "0.0.0.0", "10.18.0.1", "10.18.0.254", "255.255.255.255"])
        {
            GatewayPolicy policy = Policy(new GatewayRules(true, true, [new GatewayEntry("evil.example.org", null), new GatewayEntry("*.example.org", null)]));
            Assert.Empty(policy.Accept("evil.example.org", [Address(address)]));
            Assert.Null(policy.Check(GatewayProtocol.Tcp, Address(address), 80).Permit);
            Assert.Null(policy.Check(GatewayProtocol.Tcp, Address(address), 80, "evil.example.org").Permit);
        }
        // Of several addresses only the public ones are used.
        GatewayPolicy mixed = Policy(new GatewayRules(true, false, [new GatewayEntry("example.org", [80])]));
        Assert.Equal([Address(Public)], mixed.Accept("example.org", [Address("192.168.1.1"), Address(Public)]));
        AssertRefused(mixed, "192.168.1.1", 80, "needs an entry of its own");
        // With an entry for the address itself the name may lead there, to the ports of that entry.
        GatewayPolicy both = Policy(new GatewayRules(true, false, [new GatewayEntry("nas.example.org", null), new GatewayEntry("192.168.1.5", [80])]));
        Assert.Equal([Address("192.168.1.5")], both.Accept("nas.example.org", [Address("192.168.1.5")]));
        AssertAllowed(both, "192.168.1.5", 80);
        AssertRefused(both, "192.168.1.5", 81, "");
    }

    [Fact]
    public void A_listed_name_opens_the_addresses_it_was_resolved_to()
    {
        GatewayPolicy policy = Policy(new GatewayRules(true, false, [new GatewayEntry("example.org", [80, 443])]));
        AssertRefused(policy, Public, 80, "not in the list");
        Assert.Null(policy.MayAsk("example.org"));
        Assert.Equal([Address(Public)], policy.Accept("example.org", [Address(Public)]));
        Permit permit = AssertAllowed(policy, Public, 80);
        Assert.Equal(("example.org", Address(Public), 80), (permit.Name, permit.Address, permit.Port));
        AssertAllowed(policy, Public, 443);
        AssertRefused(policy, Public, 22, "port 22");
        AssertRefused(policy, "93.184.216.35", 80, "not in the list");
        Assert.NotNull(policy.Check(GatewayProtocol.Ping, Address(Public), 0).Permit);
        Assert.Null(policy.Check(GatewayProtocol.Ping, Address("93.184.216.35"), 0).Permit);
    }

    [Fact]
    public void What_a_name_led_to_is_forgotten_with_its_entry_and_after_an_hour()
    {
        GatewayRules rules = new GatewayRules(true, false, [new GatewayEntry("example.org", null)]);
        GatewayPolicy policy = Policy(rules);
        policy.Accept("example.org", [Address(Public)]);
        policy.Rules = rules with { Entries = [new GatewayEntry("example.net", null)] };
        AssertRefused(policy, Public, 80, "not in the list");
        policy.Rules = rules;
        AssertAllowed(policy, Public, 80);
        _clock.Now += TimeSpan.FromMinutes(61);
        AssertRefused(policy, Public, 80, "not in the list");
        // A name nobody allowed is not remembered at all.
        Assert.Empty(policy.Accept("example.net", [Address(Public)]));
        AssertRefused(policy, Public, 80, "not in the list");
    }

    [Fact]
    public void The_memory_for_names_has_an_end()
    {
        GatewayPolicy policy = Policy(new GatewayRules(true, false, [new GatewayEntry("*.example.org", null)]));
        for (uint i = 0; i < 10_000; i++)
        {
            _clock.Now += TimeSpan.FromMilliseconds(1);
            policy.Accept($"n{i}.example.org", [Address("93.0.0.0") + i]);
        }
        Assert.InRange(policy.Remembered, 1, GatewayPolicy.MostRemembered);
        Assert.NotNull(policy.Check(GatewayProtocol.Tcp, Address("93.0.0.0") + 9999, 80).Permit);
        Assert.True(policy.Accept("many.example.org", [.. Enumerable.Range(1, 100).Select((int i) => Address("93.1.0.0") + (uint)i)]).Count <= 8);
    }

    [Theory]
    [InlineData("example.org", "example.org", true)]
    [InlineData("example.org", "EXAMPLE.org", true)]
    [InlineData("example.org", "example.org.", true)]
    [InlineData("example.org", "www.example.org", false)]
    [InlineData("example.org", "example.org.evil.net", false)]
    [InlineData("example.org", "notexample.org", false)]
    [InlineData("*.example.org", "www.example.org", true)]
    [InlineData("*.example.org", "a.b.example.org", true)]
    [InlineData("*.example.org", "example.org", false)]
    [InlineData("*.example.org", "notexample.org", false)]
    [InlineData("*.example.org", ".example.org", false)]
    [InlineData("*.example.org", "*.example.org", false)]
    [InlineData("*.example.org", "www.example.org.evil.net", false)]
    public void Names_fit_whole_or_by_their_end(string entry, string name, bool fits)
    {
        GatewayPolicy policy = Policy(GatewayPolicy.Clean(new GatewayRules(true, false, [new GatewayEntry(entry, null)]), NotOwn, NotClosed));
        Assert.Equal(fits, policy.MayAsk(name) is null);
    }

    /// <summary>Other programs take these for addresses. Here they are neither names nor addresses, so no name service is ever asked about them.</summary>
    [Theory]
    [InlineData("2130706433")]
    [InlineData("0x7f000001")]
    [InlineData("0x7f.0.0.1")]
    [InlineData("0x7f.1")]
    [InlineData("127.1")]
    [InlineData("0177.0.0.1")]
    [InlineData("127.0.0.0x1")]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.1.")]
    [InlineData("::1")]
    [InlineData("[::1]")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("localhost")]
    [InlineData("localhost.")]
    [InlineData("router")]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("a..b")]
    [InlineData("-a.example")]
    [InlineData("a-.example")]
    [InlineData("a b.example")]
    [InlineData("a/b.example")]
    [InlineData("a@b.example")]
    [InlineData("a:80.example")]
    [InlineData("a%2e.example")]
    [InlineData("\uff11\uff12\uff17.0.0.1")]
    [InlineData("b\u00fccher.example")]
    [InlineData("example.org\0.evil.net")]
    [InlineData("example.org\n")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.example")]    // a part of 64 letters
    public void What_is_no_name_is_not_looked_up(string name)
    {
        Assert.NotNull(Policy(new GatewayRules(true, true, [])).MayAsk(name));
        Assert.Throws<ApiException>(() => GatewayPolicy.Clean(new GatewayRules(true, false, [new GatewayEntry("*." + name, null)]), NotOwn, NotClosed));
        if (name != "127.0.0.1")
        {
            Assert.Throws<ApiException>(() => GatewayPolicy.Clean(new GatewayRules(true, false, [new GatewayEntry(name, [80])]), NotOwn, NotClosed));
        }
    }

    [Fact]
    public void Too_long_a_name_is_none()
    {
        string label = new string('a', 62) + ".";
        Assert.Null(Policy(new GatewayRules(true, true, [])).MayAsk(string.Concat(Enumerable.Repeat(label, 3)) + new string('b', 63)));
        Assert.NotNull(Policy(new GatewayRules(true, true, [])).MayAsk(string.Concat(Enumerable.Repeat(label, 4)) + "bc"));
    }

    [Theory]
    [InlineData(25)]
    [InlineData(465)]
    [InlineData(587)]
    public void Sending_mail_needs_the_port_by_its_number(int port)
    {
        AssertRefused(Policy(new GatewayRules(true, true, [])), Public, port, "mail");
        AssertRefused(Policy(new GatewayRules(true, true, [new GatewayEntry(Public, null)])), Public, port, "mail");
        AssertAllowed(Policy(new GatewayRules(true, false, [new GatewayEntry(Public, [port])])), Public, port);
        GatewayPolicy name = Policy(new GatewayRules(true, true, [new GatewayEntry("mail.example.org", [port])]));
        AssertRefused(name, Public, port, "mail");
        name.Accept("mail.example.org", [Address(Public)]);
        AssertAllowed(name, Public, port);
    }

    /// <summary>A program that could speak with the simulator could switch the gateway itself.</summary>
    [Fact]
    public void The_simulator_itself_stays_closed_even_when_listed()
    {
        GatewayPolicy policy = Policy(new GatewayRules(true, true, [new GatewayEntry("127.0.0.1", null), new GatewayEntry(OwnAddress, [OwnPort, 80]), new GatewayEntry("127.0.0.9", [OwnPort])]));
        foreach (string address in (string[])["127.0.0.1", "127.0.0.9", OwnAddress])
        {
            foreach (GatewayProtocol protocol in (GatewayProtocol[])[GatewayProtocol.Tcp, GatewayProtocol.Udp])
            {
                Verdict verdict = policy.Check(protocol, Address(address), OwnPort);
                Assert.Null(verdict.Permit);
                Assert.Contains("belongs to TernarySim", verdict.Reason);
            }
        }
        AssertAllowed(policy, "127.0.0.1", 80);
        // The same port on another computer is another program.
        AssertAllowed(policy, Public, OwnPort);
    }

    [Fact]
    public void The_simulated_network_and_nobody_are_no_targets()
    {
        // Such entries cannot be made; if they got into the settings, they open nothing.
        foreach (string address in (string[])["10.18.0.1", "10.18.0.254", "10.18.0.255", "10.18.0.77", "0.0.0.0", "255.255.255.255"])
        {
            GatewayEntry entry = new GatewayEntry(address, [80]);
            AssertRefused(Policy(new GatewayRules(true, true, [entry])), address, 80, "");
            Assert.Throws<ApiException>(() => GatewayPolicy.Clean(new GatewayRules(true, true, [entry]), NotOwn, NotClosed));
        }
        AssertAllowed(Policy(new GatewayRules(true, true, [new GatewayEntry("10.18.1.1", [80])])), "10.18.1.1", 80);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(65536)]
    public void Ports_go_from_1_to_65535(int port)
    {
        Assert.Null(Policy(new GatewayRules(true, true, [new GatewayEntry(Public, null)])).Check(GatewayProtocol.Tcp, Address(Public), port).Permit);
        Assert.Throws<ApiException>(() => GatewayPolicy.Clean(new GatewayRules(true, true, [new GatewayEntry(Public, [80, port])]), NotOwn, NotClosed));
    }

    [Fact]
    public void Entries_are_tidied_up()
    {
        GatewayRules rules = GatewayPolicy.Clean(
            new GatewayRules(true, false, [new GatewayEntry("  Example.ORG. ", [443, 80, 443]), new GatewayEntry("*.Example.org", null), new GatewayEntry("192.168.1.9", null)]), NotOwn, NotClosed);
        Assert.Equal(["example.org", "*.example.org", "192.168.1.9"], rules.Entries.Select((GatewayEntry e) => e.Host));
        Assert.Equal(new int[] { 80, 443 }, rules.Entries[0].Ports);
        Assert.Null(rules.Entries[1].Ports);
    }

    [Theory]
    [InlineData("http://example.org")]
    [InlineData("example.org/path")]
    [InlineData("192.168.1.0/24")]
    [InlineData("example.org:80")]
    [InlineData("*")]
    [InlineData("*.")]
    [InlineData("*.org")]
    [InlineData("*.*.example.org")]
    [InlineData("www.*.org")]
    [InlineData("*example.org")]
    [InlineData("192.168.1.*")]
    [InlineData("*.168.1.1")]
    public void Entries_name_one_address_or_one_family_of_names(string host)
    {
        ApiException refusal = Assert.Throws<ApiException>(() => GatewayPolicy.Clean(new GatewayRules(true, false, [new GatewayEntry(host, [80])]), NotOwn, NotClosed));
        Assert.Equal(400, refusal.Status);
        Assert.Contains(host, refusal.Message);
    }

    [Fact]
    public void Entries_have_limits_of_their_own()
    {
        Refused(new GatewayEntry("example.org", []));
        Refused(new GatewayEntry("example.org", [.. Enumerable.Range(1, 65)]));
        Refused([.. Enumerable.Range(1, 201).Select((int i) => new GatewayEntry($"n{i}.example.org", null))]);
        Refused((GatewayEntry)null!);
        Refused(new GatewayEntry(null!, null));
        // For this computer the ports have to be named: many programs trust everybody who calls from here.
        Refused(new GatewayEntry("127.0.0.1", null));
        Refused(new GatewayEntry(OwnAddress, null));
        Refused(new GatewayEntry("127.0.0.1", [OwnPort]));
        GatewayPolicy.Clean(new GatewayRules(true, false, [new GatewayEntry("127.0.0.1", [80])]), IsOwn, IsClosed);

        static void Refused(params GatewayEntry[] entries)
        {
            Assert.Throws<ApiException>(() => GatewayPolicy.Clean(new GatewayRules(true, false, entries), IsOwn, IsClosed));
        }
    }

    /// <summary>For every address: allowed under "any public address" exactly when an independent list of ranges calls it public.</summary>
    [Fact]
    public void Random_addresses_agree_with_a_second_list()
    {
        (string From, int Bits)[] closed =
        [
            ("0.0.0.0", 8), ("10.0.0.0", 8), ("100.64.0.0", 10), ("127.0.0.0", 8), ("169.254.0.0", 16), ("172.16.0.0", 12), ("192.0.0.0", 24), ("192.0.2.0", 24),
            ("192.88.99.0", 24), ("192.168.0.0", 16), ("198.18.0.0", 15), ("198.51.100.0", 24), ("203.0.113.0", 24), ("224.0.0.0", 3),
        ];
        GatewayPolicy policy = Policy(new GatewayRules(true, true, []));
        Random random = new Random(1);
        for (int i = 0; i < 200_000; i++)
        {
            uint address = (uint)random.NextInt64(0, 1L << 32);
            bool isClosed = closed.Any(((string From, int Bits) range) => address >> (32 - range.Bits) == Address(range.From) >> (32 - range.Bits)) || address == Address(OwnPublicAddress);
            Assert.Equal(!isClosed, policy.Check(GatewayProtocol.Tcp, address, 80).Permit is not null);
        }
    }

    private GatewayPolicy Policy(GatewayRules rules)
    {
        return new GatewayPolicy(IsOwn, IsClosed, _clock) { Rules = rules };
    }

    private static bool IsOwn(uint address)
    {
        return address == Address(OwnAddress) || address == Address(OwnPublicAddress);
    }

    private static bool IsClosed(int port)
    {
        return port == OwnPort;
    }

    private static bool NotOwn(uint address)
    {
        return false;
    }

    private static bool NotClosed(int port)
    {
        return false;
    }

    private static uint Address(string text)
    {
        Assert.True(Ip4.TryParse(text, out uint address), text);
        return address;
    }

    private static Permit AssertAllowed(GatewayPolicy policy, string address, int port)
    {
        Verdict verdict = policy.Check(GatewayProtocol.Tcp, Address(address), port);
        Assert.True(verdict.Permit is not null, $"{address}: {verdict.Reason}");
        Assert.Null(verdict.Reason);
        Assert.Equal((Address(address), port), (verdict.Permit.Address, verdict.Permit.Port));
        return verdict.Permit;
    }

    private static void AssertRefused(GatewayPolicy policy, string address, int port, string why)
    {
        Verdict verdict = policy.Check(GatewayProtocol.Tcp, Address(address), port);
        Assert.Null(verdict.Permit);
        Assert.Contains(why, verdict.Reason);
    }
}
