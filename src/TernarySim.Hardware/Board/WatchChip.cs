using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>U26: looks at what goes over the bus, counts it, and stops a program when somebody touches a certain place in memory.</summary>
internal static class WatchChip
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    /// <summary>The three places, as parts of the chip.</summary>
    public static readonly IReadOnlyList<string> Places = ["place_minus", "place_zero", "place_plus"];

    /// <summary>The nine counters in the order of their numbers, as parts of the group "counters".</summary>
    public static readonly IReadOnlyList<string> Counters = [.. Enum.GetValues<WatchCount>().Order().Select((WatchCount c) => c.ToString().ToLowerInvariant())];

    private const int Word = 18;

    private static readonly Lazy<ModuleDef> AccessModule = new(CreateAccess);
    private static readonly Lazy<ModuleDef> ListenerModule = new(CreateListener);
    private static readonly Lazy<ModuleDef> SeenModule = new(CreateSeen);
    private static readonly Lazy<ModuleDef> PlaceModule = new(CreatePlace);
    private static readonly Lazy<ModuleDef> HitModule = new(CreateHit);
    private static readonly Lazy<ModuleDef> CountersModule = new(CreateCounters);
    private static readonly Lazy<ModuleDef> CounterModule = new(CreateCounter);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("BusWatcher")
        {
            PinDocs = PinTexts.Of("BusWatcher"),
            Title = "Bus watcher",
            Summary = "Looks at every transfer on the bus, counts what happens there, and asks for an interrupt when one touches a certain place in memory.",
            Doc = "Every other chip on the board does something with the bus. This one only looks. The address, the direction and the size of each transfer pass by on wires that all chips share, so a chip that wants to know who writes to an address needs nothing but patience.\n\n"
                + "**Places.** Three of them, each with a first and a last address and one trit that says which direction counts: + reads, - writes, 0 both. The chip does not care who leads the bus. A write of the disk controller or of the block mover is seen as well as one of the processor.\n\n"
                + "**Counters.** Nine: finished instructions, fetches, reads, writes, ports, hits, cycles of waiting, of sleep, and of a bus that is lent out. Together with the cycle counter in the processor they tell where the time of a program goes.\n\n"
                + "**What it cannot see.** A load that the data cache answers never reaches the bus. Writes always do. And a load that the cache does not have brings three trytes, not only the one that the program wants. "
                + "And the interrupt comes when the transfer is over: the processor is a few instructions further by then.",
        };
        b.ShareClock();
        b.BufferReset();
        // One gate on each wire of the board, not dozens.
        Sig register = b.Gate(Gates.Buf, "register_amplifier", b.Input("REG", 2, NetRole.Address));
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        Sig direction = b.Gate(Gates.Buf, "direction_amplifier", b.Input("RW", 1, NetRole.Control));
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig bus = b.InOut("D", Word);
        Sig written = b.Gate(Gates.Buf, "data_amplifier", bus);
        ModuleInstance access = b.Add(AccessModule.Value, "access", ("REG", register), ("SELECT", select), ("RW", direction), ("READY", ready));

        Sig runs = b.Reg("runs", b.Gate(Gates.IsPlus, "runs_on", written[0]), access["WRITE_CONTROL"], resetTo: -1);
        Sig asks = b.Reg("asks", b.Gate(Gates.IsPlus, "asks_on", written[1]), access["WRITE_CONTROL"], resetTo: -1);
        Sig clears = b.And("clears", access["WRITE_CONTROL"], b.Gate(Gates.IsPlus, "clears_on", written[2]));
        Sig chosen = b.Reg("chosen", written[0..3], access["WRITE_SELECT"], resetTo: 0);

        ModuleInstance listener = b.Add(ListenerModule.Value, "listener",
            ("A", b.Input("A", Word, NetRole.Address)), ("SIZE", b.Input("SIZE", 1, NetRole.Control)), ("RW", direction), ("SPACE", b.Input("SPACE", 1, NetRole.Control, true)),
            ("READY", ready), ("CODE", b.Input("CODE", 1, NetRole.Control, true)), ("LENT", b.Input("LENT", 1, NetRole.Control, true)), ("RUNS", runs));
        GateDef[] levels = [Gates.Nti, Gates.IsZero, Gates.IsPlus];
        ModuleInstance[] places = Enumerable.Range(0, 3).Select((int i) => b.Add(PlaceModule.Value, Places[i],
            ("D", written), ("CHOSEN", b.Gate(levels[i], "chooses_" + Places[i], chosen[0])), ("WRITE_FROM", access["WRITE_FROM"]), ("WRITE_TO", access["WRITE_TO"]), ("WRITE_KIND", access["WRITE_KIND"]),
            ("FIRST", listener["FIRST"]), ("LAST", listener["LAST"]), ("DIRECTION", listener["DIRECTION"]))).ToArray();
        ModuleInstance hit = b.Add(HitModule.Value, "hit",
            ("TOUCHES", Sig.Concat(places.Select((ModuleInstance p) => p["TOUCHES"]))), ("ADDRESS", listener["FIRST"]), ("DIRECTION", listener["DIRECTION"]), ("OTHER", listener["OTHER"]),
            ("ACKNOWLEDGE", access["ACKNOWLEDGE"]));
        ModuleInstance counters = b.Add(CountersModule.Value, "counters",
            ("RUNS", runs), ("CLEARS", clears), ("RETIRE", b.Input("RETIRE", 1, NetRole.Control, true)), ("HALTED", b.Input("HALTED", 1, NetRole.Control, true)),
            ("FETCHES", listener["FETCHES"]), ("READS", listener["READS"]), ("WRITES", listener["WRITES"]), ("PORTS", listener["PORTS"]), ("WAITS", listener["WAITS"]), ("LENT", listener["LENDS"]),
            ("HITS", hit["NEW"]), ("WHICH", chosen[1..3]));

        Sig OfPlace(string port)
        {
            return b.Gate(Gates.Mux3, "chosen_" + port.ToLowerInvariant(), chosen[0], places[0][port], places[1][port], places[2][port]);
        }
        // Inside the chip yes is + and no is -; a program reads + and 0.
        Sig control = b.Gate(Gates.Max, "control_word", Sig.Concat(runs, asks), b.Const(0, 1));
        ModuleInstance word = b.Add(RegisterSelector.For(Word), "chosen_register", ("REG", register),
            (RegisterSelector.Port(-4), b.Widen(control, Word)), (RegisterSelector.Port(-3), b.Widen(chosen, Word)), (RegisterSelector.Port(-2), OfPlace("FROM")),
            (RegisterSelector.Port(-1), OfPlace("TO")), (RegisterSelector.Port(0), b.Widen(OfPlace("KIND"), Word)), (RegisterSelector.Port(1), b.Widen(hit["HIT"], Word)),
            (RegisterSelector.Port(2), hit["AT"]), (RegisterSelector.Port(3), counters["COUNT"]), (RegisterSelector.Port(4), b.Const(0, Word)));
        b.DriveBus("drive_data", bus, access["READS"], word["Q"]);
        b.Output("IRQ", b.And("irq", hit["IS_THERE"], asks), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateAccess()
    {
        ModuleBuilder b = new ModuleBuilder("WatchAccess")
        {
            Title = "Access to the watcher",
            Summary = "Tells reads from writes and finds the register that a write is meant for.",
            Doc = "The registers are CONTROL -4, SELECT -3, FROM -2, TO -1, KIND 0, HIT 1, ADDRESS 2 and COUNT 3. ADDRESS and COUNT can only be read. Whatever is written to HIT acknowledges the hit.\n\n"
                + "A read holds the bus as long as the transaction lasts. A write takes effect only once, in the cycle in which READY is +.",
        };
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        Sig direction = b.Input("RW", 1, NetRole.Control);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        b.Output("READS", b.And("reads", select, b.Gate(Gates.IsPlus, "is_read", direction)), NetRole.Control, true);
        Sig writes = b.And("writes", select, b.Gate(Gates.Nti, "is_write", direction), ready);
        GateDef[] levels = [Gates.Nti, Gates.IsZero, Gates.IsPlus];
        Sig[] low = levels.Select((GateDef g, int i) => b.Gate(g, "low" + i, register[0])).ToArray();
        Sig[] high = levels.Select((GateDef g, int i) => b.Gate(g, "high" + i, register[1])).ToArray();
        string[] names = ["WRITE_CONTROL", "WRITE_SELECT", "WRITE_FROM", "WRITE_TO", "WRITE_KIND", "ACKNOWLEDGE"];
        for (int i = 0; i < names.Length; i++)
        {
            b.Output(names[i], b.And(names[i].ToLowerInvariant(), writes, low[i % 3], high[i / 3]), NetRole.Control, true);
        }
        return b.Build();
    }

    private static ModuleDef CreateListener()
    {
        ModuleBuilder b = new ModuleBuilder("WatchListener")
        {
            Title = "Listener",
            Summary = "Says in each cycle what kind of transfer is on the bus, and keeps those that move data for one more cycle.",
            Doc = "The kind follows from wires that are there anyway. SPACE tells memory from ports. RW tells reads from writes. "
                + "And the processor says with CODE when it reads an instruction. SIZE would not do: a load that the data cache does not have reads three trytes as well.\n\n"
                + "A transfer ends when READY is +, late in the cycle. There would be no time left to compare its address with three places. So the address goes into a register, and the comparison has the whole next cycle.",
        };
        b.ShareClock();
        b.BufferReset();
        Sig address = b.Input("A", Word, NetRole.Address);
        Sig size = b.Gate(Gates.Buf, "size_amplifier", b.Input("SIZE", 1, NetRole.Control));
        Sig direction = b.Input("RW", 1, NetRole.Control);
        Sig space = b.Input("SPACE", 1, NetRole.Control, true);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig lent = b.Gate(Gates.Buf, "lent_amplifier", b.Input("LENT", 1, NetRole.Control, true));
        Sig runs = b.Input("RUNS", 1, NetRole.Control, true);
        Sig reads = b.Gate(Gates.IsPlus, "is_read", direction);
        Sig writes = b.Gate(Gates.Nti, "is_write", direction);
        Sig mine = b.Not("not_lent", lent);
        Sig port = b.Not("is_port", space);
        Sig ends = b.And("ends", ready, b.Or("moves", reads, writes));
        Sig fetches = b.And("is_fetch", b.Input("CODE", 1, NetRole.Control, true), mine);
        Sig data = b.Not("no_fetch", fetches);
        Sig memory = b.And("in_memory", ends, space);
        b.Output("FETCHES", b.And("fetches", memory, fetches), NetRole.Control, true);
        b.Output("READS", b.And("loads", memory, reads, b.And("my_data", mine, data)), NetRole.Control, true);
        b.Output("WRITES", b.And("stores", memory, writes, mine), NetRole.Control, true);
        b.Output("PORTS", b.And("ports", ends, port, mine), NetRole.Control, true);
        b.Output("WAITS", b.And("waits", b.Or("busy", reads, writes), b.Not("not_ready", ready), mine), NetRole.Control, true);
        b.Output("LENDS", lent, NetRole.Control, true);
        ModuleInstance seen = b.Add(SeenModule.Value, "seen",
            ("A", address), ("SIZE", size), ("RW", direction), ("LENT", lent), ("TAKES", b.And("takes", memory, runs, data)));
        foreach (string name in new[] { "FIRST", "LAST" })
        {
            b.Output(name, seen[name], NetRole.Address);
        }
        b.Output("DIRECTION", seen["DIRECTION"], NetRole.Control);
        b.Output("OTHER", seen["OTHER"], NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateSeen()
    {
        ModuleBuilder b = new ModuleBuilder("WatchSeen")
        {
            Title = "What was seen",
            Summary = "The transfer that ended in the cycle before: its first and its last address, its direction, and who made it.",
            Doc = "DIRECTION is 0 when nothing ended that the places have to look at.\n\n"
                + "SIZE is -, 0 or + for one, two or three trytes, so the last address is A + SIZE + 1. The + 1 comes in as the carry at the lowest trit, and one adder is enough.",
        };
        Sig direction = b.Input("RW", 1, NetRole.Control);
        Sig takes = b.Input("TAKES", 1, NetRole.Control, true);
        Sig first = b.Reg("address", b.Input("A", Word, NetRole.Address), takes, resetTo: 0);
        Sig size = b.Reg("size", b.Input("SIZE", 1, NetRole.Control), takes, resetTo: -1);
        b.Output("FIRST", first, NetRole.Address);
        b.Output("LAST", b.Add(Adders.Ripple(Word), "last", ("A", first), ("B", b.Widen(size, Word)), ("CIN", b.Const(1, 1)))["S"], NetRole.Address);
        b.Output("DIRECTION", b.Reg("direction", b.Gate(Gates.Gate0, "taken_direction", takes, direction), resetTo: 0), NetRole.Control);
        b.Output("OTHER", b.Reg("other", b.Input("LENT", 1, NetRole.Control, true), takes, resetTo: -1), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreatePlace()
    {
        ModuleBuilder b = new ModuleBuilder("WatchPlace")
        {
            Title = "Place",
            Summary = "One of the three places: where it begins, where it ends, which direction counts, and whether the last transfer touched it.",
            Doc = "Two stretches of memory touch each other when each of them begins before the other one ends. That needs two comparisons, FIRST with TO and LAST with FROM, and each is a sign finder for a sum: nothing is really added.\n\n"
                + "KIND and the direction are one trit each. Multiplied they give - only when one is a read and the other a write. A KIND of 0 gives 0 with both, so it lets both through.",
        };
        b.ShareClock();
        b.BufferReset();
        Sig data = b.Input("D", Word);
        Sig chosen = b.Input("CHOSEN", 1, NetRole.Control, true);
        Sig Mine(string name)
        {
            return b.And("my_" + name.ToLowerInvariant(), chosen, b.Input(name, 1, NetRole.Control, true));
        }
        Sig from = b.Reg("from", data, Mine("WRITE_FROM"), resetTo: 0);
        Sig to = b.Reg("to", data, Mine("WRITE_TO"), resetTo: 0);
        Sig writesKind = Mine("WRITE_KIND");
        Sig kind = b.Reg("kind", data[0], writesKind, resetTo: 0);
        Sig isOn = b.Reg("is_on", b.Gate(Gates.IsPlus, "switches_on", data[1]), writesKind, resetTo: -1);
        Sig first = b.Input("FIRST", Word, NetRole.Address);
        Sig last = b.Input("LAST", Word, NetRole.Address);
        Sig direction = b.Input("DIRECTION", 1, NetRole.Control);
        Sig behind = b.Add(Words.SumSign(Word), "to_less_first", ("A", to), ("B", b.Gate(Gates.Sti, "minus_first", first)))["S"];
        Sig before = b.Add(Words.SumSign(Word), "last_less_from", ("A", last), ("B", b.Gate(Gates.Sti, "minus_from", from)))["S"];
        Sig NotMinus(string name, Sig trit)
        {
            return b.Not(name, b.Gate(Gates.Nti, name + "_minus", trit));
        }
        Sig isInside = b.And("inside", NotMinus("begins_in_time", behind), NotMinus("ends_late_enough", before));
        Sig isWanted = NotMinus("wanted", b.Gate(Gates.Mul, "agrees", kind, direction));
        Sig isMove = b.Not("is_move", b.Gate(Gates.IsZero, "is_nothing", direction));
        b.Output("TOUCHES", b.And("touches", isOn, isInside, b.And("counts", isWanted, isMove)), NetRole.Control, true);
        b.Output("FROM", from, NetRole.Data);
        b.Output("TO", to, NetRole.Data);
        b.Output("KIND", Sig.Concat(kind, b.Gate(Gates.Max, "on_word", isOn, b.Const(0, 1))), NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreateHit()
    {
        ModuleBuilder b = new ModuleBuilder("WatchHit")
        {
            Title = "Hit",
            Summary = "Remembers the first transfer that touched a place, until a program has acknowledged it.",
            Doc = "The first one is the interesting one: it is the instruction that should not have written there. Later ones only set MORE.\n\n"
                + "KEEPS is + while there is a hit and nobody acknowledges it. A new hit is stored only when KEEPS is -. So a hit in the very cycle of an acknowledge is stored as a new one and does not get lost.\n\n"
                + "When a transfer touches several places, the lowest one is noted.",
        };
        b.ShareClock();
        b.BufferReset();
        Sig touches = b.Input("TOUCHES", 3, NetRole.Control, true);
        Sig acknowledge = b.Input("ACKNOWLEDGE", 1, NetRole.Control, true);
        Sig isNew = b.Or("any", touches[0], touches[1], touches[2]);
        Sig isThere = b.Wire("is_there_now", 1, NetRole.Control, true);
        Sig keeps = b.And("keeps", isThere, b.Not("not_acknowledged", acknowledge));
        b.Drive(isThere, b.Reg("is_there", b.Or("next_there", isNew, keeps), resetTo: -1));
        Sig stores = b.And("stores", isNew, b.Not("is_free", keeps));
        Sig more = b.Wire("more_now", 1, NetRole.Control, true);
        b.Drive(more, b.Reg("more", b.And("next_more", keeps, b.Or("another", isNew, more)), resetTo: -1));
        // -, 0 or +: the first of the three that is touched.
        Sig place = b.Pick("place", touches[0], b.Pick("zero_or_plus", touches[1], b.Const(1, 1), b.Const(0, 1)), b.Const(-1, 1));
        Sig changes = b.Or("changes", stores, acknowledge);
        Sig Kept(string name, Sig value)
        {
            return b.Reg(name, b.Gate(Gates.Gate0, "next_" + name, stores, value), changes, resetTo: 0);
        }
        Sig one = b.Gate(Gates.Max, "there_word", isThere, b.Const(0, 1));
        Sig other = b.Gate(Gates.Max, "other_word", b.Input("OTHER", 1, NetRole.Control, true), b.Const(0, 1));
        b.Output("HIT", Sig.Concat(one, Kept("place_kept", place), Kept("direction_kept", b.Input("DIRECTION", 1, NetRole.Control)), Kept("other_kept", other),
            b.Gate(Gates.Max, "more_word", more, b.Const(0, 1))), NetRole.Data);
        b.Output("AT", b.Reg("at", b.Input("ADDRESS", Word, NetRole.Address), stores, resetTo: 0), NetRole.Data);
        b.Output("IS_THERE", isThere, NetRole.Control, true);
        b.Output("NEW", isNew, NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateCounters()
    {
        ModuleBuilder b = new ModuleBuilder("WatchCounters")
        {
            Title = "Nine counters",
            Summary = "One counter for each thing that can happen in a cycle, and a selector for the one that a program wants to read.",
            Doc = "All nine count at the same time. Two trits choose the one that stands in COUNT.\n\n"
                + "Cycles are not among them, because the processor counts those itself, in its special register CYC.",
        };
        b.ShareClock();
        b.BufferReset();
        Sig runs = b.Input("RUNS", 1, NetRole.Control, true);
        // Each counter has 18 readers for it, and the news comes late in the cycle.
        Sig clears = b.Amplify("clear_amplifiers", b.Input("CLEARS", 1, NetRole.Control, true), Counters.Count);
        // In the order of the numbers, -4 to 4.
        string[] events = ["RETIRE", "FETCHES", "READS", "WRITES", "HITS", "PORTS", "WAITS", "HALTED", "LENT"];
        (string Port, Sig Value)[] counts = events.Select((string name, int i) => (RegisterSelector.Port(i - 4),
            b.Add(CounterModule.Value, Counters[i], ("COUNTS", b.And("counts_" + Counters[i], runs, b.Input(name, 1, NetRole.Control, true))), ("CLEARS", clears[i]))["COUNT"])).ToArray();
        b.Output("COUNT", b.Add(RegisterSelector.For(Word), "chosen_count", [("REG", b.Input("WHICH", 2, NetRole.Address)), .. counts])["Q"], NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreateCounter()
    {
        ModuleBuilder b = new ModuleBuilder("WatchCounter")
        {
            Title = "Counter",
            Summary = "An 18-trit register that goes up by one in every cycle in which COUNTS is +.",
            Doc = "After 193,710,244 it goes on at -193,710,244. The difference between two readings is right even then, as long as fewer than 387,420,489 lie between them. CLEARS goes first.",
        };
        Sig clears = b.Input("CLEARS", 1, NetRole.Control, true);
        Sig count = b.Wire("count_now", Word);
        Sig more = b.Add(Wiring.Incrementer(Word), "add_one", ("A", count))["S"];
        b.Drive(count, b.Reg("count", b.Pick("next", clears, more, b.Const(0, Word)), b.Or("changes", b.Input("COUNTS", 1, NetRole.Control, true), clears), resetTo: 0));
        b.Output("COUNT", count, NetRole.Data);
        return b.Build();
    }
}
