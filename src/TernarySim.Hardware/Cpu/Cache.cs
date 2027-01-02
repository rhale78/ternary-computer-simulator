using System.Collections.Concurrent;
using TernarySim.Circuits;

namespace TernarySim.Hardware.Cpu;

/// <summary>
/// The instruction cache and the data cache, each in two sizes. In the small one five trits pick the row and the eight above them are the tag,
/// which is enough for everything below the upper RAM. In the large one six trits pick the row, so eight more reach one trit higher.
/// </summary>
internal static class Cache
{
    private static readonly MacroDef SmallSram = CreateSram(false);
    private static readonly MacroDef LargeSram = CreateSram(true);
    private static readonly MacroDef SmallTagCopy = CreateTagCopy(false);
    private static readonly MacroDef LargeTagCopy = CreateTagCopy(true);
    private static readonly ConcurrentDictionary<(bool Writable, bool Large), ModuleDef> Modules = new();
    private static readonly ConcurrentDictionary<bool, ModuleDef> AddressModules = new();
    private static readonly ConcurrentDictionary<bool, ModuleDef> BankModules = new();
    private static readonly ConcurrentDictionary<bool, ModuleDef> StoreUpdateModules = new();
    private static readonly Lazy<ModuleDef> ToLanesModule = new(() => CreateRotator(9, false));
    private static readonly Lazy<ModuleDef> ToBanksModule = new(() => CreateRotator(9, true));
    private static readonly Lazy<ModuleDef> LaneNeedsModule = new(() => CreateRotator(1, true));

    /// <summary>Rows of one bank.</summary>
    public static int Entries(bool large)
    {
        return large ? 729 : 243;
    }

    public static ModuleDef Instructions(bool large)
    {
        return Modules.GetOrAdd((false, large), Create);
    }

    public static ModuleDef Data(bool large)
    {
        return Modules.GetOrAdd((true, large), Create);
    }

    /// <summary>One bank of memory cells. The behaviour is <see cref="CacheSram"/>.</summary>
    public static MacroDef Sram(bool large)
    {
        return large ? LargeSram : SmallSram;
    }

    /// <summary>The tags of one bank for the bus listener. The behaviour is <see cref="CacheTagCopy"/>.</summary>
    public static MacroDef TagCopy(bool large)
    {
        return large ? LargeTagCopy : SmallTagCopy;
    }

    /// <summary>Takes an address apart into the rows and tags of the three banks.</summary>
    public static ModuleDef Address(bool large)
    {
        return AddressModules.GetOrAdd(large, CreateAddress);
    }

    /// <summary>Turns "the first, the second, the third tryte" into "bank -, 0, +".</summary>
    public static ModuleDef LaneNeeds => LaneNeedsModule.Value;

    public static string BankName(int bank)
    {
        return bank switch { 0 => "minus", 1 => "zero", _ => "plus" };
    }

    /// <summary>Trits that pick the row.</summary>
    private static int IndexTrits(bool large)
    {
        return large ? 6 : 5;
    }

    private static string Suffix(bool large)
    {
        return new CpuOptions(LargeCache: large).Suffix;
    }

    private static MacroDef CreateSram(bool large)
    {
        return new MacroDef("CacheSram" + Suffix(large),
        [
            new PortDef("INDEX", PortDirection.In, IndexTrits(large), NetRole.Address),
            new PortDef("DATA_IN", PortDirection.In, 9),
            new PortDef("TAG_IN", PortDirection.In, 9, NetRole.Address),
            new PortDef("WRITE", PortDirection.In, 1, NetRole.Control, true),
            new PortDef("CLEAR", PortDirection.In, 1, NetRole.Control, true),
            new PortDef("LOOK", PortDirection.In, IndexTrits(large), NetRole.Address),
            new PortDef("DROP", PortDirection.In, 1, NetRole.Control, true),
            new PortDef("DATA", PortDirection.Out, 9),
            new PortDef("TAG", PortDirection.Out, 9, NetRole.Address),
        ], ["DATA_IN", "TAG_IN", "WRITE", "CLEAR", "LOOK", "DROP"])
        {
            Title = "Cache memory bank",
            Summary = $"{Entries(large)} entries, each with one tryte of data and one tryte of tag.",
            Doc = $"A small, fast static memory. The {(large ? "six" : "five")} index trits select a row at once; data and tag come out in the same cycle. Writing happens at the clock edge. "
                + "The top trit of the tag is + when the entry is in use. CLEAR sets that trit to 0 in every entry at the same time, and wins over a write.\n\n"
                + "DROP sets the top trit of a single tag to 0, in the row that LOOK picks. That is how an entry leaves which another chip has written over.",
        };
    }

