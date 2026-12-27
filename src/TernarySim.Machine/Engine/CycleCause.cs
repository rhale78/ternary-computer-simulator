namespace TernarySim.Machine;

/// <summary>
/// What a clock cycle was spent on. The question asked about every cycle is: does Fetch hand an instruction to Decode at its end? If it
/// does, and the instruction is not dropped again, the cycle is <see cref="Work"/>, one for each finished instruction. If not, exactly one cause is charged.
///
/// Several things can be waiting in the same cycle. Then the oldest waiting instruction decides, because everything behind it stands still
/// anyway: first Memory (<see cref="Data"/> or <see cref="Bus"/>), then Execute (<see cref="MulDiv"/>), then Decode (<see cref="LoadUse"/> or
/// <see cref="NoForwarding"/>), and last Fetch. What Fetch does behind a jump that has not been settled belongs to the jump.
/// </summary>
public enum CycleCause
{
    /// <summary>An instruction moved on that later finished.</summary>
    Work,

    /// <summary>Fetch waits for memory: the instruction cache is off or does not have the instruction.</summary>
    Instructions,

    /// <summary>The instruction in Memory waits while its own load, store or port access is on the bus.</summary>
    Data,

    /// <summary>Fetch and Memory want the only bus at the same time, and one of them has to wait for the other.</summary>
    Bus,

    /// <summary>With forwarding: the instruction needs what the load just before it is still fetching.</summary>
    LoadUse,

    /// <summary>Without forwarding: the instruction waits in Decode until its registers have been written.</summary>
    NoForwarding,

    /// <summary>The multiplier or divider is at work.</summary>
    MulDiv,

    /// <summary>A jump, call or return changed the flow, and what had been fetched behind it was useless.</summary>
    Branch,

    /// <summary>MTS CFG empties Fetch and Decode, and perhaps the caches.</summary>
    Flush,

    /// <summary>Entering an interrupt or trap handler, and RETI at its end.</summary>
    Trap,

    /// <summary>The pipeline is switched off: Fetch waits until the instruction before has gone through all stations.</summary>
    OneAtATime,

    /// <summary>HLT: nothing to do until an interrupt comes.</summary>
    Asleep,

    /// <summary>The block mover has the bus, or waits until the pipeline is empty: Fetch may not begin anything.</summary>
    Lent,
}

/// <summary>What the stages did in one cycle, as far as <see cref="CycleLedger"/> has to know it.</summary>
public readonly record struct CycleFacts
{
    /// <summary>Memory waits for the bus or for the answer.</summary>
    public bool MemoryWaits { get; init; }

    /// <summary>The transaction on the bus belongs to Fetch.</summary>
    public bool FetchHasBus { get; init; }

    public bool MulDivBusy { get; init; }

    /// <summary>The instruction in Decode waits for a register.</summary>
    public bool RegisterWait { get; init; }

    /// <summary>The instruction in Decode waits because an older one may still change something about an interrupt request.</summary>
    public bool InterruptWait { get; init; }

    public bool Forwarding { get; init; }

    /// <summary>Fetch reads and has no answer yet.</summary>
    public bool FetchWaits { get; init; }

    /// <summary>What Fetch reads belongs to a path that has been left, or a return keeps it from reading at all.</summary>
    public bool FetchIsLost { get; init; }

    /// <summary>Fetch hands a valid instruction to Decode at the end of this cycle.</summary>
    public bool Delivers { get; init; }

    /// <summary>The instruction in Decode goes on to Execute.</summary>
    public bool Issues { get; init; }

    /// <summary>Decode sends Fetch to the target of a jump.</summary>
    public bool Predicts { get; init; }

    /// <summary>Execute empties Fetch and Decode, for this reason. Null when it does not.</summary>
    public CycleCause? Empties { get; init; }

    /// <summary>An interrupt takes the place of the instruction in Decode, or enters the sleeping processor.</summary>
    public bool TakesInterrupt { get; init; }

    public bool Asleep { get; init; }

    /// <summary>Fetch may only begin when all other stages are empty.</summary>
    public bool OneAtATime { get; init; }

    /// <summary>The block mover asks for the bus or has it. With the pipeline switched off only when all stages are empty.</summary>
    public bool Lent { get; init; }

    /// <summary>The page guard refuses the access in Memory. Its trap also ends the younger instruction in Execute.</summary>
    public bool Refused { get; init; }

    /// <summary>Execute hands its instruction on and takes the next one, or an empty slot.</summary>
    public bool Moves { get; init; }
}

