using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

internal sealed class FixedTime : TimeProvider
{
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override DateTimeOffset GetUtcNow()
    {
        return new DateTimeOffset(2026, 12, 24, 13, 5, 9, TimeSpan.Zero);
    }

    public override long GetTimestamp()
    {
        return GetUtcNow().UtcTicks;
    }
}

internal sealed class TestDisk : ISectorStore
{
    private readonly short[] _content;

    public TestDisk(int sectors, int seed)
    {
        SectorCount = sectors;
        Random random = new Random(seed);
        _content = new short[sectors * 729];
        for (int i = 0; i < _content.Length; i++)
        {
            _content[i] = (short)random.Next(-T3.TryteMax, T3.TryteMax + 1);
        }
    }

    public TestDisk(ISectorStore source)
    {
        SectorCount = source.SectorCount;
        _content = new short[SectorCount * 729];
        for (int i = 0; i < SectorCount; i++)
        {
            source.ReadSector(i, _content.AsSpan(i * 729, 729));
        }
    }

    public ReadOnlySpan<short> Content => _content;

    public int SectorCount { get; }

    public void ReadSector(int sector, Span<short> destination)
    {
        _content.AsSpan(sector * 729, 729).CopyTo(destination);
    }

    public void WriteSector(int sector, ReadOnlySpan<short> source)
    {
        source.CopyTo(_content.AsSpan(sector * 729, 729));
    }
}

/// <summary>A host whose files hold numbers that change with every call.</summary>
internal sealed class TestFiles : IHostFiles
{
    private int _calls;

    public int Open(string path, int mode, bool binary)
    {
        return ++_calls % 5;
    }

    public int Close(int handle)
    {
        return ++_calls % 3 - 1;
    }

    public int Read(int handle, Span<short> destination)
    {
        return Fill(destination);
    }

    public int Write(int handle, ReadOnlySpan<short> source)
    {
        _calls += source.Length > 0 ? source[0] & 7 : 0;
        return source.Length;
    }

    public int Seek(int handle, int position)
    {
        return position;
    }

    public int Stat(string path, Span<short> entry)
    {
        return Fill(entry);
    }

    public int List(string path, int index, Span<short> entry)
    {
        return Fill(entry);
    }

    public int Delete(string path)
    {
        return HostError.NotFound;
    }

    public int MakeDirectory(string path)
    {
        return ++_calls;
    }

    public int RemoveDirectory(string path)
    {
        return ++_calls;
    }

    public int Rename(string from, string to)
    {
        return HostError.Denied;
    }

    private int Fill(Span<short> destination)
    {
        _calls++;
        for (int i = 0; i < destination.Length; i++)
        {
            destination[i] = (short)((i * 31) + (_calls * 97));
        }
        return destination.Length;
    }
}

/// <summary>
/// Runs the board and, one instruction behind, the fast engine on a second computer. After every instruction both must hold
/// the same registers and flags. What depends on the exact clock cycle is taken from the board: when an interrupt comes,
/// when the disk controller moves something, and what the ports show that count time.
/// </summary>
internal sealed class Lockstep
{
    private enum EventKind
    {
        Instruction,
        Fault,
        Interrupt,
    }

    private sealed record Event(EventKind Kind, int Address, int Vector, int[] Special);

    private readonly Queue<Event> _events = new Queue<Event>();
    private readonly CpuState _seen = new CpuState();
    private readonly FastEngine _reference;

    /// <summary>How far the disk controller of the reference has come. It moves only when the one of the board has moved.</summary>
    private DiskState? _transfer;
    private readonly FastEngine _fast;
    private readonly string _name;

    public Lockstep(string name, Action<MemorySystem> program, int cfg, int waits, CpuOptions? options = null, CircuitLevel level = CircuitLevel.Gates, int sectors = 40)
    {
        _name = name;
        BoardDisk = new TestDisk(sectors, 5);
        ReferenceDisk = new TestDisk(sectors, 5);
        options ??= new CpuOptions();
        Computer = Create(program, cfg, waits, options.LargeCache, BoardDisk, options.LargeGuard);
        Reference = Create(program, cfg, waits, options.LargeCache, ReferenceDisk, options.LargeGuard);
        _reference = new FastEngine(Reference) { ExactTiming = false };
        _fast = new FastEngine(Computer);
        Engine = new GateEngine(Computer, options, level);
    }

