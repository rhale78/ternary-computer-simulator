using TernarySim.Circuits;
using TernarySim.Isa;

namespace TernarySim.Hardware;

/// <summary>Where Execute takes an operand from.</summary>
public enum ForwardSource
{
    /// <summary>From the pipeline register, as read in Decode.</summary>
    Register,
    Memory,
    Writeback,
}

public enum CacheActivity
{
    Idle,
    Hit,
    Miss,
}

public enum BusUse
{
    Idle,
    Fetch,
    Data,
    Port,
}

/// <param name="Name">Fetch, Decode, Execute, Memory or Writeback.</param>
/// <param name="Valid">False for a bubble.</param>
/// <param name="Address">Where the instruction came from.</param>
/// <param name="First">Its first tryte.</param>
/// <param name="Second">The tryte after it, part of the instruction only in forms I and L.</param>
/// <param name="Third">The tryte after that, part of the instruction only in form L.</param>
/// <param name="Interrupt">An interrupt has taken this instruction's place.</param>
public readonly record struct StageView(string Name, bool Valid, int Address, short First, short Second, short Third, bool Interrupt = false)
{
    public Instruction Instruction => Instruction.Decode(First, Second, Third);
}

/// <summary>Everything worth showing about one clock cycle of the pipeline.</summary>
public sealed record PipelineSnapshot
{
    public required StageView Fetch { get; init; }

    public required StageView Decode { get; init; }

    public required StageView Execute { get; init; }

    public required StageView Memory { get; init; }

    public required StageView Writeback { get; init; }

    public IReadOnlyList<StageView> Stages => [Fetch, Decode, Execute, Memory, Writeback];

    /// <summary>Fetch is reading and has no answer yet.</summary>
    public required bool FetchWaits { get; init; }

    /// <summary>The bus read in progress belongs to a path that has been left. Its result will be thrown away.</summary>
    public required bool FetchIsStale { get; init; }

    /// <summary>Decode waits for a register that an older instruction has yet to deliver.</summary>
    public required bool HazardStall { get; init; }

    /// <summary>The multiplier or divider is at work.</summary>
    public required bool MulDivBusy { get; init; }

    /// <summary>Memory waits for the bus, and everything behind it too.</summary>
    public required bool MemoryWaits { get; init; }

    public required ForwardSource ForwardA { get; init; }

    public required ForwardSource ForwardB { get; init; }

    /// <summary>Decode sends Fetch to the target of a jump before it has been settled.</summary>
    public required bool PredictsTaken { get; init; }

    /// <summary>History counter of the jump in Decode: -1 not taken lately, 0 unknown, 1 taken lately.</summary>
    public required int HistoryCounter { get; init; }

    /// <summary>The jump in Execute is taken.</summary>
    public required bool JumpTaken { get; init; }

    /// <summary>Execute found that the predictor, or plain fetching ahead, went the wrong way.</summary>
    public required bool WrongPath { get; init; }

    /// <summary>Execute sends Fetch elsewhere at the end of this cycle, and Decode is emptied.</summary>
    public required bool Redirects { get; init; }

    public required int RedirectTarget { get; init; }

    /// <summary>The page guard refuses the access in Memory. The trap belongs to that instruction, whatever is in Execute.</summary>
    public required bool PageFault { get; init; }

    /// <summary>The instruction that <see cref="Trap"/> is about: an interrupt, or one that went wrong.</summary>
    public StageView TrappedStage => PageFault ? Memory : Execute;

    /// <summary>An interrupt is entered at the end of this cycle.</summary>
    public bool TakesInterrupt => Trap is not null && !PageFault && Execute.Interrupt;

    /// <summary>Vector number of the trap that Execute enters at the end of this cycle.</summary>
    public required int? Trap { get; init; }

    /// <summary>The instruction in Execute takes effect at the end of this cycle. Traps are not instructions, except INT.</summary>
    public required bool Completes { get; init; }

    public required CacheActivity InstructionCache { get; init; }

    public required CacheActivity DataCache { get; init; }

    public required BusUse Bus { get; init; }

    /// <summary>An instruction leaves Writeback at the end of this cycle.</summary>
    public required bool Retires { get; init; }

    public required bool Halted { get; init; }

    /// <summary>The pipeline is empty and stands still because of STOP.</summary>
    public required bool Held { get; init; }
}

/// <summary>Reads the state of the pipeline out of a running circuit. The circuit must have settled.</summary>
public sealed class PipelineView
{
    private sealed record StageNets(int[]? Valid, int[] Address, int[] First, int[] Second, int[] Third);

