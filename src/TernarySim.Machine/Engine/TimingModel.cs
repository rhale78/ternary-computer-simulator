using System.Runtime.CompilerServices;

namespace TernarySim.Machine;

/// <summary>
/// Counts cycles the way the five-stage pipeline of docs/spec/05-circuits.md spends them. It does not run a
/// pipeline: for each finished instruction it works out in which cycle it left Fetch, Decode, Execute and
/// Memory, given the two instructions before it, the bus and the caches.
///
/// Names: suffix 1 is the previous instruction, 2 the one before that, 3 the one before that. "Left" times are
/// the last cycle spent in a stage. By the time an instruction is fetched, everything about number 3 is settled,
/// number 2 may still wait for the bus, and number 1 has just left Fetch.
///
/// <see cref="Account"/> has two shortcuts for situations in which most of that work cancels out. They give the
/// same cycle as the full calculation in <see cref="AccountFully"/>, and a test holds them to it.
/// </summary>
internal sealed unsafe partial class TimingModel
{
    /// <summary>Extra Execute cycles of MUL, MULH, DIV and MOD: one per trit and one to finish.</summary>
    public const int MulDivCycles = 19;

    public const int NoGuess = int.MinValue;

    /// <summary>In which stage the right address of the next instruction becomes known.</summary>
    internal enum Redirect
    {
        None,
        Decode,
        Execute,
        Memory,
    }

    private enum Ending
    {
        Writeback,

        /// <summary>It ends in a trap of its own, or is an interrupt.</summary>
        Execute,

        /// <summary>The page guard has refused its access.</summary>
        Memory,
    }

    // Counts what a copy of the model does that only looks ahead.
    private readonly EngineStatistics _nowhere = new();

    private EngineStatistics _statistics;
    private readonly MemorySystem _memory;

    private readonly CacheModel _instructions = new();
    private readonly CacheModel _data = new();
    private readonly sbyte[] _counters = new sbyte[27];
    private readonly Traits[] _traits = HandlerTable.TraitsOf;

    private bool _pipe;
    private bool _forward;
    private bool _predict;
    private bool _instructionCache;
    private bool _dataCache;
    private int _waits;
    private int _cfg = int.MinValue;
    private int _flushes;

    // In these cycles an OUT empties the instruction cache. What Fetch has read before is not lost.
    private readonly Queue<long> _emptiedAt = new();

    // Number 1 is a CALL that was refused. Where it would have gone, and whether Fetch goes there after Decode already or only after Execute.
    private int _refusedTarget = NoGuess;
    private bool _refusedInDecode;

    // The next instruction needs the full calculation because of one of these.
    private bool _isSpecial;

    private long _busFree;
    private long _leftFetch1;
    private long _leftExecute2;
    private long _leftMemory3;
    private long _extra1;
    private long _memoryDone2;
    private bool _bus1;
    private bool _bus2;

    // SWP has two transactions, one right after the other. These are the cycles of the second one, 0 for all others.
    private long _more1;
    private long _more2;
    private bool _waitsForLoad1;
    private uint _reads1;
    private uint _writes1;
    private uint _writes2;
    private uint _writes3;
    private uint _late1;

    // Number 1, and the one that is charged now, was refused although its word was in the data cache.
    private bool _refusedHit1;
    private bool _refusedHit0;
    private Redirect _redirect1;
    private int _sequential1;
    private int _guess0 = NoGuess;
    private int _guess1 = NoGuess;

    // Address of a wrong fetch that was still running when the flow changed.
    private int _survivor = NoGuess;

    // Every transaction goes over the bus and Fetch alone keeps it busy long enough for the stages behind it to be idle.
    private bool _busBound;

    // A fetch that began behind HLT keeps the bus up to this cycle, although the CPU already sleeps.
    private long _busFreeAfterHalt;

    // LookAhead is working: these fetches must be taken back.
    private readonly List<(int Address, (int, int, int) Before)> _guessed = [];
    private bool _looksAhead;

    // The previous instructions flow through without waiting for anything.
    private bool _smooth;

    // The next instruction and number 1 do not leave Decode before these cycles, because an interrupt request has something to do with it. 0 is no limit.
    private long _notBefore0;
    private long _notBefore1;

    // Number 1 is an interrupt. The instruction that it replaces would have waited for a register until this cycle.
    private long _ready1;

    // The first and the last cycle that number 1 stays in Decode only because of that. None when the last one is 0.
    private long _heldFrom;
    private long _heldTo;

    // No instruction has been counted since the pipeline was empty.
    private bool _isFresh = true;

    // Number 1 went into an empty pipeline, so number 2 is nobody.
    private bool _isFirst;

    // The last stage that number 1 passes.
    private Ending _ends1;

    // Pipeline, forwarding and instruction cache are on, so AccountHit is worth trying.
    private bool _cached;

    public TimingModel(EngineStatistics statistics, MemorySystem memory)
    {
        _statistics = statistics;
        _memory = memory;
        _causes = statistics.RawCauses;
        statistics.Fold = Fold;
    }

    /// <summary>For tests: switches the shortcuts off.</summary>
    public bool AlwaysFully { get; set; }

    /// <summary>
    /// From this cycle on another chip asks for the bus, or long.MaxValue. It gets it as soon as no transaction is under way, and before a transaction of
    /// the processor that would begin in the same cycle. Nothing else waits for it.
    /// </summary>
    public long Hold { get; set; } = long.MaxValue;

    /// <summary>Lends the bus from a cycle on: the other chips have their turn. Returns when it has begun, the first cycle after it, and when the next one asks.</summary>
    public Func<long, (long From, long Until, long Hold)>? Lend { get; set; }

    /// <summary>The same for a look ahead: nothing happens. IsNew is false for a loan that the devices have had already.</summary>
    public Func<long, int, (long From, long Until, long Hold, bool IsNew)>? PeekLoan { get; set; }

    // So many of the loans that the devices have had already has this look ahead met.
    private int _metLoans;

    /// <summary>When the bus was free at the end of the last look ahead.</summary>
    public long BusFreeAhead { get; private set; }

    /// <summary>The loans that the last look ahead has met, by their first cycle.</summary>
    public List<long> LoansAhead { get; } = [];

    // The last loan: its first cycle and the first one after it.
    private long _lentFrom;
    private long _lentUntil;

    // The one before it.
    private (long From, long Until) _lentBefore;

    /// <summary>A loan is near or has just been, so each instruction needs the full calculation.</summary>
    public bool NearLoan => _lentUntil > Now - Window || (Hold != long.MaxValue && Hold <= Now + Window);

    /// <summary>The bus comes back in this cycle, or has come back already.</summary>
    public long LentUntil => _lentUntil;

    /// <summary>A chip that asks gets the bus in this cycle, if no transaction begins before that has not been fetched for yet.</summary>
    public long LoanBegins
    {
        get
        {
            if (Hold == long.MaxValue)
            {
                return Hold;
            }
            long free = _busFree;
            if (_pipe && _bus2)
            {
                long begin = Math.Max(_leftExecute2 + 1, _busFree);
                free = begin < Hold ? begin + _waits + _more2 + 1 : free;
            }
            return Math.Max(Hold, free);
        }
    }

    /// <summary>Somebody asks for the bus and nobody in the processor goes first.</summary>
    public void TakeLoan()
    {
        long from = Math.Max(Hold, _busFree);
        long until;
        if (_looksAhead)
        {
            (from, until, Hold, bool isNew) = PeekLoan!(from, _metLoans);
            if (isNew)
            {
                LoansAhead.Add(from);
            }
            else
            {
                _metLoans++;
            }
        }
        else
        {
            (from, until, Hold) = Lend!(from);
        }
        NoteLoan(from, until);
    }

