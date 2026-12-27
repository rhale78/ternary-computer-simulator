using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text.Json;
using TernarySim.Machine;
using TernarySim.Server.Machine;
using TernarySim.Server.Web;
using TernarySim.Storage;

namespace TernarySim.Server.Link;

/// <summary>
/// What is plugged into the serial socket of this machine: nothing, a loopback plug, or a cable to another TernarySim on
/// the same computer. Either side can plug the cable in, and then both have it; either side can pull it, and then it is
/// gone from both. If the other side only disappears, the one that plugged it in keeps trying.
/// </summary>
public sealed class SerialLink : IAsyncDisposable
{
    /// <summary>Not reachable through /api/settings, whose keys cannot contain a slash.</summary>
    private const string SettingKey = "link/cable";

    private readonly Lock _gate = new Lock();
    private readonly MachineHost _host;
    private readonly AppDatabase _database;
    private readonly CancellationTokenSource _stop;
    private readonly LinkCaller _caller;
    private readonly List<short> _collected = new List<short>();
    private LinkChoice _choice = new LinkChoice(LinkChoice.None);
    private volatile LinkLine? _line;
    private bool _connected;
    private string? _note;
    private CancellationTokenSource? _dialing;
    private Task _dial = Task.CompletedTask;
    private long _lostBefore;
    private int _ownPort;

    public SerialLink(MachineHost host, AppDatabase database, CancellationToken stop)
        : this(host, database, stop, LinkCaller.Direct(), Task.Delay)
    {
    }

    /// <summary>For tests, which put in a network and a way to wait of their own.</summary>
    internal SerialLink(
        MachineHost host, AppDatabase database, CancellationToken stop, HttpMessageHandler network, Func<TimeSpan, CancellationToken, Task> wait)
    {
        _host = host;
        _database = database;
        _stop = CancellationTokenSource.CreateLinkedTokenSource(stop);
        _caller = new LinkCaller(network, wait);
        host.CyclesRan += Collect;
    }

    /// <summary>
    /// Plugs in what was there the last time, or what was chosen since the server listens. Only now the own port is known, so only
    /// now it shows whether the cable would lead back to this server.
    /// </summary>
    public void Start(int ownPort)
    {
        lock (_gate)
        {
            _ownPort = ownPort;
            LinkChoice nothing = new LinkChoice(LinkChoice.None);
            LinkChoice saved = Saved() ?? nothing;
            _note = Problem(saved);
            _choice = _note is null ? saved : nothing;
            Begin();
        }
    }

    public async Task<LinkStatus> Describe()
    {
        (long sent, long received, long errors) = await _host.Ask(() =>
        {
            SerialCable cable = _host.Computer.Serial.Cable;
            return (cable.Sent, cable.Received, cable.Dropped + cable.Damaged);
        });
        lock (_gate)
        {
            LinkLine? line = _connected ? _line : null;
            string state = line is not null ? "connected" : _choice.Kind == LinkChoice.Cable ? "connecting" : _choice.Kind;
            return new LinkStatus(
                _choice.Kind, _choice.Port, state, line?.Partner, _ownPort, sent, received,
                errors + _lostBefore + (_line?.Lost ?? 0), line is null ? _note : null);
        }
    }

    public void Choose(LinkChoice choice)
    {
        LinkChoice wanted = choice.Kind == LinkChoice.Cable ? choice : new LinkChoice(choice.Kind);
        lock (_gate)
        {
            if (Problem(wanted) is string problem)
            {
                throw ApiException.Bad(problem);
            }
            if (wanted == _choice && wanted.Kind != LinkChoice.None)
            {
                return;
            }
            HangUp();
            LinkLine? old = _line;
            if (old is not null)
            {
                Forget(old);
                old.Unplug();
            }
            _note = null;
            Keep(wanted);
            Begin();
        }
    }

