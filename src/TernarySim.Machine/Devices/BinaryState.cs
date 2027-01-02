namespace TernarySim.Machine;

/// <summary>What the registers of the binary coprocessor hold. The gates have the same registers with the same values in every clock cycle.</summary>
public readonly record struct BinaryState
{
    /// <summary>The number that is worked on, 32 bits. Every result of a calculation ends here.</summary>
    public uint A { get; init; }

    /// <summary>The second number.</summary>
    public uint B { get; init; }

    /// <summary>The upper half of a product, the rest of a division, and the place where a ternary number becomes binary.</summary>
    public uint High { get; init; }

    /// <summary>A ternary number on its way in or out, 18 trits.</summary>
    public int Number { get; init; }

    /// <summary>Steps left, 0 to 32.</summary>
    public int Count { get; init; }

    public BinaryPhase Phase { get; init; }

    /// <summary>What the chip does, or did last: an order, or the work behind a port.</summary>
    public int Job { get; init; }

    /// <summary>The bit that left the 32 in a sum or shift, or the borrow of a difference.</summary>
    public bool Carry { get; init; }

    /// <summary>The result has the wrong sign because 32 bits were too few, or is too large for a word.</summary>
    public bool Overflow { get; init; }

    public bool Finished { get; init; }
}

/// <summary>What the binary coprocessor does in a clock cycle. The numbers are the values of the two trits in the gates.</summary>
public enum BinaryPhase
{
    /// <summary>The checksum: four bits in a cycle.</summary>
    Sum = -2,

    /// <summary>Two bytes are added to the checksum without carry.</summary>
    Join = -1,

    Idle = 0,

    /// <summary>The registers get their first values, and the counter the number of steps.</summary>
    Begin = 1,

    /// <summary>One bit or one trit in each cycle.</summary>
    Step = 2,

    /// <summary>The result goes to its place. What needs no steps is calculated here.</summary>
    End = 3,
}