    /// <summary>The bus is lent in these cycles.</summary>
    public void NoteLoan(long from, long until)
    {
        _lentBefore = (_lentFrom, _lentUntil);
        _lentFrom = from;
        _lentUntil = until;
        _busFree = Math.Max(_busFree, until);
        _smooth = false;
    }

    /// <summary>For processors that do one thing after the other: the cycles that a transaction has to wait.</summary>
    private long WaitForLoan(long begin)
    {
        while (Math.Max(begin, _lentUntil) >= Hold)
        {
            TakeLoan();
        }
        long waits = Math.Max(0, _lentUntil - begin);
        _busFree = begin + waits + _waits + 1;
        _lentHere += waits;
        return waits;
    }

    // Cycles of the present instruction that WaitForLoan has added.
    private long _lentHere;

    /// <summary>The first cycle that no finished instruction has used for its fetch.</summary>
    public long Now { get; private set; }

    /// <summary>The history counters, index = low three trits of PC + 13.</summary>
    public sbyte[] Counters => _counters;

    public bool Predicts => _predict;

    /// <summary>The trytes in the instruction or in the data cache, for an engine that goes on with the same caches.</summary>
    /// <param name="flushes">The computer's present count. If it has moved on, the caches are to be emptied before their next use.</param>
    public IEnumerable<int> CachedAddresses(bool data, int flushes)
    {
        return flushes == _flushes && (data || _emptiedAt.Count == 0) ? (data ? _data : _instructions).Addresses() : [];
    }

    /// <summary>Goes on with the caches and the branch history of another engine.</summary>
    /// <param name="contents">Taken from a cache of the same size.</param>
    /// <param name="flushes">The computer's present count.</param>
    /// <param name="large">Which size that is.</param>
    public void Load(CacheContents contents, int flushes, bool large)
    {
        _instructions.IsLarge = large;
        _data.IsLarge = large;
        _flushes = flushes;
        _emptiedAt.Clear();
        _instructions.Load(contents.Instructions);
        _data.Load(contents.Data);
        contents.Branches.CopyTo(_counters, 0);
    }

    /// <summary>With these settings nearly all time goes into bus transactions, so <see cref="TryHandOver"/> is worth trying.</summary>
    public bool BusBound => _busBound;

    /// <summary>Picks up changed settings and a cycle counter that someone else has moved.</summary>
    public void Prepare(long now, int cfg, int waits, int flushes, bool large)
    {
        if (large != _instructions.IsLarge)
        {
            FlushCaches();
            _instructions.IsLarge = large;
            _data.IsLarge = large;
        }
        if (flushes != _flushes)
        {
            _flushes = flushes;
            FlushCaches();
        }
        if (cfg != _cfg || waits != _waits)
        {
            Fold();
            Core.T3.ToPlanes(cfg, out uint on, out uint _);
            _pipe = (on & 1) != 0;
            _forward = (on & 2) != 0;
            _predict = (on & 4) != 0;
            _instructionCache = (on & 8) != 0;
            _dataCache = (on & 16) != 0;
            _cfg = cfg;
            _waits = waits;
            Restart(now);
        }
        else if (now != Now)
        {
            Restart(now);
        }
    }

    /// <summary>The pipeline is empty and nothing uses the bus.</summary>
    public void Restart(long now)
    {
        EmptyNow();
        Now = now;
        _isFresh = true;
        // The last transaction may have ended long before the pipeline was empty, and another chip gets the bus from then on. A program that wakes up
        // during a loan does not have it yet.
        _busFree = Math.Max(Math.Min(_busFree, now), _lentUntil);
        _leftFetch1 = now - 1;
        _leftExecute2 = now - 1;
        _leftMemory3 = now - 1;
        _memoryDone2 = now - 1;
        _extra1 = 0;
        _bus1 = false;
        _bus2 = false;
        _more1 = 0;
        _more2 = 0;
        _waitsForLoad1 = false;
        _reads1 = 0;
        _writes1 = 0;
        _writes2 = 0;
        _writes3 = 0;
        _late1 = 0;
        _refusedHit1 = false;
        _refusedHit0 = false;
        _redirect1 = Redirect.None;
        _trap1 = false;
        _extra2 = 0;
        _busWait3 = now - 1;
        _dataWait3 = now - 1;
        _smooth = false;
        _notBefore0 = 0;
        _notBefore1 = 0;
        _ready1 = 0;
        _heldTo = 0;
        ChooseShortcuts();
        EmptyWatched();
    }

    /// <summary>
    /// An OUT, SEI or MTS is at work, and an interrupt request waits. It could be the one that ends the request or lets it in, so
    /// the next instruction stays in Decode until an OUT has left Memory or one of the others Execute.
    /// </summary>
    /// <param name="until">The first cycle in which it may leave.</param>
    public void HoldNext(long until)
    {
        _notBefore0 = _pipe ? until : 0;
    }

    /// <summary>
    /// An instruction that is begun this many cycles before something happens has left Decode by then. In the worst case it waits for the multiplications
    /// of both instructions before it, for their data, for two wrong fetches and for its own.
    /// </summary>
    public int Window => (2 * MulDivCycles) + 10 + (8 * (1 + _waits));

    /// <summary>
    /// The next instruction has certainly left Decode after this cycle. The same estimate as <see cref="Window"/>, but with what is known about
    /// the two instructions before it. Much cheaper than <see cref="LeavesDecode"/>, and mostly good enough.
    /// </summary>
    public long LatestDecode(int pc)
    {
        if (NearLoan)
        {
            // Another chip can keep it waiting for a whole burst.
            return long.MaxValue;
        }
        // A transfer may have to let the fetch behind it go first.
        int transfers = (_bus1 ? 2 : 0) + (_bus2 ? 2 : 0) + (_redirect1 != Redirect.None ? 2 : 0) + (_instructionCache && _instructions.Holds(pc, 3) ? 0 : 1);
        long busy = Math.Max(Math.Max(Now, _leftExecute2), Math.Max(_busFree, _memoryDone2));
        return Math.Max(busy, _notBefore1) + _extra1 + 5 + (_redirect1 != Redirect.None ? 3 : 0) + (_forward ? 0 : 3) + (transfers * (1 + _waits)) + _more1 + _more2;
    }

    /// <summary>
    /// The last cycle that the next instruction spends in Decode, where an interrupt could still take its place. This runs it, and the fetches behind
    /// it, on a copy of the model, so that nothing changes here.
    /// </summary>
    /// <param name="waits">False for the interrupt itself, which needs no registers.</param>
    public long LeavesDecode(Decoded* code, Handler handler, int pc, bool waits)
    {
        Traits traits = _traits[(int)handler];
        uint reads = waits ? ReadsOf(code, traits) : 0;
        Kept? kept = Keep();
        LoansAhead.Clear();
        TimingModel copy = (TimingModel)MemberwiseClone();
        copy._statistics = _nowhere;
        copy._causes = copy._statistics.RawCauses;
        copy._looksAhead = true;
        copy._watcher = null;
        Decoded nothing = new Decoded { Handler = Handler.Nop, Length = code->Length };
        copy.Account(&nothing, Handler.Nop, pc, taken: false, address: 0, touchedMemory: false);
        copy._waitsForLoad1 = (reads & _late1) != 0;
        copy._reads1 = reads;
        long decode = copy.Now - 4;
        if (_pipe)
        {
            copy._redirect1 = Redirect.Memory;
            Older older = copy.Behind();
            copy.FollowWrongPath(ref older);
            decode = older.LeftDecode1;
        }
        BusFreeAhead = copy._busFree;
        ForgetGuesses(kept);
        return decode;
    }

