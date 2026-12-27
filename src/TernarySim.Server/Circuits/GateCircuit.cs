using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware;
using TernarySim.Hardware.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Circuits;

/// <summary>
/// The mainboard running on the computer's memory. There is one engine for gates and, once somebody asks for it, one for
/// transistors; both work on the same design. Machine thread only.
/// </summary>
public sealed class GateCircuit : ICircuitEngine
{
    private const int HistoryLength = 64;
    private const int CacheUsesKept = 32;

    private readonly Computer _computer;
    private readonly CpuOptions _options;
    private readonly BreakpointSet _breakpoints;
    private readonly Queue<PipelineCycle> _history = new Queue<PipelineCycle>(HistoryLength);
    private readonly Queue<CacheUse> _cacheUses = new Queue<CacheUse>(CacheUsesKept);
    private readonly GateEngine _gates;
    private GateEngine? _transistors;
    private GateEngine _active;
    private Counters _counters = new Counters();
    private long[] _causesTaken = new long[Counters.CauseCount];
    private int[]? _dataAddress;

    /// <summary>What has been counted since the state was loaded or the last instruction was done. Taken back when nothing comes of it.</summary>
    private Counters _onTheWay = new Counters();

    /// <summary>What Execute has counted for instructions that have not finished, oldest first. A rewind forgets them, and then they come again.</summary>
    private readonly Queue<Counters> _unfinished = new Queue<Counters>();
    private MomentNets? _nets;

    /// <summary>Address of the instruction that somebody follows through the pipeline, and whether it has got further than Fetch.</summary>
    private int? _followed;
    private bool _isUnderWay;

    /// <param name="computer">The machine whose memory and devices the board uses.</param>
    /// <param name="options">Which CPU is on the board.</param>
    /// <param name="breakpoints">The rules of the fast engine, which count here too.</param>
    public GateCircuit(Computer computer, CpuOptions options, BreakpointSet breakpoints)
    {
        _computer = computer;
        _options = options;
        _breakpoints = breakpoints;
        _gates = Create(CircuitLevel.Gates);
        _active = _gates;
    }

    public ICircuitSimulator Simulator => _active.Simulator;

    /// <summary>The engine of the present level, for a copy of it.</summary>
    internal GateEngine Engine => _active;

    public CpuOptions Options => _options;

    public int CacheEntries => _active.DataCache[0].Tags.Length;

    public string CpuPath => Board.CpuPath;

    public int Phase => _active.Phase;

    public long SimulatedCycles => _gates.SimulatedCycles + (_transistors?.SimulatedCycles ?? 0);

    public bool SkipIdleCycles
    {
        set
        {
            _gates.SkipIdleCycles = value;
            if (_transistors is not null)
            {
                _transistors.SkipIdleCycles = value;
            }
        }
    }

    public bool Transistors
    {
        get => ReferenceEquals(_active, _transistors);
        set
        {
            if (value == Transistors)
            {
                return;
            }
            if (_active.IsLive)
            {
                throw new InvalidOperationException("The state must be stored before the level changes.");
            }
            _transistors ??= value ? Create(CircuitLevel.Transistors) : null;
            _active = value ? _transistors! : _gates;
        }
    }

    public void Load()
    {
        _history.Clear();
        _cacheUses.Clear();
        _onTheWay = new Counters();
        _unfinished.Clear();
        _followed = null;
        _active.Load();
    }

    public void Store()
    {
        if (!_active.Store())
        {
            throw new InvalidOperationException("The pipeline of the circuit did not become empty.");
        }
    }

    public void Rewind()
    {
        long instructions = _computer.Cpu.Instructions;
        long cycles = _computer.Cpu.Cycles;
        long interrupts = _active.Interrupts;
        _active.Rewind(takeBackTime: true);
        // Those that somebody outside of the processor has noticed count as finished.
        long finished = _computer.Cpu.Instructions - instructions;
        _counters = _counters with { Instructions = _counters.Instructions + finished };
        if (_computer.Cpu.Cycles < cycles)
        {
            _counters = _counters.Since(_onTheWay);
        }
        else
        {
            foreach (Counters forgotten in _unfinished.Skip((int)finished))
            {
                _counters = _counters.Since(forgotten);
            }
            _counters = _counters with { Interrupts = _counters.Interrupts + _active.Interrupts - interrupts };
        }
        _onTheWay = new Counters();
        _unfinished.Clear();
    }

    public StopReason StopOnLeaving => _active.StopOnLeaving;

    public StopReason StepPhase()
    {
        return _active.StepPhase();
    }

    public StopReason StepCycle()
    {
        return _active.StepCycle();
    }

