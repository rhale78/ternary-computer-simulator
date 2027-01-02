using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>What the block mover does with the bus in the present cycle.</summary>
public enum DmaPhase
{
    /// <summary>Nothing: it moves its pointers to the next row, or to the first move of a row.</summary>
    Aim = -1,
    Read = 0,

    /// <summary>The second half of a move: a write, or the read from the other block when two are compared.</summary>
    Write = 1,
}

/// <summary>All that the chip U19 remembers.</summary>
public sealed record DmaState
{
    public int Source { get; init; }

    public int Destination { get; init; }

    public int Count { get; init; }

    public int Rows { get; init; } = 1;

    public int SourceStep { get; init; }

    public int DestinationStep { get; init; }

    /// <summary>The three trytes on their way, lane 0 lowest. VALUE is lane 0.</summary>
    public long Buffer { get; init; }

    /// <summary>Trytes of the present row that are still to be moved.</summary>
    public int Left { get; init; }

    /// <summary>+ busy, 0 ready, - refused.</summary>
    public int Status { get; init; }

    public bool Down { get; init; }

    /// <summary>The other side is VALUE and not a second block.</summary>
    public bool Fill { get; init; }

    /// <summary>0 writes, + looks for the first tryte that is equal, - for the first that is different.</summary>
    public int Looks { get; init; }

    /// <summary>1 to 3 when the last order has found something: so many trytes before the place where the pointers stand now.</summary>
    public int Found { get; init; }

    /// <summary>The program wants an interrupt when the order is done.</summary>
    public bool Tells { get; init; }

    /// <summary>Asks for the bus, or has it.</summary>
    public bool Wants { get; init; }

    public bool Owns { get; init; }

    /// <summary>-13 to 13: moves of this burst, or cycles of the pause after it.</summary>
    public int Beat { get; init; } = -DmaDevice.HalfBurst;

    public DmaPhase Phase { get; init; } = DmaPhase.Aim;

    /// <summary>The row is over, and the pointers go to the next one.</summary>
    public bool Turns { get; init; }
}

/// <summary>
/// The block mover U19: copies, fills, searches and compares rectangles of memory while the CPU has let go of the bus. The engine asks <see cref="CyclesUntilHold"/> when
/// it wants the bus, and calls <see cref="Grant"/> as soon as no transaction of the processor is under way. Everything else happens in <see cref="Advance"/>,
/// each tryte in the cycle in which the chip moves it. Base port -9.
/// </summary>
public sealed class DmaDevice : IPortDevice, IBusMaster
{
    public const int Base = -9;
    public const int Busy = 1;
    public const int Refused = -1;

    /// <summary>Moves in a burst, and cycles between two bursts.</summary>
    public const int Burst = BusMove.Burst;

    internal const int HalfBurst = BusMove.HalfBurst;
    internal const int SavedBytes = (9 * 4) + 8 + 7;

    private const long Lane1 = BusMove.Lane1;
    private const long Lane2 = BusMove.Lane2;

    private readonly MemorySystem _memory;
    private readonly Func<int> _waits;
    private readonly InterruptController _interrupts;
    private int _count;
    private int _sourceStep;
    private int _destinationStep;
    private bool _down;
    private bool _fill;
    private int _looks;
    private bool _tells;
    private Work _work;

    // Cycles since the bus was asked for, and cycles of a transaction that is under way.
    private long _waited;
    private int _spent;
    private DmaState? _state;

    internal DmaDevice(MemorySystem memory, Func<int> waits, InterruptController interrupts)
    {
        _interrupts = interrupts;
        _memory = memory;
        _waits = waits;
        State = new DmaState();
    }

    public bool IsBusy => _work.Status == Busy;

    /// <summary>The CPU has let go of the bus, and the chip has it.</summary>
    public bool Owns => _work.Owns;

    /// <summary>It asks for the bus, or has it.</summary>
    internal bool Wants => _work.Wants;

    bool IBusMaster.Wants => Wants;

    long IBusMaster.CyclesUntilHold => CyclesUntilHold;

    /// <summary>
    /// Cycles until the chip asks for the bus. 0 or less when it does already: it began that many cycles ago. long.MaxValue when it is at rest.
    /// </summary>
    internal long CyclesUntilHold => !IsBusy ? long.MaxValue : _work.Wants ? -_waited : HalfBurst + 1 - _work.Beat;