    // 2026-12-31: LetsIn, Drain and TryFetch stood here. They emptied the pipeline before the bus was lent; now the program goes on, see TakeLoan.

    /// <summary>The previous instruction stays in Execute for longer than its kind normally does.</summary>
    public long LengthenLast(int cycles)
    {
        if (_pipe)
        {
            _extra1 += cycles;
        }
        else
        {
            Now += cycles;
            _causes[(int)CycleCause.MulDiv] += cycles;
        }
        return Now;
    }

    /// <summary>
    /// The previous instruction has written CFG or put the CPU to sleep. Follows the pipeline to the moment when fetching begins again, so
    /// that the caches are emptied, and the settings changed, after everything that happened before.
    /// </summary>
    /// <param name="flush">The caches are emptied.</param>
    /// <param name="cause">To what the lost cycles go.</param>
    /// <param name="next">CFG from now on. The settings already hold when the next fetch begins.</param>
    public long FinishLast(bool flush, CycleCause cause, int next)
    {
        Core.T3.ToPlanes(next, out uint on, out uint _);
        bool nextPipe = (on & 1) != 0;
        bool nextInstructionCache = (on & 8) != 0;
        long now = Now;
        _survivor = NoGuess;
        _busFreeAfterHalt = 0;
        if (_pipe)
        {
            Older older = Behind();
            now = FollowWrongPath(ref older);
            if (cause == CycleCause.Asleep)
            {
                _busFreeAfterHalt = now;
                now = older.LeftExecute1 + 1;
            }
            long got2 = _bus2 ? older.LeftMemory2 - _waits - _more2 : long.MaxValue;
            // HLT has been counted as something that ends in Execute.
            TellLast(older.LeftMemory2, older.LeftExecute1, older.LeftExecute1 + 1, _retires1 || cause == CycleCause.Asleep);
            EmptyWatched();
            Explain(_leftFetch1, now, older.LeftDecode1, older.LeftExecute1, got2, long.MaxValue, now, now, cause);
            if (!nextPipe && now < older.LeftExecute1 + 3)
            {
                // The instruction that switched the pipeline off still goes through Memory and Writeback, and Fetch now waits for that.
                _causes[(int)CycleCause.OneAtATime] += older.LeftExecute1 + 3 - now;
                now = older.LeftExecute1 + 3;
            }
        }
        else if (cause == CycleCause.Asleep)
        {
            TellRetire(true, now + 1);
        }
        else if (nextPipe)
        {
            // Fetch no longer waits for Memory and Writeback.
            _causes[(int)CycleCause.OneAtATime] -= 2;
            now -= 2;
        }
        if (flush)
        {
            FlushCaches();
        }
        if (_survivor != NoGuess && nextInstructionCache && (flush || !_instructionCache))
        {
            // The fetch that was still running ends under the new settings.
            _instructions.Fill(_survivor);
        }
        long busFree = _busFree;
        Restart(now);
        if (cause == CycleCause.Asleep)
        {
            // What was fetched behind HLT can take longer than HLT. Or the bus was free long before, while HLT waited behind a multiplication.
            _busFree = Math.Max(busFree, _lentUntil);
        }
        return now;
    }

    public void FlushCaches()
    {
        _emptiedAt.Clear();
        _instructions.Clear();
        _data.Clear();
    }

    /// <summary>Another chip has written these trytes. The program may go on meanwhile, but what it sees of them then is not defined.</summary>
    public void Drop(int address, int size)
    {
        _instructions.Drop(address, size);
        _data.Drop(address, size);
    }

    /// <summary>
    /// The previous instruction, an OUT, empties the caches in this cycle. Loads behind it come later anyway, but the next instructions may
    /// have been fetched before. <see cref="IsSpecial"/> has to be asked before each of them.
    /// </summary>
    /// <param name="before">The computer's count without this flush.</param>
    /// <param name="flushes">The count with it.</param>
    /// <param name="cycle">The first cycle with empty caches.</param>
    public void FlushAt(int before, int flushes, long cycle)
    {
        if (before != _flushes)
        {
            FlushCaches();
        }
        _flushes = flushes;
        _data.Clear();
        _emptiedAt.Enqueue(cycle);
        _isSpecial = true;
    }

    /// <summary>
    /// The previous instruction, a CALL, could not write to the stack. That is known in Memory, and by then Fetch has already gone to its target.
    /// </summary>
    /// <param name="traits">Those of the CALL. The refused access has been charged as an instruction of another kind.</param>
    public void RefusedCall(Traits traits, int target, int pc, int length)
    {
        if (_pipe)
        {
            _refusedInDecode = Resolve(traits, target, pc, pc + length, taken: true) == Redirect.Decode;
            _refusedTarget = target;
            _isSpecial = true;
        }
    }

    /// <summary>
    /// The next instruction has to be charged by itself with the full calculation: an OUT has emptied the caches and it may have been
    /// fetched before that, or a CALL was refused.
    /// </summary>
    public bool IsSpecial()
    {
        if (_isSpecial && _emptiedAt.Count > 0 && (!_pipe || _redirect1 == Redirect.None))
        {
            // After a change of flow the wrong path comes first, and FollowWrongPath looks at the time itself.
            EmptyUntil(_pipe ? _leftFetch1 + 1 : Now);
            _isSpecial = _emptiedAt.Count > 0;
        }
        return _isSpecial;
    }

    /// <summary>Something that <see cref="IsSpecial"/> has to look at.</summary>
    public bool HasSpecial => _isSpecial;

    /// <summary>
    /// An instruction that waits in Fetch until Decode is free has no other place there than the cache, which answers again in every cycle.
    /// When the cache is emptied meanwhile, the instruction has to be read once more.
    /// </summary>
    /// <param name="older">The transfer of number 2 is granted when it comes before that.</param>
    /// <param name="again">The first cycle in which the cache no longer has it.</param>
    private bool IsLostInFetch(ref Older older, out long again)
    {
        again = 0;
        if (!_instructionCache || _emptiedAt.Count == 0)
        {
            return false;
        }
        again = _emptiedAt.Peek();
        if (older.Waiting2 && older.WantsBus2 <= again)
        {
            GrantBus2(ref older);
            Settle(ref older);
        }
        return older.LeftDecode1 >= again;
    }

    /// <summary>What Fetch reads here stays in the cache until Decode is free.</summary>
    private bool Keeps(int pc)
    {
        return _instructionCache && _instructions.Serves(pc);
    }

    private void EmptyUntil(long cycle)
    {
        while (_emptiedAt.Count > 0 && _emptiedAt.Peek() <= cycle)
        {
            _emptiedAt.Dequeue();
            _instructions.Clear();
        }
    }

    private void EmptyNow()
    {
        _isSpecial = false;
        _refusedTarget = NoGuess;
        if (_emptiedAt.Count > 0)
        {
            _emptiedAt.Clear();
            _instructions.Clear();
        }
    }

    /// <summary>After a reset: caches and branch history are empty, and so is the pipeline.</summary>
    public void Reset()
    {
        FlushCaches();
        Array.Clear(_counters);
        _cfg = int.MinValue;
        Forget();
    }

