using System.Collections.Concurrent;
using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;

namespace TernarySim.Hardware.Chips;

/// <summary>U3: turns one bus transaction into work for three memory banks and says when it is done.</summary>
internal static class MemoryController
{
    /// <summary>What the two wait switches can express.</summary>
    public const int MaxWaitStates = 8;

    public static readonly Lazy<ModuleDef> Module = new(Create);

    private static readonly Lazy<ModuleDef> SelectModule = new(CreateSelect);
    private static readonly Lazy<ModuleDef> LanesModule = new(CreateLanes);
    private static readonly Lazy<ModuleDef> ReadPathModule = new(CreateReadPath);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("MemoryController")
        {
            PinDocs = PinTexts.Of("MemoryController"),
            Title = "Memory controller",
            Summary = "Finds any three neighbouring trytes in three memory banks, waits for the slow chips and tells the processor when the data is there.",
            Doc = "The processor may ask for one, two or three trytes at any address. A binary machine makes that hard: with two or four banks, "
                + "some addresses are \"misaligned\" and cost a second trip. Here it is always one trip, and the reason is a small piece of arithmetic.\n\n"
                + "Write the address as 3 · row + t. In balanced ternary t is simply the lowest trit, -1, 0 or +1, and row is all the other trits. "
                + "There is one bank for each value of t. The trytes at A, A+1 and A+2 have three different lowest trits, so they always lie in three different banks and can all move at once.\n\n"
                + "Two things remain to be done, and one trit controls both:\n\n"
                + "- **Row.** Where the lowest trit wraps from + to -, the row goes up by one. One adder prepares row + 1, and each bank takes one or the other.\n"
                + "- **Lane.** The first tryte must appear on the first nine data wires, whichever bank it came from. Three pieces can be rotated in exactly three ways, so a single row of three-way selectors is enough.\n\n"
                + "The memory map is read off the address just as directly: trit 13 says ROM (-), RAM (0) or video memory (+). "
                + "Each region is centred on its own address, so no subtraction is needed to find the place inside a chip.",
        };
        b.ShareClock(oneInput: true);
        Sig address = b.Input("A", 18, NetRole.Address);
        // 2026-12-26: one reader on the wire that all chips share, not two.
        Sig direction = b.Gate(Gates.Buf, "direction_amplifier", b.Input("RW", 1, NetRole.Control));
        Sig size = b.Input("SIZE", 1, NetRole.Control);
        Sig space = b.Input("SPACE", 1, NetRole.Control, true);
        Sig waits = b.Input("WAITS", 2, NetRole.Control);
        Sig fromBanks = b.Input("FROM_BANKS", 27);
        Sig bus = b.InOut("D", 27);

        Sig request = b.Not("request", b.Gate(Gates.IsZero, "no_request", direction));
        Sig ready = b.Add(WaitCounter.Module.Value, "wait_counter", ("REQUEST", request), ("WAITS", waits))["READY"];
        Sig memory = b.And("memory_request", request, space);
        Sig reads = b.And("reads", memory, b.Gate(Gates.IsPlus, "is_read", direction));
        Sig writes = b.And("writes", memory, b.Gate(Gates.Nti, "is_write", direction), ready);

        // 2026-12-26: one reader on each address wire, too, since U25 has made the data bus a little slower.
        ModuleInstance place = b.Add(BankLocator.Module.Value, "locator", ("A", Sig.Concat(address[0], b.Gate(Gates.Buf, "address_amplifier", address[1..18]))));
        Sig lane = place["LANE"];
        // 2026-12-25: the data has time, the choice of the bank has not. One amplifier takes the slower readers off the lowest address wire.
        Sig dataLane = b.Gate(Gates.Buf, "lane_amplifier", lane);
        Sig lanes = b.Add(LanesModule.Value, "lanes", ("SIZE", size), ("ENABLE", memory))["NEEDS"];
        Sig banks = b.Add(LaneRotator.ToBanks(1), "needs", ("LANE", lane), ("D", lanes))["Q"];
        ModuleInstance select = b.Add(SelectModule.Value, "regions",
            ("ROW0", place["ROW0"]), ("ROW1", place["ROW1"]), ("ROW2", place["ROW2"]), ("NEEDS", banks));