    /// <summary>Everything in the chip. The same object as long as nothing has changed. A transaction that is under way begins again when it is put back.</summary>
    internal DmaState State
    {
        get => _state ??= new DmaState
        {
            Source = _work.Source,
            Destination = _work.Destination,
            Count = _count,
            Rows = _work.Rows,
            SourceStep = _sourceStep,
            DestinationStep = _destinationStep,
            Buffer = _work.Buffer,
            Left = _work.Left,
            Status = _work.Status,
            Down = _down,
            Fill = _fill,
            Looks = _looks,
            Found = _work.Found,
            Tells = _tells,
            Wants = _work.Wants,
            Owns = _work.Owns,
            Beat = _work.Beat,
            Phase = _work.Phase,
            Turns = _work.Turns,
        };
        set
        {
            _state = value;
            _count = value.Count;
            _sourceStep = value.SourceStep;
            _destinationStep = value.DestinationStep;
            _down = value.Down;
            _fill = value.Fill;
            _looks = value.Looks;
            _tells = value.Tells;
            _work = new Work
            {
                Source = value.Source,
                Destination = value.Destination,
                Rows = value.Rows,
                Buffer = value.Buffer,
                Left = value.Left,
                Status = value.Status,
                Wants = value.Wants,
                Owns = value.Owns,
                Beat = value.Beat,
                Phase = value.Phase,
                Turns = value.Turns,
                Found = value.Found,
            };
            _waited = 0;
            _spent = 0;
        }
    }

    public int Read(int register)
    {
        return register switch
        {
            0 => _work.Status,
            1 => _work.Source,
            2 => _work.Destination,
            3 => _count,
            4 => _work.Rows,
            -1 => T3.Wrap9(_work.Buffer),
            -2 => _sourceStep,
            -3 => _destinationStep,
            -4 => _work.Found,
            _ => 0,
        };
    }

    /// <summary>All registers are locked while a transfer runs.</summary>
    public void Write(int register, int value)
    {
        if (IsBusy)
        {
            return;
        }
        _state = null;
        switch (register)
        {
            case 0:
                Start(T3.GetTrit(value, 0), T3.GetTrit(value, 1), T3.GetTrit(value, 2), T3.GetTrit(value, 3) > 0);
                break;
            case 1:
                _work.Source = value;
                break;
            case 2:
                _work.Destination = value;
                break;
            case 3:
                _count = value;
                break;
            case 4:
                _work.Rows = T3.Wrap9(value);
                break;
            case -1:
                _work.Buffer = T3.Wrap9(value) * (1 + Lane1 + Lane2);
                break;
            case -2:
                _sourceStep = value;
                break;
            case -3:
                _destinationStep = value;
                break;
        }
    }

    /// <summary>The bus belongs to the CPU, or to this chip.</summary>
    public void Advance(long cycles)
    {
        Advance(cycles, lent: false);
    }

    internal void Advance(long cycles, bool lent)
    {
        if (!IsBusy || cycles <= 0)
        {
            return;
        }
        _state = null;
        while (cycles > 0 && IsBusy)
        {
            if (!_work.Wants)
            {
                if (lent)
                {
                    // 2026-12-26: the bus belongs to U12 or U16, and the pause is time for the CPU.
                    break;
                }
                long pause = Math.Min(cycles, HalfBurst + 1 - _work.Beat);
                _work.Beat += (int)pause;
                cycles -= pause;
                if (_work.Beat > HalfBurst)
                {
                    _work.Beat = -HalfBurst;
                    _work.Wants = true;
                    _waited = 0;
                }
            }
            else if (!_work.Owns)
            {
                _waited += cycles;
                break;
            }
            else
            {
                int needs = Duration(_work) - _spent;
                if (cycles < needs)
                {
                    _spent += (int)cycles;
                    break;
                }
                cycles -= needs;
                _spent = 0;
                _memory.CyclesLeft = cycles;
                Finish(ref _work, moves: true);
                if (_tells && !IsBusy)
                {
                    _interrupts.Pulse(InterruptController.BlocksLine);
                }
            }
        }
    }