    public StopReason StepInstruction()
    {
        _followed = null;
        if (!_active.IsSingle)
        {
            long instructions = _computer.Cpu.Instructions;
            Rewind();
            // The user has seen the machine stand here.
            _breakpoints.NoteStop(_computer);
            if (_computer.Cpu.Instructions != instructions)
            {
                // Something outside had noticed the instruction already, so taking the state out has ended it.
                return StopReason.Budget;
            }
        }
        return _active.StepAlone();
    }

    public void Follow()
    {
        _followed = _computer.Cpu.Pc;
        _isUnderWay = false;
    }

    public void Approach()
    {
        if (!_active.IsSingle)
        {
            Rewind();
            // The user sees the machine stand here from now on.
            _breakpoints.NoteStop(_computer);
            Load();
        }
        _onTheWay = new Counters();
        _active.Approach();
    }

    public StopReason Run(long cycles)
    {
        long end = _computer.Cpu.Cycles + cycles;
        StopReason reason = StopReason.Budget;
        while (_computer.Cpu.Cycles < end && reason == StopReason.Budget)
        {
            // One cycle at a time, except that the engine jumps over idle ones when it may.
            reason = _active.Run(1);
        }
        return reason;
    }

    public StopReason Sleep(long cycles)
    {
        return _active.Sleep(cycles);
    }

    public void Peek(CpuState state)
    {
        _active.ObserveOldest(state);
    }

    public CircuitMoment Moment()
    {
        PipelineSnapshot now = _active.Pipeline.Read();
        CpuState state = new CpuState();
        MomentStage stage = MomentStage.Fetch;
        Instruction instruction = now.Fetch.Instruction;
        if (Holds(now.Writeback))
        {
            _active.ObserveOldest(state);
            stage = MomentStage.Writeback;
            instruction = now.Writeback.Instruction;
        }
        else if (now.Execute.Valid && !Holds(now.Memory))
        {
            // An interrupt that has taken the place leaves the state as it is, so the oldest one is right then.
            _active.ObserveExecute(state);
            stage = MomentStage.Execute;
            instruction = now.Execute.Instruction;
        }
        else if (now.Memory.Valid)
        {
            _active.ObserveMemory(state);
            stage = MomentStage.Memory;
            instruction = now.Memory.Instruction;
        }
        else
        {
            _active.ObserveOldest(state);
            if (now.Writeback.Valid)
            {
                stage = MomentStage.Writeback;
                instruction = now.Writeback.Instruction;
            }
            else if (now.Decode.Valid)
            {
                stage = MomentStage.Decode;
                instruction = now.Decode.Instruction;
            }
        }
        _nets ??= new MomentNets(_active.Simulator.Design);
        ICircuitSimulator simulator = _active.Simulator;
        return new CircuitMoment(stage, instruction, state, _nets.Bus(simulator, now), now.Memory.Valid && _nets.Accesses(simulator), _nets.Data(simulator), _nets.Writes(simulator), now, _active.IsHeld);
    }

    public Counters TakeCounters()
    {
        // The engine sees every cycle, also those in which it empties the pipeline or lets the processor sleep.
        long[] causes = Enum.GetValues<CycleCause>().Select((CycleCause cause) => _gates.Causes[cause] + (_transistors?.Causes[cause] ?? 0)).ToArray();
        long[] added = causes.Zip(_causesTaken, (long now, long before) => now - before).ToArray();
        _causesTaken = causes;
        Counters result = _counters with { Causes = added, Cycles = added.Sum() };
        _counters = new Counters();
        return result;
    }

    public bool CopyCache(int which, Span<short> destination)
    {
        IReadOnlyList<CacheSram> banks = which == 0 ? _active.InstructionCache : _active.DataCache;
        int at = 0;
        foreach (CacheSram bank in banks)
        {
            ReadOnlySpan<short> tags = bank.Tags;
            ReadOnlySpan<short> data = bank.Data;
            for (int row = 0; row < tags.Length; row++)
            {
                destination[at++] = tags[row];
                destination[at++] = data[row];
            }
        }
        return true;
    }

    public void SeeOutside()
    {
        _active.SeeOutside();
    }

    public BoardDevices ReadDevices()
    {
        return _active.ReadDevices();
    }

    public PipelineBlock DescribePipeline(Func<Instruction, int, string> disassemble)
    {
        PipelineSnapshot now = _active.Pipeline.Read();
        string[] notes = Notes(now);
        if (_active.IsHeld && !now.FetchWaits && !now.FetchIsStale)
        {
            notes[0] = "held back: instruction steps let in one at a time";
        }
        PipelineStage[] stages = now.Stages.Select((StageView s, int i) => new PipelineStage(
            s.Name.ToLowerInvariant(), s.Valid, s.Address, !s.Valid ? "" : s.Interrupt ? "interrupt" : disassemble(s.Instruction, s.Address), notes[i])).ToArray();
        List<PipelineForward> forwards = new List<PipelineForward>();
        AddForward(forwards, now.ForwardA, "A", "X_SOURCE1");
        AddForward(forwards, now.ForwardB, "B", "X_SOURCE2");
        return new PipelineBlock(true, stages, Stall(now), forwards.ToArray(), Prediction(now), _history.ToArray(), _cacheUses.ToArray());
    }

