using TernarySim.Isa;

namespace TernarySim.Machine;

/// <summary>Counters for the performance views. They grow until <see cref="Clear"/>, and a step back takes them back.</summary>
public sealed class EngineStatistics
{
    /// <summary>Slot in <see cref="Counts"/> for jumps, calls and returns that went somewhere else and are not in <see cref="TakenSlot"/>.</summary>
    internal const int JumpSlot = 255;

    internal const int WrongGuessSlot = 254;

    /// <summary>Conditional relative jumps and calls that jumped.</summary>
    internal const int TakenSlot = 253;

    /// <summary>Set by the timing model, which leaves part of the counting to the moment when somebody asks.</summary>
    internal Action? Fold { get; set; }

    internal long[] RawCauses { get; } = new long[Enum.GetValues<CycleCause>().Length];

    internal long RawLoadUseStalls;

    internal long RawInstructionCacheHits;

    internal long[] Counts { get; } = GC.AllocateArray<long>(256, pinned: true);

    public long Instructions { get; internal set; }

    public long Cycles { get; internal set; }

    /// <summary>Conditional relative jumps and calls, taken or not.</summary>
    public long ConditionalBranches => Sum(Traits.Conditional);

    /// <summary>Those of the <see cref="ConditionalBranches"/> that jumped.</summary>
    public long TakenBranches => Counts[TakenSlot];

    /// <summary>Jumps, calls and returns of every kind that left the straight line.</summary>
    public long Jumps => Counts[JumpSlot] + Counts[TakenSlot];

    /// <summary>Counted with exact timing only.</summary>
    public long Mispredicted => Counts[WrongGuessSlot];

    public long LoadUseStalls
    {
        get
        {
            Fold?.Invoke();
            return RawLoadUseStalls;
        }
    }

    public long InstructionCacheHits
    {
        get
        {
            Fold?.Invoke();
            return RawInstructionCacheHits;
        }
    }

    public long InstructionCacheMisses { get; internal set; }

    public long DataCacheHits { get; internal set; }

    public long DataCacheMisses { get; internal set; }

    /// <summary>Executed instructions that load from memory. A conditional RET counts even when it is not taken.</summary>
    public long MemoryReads => Sum(Traits.Loads) + Counts[(int)Handler.Swp];

    /// <summary>Executed instructions that store to memory. A conditional CALL counts even when it is not taken.</summary>
    public long MemoryWrites => Sum(Traits.Stores);

    /// <summary>Hardware interrupts accepted.</summary>
    public long Interrupts { get; internal set; }

    /// <summary>INT, illegal instructions and divisions by zero.</summary>
    public long Traps { get; internal set; }

    public double CyclesPerInstruction => Instructions == 0 ? 0 : (double)Cycles / Instructions;

    /// <summary>Where the cycles went. All causes together are <see cref="Cycles"/>, except that during a run Cycles lags behind.</summary>
    public long CyclesFor(CycleCause cause)
    {
        Fold?.Invoke();
        return RawCauses[(int)cause];
    }

    /// <summary>A copy, one number per <see cref="CycleCause"/>.</summary>
    public long[] CyclesByCause()
    {
        Fold?.Invoke();
        return (long[])RawCauses.Clone();
    }

    public long CountOf(Op op)
    {
        long total = 0;
        for (int i = 1; i < (int)Handler.Count; i++)
        {
            if (HandlerTable.OpOf[i] == op)
            {
                total += Counts[i];
            }
        }
        return total;
    }

    /// <summary>How often each operation ran, most frequent first. Operations that never ran are left out.</summary>
    public IReadOnlyList<KeyValuePair<Op, long>> InstructionMix()
    {
        Dictionary<Op, long> mix = [];
        for (int i = 1; i < (int)Handler.Count; i++)
        {
            if (Counts[i] != 0)
            {
                Op op = HandlerTable.OpOf[i];
                mix[op] = mix.GetValueOrDefault(op) + Counts[i];
            }
        }
        return mix.OrderByDescending((KeyValuePair<Op, long> pair) => pair.Value).ToList();
    }

    public void Clear()
    {
        Fold?.Invoke();
        Array.Clear(Counts);
        Array.Clear(RawCauses);
        Instructions = 0;
        Cycles = 0;
        RawLoadUseStalls = 0;
        RawInstructionCacheHits = 0;
        InstructionCacheMisses = 0;
        DataCacheHits = 0;
        DataCacheMisses = 0;
        Interrupts = 0;
        Traps = 0;
    }

    /// <summary>How many numbers <see cref="Note"/> writes.</summary>
    internal static readonly int NotedCount = Enum.GetValues<CycleCause>().Length + 10;

    /// <summary>Notes the counters for <see cref="GoBack"/>, except those of instructions and cycles. The low half of each is enough to find a small step.</summary>
    internal void Note(Span<int> target)
    {
        int at = RawCauses.Length;
        for (int i = 0; i < at; i++)
        {
            target[i] = (int)RawCauses[i];
        }
        target[at++] = (int)Counts[JumpSlot];
        target[at++] = (int)Counts[WrongGuessSlot];
        target[at++] = (int)Counts[TakenSlot];
        target[at++] = (int)RawLoadUseStalls;
        target[at++] = (int)RawInstructionCacheHits;
        target[at++] = (int)InstructionCacheMisses;
        target[at++] = (int)DataCacheHits;
        target[at++] = (int)DataCacheMisses;
        target[at++] = (int)Interrupts;
        target[at] = (int)Traps;
    }

    /// <summary>Takes the counters back to where <see cref="Note"/> has seen them.</summary>
    internal void GoBack(ReadOnlySpan<int> noted)
    {
        int at = RawCauses.Length;
        for (int i = 0; i < at; i++)
        {
            RawCauses[i] = Earlier(RawCauses[i], noted[i]);
        }
        Counts[JumpSlot] = Earlier(Counts[JumpSlot], noted[at++]);
        Counts[WrongGuessSlot] = Earlier(Counts[WrongGuessSlot], noted[at++]);
        Counts[TakenSlot] = Earlier(Counts[TakenSlot], noted[at++]);
        RawLoadUseStalls = Earlier(RawLoadUseStalls, noted[at++]);
        RawInstructionCacheHits = Earlier(RawInstructionCacheHits, noted[at++]);
        InstructionCacheMisses = Earlier(InstructionCacheMisses, noted[at++]);
        DataCacheHits = Earlier(DataCacheHits, noted[at++]);
        DataCacheMisses = Earlier(DataCacheMisses, noted[at++]);
        Interrupts = Earlier(Interrupts, noted[at++]);
        Traps = Earlier(Traps, noted[at]);
    }

    private static long Earlier(long now, int low)
    {
        return now + unchecked(low - (int)now);
    }

    private long Sum(Traits wanted)
    {
        long total = 0;
        for (int i = 1; i < (int)Handler.Count; i++)
        {
            if ((HandlerTable.TraitsOf[i] & wanted) != 0)
            {
                total += Counts[i];
            }
        }
        return total;
    }
}
