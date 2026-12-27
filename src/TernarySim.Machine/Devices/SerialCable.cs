using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>What sits in the serial socket.</summary>
public enum SerialPlug
{
    /// <summary>Nothing. The incoming wire rests at 0 for ever.</summary>
    None,

    /// <summary>A plug that joins the outgoing wire to the incoming one.</summary>
    Loopback,

    /// <summary>A cable with a running computer at the far end.</summary>
    Cable,
}

/// <summary>
/// The socket and the wires behind it: plays the characters that arrive from outside on the incoming wire, one trit after another, and
/// writes down what the machine puts on the outgoing one. Both engines use the same object, so it needs no hand-over.
/// It keeps to the rate of the chip. A real far end would have a rate of its own that somebody has to set to the same value.
/// </summary>
public sealed class SerialCable
{
    /// <summary>Trits of one character on the wire: start, nine data trits, check, stop.</summary>
    public const int FrameTrits = 12;

    /// <summary>Characters that may wait for the incoming wire. More are dropped and counted.</summary>
    public const int Capacity = 6561;

    private const int CheckWeight = 59049;

    private readonly Queue<int> _incoming = new();
    private readonly Queue<short> _outgoing = new();
    private Wires _wires;

    internal SerialCable()
    {
        Rest();
    }

    /// <summary>Takes effect on the wires with the next clock cycle. Pulling the cable out cuts a character short.</summary>
    public SerialPlug Plug
    {
        get => field;
        set
        {
            field = value;
            if (value != SerialPlug.Cable)
            {
                _incoming.Clear();
                _wires.PlayLeft = 0;
            }
        }
    }

    /// <summary>The incoming wire in this clock cycle.</summary>
    public int Level => _wires.Level;

    /// <summary>The wire that tells what is plugged in: - nothing, 0 a loopback plug, + a running computer.</summary>
    public int Sense => _wires.Sense;

    /// <summary>Characters from outside that wait for the wire.</summary>
    public int Waiting => _incoming.Count;

    /// <summary>Characters that arrived while <see cref="Capacity"/> others were waiting.</summary>
    public long Dropped { get; private set; }

    /// <summary>Characters the machine put on the wire that did not check, for example because loopback was switched on in the middle of one.</summary>
    public long Damaged { get; private set; }

    /// <summary>Characters the machine has sent out of the socket.</summary>
    public long Sent { get; private set; }

    /// <summary>Characters played on the incoming wire. With the loopback plug they are the ones sent.</summary>
    public long Received { get; private set; }

    /// <summary>Nothing moves on either wire, and nothing waits to.</summary>
    public bool IsAtRest => QuietCycles(0) == long.MaxValue;

    /// <summary>The twelve trits of a character as one number, the start trit lowest.</summary>
    public static int Frame(int tryte)
    {
        int data = T3.Lo(tryte);
        return 1 + (3 * data) + (CheckWeight * CheckTrit(data));
    }

    /// <summary>The trit that makes the sum of all ten 0 modulo 3.</summary>
    public static int CheckTrit(int tryte)
    {
        int sum = 0;
        for (int i = 0; i < 9; i++)
        {
            sum = T3.Sum(sum, T3.GetTrit(tryte, i));
        }
        return -sum;
    }

    /// <summary>Hands over a character from outside. False when it was dropped.</summary>
    public bool Receive(int tryte)
    {
        return ReceiveFrame(Frame(tryte));
    }

    /// <summary>Hands over twelve trits exactly as they are to appear on the wire, right or wrong.</summary>
    public bool ReceiveFrame(int trits)
    {
        if (Plug != SerialPlug.Cable)
        {
            return false;
        }
        if (_incoming.Count >= Capacity)
        {
            Dropped++;
            return false;
        }
        _incoming.Enqueue(trits);
        return true;
    }

    /// <summary>Takes the next character that the machine has sent completely.</summary>
    public bool TryTakeSent(out short tryte)
    {
        return _outgoing.TryDequeue(out tryte);
    }

    /// <summary>One clock cycle.</summary>
    /// <param name="sent">The outgoing wire in this cycle.</param>
    /// <param name="rate">The chip's RATE register in this cycle.</param>
    internal void Step(int sent, int rate)
    {
        Play(rate);
        Record(sent, rate);
        _wires.Level = NextLevel(sent);
        _wires.Sense = NextSense();
    }

    /// <summary>For how many cycles nothing but counters will move, if the outgoing wire keeps its level.</summary>
    internal long QuietCycles(int sent)
    {
        if (_wires.Level != NextLevel(sent) || _wires.Sense != NextSense())
        {
            return 0;
        }
        long quiet = long.MaxValue;
        if (_wires.PlayLeft > 0)
        {
            quiet = Math.Max(_wires.PlayWait - 1, 0);
        }
        else if (_incoming.Count > 0)
        {
            return 0;
        }
        if (_wires.HearLeft > 0)
        {
            return Math.Min(quiet, Math.Max(_wires.HearWait - 1, 0));
        }
        return sent > 0 ? 0 : quiet;
    }