    /// <summary>
    /// The state in the simple situation where only bus transactions take time, so that the engine's inner loop can
    /// go on counting by itself. False when the situation is not that simple.
    /// </summary>
    /// <param name="waiting1">The data transfer of number 1 has not begun.</param>
    /// <param name="waiting2">The data transfer of number 2 has not begun.</param>
    /// <param name="redirect1">Number 1 changed the flow.</param>
    public bool TryHandOver(out bool waiting1, out bool waiting2, out Redirect redirect1)
    {
        waiting1 = _bus1;
        waiting2 = _bus2;
        redirect1 = _redirect1;
        return _busBound && _extra1 == 0 && _leftExecute2 <= _leftFetch1 && !_trap1 && !Holds && !NearLoan;
    }

    private bool Holds => (_notBefore0 | _notBefore1 | _more1 | _more2) != 0 || _isSpecial || _refusedHit1;

    /// <summary>
    /// The access that is charged next was refused. When its word is in the data cache, that has taken it away from the bus before the guard has spoken.
    /// So Fetch gets the bus in that one cycle, for a read that nobody needs.
    /// </summary>
    public void NoteRefused(int address, int size, bool loads)
    {
        _refusedHit0 = loads && _dataCache && _pipe && _data.Holds(address, size);
    }

    /// <summary>Takes the state back from the inner loop.</summary>
    /// <param name="now">The present cycle.</param>
    /// <param name="waiting1">Number 1 waits for the bus.</param>
    /// <param name="waiting2">Number 2 waits for the bus.</param>
    /// <param name="redirect1">Number 1 changed the flow.</param>
    /// <param name="multiplies">Number 1 stays in Execute until the multiplier is ready.</param>
    /// <param name="late1">The register that number 1 writes too late for the next one, as a bit.</param>
    public void TakeBack(long now, bool waiting1, bool waiting2, Redirect redirect1, bool multiplies, uint late1 = 0)
    {
        _isFresh &= now == Now;
        _isFirst = false;
        _ends1 = Ending.Writeback;
        Now = now;
        _leftFetch1 = now - 1;
        _leftExecute2 = now - 1;
        _busFree = now;
        _memoryDone2 = 0;
        _bus1 = waiting1;
        _bus2 = waiting2;
        _redirect1 = redirect1;
        _extra1 = multiplies ? MulDivCycles : 0;
        // Long fetches keep loads and their users apart, so there is nothing to wait for. Behind MULW and DIVM the next one has long been fetched.
        _waitsForLoad1 = false;
        _late1 = late1;
        _extra2 = 0;
        _trap1 = false;
    }

    /// <summary>
    /// The trap that takes the place of the instruction at this address. That one has been fetched for nothing and does not count as work.
    /// </summary>
    /// <param name="leaves">When it leaves Decode, see <see cref="LeavesDecode"/>. The request may have come while the instruction waited there.</param>
    /// <param name="ready">When that instruction would have left it.</param>
    public long AccountInterrupt(Decoded* trap, int pc, long leaves, long ready)
    {
        Account(trap, trap->Handler, pc, taken: true, address: 0, touchedMemory: true);
        if (_pipe)
        {
            _notBefore1 = leaves;
            _ready1 = ready;
        }
        _causes[(int)CycleCause.Work]--;
        _causes[(int)CycleCause.Trap]++;
        return Now;
    }

    /// <summary>
    /// An instruction of a program with virtual addresses. They run one at a time, so everything simply adds up: each fetch and each access looks up its
    /// frame first, and what lies in two pages is read or written in two pieces.
    /// </summary>
    /// <param name="code">The instruction. For a jump, Value is its target.</param>
    /// <param name="pc">Its virtual address, for the branch history.</param>
    /// <param name="taken">It jumped.</param>
    /// <param name="first">Where it was read.</param>
    /// <param name="second">Where the rest of it was read, if it reaches into another page.</param>
    /// <param name="data">Where its data are.</param>
    /// <param name="data2">Where the second tryte is, if that is in another page.</param>
    /// <param name="looks">How many pages the data needed; 0 when memory was not touched.</param>
    /// <param name="isInterrupt">A trap took its place.</param>
    public long AccountMapped(Decoded* code, int pc, bool taken, int first, int? second, int data, int? data2, int looks, bool isInterrupt = false)
    {
        Traits traits = _traits[(int)code->Handler];
        if ((traits & Traits.Control) != 0)
        {
            Resolve(traits, code->Value, pc, pc + code->Length, taken);
        }
        int others = (traits & Traits.Dropped) == 0 ? 4 : (traits & Traits.Return) != 0 ? 3 : 2;
        int slow = (traits & Traits.MulDiv) != 0 ? MulDivCycles : 0;
        _lentHere = 0;
        long fetch = 1 + ReadMapped(first, Now + 1);
        if (second is int rest)
        {
            fetch += 2 + ReadMapped(rest, Now + fetch + 2);
        }
        long lentFetch = _lentHere;
        // Behind Fetch, Decode and Execute.
        long memory = Now + fetch + 3 + slow;
        long access = 0;
        if (code->Handler == Handler.Refused)
        {
            // The cycle in which the guard refuses is the one that Memory costs anyway.
            access = Math.Max(looks - 1, 0);
        }
        else if ((traits & Traits.Port) != 0)
        {
            access = WaitForLoan(memory);
            TellBus(WatchCount.Ports, memory + access);
            access += _waits;
        }
        else if ((traits & Traits.Memory) != 0 && looks > 0)
        {
            int size = (traits & Traits.Word) != 0 && data2 is null ? 2 : 1;
            bool loads = (traits & Traits.Loads) != 0;
            // Look, look, piece, piece. SWP goes through its pieces twice.
            WatchCount kind = loads || code->Handler == Handler.Swp ? WatchCount.Reads : WatchCount.Writes;
            // Once Memory has begun with the bus, no other chip gets it before the whole access is done.
            bool open = false;
            access = looks + MoveMapped(data, size, loads, kind, memory + looks, ref open);
            access += data2 is int other ? 1 + MoveMapped(other, 1, loads, kind, memory + access + 1, ref open) : 0;
            if (code->Handler == Handler.Swp)
            {
                TellPiece(data, size, 1, WatchCount.Writes, memory + access + 1);
                access += 1 + _waits;
                if (data2 is int last)
                {
                    TellPiece(last, 1, 1, WatchCount.Writes, memory + access + 1);
                    access += 1 + _waits;
                }
                _busFree = memory + access + 1;
            }
        }
        TellRetire((traits & Traits.Dropped) == 0, memory + access + 1);
        _causes[(int)(isInterrupt ? CycleCause.Trap : CycleCause.Work)]++;
        _causes[(int)CycleCause.OneAtATime] += others;
        _causes[(int)CycleCause.MulDiv] += slow;
        _causes[(int)CycleCause.Data] += access - (_lentHere - lentFetch);
        _causes[(int)CycleCause.Instructions] += fetch - lentFetch;
        _causes[(int)CycleCause.Lent] += _lentHere;
        Now += 1 + others + slow + access + fetch;
        return Now;
    }

    /// <summary>The page guard does not know the page that Fetch needs. Everything that was done for this instruction was done for the trap.</summary>
    /// <param name="first">Where it was read when it reaches into the page that is missing.</param>
    /// <param name="looks">2 in that case, otherwise 1.</param>
    public long RefuseFetch(int first, int looks)
    {
        long cycles = looks == 1 ? 1 : 3 + ReadMapped(first, Now + 1);
        _causes[(int)CycleCause.Trap] += cycles;
        Now += cycles;
        return Now;
    }

