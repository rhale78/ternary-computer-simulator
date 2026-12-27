using TernarySim.Circuits;

namespace TernarySim.Hardware.Cpu;

/// <summary>Shares the one external bus between Fetch and Memory.</summary>
internal static class BusUnit
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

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
                + "While LENT is + another chip has the bus. Then A, RW and SIZE let go of their wires too. SPACE stays at +, for memory, which is all that another chip may use.",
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
        Sig lent = b.Input("LENT", 1, NetRole.Control, true);
        Sig bus = b.InOut("D", 27);

        Sig inFlight = b.Wire("in_flight_now", 1, NetRole.Control, true);
        Sig wanted = b.Not("data_wanted", b.Gate(Gates.IsZero, "no_data", access));
        Sig grantData = b.And("grant_data", wanted, b.Not("bus_free", inFlight));
        Sig startFetch = b.And("start_fetch", fetch, b.Not("no_data_wanted", wanted));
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
        Sig mine = b.Not("mine", lent);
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
        b.Output("FETCH_DONE", fetchDone, NetRole.Control, true);
        b.Output("DATA_DONE", b.And("data_done", grantData, ready, allowed), NetRole.Control, true);
        b.Output("IN_FLIGHT", inFlight, NetRole.Control, true);
        b.Output("DATA", bus, NetRole.Data);
        return b.Build();
    }
}