    private static MacroDef CreateTagCopy(bool large)
    {
        return new MacroDef("CacheTagCopy" + Suffix(large),
        [
            new PortDef("INDEX", PortDirection.In, IndexTrits(large), NetRole.Address),
            new PortDef("TAG_IN", PortDirection.In, 9, NetRole.Address),
            new PortDef("WRITE", PortDirection.In, 1, NetRole.Control, true),
            new PortDef("CLEAR", PortDirection.In, 1, NetRole.Control, true),
            new PortDef("LOOK", PortDirection.In, IndexTrits(large), NetRole.Address),
            new PortDef("DROP", PortDirection.In, 1, NetRole.Control, true),
            new PortDef("TAG", PortDirection.Out, 9, NetRole.Address),
        ], ["INDEX", "TAG_IN", "WRITE", "CLEAR", "DROP"])
        {
            Title = "Second copy of the tags",
            Summary = $"The {Entries(large)} tags of the bank once more, for the bus listener.",
            Doc = "It is written, cleared and dropped from together with the cache memory beside it, so the two always agree. Only the door differs: LOOK picks the row, and its tag comes out at TAG.\n\n"
                + "With one copy the listener would have to take turns with the processor, and every look would cost it a cycle. Large processors keep a second copy of their tags for the same reason.",
        };
    }