/// <summary>
/// Gives every cycle of a pipeline that is watched from outside its <see cref="CycleCause"/>. A pipeline does not know at once whether what it fetches
/// is needed, so the cycles behind the youngest settled instruction are kept apart until it is known.
/// </summary>
public sealed class CycleLedger
{
    private static readonly int Causes = Enum.GetValues<CycleCause>().Length;

    private readonly long[] _settled = new long[Causes];

    // Cycles spent on getting the instruction that is in Decode, and on the one that Fetch is after.
    private readonly long[] _forDecode = new long[Causes];
    private readonly long[] _forFetch = new long[Causes];

    // Cycles in which the instruction in Decode waited for a register. They count if that instruction does.
    private long _registerWaits;

    // Those of them in which the block mover asked for the bus. If the instruction is dropped, they were spent on that.
    private long _lentWaits;
    private CycleCause _registerCause;

    // To what a cycle goes that was thought to be work, if the instruction is dropped and an older one was waiting too.
    private CycleCause? _insteadOfWork;

    private CycleCause _lostBy = CycleCause.Branch;

    // Until an instruction has passed the page guard, all it has cost may still turn out to be the price of a trap. For the one in Execute
    // that is what was settled when it left Decode, and for those in Decode (0), Execute (1) and Memory (2) the cycles lost by their jump.
    private readonly long[] _issued = new long[Causes];
    private CycleCause? _issuedInsteadOfWork;
    private readonly long[] _lostByJump = new long[4];
    private int _jumpStage = 3;

    public long this[CycleCause cause]
    {
        get
        {
            int i = (int)cause;
            return _settled[i] + _forDecode[i] + _forFetch[i] + (cause == _registerCause ? _registerWaits : 0);
        }
    }

    public long Total => Enum.GetValues<CycleCause>().Sum((CycleCause cause) => this[cause]);

    /// <summary>One clock cycle, seen just before it ends.</summary>
    public void Add(in CycleFacts now)
    {
        if (now.Refused)
        {
            TakeBack();
            _lostBy = CycleCause.Trap;
        }
        long before = _settled[(int)CycleCause.Branch];
        Span<long> issued = stackalloc long[Causes];
        CycleCause? instead = _insteadOfWork;
        if (now.Issues || now.TakesInterrupt)
        {
            _forDecode.CopyTo(issued);
            issued[(int)_registerCause] += _registerWaits;
        }
        Count(now);
        _jumpStage = now.Empties == CycleCause.Branch ? 1 : now.Predicts ? 0 : _jumpStage;
        _lostByJump[_jumpStage] += _settled[(int)CycleCause.Branch] - before;
        if (now.Moves)
        {
            issued.CopyTo(_issued);
            _issuedInsteadOfWork = instead;
            _lostByJump[2] = _lostByJump[1];
            _lostByJump[1] = _lostByJump[0];
            _lostByJump[0] = 0;
            _jumpStage = Math.Min(_jumpStage + 1, 3);
        }
    }

    /// <summary>The instruction in Memory traps, and the one in Execute will be fetched again.</summary>
    private void TakeBack()
    {
        for (int i = 0; i < Causes; i++)
        {
            CycleCause cause = (CycleCause)i;
            Reassign(cause, cause == CycleCause.Work ? _issuedInsteadOfWork ?? CycleCause.Trap : CycleCause.Trap, _issued[i]);
        }
        Reassign(CycleCause.Branch, CycleCause.Trap, _lostByJump[1] + _lostByJump[2]);
        ForgetJumps();
    }

    private void ForgetJumps()
    {
        Array.Clear(_issued);
        _issuedInsteadOfWork = null;
        Array.Clear(_lostByJump);
        _jumpStage = 3;
    }

