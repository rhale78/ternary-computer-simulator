namespace TernarySim.Machine;

/// <summary>What the registers of the math chip hold. The gates have the same registers with the same values in every clock cycle.</summary>
public readonly record struct MathState
{
    /// <summary>The two numbers. They stay as they were written.</summary>
    public int A { get; init; }

    public int B { get; init; }

    public int Result { get; init; }

    /// <summary>The accumulator, 18 trits: what is added to, shifted and brought into the form of a result.</summary>
    public int X { get; init; }

    /// <summary>The other number of a sum, 18 trits.</summary>
    public int Y { get; init; }

    /// <summary>The exponent of the result before its first trit is in its place, 5 trits.</summary>
    public int Exponent { get; init; }

    /// <summary>How far to shift to the right, or the number of the digit, which counts up to 13.</summary>
    public int Step { get; init; }

    public MathPhase Phase { get; init; }

    /// <summary>The trits 0 and 1 of the last order.</summary>
    public int Order { get; init; }

    /// <summary>The last order asked for an interrupt.</summary>
    public bool Tells { get; init; }

    /// <summary>A sign that one cycle puts aside for the next.</summary>
    public int Aside { get; init; }

    /// <summary>The sign of the result.</summary>
    public int Sign { get; init; }

    /// <summary>+ too large, - too small.</summary>
    public int Range { get; init; }

    public bool ByNothing { get; init; }

    public bool Finished { get; init; }
}

/// <summary>What the math chip does in a clock cycle. The numbers are the values of the two trits in the gates.</summary>
public enum MathPhase
{
    /// <summary>One trit of a multiplication, or the first half of a digit of a division: three times the rest, less the divisor.</summary>
    Work = -4,

    /// <summary>The second half: the divisor comes back if the rest was smaller before.</summary>
    Back = -3,

    /// <summary>To a whole number: was the part behind the point on the other side of 0?</summary>
    Look = -1,

    Idle = 0,

    /// <summary>The two numbers are taken apart.</summary>
    Load = 1,

    /// <summary>The number with the smaller exponent moves to the right.</summary>
    Align = 2,

    /// <summary>To a whole number: the part behind the point falls out.</summary>
    Shift = 3,

    Sum = 4,

    /// <summary>The first trit that is not 0 moves to its place, and the exponent follows.</summary>
    Pack = -2,
}
