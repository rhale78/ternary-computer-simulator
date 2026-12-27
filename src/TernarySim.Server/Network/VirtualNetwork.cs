using System.Globalization;
using System.Net.WebSockets;
using System.Text.Json;
using TernarySim.Machine;
using TernarySim.Server.Link;
using TernarySim.Server.Machine;
using TernarySim.Server.Network.Gateway;
using TernarySim.Server.Web;
using TernarySim.Storage;

namespace TernarySim.Server.Network;

/// <summary>
/// The network between copies of TernarySim on this computer. One of them is the switch and has station 1. The others plug into it by its port
/// and get a station number from it, 2 to 13. It passes every frame on to the station the frame is for, or to all others.
/// Whoever plugs in keeps trying while the switch is away. There is no address to choose, only a port, so this network ends at this computer.
/// Datagrams for the outside go to station 14, the gateway, if the user has switched it on: see <see cref="Gateway.InternetGateway"/>.
/// </summary>
/// <remarks>
/// A message between two servers is one frame, exactly as the chip sent it, with its check at the end. Only the first message from the switch is
/// something else: a single tryte, the station number.
/// </remarks>
public sealed class VirtualNetwork : IAsyncDisposable
{
    public const int SwitchStation = 1;

    /// <summary>Not reachable through /api/settings, whose keys cannot contain a slash.</summary>
    private const string SettingKey = "network/plug";

    /// <summary>Frames of the gateway that the machine thread has not taken yet.</summary>
    private const int MostWaiting = 256;

    private readonly Lock _gate = new Lock();
    private readonly MachineHost _host;
    private readonly AppDatabase _database;
    private readonly CancellationTokenSource _stop;
    private readonly LinkCaller _caller;

    /// <summary>For the switch: who is plugged in, by station number.</summary>
    private readonly LinkLine?[] _places = new LinkLine?[NetworkCable.MaxStation + 1];

    private NetworkChoice _choice = new NetworkChoice(NetworkChoice.None);

    /// <summary>For the others: the connection to the switch.</summary>
    private LinkLine? _uplink;

    /// <summary>The number of this machine, 0 while it is not on the network.</summary>
    private int _station;

    /// <summary>The number it had last at this switch. It asks for it again.</summary>
    private int _lastStation;
    private string? _note;
    private CancellationTokenSource? _dialing;
    private Task _dial = Task.CompletedTask;
    private long _lost;
    private int _waiting;
    private int _ownPort;

    /// <summary>Takes the frames for station 14. Null while the gateway is off.</summary>
    private Action<short[]>? _gateway;

    /// <summary>
    /// The server was started with --no-internet. Then nothing goes to or comes from a gateway, also not from the one of another copy whose
    /// switch this one is plugged into. (Added 2026-12-26: the lock was only at the own gateway.)
    /// </summary>
    internal bool NoInternet { get; init; }

    public VirtualNetwork(MachineHost host, AppDatabase database, CancellationToken stop)
        : this(host, database, stop, LinkCaller.Direct(), Task.Delay)
    {
    }

    /// <summary>For tests, which put in a network and a way to wait of their own.</summary>
    internal VirtualNetwork(
        MachineHost host, AppDatabase database, CancellationToken stop, HttpMessageHandler network, Func<TimeSpan, CancellationToken, Task> wait)
    {
        _host = host;
        _database = database;
        _stop = CancellationTokenSource.CreateLinkedTokenSource(stop);
        _caller = new LinkCaller(network, wait);
        host.CyclesRan += Collect;
    }

    /// <summary>Plugs in what was there the last time. Only now the own port is known.</summary>
    public void Start(int ownPort)
    {
        lock (_gate)
        {
            _ownPort = ownPort;
            NetworkChoice nothing = new NetworkChoice(NetworkChoice.None);
            NetworkChoice saved = Saved() ?? nothing;
            _note = Problem(saved);
            _choice = _note is null ? saved : nothing;
            Begin();
        }
    }