        b.Add(ReadPathModule.Value, "read_path", ("FROM_BANKS", fromBanks), ("LANE", dataLane), ("NEEDS", lanes), ("READS", reads), ("D", bus));
        // 2026-12-26: one reader for each trit of the data bus, which all chips share.
        Sig toBanks = b.Add(LaneRotator.ToBanks(9), "write_path", ("LANE", dataLane), ("D", b.Gate(Gates.Buf, "data_amplifier", bus)))["Q"];

        for (int i = 0; i < 3; i++)
        {
            b.Output("ROW" + i, place["ROW" + i][0..13], NetRole.Address);
        }
        b.Output("TO_BANKS", toBanks, NetRole.Data);
        b.Output("RAM", select["RAM"], NetRole.Control, true);
        b.Output("ROM", select["ROM"], NetRole.Control, true);
        b.Output("VIDEO", select["VIDEO"], NetRole.Control, true);
        b.Output("UPPER", select["UPPER"], NetRole.Control, true);
        b.Output("READ", reads, NetRole.Control, true);
        b.Output("WRITE", writes, NetRole.Control, true);
        b.Output("READY", ready, NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateLanes()
    {
        ModuleBuilder b = new ModuleBuilder("LaneNeeds")
        {
            Title = "Lanes in use",
            Summary = "Turns the size into one yes or no for each of the three data lanes.",
            Doc = "SIZE is - for a tryte, 0 for a word and + for three trytes. The first lane is always in use, the second unless SIZE is -, the third only if SIZE is +. "
                + "So one gate per lane reads a three-way size from one wire.",
        };
        Sig size = b.Input("SIZE", 1, NetRole.Control);
        Sig enable = b.Input("ENABLE", 1, NetRole.Control, true);
        Sig second = b.And("second", enable, b.Not("two_or_more", b.Gate(Gates.Nti, "only_one", size)));
        Sig third = b.And("third", enable, b.Gate(Gates.IsPlus, "all_three", size));
        b.Output("NEEDS", Sig.Concat(b.Gate(Gates.Buf, "first", enable), second, third), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateSelect()
    {
        ModuleBuilder b = new ModuleBuilder("RegionSelects")
        {
            Title = "Region select, three banks",
            Summary = "Wakes the memory chips that hold the wanted trytes.",
            Doc = "Every bank decides for itself, because three trytes in a row can straddle the end of a region: the first may be the last tryte of RAM and the next two may be nowhere. "
                + "A tryte that belongs to no region wakes no chip. Nothing drives those wires then, the resistors pull them to 0 V, and so an empty address reads as 0.",
        };
        Sig needs = b.Input("NEEDS", 3, NetRole.Control, true);
        List<Sig> ram = new List<Sig>();
        List<Sig> rom = new List<Sig>();
        List<Sig> video = new List<Sig>();
        List<Sig> upper = new List<Sig>();
        for (int i = 0; i < 3; i++)
        {
            Sig row = b.Input("ROW" + i, 17, NetRole.Address);
            ModuleInstance region = b.Add(RegionSelect.Module.Value, "region_" + BankLocator.BankNames[i], ("ROW", row), ("ENABLE", needs[i]));
            ram.Add(region["RAM"]);
            rom.Add(region["ROM"]);
            video.Add(region["VIDEO"]);
            upper.Add(region["UPPER"]);
        }
        b.Output("RAM", Sig.Concat(ram), NetRole.Control, true);
        b.Output("ROM", Sig.Concat(rom), NetRole.Control, true);
        b.Output("VIDEO", Sig.Concat(video), NetRole.Control, true);
        b.Output("UPPER", Sig.Concat(upper), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateReadPath()
    {
        ModuleBuilder b = new ModuleBuilder("ReadPath")
        {
            Title = "Read path",
            Summary = "Puts the trytes from the banks in order and drives them onto the data bus.",
            Doc = "After the rotation the first tryte is on lane 0, whichever bank it came from. The bus drivers let go of the wires except during a read, because on a write the processor drives them. "
                + "Lanes that were not asked for stay undriven.\n\n"
                + "The amplifier in the middle only makes the levels strong again. The selectors of the rotation pass a level on without adding any strength, and the data bus leads to every chip on the board.",
        };
        Sig fromBanks = b.Input("FROM_BANKS", 27);
        Sig lane = b.Input("LANE", 1, NetRole.Address);
        Sig needs = b.Input("NEEDS", 3, NetRole.Control, true);
        Sig reads = b.Input("READS", 1, NetRole.Control, true);
        Sig bus = b.InOut("D", 27);
        // 2026-12-25: amplified, because U17 and U18 made the data bus heavier and the selectors before it have no strength of their own.
        Sig ordered = b.Gate(Gates.Buf, "amplifier", b.Add(LaneRotator.ToLanes(9), "to_lanes", ("LANE", lane), ("D", fromBanks))["Q"]);
        for (int i = 0; i < 3; i++)
        {
            Sig drive = b.And("drive" + i, reads, needs[i]);
            b.DriveBus("lane" + i, bus[(9 * i)..((9 * i) + 9)], drive, ordered[(9 * i)..((9 * i) + 9)]);
        }
        return b.Build();
    }
}

/// <summary>Splits an address into the rows of the three banks.</summary>
internal static class BankLocator
{
    public static readonly string[] BankNames = ["minus", "zero", "plus"];

    public static readonly Lazy<ModuleDef> Module = new(Create);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("BankLocator")
        {
            Title = "Bank locator",
            Summary = "Works out the row each bank has to open for the trytes at A, A+1 and A+2.",
            Doc = "ROW0, ROW1 and ROW2 belong to the banks for lowest trit -, 0 and +. Counting up from the first tryte, the banks come round in the order -, 0, +, and only the step from + back to - carries into the row:\n\n"
                + "| lowest trit of A | bank - | bank 0 | bank + |\n|---|---|---|---|\n| - | row | row | row |\n| 0 | row + 1 | row | row |\n| + | row + 1 | row + 1 | row |\n\n"
                + "Bank + never needs the higher row, so it needs no selector at all. The single incrementer is shared by the other two.",
        };
        Sig address = b.Input("A", 18, NetRole.Address);
        Sig lane = b.Named("lane", address[0], NetRole.Address);
        Sig row = b.Named("row", address[1..18], NetRole.Address);
        Sig next = b.Named("next_row", b.Add(Wiring.Incrementer(17), "add_one", ("A", row))["S"], NetRole.Address);
        Sig lanes = b.Amplify("lane_amplifiers", lane, 2);
        b.Output("ROW0", b.Gate(Gates.Mux3, "row_minus", lanes[0], row, next, next), NetRole.Address);
        b.Output("ROW1", b.Gate(Gates.Mux3, "row_zero", lanes[1], row, row, next), NetRole.Address);
        b.Output("ROW2", row, NetRole.Address);
        b.Output("LANE", lane, NetRole.Address);
        return b.Build();
    }
}

/// <summary>Finds out which memory region a row belongs to.</summary>
internal static class RegionSelect
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("RegionSelect")
        {
            Title = "Region select",
            Summary = "Two trits of the address choose between RAM, ROM, video memory and the upper RAM.",
            Doc = "Address trits 15 to 17 must be 0. Trit 14 is + in the upper RAM and 0 in the rest of the map, where trit 13 then selects ROM (-), RAM (0) or video memory (+): a three-way decision on one wire. Where trit 14 is -, there is nothing.\n\n"
                + "Both blocks of RAM fill their regions completely. The ROM has 3^9 trytes, so trits 9 to 12 must be 0 as well, and video memory has 3^11, so trits 11 and 12 must be 0. "
                + "Because the regions are centred, \"these trits are 0\" already means \"at most this far from the centre, on either side\".",
        };
        // Row trit k is address trit k + 1.
        Sig row = b.Input("ROW", 17, NetRole.Address);
        Sig enable = b.Input("ENABLE", 1, NetRole.Control, true);
        Sig region = b.Named("region", row[12], NetRole.Address);
        Sig top = b.Gate(Gates.IsZero, "top_zero", row[13..17]);
        // 2026-12-26: trit 14 had to be 0 as well, before there was memory where it is +.
        Sig reachable = b.And("reachable", enable, top[1], top[2], top[3]);
        Sig inMap = b.And("in_map", reachable, top[0]);
        Sig inner = b.Gate(Gates.IsZero, "inner_zero", row[8..12]);
        Sig fitsVideo = b.And("fits_video", inner[2], inner[3]);
        Sig fitsRom = b.And("fits_rom", inner[0], inner[1], fitsVideo);
        b.Output("RAM", b.And("ram", inMap, b.Gate(Gates.IsZero, "is_ram", region)), NetRole.Control, true);
        b.Output("ROM", b.And("rom", inMap, b.Gate(Gates.Nti, "is_rom", region), fitsRom), NetRole.Control, true);
        b.Output("VIDEO", b.And("video", inMap, b.Gate(Gates.IsPlus, "is_video", region), fitsVideo), NetRole.Control, true);
        b.Output("UPPER", b.And("upper", reachable, b.Gate(Gates.IsPlus, "is_upper", row[13])), NetRole.Control, true);
        return b.Build();
    }
}

/// <summary>Counts the wait states of a transaction.</summary>
internal static class WaitCounter
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("WaitCounter")
        {
            Title = "Wait-state counter",
            Summary = "Gives slow memory chips the time they need, then answers READY.",
            Doc = "A memory chip needs a moment to find a row. The processor holds its address and waits until READY is +. "
                + "Two three-position switches on the board set the number of extra cycles: two trits have exactly nine settings, -4 to 4, which stand for 0 to 8 cycles.\n\n"
                + "The counter rests at -4. While a request is waiting it goes up by one per cycle, and when it equals the switches the transaction is complete.",
        };
        Sig request = b.Input("REQUEST", 1, NetRole.Control, true);
        Sig waits = b.Input("WAITS", 2, NetRole.Control);
        Sig count = b.Wire("count", 2);
        Sig same = b.Gate(Gates.Same, "same", count, waits);
        Sig ready = b.And("ready", request, same[0], same[1]);
        Sig next = b.Add(Wiring.Incrementer(2), "add_one", ("A", count))["S"];
        Sig goesOn = b.And("goes_on", request, b.Not("not_ready", ready));
        b.Drive(count, b.Reg("value", b.Pick("next", goesOn, b.Const(-4, 2), next), resetTo: -1));
        b.Output("READY", ready, NetRole.Control, true);
        b.Output("COUNT", count);
        return b.Build();
    }
}