    private static ModuleDef Create((bool Writable, bool Large) kind)
    {
        (bool writable, bool large) = kind;
        ModuleBuilder b = new ModuleBuilder((writable ? "DataCache" : "InstructionCache") + Suffix(large))
        {
            PinDocs = PinTexts.Of(writable ? "DataCache" : "InstructionCache"),
            Title = writable ? "Data cache" : "Instruction cache",
            Summary = writable ? "Keeps copies of recently used data so that loads need not wait for the bus." : "Keeps copies of recently used instructions so that Fetch need not wait for the bus.",
            Doc = "Like main memory, the cache has three banks, so any three trytes in a row can be read together, wherever they start. "
                + "The lowest address trit says which bank holds the first one, the next " + (large ? "six" : "five") + " pick the row, and the eight above them are stored as the tag. "
                + "If the stored tag matches in every bank that is needed, this is a hit and the answer is there in the same cycle.\n\n"
                + "On a miss the bus fetches three trytes at once, and all three are kept.\n\n"
                + (large
                    ? "This is the large cache. It holds 2,187 trytes, three times as many as the small one, and its tag reaches one trit higher, so it keeps the upper RAM like all other memory.\n\n"
                    : "This is the small cache of 729 trytes. The upper RAM goes past it, because the tag has no trit left for it. The processor can also be built with a large one.\n\n")
                + (writable
                    ? "Stores always go through to main memory. If the address happens to be cached, the copy is updated too, so a load never sees an old value. Stores to ROM change neither. Ports are never cached, because reading one twice may give two different answers."
                    : "Stores do not look here. A program that writes instructions must empty the caches through CFG before it runs them."),
        };
        Sig enable = b.Input("ENABLE", 1, NetRole.Control, true);
        Sig address = b.Input("ADDRESS", 18, NetRole.Address);
        Sig clear = b.Input("CLEAR", 1, NetRole.Control, true);
        Sig busDone = b.Input("BUS_DONE", 1, NetRole.Control, true);
        Sig busData = b.Input("BUS_DATA", 27);
        ModuleInstance place = b.Add(AddressModules.GetOrAdd(large, CreateAddress), "place", ("ADDRESS", address));
        Sig lane = place["LANE"];
        Sig[] lookRows = new Sig[3];
        Sig[] lookTags = new Sig[3];
        Sig[] drops = new Sig[3];
        for (int i = 0; i < 3; i++)
        {
            lookRows[i] = b.Input("LOOK_INDEX" + i, IndexTrits(large), NetRole.Address);
            lookTags[i] = b.Input("LOOK_TAG" + i, 8, NetRole.Address);
            drops[i] = b.Input("DROP" + i, 1, NetRole.Control, true);
        }

        Sig lookup;
        Sig? read = null;
        Sig? access = null;
        Sig? write = null;
        Sig? needs = null;
        Sig incoming = busData;
        if (writable)
        {
            access = b.Input("ACCESS", 1, NetRole.Control);
            Sig memory = b.Input("MEMORY", 1, NetRole.Control, true);
            Sig size = b.Input("SIZE", 1, NetRole.Control);
            Sig store = b.Input("STORE", 18);
            Sig isWord = b.Not("is_word", b.Gate(Gates.Nti, "is_tryte", size));
            needs = b.Add(LaneNeedsModule.Value, "needs", ("LANE", lane), ("D", Sig.Concat(b.Const(1, 1), isWord, b.Const(-1, 1))))["Q"];
            Sig isWrite = b.Gate(Gates.Nti, "is_write", access);
            incoming = b.Pick("incoming", isWrite, busData, b.Widen(store, 27));
            write = b.And("stores", isWrite, memory, place["IN_RANGE"], busDone);
            lookup = b.And("lookup", enable, b.Gate(Gates.IsPlus, "is_read", access), memory, place["IN_RANGE"]);
        }
        else
        {
            read = b.Input("READ", 1, NetRole.Control, true);
            // 2026-12-26: only the answer hangs on the bus itself. The three banks have more time.
            incoming = b.Gate(Gates.Buf, "incoming_amplifier", busData);
            lookup = b.And("lookup", enable, read, place["IN_RANGE"]);
        }

        Sig fill = b.Wire("fill", 1, NetRole.Control, true);
        Sig toBanks = b.Add(ToBanksModule.Value, "to_banks", ("LANE", lane), ("D", incoming))["Q"];
        Sig? spare = needs is null ? null : b.Not("spare", needs);
        Sig[] good = new Sig[3];
        Sig[] data = new Sig[3];
        for (int i = 0; i < 3; i++)
        {
            string name = BankName(i);
            Sig hit = b.Wire("hit_" + name, 1, NetRole.Control, true);
            Sig load = needs is null || write is null
                ? fill
                : b.Or("load_" + name, fill, b.Add(StoreUpdateModules.GetOrAdd(large, CreateStoreUpdate), "update_" + name, ("STORES", write), ("NEEDED", needs[i]), ("HIT", hit), ("TAG", place["TAG" + i]))["UPDATE"]);
            ModuleInstance bank = b.Add(BankModules.GetOrAdd(large, CreateBank), "bank_" + name,
                ("INDEX", place["INDEX" + i]), ("TAG", place["TAG" + i]), ("D", toBanks[(9 * i)..((9 * i) + 9)]), ("WRITE", load), ("CLEAR", clear),
                ("LOOK_INDEX", lookRows[i]), ("LOOK_TAG", lookTags[i]), ("DROP", drops[i]));
            b.Drive(hit, bank["HIT"]);
            data[i] = bank["Q"];
            good[i] = needs is null ? hit : b.Or("good_" + name, hit, spare![i]);
        }
        Sig all = b.And("all_there", good);
        Sig served = b.And("hit", lookup, all);
        Sig missed = b.And("miss", lookup, b.Not("not_all_there", all));
        b.Drive(fill, b.And("fills", missed, busDone));
        Sig lanes = b.Add(ToLanesModule.Value, "to_lanes", ("LANE", lane), ("D", Sig.Concat(data)))["Q"];

        b.Output("DATA", b.Pick("answer", b.Amplify("hit_amplifier", served, 1), busData, lanes), NetRole.Data);
        b.Output("READY", b.Or("ready", served, busDone), NetRole.Control, true);
        b.Output("HIT", served, NetRole.Control, true);
        b.Output("MISS", missed, NetRole.Control, true);
        Sig unserved = b.Not("not_served", served);
        if (access is not null)
        {
            b.Output("BUS_ACCESS", b.Gate(Gates.Gate0, "bus_access", unserved, access), NetRole.Control);
        }
        if (read is not null)
        {
            b.Output("BUS_READ", b.And("bus_read", read, unserved), NetRole.Control, true);
        }
        return b.Build();
    }

