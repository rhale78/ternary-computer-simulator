namespace TernarySim.Server.Network.Gateway;

/// <summary>
/// One end of a TCP connection with a program in the machine (RFC 9293): the gateway plays the computer the program believes to speak with.
/// It knows nothing of sockets. Bytes from the machine wait in it until <see cref="Read"/>, bytes for the machine until they are acknowledged.
/// </summary>
/// <remarks>
/// Not safe for several threads: the gateway holds its lock around every call. Of what modern stacks do it has the measured round trip and the
/// growing pauses (RFC 6298), the careful start and the fast repetition (RFC 5681, 6582), asking about a closed window, and the checks
/// of RFC 5961 against segments out of the blue. It keeps nothing that arrives out of order: the machine has a short and reliable way to here.
/// </remarks>
internal sealed class MachineTcp
{
    private const int MaxWindow = 65535;
    private const int MaxSize = IpPacket.MaxLength - 40;

    /// <summary>A program could otherwise ask for a flood of datagrams with a single byte each.</summary>
    private const int MinSize = 48;

    /// <summary>The window is announced again when so much has become free.</summary>
    private const int WorthTelling = GatewayLimits.Waiting / 4;

    private static readonly TimeSpan FirstPause = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ShortestPause = TimeSpan.FromMilliseconds(300);

    /// <summary>Shorter than the 60 seconds of the RFC: a machine that was paused should not wait that long when it goes on.</summary>
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan OpeningPatience = TimeSpan.FromSeconds(30);

    /// <summary>TIME_WAIT. Nothing lives long in the simulated network, so it is short.</summary>
    private static readonly TimeSpan Linger = TimeSpan.FromSeconds(10);

    private readonly TimeProvider _time;
    private readonly Action<TcpSegment> _emit;
    private readonly int _machinePort;
    private readonly int _outsidePort;
    private readonly int _size;
    private readonly ByteQueue _toMachine = new ByteQueue(GatewayLimits.Waiting);
    private readonly ByteQueue _fromMachine = new ByteQueue(GatewayLimits.Waiting);
    private readonly uint _first;
    private readonly uint _theirFirst;

    private bool _accepted;
    private bool _finishing;
    private bool _finSent;
    private bool _finAcknowledged;
    private bool _finReceived;

    /// <summary>Our end was on its way before the end of the machine came. Then it is us who have to wait at the end.</summary>
    private bool _endedFirst;

    /// <summary>First byte that is not acknowledged; next one to send; one behind the last that was ever sent.</summary>
    private uint _una;
    private uint _next;
    private uint _highest;

    private uint _expected;

    /// <summary>One behind the last byte the machine may send, as it was told.</summary>
    private uint _toldEdge;

    /// <summary>Bytes that were read and not yet taken by the outside.</summary>
    private int _inHand;

    private int _window;
    private uint _windowSequence;
    private uint _windowAcknowledged;

    private double _congestion;
    private double _threshold = MaxWindow;
    private int _repeated;
    private uint _recovery;
    private bool _recovering;

    private TimeSpan _pause = FirstPause;
    private TimeSpan? _roundTrip;
    private TimeSpan _variation;
    private (uint End, long At)? _measured;
    private long? _deadline;
    private long _openingEnds;
    private long _lingerEnds;
    private long _lastData;

    /// <param name="syn">The first segment of the machine.</param>
    /// <param name="first">Our first sequence number. Has to be unpredictable.</param>
    public MachineTcp(TcpSegment syn, uint first, TimeProvider time, Action<TcpSegment> emit)
    {
        _time = time;
        _emit = emit;
        _machinePort = syn.From;
        _outsidePort = syn.To;
        _size = Math.Clamp(syn.SegmentSize ?? MaxSize, MinSize, MaxSize);
        _congestion = 2 * _size;
        _first = first;
        _una = _next = _highest = first;
        _theirFirst = syn.Sequence;
        _expected = _toldEdge = syn.Sequence + 1;
        _window = syn.Window;
        _windowSequence = syn.Sequence;
        _lastData = time.GetTimestamp();
    }

    /// <summary>Something can be read, there is room again, or it has ended.</summary>
    public Action? Changed { get; set; }

    public bool IsOpen { get; private set; }

    /// <summary>Nothing more will happen.</summary>
    public bool IsClosed { get; private set; }

    /// <summary>Both sides are done; it is kept a little longer in case the last acknowledgement gets lost.</summary>
    public bool IsLingering { get; private set; }

    /// <summary>Both sides have sent everything and know that it arrived.</summary>
    public bool EndedWell => _finAcknowledged && _finReceived;

    /// <summary>The machine broke it off.</summary>
    public bool WasReset { get; private set; }

    /// <summary>The machine sends nothing more, and everything it sent was read.</summary>
    public bool PeerFinished => _finReceived && _fromMachine.Count == 0;