    /// <summary>Lets quiet cycles pass.</summary>
    internal void Skip(int cycles, int rate)
    {
        if (cycles == 0)
        {
            return;
        }
        _wires.PlayWait -= _wires.PlayLeft > 0 ? cycles : 0;
        _wires.HearWait = _wires.HearLeft > 0 ? _wires.HearWait - cycles : rate;
    }

    /// <summary>Only what is on the wires. The queues and the plug are outside the machine.</summary>
    internal void Save(BinaryWriter writer)
    {
        writer.Write(_wires.Level);
        writer.Write(_wires.Sense);
        writer.Write(_wires.Played);
        writer.Write(_wires.PlayLeft);
        writer.Write(_wires.PlayWait);
        writer.Write(_wires.Heard);
        writer.Write(_wires.HearLeft);
        writer.Write(_wires.HearWait);
    }

    internal void Load(BinaryReader reader)
    {
        _wires.Level = Math.Clamp(reader.ReadInt32(), -1, 1);
        _wires.Sense = Math.Clamp(reader.ReadInt32(), -1, 1);
        _wires.Played = reader.ReadInt32();
        _wires.PlayLeft = Math.Clamp(reader.ReadInt32(), 0, FrameTrits);
        _wires.PlayWait = Math.Clamp(reader.ReadInt32(), -T3.TryteMax, T3.TryteMax);
        _wires.Heard = reader.ReadInt32();
        _wires.HearLeft = Math.Clamp(reader.ReadInt32(), 0, FrameTrits);
        _wires.HearWait = Math.Clamp(reader.ReadInt32(), -T3.TryteMax, T3.TryteMax);
        if (Plug != SerialPlug.Cable)
        {
            _wires.PlayLeft = 0;
        }
    }

    /// <summary>
    /// Nothing on either wire, and nothing on its way in. A machine that was off or is being reset does not hear what is said to it, so what
    /// has piled up here is lost, as it would be on a real line.
    /// </summary>
    internal void Rest()
    {
        _incoming.Clear();
        _wires = default;
        _wires.Sense = NextSense();
    }

    private void Play(int rate)
    {
        if (_wires.PlayLeft > 0 && --_wires.PlayWait <= 0)
        {
            _wires.Played = T3.Shr(_wires.Played, 1);
            _wires.PlayLeft--;
            _wires.PlayWait = rate;
        }
        if (_wires.PlayLeft == 0 && _incoming.TryDequeue(out int frame))
        {
            Received++;
            _wires.Played = frame;
            _wires.PlayLeft = FrameTrits;
            _wires.PlayWait = rate;
        }
    }

    /// <summary>Notes the level in the last cycle of each trit. So the character is complete in the last cycle of its stop trit.</summary>
    private void Record(int sent, int rate)
    {
        if (_wires.HearLeft == 0)
        {
            if (sent <= 0)
            {
                // The chip measured out a start trit in the cycle before its first one, with the rate of that cycle.
                _wires.HearWait = rate;
                return;
            }
            _wires.Heard = 0;
            _wires.HearLeft = FrameTrits;
        }
        if (--_wires.HearWait > 0)
        {
            return;
        }
        _wires.Heard += sent * T3.Pow3(FrameTrits - _wires.HearLeft);
        _wires.HearLeft--;
        _wires.HearWait = rate;
        if (_wires.HearLeft > 0 || Plug == SerialPlug.None)
        {
            return;
        }
        int tryte = T3.Lo(T3.Shr(_wires.Heard, 1));
        if (_wires.Heard == Frame(tryte))
        {
            Sent++;
            if (Plug == SerialPlug.Cable)
            {
                _outgoing.Enqueue((short)tryte);
            }
            else
            {
                Received++;
            }
        }
        else
        {
            Damaged++;
        }
    }

    private int NextLevel(int sent)
    {
        return _wires.PlayLeft > 0 ? T3.GetTrit(_wires.Played, 0) : Plug == SerialPlug.Loopback ? sent : 0;
    }

    private int NextSense()
    {
        return Plug switch
        {
            SerialPlug.None => -1,
            SerialPlug.Loopback => 0,
            _ => 1,
        };
    }

    /// <summary>What a snapshot keeps.</summary>
    private struct Wires
    {
        public int Level;
        public int Sense;

        /// <summary>The trits still to be played, the present one lowest.</summary>
        public int Played;
        public int PlayLeft;
        public int PlayWait;

        /// <summary>The trits heard so far, the first one lowest.</summary>
        public int Heard;
        public int HearLeft;

        /// <summary>Cycles until the next trit is noted. At rest: the rate of the last cycle, which is the length of a start trit that begins now.</summary>
        public int HearWait;
    }
}