    /// <summary>The processor has let go a cycle ago: the chip takes the wires.</summary>
    /// <returns>Cycles until it gives them back.</returns>
    internal long Grant()
    {
        _state = null;
        _work.Owns = true;
        _waited = 0;
        return CyclesUntilRelease();
    }

    /// <summary>
    /// How long the present burst goes on. Only while the chip owns the bus. A search looks ahead in memory: if the disk changes just that place
    /// in between, the engine finds the chip still at work, or a few cycles too late at rest.
    /// </summary>
    internal long CyclesUntilRelease()
    {
        Work ahead = _work;
        long cycles = -_spent;
        while (ahead.Owns)
        {
            cycles += Duration(ahead);
            _memory.CyclesLeft = MemorySystem.OnlyLooks;
            Finish(ref ahead, moves: false);
        }
        return cycles;
    }

    long IBusMaster.LoanLength
    {
        get
        {
            Work ahead = _work;
            ahead.Beat = ahead.Wants ? ahead.Beat : -HalfBurst;
            ahead.Wants = true;
            ahead.Owns = true;
            long cycles = 0;
            while (ahead.Owns)
            {
                cycles += Duration(ahead);
                _memory.CyclesLeft = MemorySystem.OnlyLooks;
                Finish(ref ahead, moves: false);
            }
            return cycles;
        }
    }

    long IBusMaster.Grant()
    {
        return Grant();
    }

    long IBusMaster.CyclesUntilRelease()
    {
        return CyclesUntilRelease();
    }

    void IBusMaster.Advance(long cycles, bool lent)
    {
        Advance(cycles, lent);
    }

    internal void Reset()
    {
        State = new DmaState();
    }

    internal void Save(BinaryWriter writer)
    {
        writer.Write(_work.Source);
        writer.Write(_work.Destination);
        writer.Write(_count);
        writer.Write(_work.Rows);
        writer.Write(_sourceStep);
        writer.Write(_destinationStep);
        writer.Write(_work.Left);
        writer.Write(_work.Beat);
        writer.Write((int)_work.Phase);
        writer.Write(_work.Buffer);
        writer.Write((sbyte)_work.Status);
        writer.Write(_down);
        writer.Write(_fill);
        writer.Write((sbyte)(_work.Owns ? 2 : _work.Wants ? 1 : 0));
        writer.Write(_work.Turns);
        writer.Write((sbyte)_looks);
        writer.Write((sbyte)_work.Found);
    }

    /// <param name="reader">Stands at the beginning of what <see cref="Save"/> wrote.</param>
    /// <param name="looks">False for a snapshot from the time when the chip could only move.</param>
    internal void Load(BinaryReader reader, bool looks)
    {
        DmaState state = new DmaState
        {
            Source = reader.ReadInt32(),
            Destination = reader.ReadInt32(),
            Count = reader.ReadInt32(),
            Rows = reader.ReadInt32(),
            SourceStep = reader.ReadInt32(),
            DestinationStep = reader.ReadInt32(),
            Left = reader.ReadInt32(),
            Beat = reader.ReadInt32(),
            Phase = (DmaPhase)reader.ReadInt32(),
            Buffer = reader.ReadInt64(),
            Status = reader.ReadSByte(),
            Down = reader.ReadBoolean(),
            Fill = reader.ReadBoolean(),
        };
        int bus = reader.ReadSByte();
        State = state with
        {
            Wants = bus > 0,
            Owns = bus > 1,
            Turns = reader.ReadBoolean(),
            Looks = looks ? reader.ReadSByte() : 0,
            Found = looks ? reader.ReadSByte() : 0,
        };
    }

    /// <summary>The wish for an interrupt stands in the part of version 11.</summary>
    internal void LoadTells(bool tells)
    {
        State = State with { Tells = tells };
    }

    /// <summary>A snapshot from before there was such a chip.</summary>
    internal void LoadNothing()
    {
        Reset();
    }

    /// <summary>
    /// The size of the next move is the remainder modulo 3 of what is left, with 3 in place of 0, so that afterwards only whole threes are left.
    /// </summary>
    private static int SizeOf(int left)
    {
        return T3.GetTrit(left, 0) switch { 0 => 3, 1 => 1, _ => 2 };
    }