    private static ModuleDef CreateAddress(bool large)
    {
        ModuleBuilder b = new ModuleBuilder("CacheAddress" + Suffix(large))
        {
            PinDocs = PinTexts.Of("CacheAddress"),
            Title = "Bank addresses",
            Summary = "Splits an address into bank, row and tag, for three trytes in a row.",
            Doc = "The three trytes at A, A+1 and A+2 always lie in three different banks. Where the lowest trit wraps from + to -, the rest of the address goes up by one. "
                + "So one adder makes the higher row, and one selector per bank decides which of the two rows it needs. The bank for + is always the last before the wrap and never needs the higher row.\n\n"
                + (large
                    ? "The cache serves only addresses whose trits 15 to 17 are 0 and whose trit 14 is not -: there is no memory anywhere else. The higher row has to be one of them as well: at the end of the upper RAM the adder carries into trit 15, and the tag has no room for that."
                    : "The cache serves only addresses whose trits 14 to 17 are 0. The higher row has to be one of them as well: right below the upper RAM the adder carries into trit 14, and the tag has no room for that."),
        };
        Sig address = b.Input("ADDRESS", 18, NetRole.Address);
        Sig lane = address[0];
        int index = IndexTrits(large);
        int width = index + 8;
        Sig row = address[1..(width + 1)];
        Sig next = b.Add(Wiring.Incrementer(width + 1), "next_row", ("A", address[1..(width + 2)]))["S"];
        Sig nextRow = next[0..width];
        Sig lanes = b.Amplify("lane_amplifiers", lane, 2);
        Sig[] rows =
        [
            b.Gate(Gates.Mux3, "row_minus", lanes[0], row, nextRow, nextRow),
            b.Gate(Gates.Mux3, "row_zero", lanes[1], row, row, nextRow),
            row,
        ];
        for (int i = 0; i < 3; i++)
        {
            b.Output("INDEX" + i, rows[i][0..index], NetRole.Address);
            b.Output("TAG" + i, rows[i][index..width], NetRole.Address);
        }
        Sig zeros = b.Gate(Gates.IsZero, "top_is_zero", address[(width + 1)..18]);
        List<Sig> conditions = new List<Sig>(Enumerable.Range(0, zeros.Width).Select((int i) => zeros[i]));
        if (large)
        {
            conditions.Add(b.Not("not_below", b.Gate(Gates.Nti, "below", address[14])));
        }
        // 2026-12-26: the higher row has to be in range too. Its overflow was lost, and the first trytes of the upper RAM were kept with the tags of addresses far below 0.
        conditions.Add(b.Gate(Gates.IsZero, "next_row_fits", next[width]));
        b.Output("IN_RANGE", b.And("in_range", conditions.ToArray()), NetRole.Control, true);
        b.Output("LANE", lane, NetRole.Address);
        return b.Build();
    }

