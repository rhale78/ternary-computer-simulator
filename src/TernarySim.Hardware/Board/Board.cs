using System.Collections.Concurrent;
using TernarySim.Circuits;
using TernarySim.Hardware.Chips;
using TernarySim.Machine;

namespace TernarySim.Hardware;

/// <summary>The mainboard of the TERN-1.</summary>
public static class Board
{
    /// <summary>Five trits, all of them -.</summary>
    private const int FreeLines = -121;

    /// <summary>Path of the processor in the design.</summary>
    public const string CpuPath = "u1";

    /// <summary>The chips with ports. Most of the time nobody talks to them, and then the simulator need not compute them.</summary>
    internal static readonly IReadOnlyCollection<string> RestfulChips = [.. Enumerable.Range(8, 19).Select((int number) => "u" + number)];

    private static readonly ConcurrentDictionary<CpuOptions, ModuleDef> Modules = new();
    private static readonly ConcurrentDictionary<CpuOptions, Lazy<Design>> Designs = new();

    /// <summary>
    /// The board as a module. Inputs: CLK (the crystal's wave), RST (the reset button), STOP, CFG(5), WAITS(2) and MATH (the switches).
    /// Outputs: STOPPED, HALTED, RETIRE.
    /// </summary>
    public static ModuleDef Build(CpuOptions options)
    {
        return Modules.GetOrAdd(options, Create);
    }

    /// <summary>The expanded board. It is made once per option and shared, because it never changes.</summary>
    public static Design Elaborate(CpuOptions options)
    {
        return Designs.GetOrAdd(options, (CpuOptions wanted) => new Lazy<Design>(() => Design.Elaborate(Build(wanted)))).Value;
    }

    /// <summary>The behaviour of a macro on the board, working on the memory and the devices of this computer.</summary>
    public static IMacroBehavior CreateMacro(InstanceNode node, Computer computer)
    {
        return node.Cell.Name switch
        {
            "RamBank" => new RamBehavior(computer.Memory, 0),
            "UpperRamBank" => new RamBehavior(computer.Memory, MemorySystem.UpperCentre),
            "Rom" => new RomBehavior(computer.Memory),
            "VideoController" => new VideoBehavior(computer),
            "KeysAndMouse" => new KeysAndMouseBehavior(computer),
            "KeyMemory" => new KeyMemoryBehavior(computer),
            "DiskPlatter" => new DiskPlatterBehavior(computer),
            "HostFolder" => new HostFolderBehavior(computer),
            "SystemOutside" => new SystemOutsideBehavior(computer),
            "SerialSocket" => new SerialSocketBehavior(computer),
            "NetworkMemory" => new NetworkMemoryBehavior(computer),
            "NetworkSocket" => new NetworkSocketBehavior(computer),
            "PinSwitches" => new PinSwitchesBehavior(computer),
            "TimeReceiver" => new TimeReceiverBehavior(computer.Clock),
            "PictureCount" or "CharacterRom" or "PaletteMemory" => VideoParts.Create(node, computer),
            _ => T18.CreateMacro(node) ?? MemoryGates.CreateMacro(node, computer) ?? throw new ArgumentException($"{node.Path} ({node.Cell.Name}) has no behaviour."),
        };
    }

    /// <summary>The lowest address trit that a RAM chip stands for.</summary>
    internal static int RamBankTrit(string reference)
    {
        return reference switch
        {
            "u4" or "u20" => -1,
            "u5" or "u21" => 0,
            "u6" or "u22" => 1,
            _ => throw new ArgumentException($"{reference} is not a RAM bank."),
        };
    }

