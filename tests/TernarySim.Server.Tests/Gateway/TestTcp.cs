using TernarySim.Server.Network.Gateway;

namespace TernarySim.Server.Tests.Gateway;

/// <summary>
/// The TCP of a program in the machine, as simple as RFC 9293 allows, and written without a look at the one of the gateway: everything that is
/// not acknowledged is sent again after a second, and what does not come in order is dropped.
/// </summary>
internal sealed class TestTcp(int port, int to, uint first, TimeProvider time, Action<TcpSegment> emit)
{
    private const int Size = 536;

    private readonly List<byte> _unacknowledged = new List<byte>();
    private uint _una = first;
    private uint _expected;
    private int _sentBytes;
    private int _peerWindow;
    private bool _finishing;
    private bool _endSent;
    private DateTimeOffset _lastSent;

    public List<byte> Received { get; } = new List<byte>();

    public bool Connected { get; private set; }

    /// <summary>The other side has sent everything.</summary>
    public bool PeerFinished { get; private set; }

    public bool Reset { get; private set; }

    /// <summary>Everything that was sent, the end included, has arrived.</summary>
    public bool AllAcknowledged => Connected && _unacknowledged.Count == 0 && (!_finishing || EndAcknowledged);

    public bool EndAcknowledged { get; private set; }

    public int Window { get; set; } = 4288;

    public int PeerSize { get; private set; }

    public uint Next => _una + (uint)_sentBytes;

    public uint Expected => _expected;

    public void Connect()
    {
        _lastSent = time.GetUtcNow();
        emit(new TcpSegment(port, to, _una, 0, TcpFlags.Syn, Window, []) { SegmentSize = Size });
    }

    public void Send(byte[] data)
    {
        _unacknowledged.AddRange(data);
        Push();
    }

    public void Finish()
    {
        _finishing = true;
        Push();
    }

    public void Abort()
    {
        Say(TcpFlags.Reset | TcpFlags.Ack, []);
    }

    public void Acknowledge()
    {
        Say(TcpFlags.Ack, []);
    }

    public void In(TcpSegment segment)
    {
        if (segment.Flags.HasFlag(TcpFlags.Reset))
        {
            Reset = true;
            return;
        }
        if (!Connected)
        {
            if (segment.Flags == (TcpFlags.Syn | TcpFlags.Ack) && segment.Acknowledged == _una + 1)
            {
                _una++;
                _expected = segment.Sequence + 1;
                _peerWindow = segment.Window;
                PeerSize = segment.SegmentSize ?? 0;
                Connected = true;
                Acknowledge();
                Push();
            }
            return;
        }
        int acknowledged = (int)(segment.Acknowledged - _una);
        if (acknowledged > 0)
        {
            int data = Math.Min(acknowledged, _unacknowledged.Count);
            _unacknowledged.RemoveRange(0, data);
            _sentBytes = Math.Max(_sentBytes - data, 0);
            EndAcknowledged |= acknowledged > data;
            _una = segment.Acknowledged;
        }
        _peerWindow = segment.Window;
        if (segment.Length > 0)
        {
            if (segment.Sequence == _expected && !segment.Flags.HasFlag(TcpFlags.Syn) && segment.Data.Length <= Window)
            {
                Received.AddRange(segment.Data);
                _expected += (uint)segment.Length;
                PeerFinished |= segment.Flags.HasFlag(TcpFlags.Fin);
            }
            Acknowledge();
        }
        Push();
    }

    public void Tick()
    {
        if (time.GetUtcNow() - _lastSent < TimeSpan.FromSeconds(1))
        {
            return;
        }
        if (!Connected)
        {
            Connect();
            return;
        }
        _sentBytes = 0;
        _endSent = false;
        _lastSent = time.GetUtcNow();
        Push();
    }

    private void Push()
    {
        while (Connected && _sentBytes < _unacknowledged.Count)
        {
            int length = Math.Min(Math.Min(_unacknowledged.Count - _sentBytes, Size), _peerWindow - _sentBytes);
            if (length <= 0)
            {
                return;
            }
            byte[] data = _unacknowledged.GetRange(_sentBytes, length).ToArray();
            uint at = Next;
            _sentBytes += length;
            _lastSent = time.GetUtcNow();
            emit(new TcpSegment(port, to, at, _expected, TcpFlags.Ack | TcpFlags.Push, Window, data));
        }
        if (Connected && _finishing && !_endSent && !EndAcknowledged)
        {
            _endSent = true;
            _lastSent = time.GetUtcNow();
            emit(new TcpSegment(port, to, Next, _expected, TcpFlags.Ack | TcpFlags.Fin, Window, []));
        }
    }

    private void Say(TcpFlags flags, byte[] data)
    {
        emit(new TcpSegment(port, to, Next + (EndAcknowledged ? 0u : _endSent ? 1u : 0u), _expected, flags, Window, data));
    }
}
