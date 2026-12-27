namespace TernarySim.Circuits;

/// <summary>Runs an expanded design cycle by cycle, whatever the level of detail underneath.</summary>
public interface ICircuitSimulator
{
    Design Design { get; }

    /// <summary>Clock cycles since power on.</summary>
    long Cycle { get; }

    /// <summary>True if any bus had two drivers fighting when the circuit last settled.</summary>
    bool HasConflict { get; }

    /// <summary>Puts every flip-flop at its reset value, or 0 when it has none.</summary>
    void PowerOn();

    /// <summary>Sets a top-level input.</summary>
    void Set(string port, int value);

    /// <summary>Reads a top-level port of up to 18 trits.</summary>
    int Get(string port);

    /// <summary>Level codes of a top-level port, showing floating and conflicting trits.</summary>
    byte[] Levels(string port);

    /// <summary>Level code of one global net.</summary>
    byte LevelOf(int net);

    void CopyLevels(ReadOnlySpan<int> nets, Span<byte> destination);

    int Read(ReadOnlySpan<int> nets);

    /// <summary>Overwrites nets that hold state or come from outside. Call <see cref="Settle"/> afterwards.</summary>
    void Write(ReadOnlySpan<int> nets, int value);

    /// <summary>Reads a register by path.</summary>
    int ReadRegister(string path);

    /// <summary>Loads a register by path.</summary>
    void WriteRegister(string path, int value);

    /// <summary>One full clock cycle: settle, rise, settle.</summary>
    void Step();

    /// <summary>Lets all combinational logic reach its final value.</summary>
    void Settle();

    /// <summary>The clock rises: registers and macros take their inputs.</summary>
    void ClockEdge();
}