    private static ModuleDef Create(CpuOptions options)
    {
        ModuleBuilder b = new ModuleBuilder("TERN1" + options.Suffix + (options.EveryGate ? "EveryGate" : ""))
        {
            PinDocs = PinTexts.Of("TERN1"),
            Title = "TERN-1 mainboard",
            Summary = "A complete balanced-ternary computer on one board.",
            Doc = "The processor U1 talks to everything else over three groups of wires: 18 address wires say where, 27 data wires carry up to three trytes, and a few control wires say what and when. "
                + "They are shared. At any moment one chip drives the data wires and all others listen or let go.\n\n"
                + "**Memory** is on the right path: U3 finds the rows, U4 to U6 are the RAM, U20 to U22 the upper RAM, U7 is the ROM and U8 holds the video memory. **Devices** answer to port numbers; U2 decodes them and wakes one chip. "
                + "U9 and U24 collect their requests for attention, U10 beats the time, U15 talks to another computer over a serial cable and U16 to several over a network. U17 counts and U18 holds 18 free pins; both end at the header J10, where your own circuit begins. U23 knows the date and the time. U25 calculates with floating point numbers. U26 moves nothing: it looks at the bus, counts, and calls when somebody touches a place that it watches. U27 calculates in binary.\n\n"
                + "**Four chips can lead.** The disk controller U12, the network controller U16 and the block mover U19 stand in a row between the HOLD wire of the connector J2 and the processor. "
                + "When one of them asks, U1 lets go of address, direction, size and data, and that chip moves memory over the same wires. Whoever stands nearer to J2 goes first.\n\n"
                + "The small parts matter too. Capacitors c11 and c12 belong to U1, c21 and c22 to U2, and so on up to c271 and c272: one for each supply. The supplies are +5 V, 0 V and -5 V, one per trit value.",
        };
        Rails rails = AddSupply(b);

        Sig crystal = b.Input("CLK", 1, NetRole.Clock);
        Sig button = b.Input("RST", 1, NetRole.Control, true);
        Sig stop = b.Input("STOP", 1, NetRole.Control, true);
        Sig features = b.Input("CFG", 5, NetRole.Control);
        Sig waits = b.Input("WAITS", 2, NetRole.Control);
        Sig mathPower = b.Input("MATH", 1, NetRole.Control, true);

        Sig data = b.Wire("data_bus", 27);
        Sig address = b.Wire("address_bus", 18, NetRole.Address);
        Sig direction = b.Wire("read_write", 1, NetRole.Control);
        Sig size = b.Wire("size", 1, NetRole.Control);
        Sig space = b.Wire("space", 1, NetRole.Control, true);
        Sig ready = b.Wire("ready", 1, NetRole.Control, true);
        Sig dropDisk = b.Wire("drop_disk", 1, NetRole.Control, true);
        Sig flushHost = b.Wire("flush_host", 1, NetRole.Control, true);
        Sig dropNetwork = b.Wire("drop_network", 1, NetRole.Control, true);
        Sig dropBlocks = b.Wire("drop_blocks", 1, NetRole.Control, true);
        Sig held = b.Wire("hold_processor", 1, NetRole.Control, true);
        // 2026-12-26: U12 and U16 borrow the bus, too. HOLD goes from J2 through U12, U16 and U19 to U1, and the answer comes back the same way.
        // 2026-12-31: not from J2 any more. It wants the processor to stand still, and the chips want only the bus.
        Sig nobody = b.Const(-1, 1);
        Sig lent = b.Wire("bus_lent", 1, NetRole.Control, true);
        Sig heldBlocks = b.Wire("hold_blocks", 1, NetRole.Control, true);
        Sig free = b.Wire("bus_free", 1, NetRole.Control, true);
        Sig freeNetwork = b.Wire("bus_free_network", 1, NetRole.Control, true);

        ModuleInstance u2 = b.Add(SystemController.Module.Value, "u2",
            ("XI", crystal), ("BUTTON", button), ("A", address), ("SPACE", space), ("RW", direction), ("DROP_DISK", dropDisk), ("FLUSH_HOST", flushHost),
            ("DROP_NETWORK", dropNetwork), ("DROP_BLOCKS", dropBlocks));
        Sig clock = b.Named("clock", u2["CLK"], NetRole.Clock);
        Sig reset = b.Named("reset", u2["RESET"], NetRole.Control);
        Sig register = b.Named("port_register", u2["REG"], NetRole.Address);
        (string Port, Sig Value)[] common = [("CLK", clock), ("RST", reset)];

        Sig request = b.Wire("interrupt", 1, NetRole.Control, true);
        Sig vector = b.Wire("vector", 4);
        ModuleInstance u1 = b.Add(T18.Build(options), "u1",
        [
            .. common, ("READY", ready), ("IRQ", request), ("VEC", vector), ("HOLD", held), ("STOP", stop), ("CFLUSH", u2["CFLUSH"]), ("CDROP", u2["CDROP"]), ("CFG", features), ("D", data),
        ]);
        b.Drive(address, u1["A"]);
        b.Drive(direction, u1["RW"]);
        b.Drive(size, u1["SIZE"]);
        b.Drive(space, u1["SPACE"]);
        b.Drive(free, u1["HLDA"]);
        b.Drive(lent, u1["LENT"]);

        AddMemory(b, options.EveryGate, rails, common, address, direction, size, space, waits, data, ready, out (string Port, Sig Value)[] videoMemory);
        Sig blocksDone = b.Wire("blocks_done", 1, NetRole.Control, true);
        AddDevices(b, options.EveryGate, rails, u2, common, register, direction, ready, data, videoMemory, request, vector, mathPower, u1, space, blocksDone, dropDisk, flushHost, dropNetwork,
            address, size, nobody, heldBlocks, freeNetwork, free, lent, out Sig diskActive);

        ModuleInstance u19 = b.Add(BlockMoverChip.Module.Value, "u19",
        [
            .. common, ("SELECT", u2["SEL_BLOCKS"]), ("REG", register), ("READY", ready), ("RW", direction), ("D", data),
            ("HOLD_IN", heldBlocks), ("HLDA_IN", free), ("LENT", lent), ("A", address), ("SIZE", size),
        ]);
        b.Drive(held, u19["HOLD_OUT"]);
        b.Drive(freeNetwork, u19["HLDA_OUT"]);
        b.Drive(dropBlocks, u19["DROP"]);
        b.Drive(blocksDone, u19["DONE"]);

        // The passive parts, in the order in which one would read the schematic.
        b.Add(BoardParts.Crystal, "x1", ("A", crystal), ("B", u2["XO"]));
        b.Add(BoardParts.CrystalLoad, "c1", ("A", crystal), ("B", rails.Zero));
        b.Add(BoardParts.CrystalLoad, "c2", ("A", u2["XO"]), ("B", rails.Zero));
        b.Add(BoardParts.Feedback, "r1", ("A", crystal), ("B", u2["XO"]));
        b.Add(BoardParts.FeatureSwitches, "sw1", ("PLUS", rails.Plus), ("ZERO", rails.Zero), ("MINUS", rails.Minus), ("OUT", features));
        b.Add(BoardParts.WaitSwitches, "sw2", ("PLUS", rails.Plus), ("ZERO", rails.Zero), ("MINUS", rails.Minus), ("OUT", waits));
        b.Add(BoardParts.ResetButton, "sw3", ("PLUS", rails.Plus), ("OUT", button));
        b.Add(BoardParts.MathSwitch, "sw4", ("PLUS", rails.Plus), ("MINUS", rails.Minus), ("OUT", mathPower));
        b.Add(BoardParts.PullDown, "r2", ("A", button), ("B", rails.Minus));
        b.Add(BoardParts.Debounce, "c3", ("A", button), ("B", rails.Plus));
        b.Add(BoardParts.PullDown, "r3", ("A", stop), ("B", rails.Minus));
        b.Add(BoardParts.DebugConnector, "j2", ("ZERO", rails.Zero), ("STOP", stop), ("STOPPED", u1["STOPPED"]), ("RETIRE", u1["RETIRE"]));
        AddLamp(b, "d2", "r5", diskActive, rails);
        AddLamp(b, "d3", "r6", u1["HALTED"], rails);
        for (int i = 0; i < 3; i++)
        {
            b.Add(BoardParts.PullToZero, "rn" + (i + 1), ("LINES", data[(9 * i)..((9 * i) + 9)]), ("ZERO", rails.Zero));
        }
        b.Add(BoardParts.PullToZero, "rn10", ("LINES", address[0..9]), ("ZERO", rails.Zero));
        b.Add(BoardParts.PullToZero, "rn11", ("LINES", address[9..18]), ("ZERO", rails.Zero));
        b.Add(BoardParts.PullControlToZero, "rn12", ("LINES", Sig.Concat(direction, size)), ("ZERO", rails.Zero));
        for (int chip = 1; chip <= 27; chip++)
        {
            b.Add(BoardParts.Bypass, $"c{chip}1", ("A", rails.Plus), ("B", rails.Zero));
            b.Add(BoardParts.Bypass, $"c{chip}2", ("A", rails.Zero), ("B", rails.Minus));
        }

        b.Output("STOPPED", u1["STOPPED"], NetRole.Control, true);
        b.Output("HALTED", u1["HALTED"], NetRole.Control, true);
        b.Output("RETIRE", u1["RETIRE"], NetRole.Control, true);
        return b.Build();
    }

