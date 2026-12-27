using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine;

public enum StopReason
{
    /// <summary>The cycles were used up, or Step finished.</summary>
    Budget,
    Breakpoint,
    Watchpoint,

    /// <summary>The CPU waits in HLT and no scheduled device event can wake it within the cycles given.</summary>
    Halted,
    PowerOff,

    /// <summary>The program asked for a reset. The host calls <see cref="Computer.Reset"/>.</summary>
    Reset,

    /// <summary>An illegal instruction or a division by zero, with <see cref="FastEngine.StopOnFault"/> on.</summary>
    Trap,
}

/// <summary>
/// Runs T18 instructions directly. The computer's CpuState is the truth between two calls; inside a call the
/// inner loop in FastEngine.Loop.cs keeps the busy part of it in local variables.
/// </summary>
public sealed unsafe partial class FastEngine
{
    private readonly Computer _computer;
    private readonly CpuState _cpu;
    private readonly MemorySystem _memory;
    private readonly DecodeTable _table;
    private readonly TimingModel _timing;
    private long _unfolded;
    private UndoLog? _undo;
    private long[]? _heat;

    // How far the devices are. A port access lets them get ahead of the CPU's counter, which stands at the next fetch while the access is in Memory.
    private long _deviceTime;
    private int _epoch;
    private long _lastCycle;
    private bool _stopAfter;
    private bool _stopBefore;
    private PendingAccess _pending;

    // Since when an interrupt request waits, or NoRequest. After an OUT that ended it, it is kept for the next instruction.
    private const long NoRequest = long.MaxValue;
    private long _request = NoRequest;

    // The next request, or the next event that may become one, is so close that the inner loop has to look out for it.
    private long _meets;
    private bool _isNear;

    // The last OUT, SEI or MTS is at work before this cycle. While a request waits, no instruction leaves Decode behind it.
    private long _blockedUntil;

    // What had happened when the present run began.
    private long _firstInstruction;
    private long _firstInterrupt;

    // So many of the last cache flushes happened after the next instruction had been fetched.
    private int _lateFlushes;

    public FastEngine(Computer computer)
    {
        _computer = computer;
        _cpu = computer.Cpu;
        _memory = computer.Memory;
        _table = new DecodeTable(_memory);
        _timing = new TimingModel(Statistics, _memory);
        _rights = (byte*)System.Runtime.CompilerServices.Unsafe.AsPointer(ref _rightsOfPages[0]);
    }

    internal TimingModel Timing => _timing;

    /// <summary>For tests: when the last IN, OUT or MFS CYC asked its device or the cycle counter.</summary>
    internal long AccessCycle { get; private set; }

    /// <summary>What the devices did up to this cycle came before the last instruction, which was still in Decode then.</summary>
    internal long EarlyCycle { get; private set; }

    public BreakpointSet Breakpoints { get; } = new();

    public EngineStatistics Statistics { get; } = new();

    /// <summary>
    /// On: cycles follow the pipeline, prediction and cache rules of docs/spec/05-circuits.md.
    /// Off: every instruction costs its bus transactions and nothing else, which is faster to compute.
    /// </summary>
    public bool ExactTiming { get; set; } = true;

    /// <summary>Return <see cref="StopReason.Halted"/> as soon as the CPU sleeps, instead of letting the time until the next event pass at once.</summary>
    public bool StopAtSleep { get; set; }

    /// <summary>Stop when an illegal instruction or a division by zero has trapped. EPC holds the culprit.</summary>
    public bool StopOnFault { get; set; }

    /// <summary>Keeps an undo log for <see cref="StepBack"/>. Switching it off forgets the log.</summary>
    public bool Recording
    {
        get => _undo is not null;
        set
        {
            if (value && _undo is null)
            {
                _undo = new UndoLog(_computer, Statistics);
            }
            else if (!value && _undo is not null)
            {
                _undo.Detach();
                _undo = null;
            }
        }
    }

    /// <summary>How many instructions <see cref="StepBack"/> can take back now.</summary>
    public int RecordedSteps => _undo?.Count ?? 0;

    /// <summary>Counts how often each address is executed, see <see cref="HottestAddresses"/>.</summary>
    public bool CountAddresses
    {
        get => _heat is not null;
        set => _heat = value ? _heat ?? new long[_table.Size] : null;
    }

    /// <summary>
    /// How long a halted machine may sleep: cycles until the timer or another device acts, 0 when an interrupt is waiting or a chip moves memory,
    /// long.MaxValue when only the host can wake it.
    /// </summary>
    public long CyclesUntilNextEvent => _computer.InterruptPending || _computer.IsMasterBusy ? 0 : _computer.CyclesUntilNextEvent;

    /// <summary>The branch history, index = low three trits of PC + 13.</summary>
    public ReadOnlySpan<sbyte> BranchCounters => _timing.Counters;

    /// <summary>The addresses of the trytes that the instruction or the data cache holds now.</summary>
    public IEnumerable<int> CachedAddresses(bool data)
    {
        return _timing.CachedAddresses(data, _computer.CacheFlushes);
    }

    /// <summary>What a snapshot leaves out: the caches and the branch history as they are now.</summary>
    public CacheContents SaveCaches()
    {
        if (_computer.Epoch != _epoch)
        {
            // Another state has been put into the computer. The next run begins by emptying them.
            return new CacheContents([], [], new sbyte[_timing.Counters.Length]);
        }
        return new CacheContents([.. CachedAddresses(false)], [.. CachedAddresses(true)], [.. _timing.Counters]);
    }