    private readonly ICircuitSimulator _simulator;
    private readonly string _prefix;
    private readonly StageNets _fetch;
    private readonly StageNets _decode;
    private readonly StageNets _execute;
    private readonly StageNets _memory;
    private readonly StageNets _writeback;
    private readonly int[] _fetchReads;
    private readonly int[] _fetchReady;
    private readonly int[] _fetchStale;
    private readonly int[] _inFlight;
    private readonly int[] _hazard;
    private readonly int[] _busy;
    private readonly int[] _memoryWaits;
    private readonly int[] _forwardA;
    private readonly int[] _forwardB;
    private readonly int[] _predict;
    private readonly int[] _counter;
    private readonly int[] _taken;
    private readonly int[] _wrong;
    private readonly int[] _live;
    private readonly int[] _interrupted;
    private readonly int[] _moveExecute;
    private readonly int[] _redirect;
    private readonly int[] _target;
    private readonly int[] _trap;
    private readonly int[] _trapNumber;
    private readonly int[] _refused;
    private readonly int[] _instructionHit;
    private readonly int[] _instructionMiss;
    private readonly int[] _dataHit;
    private readonly int[] _dataMiss;
    private readonly int[] _direction;
    private readonly int[] _space;
    private readonly int[] _dataGranted;
    private readonly int[] _retire;
    private readonly int[] _halted;
    private readonly int[] _held;

    /// <param name="simulator">A simulator whose design contains the CPU.</param>
    /// <param name="cpuPath">Path of the CPU in the design; empty when the CPU is the whole design.</param>
    public PipelineView(ICircuitSimulator simulator, string cpuPath)
    {
        _simulator = simulator;
        _prefix = cpuPath.Length == 0 ? "" : cpuPath + "/";
        _fetch = Stage(Nets("core/fetch", "VALID"), Nets("core/fetch", "PC"), Nets("core/fetch", "INSTR"));
        _decode = Register("core/fetchDecode");
        _execute = Register("core/decodeExecute");
        _memory = Register("core/executeMemory");
        _writeback = Register("core/memoryWriteback");
        _fetchReads = Nets("core/fetch", "READ");
        _fetchReady = Nets("core/fetch", "READY");
        _fetchStale = Nets("core/fetch/stale", "Q");
        _inFlight = Nets("core/fetch", "IN_FLIGHT");
        _hazard = Nets("core/hazards", "STALL");
        _busy = Nets("core/execute", "BUSY");
        _memoryWaits = Nets("core/memory", "WAITS");
        _forwardA = Nets("core/hazards", "FORWARD1");
        _forwardB = Nets("core/hazards", "FORWARD2");
        _predict = Nets("core/control", "PREDICT");
        _counter = Nets("core/predictor", "COUNTER");
        _taken = Nets("core/execute", "TAKEN");
        _wrong = Nets("core/execute/branch", "WRONG");
        _live = Nets("core/execute", "LIVE");
        _interrupted = Nets("core/decodeExecute", "IRQ");
        _moveExecute = Nets("core/control", "MOVE_EXECUTE");
        _redirect = Nets("core/control", "REDIRECT");
        _target = Nets("core/execute", "TARGET");
        _trap = Nets("core/execute", "TRAP");
        _trapNumber = Nets("core/execute", "TRAP_NUMBER");
        _refused = Nets("core/guard", "REFUSED");
        _instructionHit = Nets("icache", "HIT");
        _instructionMiss = Nets("icache", "MISS");
        _dataHit = Nets("dcache", "HIT");
        _dataMiss = Nets("dcache", "MISS");
        _direction = Nets("bus", "RW");
        _space = Nets("bus", "SPACE");
        _dataGranted = Nets("bus/grant_data", "Y");
        _retire = Nets("core/writeback", "RETIRE");
        _halted = Nets("core/special", "ASLEEP");
        _held = Nets("core/control", "STOPPED");
    }

