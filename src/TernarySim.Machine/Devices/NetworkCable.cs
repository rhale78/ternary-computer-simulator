using System.Diagnostics.CodeAnalysis;
using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>
/// The network socket and the wires behind it: plays the frames that arrive from the switch on the incoming wire, one trit in every clock cycle,
/// and writes down what the machine puts on the outgoing one. Both engines use the same object, so it needs no hand-over.
/// A frame is whole trytes, lowest trit first, with the check tryte of the sending chip at its end.
/// </summary>
public sealed class NetworkCable
{
    /// <summary>Frames that may wait for the incoming wire. More are dropped and counted.</summary>
    public const int Capacity = 81;

    /// <summary>Places on the switch: the numbers of three wires.</summary>
    public const int MaxStation = 13;

    /// <summary>Clock cycles of silence between two frames.</summary>
    public const int Gap = 9;

    /// <summary>The longest frame with its check tryte.</summary>
    public const int MaxTrytes = NetworkPort.MaxFrame + 1;

    private readonly Queue<short[]> _incoming = new();
    private readonly Queue<short[]> _outgoing = new();
    private readonly short[] _heard = new short[MaxTrytes];
    private short[] _playing = [];
    private Wires _wires;

    /// <summary>
    /// The place on the switch that the plug belongs to, 1 to 13, or 0 when nothing is plugged in. It is the station number of this machine.
    /// Takes effect with the next clock cycle. Pulling the plug cuts a frame short.
    /// </summary>
    public int Station
    {
        get => field;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MaxStation);
            field = value;
            if (value == 0)
            {
                _incoming.Clear();
                _playing = [];
            }
        }
    }

    /// <summary>The incoming wire in this clock cycle.</summary>
    public int Level => _wires.Level;

    /// <summary>True while a frame is on the incoming wire.</summary>
    public bool Carrier => _wires.Carrier;

    /// <summary>The three wires that carry the station number.</summary>
    public int Number => _wires.Number;

    /// <summary>Frames from outside that wait for the wire.</summary>
    public int Waiting => _incoming.Count;

    /// <summary>Frames that arrived while <see cref="Capacity"/> others were waiting.</summary>
    public long Dropped { get; private set; }

    /// <summary>What the machine put on the wire that was no frame: cut short, or longer than allowed.</summary>
    public long Damaged { get; private set; }

    /// <summary>Frames the machine has sent out of the socket.</summary>
    public long Sent { get; private set; }

    /// <summary>Frames played on the incoming wire.</summary>
    public long Received { get; private set; }

    /// <summary>Nothing moves on either wire, nothing waits to, and the pause after the last frame is over: time may pass unseen.</summary>
    public bool IsAtRest => !_wires.Carrier && _playing.Length == 0 && _wires.Gap == 0 && _incoming.Count == 0 && _wires.HeardTrits == 0 && _wires.Number == Station;

    /// <summary>
    /// Cycles until the incoming wire can fall silent after a frame, or long.MaxValue when none is on its way. Never too late.
    /// </summary>
    internal long CyclesUntilSilence
    {
        get
        {
            if (_wires.Carrier || _playing.Length > 0)
            {
                return Math.Max((9L * _playing.Length) - _wires.Position, 1);
            }
            return _incoming.TryPeek(out short[]? next) ? _wires.Gap + (9L * next.Length) : long.MaxValue;
        }
    }

    /// <summary>Hands over a frame from outside with its check tryte, right or wrong. False when it was not taken.</summary>
    public bool Receive(short[] frame)
    {
        if (Station == 0 || frame.Length is 0 or > MaxTrytes)
        {
            return false;
        }
        if (_incoming.Count >= Capacity)
        {
            Dropped++;
            return false;
        }
        _incoming.Enqueue(frame);
        return true;
    }

    /// <summary>Takes the next frame that the machine has sent completely, with its check tryte.</summary>
    public bool TryTakeSent([NotNullWhen(true)] out short[]? frame)
    {
        return _outgoing.TryDequeue(out frame);
    }

    /// <summary>One clock cycle.</summary>
    /// <param name="sent">The outgoing wire in this cycle.</param>
    /// <param name="sending">The machine has a frame on the outgoing wire in this cycle.</param>
    internal void Step(int sent, bool sending)
    {
        Hear(sent, sending);
        Play();
        _wires.Carrier = _playing.Length > 0;
        _wires.Level = _wires.Carrier ? T3.GetTrit(_playing[_wires.Position / 9], _wires.Position % 9) : 0;
        _wires.Number = Station;
    }

    /// <summary>Only what is on the wires. The queues and the plug are outside the machine.</summary>
    internal void Save(BinaryWriter writer)
    {
        writer.Write(_wires.Level);
        writer.Write(_wires.Carrier ? 1 : 0);
        writer.Write(_wires.Number);
        writer.Write(_wires.Position);
        writer.Write(_wires.Gap);
        writer.Write(_wires.HeardTrits);
        writer.Write(_wires.HeardTryte);
        writer.Write(_playing.Length);
        SaveTrytes(writer, _playing);
        SaveTrytes(writer, _heard);
    }

    internal void Load(BinaryReader reader)
    {
        _wires.Level = Math.Clamp(reader.ReadInt32(), -1, 1);
        _wires.Carrier = reader.ReadInt32() > 0;
        _wires.Number = Math.Clamp(reader.ReadInt32(), 0, MaxStation);
        _wires.Position = Math.Max(reader.ReadInt32(), 0);
        _wires.Gap = Math.Clamp(reader.ReadInt32(), 0, Gap);
        _wires.HeardTrits = Math.Max(reader.ReadInt32(), 0);
        _wires.HeardTryte = T3.Lo(reader.ReadInt32());
        int length = Math.Clamp(reader.ReadInt32(), 0, MaxTrytes);
        short[] playing = LoadTrytes(reader)[..length];
        // Without a plug, or at the end of the frame, there is nothing left to play.
        _playing = Station == 0 || _wires.Position >= 9 * length ? [] : playing;
        LoadTrytes(reader).CopyTo(_heard, 0);
    }

    /// <summary>Nothing on either wire, and nothing on its way in: a machine that is off or being reset does not hear what is said to it.</summary>
    internal void Rest()
    {
        _incoming.Clear();
        _playing = [];
        _wires = default;
        _wires.Number = Station;
    }

    private static void SaveTrytes(BinaryWriter writer, short[] trytes)
    {
        for (int i = 0; i < MaxTrytes; i++)
        {
            writer.Write(i < trytes.Length ? trytes[i] : (short)0);
        }
    }

    private static short[] LoadTrytes(BinaryReader reader)
    {
        short[] trytes = new short[MaxTrytes];
        for (int i = 0; i < MaxTrytes; i++)
        {
            trytes[i] = (short)T3.Lo(reader.ReadInt16());
        }
        return trytes;
    }

    private void Play()
    {
        if (_playing.Length > 0)
        {
            if (++_wires.Position < 9 * _playing.Length)
            {
                return;
            }
            _playing = [];
            _wires.Gap = Gap;
        }
        else if (_wires.Gap > 0)
        {
            _wires.Gap--;
        }
        if (_wires.Gap == 0 && _incoming.TryDequeue(out short[]? frame))
        {
            Received++;
            _playing = frame;
            _wires.Position = 0;
        }
    }

    private void Hear(int sent, bool sending)
    {
        if (sending)
        {
            int place = _wires.HeardTrits % 9;
            int index = _wires.HeardTrits / 9;
            _wires.HeardTryte = (place == 0 ? 0 : _wires.HeardTryte) + (sent * T3.Pow3(place));
            if (place == 8 && index < _heard.Length)
            {
                _heard[index] = (short)_wires.HeardTryte;
            }
            _wires.HeardTrits++;
            return;
        }
        if (_wires.HeardTrits == 0)
        {
            return;
        }
        int trits = _wires.HeardTrits;
        _wires.HeardTrits = 0;
        if (Station == 0)
        {
            return;
        }
        if (trits % 9 != 0 || trits / 9 > MaxTrytes)
        {
            Damaged++;
            return;
        }
        Sent++;
        _outgoing.Enqueue(_heard[..(trits / 9)]);
    }

    /// <summary>What a snapshot keeps, besides the frames themselves.</summary>
    private struct Wires
    {
        public int Level;
        public bool Carrier;
        public int Number;

        /// <summary>The trit of the played frame that is on the wire.</summary>
        public int Position;

        /// <summary>Cycles until the next frame may begin.</summary>
        public int Gap;

        public int HeardTrits;
        public int HeardTryte;
    }
}
