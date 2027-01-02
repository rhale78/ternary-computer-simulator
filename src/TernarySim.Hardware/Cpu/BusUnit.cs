using TernarySim.Circuits;

namespace TernarySim.Hardware.Cpu;

/// <summary>Shares the one external bus between Fetch and Memory.</summary>
internal static class BusUnit
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    private static readonly Lazy<ModuleDef> LendingModule = new(CreateLending);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("BusUnit")
        {
            PinDocs = PinTexts.Of("BusUnit"),
            Title = "Bus unit",
            Summary = "Lets Memory and Fetch take turns on the pins.",
            Doc = "There is one bus, but two stages want it. Memory goes first, because its instruction is older and everything waits for it. A fetch that has already begun is finished, though: "
                + "IN_FLIGHT remembers that, and the address, direction and size stay the same until READY.\n\n"
                + "RW tells memory everything in one trit: + read, 0 nothing, - write. Only while writing do the drivers put data on the bus; at all other times they let go of it, so that memory can answer on the same 27 wires.\n\n"
                + "When the page guard refuses an access, ALLOWED is -. The bus belongs to Memory in that cycle, too, but RW stays 0.\n\n"
                + "The part `lending` gives the bus to another chip. While LENT is +, A, RW and SIZE let go of their wires, and neither Memory nor Fetch gets the bus. "
                + "The rest of the processor notices nothing of it, as long as the caches have what it needs.\n\n"
                + "STOP is the wish of the debug connector that everything stands still. Nobody else gets the bus then, and when STOPPED is + the wires are free for the connector. SPACE stays at +, for memory, which is all that another chip may use.",
        };
        Sig fetch = b.Input("FETCH", 1, NetRole.Control, true);
        Sig fetchAddress = b.Input("FETCH_ADDRESS", 18, NetRole.Address);
        Sig access = b.Input("ACCESS", 1, NetRole.Control);
        Sig size = b.Input("DATA_SIZE", 1, NetRole.Control);
        Sig triple = b.Input("TRIPLE", 1, NetRole.Control, true);
        Sig memory = b.Input("MEMORY", 1, NetRole.Control, true);
        Sig address = b.Input("DATA_ADDRESS", 18, NetRole.Address);
        Sig store = b.Input("STORE", 18);
        // 2026-12-26: a refused access no longer looks to Fetch as if Memory wanted nothing. The bus belongs to Memory for that cycle and stays idle, so
        // the address pins need not wait for the page guard. Fetch may not begin in that cycle anyway.
        Sig allowed = b.Input("ALLOWED", 1, NetRole.Control, true);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        // 2026-12-31: LENT came from the pipeline control, which emptied the pipeline first. Now only the bus is asked.
        // Sig lent = b.Input("LENT", 1, NetRole.Control, true);
        Sig request = b.Input("HOLD", 1, NetRole.Control, true);
        Sig stop = b.Input("STOP", 1, NetRole.Control, true);
        Sig stopped = b.Input("STOPPED", 1, NetRole.Control, true);
        Sig memoryWaits = b.Input("MEMORY_WAITS", 1, NetRole.Control, true);
        Sig bus = b.InOut("D", 27);

        Sig inFlight = b.Wire("in_flight_now", 1, NetRole.Control, true);
        Sig wanted = b.Not("data_wanted", b.Gate(Gates.IsZero, "no_data", access));
        Sig granted = b.Wire("data_has_bus", 1, NetRole.Control, true);
        Sig lent = b.Add(LendingModule.Value, "lending", ("HOLD", request), ("STOP", stop), ("IN_FLIGHT", inFlight), ("GRANTED", granted), ("MEMORY_WAITS", memoryWaits))["LENT"];
        Sig grantData = b.And("grant_data", wanted, b.Gate(Gates.Nor2, "bus_free", inFlight, lent));
        Sig startFetch = b.And("start_fetch", fetch, b.Gate(Gates.Nor2, "nobody_else", wanted, lent));
        b.Drive(granted, grantData);
        Sig grantFetch = b.Or("grant_fetch", inFlight, startFetch);
        Sig fetchDone = b.And("fetch_done", grantFetch, ready);
        b.Drive(inFlight, b.Reg("in_flight", b.And("fetch_goes_on", grantFetch, b.Not("not_ready", ready)), resetTo: -1));

        Sig fetchRead = b.Gate(Gates.Max, "fetch_read", grantFetch, b.Const(0, 1));
        Sig direction = b.Pick("direction", grantData, fetchRead, b.Gate(Gates.Gate0, "allowed_access", allowed, access));
        Sig dataSize = b.Pick("data_size", triple, size, b.Const(1, 1));
        b.DriveBus("drivers", bus, b.Gate(Gates.Nti, "writes", direction), b.Widen(store, 27));
        // 2026-12-24: the selector alone was too weak for all chips on the board. Pins get amplifiers.
        // b.Output("A", b.Pick("address", grantData, fetchAddress, address), NetRole.Address);
        // 2026-12-25: drivers that can let go instead of plain amplifiers, because the block mover U19 uses the same wires.
        // b.Output("A", b.Gate(Gates.Buf, "address_pins", b.Pick("address", grantData, fetchAddress, address)), NetRole.Address);
        // b.Output("RW", direction, NetRole.Control);
        // b.Output("SIZE", b.Pick("size", grantData, b.Const(1, 1), dataSize), NetRole.Control);
        Sig mine = b.Gate(Gates.Nor2, "mine", lent, stopped);
        Sig addressPins = b.Wire("a", 18, NetRole.Address);
        Sig directionPin = b.Wire("rw", 1, NetRole.Control);
        Sig sizePin = b.Wire("size_out", 1, NetRole.Control);
        Sig grantAddress = b.Gate(Gates.Buf, "grant_amplifiers", Sig.Repeat(grantData, 3));
        Sig chosen = b.Pick("address", Sig.Concat(Sig.Repeat(grantAddress[0], 6), Sig.Repeat(grantAddress[1], 6), Sig.Repeat(grantAddress[2], 6)), fetchAddress, address);
        b.DriveBus("address_pins", addressPins, mine, b.Gate(Gates.Buf, "address_amplifier", chosen));
        b.DriveBus("direction_pin", directionPin, mine, b.Gate(Gates.Buf, "direction_amplifier", direction));
        b.DriveBus("size_pin", sizePin, mine, b.Gate(Gates.Buf, "size_amplifier", b.Pick("size", grantData, b.Const(1, 1), dataSize)));
        b.Output("A", addressPins, NetRole.Address, triState: true);
        b.Output("RW", directionPin, NetRole.Control, triState: true);
        b.Output("SIZE", sizePin, NetRole.Control, triState: true);
        b.Output("SPACE", b.Or("space", b.Not("not_data", grantData), memory), NetRole.Control, true);
        // 2026-12-31: a load that the data cache misses reads three trytes like a fetch, so nobody outside could tell them apart.
        b.Output("CODE", grantFetch, NetRole.Control, true);
        b.Output("FETCH_DONE", fetchDone, NetRole.Control, true);
        b.Output("DATA_DONE", b.And("data_done", grantData, ready, allowed), NetRole.Control, true);
        b.Output("IN_FLIGHT", inFlight, NetRole.Control, true);
        b.Output("LENT", lent, NetRole.Control, true);
        b.Output("DATA", bus, NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreateLending()
    {
        ModuleBuilder b = new ModuleBuilder("BusLending")
        {
            PinDocs = PinTexts.Of("BusLending"),
            Title = "Lending the bus",
            Summary = "Decides in which cycles another chip has the bus.",
            Doc = "HOLD is the request of another chip. As soon as no transaction is under way, LENT turns to + and stays so until the request ends. Nobody in the processor is asked, and if Fetch or Memory wants the bus in the same cycle, the other chip goes first.\n\n"
                + "Two things count as under way: a fetch that waits for its answer (IN_FLIGHT), and an access of Memory that has begun and is not done. The flip-flop `open` remembers the second. SWP reads and writes, and nobody may come in between.\n\n"
                + "With STOP at + nobody gets the bus any more, but who has it may finish: that is what the second flip-flop is for.",
        };
        b.ShareClock();
        Sig request = b.Input("HOLD", 1, NetRole.Control, true);
        Sig stop = b.Input("STOP", 1, NetRole.Control, true);
        Sig inFlight = b.Input("IN_FLIGHT", 1, NetRole.Control, true);
        Sig granted = b.Input("GRANTED", 1, NetRole.Control, true);
        Sig memoryWaits = b.Input("MEMORY_WAITS", 1, NetRole.Control, true);
        Sig lentBefore = b.Wire("lent_before", 1, NetRole.Control, true);
        Sig open = b.Wire("open_now", 1, NetRole.Control, true);
        Sig lent = b.And("lent", request, b.Gate(Gates.Nor2, "nothing_under_way", inFlight, open), b.Or("may_lend", lentBefore, b.Not("no_stop", stop)));
        b.Drive(lentBefore, b.Reg("lent_register", lent, resetTo: -1));
        b.Drive(open, b.Reg("open", b.And("not_done", memoryWaits, b.Or("begun", open, granted)), resetTo: -1));
        b.Output("LENT", lent, NetRole.Control, true);
        return b.Build();
    }
}
