using TernarySim.Toolchain;
using TernarySim.Toolchain.Formats;

namespace TernarySim.SystemImage.Bare;

/// <summary>Trytes that belong at one place of the memory.</summary>
public sealed record BarePiece(int Address, short[] Trytes);

/// <summary>Machine code that runs without TernDOS, ready to be put into empty memory.</summary>
public sealed record BareProgram
{
    /// <summary>Where a program goes when nobody says otherwise: a number that is easy to read, with room for the stack below it.</summary>
    public const int UsualAddress = 1000;

    public required string Name { get; init; }

    public required IReadOnlyList<BarePiece> Pieces { get; init; }

    /// <summary>The lowest address of the program in RAM.</summary>
    public required int Base { get; init; }

    /// <summary>From <see cref="Base"/> to its end in RAM, with memory that is only reserved.</summary>
    public required int Size { get; init; }

    public required int Start { get; init; }

    /// <summary>SP at the start. The stack grows down from here, away from the program.</summary>
    public int Stack => Base;

    /// <summary>Names and lines, counted from <see cref="Base"/>.</summary>
    public required SymbolFile Symbols { get; init; }

    /// <summary>What the user wrote. Null for a program that was already translated.</summary>
    public SourceText? Source { get; init; }

    public IReadOnlyList<Diagnostic> Messages { get; init; } = [];
}

/// <summary>The text cannot become a program. The messages say where and why.</summary>
public sealed class BareProgramException(IReadOnlyList<Diagnostic> messages) : Exception(messages.Count > 0 ? messages[0].Message : "This is not a program.")
{
    public BareProgramException(string message)
        : this([new Diagnostic("", 0, message, true)])
    {
    }

    public IReadOnlyList<Diagnostic> Messages { get; } = messages;
}