    private sealed record Rails(Sig Plus, Sig Zero, Sig Minus);

    private static Rails AddSupply(ModuleBuilder b)
    {
        Rails rails = new Rails(
            b.Named("plus_5_volts", b.Add(new ConstDef(1, 1), "supply_plus")["Y"], NetRole.Power),
            b.Named("zero_volts", b.Add(new ConstDef(0, 1), "supply_zero")["Y"], NetRole.Power),
            b.Named("minus_5_volts", b.Add(new ConstDef(-1, 1), "supply_minus")["Y"], NetRole.Power));
        Sig plusIn = b.Wire("plus_9_volts", 1, NetRole.Power);
        Sig minusIn = b.Wire("minus_9_volts", 1, NetRole.Power);
        b.Add(BoardParts.PowerConnector, "j1", ("PLUS9", plusIn), ("ZERO", rails.Zero), ("MINUS9", minusIn), ("SHIELD", rails.Zero));
        b.Add(BoardParts.PlusRegulator, "vr1", ("IN", plusIn), ("ZERO", rails.Zero), ("OUT", rails.Plus));
        b.Add(BoardParts.MinusRegulator, "vr2", ("IN", minusIn), ("ZERO", rails.Zero), ("OUT", rails.Minus));
        b.Add(BoardParts.Bulk, "c4", ("A", plusIn), ("B", rails.Zero));
        b.Add(BoardParts.Bulk, "c5", ("A", rails.Zero), ("B", minusIn));
        b.Add(BoardParts.RegulatorOutput, "c6", ("A", rails.Plus), ("B", rails.Zero));
        b.Add(BoardParts.RegulatorOutput, "c7", ("A", rails.Zero), ("B", rails.Minus));
        Sig lamp = b.Wire("power_lamp", 1, NetRole.Power);
        b.Add(BoardParts.PowerLampResistor, "r4", ("A", rails.Plus), ("B", lamp));
        b.Add(BoardParts.PowerLamp, "d1", ("A", lamp), ("K", rails.Zero));
        return rails;
    }