    /// <summary>The same as <see cref="LeavesDecode"/> for a mapped program: the cycle after its fetch.</summary>
    public long LeavesDecodeMapped(int pc, int first, int? second)
    {
        Kept? kept = Keep();
        LoansAhead.Clear();
        TimingModel copy = (TimingModel)MemberwiseClone();
        copy._statistics = _nowhere;
        copy._causes = copy._statistics.RawCauses;
        copy._looksAhead = true;
        copy._watcher = null;
        Decoded nothing = new Decoded { Handler = Handler.Nop, Length = 1 };
        long decode = copy.AccountMapped(&nothing, pc, taken: false, first, second, 0, null, 0) - 4;
        BusFreeAhead = copy._busFree;
        ForgetGuesses(kept);
        return decode;
    }

    /// <param name="address">Where a piece of the instruction is in memory.</param>
    /// <param name="begin">When the bus would be used, for the bus watcher.</param>
    private long ReadMapped(int address, long begin)
    {
        if (_instructionCache && InstructionHit(address))
        {
            return 0;
        }
        long lent = WaitForLoan(begin);
        TellFetch(begin + lent);
        return lent + _waits;
    }

    /// <param name="open">This access has used the bus already, and now it does.</param>
    private long MoveMapped(int address, int size, bool loads, WatchCount kind, long begin, ref bool open)
    {
        if (loads && _dataCache && DataHit(address, size))
        {
            // The second piece is there already, but the access that has begun ends only now.
            _busFree = open ? begin + 1 : _busFree;
            return 0;
        }
        long lent = 0;
        if (open)
        {
            _busFree = begin + _waits + 1;
        }
        else
        {
            lent = WaitForLoan(begin);
        }
        open = true;
        TellPiece(address, size, loads && _dataCache && _data.Serves(address) ? 3 : size, kind, begin + lent);
        return lent + _waits;
    }

    /// <summary>Charges one finished instruction and returns the new value of <see cref="Now"/>.</summary>
    /// <param name="code">The decoded instruction.</param>
    /// <param name="handler">Its handler, kept apart because a store that hits its own instruction has just cleared it in the table.</param>
    /// <param name="pc">Its address.</param>
    /// <param name="taken">It jumped. The hardware does not notice when a jump leads to the next instruction anyway.</param>
    /// <param name="address">Memory address of its load or store.</param>
    /// <param name="touchedMemory">False for a conditional CALL or RET that did not happen.</param>
    /// <param name="isAcross">
    /// Its word lies in two pages. It goes past the data cache, as SWP does, and has the bus for one more cycle, in which the page guard is asked
    /// for the second page. When that one says no, there is no transfer, only this cycle.
    /// </param>
    public long Account(Decoded* code, Handler handler, int pc, bool taken, int address, bool touchedMemory, bool isAcross = false)
    {
        return _watcher is null ? Charge(code, handler, pc, taken, address, touchedMemory, isAcross) : ChargeWatched(code, handler, pc, taken, address, touchedMemory, isAcross);
    }

    private long Charge(Decoded* code, Handler handler, int pc, bool taken, int address, bool touchedMemory, bool isAcross)
    {
        Traits traits = _traits[(int)handler];
        // After a change of flow the wrong path comes first, because it may put other code into the cache.
        bool fetchBus = !_instructionCache || (_redirect1 == Redirect.None && !InstructionHit(pc));
        bool dataBus = isAcross;
        if (!isAcross && (traits & (Traits.Memory | Traits.Port)) != 0 && touchedMemory)
        {
            dataBus = !_dataCache
                || (traits & Traits.Loads) == 0
                || !DataHit(address, (traits & Traits.Word) != 0 ? 2 : 1);
        }
        int sequential = pc + code->Length;
        Redirect redirect = Redirect.None;
        if ((traits & Traits.Control) != 0)
        {
            redirect = Resolve(traits, code->Value, pc, sequential, taken);
        }
        uint reads = ReadsOf(code, traits);
        uint late = (uint)(traits & Traits.LateResult) >> 6 << code->Rd;
        long more = handler == Handler.Swp ? 1 + _waits : 0;
        more = !isAcross ? more : handler == Handler.Refused ? 1 - _waits : more + 1;

        long left;
        if (!_pipe)
        {
            // Fetch, Decode, Execute, Memory and Writeback one after the other.
            int others = (traits & Traits.Dropped) == 0 ? 4 : (traits & Traits.Return) != 0 ? 3 : 2;
            int slow = (traits & Traits.MulDiv) != 0 ? MulDivCycles : 0;
            _lentHere = 0;
            int fetch = fetchBus ? _waits + (int)WaitForLoan(Now) : 0;
            int lentFetch = (int)_lentHere;
            int data = dataBus ? _waits + (int)more + (int)WaitForLoan(Now + fetch + 3 + slow) : 0;
            _busFree += dataBus ? more : 0;
            _causes[(int)CycleCause.Lent] += _lentHere;
            _causes[(int)CycleCause.Work]++;
            _causes[(int)CycleCause.OneAtATime] += others;
            _causes[(int)CycleCause.MulDiv] += slow;
            _causes[(int)CycleCause.Data] += data - (_lentHere - lentFetch);
            _causes[(int)CycleCause.Instructions] += fetch - lentFetch;
            if (_watcher is not null)
            {
                // Fetch, Decode, Execute, and then Memory.
                long memory = Now + fetch + 3 + slow;
                if (fetchBus)
                {
                    TellBus(WatchCount.Fetches, Now + lentFetch);
                }
                if (dataBus)
                {
                    TellTransfer(_transfer0, memory + _lentHere - lentFetch);
                    if (IsWatched(_transfer0))
                    {
                        TellTouch(_transfer0, memory + data);
                    }
                }
                TellRetire(_retires0, memory + data + 1);
            }
            Now += 1 + others + slow + data + fetch;
            return Now;
        }
        if (Holds || NearLoan)
        {
            Now = AccountFully(code, handler, traits, pc, sequential, redirect, reads, late, fetchBus, dataBus, touchedMemory);
            _more1 = more;
            _notBefore1 = _notBefore0;
            _notBefore0 = 0;
            _ready1 = 0;
            _heldTo = 0;
            _smooth &= _notBefore1 == 0;
            return Now;
        }
        if (_smooth && !fetchBus)
        {
            // Everything before is one stage further each cycle, so this fetch takes exactly one.
            left = _leftFetch1 + 1;
            _leftExecute2 = left + 1;
            _extra2 = 0;
            _causes[(int)CycleCause.Work]++;
        }
        else if (_busBound && _extra1 == 0 && _leftExecute2 <= _leftFetch1 && (_redirect1 != Redirect.Memory || _bus1 || _waits > 1))
        {
            // Only bus transactions take time: this fetch, a load or store that was still waiting for the bus, and
            // after a change of flow the fetch of the wrong instruction. With one wait state that fetch ends before the page
            // guard has refused an access, so that case is left to the full calculation.
            ExplainBusStep(_redirect1, _bus1, _bus2, LostBy1, 1);
            _extra2 = 0;
            int transactions = _bus2 ? 2 : 1;
            bool waits2 = _bus1;
            if (_redirect1 != Redirect.None && !(_bus2 && _redirect1 == Redirect.Decode))
            {
                // The wrong fetch takes long enough for the jump's own transfer to come next.
                transactions += _bus1 ? 2 : 1;
                waits2 = false;
            }
            left = _leftFetch1 + (transactions * (1L + _waits));
            _bus2 = waits2;
            _leftExecute2 = left;
            _memoryDone2 = 0;
            _busFree = left + 1;
        }
        else if (_cached && !fetchBus && _redirect1 == Redirect.None)
        {
            left = AccountHit();
        }
        else if (_cached && _redirect1 != Redirect.None && WrongPathHits(_redirect1, _sequential1, _guess1) && _instructions.Holds(pc, 3))
        {
            _statistics.RawInstructionCacheHits++;
            left = AccountHit();
        }
        else
        {
            Now = AccountFully(code, handler, traits, pc, sequential, redirect, reads, late, fetchBus, dataBus, touchedMemory);
            _more1 = more;
            return Now;
        }
        _more1 = more;
        _leftFetch1 = left;
        _waitsForLoad1 = (reads & _late1) != 0;
        _late1 = late;
        _bus1 = dataBus;
        _redirect1 = redirect;
        _trap1 = redirect != Redirect.None && IsTrap(handler);
        _refusedHit1 = _refusedHit0;
        _refusedHit0 = false;
        _ends1 = EndingOf(traits);
        _isFirst = _isFresh;
        _isFresh = false;
        if (redirect == Redirect.Execute)
        {
            _guess1 = _guess0;
        }
        _sequential1 = sequential;
        _extra1 = (traits & Traits.MulDiv) != 0 ? MulDivCycles : 0;
        _smooth = _forward && !AlwaysFully && _watcher is null && !dataBus && !_bus2 && redirect == Redirect.None && !_waitsForLoad1 && _extra1 == 0
            && _busFree <= left + 1 && _leftExecute2 <= left + 1 && _memoryDone2 <= left + 1;
        Now = left + 1;
        return Now;
    }

