using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine;

/// <summary>
/// Remembers the CPU, the overwritten memory and the counters for the last instructions, in a ring. What a device has done outside stays: a
/// character that was printed stays printed. Some devices go back, too: the three chips that move memory by themselves, because that is taken back and
/// they have to move it again, and the timer, the counters, the pins and the clock chip, so that the same interrupts come again at the same instruction.
/// </summary>
internal sealed class UndoLog
{
    public const int Capacity = 131072;
    private const int RegisterCount = 9;
    private const int MaxBlockTrytes = 8 * 1024 * 1024;

    private readonly Entry[] _entries = new Entry[Capacity];
    private readonly int[] _registers = new int[Capacity * RegisterCount];
    // Only the entries that this processor has: with the usual guard a third of the work and of the 85 MB.
    private int _entriesOfGuard;
    private int[] _guards = [];
    private int[] _frames = [];
    private readonly int[] _counters = new int[Capacity * EngineStatistics.NotedCount];
    private readonly LinkedList<Block> _blocks = new();
    private readonly MemorySystem _memory;
    private readonly Computer _computer;
    private readonly ClockedNote[] _clocked = new ClockedNote[Capacity];
    private readonly int[] _behind = new int[Capacity];
    private readonly EngineStatistics _statistics;
    private long _next;

    // Older steps were made before the counters were cleared.
    private long _countedFrom;
    private int _blockTrytes;
    private bool _undoing;

    // What the devices held before they were advanced early, for the step that is added next. 2026-12-26: with the time of the CPU and the counters, because
    // a chip may borrow the bus in front of an instruction, and that is taken back with it.
    private (ClockedNote Note, long DeviceTime, long Cycles)? _early;
    private readonly int[] _earlyCounters = new int[EngineStatistics.NotedCount];

    public UndoLog(Computer computer, EngineStatistics statistics)
    {
        _computer = computer;
        _memory = computer.Memory;
        _statistics = statistics;
        MeasureGuard();
        // What has been counted in another way must not turn up between two notes.
        statistics.Fold?.Invoke();
        _memory.BlockWriting += KeepBlock;
    }

    /// <summary>A device writes before the instruction that will be added next, and belongs to that one.</summary>
    public bool IsEarly { get; set; }

    /// <summary>Call before the devices are advanced for the instruction that will be added next, with the cycle up to which they are now.</summary>
    public void NoteEarly(long deviceTime)
    {
        if (_early is null)
        {
            _early = (_computer.NoteClocked(), deviceTime, _computer.Cpu.Cycles);
            _statistics.Note(_earlyCounters);
        }
    }

    /// <summary>How many steps can be taken back.</summary>
    public int Count { get; private set; }

    /// <summary>Call before an instruction or an interrupt changes anything.</summary>
    /// <param name="cpu">The state to come back to.</param>
    /// <param name="address">Address of the store that follows.</param>
    /// <param name="size">Trytes it writes, 0 to 2.</param>
    /// <param name="deviceTime">The cycle up to which the devices have been advanced.</param>
    /// <param name="second">Address of the second tryte. Only a mapped program can have it somewhere else than behind the first.</param>
    /// <param name="mapped">What a mapped program executes. For others the memory at PC tells it.</param>
    public void Add(CpuState cpu, int address, int size, long deviceTime, int second = 0, Handler? mapped = null)
    {
        int slot = (int)(_next % Capacity);
        cpu.Registers.CopyTo(_registers, slot * RegisterCount);
        Array.Copy(cpu.Guard, 0, _guards, slot * _entriesOfGuard, _entriesOfGuard);
        Array.Copy(cpu.Frames, 0, _frames, slot * _entriesOfGuard, _entriesOfGuard);
        (ClockedNote note, long time, long cycles) = _early ?? (_computer.NoteClocked(), deviceTime, cpu.Cycles);
        Span<int> counters = _counters.AsSpan(slot * EngineStatistics.NotedCount, EngineStatistics.NotedCount);
        if (_early is null)
        {
            _statistics.Note(counters);
        }
        else
        {
            _earlyCounters.CopyTo(counters);
        }
        _early = null;
        _clocked[slot] = note;
        _behind[slot] = (int)(cycles - time);
        _entries[slot] = new Entry
        {
            Pc = cpu.Pc,
            Flags = cpu.Flags,
            Epc = cpu.Epc,
            Efl = cpu.Efl,
            Ivec = cpu.Ivec,
            Cfg = cpu.Cfg,
            Cause = cpu.Cause,
            Scratch0 = cpu.Scratch0,
            Scratch1 = cpu.Scratch1,
            GuardNext = (sbyte)cpu.GuardNext,
            Frame = cpu.Frame,
            Mapped = mapped,
            Second = second,
            Halted = cpu.Halted,
            Cycles = cycles,
            Instructions = cpu.Instructions,
            Address = address,
            Size = size,
            Old0 = (short)(size > 0 ? _memory.ReadTryte(address) : 0),
            Old1 = (short)(size > 1 ? _memory.ReadTryte(second) : 0),
        };
        _next++;
        Count = Math.Min(Count + 1, Capacity);
    }

