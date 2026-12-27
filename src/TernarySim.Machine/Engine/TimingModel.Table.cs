using System.Runtime.CompilerServices;

namespace TernarySim.Machine;

/// <summary>
/// The same calculation as a table, for the engine's inner loop. While Fetch finds everything in the instruction cache,
/// what happens next depends only on how the older instructions lie relative to the current cycle, and there are few
/// such situations: some dozens in practice. So each is given a number, and for each kind of next instruction the table
/// says how many cycles pass and which situation follows. Entries are worked out by <see cref="AccountHit"/> when they
/// are first needed.
/// </summary>
internal sealed unsafe partial class TimingModel
{
    // What the table has to know about the next instruction.
    public const int EventWaits = 1;
    public const int EventBus = 2;
    public const int EventMulDiv = 4;
    public const int EventRedirectShift = 3;
    public const int EventBits = 5;

    // An entry: cycles in the upper half, then the number of the next situation.
    public const int CyclesShift = 16;
    public const int SituationMask = 0xFFFF;

    public const int NoSituation = -1;

    private const int MaxSituations = 2048;

    /// <summary>With more wait states the cycles of a step might not fit into an entry.</summary>
    private const int MaxTableWaits = 100;

    /// <summary>The upper half of a place in the table counts how often it was used. 100 million instructions a second fill it in 40 seconds at the earliest.</summary>
    public const ulong OneUse = 1UL << 32;

    /// <summary>So many cycles may pass at most before <see cref="Fold"/> has to empty the counts.</summary>
    public const long MostUses = 1L << 31;

    private readonly ulong[] _transitions = GC.AllocateArray<ulong>(MaxSituations << EventBits, pinned: true);
    private readonly Dictionary<Situation, int> _numbers = [];
    private readonly List<Situation> _situations = [];
    private int _tableWaits = -1;

    /// <summary>Times count from the cycle in which number 1 left Fetch.</summary>
    private readonly record struct Situation(
        int LeftExecute2, int BusFree, int MemoryDone2, int Extra1, bool Bus1, bool Bus2, bool WaitsForLoad1, Redirect Redirect1,
        int BusWait3, int DataWait3, int Extra2, bool Trap1);

    public bool Cached => _cached && _waits <= MaxTableWaits;

    public bool HasDataCache => _dataCache;

    public CacheModel Instructions => _instructions;

    public CacheModel Data => _data;

    /// <summary>Index = situation * 32 + event. The lower half is 0 when <see cref="Extend"/> has to be asked.</summary>
    public ulong* Transitions => (ulong*)System.Runtime.InteropServices.Marshal.UnsafeAddrOfPinnedArrayElement(_transitions, 0);

    /// <summary>Gives the inner loop the number of the present situation, or <see cref="NoSituation"/>, and what it keeps itself.</summary>
    public int EnterTable(out Redirect redirect1, out uint late1, out int sequential1, out int guess1)
    {
        redirect1 = _redirect1;
        late1 = _late1;
        sequential1 = _sequential1;
        guess1 = _guess1;
        if (!Cached || Holds)
        {
            return NoSituation;
        }
        if (_tableWaits != _waits)
        {
            ClearTable();
            _tableWaits = _waits;
        }
        return Capture();
    }

    /// <summary>Takes the state back from the inner loop.</summary>
    public void LeaveTable(int situation, long now, uint late1, int sequential1, int guess1)
    {
        Place(_situations[situation], now - 1);
        _isFresh &= now == Now;
        _ends1 = Ending.Writeback;
        Now = now;
        _late1 = late1;
        _sequential1 = sequential1;
        _guess1 = guess1;
        _smooth = false;
    }

    /// <summary>
    /// Works out a missing entry. Only the inner loop calls it, while the fields of this object are not in use, and after it has counted this use.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public uint Extend(int situation, int what)
    {
        const long start = 1 << 20;
        Place(_situations[situation], start);
        long stalls = _statistics.RawLoadUseStalls;
        long[] parts = new long[CauseCount];
        _causes = parts;
        long left = AccountHit();
        _causes = _statistics.RawCauses;
        _entries.Add(new Entry((situation << EventBits) + what, _statistics.RawLoadUseStalls != stalls, parts));
        _statistics.RawLoadUseStalls = stalls;
        _leftFetch1 = left;
        _waitsForLoad1 = (what & EventWaits) != 0;
        _bus1 = (what & EventBus) != 0;
        _extra1 = (what & EventMulDiv) != 0 ? MulDivCycles : 0;
        _redirect1 = (Redirect)(what >> EventRedirectShift);
        _trap1 = false;
        bool isFull = _situations.Count == MaxSituations;
        if (isFull)
        {
            ClearTable();
        }
        uint entry = ((uint)(left - start) << CyclesShift) | (uint)Capture();
        if (!isFull)
        {
            _transitions[(situation << EventBits) + what] |= entry;
        }
        return entry;
    }

    /// <summary>True when everything that Fetch reads behind a change of flow is in the cache, so that it leaves no trace.</summary>
    public bool WrongPathHits(Redirect redirect1, int sequential1, int guess1)
    {
        if (redirect1 == Redirect.Decode)
        {
            return _instructions.Holds(sequential1, 3);
        }
        if (redirect1 == Redirect.Execute && guess1 != NoGuess)
        {
            return false;
        }
        return !WrongFetchNeedsBus(sequential1, out int length) && _instructions.Holds(sequential1 + length, 3);
    }

    private int Capture()
    {
        // The next transfer cannot begin before this cycle, so it does not matter how much earlier the bus became free.
        long floor = Math.Min(_leftExecute2, _leftFetch1) + 1;
        Situation now = new(
            (int)(_leftExecute2 - _leftFetch1),
            (int)(Math.Max(_busFree, floor) - _leftFetch1),
            (int)((_bus2 ? floor : Math.Max(_memoryDone2, floor)) - _leftFetch1),
            (int)_extra1,
            _bus1,
            _bus2,
            _waitsForLoad1,
            _redirect1,
            (int)Math.Max(_busWait3 - _leftFetch1, 0),
            (int)Math.Max(_dataWait3 - _leftFetch1, 0),
            (int)Math.Clamp(_leftExecute2 - 1 - _leftFetch1, 0, _extra2),
            _trap1);
        if (_numbers.TryGetValue(now, out int number))
        {
            return number;
        }
        if (_situations.Count == MaxSituations)
        {
            ClearTable();
        }
        number = _situations.Count;
        _situations.Add(now);
        _numbers.Add(now, number);
        return number;
    }

    private void Place(Situation situation, long leftFetch1)
    {
        _leftFetch1 = leftFetch1;
        _leftExecute2 = leftFetch1 + situation.LeftExecute2;
        _busFree = leftFetch1 + situation.BusFree;
        _memoryDone2 = leftFetch1 + situation.MemoryDone2;
        _extra1 = situation.Extra1;
        _bus1 = situation.Bus1;
        _bus2 = situation.Bus2;
        _waitsForLoad1 = situation.WaitsForLoad1;
        _redirect1 = situation.Redirect1;
        _busWait3 = leftFetch1 + situation.BusWait3;
        _dataWait3 = leftFetch1 + situation.DataWait3;
        _extra2 = situation.Extra2;
        _trap1 = situation.Trap1;
    }

    private void ClearTable()
    {
        Fold();
        _entries.Clear();
        Array.Clear(_transitions);
        _numbers.Clear();
        _situations.Clear();
    }
}
