using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using TernarySim.Machine;
using TernarySim.Server;
using TernarySim.Server.Network;
using TernarySim.Storage;

namespace TernarySim.Server.Tests;

/// <summary>The network between several servers: one is the switch, the others plug into it.</summary>
public sealed class NetworkTests
{
    private const string None = """{"kind":"none"}""";
    private const string Switch = """{"kind":"switch"}""";

    [Fact]
    public async Task At_first_nothing_is_plugged_in_and_nobody_gets_in()
    {
        await using TestServer server = await TestServer.Start();
        JsonElement network = await server.Get("/api/network");
        Assert.Equal("none", network.GetProperty("kind").GetString());
        Assert.Equal("none", network.GetProperty("state").GetString());
        Assert.Equal(PortOf(server), network.GetProperty("ownPort").GetInt32());
        Assert.Equal(0, network.GetProperty("station").GetInt32());
        Assert.Equal(0, await Station(server));
        using ClientWebSocket caller = Caller(null, "4999");
        await Assert.ThrowsAsync<WebSocketException>(() => caller.ConnectAsync(Address(server), Soon()));
        Assert.Equal(HttpStatusCode.Conflict, caller.HttpStatusCode);
    }

    [Theory]
    [InlineData("""{"kind":"router"}""")]
    [InlineData("""{"kind":"plug"}""")]
    [InlineData("""{"kind":"plug","port":0}""")]
    [InlineData("""{"kind":"plug","port":70000}""")]
    [InlineData("""{"kind":"plug","port":"evil.example"}""")]
    [InlineData("null")]
    public async Task Nonsense_is_refused(string body)
    {
        await using TestServer server = await TestServer.Start();
        Assert.Equal(HttpStatusCode.BadRequest, await Choose(server, body));
        Assert.Equal(HttpStatusCode.BadRequest, await Choose(server, Plug(PortOf(server))));
        Assert.Equal("none", (await server.Get("/api/network")).GetProperty("kind").GetString());
    }

    [Fact]
    public async Task Frames_go_where_they_belong()
    {
        await using TestServer a = await TestServer.Start();
        await using TestServer b = await TestServer.Start();
        await using TestServer c = await TestServer.Start();
        await Choose(a, Switch);
        await PlugIn(b, a, 2);
        await PlugIn(c, a, 3);
        Assert.Equal(1, await Station(a));
        JsonElement others = (await a.Get("/api/network")).GetProperty("others");
        Assert.Equal($$"""[{"station":2,"port":{{PortOf(b)}}},{"station":3,"port":{{PortOf(c)}}}]""", others.GetRawText());

        await Emit(b, 3, 100, 9841, -9841);
        Assert.Equal(new short[] { 3, 2, 100, 9841, -9841 }, await Take(c));
        await Emit(c, 1, 7);
        Assert.Equal(new short[] { 1, 3, 7 }, await Take(a));
        await Emit(a, 2, 8);
        Assert.Equal(new short[] { 2, 1, 8 }, await Take(b));
        await Emit(b, 0, 9);
        Assert.Equal(new short[] { 0, 2, 9 }, await Take(a));
        Assert.Equal(new short[] { 0, 2, 9 }, await Take(c));
        // Nothing came to anybody it was not for.
        foreach ((TestServer server, int received) in new[] { (a, 2), (b, 1), (c, 2) })
        {
            Assert.Equal(received, (await server.Get("/api/network")).GetProperty("received").GetInt64());
        }
    }

    [Fact]
    public async Task Who_pulls_the_plug_is_gone_and_its_place_is_free_again()
    {
        await using TestServer a = await TestServer.Start();
        await using TestServer b = await TestServer.Start();
        await using TestServer c = await TestServer.Start();
        await Choose(a, Switch);
        await PlugIn(b, a, 2);
        await Choose(b, None);
        await Until(a, (JsonElement n) => n.GetProperty("others").GetArrayLength() == 0);
        Assert.Equal(0, await Station(b));
        await PlugIn(c, a, 2);
    }