    public async Task<NetworkStatus> Describe()
    {
        (long sent, long received, long errors) = await _host.Ask(() =>
        {
            NetworkCable cable = _host.Computer.Network.Cable;
            return (cable.Sent, cable.Received, cable.Dropped + cable.Damaged);
        });
        lock (_gate)
        {
            List<NetworkStation> others = new List<NetworkStation>();
            for (int i = 0; i < _places.Length; i++)
            {
                if (_places[i] is LinkLine line)
                {
                    others.Add(new NetworkStation(i, line.Partner));
                }
            }
            string state = _choice.Kind != NetworkChoice.Plug ? _choice.Kind : _station != 0 ? "connected" : "connecting";
            return new NetworkStatus(
                _choice.Kind, _choice.Port, state, _station, _ownPort, others, sent, received, errors + Interlocked.Read(ref _lost), _station == 0 ? _note : null);
        }
    }

    /// <summary>Another choice was made: stations may have other numbers now.</summary>
    internal event Action? Rewired;

    /// <summary>The gateway of the switch counts here, not the own one.</summary>
    internal bool IsPlug
    {
        get
        {
            lock (_gate)
            {
                return _choice.Kind == NetworkChoice.Plug;
            }
        }
    }

    /// <summary>The ports of the other copies on this computer that are known here.</summary>
    internal IReadOnlyList<int> Partners
    {
        get
        {
            lock (_gate)
            {
                return [.. _places.OfType<LinkLine>().Select((LinkLine line) => line.Partner), .. _choice.Port is int port ? [port] : Array.Empty<int>()];
            }
        }
    }

    /// <summary>Joins the gateway to the network, or takes it off with null. A machine without a cable has a network as long as there is one.</summary>
    internal void SetGateway(Action<short[]>? take)
    {
        lock (_gate)
        {
            _gateway = take;
            if (_ownPort != 0 && _choice.Kind == NetworkChoice.None)
            {
                SetStation(OwnStation());
            }
        }
    }

    /// <summary>A frame from the gateway, for one station. Never waits.</summary>
    internal void FromGateway(short[] frame)
    {
        lock (_gate)
        {
            if (_gateway is null || _choice.Kind == NetworkChoice.Plug)
            {
                return;
            }
            if (frame[0] != SwitchStation)
            {
                SendOut(GatewayFrame.Station, frame);
                return;
            }
        }
        // The gateway cannot wait as the others do in Deliver, so what is too much for a machine that is busy or stands still is lost.
        if (Interlocked.Increment(ref _waiting) > MostWaiting)
        {
            Interlocked.Decrement(ref _waiting);
            Interlocked.Increment(ref _lost);
            return;
        }
        _host.Post(() =>
        {
            Interlocked.Decrement(ref _waiting);
            _host.Computer.Network.Cable.Receive(frame);
        });
    }

    public void Choose(NetworkChoice choice)
    {
        NetworkChoice wanted = choice.Kind == NetworkChoice.Plug ? choice : new NetworkChoice(choice.Kind);
        lock (_gate)
        {
            if (Problem(wanted) is string problem)
            {
                throw ApiException.Bad(problem);
            }
            if (wanted == _choice)
            {
                return;
            }
            HangUp();
            foreach (LinkLine line in _places.Append(_uplink).OfType<LinkLine>())
            {
                line.Unplug();
            }
            Array.Clear(_places);
            _uplink = null;
            _note = null;
            _lastStation = 0;
            _choice = wanted;
            _database.SetSetting(SettingKey, JsonSerializer.Serialize(wanted, NetworkJson.Default.NetworkChoice));
            Begin();
        }
        Rewired?.Invoke();
    }