    private static ModuleDef CreateStoreUpdate(bool large)
    {
        ModuleBuilder b = new ModuleBuilder("StoreUpdate" + Suffix(large))
        {
            PinDocs = PinTexts.Of("StoreUpdate"),
            Title = "Store update",
            Summary = "Tells whether a store must also change the cached copy in this bank.",
            Doc = "That is so when the store needs this bank, the tryte is cached here, and main memory will really keep it. "
                + "Main memory ignores stores to the ROM and to addresses where there is no memory. The cached copy must ignore them as well, or the next load would see a value that was never stored.\n\n"
                + (large
                    ? "The top trit of the tag is + in the upper RAM, which keeps everything. Where it is 0, the trit below it names the region: 0 is RAM, + is video memory, where the next two trits must be 0, and - is ROM."
                    : "The top trit of the tag names the region: 0 is RAM, + is video memory, where the next two trits must be 0, and - is ROM."),
        };
        Sig stores = b.Input("STORES", 1, NetRole.Control, true);
        Sig needed = b.Input("NEEDED", 1, NetRole.Control, true);
        Sig hit = b.Input("HIT", 1, NetRole.Control, true);
        Sig tag = b.Input("TAG", 8, NetRole.Address);
        int region = large ? 6 : 7;
        Sig video = b.And("video",
            b.Gate(Gates.IsPlus, "upper", tag[region]), b.Gate(Gates.IsZero, "zero12", tag[region - 1]), b.Gate(Gates.IsZero, "zero11", tag[region - 2]));
        Sig ram = b.Gate(Gates.IsZero, "ram", tag[region]);
        Sig writable = large ? b.Or("writable", ram, video, b.Gate(Gates.IsPlus, "upper_ram", tag[7])) : b.Or("writable", ram, video);
        b.Output("UPDATE", b.And("update", stores, needed, hit, writable), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateBank(bool large)
    {
        ModuleBuilder b = new ModuleBuilder("CacheBank" + Suffix(large))
        {
            PinDocs = PinTexts.Of("CacheBank"),
            Title = "Cache bank",
            Summary = "One memory bank with its tag comparison.",
            Doc = "Eight equality gates compare the stored tag with the address, a ninth checks that the entry is in use, and a small tree of ANDs asks whether all agree.\n\n"
                + "The same once more for the bus listener: while another chip writes, DROP is +, and the entry at LOOK_INDEX leaves the cache when its tag is LOOK_TAG.",
        };
        Sig index = b.Input("INDEX", IndexTrits(large), NetRole.Address);
        Sig tag = b.Input("TAG", 8, NetRole.Address);
        Sig data = b.Input("D", 9);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig clear = b.Input("CLEAR", 1, NetRole.Control, true);
        Sig look = b.Input("LOOK_INDEX", IndexTrits(large), NetRole.Address);
        Sig lookTag = b.Input("LOOK_TAG", 8, NetRole.Address);
        Sig drop = b.Input("DROP", 1, NetRole.Control, true);
        Sig leaves = b.Wire("leaves", 1, NetRole.Control, true);
        Sig newTag = Sig.Concat(tag, b.Const(1, 1));
        ModuleInstance sram = b.Add(Sram(large), "sram",
            ("INDEX", index), ("DATA_IN", data), ("TAG_IN", newTag), ("WRITE", write), ("CLEAR", clear), ("LOOK", look), ("DROP", leaves));
        Sig found = b.Add(TagCopy(large), "tag_copy", ("INDEX", index), ("TAG_IN", newTag), ("WRITE", write), ("CLEAR", clear), ("LOOK", look), ("DROP", leaves))["TAG"];
        Sig alike = b.Gate(Gates.Same, "alike", found[0..8], lookTag);
        b.Drive(leaves, b.And("drops", [drop, b.Gate(Gates.IsPlus, "is_used", found[8]), .. Enumerable.Range(0, 8).Select((int i) => alike[i])]));
        Sig stored = sram["TAG"];
        Sig same = b.Gate(Gates.Same, "same", stored[0..8], tag);
        Sig used = b.Gate(Gates.IsPlus, "in_use", stored[8]);
        b.Output("HIT", b.And("match", [used, .. Enumerable.Range(0, 8).Select((int i) => same[i])]), NetRole.Control, true);
        b.Output("Q", sram["DATA"]);
        return b.Build();
    }

    /// <summary>Lane k belongs to bank (lane + k) modulo 3, where LANE is the lowest address trit.</summary>
    private static ModuleDef CreateRotator(int width, bool toBanks)
    {
        ModuleBuilder b = new ModuleBuilder((toBanks ? "LanesToBanks" : "BanksToLanes") + width)
        {
            PinDocs = PinTexts.Of((toBanks ? "LanesToBanks" : "BanksToLanes") + width),
            Title = toBanks ? "Lanes to banks" : "Banks to lanes",
            Summary = "Rotates three pieces by one trit's worth: not at all, by one or by two places.",
            Doc = "Three pieces can be rotated in exactly three ways, so one trit controls a single row of three-way selectors.",
        };
        Sig lane = b.Input("LANE", 1, NetRole.Address);
        Sig data = b.Input("D", 3 * width);
        Sig Piece(int number)
        {
            int i = ((number % 3) + 3) % 3;
            return data[(i * width)..((i + 1) * width)];
        }
        List<Sig> outputs = new List<Sig>();
        Sig lanes = width > 1 ? b.Amplify("lane_amplifiers", lane, 3) : Sig.Concat(lane, lane, lane);
        for (int i = 0; i < 3; i++)
        {
            int step = toBanks ? -1 : 1;
            outputs.Add(b.Gate(Gates.Mux3, (toBanks ? "bank" : "lane") + i, lanes[i], Piece(i), Piece(i + step), Piece(i + (2 * step))));
        }
        b.Output("Q", Sig.Concat(outputs));
        return b.Build();
    }
}
