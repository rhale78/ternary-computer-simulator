using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>
/// Everything the chip with the pins remembers, register by register as it is in the gates (docs/spec/02-machine.md, k=0). Each is a word:
/// the low tryte is bank A, the high one bank B, trit i is pin i.
/// </summary>
public record struct PinsState
{
    /// <summary>What an output shows.</summary>
    public int Latch { get; set; }

    /// <summary>+ for an output, 0 for an input.</summary>
    public int Direction { get; set; }

    /// <summary>+ when a change of this input asks for an interrupt.</summary>
    public int Enable { get; set; }

    /// <summary>Changes that nobody has acknowledged: + up, - down.</summary>
    public int Changed { get; set; }

    /// <summary>The pins as they were one, two and three cycles ago.</summary>
    public int First { get; set; }

    public int Second { get; set; }

    public int Before { get; set; }
}

/// <summary>
/// 18 general-purpose pins in two banks. Base port 0. Holds line 8 while an enabled pin has an unacknowledged change. Agrees with the chip in
/// the gates cycle by cycle: a read takes effect before the <see cref="Advance"/> of its cycle, a write after it.
/// </summary>
public sealed class PinsDevice : IPortDevice
{
    public const int Base = 0;

    /// <summary>Size of the chip in a snapshot.</summary>
    public const int SavedBytes = 8 * 4;

    private readonly InterruptController _interrupts;
    private readonly PinHeader _header;
    private PinsState _state;

    // Changes seen in the last clock cycle. An acknowledge in the same cycle does not take them away.
    private int _justChanged;
    private Noted? _noted;

    internal PinsDevice(InterruptController interrupts, PinHeader header)
    {
        _interrupts = interrupts;
        _header = header;
    }

    /// <summary>The interrupt wire.</summary>
    public bool Interrupt => IsAsking(_state);

    /// <summary>The levels on the pins themselves: outputs show the latch, the others what comes from outside.</summary>
    public int Wires => WiresOf(_state, _header);

    /// <summary>What a program reads from the two PINS ports.</summary>
    public int Levels => LevelsOf(_state);

    /// <summary>All registers at once, for the gate engine that takes over or gives back.</summary>
    public PinsState State
    {
        get => _state;
        set
        {
            _state = value;
            _justChanged = 0;
            _noted = null;
            _interrupts.SetLevel(InterruptController.PinsLine, Interrupt);
        }
    }

    /// <summary>
    /// Cycles until the interrupt line may rise, or long.MaxValue when it will not. Never later than it really does. 1 when it has just risen:
    /// the interrupt controller sees it with the next cycle.
    /// </summary>
    public long CyclesUntilEvent
    {
        get
        {
            if (Interrupt)
            {
                return _interrupts.IsLatched(InterruptController.PinsLine) ? long.MaxValue : 1;
            }
            return _state.Enable == 0 || IsAtRest ? long.MaxValue : 1;
        }
    }

    /// <summary>True when the last change on the pins has passed the flip-flops. Then the chip does not notice how much time passes.</summary>
    public bool IsAtRest => _state.Before == _state.Second && _state.Second == _state.First && _state.First == Wires;

    /// <summary>The levels on the wires: the latch where the chip drives, elsewhere what is connected outside.</summary>
    public static int WiresOf(in PinsState state, PinHeader header)
    {
        return Pick(state.Direction, state.Latch, header.Read(0, PinHeader.Pins));
    }

    /// <summary>What a program reads from the two PINS ports when the chip holds this.</summary>
    public static int LevelsOf(in PinsState state)
    {
        return Pick(state.Direction, state.Latch, state.Second);
    }

    public int Read(int register)
    {
        return register switch
        {
            0 => T3.Lo(Levels),
            1 => T3.Lo(_state.Direction),
            2 => T3.Lo(_state.Changed),
            3 => T3.Lo(_state.Enable),
            -1 => T3.Hi(Levels),
            -2 => T3.Hi(_state.Direction),
            -3 => T3.Hi(_state.Changed),
            -4 => T3.Hi(_state.Enable),
            _ => 0,
        };
    }

    public void Write(int register, int value)
    {
        _noted = null;
        bool second = register < 0;
        int part = T3.Lo(value);
        switch (second ? -register - 1 : register)
        {
            case 0:
                _state.Latch = Replace(_state.Latch, second, part);
                break;
            case 1:
                _state.Direction = Replace(_state.Direction, second, PlusOnly(part));
                break;
            case 2:
                int kept = Replace(_state.Changed, second, Without(second ? T3.Hi(_state.Changed) : T3.Lo(_state.Changed), part));
                _state.Changed = Latest(_justChanged, kept);
                break;
            case 3:
                _state.Enable = Replace(_state.Enable, second, PlusOnly(part));
                break;
        }
    }