    /// <summary>Call after the computer has been given the state that belongs to these caches.</summary>
    public void LoadCaches(CacheContents contents)
    {
        CheckHistory();
        _timing.Load(contents, _computer.CacheFlushes, _computer.LargeCache);
    }

    /// <summary>
    /// Runs for about this many cycles; the last instruction may end a little later. Time also passes while the CPU
    /// waits in HLT, up to the next timer or disk event. Without any event to wait for, a halted machine returns at once.
    /// </summary>
    public StopReason Run(long maxCycles)
    {
        long end = _cpu.Cycles > long.MaxValue - maxCycles ? long.MaxValue : _cpu.Cycles + maxCycles;
        CheckHistory();
        ReadGuard();
        long firstCycle = _cpu.Cycles;
        long firstInstruction = _cpu.Instructions;
        _firstInstruction = firstInstruction;
        _firstInterrupt = Statistics.Interrupts;
        if (_computer.IsBusTaken)
        {
            _computer.CatchUp();
        }
        _deviceTime = _cpu.Cycles;
        _stopAfter = false;
        _stopBefore = false;
        try
        {
            return RunUntil(end);
        }
        finally
        {
            PassTime();
            if (_deviceTime > _cpu.Cycles)
            {
                _computer.Delay((int)(_deviceTime - _cpu.Cycles));
            }
            _lastCycle = _cpu.Cycles;
            Statistics.Cycles += _cpu.Cycles - firstCycle;
            Statistics.Instructions += _cpu.Instructions - firstInstruction;
        }
    }

    /// <summary>One instruction, or the acceptance of one interrupt.</summary>
    public StopReason Step()
    {
        return Run(1);
    }

    /// <summary>Takes back the last instruction or interrupt, and what it has added to the statistics. False when nothing is recorded.</summary>
    public bool StepBack()
    {
        CheckHistory();
        if (_undo is null || !_undo.StepBack(_cpu))
        {
            return false;
        }
        Breakpoints.ForgetStop();
        _lastCycle = _cpu.Cycles;
        _timing.Forget();
        ForgetRequest();
        _computer.System.StepBack();
        return true;
    }

    /// <summary>The most executed addresses with their counts, busiest first.</summary>
    public IReadOnlyList<(int Address, long Count)> HottestAddresses(int limit = 100)
    {
        if (_heat is null)
        {
            return [];
        }
        PriorityQueue<int, long> best = new();
        for (int i = 0; i < _heat.Length; i++)
        {
            if (_heat[i] == 0)
            {
                continue;
            }
            if (best.Count < limit)
            {
                best.Enqueue(i, _heat[i]);
            }
            else
            {
                best.EnqueueDequeue(i, _heat[i]);
            }
        }
        (int Address, long Count)[] result = new (int, long)[best.Count];
        for (int i = result.Length - 1; i >= 0; i--)
        {
            int index = best.Dequeue();
            result[i] = (index + MemorySystem.TrackedMin, _heat[index]);
        }
        return result;
    }

    /// <summary>Execution count of one address since counting was switched on.</summary>
    public long ExecutionCount(int address)
    {
        return _heat is not null && (uint)(address - MemorySystem.TrackedMin) < (uint)_heat.Length ? _heat[address - MemorySystem.TrackedMin] : 0;
    }

    /// <summary>Starts counting addresses from zero again. The other statistics stay.</summary>
    public void ClearAddressCounts()
    {
        if (_heat is not null)
        {
            Array.Clear(_heat);
        }
    }

    /// <summary>Clears the statistics and the address counts.</summary>
    public void ClearStatistics()
    {
        Statistics.Clear();
        _undo?.CountersCleared();
        if (_heat is not null)
        {
            Array.Clear(_heat);
        }
    }

    /// <summary>Forgets the past when someone else has reset, restored or run the machine since the last call.</summary>
    private void CheckHistory()
    {
        if (_computer.Epoch != _epoch)
        {
            _epoch = _computer.Epoch;
            _timing.Reset();
            _undo?.Clear();
            ForgetRequest();
        }
        else if (_cpu.Cycles != _lastCycle)
        {
            _undo?.Clear();
            _timing.Forget();
            ForgetRequest();
        }
    }

    private void ForgetRequest()
    {
        _request = NoRequest;
        _blockedUntil = 0;
        _lateFlushes = 0;
    }