    public bool StepBack(CpuState cpu)
    {
        if (Count == 0)
        {
            return false;
        }
        _early = null;
        _undoing = true;
        try
        {
            // What happened early for a step that has never come.
            RestoreBlocks(early: true);
            _next--;
            Count--;
            RestoreBlocks(early: false);
            RestoreStore(_entries[(int)(_next % Capacity)]);
            RestoreBlocks(early: true);
        }
        finally
        {
            _undoing = false;
        }
        int slot = (int)(_next % Capacity);
        Entry entry = _entries[slot];
        TakeBackCounters(cpu, entry, slot);
        Array.Copy(_registers, slot * RegisterCount, cpu.Registers, 0, RegisterCount);
        Array.Copy(_guards, slot * _entriesOfGuard, cpu.Guard, 0, _entriesOfGuard);
        Array.Copy(_frames, slot * _entriesOfGuard, cpu.Frames, 0, _entriesOfGuard);
        cpu.Frame = entry.Frame;
        cpu.Pc = entry.Pc;
        cpu.Flags = entry.Flags;
        cpu.Epc = entry.Epc;
        cpu.Efl = entry.Efl;
        cpu.Ivec = entry.Ivec;
        cpu.Cfg = entry.Cfg;
        cpu.Cause = entry.Cause;
        cpu.Scratch0 = entry.Scratch0;
        cpu.Scratch1 = entry.Scratch1;
        cpu.GuardNext = entry.GuardNext;
        cpu.Halted = entry.Halted;
        cpu.Cycles = entry.Cycles;
        cpu.Instructions = entry.Instructions;
        _computer.GoBack(_clocked[slot], _behind[slot]);
        return true;
    }

    /// <summary>The counters have been set to zero. Further back they stay there.</summary>
    public void CountersCleared()
    {
        _countedFrom = _next;
    }

    /// <summary>The memory must already be as it was, because it tells which instruction is taken back.</summary>
    private void TakeBackCounters(CpuState cpu, in Entry entry, int slot)
    {
        if (_next < _countedFrom)
        {
            _statistics.Clear();
            return;
        }
        _statistics.GoBack(_counters.AsSpan(slot * EngineStatistics.NotedCount, EngineStatistics.NotedCount));
        _statistics.Cycles -= cpu.Cycles - entry.Cycles;
        _statistics.Instructions -= cpu.Instructions - entry.Instructions;
        if (cpu.Instructions != entry.Instructions)
        {
            Instruction instruction = Instruction.Decode(
                (short)_memory.ReadTryte(entry.Pc), (short)_memory.ReadTryte(T3.Wrap18(entry.Pc + 1L)), (short)_memory.ReadTryte(T3.Wrap18(entry.Pc + 2L)));
            _statistics.Counts[(int)(entry.Mapped ?? HandlerTable.For(instruction))]--;
        }
    }

    public void Clear()
    {
        _early = null;
        Count = 0;
        _next = 0;
        _countedFrom = 0;
        _blocks.Clear();
        _blockTrytes = 0;
        MeasureGuard();
    }

    /// <summary>The log is empty whenever the guard has become another one.</summary>
    private void MeasureGuard()
    {
        int entries = 3 * _computer.Cpu.GuardSets;
        if (entries != _entriesOfGuard)
        {
            _entriesOfGuard = entries;
            _guards = new int[Capacity * entries];
            _frames = new int[Capacity * entries];
        }
    }

    /// <summary>Stops listening to the memory system.</summary>
    public void Detach()
    {
        _memory.BlockWriting -= KeepBlock;
    }

    private void KeepBlock(int address, int length)
    {
        if (_undoing || (Count == 0 && !IsEarly))
        {
            return;
        }
        short[] old = new short[length];
        _memory.ReadBlock(address, old);
        _blocks.AddLast(new Block(IsEarly ? _next + 1 : _next, address, old, IsEarly));
        _blockTrytes += length;
        // Blocks that belong to forgotten instructions go. If transfers alone fill the budget, history gets shorter.
        while (_blocks.First is { } oldest && (oldest.Value.Step <= _next - Count || _blockTrytes > MaxBlockTrytes))
        {
            Block dropped = oldest.Value;
            _blocks.RemoveFirst();
            _blockTrytes -= dropped.Old.Length;
            if (dropped.Step > _next - Count)
            {
                Count = (int)(_next - dropped.Step);
            }
        }
    }

    private void RestoreStore(in Entry entry)
    {
        if (entry.Size > 1)
        {
            _memory.WriteTryte(entry.Second, entry.Old1);
        }
        if (entry.Size > 0)
        {
            _memory.WriteTryte(entry.Address, entry.Old0);
        }
    }

    private void RestoreBlocks(bool early)
    {
        // Newest first.
        while (_blocks.Last is { } newest && newest.Value.Step > _next && newest.Value.IsEarly == early)
        {
            _blocks.RemoveLast();
            _blockTrytes -= newest.Value.Old.Length;
            _memory.WriteBlock(newest.Value.Address, newest.Value.Old);
        }
    }

    private readonly record struct Block(long Step, int Address, short[] Old, bool IsEarly);

    private struct Entry
    {
        public int Pc;
        public int Flags;
        public int Epc;
        public int Efl;
        public int Ivec;
        public int Cfg;
        public int Cause;
        public int Scratch0;
        public int Scratch1;
        public sbyte GuardNext;
        public int Frame;
        public Handler? Mapped;
        public int Second;
        public bool Halted;
        public long Cycles;
        public long Instructions;
        public int Address;
        public int Size;
        public short Old0;
        public short Old1;
    }
}
