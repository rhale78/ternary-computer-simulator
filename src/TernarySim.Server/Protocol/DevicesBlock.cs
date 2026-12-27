namespace TernarySim.Server.Protocol;

// The payload of the devices block, as in web/src/net/protocol.ts. What a value means is said there.

public sealed record InterruptLines(int Pending, int Enable, int Current);

public sealed record TimerRegisters(int Count, int Reload, bool Running);

public sealed record CounterRegisters(int Count, int Reload, int Compare, int Mode, int Out, int In);

public sealed record CounterChip(int Channel, int Ended, CounterRegisters[] List);

public sealed record PinBank(int Levels, int Latch, int Direction, int Changed, int Enable);

/// <param name="Outside">The levels that the browser has put on the 18 pins and on IN of the three counters; null where nothing is connected.</param>
public sealed record PinChip(PinBank[] Banks, int?[] Outside);

public sealed record KeyboardQueue(int Waiting, int Next, int Modifiers);

public sealed record MouseCounters(int Column, int Row, int X, int Y, int Buttons, int Wheel, int Events);

public sealed record BeamPosition(int Line, double Along, int Red, int Green, int Blue, int Sync);

public sealed record VideoRegisters(int Mode, int Start, int Cursor, int Shape, int Border, int PaletteIndex, short[] Palette, BeamPosition Beam);

public sealed record DiskRegisters(int Status, int Sector, int Address, int Count, int Command, int TrytesLeft, int TotalSectors);

public sealed record HostRegisters(int RequestAddress, string? LastOperation, int LastResult);

/// <param name="Milliseconds">Of real time since the start.</param>
/// <param name="Time">Date and time in the registers.</param>
/// <param name="Alarm">Null when it is not armed.</param>
/// <param name="Held">A program is setting the clock.</param>
/// <param name="Rang">The alarm has gone off.</param>
public sealed record ClockReading(long Milliseconds, string Time, string? Alarm = null, bool Held = false, bool Rang = false);

public sealed record SoundRegisters(int Voice, VoiceInfo[] Voices);

public sealed record SystemRegisters(int PostCode, int Random, int Power, int ClockKilohertz);

public sealed record SerialRegisters(int Waiting, int Rate, int Control);

/// <param name="Lengths">Trytes of the received frame in the places -, 0 and +; 0 for a free place.</param>
public sealed record NetworkRegisters(int Station, int Waiting, bool Sending, int Length, int[] Lengths);

/// <summary>What is behind the two sockets at the edge of the machine.</summary>
public sealed record CableState(int Waiting, long Sent, long Received);

/// <param name="Status">+ busy, 0 ready, - refused.</param>
/// <param name="Left">Trytes of the present row that are still to be moved.</param>
/// <param name="Fill">The other side is VALUE and not a second block.</param>
/// <param name="Looks">0 it writes, + it looks for the first tryte that is equal, - for the first that is different.</param>
/// <param name="Found">1 to 3: what the last order looked for is so many trytes before the pointers. 0: nothing found.</param>
/// <param name="HasBus">The processor has lent it the bus.</param>
public sealed record BlockMoverRegisters(
    int Status, int Source, int Destination, int Count, int Rows, int Value, int SourceStep, int DestinationStep, int Left, bool Fill, bool Down, bool HasBus, int Looks, int Found);

/// <summary>The math chip U25. A, B and Result are floats, or whole numbers for the orders that change one into the other.</summary>
/// <param name="Order">1 add, -1 subtract, 2 compare, 3 multiply, -3 divide, 4 whole number to float, -4 float to whole number, -2 the same rounded. 0: none since the reset.</param>
/// <param name="Status">What a program reads there: above 0 busy, below 0 finished, see docs/spec/02-machine.md.</param>
public sealed record MathRegisters(int A, int B, int Result, int Order, int Status);

public sealed record DevicesBlock(
    InterruptLines Interrupts,
    TimerRegisters Timer,
    CounterChip Counters,
    PinChip Pins,
    BlockMoverRegisters BlockMover,
    MathRegisters? Math,
    KeyboardQueue Keyboard,
    MouseCounters Mouse,
    VideoRegisters Video,
    DiskRegisters Disk,
    HostRegisters Host,
    ClockReading Clock,
    SoundRegisters Sound,
    SystemRegisters System,
    SerialRegisters Serial,
    NetworkRegisters Network,
    CableState SerialCable,
    CableState NetworkCable);
