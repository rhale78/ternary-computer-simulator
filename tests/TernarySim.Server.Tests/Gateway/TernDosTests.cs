using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using TernarySim.Server.Network.Gateway;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests.Gateway;

/// <summary>A server with TernDOS whose gateway leads only to <see cref="TestNetwork"/>.</summary>
public sealed class TernDosAtTheGateway : IAsyncLifetime
{
    internal const uint Shop = 0x5DB8D822;    // 93.184.216.34; nothing is ever sent there

    internal TestNetwork Outside { get; init; } = new TestNetwork();

    internal TestServer Server { get; private set; } = null!;

    internal TestSocket Page { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Outside.Names["shop.example"] = [Shop];
        Server = await SystemFixture.StartWithSystem((ServerOptions o) => o with { HostNetwork = Outside });
        Page = await SystemFixture.ConnectAtPrompt(Server);
        Server.Server.Gateway.Apply(TestMachine.Allow(new GatewayEntry("shop.example", [21, 23, 24, 2121]), new GatewayEntry("nobody.example", null)));
        // TernDOS looks four times a second whether there is a cable.
        await Run("ping 10.18.0.254 3", (string screen) => screen.Contains(" sent, "));
    }

    public async Task DisposeAsync()
    {
        Page.Dispose();
        await Server.DisposeAsync();
    }

    internal Task Type(string text)
    {
        return SystemFixture.Order(Page, "{'t':'text','text':'" + text.Replace("\\", @"\\").Replace("\"", "\\\"").Replace("\n", @"\n") + "'}");
    }

    internal async Task<string> Expect(Func<string, bool> condition)
    {
        string last = "";
        try
        {
            await Page.NextBlock(Block.Screen, 0, (byte[] block) => condition(last = Text(block)), 60_000);
        }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException)
        {
            Assert.Fail("It did not happen. The screen:\n" + last);
        }
        return last;
    }

    /// <summary>Runs a command on an empty screen until the prompt is back, and returns what it printed.</summary>
    internal async Task<string> Run(string command, Func<string, bool>? also = null)
    {
        await Type("cls\n");
        await Expect((string screen) => screen == @"C:\>");
        await Type(command + "\n");
        string all = await Expect((string screen) => screen.Contains('\n') && screen.EndsWith("\nC:\\>", StringComparison.Ordinal) && (also is null || also(screen)));
        int first = all.IndexOf('\n') + 1;
        return all[first..Math.Max(first, all.LastIndexOf('\n'))];
    }

    private static string Text(byte[] block)
    {
        return string.Join('\n', SystemFixture.ScreenText(block).Split('\n').Select((string line) => line.TrimEnd())).TrimEnd('\n');
    }
}

/// <summary>From the prompt of TernDOS through its own TCP/IP, the simulated wire and the gateway to servers of the test on 127.0.0.1.</summary>
public sealed class TernDosTests(TernDosAtTheGateway machine) : IClassFixture<TernDosAtTheGateway>
{
    private const uint Shop = TernDosAtTheGateway.Shop;

    [Fact]
    public async Task NSLOOKUP_finds_listed_names_only()
    {
        Assert.Matches(@"^shop\.example +93\.184\.216\.34$", await machine.Run("nslookup shop.example"));
        Assert.Equal("nobody.example: nobody has that name", await machine.Run("nslookup nobody.example"));
        Assert.Equal("secret.example: the gateway does not allow that", await machine.Run("nslookup secret.example"));
        Assert.DoesNotContain("name secret.example", machine.Outside.Tried);
    }

    [Fact]
    public async Task PING_reaches_the_gateway_and_what_is_behind_it()
    {
        machine.Outside.Pinged = (Permit permit, int _) => new PingAnswer(IcmpMessage.EchoReply, 0, permit.Address, 55);
        Assert.Contains("2 sent, 2 answered", await machine.Run("ping 10.18.0.254 2"));
        string shown = await machine.Run("ping shop.example 2");
        Assert.Contains("93.184.216.34 answers: 32 bytes there and back in ", shown);
        Assert.Contains("2 sent, 2 answered", shown);
    }

    [Fact]
    public async Task TRACERT_shows_the_gateway_and_the_routers_behind_it()
    {
        machine.Outside.Pinged = (Permit permit, int timeToLive) => timeToLive == 1
            ? new PingAnswer(IcmpMessage.TimeExceeded, 0, 0x3E010203, 64)
            : new PingAnswer(IcmpMessage.EchoReply, 0, permit.Address, 55);
        string[] lines = [.. (await machine.Run("tracert shop.example")).Split('\n').Where((string line) => Regex.IsMatch(line, @"^ *\d+ ")).Select((string line) => Regex.Replace(line.Trim(), @"\s+", " "))];
        Assert.Equal(3, lines.Length);
        Assert.Matches(@"^1 .* 10\.18\.0\.254$", lines[0]);
        Assert.Matches(@"^2 .* 62\.1\.2\.3$", lines[1]);
        Assert.Matches(@"^3 .* 93\.184\.216\.34$", lines[2]);
    }

