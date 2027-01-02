using System.Runtime.CompilerServices;

namespace TernarySim.Machine;

/// <summary>
/// Gives each cycle its <see cref="CycleCause"/>. An instruction is charged with the cycles between the moment the one before it left Fetch and the
/// moment it leaves itself: the last of them is its work, and <see cref="Explain"/> shares out the others by looking at what the older
/// instructions did meanwhile. <see cref="CycleLedger"/> arrives at the same numbers by watching every cycle.
///
/// The inner loop does not explain anything. It counts how often each table entry, or each kind of step without caches, was used, and
/// <see cref="Fold"/> multiplies when somebody asks.
/// </summary>
internal sealed unsafe partial class TimingModel
{
    /// <summary>Kinds of steps while only bus transactions take time: redirect of number 1, whether 1 and whether 2 waits for the bus.</summary>
    public const int BusStepKinds = 16;

    private const int CauseCount = 13;

    /// <summary>An entry of the table that has been used, and where its cycles go.</summary>
    private sealed record Entry(int Index, bool Stalls, long[] Parts);

    private readonly List<Entry> _entries = [];
    private readonly long[] _busSteps = GC.AllocateArray<long>(BusStepKinds, pinned: true);

    // Where the cycles go that Explain shares out: the statistics, or an entry that is being worked out.
    private long[] _causes;

    // Number 3 waits in Memory for the bus until the first of these cycles and for its data until the second.
    private long _busWait3;
    private long _dataWait3;

    // Cycles that number 2 spends on multiplying or dividing. They end just before it leaves Execute.
    private long _extra2;

    // The redirect of number 1 is not a jump but the entry or the end of a handler.
    private bool _trap1;

    /// <summary>Index = redirect * 4 + 2 if number 1 waits for the bus + 1 if number 2 does.</summary>
    public long* BusSteps => (long*)System.Runtime.InteropServices.Marshal.UnsafeAddrOfPinnedArrayElement(_busSteps, 0);

    /// <summary>Brings what the inner loop has only counted into the statistics.</summary>
    public void Fold()
    {
        long[] causes = _statistics.RawCauses;
        foreach (Entry entry in _entries)
        {
            ref ulong place = ref _transitions[entry.Index];
            long uses = (long)(place >> 32);
            if (uses == 0)
            {
                continue;
            }
            place &= uint.MaxValue;
            _statistics.RawInstructionCacheHits += uses;
            _statistics.RawLoadUseStalls += entry.Stalls ? uses : 0;
            for (int i = 0; i < CauseCount; i++)
            {
                causes[i] += entry.Parts[i] * uses;
            }
        }
        for (int kind = 0; kind < BusStepKinds; kind++)
        {
            long steps = _busSteps[kind];
            if (steps != 0)
            {
                _busSteps[kind] = 0;
                ExplainBusStep((Redirect)(kind >> 2), (kind & 2) != 0, (kind & 1) != 0, CycleCause.Branch, steps);
            }
        }
    }

    /// <summary>Cycles in which no instruction is at work, or that the fixed costs of the inexact mode add.</summary>
    public void Charge(CycleCause cause, long cycles)
    {
        _causes[(int)cause] += cycles;
    }

    private CycleCause LostBy1 => _trap1 ? CycleCause.Trap : CycleCause.Branch;

