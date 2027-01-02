using TernarySim.Circuits;

namespace TernarySim.Hardware.Chips;

/// <summary>
/// The parts between the chips: resistors, capacitors, the crystal, switches, lamps and connectors. They are drawn and explained, but
/// a logic simulation has no use for them. Pins that touch a supply rail are named after it.
/// </summary>
internal static class BoardParts
{
    public static readonly PassiveDef Bypass = Capacitor("C_100N", "capacitor", "100 nF",
        "Bypass capacitor",
        "A small store of charge right beside a chip.",
        "When thousands of gates switch at the same moment, a chip asks for a gulp of current that lasts a few nanoseconds. The supply is centimetres away, and a wire of that length resists sudden changes. "
        + "The capacitor delivers the gulp and is refilled at leisure. Every chip has two of them, because it has two supplies: one between +5 V and 0 V and one between 0 V and -5 V.");

    public static readonly PassiveDef Bulk = Capacitor("C_470U", "electrolytic", "470 µF, 16 V",
        "Bulk capacitor",
        "Smooths the voltage from the power connector.",
        "Large and slow. It covers what the small capacitors cannot: dips that last microseconds to milliseconds, when the whole board suddenly needs more current. Electrolytic capacitors have a plus side and must not be put in the wrong way round.");

    public static readonly PassiveDef RegulatorOutput = Capacitor("C_100U", "electrolytic", "100 µF, 10 V",
        "Regulator output capacitor",
        "Keeps the output of a voltage regulator steady.",
        "A regulator measures its output and corrects it, which takes a few microseconds. This capacitor holds the voltage in the meantime and keeps the regulator from oscillating.");

    public static readonly PassiveDef CrystalLoad = Capacitor("C_27P", "capacitor", "27 pF",
        "Crystal load capacitor",
        "Tunes the crystal to its printed frequency.",
        "A crystal is ground to swing at 5 MHz with 18 pF across it. The two capacitors are in series as seen from the crystal, 27 pF and 27 pF make 13.5 pF, and the pins and traces add about 5 pF.");

    public static readonly PassiveDef Debounce = Capacitor("C_1U", "capacitor", "1 µF",
        "Reset capacitor",
        "Hides the bouncing of the button.",
        "Metal contacts bounce for a few milliseconds when they close. With the 10 kΩ resistor this capacitor needs about 10 ms to change its voltage, so the bounces disappear. It also holds the reset for a moment after power on.");

    public static readonly PassiveDef Crystal = new PassiveDef("XTAL_5M", "crystal", "5.000 MHz", PinTexts.Describe("XTAL_5M", Pins("A", "B")))
    {
        Title = "Crystal",
        Summary = "A slice of quartz that swings 5 million times per second.",
        Doc = "Quartz bends when a voltage is applied and gives a voltage when it bends. At its own frequency it swings with very little push and is off by only a few seconds per day. One swing is one clock cycle.",
    };

    public static readonly PassiveDef Feedback = Resistor("R_1M", "1 MΩ",
        "Feedback resistor",
        "Holds the oscillator's inverter at the middle of its range.",
        "An inverter whose output is led back to its input settles halfway, where the smallest wobble is amplified most. That is how the oscillator starts by itself after power on.");

    public static readonly PassiveDef PullDown = Resistor("R_10K", "10 kΩ",
        "Pull-down resistor",
        "Holds a two-level line at - while nobody drives it.",
        "The reset button and the debug connector only ever pull their line up to +. This resistor brings it back to -5 V when they let go. A floating input would pick up noise and act on it.");

    public static readonly PassiveDef LampResistor = Resistor("R_3K9", "3.9 kΩ",
        "Series resistor",
        "Limits the current through a signal lamp to 2 mA.",
        "The lamp sits between a signal and -5 V. With the signal at + there are 10 V across both, 2 V of them across the lamp. The remaining 8 V over 3.9 kΩ make about 2 mA. With the signal at - there is no voltage and no light.");

    public static readonly PassiveDef PowerLampResistor = Resistor("R_1K5", "1.5 kΩ",
        "Series resistor",
        "Limits the current through the power lamp to 2 mA.",
        "The lamp sits between +5 V and 0 V. It takes 2 V, and the remaining 3 V over 1.5 kΩ make 2 mA.");

