using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>U18: eighteen wires to the outside that a program sets or reads one by one.</summary>
internal static class PinsChip
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    /// <summary>J10 with what is plugged into it.</summary>
    public static readonly Lazy<ModuleDef> Header = new(CreateHeader);

    /// <summary>The far side of the header is not part of the machine, so a behaviour plays it.</summary>
    public static readonly MacroDef Outside = new MacroDef("PinSwitches", PinTexts.Describe("PinSwitches",
    [
        new PortDef("LEVEL_A", PortDirection.Out, 9),
        new PortDef("PLUGGED_A", PortDirection.Out, 9, NetRole.Control, true),
        new PortDef("LEVEL_B", PortDirection.Out, 9),
        new PortDef("PLUGGED_B", PortDirection.Out, 9, NetRole.Control, true),
        new PortDef("LEVEL_IN", PortDirection.Out, 3),
        new PortDef("PLUGGED_IN", PortDirection.Out, 3, NetRole.Control, true),
        new PortDef("SEEN", PortDirection.In, 3),
    ]), ["SEEN"])
    {
        Title = "Switches and lamps outside",
        Summary = "The hand at the switches: what the page \"Pins\" has set.",
        Doc = "This is the edge of the simulated machine. LEVEL is the position of each switch, PLUGGED tells whether anything is connected to that pin at all.",
    };

    private const int Bank = 9;

    private static readonly string[] Letters = ["A", "B"];
    private static readonly Lazy<ModuleDef> AccessModule = new(CreateAccess);
    private static readonly Lazy<ModuleDef> BankModule = new(CreateBank);
    private static readonly Lazy<ModuleDef> InputsModule = new(CreateInputs);
    private static readonly Lazy<ModuleDef> ChangesModule = new(CreateChanges);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("GeneralPins")
        {
            PinDocs = PinTexts.Of("GeneralPins"),
            Title = "General-purpose pins",
            Summary = "Eighteen wires to the outside world. A program decides for each one whether it is an output or an input.",
            Doc = "Every other chip on this board has one purpose. This one has none: its pins go to the header J10, and a lamp, a button, a motor or a sensor can be connected there. What a pin means is up to the program.\n\n"
                + "The pins form two banks of nine, so that trit i of a port is pin i. Each bank has four registers: PINS sets the outputs and reads the levels, DIRECTION makes a pin an output, "
                + "CHANGED remembers which inputs went up or down, and ENABLE lets such a change ask for an interrupt.\n\n"
                + "**What the third level buys.** An output can say plus, minus or nothing, so one wire turns a motor left, right or not at all. CHANGED needs one trit where a binary chip needs two flags, one for rising and one for falling.\n\n"
                + "After a reset all pins are inputs. That is the safe choice: nobody knows yet what is connected, and an input cannot fight with anything.",
        };
        b.ShareClock(oneInput: true);
        b.BufferReset();
        // The board's address and data wires have to charge one gate each here instead of dozens; without that the whole machine would have to slow down.
        Sig register = b.Gate(Gates.Buf, "register_amplifier", b.Input("REG", 2, NetRole.Address));
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        Sig direction = b.Input("RW", 1, NetRole.Control);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig bus = b.InOut("D", Bank);
        Sig written = b.Gate(Gates.Buf, "data_amplifier", bus);
        ModuleInstance access = b.Add(AccessModule.Value, "access", ("REG", register), ("SELECT", select), ("RW", direction), ("READY", ready));
        ModuleInstance[] banks = Letters.Select((string letter) => b.Add(BankModule.Value, "bank_" + letter.ToLowerInvariant(),
            ("D", written), ("PINS", b.InOut(letter, Bank)),
            ("WRITE_PINS", access["WRITE_PINS_" + letter]), ("WRITE_DIRECTION", access["WRITE_DIRECTION_" + letter]),
            ("ACKNOWLEDGE", access["ACKNOWLEDGE_" + letter]), ("WRITE_ENABLE", access["WRITE_ENABLE_" + letter]))).ToArray();

        // Inside the chip yes is + and no is -; a program reads + and 0.
        Sig zero = b.Const(0, 1);
        Sig[] outputs = banks.Select((ModuleInstance bank, int i) => b.Gate(Gates.Max, "direction_word_" + Letters[i].ToLowerInvariant(), bank["DRIVES"], zero)).ToArray();
        Sig[] enables = banks.Select((ModuleInstance bank, int i) => b.Gate(Gates.Max, "enable_word_" + Letters[i].ToLowerInvariant(), bank["ENABLED"], zero)).ToArray();
        ModuleInstance chosen = b.Add(RegisterSelector.For(Bank), "chosen_register", ("REG", register),
            (RegisterSelector.Port(0), banks[0]["LEVEL"]), (RegisterSelector.Port(1), outputs[0]), (RegisterSelector.Port(2), banks[0]["CHANGED"]), (RegisterSelector.Port(3), enables[0]),
            (RegisterSelector.Port(4), b.Const(0, Bank)),
            (RegisterSelector.Port(-1), banks[1]["LEVEL"]), (RegisterSelector.Port(-2), outputs[1]), (RegisterSelector.Port(-3), banks[1]["CHANGED"]), (RegisterSelector.Port(-4), enables[1]));
        b.DriveBus("drive_data", bus, access["READS"], chosen["Q"]);
        for (int i = 0; i < banks.Length; i++)
        {
            b.Output("DRIVES_" + Letters[i], banks[i]["DRIVES"], NetRole.Control, true);
        }
        b.Output("IRQ", b.Or("request", banks[0]["ASKS"], banks[1]["ASKS"]), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateAccess()
    {
        ModuleBuilder b = new ModuleBuilder("PinsAccess")
        {
            Title = "Access to the pins",
            Summary = "Tells reads from writes and finds the register that a write is meant for.",
            Doc = "Bank A has the registers 0 to 3, bank B the registers -1 to -4: PINS, DIRECTION, CHANGED and ENABLE.\n\n"
                + "A read holds the bus as long as the transaction lasts; the register selector needs no help to find the right one. A write takes effect only once, in the cycle in which READY is +. "
                + "The two register trits have three detectors each, and every one of the eight writes needs one answer from each trit.",
        };
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        // 2026-12-26: one reader on the wire that all chips share, not two.
        Sig direction = b.Gate(Gates.Buf, "direction_amplifier", b.Input("RW", 1, NetRole.Control));
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        b.Output("READS", b.And("reads", select, b.Gate(Gates.IsPlus, "is_read", direction)), NetRole.Control, true);
        Sig writes = b.And("writes", select, b.Gate(Gates.Nti, "is_write", direction), ready);
        GateDef[] detectors = [Gates.Nti, Gates.IsZero, Gates.IsPlus];
        string[] levels = ["minus", "zero", "plus"];
        Sig[] low = Enumerable.Range(0, 3).Select((int i) => b.Gate(detectors[i], "low_" + levels[i], register[0])).ToArray();
        Sig[] high = Enumerable.Range(0, 3).Select((int i) => b.Gate(detectors[i], "high_" + levels[i], register[1])).ToArray();
        string[] names = ["WRITE_PINS", "WRITE_DIRECTION", "ACKNOWLEDGE", "WRITE_ENABLE"];
        for (int bank = 0; bank < Letters.Length; bank++)
        {
            for (int i = 0; i < names.Length; i++)
            {
                int number = bank == 0 ? i : -1 - i;
                string name = $"{names[i]}_{Letters[bank]}";
                b.Output(name, b.And(name.ToLowerInvariant(), writes, low[Core.T3.GetTrit(number, 0) + 1], high[Core.T3.GetTrit(number, 1) + 1]), NetRole.Control, true);
            }
        }
        return b.Build();
    }

    private static ModuleDef CreateBank()
    {
        ModuleBuilder b = new ModuleBuilder("PinBank")
        {
            Title = "Bank of nine pins",
            Summary = "The registers of nine pins, their output drivers and their inputs.",
            Doc = "**Out:** the latch holds what the program has written, and a driver per pin puts it on the wire, but only where the pin is an output. Elsewhere the driver lets go, and the wire belongs to whoever is outside.\n\n"
                + "**In:** the wire is always listened to. LEVEL is what the program reads: the latch itself for an output, the wire two cycles ago for an input.\n\n"
                + "So writing PINS never depends on the direction. A careful program writes the level first and makes the pin an output afterwards; then the wire never shows a wrong level, not even for a moment.",
        };
        b.ShareClock();
        b.BufferReset();
        Sig data = b.Input("D", Bank);
        Sig writePins = b.Input("WRITE_PINS", 1, NetRole.Control, true);
        Sig writeDirection = b.Input("WRITE_DIRECTION", 1, NetRole.Control, true);
        Sig acknowledge = b.Input("ACKNOWLEDGE", 1, NetRole.Control, true);
        Sig writeEnable = b.Input("WRITE_ENABLE", 1, NetRole.Control, true);
        Sig pins = b.InOut("PINS", Bank);

        Sig latch = b.Reg("latch", data, writePins, resetTo: 0);
        Sig plus = b.Gate(Gates.IsPlus, "data_plus", data);
        Sig drives = b.Reg("output", plus, writeDirection, resetTo: -1);
        b.Add(VectorCells.Get(Gates.TriState, Bank, []), "drivers", ("EN", drives), ("A", latch), ("Y", pins));

        ModuleInstance inputs = b.Add(InputsModule.Value, "inputs", ("PINS", pins));
        ModuleInstance changes = b.Add(ChangesModule.Value, "changes",
            ("STEP", inputs["STEP"]), ("DRIVES", drives), ("D", data), ("ACKNOWLEDGE", acknowledge));
        Sig enabled = b.Reg("enabled", plus, writeEnable, resetTo: -1);
        Sig asking = b.Gate(Gates.And2, "asking", enabled, changes["WAITS"]);

        b.Output("LEVEL", b.Pick("level", drives, inputs["LEVEL"], latch), NetRole.Data);
        b.Output("DRIVES", drives, NetRole.Control, true);
        b.Output("CHANGED", changes["CHANGED"], NetRole.Data);
        b.Output("ENABLED", enabled, NetRole.Control, true);
        b.Output("ASKS", b.Or("any_asking", Enumerable.Range(0, Bank).Select((int i) => asking[i]).ToArray()), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateInputs()
    {
        ModuleBuilder b = new ModuleBuilder("PinInputs")
        {
            Title = "Inputs",
            Summary = "Brings nine wires from outside in step with the clock and notices when one of them moves.",
            Doc = "The world outside does not know the clock. A level that changes just as a flip-flop takes it can leave that flip-flop between two levels for a moment, which is called metastability. "
                + "So nobody looks at the first one: it gets a whole cycle to make up its mind, and the second one hands a clean level to the rest of the chip. That is why an input is seen two cycles late.\n\n"
                + "The third one remembers how the wire was a cycle earlier. STEP is the sign of now minus before: + when the wire went up, - when it went down, 0 when it did not move. "
                + "An ANY gate gives the sign of a sum of two trits, and turning the older one round makes the sum a difference.",
        };
        Sig pins = b.Input("PINS", Bank);
        Sig first = b.Reg("first", pins, resetTo: 0);
        Sig second = b.Reg("second", first, resetTo: 0);
        Sig before = b.Reg("before", second, resetTo: 0);
        b.Output("LEVEL", second, NetRole.Data);
        b.Output("STEP", b.Gate(Gates.Any, "step", second, b.Gate(Gates.Sti, "minus_before", before)), NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreateChanges()
    {
        ModuleBuilder b = new ModuleBuilder("PinChanges")
        {
            Title = "Changes",
            Summary = "Remembers for each input which way it moved last, until the program has taken note of it.",
            Doc = "A program looks now and then, a button may be pressed and released in between. CHANGED keeps the news: + went up, - went down, 0 nothing new.\n\n"
                + "The program acknowledges by writing back what it has read: every trit that is not 0 clears its pin and leaves the others alone. If the wire moves in that very cycle, the new step wins, because the LEAD gate asks it first. "
                + "So no change is ever forgotten; only two quick ones in a row leave just the later one.\n\n"
                + "The steps of an output are not news, its own program made them. When a pin turns from an output into an input, the step from the old level to the one outside does count.",
        };
        Sig step = b.Input("STEP", Bank);
        Sig drives = b.Input("DRIVES", Bank, NetRole.Control, true);
        Sig data = b.Input("D", Bank);
        Sig acknowledge = b.Input("ACKNOWLEDGE", 1, NetRole.Control, true);
        Sig changed = b.Wire("changed_now", Bank);
        Sig news = b.Gate(Gates.Gate0, "news", b.Not("is_input", drives), step);
        Sig stays = b.Gate(Gates.Or2, "stays", b.Not("no_acknowledge", acknowledge), b.Gate(Gates.IsZero, "not_named", data));
        Sig kept = b.Gate(Gates.Gate0, "kept", stays, changed);
        b.Drive(changed, b.Reg("changed", b.Gate(Gates.Lead, "latest", news, kept), resetTo: 0));
        b.Output("CHANGED", changed, NetRole.Data);
        b.Output("WAITS", b.Not("waits", b.Gate(Gates.IsZero, "nothing_new", changed)), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateHeader()
    {
        ModuleBuilder b = new ModuleBuilder("PinHeader")
        {
            PinDocs = PinTexts.Of("PinHeader"),
            Title = "Pin header",
            Summary = "Two rows of bare pins: 18 of them belong to U18, 6 to the counters of U17. The page \"Pins\" is the bench that is plugged in here.",
            Doc = "Every contact of the bench has a switch with three positions and can also be left open. An open wire is pulled to 0 V by the resistors beside the header.\n\n"
                + "On a real bench there is a resistor of about 1 kΩ in the lead of every switch. Where the chip drives a pin, it wins against that resistor, and nothing breaks. "
                + "This simulation knows only wires that are driven or not, so the bench lets go of a pin as soon as the chip drives it. The 18 DRIVES wires tell it when. They exist only here; a real header does not have them.",
        };
        Sig seen = b.Input("OUT", 3);
        ModuleInstance outside = b.Add(Outside, "bench", ("SEEN", seen));
        foreach (string letter in Letters)
        {
            string name = letter.ToLowerInvariant();
            Sig wires = b.InOut(letter, Bank);
            Sig lets = b.Not("free_" + name, b.Input("DRIVES_" + letter, Bank, NetRole.Control, true));
            Sig closed = b.Gate(Gates.And2, "closed_" + name, outside["PLUGGED_" + letter], lets);
            b.Add(VectorCells.Get(Gates.TriState, Bank, []), "switches_" + name, ("EN", closed), ("A", outside["LEVEL_" + letter]), ("Y", wires));
        }
        b.Add(VectorCells.Get(Gates.TriState, 3, []), "switches_in", ("EN", outside["PLUGGED_IN"]), ("A", outside["LEVEL_IN"]), ("Y", b.InOut("IN", 3)));
        return b.Build();
    }
}

/// <summary>Puts the levels that somebody has set outside on the wires of the header. The fast engine uses the same ones.</summary>
internal sealed class PinSwitchesBehavior : IMacroBehavior
{
    private readonly PinHeader _header;
    private (MacroPort Level, MacroPort Plugged, int First)[] _groups = [];

    public PinSwitchesBehavior(Computer computer)
    {
        _header = computer.Header;
    }

    public void Bind(MacroPins pins)
    {
        _groups = [(pins["LEVEL_A"], pins["PLUGGED_A"], 0), (pins["LEVEL_B"], pins["PLUGGED_B"], 9), (pins["LEVEL_IN"], pins["PLUGGED_IN"], PinHeader.Pins)];
    }

    public void Evaluate()
    {
        foreach ((MacroPort level, MacroPort plugged, int first) in _groups)
        {
            uint all = (1u << level.Width) - 1;
            uint connected = (_header.Connected >> first) & all;
            level.Drive(_header.Read(first, level.Width));
            plugged.Drive(Core.T3.FromPlanes(connected, all & ~connected));
        }
    }

    public void ClockEdge()
    {
    }
}
