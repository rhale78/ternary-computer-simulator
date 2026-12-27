using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using TernarySim.Machine;
using TernarySim.Server;

namespace TernarySim.Server.Tests;

/// <summary>What can be plugged into the serial socket, and the cable between two servers.</summary>
public sealed class LinkTests
{
    [Fact]
    public async Task At_first_nothing_is_plugged_in()
    {
        await using TestServer server = await TestServer.Start();
        JsonElement link = await server.Get("/api/link");
        Assert.Equal("none", link.GetProperty("kind").GetString());
        Assert.Equal("none", link.GetProperty("state").GetString());
        Assert.Equal(PortOf(server), link.GetProperty("ownPort").GetInt32());
        Assert.Equal(0, link.GetProperty("sent").GetInt64());
        Assert.Equal(SerialPlug.None, await Plug(server));
    }

    [Fact]
    public async Task The_loopback_plug_goes_in_and_out()
    {
        await using TestServer server = await TestServer.Start();
        Assert.Equal(HttpStatusCode.OK, await Choose(server, """{"kind":"loopback"}"""));
        Assert.Equal("loopback", (await server.Get("/api/link")).GetProperty("state").GetString());
        Assert.Equal(SerialPlug.Loopback, await Plug(server));
        await Emit(server, 7, 8);
        await Until(server, (JsonElement l) => l.GetProperty("sent").GetInt64() == 2 && l.GetProperty("received").GetInt64() == 2);
        await Choose(server, """{"kind":"none"}""");
        Assert.Equal(SerialPlug.None, await Plug(server));
    }

    [Theory]
    [InlineData("""{"kind":"telephone"}""")]
    [InlineData("""{"kind":"cable"}""")]
    [InlineData("""{"kind":"cable","port":0}""")]
    [InlineData("""{"kind":"cable","port":70000}""")]
    [InlineData("""{"kind":"cable","port":"evil.example"}""")]
    [InlineData("""{"port":5000}""")]
    [InlineData("null")]
    public async Task Nonsense_is_refused(string body)
    {
        await using TestServer server = await TestServer.Start();
        Assert.Equal(HttpStatusCode.BadRequest, await Choose(server, body));
        Assert.Equal("none", (await server.Get("/api/link")).GetProperty("kind").GetString());
    }

    [Fact]
    public async Task A_cable_to_itself_is_refused()
    {
        await using TestServer server = await TestServer.Start();
        Assert.Equal(HttpStatusCode.BadRequest, await Choose(server, Cable(PortOf(server))));
    }

