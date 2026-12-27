using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using TernarySim.Server.Network.Gateway;

namespace TernarySim.Server.Tests.Gateway;

/// <summary>The sockets of the host, here only toward 127.0.0.1, and the rule that nobody else in the gateway has any.</summary>
public class HostNetworkTests
{
    private const uint Loopback = 0x7F000001;

    private readonly HostNetwork _host = new HostNetwork();

    [Fact]
    public async Task TCP_to_this_computer()
    {
        using LocalServer server = LocalServer.Echo();
        using IHostConnection connection = await _host.Connect(new Permit(GatewayProtocol.Tcp, Loopback, server.Port, null), CancellationToken.None);
        await connection.Stream.WriteAsync("hello"u8.ToArray());
        await connection.EndSending();
        Assert.Equal("hello", await new StreamReader(connection.Stream).ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task A_port_nobody_has()
    {
        int port;
        using (TcpListener unused = new TcpListener(IPAddress.Loopback, 0))
        {
            unused.Start();
            port = ((IPEndPoint)unused.LocalEndpoint).Port;
        }
        IOException refusal = await Assert.ThrowsAsync<IOException>(() => _host.Connect(new Permit(GatewayProtocol.Tcp, Loopback, port, null), CancellationToken.None));
        Assert.Equal("The computer there refused the connection.", refusal.Message);
        using IHostDatagrams datagrams = _host.Open(new Permit(GatewayProtocol.Udp, Loopback, port, null));
        await datagrams.Send([1], CancellationToken.None);
        Assert.Null(await datagrams.Receive(new CancellationTokenSource(10_000).Token));
    }

    [Fact]
    public async Task UDP_to_this_computer()
    {
        using UdpClient server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using IHostDatagrams datagrams = _host.Open(new Permit(GatewayProtocol.Udp, Loopback, ((IPEndPoint)server.Client.LocalEndPoint!).Port, null));
        await datagrams.Send("hello"u8.ToArray(), CancellationToken.None);
        UdpReceiveResult got = await server.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("hello", Encoding.ASCII.GetString(got.Buffer));
        await server.SendAsync("you"u8.ToArray(), got.RemoteEndPoint);
        Assert.Equal("you"u8.ToArray(), await datagrams.Receive(new CancellationTokenSource(10_000).Token));
    }

    /// <summary>Without administrator rights: Windows has a call of its own for it, and Linux and macOS have the program ping.</summary>
    [Fact]
    public async Task A_ping_to_this_computer()
    {
        PingAnswer? answer = await _host.Ping(new Permit(GatewayProtocol.Ping, Loopback, 0, null), 5, "hello"u8.ToArray(), CancellationToken.None);
        Assert.Equal((IcmpMessage.EchoReply, Loopback), (answer!.Type, answer.From));
    }

    [Fact]
    public async Task A_permit_is_good_for_its_protocol_only()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _host.Connect(new Permit(GatewayProtocol.Udp, Loopback, 9, null), CancellationToken.None));
        Assert.Throws<ArgumentException>(() => _host.Open(new Permit(GatewayProtocol.Ping, Loopback, 9, null)));
        await Assert.ThrowsAsync<ArgumentException>(() => _host.Ping(new Permit(GatewayProtocol.Tcp, Loopback, 9, null), 5, [], CancellationToken.None));
    }

    [Fact]
    public void The_addresses_of_this_computer_are_known()
    {
        foreach (UnicastIPAddressInformation one in NetworkInterface.GetAllNetworkInterfaces().SelectMany((NetworkInterface n) => n.GetIPProperties().UnicastAddresses))
        {
            if (one.Address.AddressFamily == AddressFamily.InterNetwork)
            {
                Assert.True(_host.IsOwnAddress(Ip4.From(one.Address)), one.Address.ToString());
            }
        }
        Assert.False(_host.IsOwnAddress(0x5DB8D822));
    }

    /// <summary>Whoever adds a socket elsewhere goes around the policy. This looks at the sources, because no other test would notice.</summary>
    [Fact]
    public void Only_one_file_opens_sockets_and_only_the_policy_gives_permits()
    {
        string folder = Path.Combine(Path.GetDirectoryName(Here())!, "..", "..", "..", "src", "TernarySim.Server", "Network", "Gateway");
        Dictionary<string, string> files = Directory.GetFiles(folder, "*.cs").ToDictionary((string f) => Path.GetFileName(f), File.ReadAllText);
        Assert.Equal(["HostNetwork.cs"], With(@"System\.Net\.Sockets|\bnew Socket\b|TcpClient|UdpClient|TcpListener|HttpClient|WebRequest|new Ping\b|\bDns\.|SslStream|NetworkStream|Process\.Start"));
        Assert.Equal(["GatewayPolicy.cs"], With(@"new Permit\b"));
        Assert.Equal(["NameLookup.cs"], With(@"\.Resolve\("));

        string[] With(string pattern)
        {
            return [.. files.Where((KeyValuePair<string, string> f) => Regex.IsMatch(f.Value, pattern)).Select((KeyValuePair<string, string> f) => f.Key).Order()];
        }
    }

    private static string Here([CallerFilePath] string path = "")
    {
        return path;
    }
}