    private GateEngine Create(CircuitLevel level)
    {
        GateEngine engine = new GateEngine(_computer, _options, level) { Breakpoints = _breakpoints };
        // A new engine takes the state of the computer at once. It is not its turn yet.
        engine.Store();
        engine.BeforeCycle = Record;
        return engine;
    }

    /// <summary>Notes what the cycle that ends now did.</summary>
    private void Record()
    {
        if (!_active.IsLive)
        {
            return;
        }
        PipelineSnapshot now = _active.Pipeline.Read();
        Track(now);
        if (_history.Count == HistoryLength)
        {
            _history.Dequeue();
        }
        _history.Enqueue(new PipelineCycle(
            _computer.Cpu.Cycles,
            [Slot(now.Fetch), Slot(now.Decode), Slot(now.Execute), Slot(now.Memory), Slot(now.Writeback)],
            Event(now)));
        if (now.InstructionCache != CacheActivity.Idle && !now.FetchWaits)
        {
            AddCacheUse(0, now.Fetch.Address, now.InstructionCache == CacheActivity.Hit);
        }
        if (now.DataCache != CacheActivity.Idle && !now.MemoryWaits)
        {
            ICircuitSimulator simulator = _active.Simulator;
            _dataAddress ??= simulator.Design.Find(Board.CpuPath + "/dcache").PortNets("ADDRESS").ToArray();
            AddCacheUse(1, simulator.Read(_dataAddress), now.DataCache == CacheActivity.Hit);
        }
        Counters added = Count(now);
        _counters = _counters.Plus(added);
        if (now.Retires)
        {
            _unfinished.TryDequeue(out Counters? _);
        }
        if (now.Completes)
        {
            _unfinished.Enqueue(new Counters
            {
                Branches = added.Branches,
                BranchesTaken = added.BranchesTaken,
                Mispredicted = added.Mispredicted,
                MemoryReads = added.MemoryReads,
                MemoryWrites = added.MemoryWrites,
            });
        }
        _onTheWay = now.Retires ? new Counters() : _onTheWay.Plus(added);
    }

    /// <summary>Is the instruction that somebody follows in this stage?</summary>
    private bool Holds(StageView stage)
    {
        return stage.Valid && stage.Address == _followed;
    }

    /// <summary>Lets the followed instruction go once it has left the pipeline. A loop may bring another one from the same address.</summary>
    private void Track(PipelineSnapshot now)
    {
        if (_followed is null)
        {
            return;
        }
        bool isInside = Holds(now.Decode) || Holds(now.Execute) || Holds(now.Memory) || Holds(now.Writeback);
        if (_isUnderWay && !isInside)
        {
            _followed = null;
        }
        _isUnderWay = isInside;
    }

    /// <summary>What the cycle that ends now adds to the statistics.</summary>
    private static Counters Count(PipelineSnapshot now)
    {
        Instruction executed = now.Execute.Instruction;
        bool done = now.Completes;
        bool jump = done && IsConditional(executed);
        // An instruction that faults never reaches Writeback, but it counts.
        bool faults = now.Trap is < 0 and >= -5 && !now.TakesInterrupt;
        // A miss lasts as long as its bus transaction and counts when the answer arrives.
        return new Counters
        {
            Instructions = (now.Retires ? 1 : 0) + (faults ? 1 : 0),
            Branches = jump ? 1 : 0,
            BranchesTaken = jump && now.JumpTaken ? 1 : 0,
            Mispredicted = jump && now.WrongPath ? 1 : 0,
            LoadUseStalls = now.HazardStall ? 1 : 0,
            IcacheHits = now.InstructionCache == CacheActivity.Hit ? 1 : 0,
            IcacheMisses = now.InstructionCache == CacheActivity.Miss && !now.FetchWaits ? 1 : 0,
            DcacheHits = now.DataCache == CacheActivity.Hit ? 1 : 0,
            DcacheMisses = now.DataCache == CacheActivity.Miss && !now.MemoryWaits ? 1 : 0,
            MemoryReads = done && Reads(executed) ? 1 : 0,
            MemoryWrites = done && Writes(executed) ? 1 : 0,
            Interrupts = now.TakesInterrupt ? 1 : 0,
        };
    }

    private void AddCacheUse(int cache, int address, bool hit)
    {
        if (_cacheUses.Count == CacheUsesKept)
        {
            _cacheUses.Dequeue();
        }
        _cacheUses.Enqueue(new CacheUse(_computer.Cpu.Cycles, cache, address, hit, hit ? null : Held(cache, address)));
    }

