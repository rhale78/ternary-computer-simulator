using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Threading.Channels;

namespace TernarySim.Server.Network.Gateway;

/// <summary>
/// Station 14 of the simulated network, 10.18.0.254: takes the IP datagrams that machines send to the outside and does with the sockets of the
/// host what they ask for, as far as the policy allows it. It answers as routers and hosts do, so the machines need to know nothing about it.
/// </summary>
/// <remarks>
/// Frames wait in a queue and are handled one after the other in a task of their own, so neither the machine thread nor the switch ever waits
/// for the gateway. What does not fit into the queue is lost, as on a real wire. One lock guards the connections; nobody waits while holding it.
/// </remarks>
internal sealed class InternetGateway : IAsyncDisposable
{
    private const int WaitingFrames = 256;
    private const byte OwnTimeToLive = 64;
    private const int NamePort = 53;

    /// <summary>Connections that have ended and are kept for a repeated last segment.</summary>
    private const int MostLingering = 64;

    /// <summary>Questions for names that wait for the host at the same time.</summary>
    private const int MostQuestions = 16;

    private static readonly TimeSpan Beat = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan ConnectPatience = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan NamePatience = TimeSpan.FromSeconds(10);

    private readonly Lock _gate = new Lock();
    private readonly IHostNetwork _host;
    private readonly GatewayPolicy _policy;
    private readonly GatewayLog _log;
    private readonly NameLookup _names;
    private readonly Action<short[]> _send;
    private readonly Action<Action<short[]>?> _plug;
    private readonly TimeProvider _time;
    private readonly ILogger _problems;
    private readonly Channel<short[]> _frames =
        Channel.CreateBounded<short[]>(new BoundedChannelOptions(WaitingFrames) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
    private readonly Dictionary<FlowKey, TcpFlow> _connections = new Dictionary<FlowKey, TcpFlow>();
    private readonly Dictionary<FlowKey, UdpFlow> _flows = new Dictionary<FlowKey, UdpFlow>();
    private readonly Budget _newOnes;
    private readonly Budget _pings;
    private readonly Budget _questions;
    private readonly Budget _outSpeed;
    private readonly Budget _inSpeed;
    private readonly ITimer _beat;
    private readonly Task _work;

    /// <summary>For questions and pings that wait for the host. Another one each time the gateway is switched off.</summary>
    private CancellationTokenSource _off = new CancellationTokenSource();
    private int _asking;
    private int _number;

    /// <param name="send">Takes a frame to the station it is for. Is called from any thread and must not wait.</param>
    /// <param name="plug">Joins this to the network, or takes it off with null. It is given what takes the frames for station 14.</param>
    public InternetGateway(
        IHostNetwork host, GatewayPolicy policy, GatewayLog log, Action<short[]> send, Action<Action<short[]>?> plug, TimeProvider time, ILogger problems)
    {
        _host = host;
        _policy = policy;
        _log = log;
        _names = new NameLookup(host, policy, log);
        _send = send;
        _plug = plug;
        _time = time;
        _problems = problems;
        _newOnes = new Budget(GatewayLimits.NewPerSecond, GatewayLimits.NewBurst, time);
        _pings = new Budget(GatewayLimits.PingsPerSecond, GatewayLimits.PingsPerSecond, time);
        _questions = new Budget(GatewayLimits.NamesPerSecond, GatewayLimits.NamesPerSecond, time);
        _outSpeed = new Budget(GatewayLimits.BytesPerSecond, GatewayLimits.Waiting, time);
        _inSpeed = new Budget(GatewayLimits.BytesPerSecond, GatewayLimits.Waiting, time);
        _beat = time.CreateTimer((object? _) => Tick(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _work = Task.Run(Work);
    }

    /// <summary>TCP connections that take up a place now.</summary>
    public int Connections
    {
        get
        {
            lock (_gate)
            {
                return CountConnections();
            }
        }
    }

    public int Flows
    {
        get
        {
            lock (_gate)
            {
                return _flows.Count;
            }
        }
    }

    /// <summary>Takes over new settings, which have to be clean. What they do not allow any more is cut off at once.</summary>
    public void Apply(GatewayRules rules)
    {
        lock (_gate)
        {
            _policy.Rules = rules;
            foreach (TcpFlow flow in _connections.Values.Where((TcpFlow flow) => !IsStillAllowed(flow.Permit)).ToList())
            {
                flow.Stop(Reasons.Changed);
            }
            foreach (KeyValuePair<FlowKey, UdpFlow> flow in _flows.Where((KeyValuePair<FlowKey, UdpFlow> one) => !IsStillAllowed(one.Value.Permit)).ToList())
            {
                Drop(flow.Key, flow.Value, Reasons.Changed);
            }
            if (!rules.On)
            {
                _ = _off.CancelAsync();
                _off = new CancellationTokenSource();
            }
            _beat.Change(rules.On ? Beat : Timeout.InfiniteTimeSpan, rules.On ? Beat : Timeout.InfiniteTimeSpan);
        }
        _plug(rules.On ? Take : null);
    }

    /// <summary>The stations have changed their places: nothing that is open now belongs to anybody any more.</summary>
    public void CutAll(string reason)
    {
        lock (_gate)
        {
            foreach (TcpFlow flow in _connections.Values)
            {
                flow.Stop(reason);
            }
            foreach (KeyValuePair<FlowKey, UdpFlow> flow in _flows.ToList())
            {
                Drop(flow.Key, flow.Value, reason);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        Task[] open;
        lock (_gate)
        {
            open = [.. _connections.Values.Select((TcpFlow flow) => flow.Work), .. _flows.Values.Select((UdpFlow flow) => flow.Work)];
        }
        Apply(_policy.Rules with { On = false });
        await _beat.DisposeAsync();
        _frames.Writer.TryComplete();
        await _work;
        await Task.WhenAll(open);
    }

    /// <summary>A frame for station 14. Never waits.</summary>
    private void Take(short[] frame)
    {
        _frames.Writer.TryWrite(frame);
    }

    private async Task Work()
    {
        await foreach (short[] frame in _frames.Reader.ReadAllAsync())
        {
            try
            {
                Handle(frame);
            }
            catch (Exception e)
            {
                // One datagram must not end the gateway for all.
                _problems.LogError(e, "The gateway could not handle a datagram");
            }
        }
    }

    private void Tick()
    {
        try
        {
            lock (_gate)
            {
                foreach (KeyValuePair<FlowKey, TcpFlow> one in _connections.ToList())
                {
                    TcpFlow flow = one.Value;
                    flow.Tcp.Tick();
                    if (flow.Tcp.IsClosed && flow.Work.IsCompleted)
                    {
                        _connections.Remove(one.Key);
                    }
                    else if (flow.Permit is Permit permit && _policy.IsClosed(permit.Address, permit.Port))
                    {
                        flow.Stop(Reasons.Closed);
                    }
                    else if (flow.Tcp.Quiet > GatewayLimits.Silence)
                    {
                        flow.Stop(Reasons.Silent);
                    }
                }
                foreach (KeyValuePair<FlowKey, UdpFlow> one in _flows.Where((KeyValuePair<FlowKey, UdpFlow> f) => _policy.IsClosed(f.Key.To, f.Key.ToPort)).ToList())
                {
                    Drop(one.Key, one.Value, Reasons.Closed);
                }
                foreach (KeyValuePair<FlowKey, UdpFlow> one in _flows.Where((KeyValuePair<FlowKey, UdpFlow> f) => f.Value.Quiet > GatewayLimits.UdpSilence).ToList())
                {
                    Drop(one.Key, one.Value, null);
                }
            }
        }
        catch (Exception e)
        {
            _problems.LogError(e, "The gateway could not look after its connections");
        }
    }

    private void Handle(short[] frame)
    {
        if (!_policy.Rules.On || GatewayFrame.Read(frame) is not (int station, byte[] bytes))
        {
            return;
        }
        IpReading reading = IpPacket.Read(bytes, out IpPacket? packet);
        if (reading is IpReading.Damaged or IpReading.Fragment || packet!.Source != Ip4.OfStation(station))
        {
            return;
        }
        if (reading == IpReading.TooLong)
        {
            Complain(packet, IcmpMessage.Unreachable, IcmpMessage.TooLong);
        }
        else if (packet.Destination != Ip4.Gateway && packet.TimeToLive <= 1)
        {
            Complain(packet, IcmpMessage.TimeExceeded, 0);
        }
        else
        {
            switch (packet.Protocol)
            {
                case IpPacket.Icmp:
                    HandleIcmp(station, packet);
                    break;
                case IpPacket.Udp:
                    HandleUdp(station, packet);
                    break;
                case IpPacket.Tcp:
                    HandleTcp(station, packet);
                    break;
                default:
                    Complain(packet, IcmpMessage.Unreachable, IcmpMessage.NoProtocol);
                    break;
            }
        }
    }

    // ---- ICMP ----

    private void HandleIcmp(int station, IpPacket packet)
    {
        if (IcmpMessage.Read(packet.Content) is not { Type: IcmpMessage.EchoRequest } echo)
        {
            return;
        }
        if (packet.Destination == Ip4.Gateway)
        {
            Send(IpPacket.Icmp, Ip4.Gateway, packet.Source, (echo with { Type = IcmpMessage.EchoReply }).Write());
            return;
        }
        // Taken before the check: whoever switches off after this ends the ping, and before it the check says no.
        CancellationToken stop = Off();
        Verdict verdict = _policy.Check(GatewayProtocol.Ping, packet.Destination, 0);
        if (verdict.Permit is not Permit permit)
        {
            _log.Refused(station, "ping", _policy.NameOf(packet.Destination), packet.Destination, 0, verdict.Reason!);
            Complain(packet, IcmpMessage.Unreachable, IcmpMessage.Prohibited);
            return;
        }
        if (!_pings.TryTake(1))
        {
            // No answer, as from a router that has too much to do.
            _log.Refused(station, "ping", permit.Name, permit.Address, 0, Reasons.TooFast);
            return;
        }
        LoggedFlow line = _log.Again(station, "ping", permit.Name, permit.Address, 0);
        line.Out(echo.Data.Length);
        _ = Guarded(Ping(packet, echo, permit, line, stop));
    }

    /// <summary>The way through the gateway uses up one of the time to live, as in every router. The host gets the rest.</summary>
    private async Task Ping(IpPacket packet, IcmpMessage echo, Permit permit, LoggedFlow line, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        PingAnswer? answer = await _host.Ping(permit, packet.TimeToLive - 1, echo.Data, stop);
        if (answer is null)
        {
            return;
        }
        if (answer.Type == IcmpMessage.EchoReply)
        {
            line.In(echo.Data.Length);
            byte left = answer.TimeToLive > 1 ? (byte)Math.Min(answer.TimeToLive - 1, 255) : OwnTimeToLive;
            Send(IpPacket.Icmp, packet.Destination, packet.Source, (echo with { Type = IcmpMessage.EchoReply }).Write(), left);
            return;
        }
        // An address that means something else inside is not passed on as the sender.
        bool isOutside = !AddressRanges.IsNoTarget(answer.From) && !AddressRanges.IsLoopback(answer.From) && answer.From < 0xE0000000;
        Send(IpPacket.Icmp, isOutside ? answer.From : Ip4.Gateway, packet.Source, IcmpMessage.About(packet, answer.Type, answer.Code).Write());
    }

    // ---- UDP ----

    private void HandleUdp(int station, IpPacket packet)
    {
        if (UdpDatagram.Read(packet.Content, packet.Source, packet.Destination) is not UdpDatagram datagram)
        {
            return;
        }
        if (packet.Destination == Ip4.Gateway)
        {
            if (datagram.To == NamePort)
            {
                AnswerName(station, packet, datagram);
            }
            else
            {
                Complain(packet, IcmpMessage.Unreachable, IcmpMessage.NoPort);
            }
            return;
        }
        FlowKey key = new FlowKey(packet.Source, datagram.From, packet.Destination, datagram.To);
        lock (_gate)
        {
            if (!_flows.TryGetValue(key, out UdpFlow? flow))
            {
                flow = OpenFlow(station, key, packet);
                if (flow is null)
                {
                    return;
                }
            }
            if (_outSpeed.TryTake(datagram.Data.Length))
            {
                flow.Send(datagram.Data);
            }
        }
    }

    /// <summary>Inside the lock.</summary>
    private UdpFlow? OpenFlow(int station, FlowKey key, IpPacket packet)
    {
        Verdict verdict = _policy.Check(GatewayProtocol.Udp, key.To, key.ToPort);
        string? reason = verdict.Reason ?? WhyNoFlow(key.From);
        if (verdict.Permit is not Permit permit || reason is not null)
        {
            _log.Refused(station, "udp", _policy.NameOf(key.To), key.To, key.ToPort, reason!);
            Complain(packet, IcmpMessage.Unreachable, IcmpMessage.Prohibited);
            return null;
        }
        IHostDatagrams outside;
        try
        {
            outside = _host.Open(permit);
        }
        catch (IOException e)
        {
            _log.Refused(station, "udp", permit.Name, key.To, key.ToPort, e.Message);
            Complain(packet, IcmpMessage.Unreachable, IcmpMessage.NoHost);
            return null;
        }
        UdpFlow flow = new UdpFlow(permit, outside, _log.Allowed(station, "udp", permit.Name, key.To, key.ToPort), _time);
        _flows.Add(key, flow);
        flow.Start((byte[]? data) => FromOutside(key, flow, packet, data));
        return flow;
    }

    private void FromOutside(FlowKey key, UdpFlow flow, IpPacket cause, byte[]? data)
    {
        if (data is null)
        {
            Complain(cause, IcmpMessage.Unreachable, IcmpMessage.NoPort, key.To);
            return;
        }
        // Longer ones would need fragments, which the machine does not put together.
        if (data.Length > UdpDatagram.MaxData || !_inSpeed.TryTake(data.Length))
        {
            return;
        }
        flow.Line.In(data.Length);
        Send(IpPacket.Udp, key.To, key.From, new UdpDatagram(key.ToPort, key.FromPort, data).Write(key.To, key.From));
    }

    /// <summary>Inside the lock.</summary>
    private void Drop(FlowKey key, UdpFlow flow, string? reason)
    {
        _flows.Remove(key);
        flow.Stop(reason);
    }

    // ---- names ----

    private void AnswerName(int station, IpPacket packet, UdpDatagram datagram)
    {
        if (DnsMessage.Read(datagram.Data) is not DnsMessage question)
        {
            return;
        }
        if (!question.IsForAddress)
        {
            Reply(question.Refuse());
            return;
        }
        if (question.Name is not string name)
        {
            _log.Refused(station, "dns", null, 0, 0, "The question has a name with characters no host name has.");
            Reply(question.Refuse());
            return;
        }
        // Without an answer the machine asks again, a little later.
        if (!_questions.TryTake(1))
        {
            return;
        }
        if (Interlocked.Increment(ref _asking) > MostQuestions)
        {
            Interlocked.Decrement(ref _asking);
            return;
        }
        _ = Guarded(Ask());

        async Task Ask()
        {
            try
            {
                using CancellationTokenSource patience = CancellationTokenSource.CreateLinkedTokenSource(Off());
                patience.CancelAfter(NamePatience);
                (NameResult result, IReadOnlyList<uint> addresses, string? _) = await _names.Find(station, name, patience.Token);
                Reply(result switch
                {
                    NameResult.Found => question.Answer(addresses),
                    NameResult.NotFound => question.NotFound(),
                    NameResult.Failed => question.Fail(),
                    _ => question.Refuse(),
                });
            }
            finally
            {
                Interlocked.Decrement(ref _asking);
            }
        }

        void Reply(byte[] answer)
        {
            Send(IpPacket.Udp, Ip4.Gateway, packet.Source, new UdpDatagram(NamePort, datagram.From, answer).Write(Ip4.Gateway, packet.Source));
        }
    }

    // ---- TCP ----

    private void HandleTcp(int station, IpPacket packet)
    {
        if (TcpSegment.Read(packet.Content, packet.Source, packet.Destination) is not TcpSegment segment)
        {
            return;
        }
        FlowKey key = new FlowKey(packet.Source, segment.From, packet.Destination, segment.To);
        bool isFirst = (segment.Flags & (TcpFlags.Syn | TcpFlags.Ack | TcpFlags.Reset | TcpFlags.Fin)) == TcpFlags.Syn;
        lock (_gate)
        {
            // A new beginning may take the place of a connection that has only its last wait before it.
            if (_connections.TryGetValue(key, out TcpFlow? present) && !(isFirst && !present.IsActive))
            {
                present.Tcp.Handle(segment);
                return;
            }
            if (!isFirst || !OpenConnection(station, key, segment))
            {
                if (MachineTcp.ResetFor(segment) is TcpSegment reset)
                {
                    SendTcp(key, reset);
                }
            }
        }
    }

    /// <summary>Inside the lock.</summary>
    /// <returns>False when the machine has to be refused.</returns>
    private bool OpenConnection(int station, FlowKey key, TcpSegment syn)
    {
        if (key.To == Ip4.Gateway)
        {
            return false;
        }
        Verdict verdict = _policy.Check(GatewayProtocol.Tcp, key.To, key.ToPort);
        string? reason = verdict.Reason ?? WhyNoPlace(key.From);
        if (verdict.Permit is not Permit permit || reason is not null)
        {
            _log.Refused(station, "tcp", _policy.NameOf(key.To), key.To, key.ToPort, reason!);
            return false;
        }
        TcpFlow flow = AddConnection(key, syn);
        flow.Permit = permit;
        flow.Line = _log.Allowed(station, "tcp", permit.Name, key.To, key.ToPort);
        flow.Start(async (TcpFlow _, CancellationToken stop) => await ConnectOutside(permit, stop));
        return true;
    }

    private string? WhyNoFlow(uint machine)
    {
        if (_flows.Keys.Count((FlowKey one) => one.From == machine) >= GatewayLimits.FlowsOfOne)
        {
            return Reasons.TooManyOfOne;
        }
        return _flows.Count >= GatewayLimits.Flows ? Reasons.TooMany : _newOnes.TryTake(1) ? null : Reasons.TooFast;
    }

    private string? WhyNoPlace(uint machine)
    {
        if (_connections.Count((KeyValuePair<FlowKey, TcpFlow> one) => one.Key.From == machine && one.Value.IsActive) >= GatewayLimits.ConnectionsOfOne)
        {
            return Reasons.TooManyOfOne;
        }
        return CountConnections() >= GatewayLimits.Connections ? Reasons.TooMany : _newOnes.TryTake(1) ? null : Reasons.TooFast;
    }

    private TcpFlow AddConnection(FlowKey key, TcpSegment syn)
    {
        uint first = BinaryPrimitives.ReadUInt32BigEndian(RandomNumberGenerator.GetBytes(4));
        TcpFlow flow = new TcpFlow(new MachineTcp(syn, first, _time, (TcpSegment s) => SendTcp(key, s)), _gate, _outSpeed, _inSpeed, _problems);
        if (_connections.Count >= GatewayLimits.Connections + MostLingering)
        {
            foreach (FlowKey old in _connections.Where((KeyValuePair<FlowKey, TcpFlow> one) => !one.Value.IsActive).Select((KeyValuePair<FlowKey, TcpFlow> one) => one.Key).ToList())
            {
                _connections.Remove(old);
            }
        }
        _connections[key] = flow;
        return flow;
    }

    private async Task<IHostConnection> ConnectOutside(Permit permit, CancellationToken stop)
    {
        using CancellationTokenSource patience = CancellationTokenSource.CreateLinkedTokenSource(stop);
        patience.CancelAfter(ConnectPatience);
        return await _host.Connect(permit, patience.Token);
    }

    private int CountConnections()
    {
        return _connections.Values.Count((TcpFlow flow) => flow.IsActive);
    }

    /// <summary>Whether something that is open would be allowed again now. Its name counts even when the memory for it has run out.</summary>
    private bool IsStillAllowed(Permit? permit)
    {
        return permit is null ? _policy.Rules.On : _policy.Check(permit.Protocol, permit.Address, permit.Port, permit.Name).Permit is not null;
    }

    // ---- to the machine ----

    private void SendTcp(FlowKey key, TcpSegment segment)
    {
        Send(IpPacket.Tcp, key.To, key.From, segment.Write(key.To, key.From));
    }

    /// <summary>An ICMP error. Errors about errors are never sent (RFC 1122, 3.2.2).</summary>
    private void Complain(IpPacket cause, byte type, byte code, uint from = Ip4.Gateway)
    {
        if (cause.Protocol == IpPacket.Icmp && (cause.Content.Length == 0 || cause.Content[0] != IcmpMessage.EchoRequest))
        {
            return;
        }
        Send(IpPacket.Icmp, from, cause.Source, IcmpMessage.About(cause, type, code).Write());
    }

    /// <summary>To a machine. Its address says the station.</summary>
    private void Send(byte protocol, uint from, uint to, byte[] content, byte timeToLive = OwnTimeToLive)
    {
        IpPacket packet = new IpPacket(protocol, from, to, timeToLive, content);
        _send(GatewayFrame.Write((int)(to & 0xFF), packet.Write((ushort)Interlocked.Increment(ref _number))));
    }

    private CancellationToken Off()
    {
        lock (_gate)
        {
            return _off.Token;
        }
    }

    /// <summary>For work nobody waits for.</summary>
    private async Task Guarded(Task work)
    {
        try
        {
            await work;
        }
        catch (OperationCanceledException)
        {
            // Switched off meanwhile, or too slow. The machine asks again if it still wants to know.
        }
        catch (Exception e)
        {
            _problems.LogError(e, "The gateway could not ask the host");
        }
    }

    /// <summary>What makes a connection: address and port of the machine, address and port outside.</summary>
    private readonly record struct FlowKey(uint From, int FromPort, uint To, int ToPort);
}
