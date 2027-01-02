using TernarySim.Server.Machine;

namespace TernarySim.Server.Protocol;

// JSON payloads of frame blocks. These are classes with setters because one object is filled again for every frame.

public sealed class StatusBlock
{
    public bool Powered { get; set; }

    public bool Running { get; set; }

    public StopInfo? Stop { get; set; }

    public double ClockHz { get; set; }

    public double ActualHz { get; set; }

    public double InstructionsPerSecond { get; set; }

    public string Engine { get; set; } = "auto";

    public string EngineNow { get; set; } = "fast";

    public double CircuitShare { get; set; }

    public int Phase { get; set; }

    public bool Halted { get; set; }

    public bool Recording { get; set; }

    public Features Features { get; set; } = new Features();

    public ClockSetting Clock { get; set; } = new ClockSetting("second", 0);

    public string DesignHash { get; set; } = "";

    public long Cycles { get; set; }

    public long Instructions { get; set; }

    public ProgramInfo? Program { get; set; }

    /// <summary>Set while a program runs on the bare machine, without TernDOS.</summary>
    public BareInfo? Bare { get; set; }

    public WhereInfo Where { get; set; } = new WhereInfo();

    public VoiceInfo[] Voices { get; set; } = [new VoiceInfo(), new VoiceInfo(), new VoiceInfo()];
}

/// <param name="Sync">How often U23 takes over the real time: second, five (minutes) or never.</param>
/// <param name="Ahead">Seconds by which a program has set it ahead of the real time.</param>
public sealed record ClockSetting(string Sync, long Ahead);

/// <param name="Path">Of its image in /api/images.</param>
/// <param name="Stack">SP at the start.</param>
/// <param name="WasOn">TernDOS waits as it was left. Otherwise the machine was switched off before.</param>
/// <param name="From">Where the program is when the computer is switched on.</param>
public sealed record BareInfo(string Name, string Path, int Base, int Size, int Start, int Stack, bool WasOn, BareStart From);

public sealed record StopInfo(string Kind, string Text);

public sealed record WhereInfo
{
    public int Address { get; init; }

    public string Text { get; init; } = "";

    public string? Symbol { get; init; }

    public int Offset { get; init; }

    public string? File { get; init; }

    public int? Line { get; init; }

    public string? Source { get; init; }

    public string Unit { get; init; } = "";

    public string UnitText { get; init; } = "";

    /// <summary>What is on the bus. Empty when nothing is.</summary>
    public string BusText { get; init; } = "";

    /// <summary>Why nothing is on the bus, if there is a reason worth telling.</summary>
    public string BusNote { get; init; } = "";

    /// <summary>fetch, decode, execute, memory or writeback: how far this instruction has come in the circuits. Empty when they do not run.</summary>
    public string Stage { get; init; } = "";
}

/// <summary>In the status: what a program asked for, and the page lets the envelope run by itself. In the devices block: what the registers hold now.</summary>
public sealed class VoiceInfo
{
    public int Frequency { get; set; }

    public int Volume { get; set; }

    public int Wave { get; set; }

    /// <summary>-1 left, 0 both, 1 right.</summary>
    public int Side { get; set; }

    /// <summary>Port 80: 16 steps of the volume, the lowest trit first, and the speed in the upper two trits.</summary>
    public int Envelope { get; set; }

    /// <summary>Another number is another note, even if everything else is the same.</summary>
    public int Note { get; set; }
}

public sealed class CpuBlock
{
    public Dictionary<string, int> Registers { get; } = new Dictionary<string, int>();

    public int Pc { get; set; }

    public int S { get; set; }

    public int C { get; set; }

    public int I { get; set; }

    /// <summary>Who runs: - the kernel, 0 a trusted program, + an ordinary one.</summary>
    public int Mode { get; set; }

    public Dictionary<string, int> Special { get; } = new Dictionary<string, int>();
}

public sealed record PipelineStage(string Name, bool Valid, int Address, string Text, string Note);

public sealed record PipelineForward(string From, string Operand, string Register);

public sealed record PipelinePrediction(int Address, bool Taken, bool? Correct);

public sealed record PipelineCycle(long Cycle, int?[] Slots, string? Event);

/// <param name="Cache">0 instructions, 1 data.</param>
/// <param name="Held">After a miss, the address that lay in the wanted place. Null when the place was empty.</param>
public sealed record CacheUse(long Cycle, int Cache, int Address, bool Hit, int? Held);

public sealed record PipelineBlock(
    bool Live,
    PipelineStage[] Stages,
    string? Stall,
    PipelineForward[] Forwards,
    PipelinePrediction? Prediction,
    PipelineCycle[] History,
    CacheUse[] CacheUses);

public sealed record Counters
{
    public static readonly int CauseCount = Enum.GetValues<TernarySim.Machine.CycleCause>().Length;

    public long Cycles { get; init; }

    public long Instructions { get; init; }

    public long Branches { get; init; }

    /// <summary>Of the conditional <see cref="Branches"/>. Unconditional jumps are not in here.</summary>
    public long BranchesTaken { get; init; }

    public long Mispredicted { get; init; }

    public long LoadUseStalls { get; init; }

    public long IcacheHits { get; init; }

    public long IcacheMisses { get; init; }

    public long DcacheHits { get; init; }

    public long DcacheMisses { get; init; }

    public long MemoryReads { get; init; }

    public long MemoryWrites { get; init; }

    public long Interrupts { get; init; }

    /// <summary>What the cycles were spent on, one number per <see cref="TernarySim.Machine.CycleCause"/> in its order. Together they are <see cref="Cycles"/>.</summary>
    public long[] Causes { get; init; } = new long[CauseCount];