    public void Advance(long cycles)
    {
        while (cycles > 0)
        {
            // The latch of the interrupt controller takes the wire as it was before the clock edge, like every flip-flop.
            _interrupts.SetLevel(InterruptController.PinsLine, Interrupt);
            if (IsAtRest)
            {
                if (_justChanged != 0)
                {
                    _justChanged = 0;
                    _noted = null;
                }
                return;
            }
            _noted = null;
            Step();
            cycles--;
        }
    }

    /// <summary>What the chip holds now. It is the same object as long as nothing changes, so the undo log may keep one for each step.</summary>
    internal Noted Note => _noted ??= new Noted(_state, _justChanged);

    /// <summary>The line at the interrupt controller is not touched.</summary>
    internal void GoBack(Noted note)
    {
        _state = note.State;
        _justChanged = note.JustChanged;
        _noted = note;
    }

    internal void Reset()
    {
        _noted = null;
        _state = default;
        _justChanged = 0;
        _interrupts.SetLevel(InterruptController.PinsLine, false);
    }

    internal void Save(BinaryWriter writer)
    {
        writer.Write(_state.Latch);
        writer.Write(_state.Direction);
        writer.Write(_state.Enable);
        writer.Write(_state.Changed);
        writer.Write(_state.First);
        writer.Write(_state.Second);
        writer.Write(_state.Before);
        writer.Write(_justChanged);
    }

    internal void Load(BinaryReader reader)
    {
        // The interrupt controller has loaded its own latches.
        _noted = null;
        _state = new PinsState
        {
            Latch = T3.Wrap18(reader.ReadInt32()),
            Direction = PlusOnly(T3.Wrap18(reader.ReadInt32())),
            Enable = PlusOnly(T3.Wrap18(reader.ReadInt32())),
            Changed = T3.Wrap18(reader.ReadInt32()),
            First = T3.Wrap18(reader.ReadInt32()),
            Second = T3.Wrap18(reader.ReadInt32()),
            Before = T3.Wrap18(reader.ReadInt32()),
        };
        _justChanged = T3.Wrap18(reader.ReadInt32());
    }

    /// <summary>For snapshots from before there were pins.</summary>
    internal void LoadNothing()
    {
        Reset();
    }

    /// <summary>One clock cycle. Every part works with what the others held at its beginning, like flip-flops do.</summary>
    private void Step()
    {
        PinsState old = _state;
        T3.ToPlanes(old.Second, out uint plus, out uint minus);
        T3.ToPlanes(old.Before, out uint plusBefore, out uint minusBefore);
        T3.ToPlanes(old.Direction, out uint outputs, out uint _);
        uint up = (plus & ~plusBefore) | (minusBefore & ~minus);
        uint down = (minus & ~minusBefore) | (plusBefore & ~plus);
        _justChanged = T3.FromPlanes(up & ~outputs, down & ~outputs);
        _state.Changed = Latest(_justChanged, old.Changed);
        _state.First = Wires;
        _state.Second = old.First;
        _state.Before = old.Second;
    }

    private static bool IsAsking(in PinsState state)
    {
        if (state.Enable == 0 || state.Changed == 0)
        {
            return false;
        }
        T3.ToPlanes(state.Changed, out uint plus, out uint minus);
        T3.ToPlanes(state.Enable, out uint enabled, out uint _);
        return ((plus | minus) & enabled) != 0;
    }

    /// <summary>Trit by trit: the first where the choice is +, otherwise the second.</summary>
    private static int Pick(int choice, int first, int second)
    {
        T3.ToPlanes(choice, out uint takes, out uint _);
        T3.ToPlanes(first, out uint plus, out uint minus);
        T3.ToPlanes(second, out uint otherPlus, out uint otherMinus);
        return T3.FromPlanes((plus & takes) | (otherPlus & ~takes), (minus & takes) | (otherMinus & ~takes));
    }

    /// <summary>Trit by trit: the newer change where there is one, otherwise the older.</summary>
    private static int Latest(int newer, int older)
    {
        T3.ToPlanes(newer, out uint plus, out uint minus);
        T3.ToPlanes(older, out uint oldPlus, out uint oldMinus);
        uint free = ~(plus | minus);
        return T3.FromPlanes(plus | (oldPlus & free), minus | (oldMinus & free));
    }

    /// <summary>The value with a 0 wherever the other number has none.</summary>
    private static int Without(int value, int taken)
    {
        T3.ToPlanes(value, out uint plus, out uint minus);
        T3.ToPlanes(taken, out uint takenPlus, out uint takenMinus);
        uint free = ~(takenPlus | takenMinus);
        return T3.FromPlanes(plus & free, minus & free);
    }

    private static int PlusOnly(int value)
    {
        T3.ToPlanes(value, out uint plus, out uint _);
        return T3.FromPlanes(plus, 0);
    }

    private static int Replace(int word, bool second, int part)
    {
        return second ? T3.Join(T3.Lo(word), part) : T3.Join(part, T3.Hi(word));
    }

    internal sealed record Noted(PinsState State, int JustChanged);
}