    public static readonly PassiveDef PullToZero = new PassiveDef("RN_9X2K2", "resistor", "9 × 2.2 kΩ", PinTexts.Describe("RN_9X2K2",
    [
        new PortDef("LINES", PortDirection.InOut, 9),
        new PortDef("ZERO", PortDirection.In, 1, NetRole.Power),
    ]))
    {
        PullsToZero = "LINES",
        Title = "Pull-to-zero resistors",
        Summary = "Bring nine bus wires back to 0 V when no chip drives them.",
        Doc = "A strip with ten pins: nine resistors and a common one. In this machine that is exactly one tryte.\n\n"
            + "While no driver is on, a bus wire would keep its old charge or drift. The resistors pull it to 0 V within about 0.1 µs (2.2 kΩ and 50 pF of wire). So unused addresses read as 0, "
            + "and a device with only nine data wires still delivers a correct word, because in balanced ternary a small number continues with zeros whatever its sign.",
    };

    public static readonly PassiveDef PullInputsToZero = new PassiveDef("RN_3X2K2", "resistor", "3 × 2.2 kΩ", PinTexts.Describe("RN_3X2K2",
    [
        new PortDef("LINES", PortDirection.InOut, 3),
        new PortDef("ZERO", PortDirection.In, 1, NetRole.Power),
    ]))
    {
        PullsToZero = "LINES",
        Title = "Pull-to-zero resistors",
        Summary = "Bring the three inputs of the counters to 0 V when nothing is plugged in.",
        Doc = "The short sister of the nine-way strips. An open input would pick up noise, and a counter that counts edges would count the noise.",
    };

    public static readonly PassiveDef PullControlToZero = new PassiveDef("RN_2X2K2", "resistor", "2 × 2.2 kΩ", PinTexts.Describe("RN_2X2K2",
    [
        new PortDef("LINES", PortDirection.InOut, 2),
        new PortDef("ZERO", PortDirection.In, 1, NetRole.Power),
    ]))
    {
        PullsToZero = "LINES",
        Title = "Pull-to-zero resistors",
        Summary = "Bring RW and SIZE to 0 V while neither the processor nor the block mover drives them.",
        Doc = "When the bus changes hands, nobody drives these two wires for one cycle. RW at 0 means that nothing happens, so memory and devices keep still in that moment.",
    };

    public static readonly PassiveDef Lamp = new PassiveDef("LED_RED", "led", "red, 2 mA", PinTexts.Describe("LED_RED", Pins("A", "K")))
    {
        Title = "Signal lamp",
        Summary = "Lights up while its signal is +.",
        Doc = "A light-emitting diode. Current passes only from A to K, and about 2 V are lost on the way; that energy becomes light.",
    };

    public static readonly PassiveDef PowerLamp = new PassiveDef("LED_GREEN", "led", "green, 2 mA", PinTexts.Describe("LED_GREEN", Pins("A", "K")))
    {
        Title = "Power lamp",
        Summary = "Lights up while the +5 V supply is on.",
        Doc = "It says only that there is power, not that the machine is working. The lamps for disk and HLT tell more.",
    };

    public static readonly PassiveDef PlusRegulator = Regulator("REG_7805", "7805, +5 V", "POSITIVE",
        "Turns +9 V into a steady +5 V.",
        "The surplus of 4 V becomes heat, which is why this part has a metal tab.");

    public static readonly PassiveDef MinusRegulator = Regulator("REG_7905", "7905, -5 V", "NEGATIVE",
        "Turns -9 V into a steady -5 V.",
        "The mirror image of the +5 V regulator. A ternary machine needs both, because + and - are equally far from 0. The middle level needs no regulator of its own: it is the return wire of the supply.");

    public static readonly PassiveDef FeatureSwitches = Switches("SW_CFG", 5, "5 × 3 positions",
        "Feature switches",
        "Set which speed features the processor uses after a reset.",
        "Switch 1 pipelining, 2 forwarding, 3 branch prediction, 4 instruction cache, 5 data cache. At + the feature is on, at 0 or - it is off. A program can change the setting later through the CFG register.");

    public static readonly PassiveDef WaitSwitches = Switches("SW_WAIT", 2, "2 × 3 positions",
        "Wait-state switches",
        "Set how many extra cycles a memory access takes.",
        "Two three-position switches have nine settings, -4 to 4, for 0 to 8 extra cycles. Slow memory chips need more, fast ones fewer.");

    public static readonly PassiveDef ResetButton = new PassiveDef("SW_RESET", "switch", "push button", PinTexts.Describe("SW_RESET", Pins("PLUS", "OUT")))
    {
        Title = "Reset button",
        Summary = "Connects the reset line to +5 V while it is pressed.",
        Doc = "RAM keeps its contents through a reset. Only the processor and the devices start again.",
    };

