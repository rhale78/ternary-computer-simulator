using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>What one counter remembers.</summary>
public record struct CounterState
{
    /// <summary>Steps left.</summary>
    public int Count { get; set; }

    /// <summary>The period in steps.</summary>
    public int Reload { get; set; }

    public int Compare { get; set; }

    public bool Running { get; set; }

    /// <summary>Runs to the end once and stops.</summary>
    public bool Once { get; set; }

    /// <summary>What it counts: 0 clock cycles, + rising edges on IN, - the ends of the counter before it.</summary>
    public int Source { get; set; }

    /// <summary>Asks for an interrupt at the end.</summary>
    public bool Asks { get; set; }

    /// <summary>The wire IN as it was one, two and three cycles ago.</summary>
    public int First { get; set; }

    public int Second { get; set; }

    public int Before { get; set; }

    /// <summary>It came to its end in the last cycle. The counter behind it sees that now.</summary>
    public bool Ended { get; set; }

    /// <summary>What a program reads from the port MODE.</summary>
    public readonly int Mode => (Running ? 1 : 0) + (Once ? 3 : 0) + (9 * Source) + (Asks ? 27 : 0);

    /// <summary>The level of the pin OUT.</summary>
    public readonly int Out => !Running || Reload <= 0 ? 0 : Count > Compare ? 1 : -1;
}

/// <summary>All of U17. Bit i of <see cref="Flags"/> belongs to counter i - 1.</summary>
public record struct CountersState
{
    /// <summary>The counter that the ports talk to: -1, 0 or +1.</summary>
    public int Channel { get; set; }

    /// <summary>Counters whose end nobody has acknowledged.</summary>
    public int Flags { get; set; }

    public CounterState Minus { get; set; }

    public CounterState Zero { get; set; }

    public CounterState Plus { get; set; }

    /// <summary>The counters by place, 0 to 2.</summary>
    public CounterState this[int place]
    {
        readonly get => place switch { 0 => Minus, 1 => Zero, _ => Plus };
        set
        {
            switch (place)
            {
                case 0:
                    Minus = value;
                    break;
                case 1:
                    Zero = value;
                    break;
                default:
                    Plus = value;
                    break;
            }
        }
    }
}

/// <summary>
/// Three 18-trit counters for programs. Base port 117. Holds line 7 while a counter that may interrupt has an unacknowledged end. Agrees with the
/// chip in the gates cycle by cycle: a read takes effect before the <see cref="Advance"/> of its cycle, a write after it.
/// </summary>
public sealed class CounterDevice : IPortDevice
{
    public const int Base = 117;
    public const int Counters = 3;

    /// <summary>Size of the chip in a snapshot.</summary>
    public const int SavedBytes = 8 + (Counters * ((7 * 4) + 4));

    private readonly InterruptController _interrupts;
    private readonly PinHeader _header;
    private readonly CounterState[] _counters = new CounterState[Counters];
    private int _channel;
    private int _flags;
    private Noted? _noted;

    internal CounterDevice(InterruptController interrupts, PinHeader header)
    {
        _interrupts = interrupts;
        _header = header;
    }

    /// <summary>The interrupt wire.</summary>
    public bool Interrupt => (_flags & Asking()) != 0;

    /// <summary>All registers at once, for the gate engine that takes over or gives back.</summary>
    public CountersState State
    {
        get => new CountersState { Channel = _channel, Flags = _flags, Minus = _counters[0], Zero = _counters[1], Plus = _counters[2] };
        set
        {
            Set(value);
            _interrupts.SetLevel(InterruptController.CountersLine, Interrupt);
        }
    }

    /// <summary>True when no counter moves and none is about to. Then the chip does not notice how much time passes.</summary>
    public bool IsAtRest => QuietCycles() == long.MaxValue && !Array.Exists(_counters, (CounterState c) => CountsCycles(c));

    /// <summary>
    /// Cycles until the interrupt line may rise, or long.MaxValue when it will not. Never later than it really does; it may be sooner when a
    /// counter waits for edges or for another counter. 1 when it has just risen: the interrupt controller sees it with the next cycle.
    /// </summary>
    public long CyclesUntilEvent
    {
        get
        {
            if (Interrupt)
            {
                return _interrupts.IsLatched(InterruptController.CountersLine) ? long.MaxValue : 1;
            }
            long result = long.MaxValue;
            for (int i = 0; i < Counters; i++)
            {
                if (_counters[i].Asks)
                {
                    result = Math.Min(result, EarliestEnd(i, 1, 0));
                }
            }
            return result;
        }
    }