    private StopReason RunUntil(long end)
    {
        bool watched = !Breakpoints.IsEmpty || _undo is not null || _heat is not null;
        while (true)
        {
            PassTime();
            if (_computer.System.PowerRequest != PowerRequest.None)
            {
                return _computer.System.PowerRequest == PowerRequest.Off ? StopReason.PowerOff : StopReason.Reset;
            }
            if (_stopBefore)
            {
                return StopReason.Breakpoint;
            }
            if (_stopAfter)
            {
                return StopReason.Watchpoint;
            }
            if (_timing.HasSpecial)
            {
                PrepareTiming();
            }
            bool isAlone = _timing.IsSpecial();
            long hold = HoldTime();
            if (_cpu.Cycles < end && MustLetGo(hold))
            {
                long before = _cpu.Cycles;
                LendBus(hold);
                if (_cpu.Instructions == _firstInstruction && Statistics.Interrupts == _firstInterrupt && end <= long.MaxValue - (_cpu.Cycles - before))
                {
                    // A step means an instruction, not the wait in front of it.
                    end += _cpu.Cycles - before;
                }
                continue;
            }
            bool inPipeline = ExactTiming && !_cpu.Halted;
            if (!inPipeline && _cpu.I > 0 && _computer.InterruptPending && !WillMissFetch())
            {
                if (_cpu.Cycles >= end)
                {
                    return StopReason.Budget;
                }
                AcceptInterrupt();
                continue;
            }
            if (_cpu.Cycles >= end)
            {
                return _cpu.Halted ? StopReason.Halted : StopReason.Budget;
            }
            long untilEvent = _computer.CyclesUntilNextEvent;
            if (untilEvent != long.MaxValue)
            {
                untilEvent += _deviceTime - _cpu.Cycles;
            }
            if (_cpu.Halted)
            {
                if (StopAtSleep)
                {
                    return StopReason.Halted;
                }
                if ((_cpu.I <= 0 || untilEvent == long.MaxValue) && !_computer.IsMasterBusy)
                {
                    return StopReason.Halted;
                }
                long sleeps = Math.Min(Math.Min(untilEvent, end - _cpu.Cycles), hold == long.MaxValue ? hold : hold - _cpu.Cycles);
                _cpu.Cycles += sleeps;
                _timing.Charge(CycleCause.Asleep, sleeps);
                continue;
            }
            long limit = untilEvent < end - _cpu.Cycles ? _cpu.Cycles + untilEvent : end;
            limit = Math.Min(limit, _cpu.Cycles + (TimingModel.MostUses / 2));
            if (hold != long.MaxValue)
            {
                // Close to the request each instruction is looked at by itself, see MustLetGo.
                limit = Math.Min(limit, inPipeline ? Math.Max(hold - _timing.Window, _cpu.Cycles + 1) : hold);
            }
            _isNear = false;
            if (inPipeline && (_cpu.I > 0 || IsBlocked))
            {
                if (!MeetRequest(ref limit))
                {
                    continue;
                }
            }
            if (isAlone)
            {
                limit = Math.Min(limit, _cpu.Cycles + 1);
            }
            _unfolded += limit - _cpu.Cycles;
            if (_unfolded > TimingModel.MostUses)
            {
                // Before a count in the table can overflow.
                _timing.Fold();
                _unfolded = limit - _cpu.Cycles;
            }
            PrepareTiming();
            bool special;
            if (IsMapped)
            {
                special = RunMapped(limit, watched);
            }
            else if (ExactTiming)
            {
                special = watched ? RunLoop<ExactWatched>(_isNear ? _cpu.Cycles + 1 : limit) : _isNear ? RunLoop<ExactNear>(limit)
                    // For a single instruction it does not pay to look up the situation in the table.
                    : limit <= _cpu.Cycles + 1 ? RunLoop<Exact>(limit) : _timing.BusBound ? RunLoop<ExactBusBound>(limit)
                    : _timing.Cached ? RunLoop<ExactCached>(limit) : RunLoop<Exact>(limit);
            }
            else
            {
                special = watched ? RunLoop<QuickWatched>(limit) : RunLoop<Quick>(limit);
            }
            if (special)
            {
                // A port must see the devices as they are now.
                PassTime();
                if (!ExecuteSpecial() && StopOnFault)
                {
                    return StopReason.Trap;
                }
            }
            _lateFlushes = 0;
            if (_pending.Active)
            {
                CheckAccess();
            }
        }
    }

    /// <summary>When one of the chips U12, U16 and U19 asks for the bus or began to, or long.MaxValue. The timing model has to know it too.</summary>
    private long HoldTime()
    {
        long until = _computer.CyclesUntilHold;
        long hold = until == long.MaxValue ? until : _deviceTime + until;
        _timing.Hold = hold;
        return hold;
    }

    /// <summary>The next instruction is not fetched any more before the chip that asks has had its turn.</summary>
    private bool MustLetGo(long hold)
    {
        if (hold == long.MaxValue)
        {
            return false;
        }
        if (!ExactTiming || _cpu.Halted)
        {
            return _cpu.Cycles >= hold;
        }
        PrepareTiming();
        return hold - _cpu.Cycles <= _timing.Window && !_timing.LetsIn(_cpu.Pc);
    }

    /// <summary>The pipeline runs empty, every chip that asks moves what belongs to a burst, and the CPU gets the bus back.</summary>
    private void LendBus(long hold)
    {
        long begin = _cpu.Cycles;
        // The state may come from the middle of a burst on the gates. The pipeline is empty then.
        bool goesOn = _computer.IsBusTaken;
        if (!goesOn && _cpu.Halted)
        {
            begin = Math.Max(begin, Math.Max(hold, ExactTiming ? _timing.AsleepFrom : 0));
            _timing.Charge(CycleCause.Asleep, begin - _cpu.Cycles);
        }
        else if (!goesOn && ExactTiming)
        {
            begin = _timing.Drain(_cpu.Pc);
        }
        // What is moved now belongs to the step that follows.
        _undo?.NoteEarly(_deviceTime);
        _undo?.IsEarly = true;
        PassTime(begin);
        long end = begin;
        _computer.IsLent = true;
        if (goesOn)
        {
            end += _computer.CyclesUntilRelease();
            PassTime(end);
        }
        // 2026-12-26: with three such chips one can follow the other. While the bus is lent nobody begins to ask, because pauses stand still.
        while (_computer.IsBusWanted)
        {
            PassTime(end + 1);
            end += 1 + _computer.GrantBus();
            PassTime(end);
        }
        _computer.IsLent = false;
        _undo?.IsEarly = false;
        _timing.Charge(_cpu.Halted ? CycleCause.Asleep : CycleCause.Lent, end - begin);
        _cpu.Cycles = end;
    }

