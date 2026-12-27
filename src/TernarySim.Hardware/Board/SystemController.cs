using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;

namespace TernarySim.Hardware.Chips;

/// <summary>U2: clock, reset, port select and the cache-flush line.</summary>
internal static class SystemController
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    /// <summary>Select output and device number k for each device behind the ports.</summary>
    public static readonly IReadOnlyList<(string Name, int Number)> Devices =
    [
        ("PINS", 0), ("INTERRUPTS", 1), ("TIMER", 2), ("KEYBOARD", 3), ("MOUSE", 4), ("VIDEO", 5),
        ("DISK", 6), ("HOST", 7), ("CLOCK", 8), ("SOUND", 9), ("SERIAL", 10), ("SYSTEM", 11), ("NETWORK", 12),
        ("COUNTERS", 13), ("BLOCKS", -1), ("INTERRUPTS2", 14), ("MATH", 16),
    ];

    private static readonly Lazy<ModuleDef> ClockModule = new(CreateClock);
    private static readonly Lazy<ModuleDef> ResetModule = new(CreateReset);
    private static readonly Lazy<ModuleDef> DecoderModule = new(CreateDecoder);
    private static readonly Lazy<ModuleDef> ActiveModule = new(CreateActive);
    private static readonly Lazy<ModuleDef> LevelsModule = new(CreateLevels);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("SystemController")
        {
            PinDocs = PinTexts.Of("SystemController"),
            Title = "Clock, reset and port select",
            Summary = "Makes the clock and the reset signal, and wakes the chip whose port is being used.",
            Doc = "The small jobs that every chip on the board relies on, together in one place: the clock comes from the crystal, the reset from the button, "
                + "the select lines from the address bus, and the cache flush from the four devices that write memory without the processor. A reset empties the caches too.\n\n"
                + "REG is a stronger copy of the two lowest address trits for all chips with ports. They only need those two to pick a register, and the address bus has a dozen readers less to charge. PORT_RW is the same for the direction.",
        };
        Sig crystal = b.Input("XI", 1, NetRole.Clock);
        Sig button = b.Input("BUTTON", 1, NetRole.Control, true);
        Sig address = b.Input("A", 18, NetRole.Address);
        Sig space = b.Input("SPACE", 1, NetRole.Control, true);
        Sig direction = b.Input("RW", 1, NetRole.Control);
        Sig flushDisk = b.Input("FLUSH_DISK", 1, NetRole.Control, true);
        Sig flushHost = b.Input("FLUSH_HOST", 1, NetRole.Control, true);
        Sig flushNetwork = b.Input("FLUSH_NETWORK", 1, NetRole.Control, true);
        Sig flushBlocks = b.Input("FLUSH_BLOCKS", 1, NetRole.Control, true);

        ModuleInstance clock = b.Add(ClockModule.Value, "oscillator", ("XI", crystal));
        b.Output("XO", clock["XO"], NetRole.Clock);
        b.Output("CLK", clock["CLOCK"], NetRole.Clock);
        Sig reset = b.Add(ResetModule.Value, "reset", ("BUTTON", button))["RESET"];
        b.Output("RESET", reset, NetRole.Control, true);
        ModuleInstance decoder = b.Add(DecoderModule.Value, "decoder", ("A", address), ("SPACE", space), ("RW", direction));
        foreach ((string name, int _) in Devices)
        {
            b.Output("SEL_" + name, decoder[name], NetRole.Control, true);
        }
        // 2026-12-25: the chips with ports used to hang on the address bus itself, which became too slow for them with U19.
        b.Output("REG", b.Gate(Gates.Buf, "register_amplifier", address[0..2]), NetRole.Address);
        // 2026-12-26: with U25 the wire RW had become so slow that every access to memory felt it.
        b.Output("PORT_RW", b.Gate(Gates.Buf, "direction_amplifier", direction), NetRole.Control);
        b.Output("CFLUSH", b.Or("flush", flushDisk, flushHost, flushNetwork, flushBlocks, reset), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateClock()
    {
        ModuleBuilder b = new ModuleBuilder("Oscillator")
        {
            Title = "Clock oscillator",
            Summary = "Keeps the crystal swinging and turns its smooth wave into a three-level clock.",
            Doc = "The inverter and the crystal push each other back and forth 5 million times per second. The voltage at XI is a sine wave.\n\n"
                + "A binary circuit cuts such a wave into high and low. A ternary buffer has two thresholds, at half a unit above and below zero, so the same wave comes out as `-`, `0`, `+`, `0`. "
                + "The sine spends a third of its time above the upper threshold, a third below the lower one and a sixth on each passage in between. "
                + "Those passages are the gap in which both latches of every flip-flop are closed. Binary designs build a special circuit to get such a gap; here the shape of the wave provides it.\n\n"
                + "In the simulation the wave itself is not computed. The simulator steps XI through the four levels.",
        };
        Sig crystal = b.Input("XI", 1, NetRole.Clock);
        b.Output("XO", b.Gate(Gates.Sti, "amplifier", crystal), NetRole.Clock);
        b.Output("CLOCK", b.Gate(Gates.Buf, "squarer", crystal), NetRole.Clock);
        return b.Build();
    }

    private static ModuleDef CreateReset()
    {
        ModuleBuilder b = new ModuleBuilder("ResetSynchronizer")
        {
            Title = "Reset",
            Summary = "Brings the reset button in step with the clock and holds the reset for two more cycles.",
            Doc = "A finger does not know about the clock. If the button were released just as the clock rises, some flip-flops would see the reset and others not. "
                + "Two flip-flops in a row take care of that: all chips see RESET end in the same cycle.",
        };
        // 2026-12-26: without a buffer these two would hear the clock long before all others.
        b.ShareClock();
        Sig button = b.Input("BUTTON", 1, NetRole.Control, true);
        FlopDef flop = Flops.Get(false, 1);
        Sig first = b.Add(flop, "first", ("D", b.Const(-1, 1)), ("RST", button))["Q"];
        Sig second = b.Add(flop, "second", ("D", first), ("RST", button))["Q"];
        b.Output("RESET", second, NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateDecoder()
    {
        ModuleBuilder b = new ModuleBuilder("PortDecoder")
        {
            Title = "Port decoder",
            Summary = "Finds the device a port number belongs to.",
            Doc = "Port = 9 · device + register, with register from -4 to 4. So the two lowest trits are the register and the next ones are the device number: "
                + "the address is already sorted, and the device number only has to be recognised.\n\n"
                + "Three detectors per trit answer whether it is -, 0 or +, and each device needs one answer from each of three trits. A fourth trit, looked at together with the empty rest of the address, "
                + "tells the devices -13 to 13 from those from 14 on. No chip is selected unless the bus is really used for a port.",
        };
        Sig address = b.Input("A", 18, NetRole.Address);
        Sig space = b.Input("SPACE", 1, NetRole.Control, true);
        Sig direction = b.Input("RW", 1, NetRole.Control);
        // 2026-12-26: device numbers had three trits, and all of them were in use.
        ModuleInstance active = b.Add(ActiveModule.Value, "active", ("UPPER", address[5..18]), ("SPACE", space), ("RW", direction));
        string[] levels = ["MINUS", "ZERO", "PLUS"];
        // 2026-12-26: one reader on each of these address wires, not three.
        Sig numbers = b.Gate(Gates.Buf, "number_amplifier", address[2..5]);
        ModuleInstance[] trits = Enumerable.Range(0, 3).Select((int i) => b.Add(LevelsModule.Value, "trit" + i, ("T", numbers[i]))).ToArray();
        foreach ((string name, int number) in Devices)
        {
            Sig[] match = Enumerable.Range(0, 3).Select((int i) => trits[i][levels[Core.T3.GetTrit(number, i) + 1]]).ToArray();
            b.Output(name, b.And("select_" + name.ToLowerInvariant(), active[number > 13 ? "HIGH" : "ACTIVE"], match[0], match[1], match[2]), NetRole.Control, true);
        }
        return b.Build();
    }

    private static ModuleDef CreateLevels()
    {
        ModuleBuilder b = new ModuleBuilder("TritLevels")
        {
            Title = "What the trit is",
            Summary = "Three yes-or-no answers about one trit: is it -, is it 0, is it +?",
            Doc = "Exactly one of the three outputs is + at any time. A binary decoder needs two answers for each wire, a ternary one three. In return three trits tell 27 devices apart, where three bits tell 8.",
        };
        Sig trit = b.Input("T", 1, NetRole.Address);
        b.Output("MINUS", b.Gate(Gates.Nti, "is_minus", trit), NetRole.Control, true);
        b.Output("ZERO", b.Gate(Gates.IsZero, "is_zero", trit), NetRole.Control, true);
        b.Output("PLUS", b.Gate(Gates.IsPlus, "is_plus", trit), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateActive()
    {
        ModuleBuilder b = new ModuleBuilder("PortActive")
        {
            Title = "Port in use",
            Summary = "+ while the bus carries a port number that can belong to a device.",
            Doc = "SPACE is - for ports and + for memory. RW is 0 when nothing happens; then no chip may be selected. And the highest twelve trits must all be 0, or port 9 would also answer to 9 + 729, 9 + 1458 and so on.\n\n"
                + "The trit below them, the fourth of the device number, decides between the two answers: ACTIVE for 0, HIGH for +.",
        };
        Sig address = b.Input("UPPER", 13, NetRole.Address);
        Sig space = b.Input("SPACE", 1, NetRole.Control, true);
        Sig direction = b.Input("RW", 1, NetRole.Control);
        Sig upper = b.Gate(Gates.IsZero, "upper_zero", address);
        Sig[] zeros = Enumerable.Range(1, upper.Width - 1).Select((int i) => upper[i]).ToArray();
        Sig inUse = b.And("active", b.Not("is_port", space), b.Not("in_use", b.Gate(Gates.IsZero, "idle", direction)), b.And("small", zeros));
        b.Output("ACTIVE", b.And("active_low", inUse, upper[0]), NetRole.Control, true);
        b.Output("HIGH", b.And("active_high", inUse, b.Gate(Gates.IsPlus, "fourth_plus", address[0])), NetRole.Control, true);
        return b.Build();
    }
}