/// <summary>Rotates three equal pieces between lane order and bank order.</summary>
internal static class LaneRotator
{
    private static readonly ConcurrentDictionary<int, ModuleDef> Banks = new();
    private static readonly ConcurrentDictionary<int, ModuleDef> Lanes = new();

    /// <summary>Lane k goes to the bank for the lowest trit of A + k.</summary>
    public static ModuleDef ToBanks(int width)
    {
        return Banks.GetOrAdd(width, (int w) => Create(w, true));
    }

    public static ModuleDef ToLanes(int width)
    {
        return Lanes.GetOrAdd(width, (int w) => Create(w, false));
    }

    private static ModuleDef Create(int width, bool toBanks)
    {
        ModuleBuilder b = new ModuleBuilder((toBanks ? "BoardLanesToBanks" : "BoardBanksToLanes") + width)
        {
            Title = toBanks ? "Lane to bank rotation" : "Bank to lane rotation",
            Summary = "Rotates three pieces by 0, 1 or 2 places, as the lowest address trit says.",
            Doc = "One three-way selector per trit does the whole job, controlled directly by an address trit. No decoder is needed. "
                + "A binary machine with four byte lanes needs two layers of two-way selectors, and a second bus cycle for words that cross the end of the four.",
        };
        Sig lane = b.Input("LANE", 1, NetRole.Address);
        Sig data = b.Input("D", 3 * width);
        Sig Piece(int number)
        {
            int i = ((number % 3) + 3) % 3;
            return data[(i * width)..((i + 1) * width)];
        }
        int step = toBanks ? -1 : 1;
        Sig lanes = width > 1 ? b.Amplify("lane_amplifiers", lane, 3) : Sig.Concat(lane, lane, lane);
        List<Sig> outputs = new List<Sig>();
        for (int i = 0; i < 3; i++)
        {
            string name = toBanks ? "bank_" + BankLocator.BankNames[i] : "lane" + i;
            outputs.Add(b.Gate(Gates.Mux3, name, lanes[i], Piece(i), Piece(i + step), Piece(i + (2 * step))));
        }
        b.Output("Q", Sig.Concat(outputs));
        return b.Build();
    }
}