    [Fact]
    public async Task After_a_break_everybody_comes_back_to_the_same_place()
    {
        await using TestServer b = await TestServer.Start();
        await using TestServer c = await TestServer.Start();
        TestServer a = await TestServer.Start();
        int port = PortOf(a);
        await Choose(a, Switch);
        await PlugIn(b, a, 2);
        await PlugIn(c, a, 3);
        await a.DisposeAsync();
        await Until(c, (JsonElement n) => n.GetProperty("note").GetString() == $"Nothing answers at port {port} yet.");
        Assert.Equal("connecting", (await c.Get("/api/network")).GetProperty("state").GetString());
        Assert.Equal(0, await Station(c));
        await using TestServer again = await TestServer.Start((ServerOptions o) => o with { Port = port });
        await Until(c, (JsonElement n) => n.GetProperty("note").GetString()?.Contains("is not the switch") == true);
        await Choose(again, Switch);
        await Until(b, (JsonElement n) => n.GetProperty("station").GetInt32() == 2);
        await Until(c, (JsonElement n) => n.GetProperty("station").GetInt32() == 3);
    }

    [Fact]
    public async Task The_choice_survives_a_restart()
    {
        string data = Directory.CreateTempSubdirectory("ternarysim-network-").FullName;
        await using (TestServer a = await TestServer.Start((ServerOptions o) => o with { DataFolder = data }))
        {
            await Choose(a, Switch);
        }
        await using (TestServer a = await TestServer.Start((ServerOptions o) => o with { DataFolder = data }))
        {
            Assert.Equal("switch", (await a.Get("/api/network")).GetProperty("state").GetString());
            Assert.Equal(1, await Station(a));
        }
    }