    /// <summary>So many bytes can be written.</summary>
    public int Room => _toMachine.Free;

    /// <summary>Since the last data in either direction.</summary>
    public TimeSpan Quiet => _time.GetElapsedTime(_lastData);

    /// <summary>The answer to a segment that belongs to no connection, or null for a reset, which gets none.</summary>
    public static TcpSegment? ResetFor(TcpSegment cause)
    {
        if (cause.Flags.HasFlag(TcpFlags.Reset))
        {
            return null;
        }
        return cause.Flags.HasFlag(TcpFlags.Ack)
            ? new TcpSegment(cause.To, cause.From, cause.Acknowledged, 0, TcpFlags.Reset, 0, [])
            : new TcpSegment(cause.To, cause.From, 0, cause.Sequence + (uint)cause.Length, TcpFlags.Reset | TcpFlags.Ack, 0, []);
    }

    /// <summary>The outside is there: now the machine gets its answer.</summary>
    public void Accept()
    {
        if (_accepted || IsClosed)
        {
            return;
        }
        _accepted = true;
        _openingEnds = After(OpeningPatience);
        _next = _highest = _first + 1;
        _lastData = _time.GetTimestamp();
        Greet();
        StartTimer();
    }

    public void Handle(TcpSegment segment)
    {
        if (IsClosed)
        {
            return;
        }
        if (!_accepted)
        {
            // The same SYN again, or the program has given up.
            if (segment.Flags.HasFlag(TcpFlags.Reset) && segment.Sequence == _expected)
            {
                WasReset = true;
                Close();
            }
            return;
        }
        int offset = Distance(segment.Sequence, _expected);
        int window = FreeWindow();
        if (segment.Flags.HasFlag(TcpFlags.Reset))
        {
            if (offset == 0)
            {
                WasReset = true;
                Close();
            }
            else if (offset > 0 && offset < window)
            {
                Acknowledge();
            }
            return;
        }
        if (segment.Flags.HasFlag(TcpFlags.Syn))
        {
            if (!IsOpen && segment.Sequence == _theirFirst)
            {
                Greet();
            }
            else
            {
                Acknowledge();
            }
            return;
        }
        if (!segment.Flags.HasFlag(TcpFlags.Ack))
        {
            return;
        }
        if (Distance(segment.Acknowledged, _highest) > 0 || (!IsOpen && segment.Acknowledged != _first + 1))
        {
            if (IsOpen)
            {
                Acknowledge();
            }
            else
            {
                _emit(ResetFor(segment)!);
            }
            return;
        }
        // Something of it must be new or fit exactly; everything else is told where we are.
        if (offset > window || offset + segment.Length < 0 || (offset + segment.Length == 0 && segment.Length > 0))
        {
            Acknowledge();
            return;
        }
        if (!IsOpen)
        {
            IsOpen = true;
            _una = _first + 1;
            _window = segment.Window;
            _windowSequence = segment.Sequence;
            _windowAcknowledged = segment.Acknowledged;
            _pause = FirstPause;
            StopTimer();
            Changed?.Invoke();
        }
        TakeAcknowledgement(segment);
        bool answer = TakeData(segment, offset, window);
        if (!Push() && answer)
        {
            Acknowledge();
        }
        CheckEnd();
    }

    /// <summary>To be called every few hundredths of a second.</summary>
    public void Tick()
    {
        long now = _time.GetTimestamp();
        if (IsClosed)
        {
            return;
        }
        if (IsLingering)
        {
            if (now >= _lingerEnds)
            {
                Close();
            }
            return;
        }
        if (_accepted && !IsOpen && now >= _openingEnds)
        {
            Abort();
            return;
        }
        if (_deadline is not long deadline || now < deadline)
        {
            return;
        }
        _pause = Shorter(_pause * 2, LongestPause);
        _measured = null;
        if (!IsOpen)
        {
            Greet();
        }
        else
        {
            Repeat();
        }
        StartTimer();
    }

    /// <summary>Bytes for the machine, at most <see cref="Room"/>.</summary>
    public void Write(ReadOnlySpan<byte> bytes)
    {
        if (IsClosed || _finishing || bytes.Length == 0)
        {
            return;
        }
        _toMachine.Add(bytes);
        _lastData = _time.GetTimestamp();
        Push();
    }

    /// <summary>Nothing more comes for the machine.</summary>
    public void Finish()
    {
        if (IsClosed || _finishing)
        {
            return;
        }
        _finishing = true;
        Push();
    }

    /// <summary>Breaks off and tells the machine.</summary>
    public void Abort()
    {
        if (IsClosed)
        {
            return;
        }
        if (_accepted)
        {
            Emit(TcpFlags.Reset | TcpFlags.Ack, _next, []);
        }
        else
        {
            _emit(new TcpSegment(_outsidePort, _machinePort, 0, _expected, TcpFlags.Reset | TcpFlags.Ack, 0, []));
        }
        Close();
    }

