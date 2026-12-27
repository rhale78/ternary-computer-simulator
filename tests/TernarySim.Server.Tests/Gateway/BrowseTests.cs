using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using TernarySim.Server.Network.Gateway;

namespace TernarySim.Server.Tests.Gateway;

/// <summary>BROWSE and what is behind the gateway: names of the Internet, and refusals. All servers are of the test, on 127.0.0.1.</summary>
public sealed class BrowseTests
{
    private const uint Shop = TernDosAtTheGateway.Shop;

    [Fact]
    public async Task A_name_of_the_list_is_shown_and_another_one_is_refused()
    {
        ConcurrentQueue<string> asked = new ConcurrentQueue<string>();
        using LocalServer open = new LocalServer(async (TcpClient client) => await Serve(client.GetStream(), "http", asked));
        TernDosAtTheGateway machine = new TernDosAtTheGateway { Outside = new TestNetwork() };
        await machine.InitializeAsync();
        try
        {
            machine.Outside.Servers[(Shop, 80)] = open.Port;
            machine.Server.Server.Gateway.Apply(TestMachine.Allow(new GatewayEntry("shop.example", [80])));
            await machine.Type("cls\nbrowse shop.example\n");
            await machine.Expect((string screen) => screen.Contains("A page by http ") && screen.Contains("F10 Menu"));
            Assert.Equal(["http GET / HTTP/1.1"], asked);
            await Key(machine, 88, alt: true);
            await machine.Expect((string screen) => screen.EndsWith(@"C:\>", StringComparison.Ordinal));
            await machine.Type("cls\nbrowse secret.example\n");
            await machine.Expect((string screen) => screen.Contains("secret.example cannot be reached: the gateway does not allow that."));
            Assert.DoesNotContain("name secret.example", machine.Outside.Tried);
        }
        finally
        {
            await machine.DisposeAsync();
        }
    }

    internal static async Task Serve(Stream stream, string scheme, ConcurrentQueue<string> asked)
    {
        using StreamReader reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
        string line = await reader.ReadLineAsync() ?? "";
        asked.Enqueue($"{scheme} {line}");
        while (!string.IsNullOrEmpty(await reader.ReadLineAsync()))
        {
        }
        string answer = line.Contains("/leave", StringComparison.Ordinal)
            ? "HTTP/1.1 302 Found\r\nLocation: http://shop.example/open\r\nContent-Length: 0\r\n\r\n"
            : line.StartsWith("POST /keep", StringComparison.Ordinal)
            ? "HTTP/1.1 307 Again\r\nLocation: http://shop.example/open\r\nContent-Length: 0\r\n\r\n"
            : $"HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nConnection: close\r\n\r\n<p>A page by {scheme} <a href='http://shop.example/open'>open</a> <a href=leave>leave</a><form method=post action=keep><input type=hidden name=a value=b><input type=submit value=Send></form>";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(answer));
    }

    internal static async Task Key(TernDosAtTheGateway machine, int code, bool alt = false)
    {
        foreach (string down in new[] { "true", "false" })
        {
            await SystemFixture.Order(machine.Page, $"{{'t':'key','code':{code},'char':0,'down':{down},'shift':false,'ctrl':false,'alt':{(alt ? "true" : "false")}}}");
        }
    }
}