    /// <summary>Starts both computers in the middle of whatever this one is doing.</summary>
    public Lockstep(string name, Computer source)
    {
        _name = name;
        BoardDisk = new TestDisk(source.Disk.Store!);
        ReferenceDisk = new TestDisk(source.Disk.Store!);
        Computer = Create((MemorySystem _) => { }, source.Switches, source.WaitStates, source.LargeCache, BoardDisk, source.LargeGuard);
        Reference = Create((MemorySystem _) => { }, source.Switches, source.WaitStates, source.LargeCache, ReferenceDisk, source.LargeGuard);
        byte[] snapshot = Snapshot.Save(source);
        Snapshot.Restore(Computer, snapshot);
        Snapshot.Restore(Reference, snapshot);
        _reference = new FastEngine(Reference) { ExactTiming = false };
        _fast = new FastEngine(Computer);
        Engine = new GateEngine(Computer, new CpuOptions(LargeCache: source.LargeCache, LargeGuard: source.LargeGuard));
        StopReferenceClocks();
    }

    public Computer Computer { get; }

    public Computer Reference { get; }

    public TestDisk BoardDisk { get; }

    public TestDisk ReferenceDisk { get; }

    public GateEngine Engine { get; }

    public int Instructions { get; private set; }

    public int Interrupts { get; private set; }

    public int Faults { get; private set; }

    /// <summary>The processor sleeps with interrupts off.</summary>
    public bool IsDone { get; private set; }

    /// <summary>True when every instruction that has changed anything has also been checked, so both computers may get new input.</summary>
    public bool IsLevel => _events.Count == 0;

    public static Action<MemorySystem> Image(TestMemory source)
    {
        return (MemorySystem memory) =>
        {
            foreach (KeyValuePair<int, short> cell in source.Cells)
            {
                if (Math.Abs(cell.Key - MemorySystem.RomCentre) <= MemorySystem.RomMax)
                {
                    memory.Rom[cell.Key - MemorySystem.RomCentre + MemorySystem.RomMax] = cell.Value;
                }
                else
                {
                    memory.WriteTryte(cell.Key, cell.Value);
                }
            }
            memory.ArraysChanged();
        };
    }

    /// <summary>One clock cycle of the board.</summary>
    /// <param name="quarters">With 2 or 3 the clock stops in the middle, after its edge. Only <see cref="Rewind"/> may follow then.</param>
    public void Cycle(int quarters = 4)
    {
        if (!Engine.IsLive)
        {
            Engine.Load();
            Engine.Observe(_seen);
        }
        PipelineSnapshot now = Engine.Pipeline.Read();
        bool pageFault = now.Trap is -4 or -5;
        // The page of the next instruction of a mapped program is missing. The pipeline is empty then.
        bool fetchFault = now.Trap is -6 && !now.Completes;
        int fetchedFrom = fetchFault ? _seen.Pc : 0;
        EventKind? kind = now.Trap is not null && !pageFault && !fetchFault && now.Execute.Interrupt ? EventKind.Interrupt
            : now.Trap is < 0 and >= -6 ? EventKind.Fault
            : now.Completes ? EventKind.Instruction
            : null;
        StopReason reason = quarters == 4 ? Engine.StepCycle() : StopReason.Budget;
        for (int i = 0; i < quarters % 4; i++)
        {
            reason = Engine.StepPhase();
        }
        Assert.Equal(StopReason.Budget, reason);
        Assert.False(Engine.Simulator.HasConflict, $"{_name}: two drivers fight on a bus.");
        Engine.Observe(_seen);
        if (pageFault)
        {
            // It had left Execute in good order one cycle ago.
            Event[] older = _events.SkipLast(1).ToArray();
            _events.Clear();
            foreach (Event e in older)
            {
                _events.Enqueue(e);
            }
        }
        if (kind is not null)
        {
            _events.Enqueue(new Event(kind.Value, pageFault ? now.Memory.Address : fetchFault ? fetchedFrom : now.Execute.Address, now.Trap ?? 0, Special(_seen)));
        }
        if (now.Retires)
        {
            Event next = _events.Dequeue();
            Assert.Equal(EventKind.Instruction, next.Kind);
            StepReference(next);
            CompareRegisters(next.Address);
        }
        while (_events.TryPeek(out Event? head) && head.Kind != EventKind.Instruction)
        {
            StepReference(_events.Dequeue());
        }
        if (_transfer is not null && Engine.ReadDevices().Disk is DiskState disk && (disk.Status != DiskController.Busy || disk.Address != _transfer.Address))
        {
            // Instructions can be under way in the pipeline. They go on from the caches, and the programs keep away from what the disk is moving.
            FollowTransfer(disk);
        }
        IsDone = _seen.Halted && _seen.I <= 0 && IsLevel;
    }