    /// <summary>
    /// The calculation of <see cref="AccountFully"/> for a fetch that the instruction cache answers. Fetch then never
    /// competes for the bus, so every time follows directly from the ones before. Returns when the fetch ends and moves
    /// the older instructions on.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private long AccountHit()
    {
        long wants2 = _leftExecute2 + 1;
        long leftMemory2;
        long got2 = long.MaxValue;
        long got1 = long.MaxValue;
        if (_bus2)
        {
            got2 = Math.Max(wants2, _busFree);
            leftMemory2 = got2 + _waits;
            _busFree = leftMemory2 + 1;
        }
        else
        {
            leftMemory2 = Math.Max(wants2, _memoryDone2);
        }
        long decode = Math.Max(_leftFetch1 + 1, _leftExecute2);
        if (_waitsForLoad1 && decode <= _leftExecute2)
        {
            decode = _leftExecute2 + 1;
            _statistics.RawLoadUseStalls++;
        }
        if (decode >= wants2 && decode < leftMemory2)
        {
            decode = leftMemory2;
        }
        long execute = Math.Max(decode + 1, leftMemory2) + _extra1;
        bool bus2 = _bus1;
        long memoryDone2 = 0;
        long left;
        switch (_redirect1)
        {
            case Redirect.None:
                left = decode;
                break;
            case Redirect.Decode:
                left = decode + 1;
                break;
            case Redirect.Execute:
                left = execute + 1;
                break;
            default:
                if (!_bus1)
                {
                    left = execute + 2;
                    break;
                }
                got1 = Math.Max(execute + 1, _busFree);
                memoryDone2 = got1 + _waits;
                _busFree = memoryDone2 + 1;
                bus2 = false;
                left = memoryDone2 + 1;
                break;
        }
        Explain(_leftFetch1, left, decode, execute, got2, got1, left, left, LostBy1);
        _causes[(int)CycleCause.Work]++;
        RememberWaits(got2, left);
        _extra2 = _extra1;
        _leftExecute2 = execute;
        _bus2 = bus2;
        _memoryDone2 = memoryDone2;
        return left;
    }