    public static readonly PassiveDef MathSwitch = new PassiveDef("SW_MATH", "switch", "2 positions",
        PinTexts.Describe("SW_MATH", [Power("PLUS"), Power("MINUS"), new PortDef("OUT", PortDirection.InOut, 1, NetRole.Control)]))
    {
        Title = "Math chip switch",
        Summary = "Gives the math chip its power, or takes it away.",
        Doc = "With the switch at - U25 is as good as pulled out of its socket: its ports read 0, and programs calculate by software. So the same program can be timed with the chip and without it.",
    };

    public static readonly PassiveDef PowerConnector = Connector("J_POWER", "4-pin DIN",
        "Power connector", "Brings +9 V, 0 V and -9 V from the power supply.",
        [Power("PLUS9"), Power("ZERO"), Power("MINUS9"), Power("SHIELD")]);

    public static readonly PassiveDef DebugConnector = Connector("J_DEBUG", "4-pin header",
        "Debug connector", "Lets an instrument stop the processor between two instructions and see when it has stopped.",
        [Power("ZERO"), new PortDef("STOP", PortDirection.InOut, 1, NetRole.Control), new PortDef("STOPPED", PortDirection.In, 1, NetRole.Control), new PortDef("RETIRE", PortDirection.In, 1, NetRole.Control)]);

    public static readonly PassiveDef MonitorConnector = Connector("J_MONITOR", "11-pin DIN",
        "Monitor connector", "Three wires for each of the three colours, one wire for synchronisation and a ground. The monitor turns the three trits of a colour into one of 27 brightness steps.",
        [Power("ZERO"), new PortDef("RED", PortDirection.In, 3), new PortDef("GREEN", PortDirection.In, 3), new PortDef("BLUE", PortDirection.In, 3), new PortDef("SYNC", PortDirection.In, 1, NetRole.Control)]);

    public static readonly PassiveDef SpeakerConnector = Connector("J_SPEAKER", "3-pin header",
        "Speaker connector", "Leads to the two loudspeakers.",
        [Power("ZERO"), new PortDef("LEFT", PortDirection.In), new PortDef("RIGHT", PortDirection.In)]);

    public static PassiveDef DriveConnector { get; } = Connector("J_DRIVE", "2-pin header",
        "Disk connector", "Tells the disk drive when to run: ACTIVE is + during a transfer, and the drive's own lamp lights up. The data is exchanged inside the disk controller and not on pins.",
        [Power("ZERO"), new PortDef("ACTIVE", PortDirection.In, 1, NetRole.Control)]);

    private static PassiveDef Capacitor(string name, string kind, string value, string title, string summary, string doc)
    {
        return new PassiveDef(name, kind, value, PinTexts.Describe(name, Pins("A", "B"))) { Title = title, Summary = summary, Doc = doc };
    }

    private static PassiveDef Resistor(string name, string value, string title, string summary, string doc)
    {
        return new PassiveDef(name, "resistor", value, PinTexts.Describe(name, Pins("A", "B"))) { Title = title, Summary = summary, Doc = doc };
    }

    private static PassiveDef Regulator(string name, string value, string kind, string summary, string doc)
    {
        return new PassiveDef(name, "regulator", value, PinTexts.Describe(name, [Power("IN"), Power("ZERO"), Power("OUT")]))
        {
            Title = kind == "POSITIVE" ? "Voltage regulator, +5 V" : "Voltage regulator, -5 V",
            Summary = summary,
            Doc = doc,
        };
    }

    private static PassiveDef Switches(string name, int count, string value, string title, string summary, string doc)
    {
        return new PassiveDef(name, "switch", value,
            PinTexts.Describe(name, [Power("PLUS"), Power("ZERO"), Power("MINUS"), new PortDef("OUT", PortDirection.InOut, count, NetRole.Control)]))
        {
            Title = title,
            Summary = summary,
            Doc = doc + " Each switch connects its wire to +5 V, 0 V or -5 V, so one switch sets one trit.",
        };
    }

    private static PassiveDef Connector(string name, string value, string title, string summary, PortDef[] pins)
    {
        return new PassiveDef(name, "connector", value, PinTexts.Describe(name, pins)) { Title = title, Summary = summary };
    }

    private static PortDef[] Pins(string first, string second)
    {
        return [new PortDef(first, PortDirection.InOut), new PortDef(second, PortDirection.InOut)];
    }

    private static PortDef Power(string name)
    {
        return new PortDef(name, PortDirection.InOut, 1, NetRole.Power);
    }
}
