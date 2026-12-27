namespace TernarySim.Server.Network.Gateway;

/// <summary>One line of the log as the page gets it.</summary>
/// <param name="Protocol">"tcp", "udp", "ping" or "dns".</param>
/// <param name="Name">The name the program asked for or the address was found with, or null.</param>
/// <param name="Port">0 when the protocol has none.</param>
/// <param name="Reason">Why it was refused or how it ended, or null.</param>
/// <param name="Sent">Bytes of data from the machine to the outside.</param>
/// <param name="Received">Bytes of data to the machine.</param>
/// <param name="Times">How often the same happened within a minute.</param>
/// <param name="Open">It still lasts.</param>
public sealed record GatewayLogEntry(
    long Id, DateTimeOffset At, int Station, string Protocol, string? Name, string? Address, int Port, bool Allowed, string? Reason, long Sent, long Received, int Times, bool Open);

/// <summary>A line of the log that is still being written.</summary>
internal sealed class LoggedFlow(long id, DateTimeOffset at, int station, string protocol, string? name, uint address, int port, bool allowed)
{
    private long _sent;
    private long _received;
    private string? _reason;
    private int _open;

    public DateTimeOffset At { get; set; } = at;

    public int Times { get; set; } = 1;

    public string? Reason
    {
        get => _reason;
        init => _reason = value;
    }

    /// <summary>It lasts, until <see cref="End"/>.</summary>
    public bool Open
    {
        get => Volatile.Read(ref _open) != 0;
        init => _open = value ? 1 : 0;
    }

    public void Out(int bytes)
    {
        Interlocked.Add(ref _sent, bytes);
    }

    public void In(int bytes)
    {
        Interlocked.Add(ref _received, bytes);
    }

    /// <summary>Only the first end counts.</summary>
    public void End(string? reason)
    {
        if (Interlocked.Exchange(ref _open, 0) != 0)
        {
            Volatile.Write(ref _reason, reason);
        }
    }

    public bool IsSame(int otherStation, string otherProtocol, string? otherName, uint otherAddress, int otherPort, bool otherAllowed)
    {
        return station == otherStation && protocol == otherProtocol && name == otherName && address == otherAddress && port == otherPort && allowed == otherAllowed;
    }

    public GatewayLogEntry Describe()
    {
        return new GatewayLogEntry(
            id, At, station, protocol, name, address == 0 ? null : Ip4.Text(address), port, allowed, Volatile.Read(ref _reason),
            Interlocked.Read(ref _sent), Interlocked.Read(ref _received), Times, Open);
    }
}

/// <summary>
/// The last connections of the machines to the outside, allowed or not. It stays in memory, is shown on the page of this computer, and is gone
/// when the server ends.
/// </summary>
internal sealed class GatewayLog(TimeProvider time)
{
    public const int Capacity = 500;

    private const int MaxName = 253;

    /// <summary>What happens again so soon is counted in its old line.</summary>
    private static readonly TimeSpan SameTime = TimeSpan.FromMinutes(1);

    /// <summary>How far back it is looked for. More would make every refusal slow.</summary>
    private const int LookBack = 50;

    private readonly Lock _gate = new Lock();
    private readonly LinkedList<LoggedFlow> _flows = new LinkedList<LoggedFlow>();
    private long _next = 1;

    /// <summary>A connection that begins. Its line counts until <see cref="LoggedFlow.End"/>.</summary>
    public LoggedFlow Allowed(int station, string protocol, string? name, uint address, int port)
    {
        lock (_gate)
        {
            return Add(new LoggedFlow(_next++, time.GetUtcNow(), station, protocol, Cut(name), address, port, true) { Open = true });
        }
    }

    /// <summary>Something short that was allowed, such as a ping. Repetitions share a line.</summary>
    public LoggedFlow Again(int station, string protocol, string? name, uint address, int port)
    {
        return Counted(station, protocol, name, address, port, null, true);
    }

    public void Refused(int station, string protocol, string? name, uint address, int port, string reason)
    {
        Counted(station, protocol, name, address, port, reason, false);
    }

    /// <summary>The newest first.</summary>
    public IReadOnlyList<GatewayLogEntry> Read()
    {
        lock (_gate)
        {
            return _flows.Select((LoggedFlow flow) => flow.Describe()).ToList();
        }
    }

    private static string? Cut(string? name)
    {
        return name?.Length > MaxName ? name[..MaxName] + "..." : name;
    }

    private LoggedFlow Counted(int station, string protocol, string? name, uint address, int port, string? reason, bool allowed)
    {
        string? cut = Cut(name);
        DateTimeOffset now = time.GetUtcNow();
        lock (_gate)
        {
            foreach (LoggedFlow flow in _flows.Take(LookBack))
            {
                if (now - flow.At < SameTime && !flow.Open && flow.Reason == reason && flow.IsSame(station, protocol, cut, address, port, allowed))
                {
                    flow.Times++;
                    return flow;
                }
            }
            return Add(new LoggedFlow(_next++, now, station, protocol, cut, address, port, allowed) { Reason = reason });
        }
    }

    private LoggedFlow Add(LoggedFlow flow)
    {
        _flows.AddFirst(flow);
        if (_flows.Count > Capacity)
        {
            _flows.RemoveLast();
        }
        return flow;
    }
}