    /// <summary>Cycles until the program ends. False when it takes longer than allowed.</summary>
    public bool Run(int maxCycles, Action<int>? before = null)
    {
        for (int i = 0; i < maxCycles && !IsDone; i++)
        {
            before?.Invoke(i);
            Cycle();
        }
        return IsDone;
    }

    /// <summary>Empties the pipeline, brings the state back into the computer and compares everything.</summary>
    public void HandBack()
    {
        // The engine finishes the pipeline by itself, so the checks for those instructions are made cycle by cycle here.
        Engine.Simulator.Set("STOP", 1);
        Engine.Simulator.Settle();
        for (int i = 0; Engine.Simulator.Get("STOPPED") <= 0; i++)
        {
            Assert.True(i < 1000, $"{_name}: the pipeline does not empty.");
            Cycle();
        }
        Assert.True(IsLevel);
        Assert.True(Engine.Store());
        // In the middle of a copy the two have moved different parts of it. Both finish it, and then all of the memory is compared.
        FinishBlocks(Computer.Dma);
        FinishBlocks(Reference.Dma);
        CompareAll();
    }

    /// <summary>
    /// Leaves the board where it is, which must be at the oldest unfinished instruction, and compares everything there. What the board had begun
    /// and not finished has never been told to the reference, so an instruction that is lost or done twice shows up at once or a little later.
    /// </summary>
    /// <returns>Instructions that had to count as finished, because something outside of the processor had noticed them.</returns>
    public int Rewind()
    {
        CpuState shown = new CpuState();
        long cycles = Computer.Cpu.Cycles;
        if (Engine.IsLive)
        {
            Engine.ObserveOldest(shown);
            CpuState expected = Reference.Cpu;
            Assert.True(shown.Pc == expected.Pc && shown.Instructions == expected.Instructions && shown.Halted == expected.Halted
                && shown.Registers.AsSpan().SequenceEqual(expected.Registers) && Special(shown).SequenceEqual(Special(expected)),
                $"{_name}: shown {Describe(shown)}, expected {Describe(expected)}");
        }
        Engine.Rewind();
        Assert.Equal(cycles, Computer.Cpu.Cycles);
        Computer.Cpu.CopyTo(_seen);
        int finished = 0;
        while (_events.TryPeek(out Event? head) && (head.Kind != EventKind.Instruction || Reference.Cpu.Instructions < Computer.Cpu.Instructions))
        {
            finished += head.Kind == EventKind.Instruction ? 1 : 0;
            StepReference(_events.Dequeue());
        }
        _events.Clear();
        FollowTransfer(Computer.Disk.State);
        CompareAll();
        return finished;
    }

    private static string Describe(CpuState s)
    {
        return $"PC {s.Pc} number {s.Instructions} [{string.Join(' ', s.Registers)}] [{string.Join(' ', Special(s))}] {(s.Halted ? "asleep" : "awake")}";
    }

    /// <summary>Lets the fast engine execute on the board's computer.</summary>
    public void RunFast(int instructions)
    {
        Assert.False(Engine.IsLive);
        for (int i = 0; i < instructions && !IsDone; i++)
        {
            long interrupts = _fast.Statistics.Interrupts;
            long traps = _fast.Statistics.Traps;
            int address = Computer.Cpu.Pc;
            bool slept = Computer.Cpu.Halted;
            long count = Computer.Cpu.Instructions;
            StopReason reason = _fast.Step();
            CpuState cpu = Computer.Cpu;
            cpu.CopyTo(_seen);
            // A chip borrows the bus in front of an instruction.
            FollowTransfer(Computer.Disk.State);
            if (_fast.Statistics.Interrupts != interrupts)
            {
                if (cpu.Instructions != count)
                {
                    // The interrupt came just before HLT, which then counts as executed.
                    StepReference(new Event(EventKind.Instruction, address, 0, []));
                }
                StepReference(new Event(EventKind.Interrupt, address, cpu.Cause, Special(cpu)));
            }
            else if (_fast.Statistics.Traps != traps && T3.Mask(cpu.Cause, 40) < 0)
            {
                StepReference(new Event(EventKind.Fault, address, cpu.Cause, Special(cpu)));
            }
            else if (!slept)
            {
                StepReference(new Event(EventKind.Instruction, address, 0, Special(cpu)));
            }
            CompareRegisters(address);
            IsDone = reason == StopReason.Halted && cpu.I <= 0;
        }
    }

