using System.Net;
using System.Text;
using System.Text.Json;
using TernarySim.Core.Binary;
using TernarySim.Server.Network.Gateway;
using TernarySim.Storage;

namespace TernarySim.Server.Tests.Gateway;

/// <summary>Switching the gateway on the page of the host, and what is kept.</summary>
public class GatewayApiTests
{
    private const string Off = """{"on":false,"anyPublic":false,"entries":[]}""";
    private const string Example = """{"on":true,"anyPublic":false,"entries":[{"host":"Example.org","ports":[443,80]},{"host":"*.example.net","ports":null}]}""";

    [Fact]
    public async Task After_the_installation_it_is_off_and_empty()
    {
        await using TestServer server = await TestServer.Start(Outside(new TestNetwork()));
        JsonElement gateway = await server.Get("/api/gateway");
        Assert.False(gateway.GetProperty("on").GetBoolean());
        Assert.False(gateway.GetProperty("anyPublic").GetBoolean());
        Assert.Equal(0, gateway.GetProperty("entries").GetArrayLength());
        Assert.False(gateway.GetProperty("works").GetBoolean());
        Assert.Equal(
            """{"connections":32,"flows":32,"newPerSecond":8,"newBurst":16,"pingsPerSecond":10,"bytesPerSecond":524288,"silenceSeconds":300}""",
            gateway.GetProperty("limits").GetRawText());
        Assert.Equal("[]", (await server.Get("/api/gateway/log")).GetRawText());
    }

    [Fact]
    public async Task What_the_user_sets_is_tidied_up_and_survives_a_restart()
    {
        string data = Directory.CreateTempSubdirectory("ternarysim-gateway-").FullName;
        const string expected = """[{"host":"example.org","ports":[80,443]},{"host":"*.example.net","ports":null}]""";
        await using (TestServer server = await TestServer.Start((ServerOptions o) => o with { DataFolder = data, HostNetwork = new TestNetwork() }))
        {
            (HttpStatusCode status, JsonElement answer) = await Set(server, Example);
            Assert.Equal((HttpStatusCode.OK, expected, true), (status, answer.GetProperty("entries").GetRawText(), answer.GetProperty("works").GetBoolean()));
        }
        await using (TestServer server = await TestServer.Start((ServerOptions o) => o with { DataFolder = data, HostNetwork = new TestNetwork() }))
        {
            JsonElement gateway = await server.Get("/api/gateway");
            Assert.True(gateway.GetProperty("on").GetBoolean());
            Assert.Equal(expected, gateway.GetProperty("entries").GetRawText());
            Assert.Equal(1, await NetworkTests.Station(server));
            // The settings of the page are another matter: this one cannot be reached there.
            Assert.Equal(HttpStatusCode.NotFound, (await server.Http.GetAsync("/api/settings/network/gateway")).StatusCode);
            await Set(server, Off);
        }
        await using (TestServer server = await TestServer.Start((ServerOptions o) => o with { DataFolder = data, HostNetwork = new TestNetwork() }))
        {
            Assert.False((await server.Get("/api/gateway")).GetProperty("on").GetBoolean());
            Assert.Equal(0, await NetworkTests.Station(server));
        }
    }

    /// <summary>--no-internet, for schools: whatever was set before and whoever asks, it stays off. The settings of before come back without the option.</summary>
    [Fact]
    public async Task Locked_off_it_cannot_be_switched_on()
    {
        string data = Directory.CreateTempSubdirectory("ternarysim-gateway-").FullName;
        await using (TestServer server = await TestServer.Start((ServerOptions o) => o with { DataFolder = data, HostNetwork = new TestNetwork() }))
        {
            Assert.False((await Set(server, Example)).Answer.GetProperty("locked").GetBoolean());
        }
        TestNetwork network = new TestNetwork();
        await using (TestServer server = await TestServer.Start((ServerOptions o) => o with { DataFolder = data, HostNetwork = network, NoInternet = true }))
        {
            JsonElement gateway = await server.Get("/api/gateway");
            Assert.Equal((false, false, true), (gateway.GetProperty("on").GetBoolean(), gateway.GetProperty("works").GetBoolean(), gateway.GetProperty("locked").GetBoolean()));
            Assert.Equal(2, gateway.GetProperty("entries").GetArrayLength());
            // Another tab that still shows the old state sends all of it again.
            (HttpStatusCode status, JsonElement answer) = await Set(server, Example);
            Assert.Equal(HttpStatusCode.Conflict, status);
            Assert.Contains("-NoInternet", answer.GetProperty("error").GetString());
            Assert.False((await server.Get("/api/gateway")).GetProperty("on").GetBoolean());
            // For a program in the machine it is as if there were no gateway: the machine has no network at all.
            Assert.Equal(0, await NetworkTests.Station(server));
            Assert.Empty(network.Tried);
        }
        await using (TestServer server = await TestServer.Start((ServerOptions o) => o with { DataFolder = data, HostNetwork = new TestNetwork() }))
        {
            Assert.True((await server.Get("/api/gateway")).GetProperty("on").GetBoolean());
        }
    }