    [Fact]
    public async Task There_are_twelve_places_beside_the_switch()
    {
        await using TestServer a = await TestServer.Start();
        await Choose(a, Switch);
        List<ClientWebSocket> callers = new List<ClientWebSocket>();
        for (int i = 0; i < 12; i++)
        {
            callers.Add(await Call(a, 4000 + i, i + 2));
        }
        using ClientWebSocket late = Caller(null, "4100");
        await Assert.ThrowsAsync<WebSocketException>(() => late.ConnectAsync(Address(a), Soon()));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, late.HttpStatusCode);
        await using TestServer b = await TestServer.Start();
        await Choose(b, Plug(PortOf(a)));
        await Until(b, (JsonElement n) => n.GetProperty("note").GetString()?.Contains("no free place") == true);
        // The same port again: that server was started anew, and we have not noticed yet that the old connection is dead.
        using ClientWebSocket again = await Call(a, 4005, 7);
        foreach (ClientWebSocket caller in callers)
        {
            caller.Dispose();
        }
    }

    [Fact]
    public async Task Nobody_can_send_in_the_name_of_another()
    {
        await using TestServer a = await TestServer.Start();
        await Choose(a, Switch);
        using ClientWebSocket caller = await Call(a, 4999, 2);
        foreach (short[] frame in new short[][] { [1, 3, 7, 0], [1, 1, 7, 0], [1, 0, 7, 0], [1], [], [5, 2, 7, 0], [-3, 2, 7, 0], [9841, 2, 7, 0] })
        {
            await Send(caller, frame);
        }
        await Send(caller, Checked(1, 2, 55));
        Assert.Equal(new short[] { 1, 2, 55 }, await Take(a));
        Assert.Equal(1, (await a.Get("/api/network")).GetProperty("received").GetInt64());
    }

    [Theory]
    [InlineData(2 * 365, true)]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public async Task Messages_of_the_wrong_form_end_the_connection(int length, bool binary)
    {
        await using TestServer a = await TestServer.Start();
        await Choose(a, Switch);
        using ClientWebSocket caller = await Call(a, 4999, 2);
        await caller.SendAsync(new byte[length], binary ? WebSocketMessageType.Binary : WebSocketMessageType.Text, true, CancellationToken.None);
        await Until(a, (JsonElement n) => n.GetProperty("others").GetArrayLength() == 0);
    }

    [Fact]
    public async Task What_a_machine_does_not_take_is_dropped_and_counted()
    {
        await using TestServer a = await TestServer.Start();
        await Choose(a, Switch);
        using ClientWebSocket caller = await Call(a, 4999, 2);
        for (int i = 0; i < NetworkCable.Capacity + 9; i++)
        {
            await Send(caller, Checked(1, 2, (short)i));
        }
        await Until(a, (JsonElement n) => n.GetProperty("errors").GetInt64() == 9);
    }

    /// <summary>A page always sends Origin and cannot add headers. Neither a foreign page nor our own may join the network.</summary>
    [Theory]
    [InlineData("http://evil.example", "5117")]
    [InlineData("http://localhost:5173", "5117")]
    [InlineData("own", "5117")]
    [InlineData("null", "5117")]
    [InlineData(null, null)]
    [InlineData(null, "")]
    [InlineData(null, "0")]
    [InlineData(null, "evil.example")]
    public async Task Only_another_TernarySim_can_plug_in(string? origin, string? header)
    {
        await using TestServer server = await TestServer.Start();
        await Choose(server, Switch);
        string? sent = origin == "own" ? $"http://localhost:{PortOf(server)}" : origin;
        foreach (string path in (string[])["/ws/network", "/WS/NETWORK", "/ws/network/"])
        {
            using ClientWebSocket socket = Caller(sent, header);
            await Assert.ThrowsAsync<WebSocketException>(() => socket.ConnectAsync(Address(server, path), Soon()));
            Assert.Equal(HttpStatusCode.Forbidden, socket.HttpStatusCode);
        }
    }

    [Fact]
    public async Task Other_websites_cannot_choose_the_network()
    {
        await using TestServer server = await TestServer.Start();
        HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Put, "/api/network") { Content = new StringContent(Switch) };
        request.Headers.Add("Origin", "http://evil.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await server.Http.SendAsync(request)).StatusCode);
    }

    /// <summary>Only a program that answers with our protocol gets frames, and nobody can send us on to another address.</summary>
    [Theory]
    [InlineData("HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nhi")]
    [InlineData("HTTP/1.1 302 Found\r\nLocation: ws://127.0.0.2:{0}/ws/network\r\nContent-Length: 0\r\n\r\n")]
    [InlineData("220 mail.example ESMTP\r\n")]
    public async Task Another_program_at_that_port_is_no_switch(string answer)
    {
        await using TestServer a = await TestServer.Start();
        using TcpListener elsewhere = new TcpListener(IPAddress.Parse("127.0.0.2"), 0);
        elsewhere.Start();
        using TcpListener stranger = new TcpListener(IPAddress.Loopback, 0);
        stranger.Start();
        int calls = 0;
        Task serving = Task.Run(async () =>
        {
            while (true)
            {
                using TcpClient client = await stranger.AcceptTcpClientAsync();
                NetworkStream stream = client.GetStream();
                byte[] request = new byte[4096];
                int length = await stream.ReadAsync(request);
                Assert.StartsWith("GET /ws/network HTTP/1.1", Encoding.ASCII.GetString(request, 0, length));
                await stream.WriteAsync(Encoding.ASCII.GetBytes(answer.Replace("{0}", ((IPEndPoint)elsewhere.LocalEndpoint).Port.ToString())));
                Interlocked.Increment(ref calls);
            }
        });
        await Choose(a, Plug(((IPEndPoint)stranger.LocalEndpoint).Port));
        await Until(a, (JsonElement _) => Volatile.Read(ref calls) >= 2);
        Assert.False(serving.IsFaulted, serving.Exception?.ToString());
        Assert.False(elsewhere.Pending(), "The server followed the redirect to another address.");
        JsonElement network = await a.Get("/api/network");
        Assert.Equal("connecting", network.GetProperty("state").GetString());
        Assert.Contains("is not a TernarySim with a network", network.GetProperty("note").GetString());
        Assert.Equal(0, await Station(a));
    }

    /// <summary>Both cables take away what the machine has sent after the same portion of cycles.</summary>
    [Fact]
    public async Task The_serial_cable_works_beside_the_network()
    {
        await using TestServer a = await TestServer.Start();
        await using TestServer b = await TestServer.Start();
        await Choose(a, Switch);
        await PlugIn(b, a, 2);
        await a.Http.PutAsync("/api/link", new StringContent($$"""{"kind":"cable","port":{{PortOf(b)}}}""", Encoding.UTF8, "application/json"));
        DateTime end = DateTime.UtcNow.AddSeconds(15);
        while ((await b.Get("/api/link")).GetProperty("state").GetString() != "connected")
        {
            Assert.True(DateTime.UtcNow < end);
            await Task.Delay(50);
        }
        await a.Server.Host.Ask(() =>
        {
            a.Server.Host.Computer.WritePort(90, 77);
            a.Server.Host.Computer.Advance(13 * SerialPort.DefaultRate);
            return true;
        });
        while ((await b.Get("/api/link")).GetProperty("received").GetInt64() != 1)
        {
            Assert.True(DateTime.UtcNow < end);
            await b.Server.Host.Ask(() =>
            {
                b.Server.Host.Computer.Advance(1000);
                return true;
            });
        }
        await Emit(b, 1, 5);
        Assert.Equal(new short[] { 1, 2, 5 }, await Take(a));
    }

    [Fact]
    public async Task The_pause_between_calls_grows_up_to_a_limit()
    {
        string folder = Directory.CreateTempSubdirectory("ternarysim-network-").FullName;
        ConcurrentQueue<double> pauses = new ConcurrentQueue<double>();
        SemaphoreSlim turns = new SemaphoreSlim(5);
        using (HostBench machine = new HostBench())
        using (AppDatabase database = new AppDatabase(Path.Combine(folder, "network.db")))
        {
            await using VirtualNetwork network = new VirtualNetwork(machine.Host, database, CancellationToken.None, new Silence(), async (TimeSpan pause, CancellationToken stop) =>
            {
                pauses.Enqueue(pause.TotalSeconds);
                await turns.WaitAsync(stop);
            });
            network.Start(5001);
            network.Choose(new NetworkChoice(NetworkChoice.Plug, 5002));
            DateTime end = DateTime.UtcNow.AddSeconds(10);
            while (pauses.Count < 6)
            {
                Assert.True(DateTime.UtcNow < end);
                await Task.Delay(20);
            }
        }
        Assert.Equal(new double[] { 1, 2, 4, 5, 5, 5 }, pauses);
        Directory.Delete(folder, true);
    }

    internal static int PortOf(TestServer server)
    {
        return server.Http.BaseAddress!.Port;
    }

    internal static string Plug(int port)
    {
        return $$"""{"kind":"plug","port":{{port}}}""";
    }

    internal static async Task<HttpStatusCode> Choose(TestServer server, string json)
    {
        return (await server.Http.PutAsync("/api/network", new StringContent(json, Encoding.UTF8, "application/json"))).StatusCode;
    }

    internal static async Task PlugIn(TestServer server, TestServer into, int station)
    {
        Assert.Equal(HttpStatusCode.OK, await Choose(server, Plug(PortOf(into))));
        await Until(server, (JsonElement n) => n.GetProperty("state").GetString() == "connected" && n.GetProperty("station").GetInt32() == station);
        Assert.Equal(station, await Station(server));
    }

    internal static Task<int> Station(TestServer server)
    {
        return server.Server.Host.Ask(() => server.Server.Host.Computer.Network.Cable.Station);
    }

    internal static async Task Until(TestServer server, Func<JsonElement, bool> condition)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(15);
        JsonElement network = await server.Get("/api/network");
        while (!condition(network))
        {
            Assert.True(DateTime.UtcNow < end, "It stayed at " + network.GetRawText());
            await Task.Delay(50);
            network = await server.Get("/api/network");
        }
    }

    internal static short[] Checked(params short[] frame)
    {
        return [.. frame, NetworkPort.CheckOf(frame)];
    }

    /// <summary>These servers have no system, so the test plays the program. The chip puts the sender in.</summary>
    internal static Task Emit(TestServer server, short to, params short[] data)
    {
        return server.Server.Host.Ask(() =>
        {
            Computer computer = server.Server.Host.Computer;
            short[] frame = [to, 0, .. data];
            for (int i = 0; i < frame.Length; i++)
            {
                computer.Memory.WriteTryte(5000 + i, frame[i]);
            }
            computer.WritePort(109, 5000);
            computer.WritePort(110, frame.Length);
            computer.WritePort(108, 1);
            CopyFrame(computer);
            computer.Advance((9 * frame.Length) + 20);
            return true;
        });
    }

    /// <summary>2026-12-26: the chip copies frames over the bus. No processor runs here that could lend it, so the test does.</summary>
    private static void CopyFrame(Computer computer)
    {
        while (computer.Network.Copy.Direction != 0)
        {
            bool begins = computer.Network.Copy.Wants && !computer.Network.Copy.Owns;
            computer.IsLent = computer.Network.Copy.Wants;
            computer.Advance(1);
            if (begins)
            {
                computer.GrantBus();
            }
        }
        computer.IsLent = false;
    }

    /// <summary>The next frame that reached the memory, without its check.</summary>
    internal static async Task<short[]> Take(TestServer server)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(10);
        short[]? taken = null;
        while (taken is null)
        {
            Assert.True(DateTime.UtcNow < end, "No frame came.");
            taken = await server.Server.Host.Ask(() =>
            {
                Computer computer = server.Server.Host.Computer;
                computer.Advance(500);
                int length = computer.ReadPort(110);
                if (length == 0)
                {
                    return null;
                }
                computer.WritePort(109, 6000);
                computer.WritePort(108, -1);
                CopyFrame(computer);
                return Enumerable.Range(0, length - 1).Select((int i) => (short)computer.Memory.ReadTryte(6000 + i)).ToArray();
            });
            await Task.Delay(10);
        }
        return taken;
    }

    private static Uri Address(TestServer server, string path = "/ws/network")
    {
        return new Uri($"ws://127.0.0.1:{PortOf(server)}{path}");
    }

    private static CancellationToken Soon()
    {
        return new CancellationTokenSource(10_000).Token;
    }

    private static ClientWebSocket Caller(string? origin, string? header)
    {
        ClientWebSocket socket = new ClientWebSocket();
        socket.Options.CollectHttpResponseDetails = true;
        socket.Options.AddSubProtocol("ternarysim-network-1");
        if (origin is not null)
        {
            socket.Options.SetRequestHeader("Origin", origin);
        }
        if (header is not null)
        {
            socket.Options.SetRequestHeader("X-TernarySim-Network", header);
        }
        return socket;
    }

    /// <summary>Plugs in as another TernarySim would, and hears its station number.</summary>
    internal static async Task<ClientWebSocket> Call(TestServer server, int port, int station)
    {
        ClientWebSocket socket = Caller(null, port.ToString());
        await socket.ConnectAsync(Address(server), Soon());
        byte[] message = new byte[10];
        WebSocketReceiveResult first = await socket.ReceiveAsync(message, Soon());
        Assert.Equal(2, first.Count);
        Assert.Equal(station, BitConverter.ToInt16(message));
        return socket;
    }

    internal static Task Send(ClientWebSocket socket, short[] frame)
    {
        return socket.SendAsync(frame.SelectMany(BitConverter.GetBytes).ToArray(), WebSocketMessageType.Binary, true, CancellationToken.None);
    }

    private sealed class Silence : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
        {
            throw new HttpRequestException(HttpRequestError.ConnectionError);
        }
    }
}