    /// <summary>The level of the pin OUT of a counter, by place 0 to 2.</summary>
    public int Out(int place)
    {
        return _counters[place].Out;
    }

    public int Read(int register)
    {
        CounterState chosen = _counters[_channel + 1];
        return register switch
        {
            -1 => T3.FromPlanes((uint)_flags, 0),
            0 => _channel,
            1 => chosen.Count,
            2 => chosen.Reload,
            3 => chosen.Compare,
            4 => chosen.Mode,
            _ => 0,
        };
    }

    public void Write(int register, int value)
    {
        _noted = null;
        ref CounterState chosen = ref _counters[_channel + 1];
        switch (register)
        {
            case -1:
                T3.ToPlanes(value, out uint taken, out uint _);
                // An end in this very cycle is not forgotten.
                _flags = (_flags & ~(int)taken) | JustEnded();
                break;
            case 0:
                _channel = T3.GetTrit(value, 0);
                break;
            case 2:
                chosen.Reload = value;
                break;
            case 3:
                chosen.Compare = value;
                break;
            case 4:
                bool starts = T3.GetTrit(value, 0) > 0 && !chosen.Running;
                chosen.Running = T3.GetTrit(value, 0) > 0;
                chosen.Once = T3.GetTrit(value, 1) > 0;
                chosen.Source = T3.GetTrit(value, 2);
                chosen.Asks = T3.GetTrit(value, 3) > 0;
                if (starts)
                {
                    chosen.Count = Math.Max(chosen.Reload, 0);
                }
                break;
        }
    }