    /// <summary>What lies where the first missing tryte of an access belongs.</summary>
    private int? Held(int cache, int address)
    {
        IReadOnlyList<CacheSram> banks = cache == 0 ? _active.InstructionCache : _active.DataCache;
        int rows = banks[0].Tags.Length;
        for (int wanted = address; wanted <= address + 1; wanted++)
        {
            int bank = Balanced(wanted, 3);
            int row = Balanced((wanted - bank) / 3, rows);
            int tag = banks[bank + 1].Tags[row + rows / 2];
            // The top trit of the nine says that the entry is in use.
            int? held = tag > 3280 ? (tag - 6561) * 3 * rows + row * 3 + bank : null;
            if (held != wanted)
            {
                return held;
            }
        }
        return null;
    }

    /// <summary>The low trits of a value, as a number around 0.</summary>
    private static int Balanced(int value, int span)
    {
        int half = span / 2;
        return ((value + half) % span + span) % span - half;
    }

    private static int? Slot(StageView stage)
    {
        return stage.Valid ? stage.Address : null;
    }

    private static string? Event(PipelineSnapshot now)
    {
        return now.Trap is int trap ? $"trap {trap}"
            : now.WrongPath ? "wrong guess"
            : now.MemoryWaits ? "waits for memory"
            : now.HazardStall ? "waits for a register"
            : now.MulDivBusy ? "calculates"
            : now.FetchWaits ? "waits for code"
            : now.Halted ? "sleeps"
            : null;
    }

    private static string? Stall(PipelineSnapshot now)
    {
        return now.MemoryWaits ? "Memory waits for the bus, and every stage behind it too"
            : now.MulDivBusy ? "Execute needs one cycle per trit to multiply or divide"
            : now.HazardStall ? "Decode waits for a register that an older instruction has yet to deliver"
            : now.FetchWaits ? "Fetch waits for the bus"
            : now.Halted ? "The CPU sleeps until an interrupt"
            : now.Held ? "The CPU is held and the pipeline is empty"
            : null;
    }

    private static string[] Notes(PipelineSnapshot now)
    {
        return
        [
            now.FetchIsStale ? "reads from a path that was left" : now.FetchWaits ? "waits for memory"
                : now.InstructionCache == CacheActivity.Hit ? "cache hit" : now.InstructionCache == CacheActivity.Miss ? "cache miss" : "",
            now.HazardStall ? "waits for a register" : now.PredictsTaken ? "guesses: jumps" : "",
            now.Trap is int trap ? $"trap {trap}" : now.MulDivBusy ? "calculates" : now.WrongPath ? "wrong guess, starts over"
                : now.JumpTaken ? "jumps" : "",
            now.MemoryWaits ? "waits for the bus" : now.DataCache == CacheActivity.Hit ? "cache hit" : now.DataCache == CacheActivity.Miss ? "cache miss" : "",
            now.Retires ? "done" : "",
        ];
    }

    /// <param name="port">Where the hazard unit sees which register execute reads. It depends on the instruction.</param>
    private void AddForward(List<PipelineForward> list, ForwardSource source, string operand, string port)
    {
        if (source != ForwardSource.Register)
        {
            ICircuitSimulator simulator = _active.Simulator;
            int register = simulator.Read(simulator.Design.Find(Board.CpuPath + "/core/hazards").PortNets(port).ToArray());
            list.Add(new PipelineForward(source == ForwardSource.Memory ? "memory" : "writeback", operand, Disassembler.RegisterName(register)));
        }
    }

    private static PipelinePrediction? Prediction(PipelineSnapshot now)
    {
        if (now.Execute.Valid && now.Completes && IsConditional(now.Execute.Instruction))
        {
            return new PipelinePrediction(now.Execute.Address, now.WrongPath != now.JumpTaken, !now.WrongPath);
        }
        return now.Decode.Valid && IsConditional(now.Decode.Instruction) ? new PipelinePrediction(now.Decode.Address, now.PredictsTaken, null) : null;
    }

    internal static bool IsConditional(Instruction i)
    {
        return i.IsLegal && (i.Op is Op.Djnz or Op.Br3 || (i.Op is Op.Jmp or Op.Call && (Cond)i.Rs != Cond.AL));
    }

    private static bool Reads(Instruction i)
    {
        return i.IsLegal && InstructionSet.Get(i.Op).Shape is Shape.Load or Shape.Swap or Shape.LoadAbsolute or Shape.LoadPostInc or Shape.LoadPreDec or Shape.Return;
    }

    private static bool Writes(Instruction i)
    {
        return i.IsLegal && (i.Op == Op.Call || InstructionSet.Get(i.Op).Shape is Shape.Store or Shape.Swap or Shape.StoreAbsolute or Shape.StorePostInc or Shape.StorePreDec);
    }
}