    /// <summary>Takes bytes that came from the machine. Their place becomes free with <see cref="Used"/>.</summary>
    public byte[] Read(int most)
    {
        byte[] bytes = _fromMachine.Take(most);
        _inHand += bytes.Length;
        return bytes;
    }

    /// <summary>The outside has taken bytes that were read.</summary>
    public void Used(int bytes)
    {
        _inHand -= bytes;
        if (IsClosed || !IsOpen || _finReceived || bytes == 0)
        {
            return;
        }
        int told = Distance(_toldEdge, _expected);
        int window = FreeWindow();
        if (window - told >= WorthTelling || (told < _size && window >= _size))
        {
            Acknowledge();
        }
    }

    /// <summary>How far a sequence number is ahead of another one, modulo 2^32.</summary>
    private static int Distance(uint number, uint from)
    {
        return (int)(number - from);
    }

    private static TimeSpan Shorter(TimeSpan a, TimeSpan b)
    {
        return a < b ? a : b;
    }

    private void TakeAcknowledgement(TcpSegment segment)
    {
        int news = Distance(segment.Acknowledged, _una);
        bool sameWindow = segment.Window == _window;
        if (Distance(segment.Sequence, _windowSequence) > 0
            || (segment.Sequence == _windowSequence && Distance(segment.Acknowledged, _windowAcknowledged) >= 0))
        {
            _window = segment.Window;
            _windowSequence = segment.Sequence;
            _windowAcknowledged = segment.Acknowledged;
        }
        if (news > 0)
        {
            Advance(segment.Acknowledged, news);
        }
        else if (news == 0 && segment.Length == 0 && sameWindow && _window > 0 && _highest != _una && ++_repeated == 3 && !_recovering)
        {
            _threshold = Math.Max(Distance(_highest, _una) / 2.0, 2 * _size);
            _congestion = _threshold;
            _recovering = true;
            _recovery = _highest;
            _measured = null;
            SendFirstAgain();
        }
    }

    private void Advance(uint acknowledged, int news)
    {
        int data = Math.Min(news, _toMachine.Count);
        _toMachine.Drop(data);
        if (news > data)
        {
            _finAcknowledged = true;
        }
        _una = acknowledged;
        if (Distance(_next, _una) < 0)
        {
            _next = _una;
            _finSent = _finAcknowledged;
        }
        _repeated = 0;
        if (_measured is (uint end, long at) && Distance(acknowledged, end) >= 0)
        {
            Measure(_time.GetElapsedTime(at));
            _measured = null;
        }
        else if (_roundTrip is not null)
        {
            _pause = PauseFor(_roundTrip.Value);
        }
        if (_recovering && Distance(acknowledged, _recovery) < 0)
        {
            SendFirstAgain();
        }
        else
        {
            _recovering = false;
            _congestion += _congestion < _threshold ? Math.Min(news, _size) : (double)_size * _size / _congestion;
            _congestion = Math.Min(_congestion, MaxWindow);
        }
        StopTimer();
        if (_highest != _una)
        {
            StartTimer();
        }
        if (data > 0)
        {
            Changed?.Invoke();
        }
    }