    public void CompareAll()
    {
        CpuState board = Computer.Cpu;
        CpuState expected = Reference.Cpu;
        Assert.Equal(expected.Registers, board.Registers);
        Assert.Equal(Special(expected), Special(board));
        Assert.Equal(expected.Halted, board.Halted);
        Assert.Equal(expected.Pc, board.Pc);
        Assert.Equal(expected.Instructions, board.Instructions);
        CompareArray("RAM", Reference.Memory.Ram, Computer.Memory.Ram, -MemorySystem.RamMax);
        CompareArray("VRAM", Reference.Memory.Vram, Computer.Memory.Vram, MemorySystem.VramCentre - MemorySystem.VramMax);
        CompareArray("upper RAM", Reference.Memory.Upper, Computer.Memory.Upper, MemorySystem.UpperMin);
        CompareArray("ROM", Reference.Memory.Rom, Computer.Memory.Rom, MemorySystem.RomCentre - MemorySystem.RomMax);
        Assert.True(ReferenceDisk.Content.SequenceEqual(BoardDisk.Content), $"{_name}: the disks differ.");
        Assert.Equal(Reference.Interrupts.Enabled, Computer.Interrupts.Enabled);
        Assert.Equal(Reference.Interrupts.Levels, Computer.Interrupts.Levels);
        Assert.Equal(Reference.Timer.Reload, Computer.Timer.Reload);
        Assert.Equal(Reference.Timer.Running, Computer.Timer.Running);
        Assert.Equal((Reference.Disk.Sector, Reference.Disk.Address, Reference.Disk.Count), (Computer.Disk.Sector, Computer.Disk.Address, Computer.Disk.Count));
        foreach (int port in new[] { 28, 29, 34, 35, 36, 37, 38, 42, 43, 44, 45, 46, 47, 48, 64, 81, 82, 83, 84 })
        {
            Assert.True(Reference.ReadPort(port) == Computer.ReadPort(port), $"{_name}: port {port} differs.");
        }
    }

    private static Computer Create(Action<MemorySystem> program, int cfg, int waits, bool largeCache, ISectorStore disk, bool largeGuard)
    {
        Computer computer = new Computer(new ComputerOptions
        {
            Disk = disk,
            HostFiles = new TestFiles(),
            Time = new FixedTime(),
            WaitStates = waits,
            Switches = cfg,
            LargeCache = largeCache,
            LargeGuard = largeGuard,
            RandomSeed = 7,
        });
        program(computer.Memory);
        return computer;
    }

    private static int[] Special(CpuState state)
    {
        return [state.S, state.C, state.I, state.Epc, state.Efl, state.Ivec, state.Cfg, state.Cause, state.Scratch0, state.Scratch1, state.Mode, state.GuardNext, state.Frame, .. state.Guard, .. state.Frames];
    }

    private void StepReference(Event next)
    {
        CpuState cpu = Reference.Cpu;
        int enabled = Reference.Interrupts.Enabled;
        int address = cpu.Pc;
        Instruction instruction = default;
        int port = int.MinValue;
        if (Reference.Dma.IsBusy && Engine.ReadDevices().Mover.Status != DmaDevice.Busy)
        {
            FinishBlocks(Reference.Dma);
        }
        if (next.Kind == EventKind.Interrupt)
        {
            Interrupts++;
            int line = -10 - next.Vector;
            Assert.True(cpu.I > 0, $"{_name}: interrupt {line} accepted while they are off.");
            Assert.True((enabled & (1 << line)) != 0, $"{_name}: line {line} is not enabled.");
            InterruptTransfer.Restore(Reference.Interrupts, 1 << line, 1 << line);
        }
        else
        {
            Assert.True(next.Address == address, $"{_name}: after {Instructions} instructions the board executes {next.Address}, the fast engine {address}.");
            short[] trytes = [.. Enumerable.Range(0, 3).Select((int i) =>
                (short)(!Map.IsOn(cpu) ? Reference.Memory.ReadTryte(address + i) : Map.TryFind(cpu, T3.Wrap18((long)address + i), out int physical, out int _) ? Reference.Memory.ReadTryte(physical) : 0))];
            instruction = Instruction.Decode(trytes[0], trytes[1], trytes[2]);
            if (next.Kind == EventKind.Instruction && instruction.Op is Op.In or Op.Out)
            {
                port = instruction.Form == Form.R ? cpu.Registers[instruction.Rs + 4] : instruction.Imm;
            }
            Reference.Interrupts.Write(1, 0);
        }
        _reference.Step();
        if (instruction.Op != Op.Out || port != 10)
        {
            Reference.Interrupts.Write(1, T3.FromPlanes((uint)enabled, 0));
        }
        StopReferenceClocks();
        if (next.Kind == EventKind.Instruction)
        {
            Instructions++;
            bool reads = instruction.Op == Op.In && port is 9 or 10 or 11 or 18 or 58 or 144 or 145 or 146 or 147;
            bool timed = instruction.Op == Op.Mfs && instruction.Rs == (int)SpecialReg.Cyc;
            if (reads && port == 10)
            {
                cpu.Registers[instruction.Rd + 4] = T3.FromPlanes((uint)enabled, 0);
            }
            else if (reads || timed || (instruction.Op == Op.In && port == DmaDevice.Base && _seen.Registers[instruction.Rd + 4] == DmaDevice.Busy))
            {
                cpu.Registers[instruction.Rd + 4] = _seen.Registers[instruction.Rd + 4];
            }
        }
        Faults += next.Kind == EventKind.Fault ? 1 : 0;
        if (next.Special.Length > 0 && !Special(cpu).SequenceEqual(next.Special))
        {
            Assert.Fail($"{_name}: after {next.Kind} {instruction} at {address} (number {Instructions}) S C I EPC EFL IVEC CFG CAUSE SCR0 SCR1 MODE NEXT GUARD should be "
                + $"{string.Join(' ', Special(cpu))} and are {string.Join(' ', next.Special)}.");
        }
    }