    public Counters Plus(Counters other)
    {
        return new Counters
        {
            Cycles = Cycles + other.Cycles,
            Instructions = Instructions + other.Instructions,
            Branches = Branches + other.Branches,
            BranchesTaken = BranchesTaken + other.BranchesTaken,
            Mispredicted = Mispredicted + other.Mispredicted,
            LoadUseStalls = LoadUseStalls + other.LoadUseStalls,
            IcacheHits = IcacheHits + other.IcacheHits,
            IcacheMisses = IcacheMisses + other.IcacheMisses,
            DcacheHits = DcacheHits + other.DcacheHits,
            DcacheMisses = DcacheMisses + other.DcacheMisses,
            MemoryReads = MemoryReads + other.MemoryReads,
            MemoryWrites = MemoryWrites + other.MemoryWrites,
            Interrupts = Interrupts + other.Interrupts,
            Causes = Causes.Zip(other.Causes, (long a, long b) => a + b).ToArray(),
        };
    }

    /// <summary>What happened between an earlier reading and this one.</summary>
    public Counters Since(Counters earlier)
    {
        return new Counters
        {
            Cycles = Cycles - earlier.Cycles,
            Instructions = Instructions - earlier.Instructions,
            Branches = Branches - earlier.Branches,
            BranchesTaken = BranchesTaken - earlier.BranchesTaken,
            Mispredicted = Mispredicted - earlier.Mispredicted,
            LoadUseStalls = LoadUseStalls - earlier.LoadUseStalls,
            IcacheHits = IcacheHits - earlier.IcacheHits,
            IcacheMisses = IcacheMisses - earlier.IcacheMisses,
            DcacheHits = DcacheHits - earlier.DcacheHits,
            DcacheMisses = DcacheMisses - earlier.DcacheMisses,
            MemoryReads = MemoryReads - earlier.MemoryReads,
            MemoryWrites = MemoryWrites - earlier.MemoryWrites,
            Interrupts = Interrupts - earlier.Interrupts,
            Causes = Causes.Zip(earlier.Causes, (long a, long b) => a - b).ToArray(),
        };
    }
}

public sealed record MixEntry(string Name, double Share);

public sealed record StatsBlock(Counters Total, Counters Recent, MixEntry[] Mix);

/// <param name="Pid">A thread has a number of the same kind.</param>
/// <param name="Program">For a thread that a program has started: the pid of the program. Null for the program itself, which is its main thread.</param>
/// <param name="Ticks">Of this thread alone.</param>
public sealed record OsProcess(
    int Pid, int Parent, string Name, string State, string? WaitingFor, int Console, int Base, int Size, long Ticks, int? Program);

public sealed record OsLock(string Name, int? Owner, int[] Waiters, int Acquired, int Contended);

/// <param name="Owner">Number of the thread that has it, -1 when that one has ended and it stays locked, null when it is free.</param>
/// <param name="Waiters">Whoever waits longest is first.</param>
/// <param name="Opened">How many programs have it open.</param>
/// <param name="Stays">It stays locked when the program that has it ends.</param>
public sealed record OsMutex(string Name, int? Owner, int[] Waiters, int Opened, bool Stays);

public sealed record OsMemoryBlock(int Address, int Size, int? Owner);

public sealed record OsMemory(int Total, int Free, OsMemoryBlock[] Blocks);

public sealed record OsConsole(int Index, int? Foreground, bool Visible);

/// <param name="Deadlocks">Threads that will never go on: each waits for the next one, and the last for the first.</param>
/// <param name="Standstills">Programs of which all threads wait for something that only another of them could do, without such a ring.</param>
public sealed record OsBlock(
    bool Ready, long UptimeMs, OsProcess[] Processes, OsLock[] Locks, OsMemory Memory, OsConsole[] Consoles, int[][] Deadlocks, int[] Standstills, OsMutex[] Mutexes)
{
    public static readonly OsBlock NotReady = new OsBlock(false, 0, [], [], new OsMemory(0, 0, []), [], [], [], []);
}

/// <param name="Id">Asks for the details of this execution at /api/trace/{id}.</param>
public sealed record TraceEntry(long Id, int Address, string Text, int? Line, string Changes);

/// <param name="Kind">register, flag, special, memory, port, pc or guard.</param>
/// <param name="Name">For example "A", "sign", "word at 810".</param>
/// <param name="Value">Null where nobody can know it, for example what a port will answer.</param>
/// <param name="Address">Of memory and ports.</param>
/// <param name="Trits">Its width.</param>
public sealed record ValueDto(string Kind, string Name, int? Value, int? Address, int Trits);

/// <param name="Before">Null for a port: looking at it could disturb the device.</param>
public sealed record ChangeDto(string Kind, string Name, int? Before, int? After, int? Address, int Trits);

/// <summary>An instruction in plain words. The values are those before it runs.</summary>
/// <param name="Writes">All that it may write, without values.</param>
public sealed record ExplainDto(
    int Address, string Text, string? Place, int[] Trytes, string Sentence, string Flags, string Form, string? Note, ValueDto[] Reads, ValueDto[] Writes);

/// <param name="Instructions">How many instructions had run when it was done. The status has the same count for now.</param>
/// <param name="Changes">Everything that was written, also where the new value is the old one.</param>
/// <param name="Fault">Why the instruction was refused and trapped instead, or null.</param>
public sealed record ExecutedDto(long Id, long Instructions, ExplainDto Instruction, ChangeDto[] Changes, string? Fault);

public sealed record HeatEntry(int Address, int Count);

/// <param name="Last">The newest entry in detail. The others are asked for one by one, so that frames stay small.</param>
public sealed record TraceBlock(TraceEntry[] Entries, HeatEntry[] Heat, ExecutedDto? Last);