    [Fact]
    public async Task Locked_off_the_list_can_be_changed_and_the_network_of_the_machines_works()
    {
        await using TestServer a = await TestServer.Start((ServerOptions o) => o with { HostNetwork = new TestNetwork(), NoInternet = true });
        await using TestServer b = await TestServer.Start((ServerOptions o) => o with { HostNetwork = new TestNetwork(), NoInternet = true });
        (HttpStatusCode status, JsonElement answer) = await Set(a, Example.Replace("\"on\":true", "\"on\":false"));
        Assert.Equal((HttpStatusCode.OK, 2), (status, answer.GetProperty("entries").GetArrayLength()));
        await NetworkTests.Choose(a, """{"kind":"switch"}""");
        await NetworkTests.PlugIn(b, a, 2);
    }

    [Fact]
    public void The_option_is_read()
    {
        Assert.True(ServerOptions.Parse(["--no-internet", "--no-browser"]).NoInternet);
        Assert.False(ServerOptions.Parse([]).NoInternet);
        Assert.Contains("--no-internet", ServerOptions.Usage);
    }

    /// <summary>Settings that somebody else has written into the database never switch anything on by accident.</summary>
    [Theory]
    [InlineData("nonsense", 0)]
    [InlineData("null", 0)]
    [InlineData("""{"on":true}""", 0)]
    [InlineData("""{"on":true,"anyPublic":false,"entries":[{"host":"0x7f.1","ports":null},{"host":"example.org","ports":[80]}]}""", 1)]
    public async Task Damaged_settings_mean_off(string saved, int entries)
    {
        await using TestServer server = await TestServer.Start(Outside(new TestNetwork()), (string data) =>
        {
            Directory.CreateDirectory(data);
            using AppDatabase database = new AppDatabase(Path.Combine(data, "ternarysim.db"));
            database.SetSetting("network/gateway", saved);
        });
        JsonElement gateway = await server.Get("/api/gateway");
        Assert.False(gateway.GetProperty("on").GetBoolean());
        Assert.Equal(entries, gateway.GetProperty("entries").GetArrayLength());
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"on":true}""")]
    [InlineData("""{"on":"yes","anyPublic":false,"entries":[]}""")]
    [InlineData("""{"on":true,"anyPublic":true,"entries":null}""")]
    [InlineData("""{"on":true,"anyPublic":true,"entries":[null]}""")]
    [InlineData("""{"on":true,"anyPublic":true,"entries":[{"ports":[80]}]}""")]
    [InlineData("""{"on":true,"anyPublic":true,"entries":[{"host":null,"ports":[80]}]}""")]
    [InlineData("""{"on":true,"anyPublic":true,"entries":[{"host":"example.org"}]}""")]
    [InlineData("""{"on":true,"anyPublic":true,"entries":[{"host":"http://example.org","ports":[80]}]}""")]
    [InlineData("""{"on":true,"anyPublic":true,"entries":[{"host":"example.org","ports":[0]}]}""")]
    [InlineData("""{"on":true,"anyPublic":true,"entries":[{"host":"127.0.0.1","ports":null}]}""")]
    public async Task Nonsense_changes_nothing(string body)
    {
        await using TestServer server = await TestServer.Start(Outside(new TestNetwork()));
        Assert.Equal(HttpStatusCode.BadRequest, (await Set(server, body)).Status);
        Assert.False((await server.Get("/api/gateway")).GetProperty("on").GetBoolean());
    }

    /// <summary>The own port is known only at run time; so are the ports of the copies that are plugged in.</summary>
    [Fact]
    public async Task The_simulator_and_its_neighbours_cannot_be_listed()
    {
        await using TestServer a = await TestServer.Start(Outside(new TestNetwork()));
        await using TestServer b = await TestServer.Start(Outside(new TestNetwork()));
        await NetworkTests.Choose(a, """{"kind":"switch"}""");
        await NetworkTests.PlugIn(b, a, 2);
        foreach (int port in (int[])[a.Http.BaseAddress!.Port, b.Http.BaseAddress!.Port])
        {
            foreach (TestServer server in (TestServer[])[a, b])
            {
                (HttpStatusCode status, JsonElement answer) = await Set(server, $$"""{"on":true,"anyPublic":false,"entries":[{"host":"127.0.0.1","ports":[{{port}}]}]}""");
                Assert.Equal(HttpStatusCode.BadRequest, status);
                Assert.Contains("belongs to TernarySim", answer.GetProperty("error").GetString());
            }
        }
    }

    /// <summary>Whoever reaches the page of a TernarySim on this computer has control there, also of a copy that is not plugged in, and through Vite.</summary>
    [Fact]
    public async Task No_page_of_a_TernarySim_on_this_computer_can_be_listed()
    {
        await using TestServer a = await TestServer.Start((ServerOptions o) => o with { HostNetwork = new TestNetwork(), ExtraOrigins = ["http://localhost:5391"] });
        await using TestServer b = await TestServer.Start(Outside(new TestNetwork { Own = 0xC0A80105 }));
        int port = a.Http.BaseAddress!.Port;
        foreach ((string host, int closed) in new[] { ("127.0.0.1", port), ("192.168.1.5", port), ("127.0.0.1", 5173), ("127.0.0.1", 5391) })
        {
            (HttpStatusCode status, JsonElement answer) = await Set(b, $$"""{"on":true,"anyPublic":false,"entries":[{"host":"{{host}}","ports":[{{closed}}]}]}""");
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Contains("belongs to TernarySim", answer.GetProperty("error").GetString());
        }
        // The same port at another computer is no matter of ours, and a port that was listed before the copy came is closed all the same.
        Assert.Equal(HttpStatusCode.OK, (await Set(b, $$"""{"on":true,"anyPublic":false,"entries":[{"host":"192.168.1.6","ports":[{{port}}]}]}""")).Status);
    }

    [Fact]
    public async Task Other_websites_can_neither_switch_it_nor_read_the_log()
    {
        await using TestServer server = await TestServer.Start(Outside(new TestNetwork()));
        foreach (string origin in (string[])["http://evil.example", "null", "http://localhost:1"])
        {
            HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Put, "/api/gateway") { Content = new StringContent(Example) };
            request.Headers.Add("Origin", origin);
            Assert.Equal(HttpStatusCode.Forbidden, (await server.Http.SendAsync(request)).StatusCode);
        }
        foreach (string path in (string[])["/api/gateway", "/api/gateway/log"])
        {
            HttpRequestMessage read = new HttpRequestMessage(HttpMethod.Get, path);
            read.Headers.Add("Sec-Fetch-Site", "cross-site");
            Assert.Equal(HttpStatusCode.Forbidden, (await server.Http.SendAsync(read)).StatusCode);
        }
        Assert.False((await server.Get("/api/gateway")).GetProperty("on").GetBoolean());
    }

    [Fact]
    public async Task At_a_plug_it_is_told_that_the_switch_counts()
    {
        await using TestServer a = await TestServer.Start(Outside(new TestNetwork()));
        await using TestServer b = await TestServer.Start(Outside(new TestNetwork()));
        await NetworkTests.Choose(a, """{"kind":"switch"}""");
        await NetworkTests.PlugIn(b, a, 2);
        JsonElement gateway = (await Set(b, Example)).Answer;
        Assert.Equal((true, false), (gateway.GetProperty("on").GetBoolean(), gateway.GetProperty("works").GetBoolean()));
        await NetworkTests.Choose(b, """{"kind":"none"}""");
        Assert.True((await b.Get("/api/gateway")).GetProperty("works").GetBoolean());
    }

    /// <summary>From the chip of the machine to a server on this computer and back, and into the log.</summary>
    [Fact]
    public async Task The_whole_way()
    {
        TestNetwork network = new TestNetwork();
        network.Names["example.org"] = [0x5DB8D822];
        await using TestServer server = await TestServer.Start(Outside(network));
        await Set(server, Example);
        byte[] question = new UdpDatagram(5000, 53, TestMachine.Question("example.org")).Write(Ip4.OfStation(1), Ip4.Gateway);
        await NetworkTests.Emit(server, 14, [4, 4, .. Codings.ToPacked(new IpPacket(IpPacket.Udp, Ip4.OfStation(1), Ip4.Gateway, 64, question).Write(1))]);
        short[] frame = await NetworkTests.Take(server);
        IpPacket.Read(Codings.FromPacked(frame.AsSpan(4)), out IpPacket? packet);
        UdpDatagram answer = UdpDatagram.Read(packet!.Content, packet.Source, packet.Destination)!;
        Assert.Equal("5db8d822", Codings.ToHex(answer.Data[^4..]));
        JsonElement line = (await server.Get("/api/gateway/log"))[0];
        Assert.Equal(
            ("dns", "example.org", "93.184.216.34", 1, true),
            (line.GetProperty("protocol").GetString(), line.GetProperty("name").GetString(), line.GetProperty("address").GetString(), line.GetProperty("station").GetInt32(), line.GetProperty("allowed").GetBoolean()));
    }

    private static Func<ServerOptions, ServerOptions> Outside(TestNetwork network)
    {
        return (ServerOptions o) => o with { HostNetwork = network };
    }

    private static async Task<(HttpStatusCode Status, JsonElement Answer)> Set(TestServer server, string json)
    {
        HttpResponseMessage response = await server.Http.PutAsync("/api/gateway", new StringContent(json, Encoding.UTF8, "application/json"));
        return (response.StatusCode, JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement);
    }
}