    /// <summary>
    /// The board says that the block mover has finished, so the one of the reference finishes, too. Since 2027-01-01 the processor goes on while a copy
    /// runs, and how many instructions fit in between is a question of cycles, which the reference does not count.
    /// </summary>
    private static void FinishBlocks(DmaDevice mover)
    {
        while (mover.IsBusy)
        {
            mover.State = mover.State with { Wants = true, Owns = true };
            mover.Advance(100_000, lent: true);
        }
    }

    /// <summary>Nothing may happen by itself on the reference. Interrupts and the moves of the disk controller come from the board.</summary>
    private void StopReferenceClocks()
    {
        if (Reference.Disk.Status == DiskController.Busy)
        {
            // An order that the instruction has just given, or the one before, which must not get any further. The pause before the first burst has begun already.
            _transfer ??= Reference.Disk.State with { Verdict = DiskVerdict.None, Beat = -13 };
            Reference.Disk.State = _transfer with { Wants = false, Owns = false, Beat = -13, Round = -1 };
        }
        if (Reference.Timer.Running)
        {
            InterruptTransfer.Restore(Reference.Timer, 100_000_000, Reference.Timer.Reload, true);
        }
    }

    /// <summary>2026-12-26: the trytes go over the bus now, three at a time, while the processor does something in between. So the reference follows move by move.</summary>
    private void FollowTransfer(DiskState board)
    {
        while (_transfer is not null && (board.Status != DiskController.Busy || board.Address != _transfer.Address))
        {
            DiskController disk = Reference.Disk;
            if (_transfer.Command == 3)
            {
                // A copy on the disk goes on by sectors, without the bus: the last cycle of one.
                disk.State = _transfer with { Wants = false, Owns = false, Beat = 13, Burst = 4, Round = 1 };
                disk.Master.Advance(1, lent: false);
            }
            else
            {
                disk.State = _transfer with { Wants = true, Owns = true };
                disk.Master.Advance(1 + Reference.WaitStates, lent: true);
            }
            while (disk.Status == DiskController.Busy && disk.State.Verdict != DiskVerdict.None)
            {
                disk.Master.Advance(1, lent: true);
            }
            _transfer = disk.Status == DiskController.Busy ? disk.State : null;
            StopReferenceClocks();
        }
    }

    private void CompareRegisters(int address)
    {
        if (!Reference.Cpu.Registers.AsSpan().SequenceEqual(_seen.Registers))
        {
            Assert.Fail($"{_name}: after the instruction at {address} (number {Instructions}) SP FP Y X A B C D E should be "
                + $"{string.Join(' ', Reference.Cpu.Registers)} and are {string.Join(' ', _seen.Registers)}.");
        }
    }

    private void CompareArray(string what, ReadOnlySpan<short> expected, ReadOnlySpan<short> actual, int first)
    {
        if (expected.SequenceEqual(actual))
        {
            return;
        }
        int i = expected.CommonPrefixLength(actual);
        Assert.Fail($"{_name}: {what} differs at {first + i}: {expected[i]} on the fast engine, {actual[i]} on the board.");
    }
}
