namespace TernarySim.Machine;

/// <summary>One of the three places that the bus watcher looks for.</summary>
/// <param name="From">First address.</param>
/// <param name="To">Last address.</param>
/// <param name="Kind">+ reads, - writes, 0 both, like the wire RW.</param>
/// <param name="IsOn">It is looked for.</param>
public readonly record struct WatchPlace(int From, int To, int Kind, bool IsOn);

/// <summary>What ended on the bus in the cycle before. The chip looks at it one cycle later, when the wires are free again.</summary>
/// <param name="Size">Trytes, 1 to 3.</param>
/// <param name="Direction">+ read, - write, 0 nothing to look at.</param>
/// <param name="ByOther">Another chip had the bus, not the processor.</param>
public readonly record struct WatchSeen(int Address, int Size, int Direction, bool ByOther);

/// <summary>The first transfer since the last acknowledge that touched one of the places.</summary>
/// <param name="Place">-, 0 or +.</param>
/// <param name="HasMore">Others came after it.</param>
public readonly record struct WatchHit(bool IsThere, int Place, int Direction, bool ByOther, bool HasMore, int Address);

/// <summary>What the nine counters of the bus watcher count. The numbers are what a program writes to choose one.</summary>
public enum WatchCount
{
    /// <summary>Instructions that finished.</summary>
    Instructions = -4,

    /// <summary>Fetches of the processor over the bus, also those that turned out to be useless.</summary>
    Fetches = -3,

    /// <summary>Loads of the processor over the bus. What the data cache answers is not among them.</summary>
    Reads = -2,

    Writes = -1,

    /// <summary>Transfers that touched one of the places, whoever made them.</summary>
    Hits = 0,

    /// <summary>IN and OUT.</summary>
    Ports = 1,

    /// <summary>Cycles in which the processor held the bus and the memory was not ready.</summary>
    Waits = 2,

    /// <summary>Cycles between HLT and the interrupt that ended it.</summary>
    Asleep = 3,

    /// <summary>Cycles in which another chip had the bus.</summary>
    Lent = 4,
}

/// <summary>The nine counters. A struct of its own so that states can be compared.</summary>
public readonly record struct WatchCounts(int Instructions, int Fetches, int Reads, int Writes, int Hits, int Ports, int Waits, int Asleep, int Lent)
{
    public int this[WatchCount which] => which switch
    {
        WatchCount.Instructions => Instructions,
        WatchCount.Fetches => Fetches,
        WatchCount.Reads => Reads,
        WatchCount.Writes => Writes,
        WatchCount.Hits => Hits,
        WatchCount.Ports => Ports,
        WatchCount.Waits => Waits,
        WatchCount.Asleep => Asleep,
        _ => Lent,
    };
}

/// <summary>What the registers of the bus watcher U26 hold. The gates have the same registers.</summary>
public readonly record struct WatchState
{
    /// <summary>It looks and counts.</summary>
    public bool Runs { get; init; }

    /// <summary>A hit asks for an interrupt.</summary>
    public bool Asks { get; init; }

    /// <summary>The place that FROM, TO and KIND belong to.</summary>
    public int Chosen { get; init; }

    /// <summary>The counter that COUNT shows.</summary>
    public int Counter { get; init; }

    public WatchPlace Minus { get; init; }

    public WatchPlace Zero { get; init; }

    public WatchPlace Plus { get; init; }

    public WatchSeen Seen { get; init; }

    public WatchHit Hit { get; init; }

    public WatchCounts Counts { get; init; }

    public WatchPlace this[int place] => place < 0 ? Minus : place == 0 ? Zero : Plus;
}

/// <summary>What the bus watcher sees on its pins in one clock cycle.</summary>
/// <param name="Direction">+ read, - write, 0 the bus rests.</param>
/// <param name="IsCode">The processor reads an instruction.</param>
/// <param name="IsPort">The address is the number of a port.</param>
/// <param name="IsReady">The transfer ends in this cycle.</param>
/// <param name="IsLent">Another chip has the bus.</param>
/// <param name="Retires">An instruction finishes.</param>
/// <param name="Sleeps">The processor waits for an interrupt.</param>
public readonly record struct WatchPins(int Address, int Size, int Direction, bool IsPort, bool IsReady, bool IsLent, bool Retires, bool Sleeps, bool IsCode = false);