    /// <summary>Somebody plugs into this switch. Runs as long as the connection lasts.</summary>
    public async Task Accept(HttpContext context)
    {
        if (NetworkHandshake.Check(context.Request) is string refusal)
        {
            throw new ApiException(StatusCodes.Status403Forbidden, refusal);
        }
        if (!context.WebSockets.IsWebSocketRequest || !context.WebSockets.WebSocketRequestedProtocols.Contains(NetworkHandshake.Protocol))
        {
            throw ApiException.Bad($"This address speaks WebSocket with the protocol {NetworkHandshake.Protocol}.");
        }
        LinkLine line = new LinkLine(LinkHandshake.PortOf(context.Request, NetworkHandshake.Header)!.Value, NetworkCable.MaxTrytes);
        int station;
        lock (_gate)
        {
            if (_ownPort == 0 || _choice.Kind != NetworkChoice.Switch)
            {
                throw ApiException.Conflict("This TernarySim is not the switch of a network.");
            }
            station = PlaceFor(line.Partner, NetworkHandshake.WishOf(context.Request));
            if (station == 0)
            {
                throw new ApiException(StatusCodes.Status503ServiceUnavailable, "All places on this switch are taken.");
            }
            // The same computer again: it has restarted, and we have not noticed yet.
            _places[station]?.Abort();
            _places[station] = line;
            line.Send([(short)station]);
        }
        try
        {
            using WebSocket socket = await context.WebSockets.AcceptWebSocketAsync(NetworkHandshake.Protocol);
            await line.Run(socket, (short[] frame) => PassOn(station, line, frame), _stop.Token);
        }
        finally
        {
            lock (_gate)
            {
                if (_places[station] == line)
                {
                    _places[station] = null;
                }
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        try
        {
            await _dial;
        }
        finally
        {
            _host.CyclesRan -= Collect;
            lock (_gate)
            {
                HangUp();
            }
            _caller.Dispose();
        }
    }

    /// <returns>True when there was a connection, which has ended now.</returns>
    private async Task<bool> Call(int port, CancellationToken stop)
    {
        using ClientWebSocket socket = new ClientWebSocket();
        socket.Options.SetRequestHeader(NetworkHandshake.Header, _ownPort.ToString(CultureInfo.InvariantCulture));
        if (Volatile.Read(ref _lastStation) is int wish and not 0)
        {
            socket.Options.SetRequestHeader(NetworkHandshake.StationHeader, wish.ToString(CultureInfo.InvariantCulture));
        }
        CallResult result = await _caller.Connect(socket, port, NetworkHandshake.Path, NetworkHandshake.Protocol, stop);
        LinkLine line = new LinkLine(port, NetworkCable.MaxTrytes);
        lock (_gate)
        {
            if (stop.IsCancellationRequested)
            {
                return false;
            }
            if (result != CallResult.Connected)
            {
                _note = result switch
                {
                    CallResult.Refused => $"The TernarySim at port {port} is not the switch. Choose \"Be the switch\" there.",
                    CallResult.Full => $"The switch at port {port} has no free place.",
                    CallResult.Silent => $"Nothing answers at port {port} yet.",
                    _ => $"The program at port {port} is not a TernarySim with a network.",
                };
                return false;
            }
            _uplink = line;
        }
        try
        {
            await line.Run(socket, (short[] frame) => FromSwitch(line, frame), _stop.Token);
        }
        finally
        {
            lock (_gate)
            {
                if (_uplink == line)
                {
                    _uplink = null;
                    SetStation(0);
                    _note = $"The connection to the switch at port {port} broke off.";
                }
            }
        }
        return true;
    }

    /// <summary>A message from the switch: first our number, then frames.</summary>
    private Task FromSwitch(LinkLine line, short[] message)
    {
        lock (_gate)
        {
            if (_uplink != line)
            {
                return Task.CompletedTask;
            }
            if (_station == 0)
            {
                if (message.Length != 1 || !NetworkHandshake.IsPlace(message[0]))
                {
                    throw new InvalidDataException("The switch has to begin with a station number.");
                }
                SetStation(message[0]);
                _lastStation = _station;
                _note = null;
                return Task.CompletedTask;
            }
        }
        if (NoInternet && message.Length > 1 && message[1] == GatewayFrame.Station)
        {
            return Task.CompletedTask;
        }
        return Deliver(message);
    }

    /// <summary>A frame that came to the switch from outside. The switch does not look at the check, as a real one would: the receiving chip does.</summary>
    private Task PassOn(int from, LinkLine line, short[] frame)
    {
        // Nobody can speak in the name of another station.
        if (frame.Length < 3 || frame[1] != from)
        {
            return Task.CompletedTask;
        }
        int to = frame[0];
        lock (_gate)
        {
            if (_places[from] != line)
            {
                return Task.CompletedTask;
            }
            if (to == GatewayFrame.Station)
            {
                _gateway?.Invoke(frame);
                return Task.CompletedTask;
            }
            SendOut(from, frame);
        }
        return to is 0 or SwitchStation ? Deliver(frame) : Task.CompletedTask;
    }

    /// <summary>Waiting for the machine thread keeps a fast sender from filling the memory. What the cable cannot hold it drops and counts.</summary>
    private Task Deliver(short[] frame)
    {
        return _host.Ask(() => _host.Computer.Network.Cable.Receive(frame));
    }

    /// <summary>Runs on the machine thread after each portion of cycles. Must not wait: the lock is never held for long.</summary>
    private void Collect()
    {
        NetworkCable cable = _host.Computer.Network.Cable;
        while (cable.TryTakeSent(out short[]? frame))
        {
            lock (_gate)
            {
                if (NoInternet && frame[0] == GatewayFrame.Station)
                {
                    continue;
                }
                if (_choice.Kind != NetworkChoice.Plug && frame[0] == GatewayFrame.Station)
                {
                    _gateway?.Invoke(frame);
                }
                else if (_choice.Kind == NetworkChoice.Switch)
                {
                    SendOut(SwitchStation, frame);
                }
                else if (_station != 0)
                {
                    Hand(_uplink, frame);
                }
            }
        }
    }

    // ---- everything below runs inside the lock ----

    /// <summary>To those who are plugged in here, as far as the frame is for them.</summary>
    private void SendOut(int from, short[] frame)
    {
        for (int i = 0; i < _places.Length; i++)
        {
            if (i != from && (frame[0] == 0 || frame[0] == i))
            {
                Hand(_places[i], frame);
            }
        }
    }

    private void Hand(LinkLine? line, short[] frame)
    {
        if (line?.Send(frame) == false)
        {
            Interlocked.Increment(ref _lost);
        }
    }

    /// <summary>The place this port has already, or the one it wishes, or the first free one. 0 when there is none.</summary>
    private int PlaceFor(int partner, int wish)
    {
        int present = Array.FindIndex(_places, (LinkLine? l) => l?.Partner == partner);
        if (present > 0)
        {
            return present;
        }
        if (wish != 0 && _places[wish] is null)
        {
            return wish;
        }
        return Math.Max(Array.FindIndex(_places, SwitchStation + 1, (LinkLine? l) => l is null), 0);
    }

    /// <summary>The number of this machine as far as it does not come from a switch.</summary>
    private int OwnStation()
    {
        return _choice.Kind == NetworkChoice.Switch || (_choice.Kind == NetworkChoice.None && _gateway is not null) ? SwitchStation : 0;
    }

    private void Begin()
    {
        if (_ownPort == 0)
        {
            // The server listens a moment before Start, which finds this choice in the settings.
            return;
        }
        SetStation(OwnStation());
        if (_choice is { Kind: NetworkChoice.Plug, Port: int port })
        {
            _dialing = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            // Taken here and not in the task: until the task runs, the next choice may have disposed the source, which then gives no token.
            CancellationToken stop = _dialing.Token;
            _dial = Task.Run(() => _caller.Repeat(() => Call(port, stop), stop));
        }
    }

    /// <summary>Ends the calls for the previous choice.</summary>
    private void HangUp()
    {
        _dialing?.Cancel();
        _dialing?.Dispose();
        _dialing = null;
    }

    private void SetStation(int station)
    {
        _station = station;
        _host.Post(() => _host.Computer.Network.Cable.Station = station);
    }

    private NetworkChoice? Saved()
    {
        try
        {
            return _database.GetSetting(SettingKey) is string json ? JsonSerializer.Deserialize(json, NetworkJson.Default.NetworkChoice) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private string? Problem(NetworkChoice choice)
    {
        return choice switch
        {
            { Kind: NetworkChoice.None or NetworkChoice.Switch } => null,
            { Kind: not NetworkChoice.Plug } => "The network socket takes 'none', 'switch' or 'plug'.",
            { Port: not int } => "The plug needs the port of the TernarySim that is the switch.",
            { Port: int port } when !LinkHandshake.IsPort(port) => $"{port} is not a port. Ports go from 1 to 65535.",
            { Port: int port } when port == _ownPort => $"Port {port} is this TernarySim itself. Choose \"Be the switch\" here, and plug the others into it.",
            _ => null,
        };
    }
}
