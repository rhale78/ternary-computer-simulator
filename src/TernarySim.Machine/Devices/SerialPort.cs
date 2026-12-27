using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>
/// Everything the serial chip remembers, register by register as it is in the gates (docs/spec/02-machine.md, k=10), so the two engines
/// can take over from each other in the middle of a character.
/// </summary>
public record struct SerialState
{
    /// <summary>Clock cycles per trit.</summary>
    public int Rate { get; set; }

    public bool InterruptOn { get; set; }

    public bool Loopback { get; set; }

    /// <summary>The sense wire as it was one cycle ago.</summary>
    public int Sense { get; set; }

    /// <summary>The incoming line as it was one cycle ago, and two cycles ago.</summary>
    public int Now { get; set; }

    public int Before { get; set; }

    /// <summary>The tryte that waits for the sender.</summary>
    public int Hold { get; set; }

    public bool HoldFull { get; set; }

    /// <summary>The trits still to be sent, the one on the wire lowest.</summary>
    public int Sending { get; set; }

    /// <summary>Trit times until the character is over, 0 at rest.</summary>
    public int SendTrits { get; set; }

    public int SendWait { get; set; }

    /// <summary>The last ten trits that were sampled, the newest highest.</summary>
    public int Sampled { get; set; }

    /// <summary>Samples still to be taken, 0 while waiting for a start.</summary>
    public int ReceiveTrits { get; set; }

    public int ReceiveWait { get; set; }

    /// <summary>The wait for the middle of the start trit: the counter runs twice as fast.</summary>
    public bool Half { get; set; }

    /// <summary>Sum modulo 3 of what was sampled, starting from - so that the start trit brings it to 0.</summary>
    public int Sum { get; set; }

    /// <summary>The queue, oldest first.</summary>
    public int First { get; set; }

    public int Second { get; set; }

    public int Third { get; set; }

    public int Count { get; set; }

    public int CheckErrors { get; set; }

    public int Lost { get; set; }
}

/// <summary>
/// Sends and receives trytes over one ternary wire each way. Base port 90. Holds line 5 while a received tryte waits and the interrupt is on.
/// Agrees with the chip in the gates cycle by cycle: a read takes effect before the <see cref="Advance"/> of its cycle, a write after it.
/// </summary>
public sealed class SerialPort : IPortDevice
{
    public const int Base = 90;
    public const int DefaultRate = 81;

    /// <summary>Both error counters stop here.</summary>
    public const int MaxErrors = 13;

    /// <summary>Received trytes the chip can keep.</summary>
    public const int QueueLength = 3;

    private readonly InterruptController _interrupts;
    private SerialState _state;

    internal SerialPort(InterruptController interrupts)
    {
        _interrupts = interrupts;
    }

    /// <summary>What is plugged in, and the way to the outside.</summary>
    public SerialCable Cable { get; } = new();

    /// <summary>The level the chip gives to the outgoing wire.</summary>
    public int Line => _state.Loopback ? 0 : SentTrit;

    /// <summary>The interrupt wire.</summary>
    public bool Interrupt => _state.InterruptOn && _state.Count > 0;

    /// <summary>All registers at once, for the gate engine that takes over or gives back.</summary>
    public SerialState State
    {
        get => _state;
        set
        {
            _state = value;
            _interrupts.SetLevel(InterruptController.SerialLine, Interrupt);
        }
    }

    /// <summary>
    /// True when nothing moves on the lines and nothing is about to. Then the chip does not notice how much time passes.
    /// </summary>
    public bool IsAtRest => QuietCycles() == long.MaxValue;

    /// <summary>
    /// Cycles until the interrupt line may rise, or long.MaxValue when it will not. Never later than it really does; it may be sooner,
    /// because nobody knows how a character ends before it has begun. 1 when it has just risen: the interrupt controller sees it with the next cycle.
    /// </summary>
    public long CyclesUntilEvent
    {
        get
        {
            if (Interrupt)
            {
                return _interrupts.IsLatched(InterruptController.SerialLine) ? long.MaxValue : 1;
            }
            if (!_state.InterruptOn)
            {
                return long.MaxValue;
            }
            if (_state.ReceiveTrits > 0)
            {
                return ReceiveQuiet() + 1 + ((_state.ReceiveTrits - 1L) * Math.Max(_state.Rate, 1));
            }
            long quiet = QuietCycles();
            return quiet == long.MaxValue ? quiet : quiet + 1;
        }
    }

    private int SentTrit => T3.GetTrit(_state.Sending, 0);

