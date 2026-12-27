using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>A queue of key events. Holds line 1 while an event waits. Base port 27.</summary>
public sealed class KeyboardDevice : IPortDevice
{
    public const int Base = 27;

    /// <summary>Further events are dropped while the queue is full.</summary>
    public const int Capacity = 243;

    private const int MaxKeyCode = 121;

    private readonly InterruptController _interrupts;

    // 2026-12-26: a ring instead of a Queue, because the memory part of U11 uses the same cells.
    private readonly int[] _cells = new int[Capacity];
    private readonly Queue<KeyArrival> _arrivals = new();
    private int _count;

    internal KeyboardDevice(InterruptController interrupts)
    {
        _interrupts = interrupts;
    }

    /// <summary>Events waiting, those on their way into the circuits included.</summary>
    public int Count => _count + _arrivals.Count;

    /// <summary>The event the next read of DATA will take out, or 0. Looking at it leaves it in the queue.</summary>
    public int Next => _count > 0 ? _cells[First] : 0;

    /// <summary>The cells of the queue. Behind the last one comes the first.</summary>
    internal int[] Cells => _cells;

    /// <summary>The cell with the oldest event.</summary>
    internal int First { get; private set; }

    /// <summary>Events in the cells.</summary>
    internal int Stored => _count;

    /// <summary>U11 made of gates is at work. What happens at the keyboard waits here until the chip takes it at a clock edge, one event at a time.</summary>
    internal bool IsOnGates { get; private set; }

    internal bool HasArrivals => _arrivals.Count > 0;

    internal KeyArrival Arrival => _arrivals.Peek();

    /// <summary>Live modifiers: shift 1, ctrl 3, alt 9.</summary>
    public int Modifiers { get; private set; }

    /// <returns>False when the queue is full and the event was dropped.</returns>
    public bool Press(int code, int character = 0, bool shift = false, bool ctrl = false, bool alt = false)
    {
        return Add(code, character, shift, ctrl, alt, released: false);
    }

    public bool Release(int code, int character = 0, bool shift = false, bool ctrl = false, bool alt = false)
    {
        return Add(code, character, shift, ctrl, alt, released: true);
    }

    public int Read(int register)
    {
        switch (register)
        {
            case 0:
                if (_count == 0)
                {
                    return 0;
                }
                int word = Next;
                Drop();
                _interrupts.SetLevel(InterruptController.KeyboardLine, _count > 0);
                return word;
            case 1:
                return _count;
            case 2:
                return Modifiers;
            default:
                return 0;
        }
    }

    public void Write(int register, int value)
    {
    }

    internal void Reset()
    {
        _arrivals.Clear();
        IsOnGates = false;
        First = 0;
        _count = 0;
        Modifiers = 0;
    }

    internal void Save(BinaryWriter writer)
    {
        writer.Write(Modifiers);
        writer.Write(_count);
        for (int i = 0; i < _count; i++)
        {
            writer.Write(_cells[(First + i) % Capacity]);
        }
    }

    internal void Load(BinaryReader reader)
    {
        Reset();
        Modifiers = reader.ReadInt32();
        int count = Math.Min(reader.ReadInt32(), Capacity);
        for (int i = 0; i < count; i++)
        {
            Append(reader.ReadInt32());
        }
    }

    private bool Add(int code, int character, bool shift, bool ctrl, bool alt, bool released)
    {
        if (code is < 0 or > MaxKeyCode)
        {
            throw new ArgumentOutOfRangeException(nameof(code), code, "Key codes run from 0 to 121.");
        }
        int modifiers = (shift ? 1 : 0) + (ctrl ? 3 : 0) + (alt ? 9 : 0);
        int low = character is > 0 and <= T3.TryteMax ? character : 0;
        int high = code + (243 * modifiers) + (released ? 6561 : 0);
        KeyArrival arrival = new KeyArrival(T3.Join(low, high), modifiers);
        bool fits = Count < Capacity;
        if (IsOnGates)
        {
            // The chip drops it by itself when the queue is still full then.
            _arrivals.Enqueue(arrival);
        }
        else
        {
            TakeIn(arrival);
        }
        return fits;
    }

    /// <summary>From now on the queue and its counters are those of the chip. The chip must have been given what this object holds.</summary>
    internal void BeginGates()
    {
        IsOnGates = true;
    }

    /// <summary>The circuits have stopped. What the chip has not taken yet comes in now.</summary>
    internal void EndGates()
    {
        IsOnGates = false;
        while (_arrivals.TryDequeue(out KeyArrival arrival))
        {
            TakeIn(arrival);
        }
        _interrupts.SetLevel(InterruptController.KeyboardLine, _count > 0);
    }

    /// <summary>The chip has taken the arrival that comes first.</summary>
    internal void Arrived()
    {
        Modifiers = _arrivals.Dequeue().Modifiers;
    }

    /// <summary>Puts an event behind the others.</summary>
    internal void Append(int word)
    {
        _cells[(First + _count) % Capacity] = word;
        _count++;
    }

    /// <summary>Forgets the oldest event.</summary>
    internal void Drop()
    {
        First = (First + 1) % Capacity;
        _count--;
    }

    /// <summary>The same cells and the same things on their way as in another keyboard, for a board that goes on where another one is.</summary>
    internal void CopyFrom(KeyboardDevice other)
    {
        other._cells.CopyTo(_cells, 0);
        First = other.First;
        _count = other._count;
        Modifiers = other.Modifiers;
        IsOnGates = other.IsOnGates;
        _arrivals.Clear();
        foreach (KeyArrival arrival in other._arrivals)
        {
            _arrivals.Enqueue(arrival);
        }
    }

    private void TakeIn(KeyArrival arrival)
    {
        Modifiers = arrival.Modifiers;
        if (_count < Capacity)
        {
            Append(arrival.Word);
            _interrupts.SetLevel(InterruptController.KeyboardLine, true);
        }
    }
}

/// <summary>A key event as the keyboard sends it.</summary>
/// <param name="Word">What a program will read from DATA.</param>
/// <param name="Modifiers">Shift 1, ctrl 3, alt 9.</param>
internal readonly record struct KeyArrival(int Word, int Modifiers);