    [Fact]
    public async Task TELNET_talks_with_a_server_outside()
    {
        TaskCompletionSource<string?> heard = new TaskCompletionSource<string?>();
        using LocalServer server = new LocalServer(async (TcpClient client) =>
        {
            using StreamReader reader = new StreamReader(client.GetStream(), Encoding.ASCII);
            await client.GetStream().WriteAsync("Who is there?\r\n"u8.ToArray());
            string? name = await reader.ReadLineAsync();
            await client.GetStream().WriteAsync(Encoding.ASCII.GetBytes($"Good day, {name}.\r\n"));
            heard.TrySetResult(name);
        });
        machine.Outside.Servers[(Shop, 23)] = server.Port;
        await machine.Type("cls\ntelnet shop.example\n");
        await machine.Expect((string screen) => screen.Contains("Who is there?"));
        await machine.Type("Anna from TernDOS\n");
        string shown = await machine.Expect((string screen) => screen.EndsWith("\nC:\\>", StringComparison.Ordinal) && screen.Contains("closed the connection"));
        Assert.Contains("Good day, Anna from TernDOS.", shown);
        Assert.Equal("Anna from TernDOS", await heard.Task.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    /// <summary>Enough bytes to fill the windows of both sides many times, there and back again.</summary>
    [Fact]
    public async Task FTP_carries_a_file_in_both_directions()
    {
        byte[] file = new byte[40_000];
        new Random(14).NextBytes(file);
        using FtpServer server = new FtpServer(file);
        machine.Outside.Servers[(Shop, 21)] = server.Port;
        machine.Outside.Servers[(Shop, FtpServer.DataPort)] = server.LocalDataPort;
        await machine.Type("cls\nftp shop.example\n");
        await machine.Expect((string screen) => screen.EndsWith("\nftp>", StringComparison.Ordinal));
        await machine.Type("bytes\nget THERE.BIN C:\\T.BIN\n");
        await machine.Expect((string screen) => screen.Contains("C:\\T.BIN, 40000 trytes") && screen.EndsWith("\nftp>", StringComparison.Ordinal));
        await machine.Type("put C:\\T.BIN BACK.BIN\n");
        await machine.Expect((string screen) => screen.Contains("40000 bytes sent") && screen.EndsWith("\nftp>", StringComparison.Ordinal));
        Assert.Equal(file, await server.Stored.WaitAsync(TimeSpan.FromSeconds(10)));
        await machine.Type("quit\n");
        await machine.Expect((string screen) => screen.EndsWith("\nC:\\>", StringComparison.Ordinal));
    }

    /// <summary>For TCP the gateway answers with a reset, whether the list does not open the port or nobody is there. Neither may look like the other.</summary>
    [Fact]
    public async Task A_refusal_says_what_can_be_the_reason()
    {
        Assert.Equal("shop.example: the gateway does not allow that, or nobody answers there", await machine.Run("telnet shop.example 81"));
        Assert.DoesNotContain("tcp 93.184.216.34:81", machine.Outside.Tried);
        Assert.Equal("shop.example: the gateway does not allow that, or nobody answers there", await machine.Run("telnet shop.example 24"));
        Assert.Contains("tcp 93.184.216.34:24", machine.Outside.Tried);
        Assert.Equal("secret.example: the gateway does not allow that", await machine.Run("telnet secret.example"));
        Assert.Contains("the gateway does not allow that", await machine.Run("ping 62.1.2.3 1"));
        // In its own street the machine knows better.
        Assert.Equal("localhost: nobody listens at that port", await machine.Run("telnet localhost 4444"));
    }

    /// <summary>Just enough of RFC 959 for GET and PUT.</summary>
    private sealed class FtpServer : IDisposable
    {
        public const int DataPort = 2121;

        private readonly TaskCompletionSource<byte[]> _stored = new TaskCompletionSource<byte[]>();
        private readonly Channel<Func<Stream, Task>> _jobs = Channel.CreateUnbounded<Func<Stream, Task>>();
        private readonly LocalServer _control;
        private readonly LocalServer _data;

        public FtpServer(byte[] file)
        {
            _data = new LocalServer(async (TcpClient client) => await (await _jobs.Reader.ReadAsync())(client.GetStream()));
            _control = new LocalServer(async (TcpClient client) =>
            {
                using StreamReader reader = new StreamReader(client.GetStream(), Encoding.ASCII);
                await Say("220 ready");
                while (await reader.ReadLineAsync() is string line)
                {
                    switch (line.Split(' ')[0])
                    {
                        case "USER":
                            await Say("230 come in");
                            break;
                        case "TYPE":
                            await Say("200 good");
                            break;
                        case "PASV":
                            await Say($"227 Passive (93,184,216,34,{DataPort / 256},{DataPort % 256})");
                            break;
                        case "RETR":
                            await Carry(async (Stream stream) => await stream.WriteAsync(file));
                            break;
                        case "STOR":
                            await Carry(async (Stream stream) =>
                            {
                                using MemoryStream all = new MemoryStream();
                                await stream.CopyToAsync(all);
                                _stored.TrySetResult(all.ToArray());
                            });
                            break;
                        case "QUIT":
                            await Say("221 goodbye");
                            return;
                        default:
                            await Say("502 no");
                            break;
                    }
                }

                async Task Say(string text)
                {
                    await client.GetStream().WriteAsync(Encoding.ASCII.GetBytes(text + "\r\n"));
                }

                async Task Carry(Func<Stream, Task> job)
                {
                    TaskCompletionSource done = new TaskCompletionSource();
                    await Say("150 here it is");
                    await _jobs.Writer.WriteAsync(async (Stream stream) =>
                    {
                        await job(stream);
                        done.SetResult();
                    });
                    await done.Task;
                    await Say("226 complete");
                }
            });
        }

        public int Port => _control.Port;

        public int LocalDataPort => _data.Port;

        public Task<byte[]> Stored => _stored.Task;

        public void Dispose()
        {
            _control.Dispose();
            _data.Dispose();
        }
    }
}