    /// <summary>
    /// One step while <see cref="BusBound"/> holds and nothing but the bus takes time. T is a transaction. A transfer costs T - 1 cycles of waiting for the data and one
    /// more in which Fetch cannot have the bus yet.
    /// </summary>
    private void ExplainBusStep(Redirect redirect, bool waits1, bool waits2, CycleCause lostBy, long steps)
    {
        long t = 1 + _waits;
        long data = 0;
        long bus = 0;
        long lost = 0;
        if (waits2)
        {
            data += t - 1;
            bus += redirect == Redirect.None ? 1 : 0;
            lost += redirect == Redirect.None ? 0 : 1;
        }
        long meanwhile;
        if (redirect == Redirect.None || (redirect == Redirect.Decode && waits2))
        {
            // Number 1 reaches Memory while the right instruction is being fetched.
            meanwhile = waits1 ? Math.Max(0, t - (waits2 ? 2 : 3)) : 0;
            bus += meanwhile;
            _causes[(int)CycleCause.Instructions] += (t - 1 - meanwhile) * steps;
        }
        else
        {
            // It gets there while the wrong one is being fetched, and its own transfer comes next.
            meanwhile = waits1 ? t - (waits2 ? 1 : 2) : 0;
            bus += meanwhile;
            lost += t - meanwhile;
            if (waits1)
            {
                data += t - 1;
                bus += redirect == Redirect.Memory ? 0 : 1;
                lost += redirect == Redirect.Memory ? 1 : 0;
            }
            _causes[(int)CycleCause.Instructions] += (t - 1) * steps;
        }
        _causes[(int)CycleCause.Data] += data * steps;
        _causes[(int)CycleCause.Bus] += bus * steps;
        _causes[(int)lostBy] += lost * steps;
        _causes[(int)CycleCause.Work] += steps;
    }