    private void Start(int direction, int other, int looks, bool tells)
    {
        if (direction == 0)
        {
            return;
        }
        bool valid = _count > 0 && _work.Rows > 0 && (direction > 0 || looks == 0);
        _down = direction < 0;
        _fill = other > 0;
        _looks = looks;
        _tells = tells;
        _waited = 0;
        _spent = 0;
        _work.Status = valid ? Busy : Refused;
        // 2026-12-25: a refused order leaves FOUND alone, it has looked at nothing.
        if (!valid)
        {
            return;
        }
        _work.Wants = true;
        _work.Left = _count;
        _work.Beat = -HalfBurst;
        _work.Phase = DmaPhase.Aim;
        _work.Turns = false;
        _work.Found = 0;
    }

    private int Duration(in Work work)
    {
        return work.Phase == DmaPhase.Aim ? 1 : 1 + _waits();
    }

    /// <summary>The end of one step of the chip. When nothing moves, only the counters go on, to see how long something will take.</summary>
    private void Finish(ref Work work, bool moves)
    {
        int size = SizeOf(work.Left);
        bool isRowOver = work.Left == size;
        int step = !_down ? size : isRowOver ? 0 : -3;
        DmaPhase first = _fill && _looks == 0 ? DmaPhase.Write : DmaPhase.Read;
        switch (work.Phase)
        {
            case DmaPhase.Aim when work.Turns:
                work.Source = T3.Wrap18((long)work.Source + _sourceStep);
                work.Destination = T3.Wrap18((long)work.Destination + _destinationStep);
                work.Left = _count;
                work.Rows--;
                work.Turns = false;
                break;
            case DmaPhase.Aim:
                if (_down)
                {
                    work.Source = T3.Wrap18((long)work.Source - size);
                    work.Destination = T3.Wrap18((long)work.Destination - size);
                }
                work.Phase = first;
                break;
            case DmaPhase.Read:
                long seen = moves || _looks != 0 ? Load(work.Source, size) : 0;
                work.Source = T3.Wrap18((long)work.Source + step);
                if (_fill)
                {
                    work.Found = Match(seen, work.Buffer, size);
                    EndMove(ref work, size, first);
                    break;
                }
                work.Buffer = seen;
                work.Phase = DmaPhase.Write;
                break;
            default:
                if (_looks != 0)
                {
                    work.Found = Match(Load(work.Destination, size), work.Buffer, size);
                }
                else if (moves)
                {
                    BusMove.Store(_memory, work.Destination, work.Buffer, size);
                }
                work.Destination = T3.Wrap18((long)work.Destination + step);
                EndMove(ref work, size, first);
                break;
        }
    }

    private static void EndMove(ref Work work, int size, DmaPhase first)
    {
        bool isRowOver = work.Left == size;
        bool isLast = isRowOver && work.Rows == 1;
        bool isDone = isLast || work.Found != 0;
        work.Left -= size;
        work.Beat = work.Beat == HalfBurst ? -HalfBurst : work.Beat + 1;
        work.Turns = isRowOver && !isLast;
        work.Phase = isRowOver ? DmaPhase.Aim : first;
        if (isDone)
        {
            work.Status = 0;
        }
        if (isDone || work.Beat == -HalfBurst)
        {
            work.Wants = false;
            work.Owns = false;
        }
    }

    private long Load(int address, int size)
    {
        return BusMove.Load(_memory, address, size);
    }

    /// <summary>The first tryte that is looked for, counted back from behind the move. 0 when it is not among them.</summary>
    private int Match(long seen, long wanted, int size)
    {
        for (int i = 0; i < size; i++)
        {
            int one = T3.Wrap9(seen);
            int other = T3.Wrap9(wanted);
            if (one == other == _looks > 0)
            {
                return size - i;
            }
            seen = (seen - one) / Lane1;
            wanted = (wanted - other) / Lane1;
        }
        return 0;
    }

    /// <summary>The registers that change while the chip works.</summary>
    private struct Work
    {
        public int Source;
        public int Destination;
        public int Rows;
        public int Left;
        public long Buffer;
        public int Status;
        public bool Wants;
        public bool Owns;
        public int Beat;
        public DmaPhase Phase;
        public bool Turns;
        public int Found;
    }
}
