using TernarySim.Circuits;

namespace TernarySim.Hardware.Chips;

/// <summary>The chips whose insides are simulated by behaviour, not by gates. The matching behaviours are in ChipBehaviors.cs.</summary>
internal static class MacroChips
{
    /// <summary>U4, U5 and U6.</summary>
    public static readonly MacroDef Ram = new MacroDef("RamBank", PinTexts.Describe("RamBank",
    [
        new PortDef("ROW", PortDirection.In, 12, NetRole.Address),
        new PortDef("SELECT", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("READ", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("WRITE", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("D", PortDirection.In, 9),
        new PortDef("Q", PortDirection.Out, 9, NetRole.Data, false, true),
    ]), ["WRITE", "D"])
    {
        Title = "RAM bank, 531,441 trytes",
        Summary = "A third of the main memory: all trytes whose address has the same lowest trit.",
        Doc = "Twelve row trits select one of 3^12 = 531,441 trytes. The three banks together hold 1,594,323 trytes, which is as much information as 2.8 million bytes.\n\n"
            + "The bank answers on Q while SELECT and READ are +. It stores D when the clock rises while SELECT and WRITE are +. Input and output have separate pins, so the data never has to turn around inside the memory path.\n\n"
            + "The cells themselves are simulated as an array of numbers, not as transistors: 14 million of them would hide everything else.",
    };

    /// <summary>U20, U21 and U22.</summary>
    public static readonly MacroDef UpperRam = new MacroDef("UpperRamBank", PinTexts.Describe("UpperRamBank",
    [
        new PortDef("ROW", PortDirection.In, 13, NetRole.Address),
        new PortDef("SELECT", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("READ", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("WRITE", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("D", PortDirection.In, 9),
        new PortDef("Q", PortDirection.Out, 9, NetRole.Data, false, true),
    ]), ["WRITE", "D"])
    {
        Title = "Upper RAM bank, 1,594,323 trytes",
        Summary = "A third of the upper RAM: all its trytes whose address has the same lowest trit.",
        Doc = "Thirteen row trits select one of 3^13 = 1,594,323 trytes, three times as many as in a bank of the first RAM: one more address wire makes a chip three times as large. "
            + "The three banks together hold 4,782,969 trytes, the addresses from 2,391,485 to 7,174,453.\n\n"
            + "The pins and the timing are those of the banks U4 to U6. What makes programs slower here is the processor: its small caches keep only addresses whose trits 14 to 17 are 0, so with them every access to the upper RAM goes over the bus. The large caches keep it like the RAM.\n\n"
            + "The cells themselves are simulated as an array of numbers, not as transistors.",
    };

    /// <summary>U7.</summary>
    public static readonly MacroDef Rom = new MacroDef("Rom", PinTexts.Describe("Rom",
    [
        new PortDef("ROW0", PortDirection.In, 8, NetRole.Address),
        new PortDef("ROW1", PortDirection.In, 8, NetRole.Address),
        new PortDef("ROW2", PortDirection.In, 8, NetRole.Address),
        new PortDef("SELECT", PortDirection.In, 3, NetRole.Control, true),
        new PortDef("READ", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("Q0", PortDirection.Out, 9, NetRole.Data, false, true),
        new PortDef("Q1", PortDirection.Out, 9, NetRole.Data, false, true),
        new PortDef("Q2", PortDirection.Out, 9, NetRole.Data, false, true),
    ]))
    {
        Title = "ROM, 19,683 trytes",
        Summary = "Holds the BIOS, the first program that runs after power on.",
        Doc = "The contents are fixed when the chip is made and stay without power. It is split into three banks like the RAM, so instructions of any length can be read in one go.\n\n"
            + "It has no write input, so a write to these addresses changes nothing. The processor starts at the centre of this chip, at address -1,594,323.",
    };

    /// <summary>U8.</summary>
    public static readonly MacroDef Video = new MacroDef("VideoController", PinTexts.Describe("VideoController",
    [
        new PortDef("ROW0", PortDirection.In, 10, NetRole.Address),
        new PortDef("ROW1", PortDirection.In, 10, NetRole.Address),
        new PortDef("ROW2", PortDirection.In, 10, NetRole.Address),
        new PortDef("BANK_SELECT", PortDirection.In, 3, NetRole.Control, true),
        new PortDef("READ", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("WRITE", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("BANK_D", PortDirection.In, 27),
        new PortDef("Q0", PortDirection.Out, 9, NetRole.Data, false, true),
        new PortDef("Q1", PortDirection.Out, 9, NetRole.Data, false, true),
        new PortDef("Q2", PortDirection.Out, 9, NetRole.Data, false, true),
        .. PortPins("SELECT"),
        new PortDef("RED", PortDirection.Out, 3),
        new PortDef("GREEN", PortDirection.Out, 3),
        new PortDef("BLUE", PortDirection.Out, 3),
        new PortDef("SYNC", PortDirection.Out, 1, NetRole.Control),
    ]), ["WRITE", "BANK_D", "D"])
    {
        Title = "Video controller",
        Summary = "177,147 trytes of video memory and the circuit that turns them into a picture.",
        Doc = "The processor sees two things here: memory, reached through the memory controller like RAM, and nine ports for the mode, the cursor and the palette.\n\n"
            + "One trit per colour is enough for the 27 text colours: off, half and full. A binary display adapter of the 1980s needed a fourth wire, \"intensity\", and still had only 16. "
            + "The palette and the pictures use three trits per colour, 27 steps each, so every colour has three wires to the monitor.\n\n"
            + "The beam draws 525 lines in 83,349 clock cycles, about 60 pictures per second, and the four monitor wires carry what it sends in the present cycle. "
            + "SYNC says all about time on a single wire: 0 while the picture is drawn, - in the pause at the end of a line, + in the pause at the end of a picture.\n\n"
            + "Simplified: the chip is computed as a whole, not from gates, and several dots go by in one clock cycle, five or six in text, of which the wires show the first. The view \"Video signals\" shows all of them.",
    };

    // U11, keyboard and mouse, is made of gates since 2026-12-26: InputChip.cs.
    // U12, the disk controller, is made of gates since 2026-12-26: DiskChip.cs.
    // U13, the host bridge, is made of gates since 2026-12-26: HostChip.cs.

    // U14, sound and system, is made of gates since 2026-12-26: SystemChip.cs and VoiceChip.cs.

    /// <summary>The pins every chip with ports has, after its select inputs.</summary>
    private static IEnumerable<PortDef> PortPins(params string[] selects)
    {
        foreach (string select in selects)
        {
            yield return new PortDef(select, PortDirection.In, 1, NetRole.Control, true);
        }
        yield return new PortDef("REG", PortDirection.In, 2, NetRole.Address);
        yield return new PortDef("RW", PortDirection.In, 1, NetRole.Control);
        yield return new PortDef("READY", PortDirection.In, 1, NetRole.Control, true);
        yield return new PortDef("D", PortDirection.InOut, 18, NetRole.Data, false, true);
    }
}