    [Fact]
    public async Task One_side_plugs_the_cable_in_and_both_have_it()
    {
        await using TestServer a = await TestServer.Start();
        await using TestServer b = await TestServer.Start();
        await Choose(a, Cable(PortOf(b)));
        await Connected(a, b);
        Assert.Equal(PortOf(b), (await a.Get("/api/link")).GetProperty("partner").GetInt32());
        Assert.Equal(PortOf(a), (await b.Get("/api/link")).GetProperty("partner").GetInt32());

        short[] greeting = [1, -1, 9841, -9841, 0, 4711];
        await Emit(a, greeting);
        Assert.Equal(greeting, await Take(b, greeting.Length));
        await Emit(b, 3, 2, 1);
        Assert.Equal(new short[] { 3, 2, 1 }, await Take(a, 3));
        await Until(a, (JsonElement l) => l.GetProperty("sent").GetInt64() == 6 && l.GetProperty("received").GetInt64() == 3);
        await Until(b, (JsonElement l) => l.GetProperty("sent").GetInt64() == 3 && l.GetProperty("received").GetInt64() == 6);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Pulling_it_on_one_side_pulls_it_on_both(bool whereItWasPluggedIn)
    {
        await using TestServer a = await TestServer.Start();
        await using TestServer b = await TestServer.Start();
        await Choose(a, Cable(PortOf(b)));
        await Connected(a, b);
        await Choose(whereItWasPluggedIn ? a : b, """{"kind":"none"}""");
        TestServer other = whereItWasPluggedIn ? b : a;
        await Until(other, (JsonElement l) => l.GetProperty("state").GetString() == "none");
        Assert.Contains("pulled out", (await other.Get("/api/link")).GetProperty("note").GetString());
        await Task.Delay(1500);
        Assert.Equal("none", (await a.Get("/api/link")).GetProperty("state").GetString());
        Assert.Equal("none", (await b.Get("/api/link")).GetProperty("state").GetString());
        Assert.Equal(SerialPlug.None, await Plug(a));
        Assert.Equal(SerialPlug.None, await Plug(b));
    }

    [Fact]
    public async Task When_both_plug_in_a_cable_to_each_other_there_is_one_connection()
    {
        await using TestServer a = await TestServer.Start();
        await using TestServer b = await TestServer.Start();
        await Task.WhenAll(Choose(a, Cable(PortOf(b))), Choose(b, Cable(PortOf(a))));
        await Connected(a, b);
        await Emit(a, 42);
        Assert.Equal(new short[] { 42 }, await Take(b, 1));
        await Task.Delay(1500);
        await Connected(a, b);
    }

    [Fact]
    public async Task A_restart_of_the_other_side_is_survived()
    {
        await using TestServer a = await TestServer.Start();
        TestServer b = await TestServer.Start();
        int port = PortOf(b);
        await Choose(a, Cable(port));
        await Connected(a, b);
        await b.DisposeAsync();
        await Until(a, (JsonElement l) => l.GetProperty("state").GetString() == "connecting");
        Assert.Equal(SerialPlug.None, await Plug(a));
        await using TestServer again = await TestServer.Start((ServerOptions o) => o with { Port = port });
        await Connected(a, again);
    }

    [Fact]
    public async Task The_choice_is_still_there_after_our_own_restart()
    {
        string data = Directory.CreateTempSubdirectory("ternarysim-link-").FullName;
        await using TestServer b = await TestServer.Start();
        await using (TestServer a = await TestServer.Start((ServerOptions o) => o with { DataFolder = data }))
        {
            await Choose(a, Cable(PortOf(b)));
            await Connected(a, b);
        }
        await using (TestServer a = await TestServer.Start((ServerOptions o) => o with { DataFolder = data }))
        {
            await Connected(a, b);
        }
    }

    [Fact]
    public async Task An_occupied_socket_and_a_silent_port_are_explained()
    {
        await using TestServer a = await TestServer.Start();
        await using TestServer b = await TestServer.Start();
        await Choose(b, """{"kind":"loopback"}""");
        await Choose(a, Cable(PortOf(b)));
        await Until(a, (JsonElement l) => l.GetProperty("note").GetString()?.Contains("something else in its serial socket") == true);
        Assert.Equal("connecting", (await a.Get("/api/link")).GetProperty("state").GetString());
        int nobody = PortOf(b);
        await b.DisposeAsync();
        await Until(a, (JsonElement l) => l.GetProperty("note").GetString() == $"Nothing answers at port {nobody} yet.");
    }

    [Fact]
    public async Task What_the_machine_does_not_take_is_dropped_and_counted()
    {
        await using TestServer server = await TestServer.Start();
        using ClientWebSocket caller = await Call(server);
        byte[] message = new byte[2 * 729];
        for (int i = 0; i < 10; i++)
        {
            await caller.SendAsync(message, WebSocketMessageType.Binary, true, CancellationToken.None);
        }
        await Until(server, (JsonElement l) => l.GetProperty("errors").GetInt64() == 729);
        Assert.Equal(SerialCable.Capacity, await server.Server.Host.Ask(() => server.Server.Host.Computer.Serial.Cable.Waiting));
    }

    [Theory]
    [InlineData(2 * 730, true)]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public async Task Messages_of_the_wrong_form_end_the_connection(int length, bool binary)
    {
        await using TestServer server = await TestServer.Start();
        using ClientWebSocket caller = await Call(server);
        await caller.SendAsync(new byte[length], binary ? WebSocketMessageType.Binary : WebSocketMessageType.Text, true, CancellationToken.None);
        await Until(server, (JsonElement l) => l.GetProperty("state").GetString() == "none");
        Assert.Equal(0, await server.Server.Host.Ask(() => server.Server.Host.Computer.Serial.Cable.Waiting));
    }

    [Fact]
    public async Task A_number_that_is_no_tryte_ends_the_connection()
    {
        await using TestServer server = await TestServer.Start();
        using ClientWebSocket caller = await Call(server);
        await caller.SendAsync(BitConverter.GetBytes((short)9842), WebSocketMessageType.Binary, true, CancellationToken.None);
        await Until(server, (JsonElement l) => l.GetProperty("state").GetString() == "none");
    }

    /// <summary>A page always sends Origin and cannot add headers. Neither a foreign page nor our own may be the other computer.</summary>
    [Theory]
    [InlineData("http://evil.example", "5117")]
    [InlineData("http://localhost:5173", "5117")]
    [InlineData("own", "5117")]
    [InlineData("null", "5117")]
    [InlineData(null, null)]
    [InlineData(null, "")]
    [InlineData(null, "0")]
    [InlineData(null, "evil.example")]
    public async Task Only_another_TernarySim_can_plug_in_a_cable(string? origin, string? header)
    {
        await using TestServer server = await TestServer.Start();
        string? sent = origin == "own" ? $"http://localhost:{PortOf(server)}" : origin;
        foreach (string path in (string[])["/ws/link", "/WS/LINK", "/ws/link/"])
        {
            using ClientWebSocket socket = Caller(sent, header);
            await Assert.ThrowsAsync<WebSocketException>(() => socket.ConnectAsync(Address(server, path), Soon()));
            Assert.Equal(HttpStatusCode.Forbidden, socket.HttpStatusCode);
        }
        Assert.Equal(SerialPlug.None, await Plug(server));
    }

    [Fact]
    public async Task Other_websites_cannot_choose_the_plug()
    {
        await using TestServer server = await TestServer.Start();
        HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Put, "/api/link") { Content = new StringContent("""{"kind":"loopback"}""") };
        request.Headers.Add("Origin", "http://evil.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await server.Http.SendAsync(request)).StatusCode);
    }

    /// <summary>
    /// The user may enter the port of anything. Only a program that answers with our protocol gets the cable, and nobody can send us on to
    /// another address.
    /// </summary>
    [Theory]
    [InlineData("web page")]
    [InlineData("other WebSocket")]
    [InlineData("redirect")]
    [InlineData("silence")]
    [InlineData("garbage")]
    public async Task Another_program_at_that_port_gets_no_cable(string behaviour)
    {
        await using TestServer a = await TestServer.Start();
        using TcpListener elsewhere = new TcpListener(IPAddress.Parse("127.0.0.2"), 0);
        elsewhere.Start();
        using TcpListener stranger = new TcpListener(IPAddress.Loopback, 0);
        stranger.Start();
        int port = ((IPEndPoint)stranger.LocalEndpoint).Port;
        int calls = 0;
        int data = 0;
        Task serving = Task.Run(async () =>
        {
            while (true)
            {
                using TcpClient client = await stranger.AcceptTcpClientAsync();
                NetworkStream stream = client.GetStream();
                string request = await ReadHead(stream);
                Assert.StartsWith("GET /ws/link HTTP/1.1", request);
                string key = request.Split('\n').Single((string l) => l.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase)).Split(':')[1].Trim();
                string accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                string? answer = behaviour switch
                {
                    "web page" => "HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nhi",
                    "other WebSocket" => $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n",
                    "redirect" => $"HTTP/1.1 302 Found\r\nLocation: ws://{elsewhere.LocalEndpoint}/ws/link\r\nContent-Length: 0\r\n\r\n",
                    "garbage" => "220 mail.example ESMTP\r\n",
                    _ => null,
                };
                if (answer is not null)
                {
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(answer));
                }
                Interlocked.Increment(ref calls);
                if (behaviour == "other WebSocket")
                {
                    byte[] some = new byte[100];
                    Interlocked.Add(ref data, await stream.ReadAsync(some).AsTask().ContinueWith((Task<int> t) => t.IsCompletedSuccessfully ? t.Result : 0));
                }
                else if (behaviour == "silence")
                {
                    await Task.Delay(4000);
                }
            }
        });
        await Choose(a, Cable(port));
        await Until(a, (JsonElement l) =>
        {
            Assert.NotEqual("connected", l.GetProperty("state").GetString());
            return Volatile.Read(ref calls) >= 2;
        });
        Assert.False(serving.IsFaulted, serving.Exception?.ToString());
        Assert.False(elsewhere.Pending(), "The server followed the redirect to another address.");
        Assert.Equal(0, Volatile.Read(ref data));
        Assert.Equal(SerialPlug.None, await Plug(a));
        JsonElement link = await a.Get("/api/link");
        Assert.Equal("connecting", link.GetProperty("state").GetString());
        Assert.Contains(behaviour == "silence" ? "Nothing answers" : "is not a TernarySim with a serial socket", link.GetProperty("note").GetString());
    }

    [Fact]
    public async Task Characters_flow_again_after_the_other_side_was_killed_in_the_middle_of_a_transfer()
    {
        await using TestServer a = await TestServer.Start();
        TestServer b = await TestServer.Start();
        int port = PortOf(b);
        await Choose(a, Cable(port));
        await Connected(a, b);
        await Emit(a, Enumerable.Range(1, 200).Select((int i) => (short)i).ToArray());
        await b.DisposeAsync();
        await Emit(a, 7, 7, 7);
        await Until(a, (JsonElement l) => l.GetProperty("state").GetString() == "connecting");
        await using TestServer again = await TestServer.Start((ServerOptions o) => o with { Port = port });
        await Connected(a, again);
        await Emit(a, 31, 32, 33);
        Assert.Equal(new short[] { 31, 32, 33 }, await Take(again, 3));
        await Emit(again, 41);
        Assert.Equal(new short[] { 41 }, await Take(a, 1));
    }

    [Fact]
    public async Task Both_sides_can_send_at_once()
    {
        await using TestServer a = await TestServer.Start();
        await using TestServer b = await TestServer.Start();
        await Choose(a, Cable(PortOf(b)));
        await Connected(a, b);
        short[] there = Enumerable.Range(0, 2000).Select((int i) => (short)(i * 4)).ToArray();
        short[] back = Enumerable.Range(0, 2000).Select((int i) => (short)(-i * 4)).ToArray();
        await Task.WhenAll(Emit(a, there), Emit(b, back));
        Assert.Equal(there, await Take(b, there.Length));
        Assert.Equal(back, await Take(a, back.Length));
    }

    /// <summary>The machine thread, the disk and the database end after the cable. They must, whatever has happened to the cable.</summary>
    [Fact]
    public async Task A_fault_in_the_cable_does_not_keep_the_rest_of_the_server_from_ending()
    {
        TestServer a = await TestServer.Start();
        await using TestServer b = await TestServer.Start();
        await Choose(a, Cable(PortOf(b)));
        await Connected(a, b);
        // Without this table a cannot save that b has pulled the cable, and the task that dialed fails.
        using (SqliteConnection database = new SqliteConnection($"Data Source={Path.Combine(a.Folder, "data", "ternarysim.db")};Pooling=False"))
        {
            database.Open();
            using SqliteCommand command = database.CreateCommand();
            command.CommandText = "DROP TABLE settings";
            command.ExecuteNonQuery();
        }
        await Choose(b, """{"kind":"none"}""");
        await Until(a, (JsonElement l) => l.GetProperty("state").GetString() == "none");

        await Assert.ThrowsAsync<SqliteException>(() => a.Server.DisposeAsync().AsTask());
        Task<bool> answer = a.Server.Host.Ask(() => true);
        Assert.True(await Task.WhenAny(answer, Task.Delay(500)) != answer, "The machine thread is still running.");
        a.Http.Dispose();
        try
        {
            Directory.Delete(a.Folder, true);
        }
        catch (IOException)
        {
            // As in TestServer: a virus scanner may still hold a file.
        }
    }

    private static async Task<string> ReadHead(NetworkStream stream)
    {
        StringBuilder head = new StringBuilder();
        byte[] one = new byte[1];
        while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && await stream.ReadAsync(one) == 1)
        {
            head.Append((char)one[0]);
        }
        return head.ToString();
    }

    private static int PortOf(TestServer server)
    {
        return server.Http.BaseAddress!.Port;
    }

    private static string Cable(int port)
    {
        return $$"""{"kind":"cable","port":{{port}}}""";
    }

    private static async Task<HttpStatusCode> Choose(TestServer server, string json)
    {
        return (await server.Http.PutAsync("/api/link", new StringContent(json, Encoding.UTF8, "application/json"))).StatusCode;
    }

    private static Task<SerialPlug> Plug(TestServer server)
    {
        return server.Server.Host.Ask(() => server.Server.Host.Computer.Serial.Cable.Plug);
    }

    private static async Task Connected(TestServer a, TestServer b)
    {
        await Until(a, (JsonElement l) => l.GetProperty("state").GetString() == "connected");
        await Until(b, (JsonElement l) => l.GetProperty("state").GetString() == "connected");
        Assert.Equal(SerialPlug.Cable, await Plug(a));
        Assert.Equal(SerialPlug.Cable, await Plug(b));
    }

    private static async Task Until(TestServer server, Func<JsonElement, bool> condition)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(15);
        JsonElement link = await server.Get("/api/link");
        while (!condition(link))
        {
            Assert.True(DateTime.UtcNow < end, "It stayed at " + link.GetRawText());
            await Task.Delay(50);
            link = await server.Get("/api/link");
        }
    }

    /// <summary>These servers have no system, so the test plays the program: it writes to the port and lets the time pass.</summary>
    private static Task Emit(TestServer server, params short[] trytes)
    {
        return server.Server.Host.Ask(() =>
        {
            Computer computer = server.Server.Host.Computer;
            foreach (short tryte in trytes)
            {
                computer.WritePort(90, tryte);
                computer.Advance(13 * SerialPort.DefaultRate);
            }
            return true;
        });
    }

    private static async Task<short[]> Take(TestServer server, int count)
    {
        List<short> taken = new List<short>();
        DateTime end = DateTime.UtcNow.AddSeconds(60);                    // reached only when something is missing, however busy the computer is
        while (taken.Count < count && DateTime.UtcNow < end)
        {
            await server.Server.Host.Ask(() =>
            {
                Computer computer = server.Server.Host.Computer;
                for (int i = 0; i < 100; i++)
                {
                    computer.Advance(SerialPort.DefaultRate);
                    if (computer.Serial.State.Count > 0)
                    {
                        taken.Add((short)computer.ReadPort(90));
                    }
                }
                return true;
            });
            await Task.Delay(10);
        }
        return taken.ToArray();
    }

    private static Uri Address(TestServer server, string path)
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
        socket.Options.AddSubProtocol("ternarysim-link-1");
        if (origin is not null)
        {
            socket.Options.SetRequestHeader("Origin", origin);
        }
        if (header is not null)
        {
            socket.Options.SetRequestHeader("X-TernarySim-Link", header);
        }
        return socket;
    }

    private static async Task<ClientWebSocket> Call(TestServer server)
    {
        ClientWebSocket socket = Caller(null, "4999");
        await socket.ConnectAsync(Address(server, "/ws/link"), Soon());
        await Until(server, (JsonElement l) => l.GetProperty("state").GetString() == "connected");
        return socket;
    }
}