    private static void AddLamp(ModuleBuilder b, string lamp, string resistor, Sig signal, Rails rails)
    {
        Sig wire = b.Wire(lamp + "_anode", 1, NetRole.Control);
        b.Add(BoardParts.LampResistor, resistor, ("A", signal), ("B", wire));
        b.Add(BoardParts.Lamp, lamp, ("A", wire), ("K", rails.Minus));
    }

    private static void AddMemory(
        ModuleBuilder b,
        bool everyGate,
        Rails rails,
        (string Port, Sig Value)[] common,
        Sig address,
        Sig direction,
        Sig size,
        Sig space,
        Sig waits,
        Sig data,
        Sig ready,
        out (string Port, Sig Value)[] videoMemory)
    {
        Sig fromBanks = b.Wire("from_banks", 27);
        ModuleInstance u3 = b.Add(MemoryController.Module.Value, "u3",
        [
            .. common, ("A", address), ("RW", direction), ("SIZE", size), ("SPACE", space), ("WAITS", waits), ("FROM_BANKS", fromBanks), ("D", data),
        ]);
        b.Drive(ready, u3["READY"]);
        Sig Lane(Sig bus, int bank)
        {
            return bus[(9 * bank)..((9 * bank) + 9)];
        }
        for (int bank = 0; bank < 3; bank++)
        {
            b.Add(everyGate ? MemoryGates.Ram.Value : MacroChips.Ram, "u" + (4 + bank),
                ("ROW", u3["ROW" + bank][0..12]), ("SELECT", u3["RAM"][bank]), ("READ", u3["READ"]), ("WRITE", u3["WRITE"]),
                ("D", Lane(u3["TO_BANKS"], bank)), ("Q", Lane(fromBanks, bank)));
            b.Add(everyGate ? MemoryGates.UpperRam.Value : MacroChips.UpperRam, "u" + (20 + bank),
                ("ROW", u3["ROW" + bank]), ("SELECT", u3["UPPER"][bank]), ("READ", u3["READ"]), ("WRITE", u3["WRITE"]),
                ("D", Lane(u3["TO_BANKS"], bank)), ("Q", Lane(fromBanks, bank)));
        }
        b.Add(everyGate ? MemoryGates.Rom.Value : MacroChips.Rom, "u7",
            ("ROW0", u3["ROW0"][0..8]), ("ROW1", u3["ROW1"][0..8]), ("ROW2", u3["ROW2"][0..8]), ("SELECT", u3["ROM"]), ("READ", u3["READ"]),
            ("Q0", Lane(fromBanks, 0)), ("Q1", Lane(fromBanks, 1)), ("Q2", Lane(fromBanks, 2)));
        videoMemory =
        [
            ("ROW0", u3["ROW0"][0..10]), ("ROW1", u3["ROW1"][0..10]), ("ROW2", u3["ROW2"][0..10]), ("BANK_SELECT", u3["VIDEO"]),
            ("READ", u3["READ"]), ("WRITE", u3["WRITE"]), ("BANK_D", u3["TO_BANKS"]),
            ("Q0", Lane(fromBanks, 0)), ("Q1", Lane(fromBanks, 1)), ("Q2", Lane(fromBanks, 2)),
        ];
        for (int i = 0; i < 3; i++)
        {
            b.Add(BoardParts.PullToZero, "rn" + (i + 4), ("LINES", Lane(fromBanks, i)), ("ZERO", rails.Zero));
        }
    }

