namespace TernarySim.Hardware.Chips;

/// <summary>
/// Moves the state of a chip that does something by itself between the circuit and the computer object, so that a sleeping processor can sleep on
/// without every clock cycle being computed.
/// </summary>
internal interface IDeviceTransfer
{
    /// <summary>The chip's wire to the interrupt controller.</summary>
    int Line { get; }

    /// <summary>Something goes on in the chip: idle cycles change its state.</summary>
    bool IsBusy { get; }

    /// <summary>The chip will raise its interrupt line without any help from the processor.</summary>
    bool WillAsk { get; }

    /// <summary>The chip moves data over the wires of the board by itself, or is about to. Then every cycle has to be computed.</summary>
    bool MovesMemory => false;

    /// <summary>The interrupt line is up.</summary>
    bool Asks { get; }

    /// <summary>What the device of the computer object says, after a <see cref="Store"/>.</summary>
    long CyclesUntilEvent { get; }

    /// <summary>From the computer object into the chip.</summary>
    void Load();

    /// <summary>From the chip into the computer object. Sets the level of the interrupt line there too.</summary>
    void Store();

    /// <summary>Lets this many cycles pass, in the computer object and in the chip. Only after a <see cref="Store"/>.</summary>
    void Skip(long cycles);
}
