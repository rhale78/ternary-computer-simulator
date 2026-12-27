using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;

namespace TernarySim.Hardware.Chips;

/// <summary>What U12, U16 and U19 have in common: the part that asks for the bus and passes on the requests of others, and the drivers of a chip that moves blocks.</summary>
internal static class BusMasterChip
{
    /// <summary>2026-12-26: until then U19 had it for itself.</summary>
    public static readonly Lazy<ModuleDef> Master = new(CreateMaster);

    /// <summary>For the chips that move three trytes at a time in one direction, U12 and U16.</summary>
    public static readonly Lazy<ModuleDef> Pins = new(CreatePins);

    private const int Word = 18;
    private const int Lanes = 27;

    private static ModuleDef CreateMaster()
    {
        ModuleBuilder b = new ModuleBuilder("BusMaster")
        {
            Title = "Bus master",
            Summary = "Asks for the bus, takes it, and gives it back after 27 moves. Passes on the requests of others.",
            Doc = "WANTS is HOLD, the request. When HLDA says that the bus is free, OWNS is set with the next clock edge. So one cycle lies between the two in which nobody drives the address.\n\n"
                + "One counter of three trits does two jobs. It runs from -13 to 13 over the moves of a burst, and then over the 27 cycles of the pause. After 13 comes -13 by itself, because the carry has nowhere to go. "
                + "The pause counts only cycles in which the processor has the bus. LENT is +, and the counter stands still, while anybody else has it.\n\n"
                + "**The chain.** HOLD_IN is the request of the neighbour that goes first. Both requests leave on HOLD_OUT as one, towards the processor. The answer comes back on HLDA_IN, and it is passed on only while this chip does not have the bus: a burst that has begun ends first. "
                + "The chip itself takes the bus only while the neighbour does not ask. In this way any number of chips can stand in a row, and the order in the row is the order of who goes first.",
        };
        b.BufferReset();
        Sig start = b.Input("START", 1, NetRole.Control, true);
        Sig asks = b.Input("ASKS", 1, NetRole.Control, true);
        Sig busy = b.Input("BUSY", 1, NetRole.Control, true);
        Sig moved = b.Input("MOVED", 1, NetRole.Control, true);
        Sig allDone = b.Input("ALL_DONE", 1, NetRole.Control, true);
        Sig lent = b.Input("LENT", 1, NetRole.Control, true);
        Sig holdIn = b.Input("HOLD_IN", 1, NetRole.Control, true);
        Sig acknowledged = b.Input("HLDA_IN", 1, NetRole.Control, true);
        Sig wants = b.Wire("wants_now", 1, NetRole.Control, true);
        Sig owns = b.Wire("owns_now", 1, NetRole.Control, true);
        Sig beat = b.Wire("beat_now", 3);
        Sig rests = b.And("rests", busy, b.Not("not_wanted", wants), b.Not("not_lent", lent));
        Sig next = b.Add(Wiring.Incrementer(3), "add_one", ("A", beat))["S"];
        b.Drive(beat, b.Reg("beat", b.Pick("next_beat", start, next, b.Const(-13, 3)), b.Or("counts", start, moved, rests), resetTo: -1));
        Sig ones = b.Gate(Gates.IsPlus, "is_plus", beat);
        Sig full = b.And("is_13", ones[0], ones[1], ones[2]);
        Sig goesOn = b.Gate(Gates.Nand2, "burst_goes_on", moved, b.Or("last_of_burst", full, allDone));
        b.Drive(wants, b.Reg("wants", b.Or("next_wants", asks, b.And("still_wants", wants, goesOn)), resetTo: -1));
        Sig granted = b.And("granted", wants, acknowledged, b.Not("nobody_else", holdIn));
        b.Drive(owns, b.Reg("owns", b.And("next_owns", goesOn, b.Or("has_it", owns, granted)), resetTo: -1));
        b.Output("OWNS", owns, NetRole.Control, true);
        b.Output("BEAT", beat, NetRole.Address);
        b.Output("LAST_BEAT", full, NetRole.Control, true);
        b.Output("PAUSE_OVER", b.And("pause_over", rests, full), NetRole.Control, true);
        b.Output("HOLD_OUT", b.Or("hold", wants, holdIn), NetRole.Control, true);
        b.Output("HLDA_OUT", b.And("passed_on", acknowledged, holdIn, b.Not("not_mine", owns)), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreatePins()
    {
        ModuleBuilder b = new ModuleBuilder("BurstPins")
        {
            Title = "Bus pins",
            Summary = "Puts address, direction, size and data on the bus while the chip owns it.",
            Doc = "All other chips let go of these wires while this one drives them: OWNS begins a cycle after HLDA, and it ends together with the request.\n\n"
                + "INTO_RAM is a yes or no, and turned round it is just what RW needs: - writes, + reads. The data drivers are on only for a write.\n\n"
                + "The processor cannot know what changes in memory. FLUSH tells it to empty its caches with every write.",
        };
        Sig owns = b.Input("OWNS", 1, NetRole.Control, true);
        Sig into = b.Input("INTO_RAM", 1, NetRole.Control, true);
        Sig place = b.Input("ADDRESS", Word, NetRole.Address);
        Sig width = b.Input("WIDTH", 1, NetRole.Control);
        Sig buffer = b.Input("BUFFER", Lanes);
        Sig direction = b.InOut("RW", 1, NetRole.Control);
        Sig bus = b.InOut("D", Lanes);
        Sig address = b.Wire("address_pins", Word, NetRole.Address);
        Sig size = b.Wire("size_pin", 1, NetRole.Control);
        Sig writes = b.And("writes", owns, into);
        b.DriveBus("drive_address", address, owns, place);
        b.DriveBus("drive_direction", direction, owns, b.Not("reads_or_writes", into));
        b.DriveBus("drive_size", size, owns, width);
        b.DriveBus("drive_data", bus, writes, buffer);
        b.Output("A", address, NetRole.Address, triState: true);
        b.Output("SIZE", size, NetRole.Control, triState: true);
        b.Output("FLUSH", writes, NetRole.Control, true);
        return b.Build();
    }
}