    public int Read(int register)
    {
        switch (register)
        {
            case 0:
                return Take();
            case 1:
                return _state.Count + (9 * (_state.HoldFull ? -1 : _state.SendTrits > 0 ? 0 : 1)) + (27 * _state.Sense);
            case 2:
                return _state.Rate;
            case 3:
                return (_state.InterruptOn ? 1 : 0) + (_state.Loopback ? 3 : 0);
            case 4:
                int errors = _state.CheckErrors + (27 * _state.Lost);
                _state.CheckErrors = 0;
                _state.Lost = 0;
                return errors;
            default:
                return 0;
        }
    }

    public void Write(int register, int value)
    {
        switch (register)
        {
            case 0:
                _state.Hold = T3.Lo(value);
                _state.HoldFull = true;
                break;
            case 2:
                _state.Rate = T3.Lo(value);
                break;
            case 3:
                _state.InterruptOn = T3.GetTrit(value, 0) > 0;
                _state.Loopback = T3.GetTrit(value, 1) > 0;
                break;
        }
    }

    public void Advance(long cycles)
    {
        while (cycles > 0)
        {
            // The latch of the interrupt controller takes the wire as it was before the clock edge, like every flip-flop.
            _interrupts.SetLevel(InterruptController.SerialLine, Interrupt);
            long quiet = QuietCycles();
            if (quiet >= cycles)
            {
                Skip(cycles);
                return;
            }
            Skip(quiet);
            Step();
            cycles -= quiet + 1;
        }
    }

    internal void Reset()
    {
        _state = new SerialState { Rate = DefaultRate, Sense = -1 };
        Cable.Rest();
        _interrupts.SetLevel(InterruptController.SerialLine, false);
    }

    internal void Save(BinaryWriter writer)
    {
        writer.Write(_state.Rate);
        writer.Write(_state.InterruptOn);
        writer.Write(_state.Loopback);
        writer.Write(_state.Sense);
        writer.Write(_state.Now);
        writer.Write(_state.Before);
        writer.Write(_state.Hold);
        writer.Write(_state.HoldFull);
        writer.Write(_state.Sending);
        writer.Write(_state.SendTrits);
        writer.Write(_state.SendWait);
        writer.Write(_state.Sampled);
        writer.Write(_state.ReceiveTrits);
        writer.Write(_state.ReceiveWait);
        writer.Write(_state.Half);
        writer.Write(_state.Sum);
        writer.Write(_state.First);
        writer.Write(_state.Second);
        writer.Write(_state.Third);
        writer.Write(_state.Count);
        writer.Write(_state.CheckErrors);
        writer.Write(_state.Lost);
        Cable.Save(writer);
    }

    internal void Load(BinaryReader reader)
    {
        // The interrupt controller has loaded its own latches.
        _state = new SerialState
        {
            Rate = T3.Lo(reader.ReadInt32()),
            InterruptOn = reader.ReadBoolean(),
            Loopback = reader.ReadBoolean(),
            Sense = T3.GetTrit(reader.ReadInt32(), 0),
            Now = T3.GetTrit(reader.ReadInt32(), 0),
            Before = T3.GetTrit(reader.ReadInt32(), 0),
            Hold = T3.Lo(reader.ReadInt32()),
            HoldFull = reader.ReadBoolean(),
            Sending = reader.ReadInt32(),
            SendTrits = Math.Clamp(reader.ReadInt32(), 0, SerialCable.FrameTrits),
            SendWait = T3.Lo(reader.ReadInt32()),
            Sampled = reader.ReadInt32(),
            ReceiveTrits = Math.Clamp(reader.ReadInt32(), 0, SerialCable.FrameTrits),
            ReceiveWait = T3.Lo(reader.ReadInt32()),
            Half = reader.ReadBoolean(),
            Sum = T3.GetTrit(reader.ReadInt32(), 0),
            First = T3.Lo(reader.ReadInt32()),
            Second = T3.Lo(reader.ReadInt32()),
            Third = T3.Lo(reader.ReadInt32()),
            Count = Math.Clamp(reader.ReadInt32(), 0, QueueLength),
            CheckErrors = Math.Clamp(reader.ReadInt32(), 0, MaxErrors),
            Lost = Math.Clamp(reader.ReadInt32(), 0, MaxErrors),
        };
        Cable.Load(reader);
    }

    /// <summary>For snapshots from before there was a serial port.</summary>
    internal void LoadNothing()
    {
        Reset();
    }