    private void Count(in CycleFacts now)
    {
        CycleCause? older = now.MemoryWaits ? (now.FetchHasBus ? CycleCause.Bus : CycleCause.Data) : now.MulDivBusy && !now.Refused ? CycleCause.MulDiv : null;
        CycleCause? lost = now.Empties;
        bool drops = lost is not null || now.Predicts;
        if (now.Delivers && !drops)
        {
            _forFetch[(int)CycleCause.Work]++;
        }
        else if (older is not null)
        {
            _settled[(int)older]++;
        }
        else if (now.RegisterWait && !now.TakesInterrupt)
        {
            // An interrupt that takes the place of the instruction needs no registers.
            _registerCause = now.Forwarding ? CycleCause.LoadUse : CycleCause.NoForwarding;
            _registerWaits++;
            _lentWaits += now.Lent ? 1 : 0;
        }
        else if (now.InterruptWait && lost is null)
        {
            _settled[(int)CycleCause.Trap]++;
        }
        else if (now.Asleep && lost is null)
        {
            _settled[(int)(now.TakesInterrupt ? CycleCause.Trap : CycleCause.Asleep)]++;
        }
        else if (now.FetchIsLost)
        {
            _settled[(int)_lostBy]++;
        }
        else if (now.FetchWaits)
        {
            _forFetch[(int)(now.FetchHasBus ? CycleCause.Instructions : CycleCause.Bus)]++;
        }
        else if (now.OneAtATime)
        {
            _settled[(int)CycleCause.OneAtATime]++;
        }
        else if (now.Lent)
        {
            _settled[(int)CycleCause.Lent]++;
        }
        else if (drops)
        {
            _settled[(int)(lost ?? CycleCause.Branch)]++;
        }
        else
        {
            // Nothing else keeps Decode from going on than an interrupt that waits for its turn.
            _settled[(int)CycleCause.Trap]++;
        }

        if (now.TakesInterrupt)
        {
            // What it replaces will be fetched again.
            _forDecode[(int)CycleCause.Trap] += _forDecode[(int)CycleCause.Work];
            _forDecode[(int)CycleCause.Work] = 0;
        }
        if (lost is CycleCause cause)
        {
            Drop(_forDecode, cause);
            Drop(_forFetch, cause);
            _settled[(int)cause] += _registerWaits - _lentWaits;
            _settled[(int)CycleCause.Lent] += _lentWaits;
            _registerWaits = 0;
            _lentWaits = 0;
            _lostBy = cause;
            return;
        }
        if (now.Issues || now.TakesInterrupt)
        {
            Settle(_forDecode);
            _settled[(int)_registerCause] += _registerWaits;
            _registerWaits = 0;
            _lentWaits = 0;
            _insteadOfWork = null;
        }
        if (now.Predicts)
        {
            Drop(_forFetch, CycleCause.Branch);
            _lostBy = CycleCause.Branch;
        }
        else if (now.Delivers)
        {
            for (int i = 0; i < Causes; i++)
            {
                _forDecode[i] += _forFetch[i];
                _forFetch[i] = 0;
            }
            _insteadOfWork = older;
        }
    }

    /// <summary>The pipeline begins again with nothing in it. What was on its way stays under the causes it had.</summary>
    public void Restart()
    {
        Settle(_forDecode);
        Settle(_forFetch);
        _settled[(int)_registerCause] += _registerWaits;
        _registerWaits = 0;
        _lentWaits = 0;
        _insteadOfWork = null;
        _lostBy = CycleCause.Branch;
        ForgetJumps();
    }

    /// <summary>Forgets everything that was counted since <paramref name="counts"/> were read, one for each cause. For cycles that are taken back.</summary>
    public void GoBack(long[] counts)
    {
        Restart();
        counts.CopyTo(_settled, 0);
    }

    /// <summary>Settled cycles turn out to have another cause.</summary>
    public void Reassign(CycleCause from, CycleCause to, long cycles)
    {
        _settled[(int)from] -= cycles;
        _settled[(int)to] += cycles;
    }

    /// <summary>Cycles that went by without being computed, while the processor slept.</summary>
    public void Sleep(long cycles)
    {
        _settled[(int)CycleCause.Asleep] += cycles;
    }

    private void Settle(long[] cycles)
    {
        for (int i = 0; i < Causes; i++)
        {
            _settled[i] += cycles[i];
            cycles[i] = 0;
        }
    }

    private void Drop(long[] cycles, CycleCause cause)
    {
        long work = cycles[(int)CycleCause.Work];
        if (work > 0 && _insteadOfWork is CycleCause older)
        {
            _settled[(int)older] += work;
            cycles[(int)CycleCause.Work] = 0;
        }
        for (int i = 0; i < Causes; i++)
        {
            _settled[(int)cause] += cycles[i];
            cycles[i] = 0;
        }
    }
}