    private void PrepareTiming()
    {
        _timing.Prepare(_cpu.Cycles, PipelineSwitches, _computer.WaitStates, _computer.CacheFlushes - _lateFlushes, _computer.LargeCache);
    }

    private bool IsBlocked => _blockedUntil > _cpu.Cycles + 1;

    /// <summary>
    /// An interrupt takes the place of the instruction that is in Decode when the request comes. The inner loop finishes each instruction at once, so
    /// a little before the next event it stops, goes on with an eye on the time, and stops again when the next instruction may not leave Decode
    /// before the event. Only then that is worked out exactly.
    /// </summary>
    /// <param name="limit">How far the inner loop may go now.</param>
    /// <returns>False when something has happened that must be looked at first.</returns>
    private bool MeetRequest(ref long limit)
    {
        bool pending = _computer.InterruptPending;
        if (!pending && !IsBlocked)
        {
            _request = NoRequest;
        }
        else if (pending && _request == NoRequest)
        {
            // Somebody outside has pressed a key.
            _request = _cpu.Cycles;
        }
        bool isNoted = _request != NoRequest;
        long until = isNoted ? 0 : _computer.CyclesUntilNextEvent;
        long request = isNoted ? _request : until == long.MaxValue ? until : _deviceTime + until;
        PrepareTiming();
        if (request - _cpu.Cycles > _timing.Window && _lateFlushes == 0)
        {
            limit = Math.Min(limit, request - _timing.Window);
            return true;
        }
        if (!IsMapped && request > _timing.LatestDecode(_cpu.Pc) && _lateFlushes == 0)
        {
            limit = Math.Min(limit, request);
            _meets = request;
            _isNear = true;
            return true;
        }
        limit = _cpu.Cycles + 1;
        Decoded next = DecodeNext();
        if (IsMapped && _fetched.Missing is not null)
        {
            // Nothing gets into Decode, where the interrupt could take its place.
            return true;
        }
        if (request > limit && request > LeavesDecode(&next, waits: true))
        {
            return true;
        }
        if (!isNoted)
        {
            // What a device writes now belongs to the step that follows.
            int flushes = _computer.CacheFlushes;
            _undo?.NoteEarly(_deviceTime);
            _undo?.IsEarly = true;
            PassTime(request);
            _undo?.IsEarly = false;
            EarlyCycle = request;
            _lateFlushes += _computer.CacheFlushes - flushes;
            return false;
        }
        if (pending && _cpu.I > 0)
        {
            AcceptInterrupt();
            _lateFlushes = 0;
            return false;
        }
        if (IsBlocked)
        {
            _timing.HoldNext(_blockedUntil);
        }
        if (!pending)
        {
            _request = NoRequest;
        }
        return true;
    }

    /// <summary>The last cycle of the next instruction in Decode.</summary>
    private long LeavesDecode(Decoded* next, bool waits)
    {
        return IsMapped ? _timing.LeavesDecodeMapped(_cpu.Pc, _fetched.First, _fetched.Second) : _timing.LeavesDecode(next, next->Handler, _cpu.Pc, waits);
    }

    /// <summary>For a mapped program this leaves in _fetched how it was read, or what is missing.</summary>
    private Decoded DecodeNext()
    {
        bool isMapped = IsMapped;
        _fetched = isMapped ? FetchMapped(_cpu.Pc) : default;
        Instruction instruction = isMapped ? _fetched.Instruction : _table.Read(_cpu.Pc);
        return new Decoded
        {
            Handler = HandlerTable.For(instruction),
            Rd = (byte)(instruction.Rd + 4),
            Rs = (byte)(instruction.Rs + 4),
            Length = (byte)instruction.Length,
            Value = instruction.Imm,
        };
    }

    /// <summary>Brings the devices up to the CPU's cycle counter.</summary>
    private void PassTime()
    {
        PassTime(_cpu.Cycles);
    }

    private void PassTime(long cycle)
    {
        while (cycle > _deviceTime)
        {
            // In steps, to see when a request comes.
            bool waits = _computer.InterruptPending;
            long passed = cycle - _deviceTime;
            if (!waits)
            {
                passed = Math.Min(passed, Math.Max(_computer.CyclesUntilNextEvent, 1));
            }
            _deviceTime += passed;
            _computer.Advance(passed);
            if (!waits && _computer.InterruptPending && (_request == NoRequest || !IsBlocked))
            {
                _request = _deviceTime;
            }
        }
    }