    private static void AddDevices(
        ModuleBuilder b,
        bool everyGate,
        Rails rails,
        ModuleInstance u2,
        (string Port, Sig Value)[] common,
        Sig register,
        Sig direction,
        Sig ready,
        Sig data,
        (string Port, Sig Value)[] videoMemory,
        Sig request,
        Sig vector,
        Sig mathPower,
        ModuleInstance u1,
        Sig space,
        Sig blocksDone,
        Sig dropDisk,
        Sig flushHost,
        Sig dropNetwork,
        Sig address,
        Sig size,
        Sig nobody,
        Sig heldBlocks,
        Sig freeNetwork,
        Sig free,
        Sig lent,
        out Sig diskActive)
    {
        Sig word = data[0..18];
        (string Port, Sig Value)[] port = [("REG", register), ("RW", b.Named("port_read_write", u2["PORT_RW"], NetRole.Control)), ("READY", ready)];
        // The chips that can drive the bus themselves are on the wire RW itself.
        (string Port, Sig Value)[] leader = [("REG", register), ("RW", direction), ("READY", ready)];
        (string Port, Sig Value)[] video = [.. videoMemory, ("SELECT", u2["SEL_VIDEO"]), .. port, ("D", word)];
        // SLOT would come from a counter with a clock of its own. The wires show dot 0 of every cycle.
        ModuleInstance u8 = everyGate
            ? b.Add(VideoChip.Module.Value, "u8", [.. common, .. video, ("SLOT", Sig.Repeat(rails.Zero, 3))])
            : b.Add(MacroChips.Video, "u8", video);

        Sig lines = b.Wire("interrupt_lines", InterruptChip.Lines, NetRole.Control, true);
        // 2026-12-26: nine lines were not enough. U24 is the same chip and stands behind U9.
        Sig moreLines = b.Wire("more_interrupt_lines", InterruptChip.Lines, NetRole.Control, true);
        ModuleInstance u24 = b.Add(InterruptChip.Module.Value, "u24",
        [
            .. common, ("LINE", moreLines), ("SELECT", u2["SEL_INTERRUPTS2"]), .. port, ("D", data[0..9]),
            ("SECOND", rails.Plus), ("IRQ_IN", rails.Minus), ("VEC_IN", Sig.Concat(rails.Zero, rails.Zero, rails.Zero, rails.Zero)),
        ]);
        ModuleInstance u9 = b.Add(InterruptChip.Module.Value, "u9",
        [
            .. common, ("LINE", lines), ("SELECT", u2["SEL_INTERRUPTS"]), .. port, ("D", data[0..9]),
            ("SECOND", rails.Minus), ("IRQ_IN", b.Named("interrupt_behind", u24["IRQ"], NetRole.Control)), ("VEC_IN", b.Named("vector_behind", u24["VEC"], NetRole.Data)),
        ]);
        b.Drive(request, u9["IRQ"]);
        b.Drive(vector, u9["VEC"]);
        ModuleInstance u10 = b.Add(TimerChip.Module.Value, "u10", [.. common, ("SELECT", u2["SEL_TIMER"]), .. port, ("D", word)]);
        ModuleInstance u11 = b.Add(InputChip.Module.Value, "u11", [.. common, ("SEL_KEYBOARD", u2["SEL_KEYBOARD"]), ("SEL_MOUSE", u2["SEL_MOUSE"]), .. port, ("D", word)]);
        Sig heldNetwork = b.Wire("hold_network", 1, NetRole.Control, true);
        Sig freeDisk = b.Wire("bus_free_disk", 1, NetRole.Control, true);
        ModuleInstance u12 = b.Add(DiskChip.Module.Value, "u12",
        [
            .. common, ("SELECT", u2["SEL_DISK"]), .. leader, ("D", data), ("HOLD_IN", nobody), ("HLDA_IN", freeDisk), ("LENT", lent), ("HALTED", u1["HALTED"]), ("A", address), ("SIZE", size),
        ]);
        b.Drive(heldNetwork, u12["HOLD_OUT"]);
        ModuleInstance u13 = b.Add(HostChip.Module.Value, "u13", [.. common, ("SELECT", u2["SEL_HOST"]), .. port, ("D", word)]);
        ModuleInstance u14 = b.Add(SystemChip.Module.Value, "u14",
            [.. common, ("SEL_SOUND", u2["SEL_SOUND"]), ("SEL_SYSTEM", u2["SEL_SYSTEM"]), .. port, ("D", word)]);
        Sig serialIn = b.Wire("serial_in", 1);
        Sig serialSense = b.Wire("serial_sense", 1);
        ModuleInstance u15 = b.Add(SerialChip.Module.Value, "u15",
            [.. common, ("SELECT", u2["SEL_SERIAL"]), .. port, ("D", data[0..9]), ("RX", serialIn), ("SENSE", serialSense)]);
        Sig networkIn = b.Wire("network_in", 1);
        Sig networkCarrier = b.Wire("network_carrier", 1, NetRole.Control, true);
        Sig networkStation = b.Wire("network_station", 3, NetRole.Address);
        ModuleInstance u16 = b.Add(NetworkChip.Module.Value, "u16",
            [.. common, ("SELECT", u2["SEL_NETWORK"]), .. leader, ("D", data), ("RX", networkIn), ("RX_ON", networkCarrier), ("STATION", networkStation),
                ("HOLD_IN", heldNetwork), ("HLDA_IN", freeNetwork), ("LENT", lent), ("A", address), ("SIZE", size)]);
        b.Drive(heldBlocks, u16["HOLD_OUT"]);
        b.Drive(freeDisk, u16["HLDA_OUT"]);
        Sig pinsA = b.Wire("pins_a", 9);
        Sig pinsB = b.Wire("pins_b", 9);
        Sig counterIn = b.Wire("counter_in", 3);
        ModuleInstance u17 = b.Add(CounterChip.Module.Value, "u17", [.. common, ("SELECT", u2["SEL_COUNTERS"]), .. port, ("D", word), ("IN", counterIn)]);
        ModuleInstance u18 = b.Add(PinsChip.Module.Value, "u18", [.. common, ("SELECT", u2["SEL_PINS"]), .. port, ("D", data[0..9]), ("A", pinsA), ("B", pinsB)]);
        ModuleInstance u23 = b.Add(ClockChip.Module.Value, "u23", [.. common, ("SELECT", u2["SEL_CLOCK"]), .. port, ("D", word)]);
        b.Drive(dropDisk, u12["DROP"]);
        b.Drive(flushHost, u13["FLUSH"]);
        b.Drive(dropNetwork, u16["DROP"]);
        b.Drive(lines, Sig.Concat(u10["TICK"], u11["IRQ_KEYBOARD"], u12["IRQ"], u11["IRQ_MOUSE"], u13["IRQ"], u15["IRQ"], u16["IRQ"], u17["IRQ"], u18["IRQ"]));
        ModuleInstance u25 = b.Add(MathChip.Module.Value, "u25", [.. common, ("SELECT", u2["SEL_MATH"]), .. port, ("D", word), ("POWER", mathPower)]);
        // 2026-12-31: the only chip that reads all wires of the bus without being asked.
        ModuleInstance u26 = b.Add(WatchChip.Module.Value, "u26",
            [.. common, ("SELECT", u2["SEL_WATCH"]), .. port, ("D", word), ("A", address), ("SIZE", size), ("SPACE", space), ("LENT", lent), ("CODE", u1["CODE"]), ("RETIRE", u1["RETIRE"]), ("HALTED", u1["HALTED"])]);
        b.Add(BinaryChip.Module.Value, "u27", [.. common, ("SELECT", u2["SEL_BINARY"]), .. port, ("D", word)]);
        // 13 to 17 are free and tied to "no".
        b.Drive(moreLines, Sig.Concat(u23["RANG"], blocksDone, u25["DONE"], u26["IRQ"], b.Add(new ConstDef(FreeLines, InterruptChip.Lines - 4), "free_lines")["Y"]));
        diskActive = u12["ACTIVE"];
        b.Add(BoardParts.MonitorConnector, "j5", ("ZERO", rails.Zero), ("RED", u8["RED"]), ("GREEN", u8["GREEN"]), ("BLUE", u8["BLUE"]), ("SYNC", u8["SYNC"]));
        b.Add(BoardParts.DriveConnector, "j6", ("ZERO", rails.Zero), ("ACTIVE", diskActive));
        b.Add(BoardParts.SpeakerConnector, "j8", ("ZERO", rails.Zero), ("LEFT", u14["LEFT"]), ("RIGHT", u14["RIGHT"]));
        ModuleInstance j9 = b.Add(SerialChip.Socket, "j9", ("TX", u15["TX"]), ("RATE", u15["RATE"]));
        b.Drive(serialIn, j9["RX"]);
        b.Drive(serialSense, j9["SENSE"]);
        ModuleInstance j7 = b.Add(NetworkChip.Socket, "j7", ("TX", u16["TX"]), ("TX_ON", u16["TX_ON"]));
        b.Drive(networkIn, j7["RX"]);
        b.Drive(networkCarrier, j7["RX_ON"]);
        b.Drive(networkStation, j7["STATION"]);
        b.Add(PinsChip.Header.Value, "j10",
            ("A", pinsA), ("B", pinsB), ("DRIVES_A", u18["DRIVES_A"]), ("DRIVES_B", u18["DRIVES_B"]), ("OUT", u17["OUT"]), ("IN", counterIn));
        b.Add(BoardParts.PullToZero, "rn7", ("LINES", pinsA), ("ZERO", rails.Zero));
        b.Add(BoardParts.PullToZero, "rn8", ("LINES", pinsB), ("ZERO", rails.Zero));
        b.Add(BoardParts.PullInputsToZero, "rn9", ("LINES", counterIn), ("ZERO", rails.Zero));
    }
}
