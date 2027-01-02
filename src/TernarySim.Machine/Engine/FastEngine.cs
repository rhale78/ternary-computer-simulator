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
        _memory.ChangedByChip += _timing.Drop;
        _timing.Lend = Lend;
        _timing.PeekLoan = PeekLoan;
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
        _computer.Sleeps = SleptBefore;
        if (_computer.IsBusTaken)
        {
            FinishLoan();
        }
        _stopAfter = false;
        _stopBefore = false;
        try
        {
            return RunUntil(end);
        }
        finally
        {
            SettleLoans();
            PassTime();
            if (_deviceTime > _cpu.Cycles)
            {
                _computer.Delay((int)(_deviceTime - _cpu.Cycles));
            }
            if (ExactTiming)
            {
                _timing.TellUnderWay();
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
        _planned.Clear();
        Array.Clear(_arrived);
        _asleepFrom = 0;
        _wokenIn = 0;
        _asleepUntil = -1;
        _blockedUntil = 0;
        _lateFlushes = 0;
    }

    private StopReason RunUntil(long end)
    {
        bool watched = !Breakpoints.IsEmpty || _undo is not null || _heat is not null;
        while (true)
        {
            SettleLoans();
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
            if (_cpu.Cycles < end && !(ExactTiming && !_cpu.Halted) && _cpu.Cycles >= hold)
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
            // The devices may be ahead, when the processor went to sleep while another chip had the bus.
            bool isEarly = _cpu.Halted && _computer.InterruptPending && _request != NoRequest && _request > _cpu.Cycles;
            if (!inPipeline && !isEarly && _cpu.I > 0 && _computer.InterruptPending && !WillMissFetch())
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
                // An interrupt whose time is only a few cycles away is as good as there: the host counts on it.
                if (StopAtSleep && !isEarly)
                {
                    return StopReason.Halted;
                }
                long ahead = isEarly ? _request - _cpu.Cycles : Math.Max(0, _deviceTime - _cpu.Cycles);
                if (ahead == 0 && (_cpu.I <= 0 || untilEvent == long.MaxValue) && !_computer.IsMasterBusy)
                {
                    return StopReason.Halted;
                }
                long sleeps = Math.Min(Math.Min(ahead > 0 ? ahead : untilEvent, end - _cpu.Cycles), hold == long.MaxValue ? hold : hold - _cpu.Cycles);
                _cpu.Cycles += sleeps;
                TellAsleep(_cpu.Cycles - sleeps, _cpu.Cycles);
                _timing.Charge(CycleCause.Asleep, sleeps);
                continue;
            }
            long limit = untilEvent < end - _cpu.Cycles ? _cpu.Cycles + untilEvent : end;
            limit = Math.Min(limit, _cpu.Cycles + (TimingModel.MostUses / 2));
            if (hold != long.MaxValue)
            {
                // Close to the request each instruction is looked at by itself.
                limit = Math.Min(limit, inPipeline ? Math.Max(hold - _timing.Window, _cpu.Cycles + 1) : hold);
            }
            if (inPipeline && _timing.LentUntil > _cpu.Cycles - _timing.Window)
            {
                // And so is each of them during a loan and right after it.
                limit = Math.Min(limit, _cpu.Cycles + 1);
            }
            if (_computer.Watcher.IsCurious)
            {
                // What is told has to be kept until the devices have come that far.
                limit = Math.Min(limit, _cpu.Cycles + 2000);
            }
            _isNear = false;
            if (inPipeline && (_cpu.I > 0 || IsBlocked))
            {
                if (!MeetRequest(ref limit))
                {
                    continue;
                }
            }
            // The next event may come from what an instruction writes, so each of them has to be over first.
            if (isAlone || _computer.Watcher.MayAsk)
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
        if (_planned.Count > 0)
        {
            // The devices have had this loan already, and the timing model does not know of it yet.
            return _timing.Hold = _planned[0].Hold;
        }
        return _timing.Hold = NextHold();
    }

    /// <summary>When the chips that have not had their turn yet ask or began to.</summary>
    private long NextHold()
    {
        long until = _computer.CyclesUntilHold;
        return until == long.MaxValue ? until : _deviceTime + until;
    }

    /// <summary>Loans that the devices have had because an event in them or after them was needed. Hold is when they were asked for.</summary>
    private readonly List<(long From, long Until, long Hold)> _planned = [];

    /// <summary>
    /// Another chip has the bus from this cycle on, and the processor goes on from its caches. So the devices run ahead of it to the end of the loan, as
    /// they do for a port access. What a program sees of memory that a chip is moving at that moment is not defined, so nobody can notice it.
    /// </summary>
    /// <returns>When it has begun, the first cycle after it, and when the next chip asks.</returns>
    private (long From, long Until, long Hold) Lend(long from)
    {
        long end;
        if (_planned.Count > 0)
        {
            // It has happened already, and that counts.
            (from, end, _) = _planned[0];
            _planned.RemoveAt(0);
        }
        else
        {
            end = LendDevices(from);
        }
        return (from, end, HoldTime());
    }

    /// <param name="from">When the look ahead would lend the bus.</param>
    /// <param name="met">So many of the loans that have happened it knows by now.</param>
    private (long From, long Until, long Hold, bool IsNew) PeekLoan(long from, int met)
    {
        if (met >= _planned.Count)
        {
            return (from, from + _computer.PeekLoan(from - _deviceTime), long.MaxValue, true);
        }
        return (_planned[met].From, _planned[met].Until, met + 1 < _planned.Count ? _planned[met + 1].Hold : NextHold(), false);
    }

    /// <summary>The chips that ask have their turn, one after the other. The devices are at its end then.</summary>
    private long LendDevices(long from)
    {
        PassTime(from);
        long end = from;
        _computer.IsLent = true;
        // 2026-12-26: with three such chips one can follow the other. While the bus is lent nobody begins to ask, because pauses stand still.
        while (_computer.IsBusWanted)
        {
            end = NextLoan(end);
        }
        _computer.IsLent = false;
        return end;
    }

    /// <summary>One cycle for the change of drivers, then the first chip that asks has its burst, or several when the processor sleeps.</summary>
    /// <returns>The first cycle after it.</returns>
    private long NextLoan(long from)
    {
        PassTime(from + 1);
        _computer.GrantBus();
        return EndLoan(from + 1);
    }

    private long EndLoan(long now)
    {
        do
        {
            long burst = _computer.CyclesUntilRelease();
            // The bus watcher can ask for an interrupt after any move, and when it does nobody knows before. Whether the processor sleeps depends on it.
            int move = 1 + _computer.WaitStates;
            long step = _cpu.Halted && _computer.Watcher.MayAsk ? ((burst - 1) % move) + 1 : burst;
            now += step;
            PassTime(now);
        }
        while (_computer.IsBusTaken);
        return now;
    }

    // The processor sleeps or slept from this cycle on, a request that wakes it came in this one, and when it is awake again this was its last cycle of sleep.
    private long _asleepFrom;
    private long _wokenIn;
    private long _asleepUntil = -1;

    /// <summary>It goes on sleeping in the cycle behind the request, and sleeps for two cycles even if the request was there before HLT.</summary>
    private long LastOfSleep => Math.Max(_wokenIn, _asleepFrom) + 1;

    /// <summary>Whether the processor slept in the cycle that ended so long before the time that the devices have reached now.</summary>
    private bool SleptBefore(long left)
    {
        long cycle = _deviceTime - left - 1;
        long last = !_cpu.Halted ? _asleepUntil : _cpu.I > 0 && _computer.InterruptPending ? LastOfSleep : long.MaxValue;
        return cycle >= _asleepFrom && cycle <= last;
    }

    /// <summary>The state comes from the gates in the middle of a burst.</summary>
    private void FinishLoan()
    {
        long from = _cpu.Cycles;
        NoteUnderWay();
        _undo?.NoteEarly(_deviceTime);
        _undo?.IsEarly = true;
        _computer.IsLent = true;
        long end = EndLoan(from);
        while (_computer.IsBusWanted)
        {
            end = NextLoan(end);
        }
        _computer.IsLent = false;
        _undo?.IsEarly = false;
        if (ExactTiming)
        {
            PrepareTiming();
            _timing.NoteLoan(from, end);
        }
        else
        {
            _timing.Charge(_cpu.Halted ? CycleCause.Asleep : CycleCause.Lent, end - from);
            _cpu.Cycles = end;
        }
    }

    /// <summary>A chip has asked, and no instruction up to here has wanted the bus since: it has had it for a while.</summary>
    private void SettleLoans()
    {
        if (!ExactTiming)
        {
            return;
        }
        while (HoldTime() < _cpu.Cycles)
        {
            PrepareTiming();
            if (_timing.LoanBegins >= _cpu.Cycles)
            {
                return;
            }
            // It belongs to the step that has just been made, and is taken back with that one.
            NoteUnderWay();
            _timing.TakeLoan();
        }
    }

    /// <summary>When the next loan begins that the devices have not had yet, after the timing model has looked ahead.</summary>
    /// <param name="hold">When it is asked for.</param>
    private long NextLoanBegins(long hold)
    {
        return _timing.LoansAhead.Count > 0 ? _timing.LoansAhead[0]
            : _planned.Count > 0 ? Math.Max(Math.Max(hold, _planned[^1].Until), _timing.BusFreeAhead)
            : _cpu.Halted ? Math.Max(hold, _timing.LoanBegins)
            : Math.Max(_timing.LoanBegins, _timing.BusFreeAhead);
    }

    /// <summary>Lets the devices go on to a cycle that the timing model has looked ahead to, unless another chip gets the bus before it.</summary>
    /// <returns>False when that was so. The chip has had its turn now, and the model has to look ahead once more, because it may all take longer.</returns>
    private bool PassTimeAhead(long cycle)
    {
        long hold = NextHold();
        if (ExactTiming && cycle > _deviceTime && hold < cycle)
        {
            long from = NextLoanBegins(hold);
            if (from < cycle)
            {
                _planned.Add((from, LendDevices(from), hold));
                HoldTime();
                return false;
            }
        }
        PassTime(cycle);
        return true;
    }

    /// <summary>A processor that sleeps, or one whose cycles are not counted exactly, lets go of the bus.</summary>
    private void LendBus(long hold)
    {
        if (_planned.Count > 0)
        {
            // The devices have had it while HLT was still on its way.
            _timing.NoteLoan(_planned[0].From, _planned[0].Until);
            _planned.RemoveAt(0);
            return;
        }
        long begin = _cpu.Cycles;
        long since = begin;
        if (_cpu.Halted)
        {
            begin = Math.Max(begin, Math.Max(hold, ExactTiming ? _timing.LoanBegins : 0));
            _timing.Charge(CycleCause.Asleep, begin - _cpu.Cycles);
        }
        // What is moved now belongs to the step that follows.
        NoteUnderWay();
        _undo?.NoteEarly(_deviceTime);
        _undo?.IsEarly = true;
        long end;
        if (_cpu.Halted && ExactTiming)
        {
            // It may wake up in the middle.
            _timing.Hold = hold;
            end = Lend(begin).Until;
            _timing.NoteLoan(begin, end);
            TellAsleep(since, begin);
            _cpu.Cycles = begin;
            _undo?.IsEarly = false;
            return;
        }
        end = LendDevices(begin);
        _undo?.IsEarly = false;
        _timing.Charge(_cpu.Halted ? CycleCause.Asleep : CycleCause.Lent, end - begin);
        if (_cpu.Halted)
        {
            TellAsleep(since, end);
        }
        _cpu.Cycles = end;
    }

    /// <summary>The undo log also has to keep what the bus watcher will see of the instructions that are still in the pipeline.</summary>
    private void NoteUnderWay()
    {
        if (_undo is not null && ExactTiming && _computer.Watcher.IsCurious)
        {
            _timing.TellUnderWay();
        }
    }

    /// <summary>The bus watcher counts the cycles of sleep.</summary>
    private void TellAsleep(long from, long to)
    {
        if (_computer.Watcher.IsCurious)
        {
            long shift = _computer.Watcher.Now - _deviceTime - _computer.Ahead;
            _computer.Watcher.Tell(WatchCount.Asleep, from + shift, to + shift);
        }
    }

    private void PrepareTiming()
    {
        _timing.Prepare(_cpu.Cycles, PipelineSwitches, _computer.WaitStates, _computer.CacheFlushes - _lateFlushes, _computer.LargeCache);
        _timing.Watch(_computer.Watcher.IsCurious ? _computer.Watcher : null, _computer.Watcher.Now - _deviceTime - _computer.Ahead);
    }

    // Where the data of an instruction outside the inner loop are, for the bus watcher.
    private int _dataAddress;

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
        long hold = NextHold();
        HoldTime();
        if (hold <= _cpu.Cycles + _timing.Window)
        {
            // While the next instruction is in Decode another chip may have its turn, and ask for an interrupt at the end of it, which then takes the
            // place of the instruction. So the chip has its turn before anything else is decided. Nobody needs to wait for the bus meanwhile:
            // a multiplication in Execute is enough.
            PrepareTiming();
            Decoded waiting = DecodeNext();
            if (!IsMapped || _fetched.Missing is null)
            {
                long leaves = LeavesDecode(&waiting, waits: true);
                long begins = NextLoanBegins(hold);
                if (begins < leaves)
                {
                    NoteUnderWay();
                    _undo?.NoteEarly(_deviceTime);
                    _undo?.IsEarly = true;
                    PassTimeAhead(begins + 1);
                    _undo?.IsEarly = false;
                    return false;
                }
            }
        }
        bool isNoted = _request != NoRequest;
        long until = isNoted ? 0 : _computer.CyclesUntilNextEvent;
        long request = isNoted ? _request : until == long.MaxValue ? until : _deviceTime + until;
        PrepareTiming();
        if (request - _cpu.Cycles > _timing.Window && _lateFlushes == 0 && !_timing.NearLoan)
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
            NoteUnderWay();
            _undo?.NoteEarly(_deviceTime);
            _undo?.IsEarly = true;
            do
            {
                if (NextHold() < request)
                {
                    LeavesDecode(&next, waits: true);
                }
            }
            while (!PassTimeAhead(request));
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
            int before = _computer.PendingLines;
            _deviceTime += passed;
            if (!waits)
            {
                _wokenIn = _deviceTime; // if a request comes in this step, then at its end
            }
            _computer.Advance(passed);
            for (int news = _computer.PendingLines & ~before; news != 0; news &= news - 1)
            {
                _arrived[System.Numerics.BitOperations.TrailingZeroCount(news)] = _deviceTime;
            }
            if (!waits && _computer.InterruptPending && (_request == NoRequest || !IsBlocked))
            {
                _request = _deviceTime;
            }
        }
    }

    /// <summary>When each interrupt line went up. The devices can be ahead of the processor, and what comes later must not go first.</summary>
    private readonly long[] _arrived = new long[32];

    /// <summary>The vector that the processor gets in this cycle.</summary>
    private int VectorAt(long cycle)
    {
        int first = _computer.PendingLines & _computer.EnabledLines;
        for (int line = 0; line < _arrived.Length; line++)
        {
            if ((first & (1 << line)) != 0 && _arrived[line] <= cycle)
            {
                return -10 - line;
            }
        }
        return _computer.InterruptVector;
    }

    private void AcceptInterrupt()
    {
        NoteUnderWay();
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
        }
        bool asleep = _cpu.Halted;
        long leaves = 0;
        if (!asleep && ExactTiming)
        {
            // Until then a line that goes first may still ask.
            do
            {
                leaves = Math.Max(LeavesDecode(&next, waits: false), _request);
            }
            while (!PassTimeAhead(leaves));
        }
        long accepted = asleep ? _cpu.Cycles : leaves;
        _asleepUntil = asleep ? LastOfSleep : _asleepUntil;
        _cpu.Halted = false;
        Statistics.Interrupts++;
        int from = _cpu.Pc;
        bool wasMapped = IsMapped;
        _pipelineOfNow = configuration;
        EnterTrap(VectorAt(ExactTiming ? accepted : long.MaxValue), from);
        Breakpoints.ForgetStop();
        if (asleep && ExactTiming)
        {
            PrepareTiming();
            // Until the trap has gone through Decode and Execute.
            TellAsleep(_cpu.Cycles, _cpu.Cycles + 2);
            _cpu.Cycles = _timing.WakeUp(_cpu.Cycles);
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
                : _timing.Account(&code, code.Handler, pc, taken: true, address: _dataAddress, touchedMemory: code.Handler != Handler.Refused, isAcross: _place.Looks > 1);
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
        if (!isMapped && !forbidden && handler != Handler.Swp && IsAcross(&code))
        {
            _fetched = new MappedFetch(instruction, pc, null, null);
            if (ExecuteMapped(&code))
            {
                _pipelineOfNow = null;
                return true;
            }
        }
        bool usesPort = handler is Handler.InReg or Handler.InImm or Handler.OutReg or Handler.OutImm;
        bool isTimed = ExactTiming && (usesPort || (handler == Handler.Mfs && (SpecialReg)instruction.Rs == SpecialReg.Cyc));
        long cycle = _cpu.Cycles;
        if (isTimed)
        {
            // The device, or the cycle counter, is asked in the cycle in which the instruction gets there. OUT ends with that cycle.
            Charge(code, pc, isMapped);
            bool reads = handler is Handler.InReg or Handler.InImm;
            // A request that comes in the cycle in which its line is cleared stays, so the interrupt controller is written to before that cycle ends.
            bool clears = usesPort && !reads && InterruptController.Has(handler is Handler.OutReg ? registers[code.Rs] : instruction.Imm);
            long execute;
            long memory;
            do
            {
                _timing.LookAhead(usesPort, out execute, out memory);
            }
            while (usesPort && !PassTimeAhead(reads || clears ? memory : memory + 1));
            cycle = !usesPort ? execute : reads ? memory : memory + 1;
            _blockedUntil = usesPort && !reads ? cycle : _blockedUntil;
        }
        AccessCycle = cycle;
        int swapped = handler == Handler.Swp ? T3.Wrap18((long)registers[code.Rs] + instruction.Imm) : 0;
        _dataAddress = swapped;
        switch (handler)
        {
            case Handler.Swp when isMapped && TryPlace(swapped, 2, writes: true, out int _, out int _):
                int old = LoadPlaced(2);
                StorePlaced(registers[code.Rd], 2);
                registers[code.Rd] = old;
                break;
            case Handler.Swp when !isMapped && (!IsGuarded || TryPlace(swapped, 2, writes: true, out int _, out int _)):
                int before = _memory.ReadWord(swapped);
                _memory.WriteWord(swapped, registers[code.Rd]);
                registers[code.Rd] = before;
                break;
            case Handler.Halt:
                _cpu.Halted = true;
                _asleepFrom = long.MaxValue; // not yet: another chip may get the bus while it is on its way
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
                _computer.Watcher.ForgetGuesses();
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
                    // The second page of a word can be the culprit. (Until 2026-12-31 only with virtual addresses.)
                    TryPlace(refused.Address, refused.Size, (refused.Kind & DataAccess.Write) != 0, out int vector, out int page);
                    if (ExactTiming && !isMapped)
                    {
                        PrepareTiming();
                        _timing.NoteRefused(refused.Address, refused.Size, (HandlerTable.TraitsOf[(int)handler] & Traits.Loads) != 0 && !IsAcross(&code));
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
        if (handler == Handler.Halt && _cpu.Halted)
        {
            _asleepFrom = _cpu.Cycles;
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
        NoteUnderWay();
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