    private void AcceptInterrupt()
    {
        _undo?.Add(_cpu, 0, 0, _deviceTime);
        int configuration = PipelineSwitches;
        // An interrupt that finds HLT next counts as the one it waits for. Otherwise one that slips in between
        // EI and HLT would be handled first and then waited for again.
        Decoded next = DecodeNext();
        long ready = 0;
        if (!_cpu.Halted && ExactTiming)
        {
            ready = LeavesDecode(&next, waits: true);
            if (IsBlocked)
            {
                _timing.HoldNext(_blockedUntil);
            }
        }
        if (!_cpu.Halted && next.Handler == Handler.Halt)
        {
            ExecuteSpecial();
            if (!_cpu.Halted)
            {
                // The program may not halt. Its trap has switched interrupts off, so this one waits.
                return;
            }
            if (HoldTime() <= _cpu.Cycles)
            {
                // The block mover asked while HLT was on its way. A processor that has let go of the bus sleeps on until it has it back.
                return;
            }
        }
        bool asleep = _cpu.Halted;
        long leaves = 0;
        if (!asleep && ExactTiming)
        {
            // Until then a line that goes first may still ask.
            leaves = Math.Max(LeavesDecode(&next, waits: false), _request);
            PassTime(leaves);
        }
        _cpu.Halted = false;
        Statistics.Interrupts++;
        int from = _cpu.Pc;
        bool wasMapped = IsMapped;
        _pipelineOfNow = configuration;
        EnterTrap(_computer.InterruptVector, from);
        Breakpoints.ForgetStop();
        if (asleep && ExactTiming)
        {
            PrepareTiming();
            _cpu.Cycles = _timing.WakeUp(_cpu.Cycles, HoldTime());
            _pipelineOfNow = null;
            return;
        }
        // The trap takes the place of an instruction that has already been fetched, and ends in Execute like a fault.
        Decoded trap = new Decoded { Handler = Handler.Illegal, Length = next.Length };
        if (wasMapped)
        {
            ChargeMapped(&trap, from, taken: true, touchedMemory: false, isInterrupt: true);
        }
        else
        {
            Charge(trap, from, isInterrupt: true, leaves, ready);
        }
        _pipelineOfNow = null;
    }

    private void EnterTrap(int vector, int returnAddress)
    {
        _cpu.Epc = returnAddress;
        _cpu.Efl = _cpu.Flags;
        _cpu.Cause = vector;
        _cpu.I = -1;
        _cpu.Mode = -1;
        _cpu.Pc = T3.Wrap18(_cpu.Ivec + (9L * vector));
    }

    /// <summary>For the instructions outside the inner loop. Those among them that can change the flow always do.</summary>
    private void Charge(Decoded code, int pc, bool isMapped)
    {
        if (isMapped)
        {
            ChargeMapped(&code, pc, taken: true, touchedMemory: code.Handler != Handler.Refused || _place.Looks > 1);
        }
        else
        {
            Charge(code, pc);
        }
    }

    private void Charge(Decoded code, int pc, bool isInterrupt = false, long leaves = 0, long ready = 0)
    {
        if (ExactTiming)
        {
            PrepareTiming();
            _cpu.Cycles = isInterrupt
                ? _timing.AccountInterrupt(&code, pc, leaves, ready)
                : _timing.Account(&code, code.Handler, pc, taken: true, address: 0, touchedMemory: code.Handler != Handler.Refused);
        }
        else
        {
            QuickCosts(out int fetch, out int data);
            Traits traits = HandlerTable.TraitsOf[(int)code.Handler];
            int cycles = fetch + ((traits & (Traits.Port | Traits.Memory)) != 0 ? code.Handler == Handler.Swp ? 2 * data : data : 0);
            _cpu.Cycles += cycles;
            ChargeQuickly(isInterrupt ? 0 : 1, cycles);
        }
    }

    /// <summary>Shares out the fixed costs of <see cref="QuickCosts"/>. An accepted interrupt comes as a single instruction that does not count.</summary>
    private void ChargeQuickly(long instructions, long cycles)
    {
        if (cycles == 0)
        {
            return;
        }
        QuickCosts(out int fetch, out int _);
        T3.ToPlanes(_cpu.Cfg, out uint on, out uint _);
        long fetches = Math.Max(instructions, 1);
        long others = (on & 1) != 0 ? 0 : 4 * fetches;
        _timing.Charge(instructions == 0 ? CycleCause.Trap : CycleCause.Work, fetches);
        _timing.Charge(CycleCause.OneAtATime, others);
        _timing.Charge(CycleCause.Instructions, ((long)(fetch - 1) * fetches) - others);
        _timing.Charge(CycleCause.Data, cycles - (fetch * fetches));
    }

    private void QuickCosts(out int fetch, out int data)
    {
        T3.ToPlanes(_cpu.Cfg, out uint on, out uint _);
        bool pipe = (on & 1) != 0;
        int transaction = 1 + _computer.WaitStates;
        fetch = ((on & 8) != 0 ? 1 : transaction) + (pipe ? 0 : 4);
        data = (on & 16) != 0 ? 0 : pipe ? transaction : transaction - 1;
    }