    private int Take()
    {
        if (_state.Count == 0)
        {
            return 0;
        }
        if (_state.InterruptOn)
        {
            // Should the wire have risen only in this cycle, the latch still sees it.
            _interrupts.Pulse(InterruptController.SerialLine);
        }
        int oldest = _state.First;
        _state.First = _state.Second;
        _state.Second = _state.Third;
        _state.Third = 0;
        _state.Count--;
        return oldest;
    }

    /// <summary>One clock cycle. Every part works with what the others held at its beginning, like flip-flops do.</summary>
    private void Step()
    {
        SerialState old = _state;
        int line = Line;
        int incoming = old.Loopback ? SentTrit : Cable.Level;
        Send(in old);
        Receive(in old);
        _state.Before = old.Now;
        _state.Now = incoming;
        _state.Sense = Cable.Sense;
        Cable.Step(line, old.Rate);
    }

    private void Send(in SerialState old)
    {
        bool ends = false;
        if (old.SendTrits > 0)
        {
            _state.SendWait = T3.Lo(old.SendWait - 1);
            if (_state.SendWait <= 0)
            {
                _state.SendWait = old.Rate;
                _state.Sending = T3.Shr(old.Sending, 1);
                _state.SendTrits--;
                ends = _state.SendTrits == 0;
            }
        }
        if (old.HoldFull && (old.SendTrits == 0 || ends))
        {
            _state.Sending = SerialCable.Frame(old.Hold);
            _state.SendTrits = SerialCable.FrameTrits;
            _state.SendWait = old.Rate;
            _state.HoldFull = false;
        }
    }

    private void Receive(in SerialState old)
    {
        if (old.ReceiveTrits == 0)
        {
            if (old.Now > 0 && old.Before <= 0)
            {
                _state.ReceiveTrits = SerialCable.FrameTrits;
                _state.ReceiveWait = old.Rate;
                _state.Half = true;
                _state.Sum = -1;
            }
            return;
        }
        _state.ReceiveWait = T3.Lo(old.ReceiveWait - (old.Half ? 2 : 1));
        if (_state.ReceiveWait > 0)
        {
            return;
        }
        _state.ReceiveWait = old.Rate;
        _state.Half = false;
        _state.Sum = T3.Sum(old.Sum, old.Now);
        _state.Sampled = T3.Shr(old.Sampled, 1) + (T3.Pow3(9) * old.Now);
        _state.ReceiveTrits = old.Half && old.Now <= 0 ? 0 : old.ReceiveTrits - 1;
        if (old.ReceiveTrits != 1)
        {
            return;
        }
        if (old.Sum != 0 || old.Now != 0)
        {
            _state.CheckErrors = Math.Min(_state.CheckErrors + 1, MaxErrors);
        }
        else
        {
            Keep(T3.Lo(old.Sampled));
        }
    }

    private void Keep(int tryte)
    {
        switch (_state.Count)
        {
            case 0:
                _state.First = tryte;
                break;
            case 1:
                _state.Second = tryte;
                break;
            case 2:
                _state.Third = tryte;
                break;
            default:
                _state.Lost = Math.Min(_state.Lost + 1, MaxErrors);
                return;
        }
        _state.Count++;
    }

    /// <summary>For how many cycles nothing but the wait counters will move.</summary>
    private long QuietCycles()
    {
        int sent = SentTrit;
        int incoming = _state.Loopback ? sent : Cable.Level;
        if (_state.Now != incoming || _state.Before != _state.Now || _state.Sense != Cable.Sense || (_state.HoldFull && _state.SendTrits == 0))
        {
            return 0;
        }
        long quiet = Cable.QuietCycles(Line);
        if (_state.SendTrits > 0)
        {
            quiet = Math.Min(quiet, Math.Max(_state.SendWait - 1, 0));
        }
        return _state.ReceiveTrits > 0 ? Math.Min(quiet, ReceiveQuiet()) : quiet;
    }

    private long ReceiveQuiet()
    {
        return Math.Max(_state.ReceiveWait - 1, 0) / (_state.Half ? 2 : 1);
    }

    private void Skip(long cycles)
    {
        // Too many cycles for an int only pass while everything rests, and then no counter runs.
        int passed = (int)cycles;
        _state.SendWait -= _state.SendTrits > 0 ? passed : 0;
        _state.ReceiveWait -= _state.ReceiveTrits > 0 ? passed * (_state.Half ? 2 : 1) : 0;
        Cable.Skip(passed, _state.Rate);
    }
}