    /// <summary>
    /// Shares out the cycles after <paramref name="after"/> and before <paramref name="end"/>, in which Fetch handed nothing on.
    /// </summary>
    /// <param name="after">Number 1 left Fetch.</param>
    /// <param name="end">The next instruction leaves it.</param>
    /// <param name="decode1">Number 1 leaves Decode.</param>
    /// <param name="execute1">Number 1 leaves Execute.</param>
    /// <param name="got2">First cycle of the data transfer of number 2; long.MaxValue when it makes none in this time.</param>
    /// <param name="got1">The same for number 1. When it waits in vain until the end, that is <paramref name="end"/>.</param>
    /// <param name="ready">From here on Fetch knows where to go on.</param>
    /// <param name="begin">Its bus transaction begins.</param>
    /// <param name="lostBy">Why it did not know before.</param>
    /// <param name="reads">What the cycles from <paramref name="begin"/> on are spent on, as far as nothing older waits.</param>
    private void Explain(
        long after, long end, long decode1, long execute1, long got2, long got1, long ready, long begin, CycleCause lostBy, CycleCause reads = CycleCause.Instructions)
    {
        long first = after + 1;
        long last = end - 1;
        if (last < first)
        {
            return;
        }
        long[] causes = _causes;
        long wants2 = _leftExecute2 + 1;

        // What the older instructions wait for. No two of these times overlap: Memory holds everything behind it, and Execute starts afterwards.
        long bus = Count(first, Math.Min(last, _busWait3));
        long data = Count(Math.Max(first, _busWait3 + 1), Math.Min(last, _dataWait3));
        long slow = _extra2 == 0 ? 0 : Count(Math.Max(first, _leftExecute2 - _extra2), Math.Min(last, _leftExecute2 - 1));
        bool holds2 = got2 != long.MaxValue;
        long inDecode = Count(first, Math.Min(last, decode1 - 1));
        long before = bus + data + slow;
        if (holds2 && decode1 > _leftExecute2)
        {
            before += Count(Math.Max(first, wants2), Math.Min(last, got2 + _waits + _more2 - 1));
        }
        long held = 0;
        if (_heldTo != 0)
        {
            long from = Math.Max(first, _heldFrom);
            long to = Math.Min(last, Math.Min(_heldTo, decode1 - 1));
            held = Count(from, to) - Count(from, Math.Min(to, _busWait3)) - Count(Math.Max(from, _busWait3 + 1), Math.Min(to, _dataWait3))
                - (_extra2 == 0 ? 0 : Count(Math.Max(from, _leftExecute2 - _extra2), Math.Min(to, _leftExecute2 - 1)))
                - (holds2 ? Count(Math.Max(from, wants2), Math.Min(to, got2 + _waits + _more2 - 1)) : 0);
        }
        causes[(int)CycleCause.Trap] += held;
        causes[(int)(_forward ? CycleCause.LoadUse : CycleCause.NoForwarding)] += inDecode - before - held;

        long begins = Math.Max(first, decode1);
        long lost = Count(begins, Math.Min(last, ready - 1));
        long blocked = Count(Math.Max(begins, ready), Math.Min(last, begin - 1));
        long reading = Count(Math.Max(begins, Math.Max(ready, begin)), last);
        if (holds2)
        {
            bus += Count(Math.Max(first, wants2), Math.Min(last, got2 - 1));
            data += Count(Math.Max(first, got2), Math.Min(last, got2 + _waits + _more2 - 1));
            Take(Math.Max(begins, wants2), Math.Min(last, got2 + _waits + _more2 - 1), ready, begin, ref lost, ref blocked, ref reading);
        }
        if (_extra1 != 0)
        {
            long from = Math.Max(begins, execute1 - _extra1);
            long to = Math.Min(last, execute1 - 1);
            slow += Count(from, to);
            Take(from, to, ready, begin, ref lost, ref blocked, ref reading);
        }
        if (got1 != long.MaxValue)
        {
            bus += Count(execute1 + 1, Math.Min(last, got1 - 1));
            data += Count(Math.Max(first, got1), Math.Min(last, got1 + _waits + _more1 - 1));
            Take(execute1 + 1, Math.Min(last, got1 + _waits + _more1 - 1), ready, begin, ref lost, ref blocked, ref reading);
        }
        long lent = 0;
        if (_lentUntil > first)
        {
            // What would be waiting for the bus is waiting for the chip that has borrowed it. A second loan can follow after a few cycles.
            foreach ((long lentFrom, long lentUntil) in (ReadOnlySpan<(long, long)>)[(_lentFrom, _lentUntil), _lentBefore])
            {
                long Lent(long from, long to) => Count(Math.Max(from, lentFrom), Math.Min(to, lentUntil - 1));
                lent += Lent(first, Math.Min(last, _busWait3)) + (holds2 ? Lent(Math.Max(first, wants2), Math.Min(last, got2 - 1)) : 0)
                    + (got1 != long.MaxValue ? Lent(execute1 + 1, Math.Min(last, got1 - 1)) : 0);
                long from = Math.Max(Math.Max(begins, ready), lentFrom);
                long to = Math.Min(Math.Min(last, begin - 1), lentUntil - 1);
                long waits = Count(from, to);
                waits -= holds2 ? Count(Math.Max(from, Math.Max(begins, wants2)), Math.Min(to, got2 + _waits + _more2 - 1)) : 0;
                waits -= _extra1 != 0 ? Count(Math.Max(from, execute1 - _extra1), Math.Min(to, execute1 - 1)) : 0;
                waits -= got1 != long.MaxValue ? Count(Math.Max(from, execute1 + 1), Math.Min(to, got1 + _waits + _more1 - 1)) : 0;
                lent += waits;
            }
        }
        causes[(int)CycleCause.Lent] += lent;
        causes[(int)CycleCause.Bus] += bus + blocked - lent;
        causes[(int)CycleCause.Data] += data;
        causes[(int)CycleCause.MulDiv] += slow;
        causes[(int)lostBy] += lost;
        causes[(int)reads] += reading;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long Count(long from, long to)
    {
        return to < from ? 0 : to - from + 1;
    }

    /// <summary>An older instruction claims these cycles.</summary>
    private static void Take(long from, long to, long ready, long begin, ref long lost, ref long blocked, ref long reading)
    {
        if (to < from)
        {
            return;
        }
        lost -= Count(from, Math.Min(to, ready - 1));
        blocked -= Count(Math.Max(from, ready), Math.Min(to, begin - 1));
        reading -= Count(Math.Max(from, Math.Max(ready, begin)), to);
    }

    /// <summary>What number 2 waited for is needed once more when it has become number 3. Call before anything is moved on.</summary>
    /// <param name="got2">First cycle of its data transfer; long.MaxValue without one.</param>
    /// <param name="after">Cycles up to this one have been explained.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RememberWaits(long got2, long after)
    {
        _busWait3 = got2 == long.MaxValue ? after : Math.Max(after, got2 - 1);
        _dataWait3 = got2 == long.MaxValue ? after : Math.Max(after, got2 + _waits + _more2 - 1);
    }
}