    /// <summary>Executes the instruction at PC when the inner loop has left it to us. False when it faulted.</summary>
    private bool ExecuteSpecial()
    {
        int pc = _cpu.Pc;
        bool isMapped = IsMapped;
        Instruction instruction = isMapped ? _fetched.Instruction : _table.Read(pc);
        Handler handler = HandlerTable.For(instruction);
        Decoded code = new()
        {
            Handler = handler,
            Rd = (byte)(instruction.Rd + 4),
            Rs = (byte)(instruction.Rs + 4),
            Length = (byte)instruction.Length,
            Value = instruction.Imm,
        };
        int[] registers = _cpu.Registers;
        int next = T3.Wrap18(pc + instruction.Length);
        bool faulted = false;
        Traits traits = HandlerTable.TraitsOf[(int)handler];
        bool forbidden = IsForbidden(handler);
        if (forbidden)
        {
            handler = Handler.Illegal;
        }
        int configuration = _cpu.Cfg;
        _pipelineOfNow = PipelineSwitches;
        _place = default;
        if (!_computer.InterruptPending)
        {
            _request = NoRequest;
        }
        bool usesPort = handler is Handler.InReg or Handler.InImm or Handler.OutReg or Handler.OutImm;
        bool isTimed = ExactTiming && (usesPort || (handler == Handler.Mfs && (SpecialReg)instruction.Rs == SpecialReg.Cyc));
        long cycle = _cpu.Cycles;
        if (isTimed)
        {
            // The device, or the cycle counter, is asked in the cycle in which the instruction gets there. OUT ends with that cycle.
            Charge(code, pc, isMapped);
            _timing.LookAhead(usesPort, out long execute, out long memory);
            cycle = execute;
            if (usesPort)
            {
                bool reads = handler is Handler.InReg or Handler.InImm;
                cycle = reads ? memory : memory + 1;
                // A request that comes in the cycle in which its line is cleared stays, so the interrupt controller is written to before that cycle ends.
                int port = handler is Handler.OutReg ? registers[code.Rs] : instruction.Imm;
                PassTime(!reads && InterruptController.Has(port) ? memory : cycle);
                _blockedUntil = reads ? _blockedUntil : cycle;
            }
        }
        AccessCycle = cycle;
        int swapped = handler == Handler.Swp ? T3.Wrap18((long)registers[code.Rs] + instruction.Imm) : 0;
        switch (handler)
        {
            case Handler.Swp when isMapped && TryPlace(swapped, 2, writes: true, out int _, out int _):
                int old = LoadPlaced(2);
                StorePlaced(registers[code.Rd], 2);
                registers[code.Rd] = old;
                break;
            case Handler.Swp when !isMapped && (!IsGuarded || (_rights[PageOf(swapped)] & MayWrite) != 0):
                int before = _memory.ReadWord(swapped);
                _memory.WriteWord(swapped, registers[code.Rd]);
                registers[code.Rd] = before;
                break;
            case Handler.Halt:
                _cpu.Halted = true;
                break;
            case Handler.Int:
                Statistics.Traps++;
                EnterTrap(T3.Mask(instruction.Imm, 40), next); // a vector number has four trits
                next = _cpu.Pc;
                break;
            case Handler.Reti:
                next = _cpu.Epc;
                _cpu.Flags = _cpu.Efl;
                break;
            case Handler.Sei:
                _cpu.I = T3.GetTrit(instruction.Rs, 0);
                break;
            case Handler.Mfs:
                registers[code.Rd] = (SpecialReg)instruction.Rs == SpecialReg.Cyc ? T3.Wrap18(cycle) : ReadSpecial((SpecialReg)instruction.Rs);
                break;
            case Handler.Mts:
                WriteSpecial((SpecialReg)instruction.Rs, registers[code.Rd]);
                break;
            case Handler.InReg:
            case Handler.InImm:
                registers[code.Rd] = _computer.ReadPort(handler == Handler.InReg ? registers[code.Rs] : instruction.Imm);
                break;
            case Handler.OutReg:
            case Handler.OutImm:
                bool waited = _computer.InterruptPending;
                int flushes = _computer.CacheFlushes;
                _computer.WritePort(handler == Handler.OutReg ? registers[code.Rs] : instruction.Imm, registers[code.Rd]);
                if (!waited && _computer.InterruptPending)
                {
                    _request = cycle;
                }
                if (isTimed)
                {
                    if (_computer.CacheFlushes != flushes)
                    {
                        _timing.FlushAt(flushes, _computer.CacheFlushes, cycle);
                    }
                    PassTime(cycle);
                }
                break;
            default:
                // Illegal, forbidden, stopped by the page guard, or a DIV or MOD whose divisor is zero.
                faulted = true;
                Statistics.Traps++;
                next = pc;
                if (handler == Handler.Illegal)
                {
                    EnterTrap(instruction.IsLegal ? -3 : -1, pc);
                }
                else if ((HandlerTable.TraitsOf[(int)handler] & Traits.Memory) != 0)
                {
                    _pending.Active = false;
                    PendingAccess refused = FindAccess(&code, out int _);
                    int page = T3.Shr(refused.Address, 6);
                    int vector = _rights[PageOf(refused.Address)] == 0 ? -4 : -5;
                    if (isMapped)
                    {
                        // The second page of a word can be the culprit.
                        TryPlace(refused.Address, refused.Size, (refused.Kind & DataAccess.Write) != 0, out vector, out page);
                    }
                    EnterTrap(vector, pc);
                    _cpu.Cause += 729 * page;
                }
                else
                {
                    EnterTrap(-2, pc);
                }
                next = _cpu.Pc;
                break;
        }
        _cpu.Pc = next;
        _cpu.Instructions++;
        Statistics.Counts[(int)HandlerTable.For(instruction)]++;
        int after = _cpu.Cfg;
        _cpu.Cfg = configuration;
        if (faulted)
        {
            bool isRefused = (traits & Traits.Memory) != 0;
            code.Handler = isRefused ? Handler.Refused : handler == Handler.Illegal && !forbidden ? Handler.Illegal : Handler.DivideByZero;
            if (isRefused || forbidden)
            {
                // It waits for the registers that it needs, like one that is allowed.
                const byte none = 20;
                code.Rd = (traits & Traits.ReadsRd) != 0 ? code.Rd : none;
                code.Rs = (traits & Traits.ReadsSp) != 0 ? (byte)0 : (traits & Traits.ReadsRs) != 0 ? code.Rs : none;
            }
            else if (instruction.Form != Form.R)
            {
                code.Rd = code.Rs;
            }
        }
        // With MAP on, writing FLAGS may change what the addresses behind it mean.
        bool configures = handler == Handler.Mts
            && ((SpecialReg)instruction.Rs == SpecialReg.Cfg || ((SpecialReg)instruction.Rs == SpecialReg.Flags && T3.GetTrit(configuration, 6) > 0));
        if (configures)
        {
            // The instructions behind it are fetched again, like after a jump through a register.
            code.Handler = Handler.JmpReg;
        }
        else if (handler == Handler.Halt)
        {
            code.Handler = Handler.Illegal;
        }
        bool restarts = configures || handler == Handler.Halt;
        if (!isTimed)
        {
            Charge(code, pc, isMapped);
        }
        if (ExactTiming && code.Handler == Handler.Refused && handler is (Handler.Call or Handler.CallIf or Handler.CallReg))
        {
            int target = handler == Handler.CallReg ? registers[instruction.Rd + 4]
                : T3.Wrap18((long)pc + instruction.Length + instruction.Imm);
            _timing.RefusedCall(traits, target, pc, instruction.Length);
        }
        if (ExactTiming && !restarts && (handler is Handler.Sei or Handler.Mts))
        {
            _timing.LookAhead(false, out long execute, out long _);
            _blockedUntil = execute + 1;
        }
        if (ExactTiming && code.Handler == Handler.DivideByZero && !forbidden)
        {
            _cpu.Cycles = _timing.LengthenLast(1);
        }
        if (restarts)
        {
            bool flush = configures && (SpecialReg)instruction.Rs == SpecialReg.Cfg && T3.GetTrit(registers[instruction.Rd + 4], 8) > 0;
            if (ExactTiming)
            {
                _cpu.Cfg = after;
                _pipelineOfNow = null;
                _cpu.Cycles = _timing.FinishLast(flush, configures ? CycleCause.Flush : CycleCause.Asleep, PipelineSwitches);
            }
            else if (flush)
            {
                _timing.FlushCaches();
            }
        }
        _cpu.Cfg = after;
        int pipeline = _pipelineOfNow ?? PipelineSwitches;
        _pipelineOfNow = null;
        if (ExactTiming && handler is Handler.Reti or Handler.Int && PipelineSwitches != pipeline)
        {
            // From one instruction at a time to several, or back. Traps out of Execute leave nothing behind them and need no care.
            _cpu.Cycles = _timing.FinishLast(false, CycleCause.Trap, PipelineSwitches);
        }
        return !faulted;
    }

