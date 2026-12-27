using TernarySim.Circuits;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Circuits;

/// <summary>What the server needs to know about the inside of a gate or flip-flop.</summary>
public interface ITransistorSource
{
    int CountOf(CellDef cell);

    /// <returns>Null for cells without a transistor circuit.</returns>
    TransistorDto? Describe(CellDef cell);

    /// <returns>Null for cells without a transistor circuit.</returns>
    IFetProbe? CreateProbe(CellDef cell);
}

/// <summary>Works out what happens inside a gate or flip-flop from the levels on its pins.</summary>
public interface IFetProbe
{
    /// <summary>Node count plus device count.</summary>
    int PayloadLength { get; }

    /// <param name="portLevels">Level per port of the cell, in port order.</param>
    /// <param name="phase">Clock phase 0 to 3 as in the protocol. Only flip-flops care.</param>
    /// <param name="destination">Level per node, then 1 for each conducting device.</param>
    void Fill(ReadOnlySpan<byte> portLevels, int phase, Span<byte> destination);
}