    /// <summary>The other side of the cable calls. Runs as long as the connection lasts.</summary>
    public async Task Accept(HttpContext context)
    {
        if (LinkHandshake.Check(context.Request) is string refusal)
        {
            throw new ApiException(StatusCodes.Status403Forbidden, refusal);
        }
        if (!context.WebSockets.IsWebSocketRequest || !context.WebSockets.WebSocketRequestedProtocols.Contains(LinkHandshake.Protocol))
        {
            throw ApiException.Bad($"This address speaks WebSocket with the protocol {LinkHandshake.Protocol}.");
        }
        LinkLine line = new LinkLine(LinkHandshake.PortOf(context.Request)!.Value);
        lock (_gate)
        {
            if (WhyOccupied(line.Partner) is string reason)
            {
                throw ApiException.Conflict(reason);
            }
            if (_line is LinkLine old)
            {
                // The same computer again: it has restarted, and we have not noticed yet.
                Forget(old);
                old.Abort();
            }
            _line = line;
        }
        bool pulled = false;
        try
        {
            using WebSocket socket = await context.WebSockets.AcceptWebSocketAsync(LinkHandshake.Protocol);
            if (Connected(line))
            {
                pulled = await line.Run(socket, (short[] trytes) => Deliver(line, trytes), _stop.Token);
            }
        }
        finally
        {
            Finished(line, pulled);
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

    /// <summary>Calls the other side until it answers, and again whenever the connection breaks.</summary>
    private Task Dial(int port, CancellationToken stop)
    {
        return _caller.Repeat(async () =>
        {
            if (_line is LinkLine present)
            {
                // The other side was faster.
                await present.Ended.WaitAsync(stop);
                return true;
            }
            return await Call(port, stop);
        }, stop);
    }

    /// <returns>True when there was a connection, which has ended now.</returns>
    private async Task<bool> Call(int port, CancellationToken stop)
    {
        using ClientWebSocket socket = new ClientWebSocket();
        socket.Options.SetRequestHeader(LinkHandshake.Header, _ownPort.ToString(System.Globalization.CultureInfo.InvariantCulture));
        CallResult result = await _caller.Connect(socket, port, LinkHandshake.Path, LinkHandshake.Protocol, stop);
        if (result != CallResult.Connected)
        {
            Explain(result switch
            {
                CallResult.Refused => $"The TernarySim at port {port} has something else in its serial socket.",
                CallResult.Silent => $"Nothing answers at port {port} yet.",
                _ => $"The program at port {port} is not a TernarySim with a serial socket.",
            }, stop);
            return false;
        }
        LinkLine line = new LinkLine(port);
        lock (_gate)
        {
            if (stop.IsCancellationRequested || _line is not null)
            {
                return false;
            }
            _line = line;
        }
        bool pulled = false;
        try
        {
            if (Connected(line))
            {
                pulled = await line.Run(socket, (short[] trytes) => Deliver(line, trytes), _stop.Token);
            }
        }
        finally
        {
            Finished(line, pulled);
        }
        return true;
    }

    // ---- everything below that changes fields runs inside the lock ----

    /// <summary>The server listens a moment before Start, so requests can come in between.</summary>
    private bool Started => _ownPort != 0;

    private void Begin()
    {
        if (!Started)
        {
            // A call could not say yet from which port it comes. Start finds the choice in the settings and begins with it.
            return;
        }
        SetPlug(_choice.Kind == LinkChoice.Loopback ? SerialPlug.Loopback : SerialPlug.None);
        if (_choice is { Kind: LinkChoice.Cable, Port: int port })
        {
            _dialing = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            // Taken here and not in the task: until the task runs, the next choice may have disposed the source, which then gives no token.
            CancellationToken stop = _dialing.Token;
            _dial = Task.Run(() => Dial(port, stop));
        }
    }

    /// <summary>Ends the calls for the previous choice.</summary>
    private void HangUp()
    {
        // In this order: a token that was cancelled stays so without its source, and the dialer may still look at it.
        _dialing?.Cancel();
        _dialing?.Dispose();
        _dialing = null;
    }

    private void Explain(string note, CancellationToken stop)
    {
        lock (_gate)
        {
            if (!stop.IsCancellationRequested)
            {
                _note = note;
            }
        }
    }

    /// <returns>False when the cable has been pulled again in the meantime.</returns>
    private bool Connected(LinkLine line)
    {
        lock (_gate)
        {
            if (_line != line)
            {
                return false;
            }
            _connected = true;
            _note = null;
            SetPlug(SerialPlug.Cable);
            return true;
        }
    }

    private void Finished(LinkLine line, bool pulled)
    {
        lock (_gate)
        {
            if (_line != line)
            {
                return;
            }
            Forget(line);
            SetPlug(SerialPlug.None);
            if (pulled)
            {
                HangUp();
                Keep(new LinkChoice(LinkChoice.None));
                _note = $"The cable was pulled out at port {line.Partner}.";
            }
            else if (_choice.Kind == LinkChoice.Cable)
            {
                _note = $"The connection to port {line.Partner} broke off.";
            }
        }
    }

    private void Forget(LinkLine line)
    {
        _lostBefore += line.Lost;
        _line = null;
        _connected = false;
        line.End();
    }

    private void Keep(LinkChoice choice)
    {
        _choice = choice;
        _database.SetSetting(SettingKey, JsonSerializer.Serialize(choice, LinkJson.Default.LinkChoice));
    }

    private LinkChoice? Saved()
    {
        try
        {
            return _database.GetSetting(SettingKey) is string json ? JsonSerializer.Deserialize(json, LinkJson.Default.LinkChoice) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private string? Problem(LinkChoice choice)
    {
        return choice switch
        {
            { Kind: LinkChoice.None or LinkChoice.Loopback } => null,
            { Kind: not LinkChoice.Cable } => "The serial socket takes 'none', 'loopback' or 'cable'.",
            { Port: not int } => "A cable needs the port of the other TernarySim.",
            { Port: int port } when !LinkHandshake.IsPort(port) => $"{port} is not a port. Ports go from 1 to 65535.",
            { Port: int port } when port == _ownPort => $"Port {port} is this TernarySim itself. The loopback plug connects it to itself.",
            _ => null,
        };
    }

    private string? WhyOccupied(int caller)
    {
        if (!Started)
        {
            // Start sets the plug and would pull out what this call has plugged in. The caller tries again.
            return "This TernarySim is still starting.";
        }
        if (_line is LinkLine line && line.Partner != caller)
        {
            return $"There is already a cable to port {line.Partner}.";
        }
        return _choice.Kind switch
        {
            LinkChoice.Loopback => "There is a loopback plug in the socket.",
            LinkChoice.Cable when _choice.Port != caller => $"The cable here goes to port {_choice.Port}.",
            // Both have plugged in the cable and call each other. One call is enough: the one from the lower port.
            LinkChoice.Cable when _ownPort < caller => "The call in the other direction is on its way.",
            _ => null,
        };
    }

    private void SetPlug(SerialPlug plug)
    {
        _host.Post(() => _host.Computer.Serial.Cable.Plug = plug);
    }

    private Task Deliver(LinkLine line, short[] trytes)
    {
        // Waiting for the machine thread keeps a fast sender from filling the memory. What the cable cannot hold it drops and counts.
        return _host.Ask(() =>
        {
            foreach (short tryte in _line == line ? trytes : [])
            {
                _host.Computer.Serial.Cable.Receive(tryte);
            }
            return true;
        });
    }

    /// <summary>Runs on the machine thread after each portion of cycles.</summary>
    private void Collect()
    {
        SerialCable cable = _host.Computer.Serial.Cable;
        while (cable.TryTakeSent(out short tryte))
        {
            _collected.Add(tryte);
        }
        if (_collected.Count > 0)
        {
            _line?.Send(CollectionsMarshal.AsSpan(_collected));
            _collected.Clear();
        }
    }
}
