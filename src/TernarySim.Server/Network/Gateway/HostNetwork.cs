using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace TernarySim.Server.Network.Gateway;

/// <summary>
/// The sockets of this computer. The only file of the gateway that opens any, and only to the address in a <see cref="Permit"/>, never to a name:
/// between the check and the connection nobody can put another address in its place. No proxy, no redirect.
/// </summary>
internal sealed class HostNetwork : IHostNetwork
{
    private static readonly TimeSpan PingPatience = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan OwnAddressesLast = TimeSpan.FromSeconds(10);

    private readonly Lock _gate = new Lock();
    private HashSet<uint>? _own;
    private long _ownRead = -1;

    public bool IsOwnAddress(uint address)
    {
        lock (_gate)
        {
            if (_ownRead < 0 || TimeProvider.System.GetElapsedTime(_ownRead) > OwnAddressesLast)
            {
                _own = ReadOwnAddresses() ?? _own;
                _ownRead = TimeProvider.System.GetTimestamp();
            }
            // If the host does not tell its addresses, any address could be one: then none is public.
            return _own?.Contains(address) ?? true;
        }
    }

    public async Task<IReadOnlyList<uint>> Resolve(string name, CancellationToken stop)
    {
        try
        {
            IPAddress[] found = await Dns.GetHostAddressesAsync(name, AddressFamily.InterNetwork, stop);
            return [.. found.Where((IPAddress address) => address.AddressFamily == AddressFamily.InterNetwork).Select(Ip4.From)];
        }
        catch (SocketException e) when (e.SocketErrorCode is SocketError.HostNotFound or SocketError.NoData)
        {
            return [];
        }
        catch (SocketException e)
        {
            throw new IOException("The name server did not answer.", e);
        }
    }

    public async Task<IHostConnection> Connect(Permit permit, CancellationToken stop)
    {
        Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(TargetOf(permit, GatewayProtocol.Tcp), stop);
            return new Connection(socket);
        }
        catch (SocketException e)
        {
            socket.Dispose();
            throw new IOException(e.SocketErrorCode switch
            {
                SocketError.ConnectionRefused => "The computer there refused the connection.",
                SocketError.HostUnreachable or SocketError.NetworkUnreachable => "There is no way to this address.",
                _ => "Nobody answered.",
            }, e);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public IHostDatagrams Open(Permit permit)
    {
        Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            // Connected, so that the system lets in only what comes from there.
            socket.Connect(TargetOf(permit, GatewayProtocol.Udp));
            return new Datagrams(socket);
        }
        catch (SocketException e)
        {
            socket.Dispose();
            throw new IOException("There is no way to this address.", e);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public async Task<PingAnswer?> Ping(Permit permit, int timeToLive, byte[] data, CancellationToken stop)
    {
        using Ping ping = new Ping();
        PingReply reply;
        try
        {
            IPAddress target = TargetOf(permit, GatewayProtocol.Ping).Address;
            try
            {
                reply = await ping.SendPingAsync(target, PingPatience, data, new PingOptions(timeToLive, true), stop);
            }
            catch (PlatformNotSupportedException)
            {
                // Linux without special rights: .NET then uses the program ping, which cannot send our own data. The answer has it from the question.
                reply = await ping.SendPingAsync(target, PingPatience, [], new PingOptions(timeToLive, true), stop);
            }
        }
        catch (PlatformNotSupportedException)
        {
            // No program ping either.
            return null;
        }
        catch (PingException)
        {
            return null;
        }
        (byte Type, byte Code)? answer = reply.Status switch
        {
            IPStatus.Success => (IcmpMessage.EchoReply, (byte)0),
            IPStatus.TtlExpired or IPStatus.TimeExceeded or IPStatus.TtlReassemblyTimeExceeded => (IcmpMessage.TimeExceeded, (byte)0),
            IPStatus.DestinationNetworkUnreachable => (IcmpMessage.Unreachable, IcmpMessage.NoNetwork),
            IPStatus.DestinationHostUnreachable => (IcmpMessage.Unreachable, IcmpMessage.NoHost),
            IPStatus.DestinationProtocolUnreachable => (IcmpMessage.Unreachable, IcmpMessage.NoProtocol),
            IPStatus.DestinationPortUnreachable => (IcmpMessage.Unreachable, IcmpMessage.NoPort),
            IPStatus.PacketTooBig => (IcmpMessage.Unreachable, IcmpMessage.TooLong),
            _ => null,
        };
        return answer is (byte type, byte code) && reply.Address.AddressFamily == AddressFamily.InterNetwork
            ? new PingAnswer(type, code, Ip4.From(reply.Address), reply.Options?.Ttl ?? 0)
            : null;
    }

    private static IPEndPoint TargetOf(Permit permit, GatewayProtocol protocol)
    {
        return permit.Protocol == protocol
            ? new IPEndPoint(Ip4.ToHost(permit.Address), permit.Port)
            : throw new ArgumentException($"This permit is for {permit.Protocol}.", nameof(permit));
    }

    private static HashSet<uint>? ReadOwnAddresses()
    {
        try
        {
            return [.. NetworkInterface.GetAllNetworkInterfaces()
                .SelectMany((NetworkInterface adapter) => adapter.GetIPProperties().UnicastAddresses)
                .Where((UnicastIPAddressInformation one) => one.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select((UnicastIPAddressInformation one) => Ip4.From(one.Address))];
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }

    private sealed class Connection(Socket socket) : IHostConnection
    {
        public Stream Stream { get; } = new NetworkStream(socket, true);

        public Task EndSending()
        {
            try
            {
                socket.Shutdown(SocketShutdown.Send);
            }
            catch (SocketException e)
            {
                throw new IOException("The connection is gone.", e);
            }
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            Stream.Dispose();
        }
    }

    private sealed class Datagrams(Socket socket) : IHostDatagrams
    {
        /// <summary>For the longest datagram there is. What the machine cannot take is dropped later.</summary>
        private readonly byte[] _buffer = new byte[65536];

        public async Task Send(byte[] data, CancellationToken stop)
        {
            try
            {
                await socket.SendAsync(data, SocketFlags.None, stop);
            }
            catch (SocketException)
            {
                // Lost, as datagrams may get lost. Windows reports here what became of an earlier one; Receive hears of it too.
            }
        }

        public async Task<byte[]?> Receive(CancellationToken stop)
        {
            try
            {
                int length = await socket.ReceiveAsync(_buffer, SocketFlags.None, stop);
                return _buffer[..length];
            }
            catch (SocketException e) when (e.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionRefused)
            {
                return null;
            }
            catch (SocketException e)
            {
                throw new IOException("The connection is gone.", e);
            }
        }

        public void Dispose()
        {
            socket.Dispose();
        }
    }
}