    private int ReadSpecial(SpecialReg index)
    {
        return index switch
        {
            SpecialReg.Flags => _cpu.Flags,
            SpecialReg.Epc => _cpu.Epc,
            SpecialReg.Efl => _cpu.Efl,
            SpecialReg.Ivec => _cpu.Ivec,
            SpecialReg.Cfg => _cpu.Cfg,
            SpecialReg.Cause => _cpu.Cause,
            SpecialReg.Scr0 => _cpu.Scratch0,
            _ => _cpu.Scratch1,
        };
    }

    private void WriteSpecial(SpecialReg index, int value)
    {
        switch (index)
        {
            case SpecialReg.Flags:
                _cpu.Flags = value;
                break;
            case SpecialReg.Epc:
                _cpu.Epc = value;
                break;
            case SpecialReg.Efl:
                _cpu.Efl = T3.Mask(value, 40); // four trits, like FLAGS
                break;
            case SpecialReg.Ivec:
                _cpu.Ivec = T3.Shl(T3.Shr(value, 6), 6);
                break;
            case SpecialReg.Cfg:
                // Seven switches are stored; trit 8 only empties the caches, which ExecuteSpecial does in time.
                _cpu.Cfg = T3.Mask(value, Computer.AllOfCfg);
                break;
            case SpecialReg.Cyc:
                // Nobody can write the counter. The frame number of page guard entries took the free place on 2026-12-26.
                _cpu.Frame = CpuState.ToFrame(value);
                break;
            case SpecialReg.Cause:
                WriteGuard(value);
                break;
            case SpecialReg.Scr0:
                _cpu.Scratch0 = value;
                break;
            case SpecialReg.Scr1:
                _cpu.Scratch1 = value;
                break;
        }
    }

    /// <summary>A memory or port access of the instruction that is about to run.</summary>
    private struct PendingAccess
    {
        public bool Active;
        public bool Port;
        public int Address;
        public int Size;
        public DataAccess Kind;

        /// <summary>The part of a store that puts a different value into memory.</summary>
        public int ChangedAddress;
        public int ChangedSize;

        /// <summary>Where the second tryte is.</summary>
        public int Second;
    }