    /// <summary>The registers that an instruction needs, one bit each.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ReadsOf(Decoded* code, Traits traits)
    {
        return ((uint)(traits & Traits.ReadsRd) << code->Rd)
            | ((uint)(traits & Traits.ReadsRs) >> 1 << code->Rs)
            | ((uint)(traits & Traits.ReadsSp) >> 2);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Ending EndingOf(Traits traits)
    {
        return (traits & Traits.Dropped) == 0 ? Ending.Writeback : (traits & Traits.Return) != 0 ? Ending.Memory : Ending.Execute;
    }

    /// <summary>Instructions that change the flow without being jumps of the program.</summary>
    private static bool IsTrap(Handler handler)
    {
        return handler is Handler.Illegal or Handler.Int or Handler.Reti or Handler.DivideByZero or Handler.Refused;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private long AccountFully(
        Decoded* code, Handler handler, Traits traits, int pc, int sequential, Redirect redirect, uint reads, uint late, bool fetchBus, bool dataBus, bool touchedMemory)
    {
        int extra = (traits & Traits.MulDiv) != 0 ? MulDivCycles : 0;
        Older older = Behind();
        long ready = _leftFetch1 + 1;
        if (_redirect1 != Redirect.None)
        {
            ready = FollowWrongPath(ref older);
            EmptyUntil(ready);
            fetchBus = !_instructionCache || !InstructionHit(pc);
        }
        _refusedTarget = NoGuess;

        long fetched;
        long begin = ready;
        while (true)
        {
            Settle(ref older);
            long again;
            if (!fetchBus)
            {
                fetched = ready;
                if (IsLostInFetch(ref older, out again))
                {
                    ready = again;
                    EmptyUntil(again);
                    fetchBus = !InstructionHit(pc);
                    continue;
                }
                break;
            }
            begin = Math.Max(ready, _busFree);
            if (older.Waiting2 && older.WantsBus2 <= begin)
            {
                GrantBus2(ref older);
                continue;
            }
            if (_bus1 && !older.Granted1 && older.LeftExecute1 < begin)
            {
                GrantBus1(ref older);
                continue;
            }
            if (begin >= Hold)
            {
                TakeLoan();
                continue;
            }
            fetched = begin + _waits;
            TellFetch(begin);
            _busFree = fetched + 1;
            if (_instructionCache && _emptiedAt.Count > 0 && _emptiedAt.Peek() <= fetched)
            {
                // It began before the cache was emptied and ends afterwards, so what it brings stays.
                EmptyUntil(fetched);
                _instructions.Fill(pc);
            }
            if (fetched < older.LeftDecode1 && Keeps(pc) && IsLostInFetch(ref older, out again))
            {
                ready = again;
                EmptyUntil(again);
                fetchBus = !InstructionHit(pc);
                continue;
            }
            // 2026-12-26: was only the question whether the cache is on. What goes past it, such as the upper RAM past the small one, is not kept.
            if (fetched >= older.LeftDecode1 || Keeps(pc))
            {
                break;
            }
            // Decode is still occupied and Fetch has nowhere to keep what it has read, so it reads again.
            ready = fetched + 1;
        }
        if (older.Waiting2)
        {
            GrantBus2(ref older);
            Settle(ref older);
        }
        _isSpecial = _emptiedAt.Count > 0;
        long leftFetch = Math.Max(fetched, older.LeftDecode1);
        long got2 = _bus2 ? older.LeftMemory2 - _waits - _more2 : long.MaxValue;
        long got1 = older.Granted1 && _bus1 ? older.LeftMemory1 - _waits - _more1 : _bus1 ? leftFetch : long.MaxValue;
        Explain(_leftFetch1, leftFetch, older.LeftDecode1, older.LeftExecute1, got2, got1, ready, begin, LostBy1);
        _causes[(int)CycleCause.Work]++;
        RememberWaits(got2, leftFetch);
        _extra2 = _extra1;

        _waitsForLoad1 = (reads & _late1) != 0;
        _late1 = late;
        if (!_forward)
        {
            uint rd = 1u << code->Rd;
            uint rs = 1u << code->Rs;
            _writes3 = _writes2;
            _writes2 = _writes1;
            _writes1 = ((traits & Traits.WritesRd) != 0 ? rd : 0) | ((traits & Traits.WritesRs) != 0 ? rs : 0) | ((traits & Traits.WritesSp) != 0 ? 1u : 0);
            if (!touchedMemory)
            {
                // A CALL or RET whose condition fails lays claim to SP only until Execute has found that out.
                _writes1 = 0;
                _late1 |= 1;
            }
            _reads1 = reads;
        }
        if (_watcher is not null)
        {
            MoveWatched(older.LeftMemory2);
        }
        _leftMemory3 = older.LeftMemory2;
        _leftExecute2 = older.LeftExecute1;
        _memoryDone2 = older.Granted1 ? older.LeftMemory1 : 0;
        _bus2 = _bus1 && !older.Granted1;
        _more2 = _bus2 ? _more1 : 0;
        _leftFetch1 = leftFetch;
        _extra1 = extra;
        _bus1 = dataBus;
        _redirect1 = redirect;
        _trap1 = redirect != Redirect.None && IsTrap(handler);
        _refusedHit1 = _refusedHit0;
        _refusedHit0 = false;
        _ends1 = EndingOf(traits);
        _isFirst = _isFresh;
        _isFresh = false;
        if (redirect == Redirect.Execute)
        {
            _guess1 = _guess0;
        }
        _sequential1 = sequential;
        _smooth = !AlwaysFully && _watcher is null && _forward && !dataBus && !_bus2 && extra == 0 && redirect == Redirect.None && !_waitsForLoad1
            && _busFree <= leftFetch + 1 && _leftExecute2 <= leftFetch + 1 && _memoryDone2 <= leftFetch + 1;
        Now = leftFetch + 1;
        return Now;
    }

    /// <summary>Where the two instructions before the current fetch are, as far as it is known yet.</summary>
    private struct Older
    {
        public long WantsBus2;

        /// <summary>Number 2 still waits for the bus. Until it gets it, LeftMemory2 is long.MaxValue.</summary>
        public bool Waiting2;
        public long LeftMemory2;

        /// <summary>LeftDecode1 and LeftExecute1 are final.</summary>
        public bool Settled1;
        public long LeftDecode1;
        public long LeftExecute1;
        public bool Granted1;
        public long LeftMemory1;
        public bool Stalled;
    }

    /// <summary>
    /// An interrupt wakes the CPU. The trap enters the empty pipeline at Decode and ends in Execute, with the pipeline
    /// switched on or off; returns when the next fetch begins.
    /// </summary>
    public long WakeUp(long now)
    {
        _causes[(int)CycleCause.Trap]++;
        _causes[(int)(!_pipe ? CycleCause.OneAtATime : CycleCause.Trap)]++;
        long start = Math.Max(now + 2, _busFreeAfterHalt);
        _causes[(int)CycleCause.Trap] += start - now - 2;
        if (_busFreeAfterHalt >= now + 2)
        {
            // A fetch from before HLT still has the bus. The first of these cycles passes before the trap can go on, and counts as sleep.
            _causes[(int)CycleCause.Trap]--;
            _causes[(int)CycleCause.Asleep]++;
        }
        _busFreeAfterHalt = 0;
        Restart(start);
        return Now;
    }

    /// <summary>The cycle counter has been set back. What is known by its cycle means nothing any more, or the program would wait for it.</summary>
    public void Forget()
    {
        _busFreeAfterHalt = 0;
        (_lentFrom, _lentUntil, _lentBefore) = (0, 0, default);
        LoansAhead.Clear();
        BusFreeAhead = 0;
    }

    /// <summary>
    /// When the previous instruction is in Execute and when its port access ends. Both can depend on the fetches behind it, which are not known yet,
    /// so they are followed for as long as it takes, and forgotten again.
    /// </summary>
    /// <param name="execute">Its last cycle in Execute.</param>
    /// <param name="memory">Its last cycle in Memory.</param>
    /// <param name="usesBus">It is an IN or OUT.</param>
    public void LookAhead(bool usesBus, out long execute, out long memory)
    {
        if (!_pipe)
        {
            memory = Now - 2;
            execute = memory - 1 - (usesBus ? _waits : 0);
            LoansAhead.Clear();
            BusFreeAhead = _busFree;
            return;
        }
        long busFree = _busFree;
        (long hold, long lentFrom, long lentUntil, (long, long) lentBefore) = (Hold, _lentFrom, _lentUntil, _lentBefore);
        LoansAhead.Clear();
        int survivor = _survivor;
        Redirect redirect = _redirect1;
        long stalls = _statistics.RawLoadUseStalls;
        Kept? kept = Keep();
        _watcher?.ForgetGuesses();
        _redirect1 = Redirect.Memory;
        _looksAhead = true;
        Older older = Behind();
        FollowWrongPath(ref older);
        execute = older.LeftExecute1;
        memory = older.LeftMemory1;
        TellLast(older.LeftMemory2, older.LeftExecute1, older.LeftMemory1, _retires1);
        _looksAhead = false;
        _redirect1 = redirect;
        _survivor = survivor;
        BusFreeAhead = _busFree;
        _busFree = busFree;
        (Hold, _lentFrom, _lentUntil, _lentBefore, _metLoans) = (hold, lentFrom, lentUntil, lentBefore, 0);
        _statistics.RawLoadUseStalls = stalls;
        ForgetGuesses(kept);
    }

    /// <summary>What a look ahead that empties the instruction cache on its way has to put back.</summary>
    private readonly record struct Kept(int[] Cached, long[] EmptiedAt);

    /// <summary>To be called before a look ahead. Null in the usual case that no OUT is about to empty the cache.</summary>
    private Kept? Keep()
    {
        return _emptiedAt.Count == 0 ? null : new Kept([.. _instructions.Addresses()], [.. _emptiedAt]);
    }

    /// <summary>Takes the fetches that were only looked ahead at out of the cache again.</summary>
    private void ForgetGuesses(Kept? kept)
    {
        if (kept is { } before)
        {
            _guessed.Clear();
            _instructions.Load(before.Cached);
            _emptiedAt.Clear();
            foreach (long cycle in before.EmptiedAt)
            {
                _emptiedAt.Enqueue(cycle);
            }
            return;
        }
        for (int i = _guessed.Count - 1; i >= 0; i--)
        {
            _instructions.Undo(_guessed[i].Address, _guessed[i].Before);
        }
        _guessed.Clear();
    }

    private Older Behind()
    {
        return new Older
        {
            WantsBus2 = _leftExecute2 + 1,
            Waiting2 = _bus2,
            LeftMemory2 = _bus2 ? long.MaxValue : Math.Max(_leftExecute2 + 1, _memoryDone2),
        };
    }

    private void GrantBus2(ref Older older)
    {
        // Two chips can come first, one after the other.
        while (Math.Max(older.WantsBus2, _busFree) >= Hold)
        {
            TakeLoan();
        }
        long begin = Math.Max(older.WantsBus2, _busFree);
        TellTransfer(_transfer2, begin);
        older.LeftMemory2 = begin + _waits + _more2;
        _busFree = older.LeftMemory2 + 1;
        older.Waiting2 = false;
    }

    private void GrantBus1(ref Older older)
    {
        while (Math.Max(older.LeftExecute1 + 1, _busFree) >= Hold)
        {
            TakeLoan();
        }
        long begin = Math.Max(older.LeftExecute1 + 1, _busFree);
        TellTransfer(_transfer1, begin);
        older.LeftMemory1 = begin + _waits + _more1;
        _busFree = older.LeftMemory1 + 1;
        older.Granted1 = true;
    }

    /// <summary>Works out when number 1 leaves Decode and Execute. While number 2 waits, a time may come out as long.MaxValue.</summary>
    private void Settle(ref Older older)
    {
        if (older.Settled1)
        {
            return;
        }
        long decode = Math.Max(_leftFetch1 + 1, _leftExecute2);
        if (_waitsForLoad1 && decode <= _leftExecute2)
        {
            decode = _leftExecute2 + 1;
            older.Stalled = true;
        }
        if (!_forward)
        {
            // A register can be read in the cycle in which Writeback stores it.
            if ((_reads1 & _writes2) != 0)
            {
                decode = older.LeftMemory2 == long.MaxValue ? long.MaxValue : Math.Max(decode, older.LeftMemory2 + 1);
            }
            else if ((_reads1 & _writes3) != 0)
            {
                decode = Math.Max(decode, _leftMemory3 + 1);
            }
        }
        if (_notBefore1 != 0 && decode != long.MaxValue)
        {
            _heldFrom = Math.Max(decode, _ready1);
            _heldTo = _notBefore1 - 1;
            decode = Math.Max(decode, _notBefore1);
        }
        if (decode >= older.WantsBus2 && decode < older.LeftMemory2)
        {
            // While Memory waits, nothing behind it moves, not even into an empty stage.
            decode = older.LeftMemory2;
        }
        older.LeftDecode1 = decode;
        if (older.LeftMemory2 == long.MaxValue)
        {
            older.LeftExecute1 = long.MaxValue;
            return;
        }
        older.LeftExecute1 = Math.Max(decode + 1, older.LeftMemory2) + _extra1;
        older.Settled1 = true;
        if (older.Stalled && _forward)
        {
            _statistics.RawLoadUseStalls++;
        }
    }

    /// <summary>
    /// The previous instruction changed the flow. Until that is known, Fetch keeps reading behind it: this can
    /// occupy the bus and fill the instruction cache. A bus transaction that has begun always completes.
    /// Even the cache cannot be asked before that. Returns the first cycle in which the right instruction can be fetched.
    /// </summary>
    private long FollowWrongPath(ref Older older)
    {
        return FollowWrongPath(ref older, out long _);
    }

    /// <param name="fetchFree">The first cycle after the last wrong bus transaction, or 0.</param>
    private long FollowWrongPath(ref Older older, out long fetchFree)
    {
        long start = _leftFetch1 + 1;
        int pc = _sequential1;
        bool isRefused = _redirect1 == Redirect.Memory && _refusedTarget != NoGuess;
        int guess = isRefused ? _refusedTarget : _redirect1 == Redirect.Execute ? _guess1 : NoGuess;
        bool delivered = false;
        fetchFree = 0;
        int filled = NoGuess;
        while (true)
        {
            Settle(ref older);
            EmptyUntil(start);
            bool usesBus = WrongFetchNeedsBus(pc, out int length);
            long follows = isRefused && !_refusedInDecode ? older.LeftExecute1 : older.LeftDecode1;
            long begin = usesBus ? Math.Max(start, _busFree) : start;
            if (older.Waiting2 && older.WantsBus2 <= begin)
            {
                GrantBus2(ref older);
                continue;
            }
            if (guess != NoGuess && begin > follows)
            {
                // The predictor has sent Fetch to a target that will turn out to be wrong, or a CALL that is refused has done it.
                pc = guess;
                guess = NoGuess;
                delivered = false;
                start = Math.Max(follows + 1, fetchFree);
                continue;
            }
            if (begin > (_redirect1 == Redirect.Decode ? older.LeftDecode1 : _refusedHit1 ? older.LeftExecute1 + 1 : older.LeftExecute1))
            {
                break;
            }
            if (usesBus && begin >= Hold)
            {
                TakeLoan();
                continue;
            }
            long fetched = begin;
            if (!usesBus && delivered && guess == NoGuess && _instructionCache && _emptiedAt.Count > 0)
            {
                // It waits behind the first wrong instruction until the cache no longer has it.
                start = _emptiedAt.Peek();
                continue;
            }
            if (!usesBus && !delivered && older.LeftDecode1 != long.MaxValue && IsLostInFetch(ref older, out long again))
            {
                start = again;
                continue;
            }
            if (usesBus)
            {
                TellFetch(begin);
                fetched += _waits;
                _busFree = fetched + 1;
                fetchFree = _busFree;
                filled = pc;
                if (_instructionCache)
                {
                    EmptyUntil(fetched);
                    FillInstructions(pc);
                }
            }
            else if (delivered && guess == NoGuess)
            {
                // It waits behind the first wrong instruction, and the cache keeps answering.
                break;
            }
            if (!delivered && (fetched >= older.LeftDecode1 || (!usesBus && older.LeftDecode1 != long.MaxValue)))
            {
                fetched = Math.Max(fetched, older.LeftDecode1);
                delivered = true;
                pc += length;
            }
            start = fetched + 1;
        }
        if (older.Waiting2)
        {
            GrantBus2(ref older);
        }
        Settle(ref older);
        if (_redirect1 == Redirect.Decode)
        {
            return Math.Max(older.LeftDecode1 + 1, fetchFree);
        }
        if (_redirect1 == Redirect.Execute)
        {
            _survivor = fetchFree - 1 > older.LeftExecute1 ? filled : NoGuess;
            return Math.Max(older.LeftExecute1 + 1, fetchFree);
        }
        if (_bus1)
        {
            GrantBus1(ref older);
        }
        else
        {
            older.LeftMemory1 = older.LeftExecute1 + 1;
        }
        return Math.Max(older.LeftMemory1 + 1, fetchFree);
    }

    private bool WrongFetchNeedsBus(int pc, out int length)
    {
        int first = _memory.ReadTryte(pc);
        length = first > 3280 ? 3 : first < -3280 ? 1 : 2;
        return !_instructionCache || !_instructions.Holds(pc, 3);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private Redirect Resolve(Traits traits, int target, int pc, int sequential, bool taken)
    {
        if ((traits & Traits.Conditional) != 0)
        {
            if (!_predict)
            {
                _guess0 = NoGuess;
                return taken ? Redirect.Execute : Redirect.None;
            }
            ref sbyte counter = ref _counters[Core.T3.ShiftCount(pc) + 13];
            bool predicted = counter > 0 || (counter == 0 && target < sequential);
            counter = (sbyte)(taken ? Math.Min(counter + 1, 1) : Math.Max(counter - 1, -1));
            if (predicted != taken)
            {
                _guess0 = predicted ? target : NoGuess;
                _statistics.Counts[EngineStatistics.WrongGuessSlot]++;
                return Redirect.Execute;
            }
            return taken ? Redirect.Decode : Redirect.None;
        }
        if ((traits & Traits.Always) != 0)
        {
            _guess0 = NoGuess;
            return _predict ? Redirect.Decode : Redirect.Execute;
        }
        if (!taken)
        {
            return Redirect.None;
        }
        _guess0 = NoGuess;
        return (traits & Traits.Return) != 0 ? Redirect.Memory : Redirect.Execute;
    }

    /// <summary>Fetch always reads three trytes, whatever the length of the instruction.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool InstructionHit(int pc)
    {
        if (_instructions.Holds(pc, 3))
        {
            _statistics.RawInstructionCacheHits++;
            return true;
        }
        _statistics.InstructionCacheMisses++;
        FillInstructions(pc);
        return false;
    }

    private void FillInstructions(int pc)
    {
        if (_looksAhead)
        {
            _guessed.Add((pc, _instructions.Before(pc)));
        }
        _instructions.Fill(pc);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool DataHit(int address, int length)
    {
        if (_data.Holds(address, length))
        {
            _statistics.DataCacheHits++;
            return true;
        }
        _statistics.DataCacheMisses++;
        _data.Fill(address);
        return false;
    }
}
