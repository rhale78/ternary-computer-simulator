namespace TernarySim.Server.Network.Gateway;

/// <summary>
/// The door to the real network. Everything the gateway does outside goes through here, and everything but the question for a name needs a
/// <see cref="Permit"/> of the policy. Tests put in one that ends on this computer.
/// </summary>
internal interface IHostNetwork
{
    /// <summary>Whether the address belongs to one of the network adapters of this computer.</summary>
    bool IsOwnAddress(uint address);

    /// <summary>Asks the resolver of the host. Only the name lookup calls this, after it has asked the policy.</summary>
    /// <returns>The IPv4 addresses; none when there is no such name.</returns>
    /// <exception cref="IOException">The resolver did not answer.</exception>
    Task<IReadOnlyList<uint>> Resolve(string name, CancellationToken stop);

    /// <exception cref="IOException">Nobody answered or the connection was refused.</exception>
    Task<IHostConnection> Connect(Permit permit, CancellationToken stop);

    /// <exception cref="IOException">The host has no way to this address.</exception>
    IHostDatagrams Open(Permit permit);

    /// <returns>Null when no answer came.</returns>
    Task<PingAnswer?> Ping(Permit permit, int timeToLive, byte[] data, CancellationToken stop);
}

/// <summary>An open TCP connection of the host.</summary>
internal interface IHostConnection : IDisposable
{
    Stream Stream { get; }

    /// <summary>Tells the other side that nothing more comes. Receiving goes on.</summary>
    Task EndSending();
}

/// <summary>A UDP port of the host that speaks with one address only.</summary>
internal interface IHostDatagrams : IDisposable
{
    Task Send(byte[] data, CancellationToken stop);

    /// <returns>The next datagram, or null when the other side says that nobody has the port.</returns>
    Task<byte[]?> Receive(CancellationToken stop);
}

/// <summary>What came back for a ping.</summary>
/// <param name="Type">The ICMP type: echo reply, unreachable or time exceeded.</param>
/// <param name="From">Who answered.</param>
/// <param name="TimeToLive">What was left of it on arrival, as far as the host says so.</param>
internal sealed record PingAnswer(byte Type, byte Code, uint From, int TimeToLive);