    /// <summary>
    /// Runs before every instruction while breakpoints, recording or address counting is on. CpuState is up to date.
    /// Returns false to stop before the instruction.
    /// </summary>
    private bool Inspect(Decoded* entry)
    {
        int pc = _cpu.Pc;
        bool isMapped = IsMapped;
        if (!Breakpoints.IsEmpty)
        {
            Breakpoint? hit = Breakpoints.StandsAtStop(_computer) ? null : Breakpoints.HitCode(pc, _computer);
            if (hit is not null)
            {
                Breakpoints.LastHit = hit;
                Breakpoints.NoteStop(_computer);
                _stopBefore = true;
                return false;
            }
        }
        // Counted where the instruction really is.
        pc = isMapped ? _fetched.First : pc;
        if (_heat is not null && _table.Covers(pc))
        {
            if (_heat.Length < _table.Size)
            {
                Array.Resize(ref _heat, _table.Size);
            }
            _heat[pc - MemorySystem.TrackedMin]++;
        }
        bool watching = Breakpoints.WatchesAccess;
        if (_undo is null && !watching)
        {
            return true;
        }
        PendingAccess access = FindAccess(entry, out int newValue);
        bool stores = !access.Port && (access.Kind & DataAccess.Write) != 0;
        access.Second = access.Address + 1;
        if (isMapped && access.Active && !access.Port)
        {
            // Watch rules and the history are about memory, so they need physical addresses.
            access.Active = TryPlace(access.Address, access.Size, stores, out int _, out int _);
            stores &= access.Active;
            access.Address = _place.First;
            access.Second = _place.Second ?? _place.First + 1;
        }
        _undo?.Add(_cpu, access.Address, stores ? access.Size : 0, _deviceTime, access.Second, isMapped ? entry->Handler : null);
        if (watching && access.Active)
        {
            if (stores)
            {
                bool first = _memory.Keeps(access.Address) && _memory.ReadTryte(access.Address) != T3.Lo(newValue);
                bool second = access.Size == 2 && _memory.Keeps(access.Second) && _memory.ReadTryte(access.Second) != T3.Hi(newValue);
                access.ChangedAddress = first ? access.Address : access.Second;
                access.ChangedSize = (first ? 1 : 0) + (second ? 1 : 0);
            }
            _pending = access;
        }
        return true;
    }

    /// <summary>Compares the access that has just happened with the watch rules.</summary>
    private void CheckAccess()
    {
        _pending.Active = false;
        Breakpoint? hit = _pending.Port
            ? Breakpoints.HitPort(_pending.Address, _pending.Kind, _computer)
            : _pending.Size == 2 && _pending.Second != _pending.Address + 1 ? HitInTwoPages()
            : Breakpoints.HitData(_pending.Address, _pending.Size, _pending.Kind, _pending.ChangedAddress, _pending.ChangedSize, _computer);
        if (hit is not null)
        {
            Breakpoints.LastHit = hit;
            _stopAfter = true;
        }
    }

    private Breakpoint? HitInTwoPages()
    {
        // ChangedSize is 2 when both trytes changed, and otherwise ChangedAddress says which one.
        bool first = _pending.ChangedSize > 0 && _pending.ChangedAddress == _pending.Address;
        bool second = _pending.ChangedSize == 2 || (_pending.ChangedSize == 1 && !first);
        return Breakpoints.HitData(_pending.Address, 1, _pending.Kind, _pending.Address, first ? 1 : 0, _computer)
            ?? Breakpoints.HitData(_pending.Second, 1, _pending.Kind, _pending.Second, second ? 1 : 0, _computer);
    }

    private PendingAccess FindAccess(Decoded* entry, out int newValue)
    {
        PendingAccess access = default;
        newValue = 0;
        Traits traits = HandlerTable.TraitsOf[(int)entry->Handler];
        if ((traits & (Traits.Memory | Traits.Port)) == 0)
        {
            return access;
        }
        int[] r = _cpu.Registers;
        int rd = r[entry->Rd];
        int rs = r[entry->Rs];
        access.Active = true;
        access.Size = (traits & Traits.Word) != 0 ? 2 : 1;
        access.Kind = entry->Handler == Handler.Swp ? DataAccess.Read | DataAccess.Write : (traits & Traits.Stores) != 0 ? DataAccess.Write : DataAccess.Read;
        newValue = access.Size == 2 ? rd : T3.Lo(rd);
        long address;
        switch (entry->Handler)
        {
            case Handler.InReg:
            case Handler.InImm:
            case Handler.OutReg:
            case Handler.OutImm:
                access.Port = true;
                access.Kind = entry->Handler is Handler.InReg or Handler.InImm ? DataAccess.Read : DataAccess.Write | DataAccess.Change;
                access.Address = entry->Handler is Handler.InReg or Handler.OutReg ? rs : entry->Value;
                return access;
            case Handler.Call:
            case Handler.CallReg:
            case Handler.CallIf:
            case Handler.Ret:
                bool holds = entry->Handler == Handler.Call || Semantics.Holds((Cond)(entry->Rs - 4), _cpu.S, _cpu.C);
                if (!holds)
                {
                    return default;
                }
                address = entry->Handler == Handler.Ret ? r[0] : r[0] - 2;
                newValue = T3.Wrap18(_cpu.Pc + entry->Length);
                break;
            case Handler.Lda:
            case Handler.Sta:
            case Handler.Ldta:
            case Handler.Stta:
                address = entry->Value;
                break;
            case Handler.Ldp:
            case Handler.Stp:
            case Handler.Ldtp:
            case Handler.Sttp:
                address = rs;
                break;
            case Handler.Ldm:
            case Handler.Stm:
                address = rs - 2;
                break;
            case Handler.Ldtm:
            case Handler.Sttm:
                address = rs - 1;
                break;
            default:
                address = (long)rs + entry->Value;
                break;
        }
        access.Address = T3.Wrap18(address);
        return access;
    }
}