    /// <returns>True when the segment has to be acknowledged.</returns>
    private bool TakeData(TcpSegment segment, int offset, int window)
    {
        if (segment.Length == 0)
        {
            // Asks whether we are still there (RFC 9293, 3.8.4).
            return offset < 0;
        }
        if (offset > 0 || _finReceived)
        {
            return true;
        }
        int old = -offset;
        int fresh = segment.Data.Length - old;
        int taken = Math.Clamp(fresh, 0, window);
        if (taken > 0)
        {
            _fromMachine.Add(segment.Data.AsSpan(old, taken));
            _expected += (uint)taken;
            _lastData = _time.GetTimestamp();
        }
        if (segment.Flags.HasFlag(TcpFlags.Fin) && taken == Math.Max(fresh, 0))
        {
            _finReceived = true;
            _expected++;
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>Sends what the window of the machine and the state of the line allow.</summary>
    /// <returns>True when something went out. It carried the present acknowledgement.</returns>
    private bool Push()
    {
        bool sent = false;
        while (IsOpen && !IsClosed)
        {
            int flying = Distance(_next, _una);
            int waiting = _toMachine.Count - flying;
            if (waiting <= 0)
            {
                break;
            }
            int allowed = (int)Math.Min(_window, _congestion) - flying;
            int length = Math.Min(Math.Min(waiting, _size), allowed);
            // A piece that is small only because of the window waits as long as an acknowledgement is on its way that may open it (RFC 9293, 3.8.6.2.1).
            if (length <= 0 || (length < _size && length < waiting && flying > 0))
            {
                break;
            }
            SendData(length);
            sent = true;
        }
        if (IsOpen && !IsClosed && _finishing && !_finSent && !_finAcknowledged && Distance(_next, _una) == _toMachine.Count)
        {
            SendFin();
            sent = true;
        }
        if (_deadline is null && IsOpen && !IsClosed && _toMachine.Count > 0)
        {
            // The window is closed. Tick asks about it.
            StartTimer();
        }
        return sent;
    }

    /// <summary>After a pause without an answer: from the first byte that is missing, slowly.</summary>
    private void Repeat()
    {
        _threshold = Math.Max(Distance(_highest, _una) / 2.0, 2 * _size);
        _congestion = _size;
        _recovering = false;
        _repeated = 0;
        _next = _una;
        _finSent = false;
        if (_toMachine.Count > 0)
        {
            // Even into a closed window one byte goes: its acknowledgement tells whether it is still closed.
            SendData(Math.Min(Math.Min(_toMachine.Count, _size), Math.Max(_window, 1)));
        }
        else if (_finishing && !_finAcknowledged)
        {
            SendFin();
        }
    }

    /// <summary>The first missing piece, without going back with everything behind it.</summary>
    private void SendFirstAgain()
    {
        int length = Math.Min(Math.Min(_toMachine.Count, _size), Distance(_highest, _una));
        if (length > 0)
        {
            Emit(TcpFlags.Ack, _una, _toMachine.Look(0, length));
        }
        else if (_finishing && !_finAcknowledged)
        {
            Emit(TcpFlags.Ack | TcpFlags.Fin, _una, []);
        }
    }

    private void SendData(int length)
    {
        int from = Distance(_next, _una);
        bool isLast = from + length == _toMachine.Count;
        uint at = _next;
        _next += (uint)length;
        if (Distance(_next, _highest) > 0)
        {
            // Only what is sent for the first time is measured: nobody knows which of two an acknowledgement is for.
            _measured ??= at == _highest ? (_next, _time.GetTimestamp()) : null;
            _highest = _next;
        }
        Emit(isLast ? TcpFlags.Ack | TcpFlags.Push : TcpFlags.Ack, at, _toMachine.Look(from, length));
        if (_deadline is null)
        {
            StartTimer();
        }
    }

    private void SendFin()
    {
        _finSent = true;
        _endedFirst |= !_finReceived;
        uint at = _next++;
        if (Distance(_next, _highest) > 0)
        {
            _highest = _next;
        }
        Emit(TcpFlags.Ack | TcpFlags.Fin, at, []);
        if (_deadline is null)
        {
            StartTimer();
        }
    }

    private void Greet()
    {
        _toldEdge = _expected + (uint)FreeWindow();
        _emit(new TcpSegment(_outsidePort, _machinePort, _first, _expected, TcpFlags.Syn | TcpFlags.Ack, FreeWindow(), []) { SegmentSize = MaxSize });
    }

    private void Acknowledge()
    {
        Emit(TcpFlags.Ack, _next, []);
    }

    private void Emit(TcpFlags flags, uint sequence, byte[] data)
    {
        int window = FreeWindow();
        _toldEdge = _expected + (uint)window;
        _emit(new TcpSegment(_outsidePort, _machinePort, sequence, _expected, flags, window, data));
    }

    private int FreeWindow()
    {
        return Math.Min(_fromMachine.Free - _inHand, MaxWindow);
    }

    private void CheckEnd()
    {
        if (IsClosed || IsLingering || !_finAcknowledged || !_finReceived)
        {
            return;
        }
        StopTimer();
        if (_endedFirst)
        {
            IsLingering = true;
            _lingerEnds = After(Linger);
            Changed?.Invoke();
        }
        else
        {
            Close();
        }
    }

    private void Close()
    {
        IsClosed = true;
        IsLingering = false;
        StopTimer();
        Changed?.Invoke();
    }

    private void Measure(TimeSpan took)
    {
        if (_roundTrip is TimeSpan before)
        {
            _variation = (_variation * 0.75) + ((before - took).Duration() * 0.25);
            _roundTrip = (before * 0.875) + (took * 0.125);
        }
        else
        {
            _roundTrip = took;
            _variation = took / 2;
        }
        _pause = PauseFor(_roundTrip.Value);
    }

    private TimeSpan PauseFor(TimeSpan roundTrip)
    {
        TimeSpan pause = roundTrip + (_variation * 4);
        return pause < ShortestPause ? ShortestPause : Shorter(pause, LongestPause);
    }

    private void StartTimer()
    {
        _deadline = After(_pause);
    }

    private void StopTimer()
    {
        _deadline = null;
    }

    private long After(TimeSpan span)
    {
        return _time.GetTimestamp() + (long)(span.TotalSeconds * _time.TimestampFrequency);
    }
}