    public PipelineSnapshot Read()
    {
        bool executeValid = Is(_execute.Valid!);
        bool live = Is(_live);
        bool moves = Is(_moveExecute);
        bool decodeValid = Is(_decode.Valid!);
        bool trap = Is(_trap) && moves;
        return new PipelineSnapshot
        {
            Fetch = View("Fetch", _fetch, false),
            Decode = View("Decode", _decode, false),
            Execute = View("Execute", _execute, executeValid && Is(_interrupted)),
            Memory = View("Memory", _memory, false),
            Writeback = View("Writeback", _writeback, false),
            FetchWaits = Is(_fetchReads) && !Is(_fetchReady),
            FetchIsStale = Is(_inFlight) && Is(_fetchStale),
            HazardStall = decodeValid && Is(_hazard),
            MulDivBusy = Is(_busy),
            MemoryWaits = Is(_memoryWaits),
            ForwardA = executeValid ? Source(_forwardA) : ForwardSource.Register,
            ForwardB = executeValid ? Source(_forwardB) : ForwardSource.Register,
            PredictsTaken = Is(_predict),
            HistoryCounter = _simulator.Read(_counter),
            JumpTaken = live && Is(_taken),
            WrongPath = live && moves && Is(_wrong),
            Redirects = Is(_redirect),
            RedirectTarget = _simulator.Read(_target),
            Trap = trap ? _simulator.Read(_trapNumber) : null,
            PageFault = Is(_refused),
            Completes = live && moves,
            InstructionCache = Activity(_instructionHit, _instructionMiss),
            DataCache = Activity(_dataHit, _dataMiss),
            Bus = _simulator.Read(_direction) == 0 ? BusUse.Idle : !Is(_dataGranted) ? BusUse.Fetch : Is(_space) ? BusUse.Data : BusUse.Port,
            Retires = Is(_retire),
            Halted = Is(_halted),
            Held = Is(_held),
        };
    }

    private StageView View(string name, StageNets nets, bool interrupt)
    {
        return new StageView(
            name,
            Is(nets.Valid!),
            _simulator.Read(nets.Address),
            (short)_simulator.Read(nets.First),
            (short)_simulator.Read(nets.Second),
            (short)_simulator.Read(nets.Third),
            interrupt);
    }

    private CacheActivity Activity(int[] hit, int[] miss)
    {
        return Is(hit) ? CacheActivity.Hit : Is(miss) ? CacheActivity.Miss : CacheActivity.Idle;
    }

    private ForwardSource Source(int[] select)
    {
        return _simulator.Read(select) switch
        {
            > 0 => ForwardSource.Memory,
            < 0 => ForwardSource.Writeback,
            _ => ForwardSource.Register,
        };
    }

    private bool Is(int[] nets)
    {
        return _simulator.Read(nets) > 0;
    }

    private StageNets Register(string path)
    {
        return Stage(Nets(path, "VALID"), Nets(path, "PC"), Nets(path, "INSTR"));
    }

    private static StageNets Stage(int[] valid, int[] address, int[] instruction)
    {
        return new StageNets(valid, address, instruction[0..9], instruction[9..18], instruction[18..27]);
    }

    private int[] Nets(string path, string port)
    {
        return _simulator.Design.Find(_prefix + path).PortNets(port).ToArray();
    }
}

/// <summary>Adds up what the pipeline did, for cycles-per-instruction and cache statistics.</summary>
public sealed class PipelineCounters
{
    public long Cycles { get; private set; }

    public long Instructions { get; private set; }

    public long HazardStalls { get; private set; }

    public long MulDivStalls { get; private set; }

    public long MemoryStalls { get; private set; }

    /// <summary>Times the PC had to be corrected in Execute.</summary>
    public long Redirects { get; private set; }

    public long CorrectJumpGuesses { get; private set; }

    public long InstructionHits { get; private set; }

    public long InstructionMisses { get; private set; }

    public long DataHits { get; private set; }

    public long DataMisses { get; private set; }

    public double CyclesPerInstruction => Instructions == 0 ? 0 : (double)Cycles / Instructions;

    /// <summary>Counts one cycle. Call it once per clock with the settled state.</summary>
    public void Add(PipelineSnapshot now)
    {
        Cycles++;
        Instructions += now.Retires ? 1 : 0;
        HazardStalls += now.HazardStall ? 1 : 0;
        MulDivStalls += now.MulDivBusy ? 1 : 0;
        MemoryStalls += now.MemoryWaits ? 1 : 0;
        Redirects += now.Redirects ? 1 : 0;
        CorrectJumpGuesses += now.Completes && now.JumpTaken && !now.WrongPath ? 1 : 0;
        InstructionHits += now.InstructionCache == CacheActivity.Hit ? 1 : 0;
        DataHits += now.DataCache == CacheActivity.Hit ? 1 : 0;

        // A miss lasts as long as its bus transaction; it counts once, when the answer arrives.
        InstructionMisses += now.InstructionCache == CacheActivity.Miss && !now.FetchWaits ? 1 : 0;
        DataMisses += now.DataCache == CacheActivity.Miss && !now.MemoryWaits ? 1 : 0;
    }
}