    public void Advance(long cycles)
    {
        while (cycles > 0)
        {
            // The latch of the interrupt controller takes the wire as it was before the clock edge, like every flip-flop.
            _interrupts.SetLevel(InterruptController.CountersLine, Interrupt);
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

    /// <summary>What the chip holds now. It is the same object as long as nothing changes, so the undo log may keep one for each step.</summary>
    internal Noted Note => _noted ??= new Noted(State);

    /// <summary>The line at the interrupt controller is not touched.</summary>
    internal void GoBack(Noted note)
    {
        Set(note.State);
        _noted = note;
    }

    internal void Reset()
    {
        _noted = null;
        Array.Clear(_counters);
        _channel = 0;
        _flags = 0;
        _interrupts.SetLevel(InterruptController.CountersLine, false);
    }

    internal void Save(BinaryWriter writer)
    {
        writer.Write(_channel);
        writer.Write(_flags);
        foreach (CounterState counter in _counters)
        {
            writer.Write(counter.Count);
            writer.Write(counter.Reload);
            writer.Write(counter.Compare);
            writer.Write(counter.Source);
            writer.Write(counter.First);
            writer.Write(counter.Second);
            writer.Write(counter.Before);
            writer.Write(counter.Running);
            writer.Write(counter.Once);
            writer.Write(counter.Asks);
            writer.Write(counter.Ended);
        }
    }

    internal void Load(BinaryReader reader)
    {
        // The interrupt controller has loaded its own latches.
        _noted = null;
        _channel = T3.GetTrit(reader.ReadInt32(), 0);
        _flags = reader.ReadInt32() & 7;
        for (int i = 0; i < Counters; i++)
        {
            _counters[i] = new CounterState
            {
                Count = Math.Clamp(reader.ReadInt32(), 0, T3.WordMax),
                Reload = T3.Wrap18(reader.ReadInt32()),
                Compare = T3.Wrap18(reader.ReadInt32()),
                Source = T3.GetTrit(reader.ReadInt32(), 0),
                First = T3.GetTrit(reader.ReadInt32(), 0),
                Second = T3.GetTrit(reader.ReadInt32(), 0),
                Before = T3.GetTrit(reader.ReadInt32(), 0),
                Running = reader.ReadBoolean(),
                Once = reader.ReadBoolean(),
                Asks = reader.ReadBoolean(),
                Ended = reader.ReadBoolean(),
            };
        }
    }

    /// <summary>For snapshots from before there were counters.</summary>
    internal void LoadNothing()
    {
        Reset();
    }

    /// <summary>One clock cycle. Every part works with what the others held at its beginning, like flip-flops do.</summary>
    private void Step()
    {
        _noted = null;
        int ended = JustEnded();
        for (int i = 0; i < Counters; i++)
        {
            CounterState old = _counters[i];
            bool step = old.Source switch
            {
                0 => true,
                > 0 => old.Second > 0 && old.Before <= 0,
                _ => (ended & (1 << Previous(i))) != 0,
            };
            bool counts = old.Running && old.Reload > 0 && step;
            bool ends = counts && old.Count <= 1;
            ref CounterState now = ref _counters[i];
            if (counts)
            {
                now.Count = ends ? old.Reload : old.Count - 1;
                now.Running = !(ends && old.Once);
            }
            now.Ended = ends;
            now.First = Incoming(i);
            now.Second = old.First;
            now.Before = old.Second;
            _flags |= ends ? 1 << i : 0;
        }
    }

    private void Set(in CountersState value)
    {
        _noted = null;
        _channel = value.Channel;
        _flags = value.Flags;
        for (int i = 0; i < Counters; i++)
        {
            _counters[i] = value[i];
        }
    }

    /// <summary>For how many cycles nothing but the counts will change, or changes in a way that nobody notices.</summary>
    private long QuietCycles()
    {
        long quiet = long.MaxValue;
        for (int i = 0; i < Counters; i++)
        {
            ref CounterState counter = ref _counters[i];
            if (counter.First != Incoming(i) || counter.Second != counter.First || counter.Before != counter.Second
                || (counter.Ended && !IsFree(i)))
            {
                return 0;
            }
            if (CountsCycles(counter) && !IsFree(i))
            {
                quiet = Math.Min(quiet, Math.Max(counter.Count, 1) - 1);
            }
        }
        return quiet;
    }

    private void Skip(long cycles)
    {
        if (cycles == 0)
        {
            return;
        }
        for (int i = 0; i < Counters; i++)
        {
            ref CounterState counter = ref _counters[i];
            if (!CountsCycles(counter))
            {
                if (counter.Ended)
                {
                    counter.Ended = false;
                    _noted = null;
                }
                continue;
            }
            _noted = null;
            int left = Math.Max(counter.Count, 1);
            if (cycles < left)
            {
                counter.Count -= (int)cycles;
                counter.Ended = false;
                continue;
            }
            // Only a free counter comes here.
            long past = (cycles - left) % counter.Reload;
            counter.Count = counter.Reload - (int)past;
            counter.Ended = past == 0;
        }
    }

    /// <summary>It runs over and over, its end has been noted already, and no other counter waits for it. So its ends need not be looked at one by one.</summary>
    private bool IsFree(int place)
    {
        ref CounterState counter = ref _counters[place];
        ref CounterState next = ref _counters[(place + 1) % Counters];
        return CountsCycles(counter) && !counter.Once && (_flags & (1 << place)) != 0 && !(next.Source < 0 && next.Running);
    }

    /// <summary>The soonest a counter can come to the end for the n-th time from now.</summary>
    private long EarliestEnd(int place, long times, int depth)
    {
        CounterState counter = _counters[place];
        if (!counter.Running || counter.Reload <= 0 || (counter.Once && times > 1))
        {
            return long.MaxValue;
        }
        long steps = Limited(Math.Max(counter.Count, 1) + ((Int128)(times - 1) * counter.Reload));
        if (counter.Source == 0)
        {
            return steps;
        }
        if (counter.Source > 0)
        {
            return counter.Before == counter.Second && counter.Second == counter.First && counter.First == Incoming(place) ? long.MaxValue : 1;
        }
        int previous = Previous(place);
        if (_counters[previous].Ended)
        {
            steps--;
        }
        if (steps == 0)
        {
            return 1;
        }
        if (depth == Counters - 1)
        {
            // All three wait for each other.
            return JustEnded() != 0 ? 1 : long.MaxValue;
        }
        long end = EarliestEnd(previous, steps, depth + 1);
        return end == long.MaxValue ? end : end + 1;
    }

    private static long Limited(Int128 value)
    {
        return value > long.MaxValue / 4 ? long.MaxValue / 4 : (long)value;
    }

    private static bool CountsCycles(in CounterState counter)
    {
        return counter.Running && counter.Reload > 0 && counter.Source == 0;
    }

    private static int Previous(int place)
    {
        return (place + Counters - 1) % Counters;
    }

    private int Incoming(int place)
    {
        return _header.Read(PinHeader.Pins + place, 1);
    }

    private int Asking()
    {
        return (_counters[0].Asks ? 1 : 0) | (_counters[1].Asks ? 2 : 0) | (_counters[2].Asks ? 4 : 0);
    }

    private int JustEnded()
    {
        return (_counters[0].Ended ? 1 : 0) | (_counters[1].Ended ? 2 : 0) | (_counters[2].Ended ? 4 : 0);
    }

    internal sealed record Noted(CountersState State);
}
