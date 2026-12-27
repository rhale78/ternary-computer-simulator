using System.Collections.Concurrent;
using TernarySim.Server.Network.Gateway;

namespace TernarySim.Server.Tests.Gateway;

/// <summary>
/// The Internet for tests: some addresses lead to servers of the test on 127.0.0.1, everything else leads nowhere. Whatever the gateway tries to
/// reach is written down, so a test can also see what was not tried.
/// </summary>
internal sealed class TestNetwork(IHostNetwork? real = null) : IHostNetwork
{
    private readonly IHostNetwork _real = real ?? new HostNetwork();

    /// <summary>Address and port, and the port on 127.0.0.1 behind them.</summary>
    public ConcurrentDictionary<(uint Address, int Port), int> Servers { get; } = new ConcurrentDictionary<(uint Address, int Port), int>();

    /// <summary>Null for a name server that does not answer.</summary>
    public ConcurrentDictionary<string, uint[]?> Names { get; } = new ConcurrentDictionary<string, uint[]?>();

    public Func<Permit, int, PingAnswer?> Pinged { get; set; } = (Permit _, int _) => null;

    /// <summary>Addresses that swallow connections without an answer.</summary>
    public ConcurrentDictionary<uint, bool> Silent { get; } = new ConcurrentDictionary<uint, bool>();

    public ConcurrentQueue<string> Tried { get; } = new ConcurrentQueue<string>();

    public uint Own { get; set; }

    /// <summary>Names whose answer the test holds back.</summary>
    public ConcurrentDictionary<string, Task> Slow { get; } = new ConcurrentDictionary<string, Task>();

    /// <summary>Runs in the middle of a check of the policy.</summary>
    public Action? Checking { get; set; }

    /// <summary>Puts something around a connection that has just been opened, or fails in its place.</summary>
    public Func<IHostConnection, IHostConnection> Opened { get; set; } = (IHostConnection connection) => connection;

    public bool IsOwnAddress(uint address)
    {
        Checking?.Invoke();
        return address == Own;
    }

    public async Task<IReadOnlyList<uint>> Resolve(string name, CancellationToken stop)
    {
        Tried.Enqueue("name " + name);
        if (Slow.TryGetValue(name, out Task? wait))
        {
            await wait.WaitAsync(stop);
        }
        return Names.TryGetValue(name, out uint[]? found)
            ? found is null ? throw new IOException("The name server did not answer.") : found
            : [];
    }

    public async Task<IHostConnection> Connect(Permit permit, CancellationToken stop)
    {
        Tried.Enqueue($"tcp {Ip4.Text(permit.Address)}:{permit.Port}");
        if (Silent.ContainsKey(permit.Address))
        {
            await Task.Delay(Timeout.Infinite, stop);
        }
        return Servers.TryGetValue((permit.Address, permit.Port), out int port)
            ? Opened(await _real.Connect(new Permit(GatewayProtocol.Tcp, 0x7F000001, port, null), stop))
            : throw new IOException("Nobody answered.");
    }

    public IHostDatagrams Open(Permit permit)
    {
        Tried.Enqueue($"udp {Ip4.Text(permit.Address)}:{permit.Port}");
        return Servers.TryGetValue((permit.Address, permit.Port), out int port)
            ? _real.Open(new Permit(GatewayProtocol.Udp, 0x7F000001, port, null))
            : throw new IOException("There is no way to this address.");
    }

    public Task<PingAnswer?> Ping(Permit permit, int timeToLive, byte[] data, CancellationToken stop)
    {
        Tried.Enqueue($"ping {Ip4.Text(permit.Address)} {timeToLive}");
        return Task.FromResult(Pinged(permit, timeToLive));
    }
}
