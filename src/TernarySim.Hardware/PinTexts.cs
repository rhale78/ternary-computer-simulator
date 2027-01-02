using TernarySim.Circuits;

namespace TernarySim.Hardware;

/// <summary>
/// What each pin is for, in one or two short sentences: what it carries, what +, 0 and - mean on it, and who drives it.
/// A signal that many chips share has its text here once, so that it reads the same everywhere. What only one part has stands
/// under the name of that part, and wins. The parts inside the processor are in PinTexts.Cpu.cs.
/// </summary>
internal static partial class PinTexts
{
    private const string New = "NEXT_";

    /// <summary>Signals of the board that mean the same on every chip.</summary>
    private static readonly Dictionary<string, string> Common = new Dictionary<string, string>
    {
        ["CLK"] = "The clock, 5 million cycles a second, made by U2. It steps through -, 0, +, 0. Every flip-flop takes its new value on the way to +.",
        ["RST"] = "Reset, from U2. At + every register goes back to its first value with the next clock edge. - is normal work.",
        ["A"] = "The address on the bus: which place in memory, or which port. The processor drives it, or the chip that has borrowed the bus (U12, U16 or U19).",
        ["D"] = "Data wires of the bus, lowest trit first. On a write the chip listens. On a read of its ports it drives them, and otherwise it lets go, and resistors pull them to 0.",
        ["RW"] = "The direction on the bus: + read, - write, 0 nothing is going on. The leader of the bus drives it, which is mostly the processor.",
        ["SIZE"] = "How much moves at once: - one tryte, 0 a word (two trytes), + three trytes. The leader of the bus drives it.",
        ["SPACE"] = "What the address means: + a place in memory, - the number of a port. The processor drives it.",
        ["READY"] = "+ in the last cycle of a bus transaction. The clock edge that ends this cycle takes the data. U3 drives it, after the wait states.",
        ["REG"] = "Which of the nine ports of this chip is meant, from -4 to 4: a copy of the two lowest address trits, made by U2.",
        ["SELECT"] = "+ while the processor uses a port of this chip. U2 finds that out from the address. At - the chip takes no notice of the bus.",
        ["IRQ"] = "Interrupt request: + when this chip wants the attention of the processor. It goes to an interrupt controller.",
        ["DROP"] = "+ while this chip writes into memory. The processor then reads the address along, and its caches drop these trytes. It goes to U2.",
        ["HOLD_IN"] = "+ when a chip farther from the processor asks for the bus. This one passes the wish on through HOLD_OUT. At U12 nobody is farther away, and the pin is tied to -.",
        ["HOLD_OUT"] = "+ asks for the bus: for this chip itself, or because HOLD_IN is +. It leads towards the processor.",
        ["HLDA_IN"] = "The answer to HOLD_OUT: + when the processor has let go of the bus and no chip between here and the processor is using it.",
        ["HLDA_OUT"] = "The answer passed on, away from the processor: + when the bus is free and this chip does not use it either.",
        ["LENT"] = "+ while the processor has let go of the bus, no matter for whom. The chip counts its pauses only while this is -.",
        ["ZERO"] = "0 V: the middle one of the three supply levels, and the return path of the current.",
        ["PLUS"] = "+5 V, the level of a +.",
        ["MINUS"] = "-5 V, the level of a -.",
        ["RED"] = "Red part of the dot that is drawn now, from -13 (dark) to 13 (bright). U8 drives it, the monitor shows it.",
        ["GREEN"] = "Green part of the dot that is drawn now, from -13 (dark) to 13 (bright). U8 drives it, the monitor shows it.",
        ["BLUE"] = "Blue part of the dot that is drawn now, from -13 (dark) to 13 (bright). U8 drives it, the monitor shows it.",
        ["SYNC"] = "Keeps the monitor in step: 0 while a line is drawn, - in the pause at the end of a line, + in the pause at the end of a picture.",
        ["TX"] = "Outgoing wire, one trit after the other. The controller drives it, the socket passes it to the other computer.",
        ["RX"] = "Incoming wire, one trit after the other. The socket drives it with what the other computer sends.",
        ["HLDA"] = "+ says that the processor has lent the bus. It answers HOLD.",
        ["STOPPED"] = "+ when the processor stands still: the pipeline is empty and nobody uses the bus. It answers STOP.",
        ["HALTED"] = "+ while the processor sleeps after HLT. It lights the lamp D3. An interrupt wakes it.",
        ["CODE"] = "+ while the processor reads an instruction. For a load or a store it is -. The Z80 had such a pin, too, and called it M1.",
        ["RETIRE"] = "+ in every cycle in which an instruction finishes. Counting them gives the number of instructions done.",
    };

    private static readonly Dictionary<string, string> Bank = new Dictionary<string, string>
    {
        ["ROW"] = "Which tryte of this bank: the address without its lowest trit. U3 drives it.",
        ["SELECT"] = "+ when the wanted tryte lies in this chip. At - the chip neither answers nor stores. U3 drives it.",
        ["READ"] = "+ during a read: the selected chip puts its tryte on Q. U3 drives it.",
        ["WRITE"] = "+ in the last cycle of a write: the selected chip stores D at the clock edge. U3 drives it.",
        ["D"] = "The tryte to store. U3 has already turned it to the right bank.",
        ["Q"] = "The tryte that was read. The chip drives it only while SELECT and READ are +, and lets go otherwise.",
    };

    private static readonly Dictionary<string, string> RomPins = new Dictionary<string, string>
    {
        ["ROW0"] = "Which tryte of bank - (addresses whose lowest trit is -). U3 drives it.",
        ["ROW1"] = "Which tryte of bank 0 (addresses whose lowest trit is 0). U3 drives it.",
        ["ROW2"] = "Which tryte of bank + (addresses whose lowest trit is +). U3 drives it.",
        ["SELECT"] = "One wire for each bank, lowest first: + when the wanted tryte lies there. U3 drives them.",
        ["READ"] = "+ during a read: the selected banks answer. U3 drives it.",
        ["Q0"] = "The tryte read from bank -. Driven only while it is selected and READ is +.",
        ["Q1"] = "The tryte read from bank 0. Driven only while it is selected and READ is +.",
        ["Q2"] = "The tryte read from bank +. Driven only while it is selected and READ is +.",
    };

    private static readonly Dictionary<string, string> VideoPins = new Dictionary<string, string>
    {
        ["ROW0"] = RomPins["ROW0"],
        ["ROW1"] = RomPins["ROW1"],
        ["ROW2"] = RomPins["ROW2"],
        ["Q0"] = RomPins["Q0"],
        ["Q1"] = RomPins["Q1"],
        ["Q2"] = RomPins["Q2"],
        ["BANK_SELECT"] = "One wire for each bank of the video memory, lowest first: + when the wanted tryte lies there. U3 drives them.",
        ["READ"] = "+ during a read of video memory. U3 drives it.",
        ["WRITE"] = "+ in the last cycle of a write to video memory: the selected banks store BANK_D at the clock edge. U3 drives it.",
        ["BANK_D"] = "Three trytes for the video memory, one for each bank. U3 has already turned them to the right banks.",
    };

    private static readonly Dictionary<string, string> TwoWires = new Dictionary<string, string>
    {
        ["A"] = "One of its two ends. This part works the same way round either way.",
        ["B"] = "The other end.",
    };

    private static readonly Dictionary<string, string> Electrolytic = new Dictionary<string, string>
    {
        ["A"] = "The plus side. It must always be the more positive end.",
        ["B"] = "The minus side.",
    };

    private static readonly Dictionary<string, string> LampPins = new Dictionary<string, string>
    {
        ["A"] = "Anode: the current comes in here. The lamp lights up when this end is about 2 V more positive than K.",
        ["K"] = "Cathode: the current leaves here.",
    };

    private static readonly Dictionary<string, string> Strip = new Dictionary<string, string>
    {
        ["LINES"] = "One end of each resistor, on a wire of its own. When nobody drives that wire, it goes to 0 V.",
        ["ZERO"] = "The common end of all resistors, at 0 V.",
    };

    private static readonly Dictionary<string, string> RegulatorPins = new Dictionary<string, string>
    {
        ["IN"] = "The raw voltage from the power connector, 9 V away from zero.",
        ["OUT"] = "The steady voltage for the board, 5 V away from zero.",
    };

    private static readonly Dictionary<string, string> BoardPins = new Dictionary<string, string>
    {
        ["CLK"] = "The wave of the crystal X1. The simulator steps it through -, 0, +, 0. U2 makes the clock of the board from it.",
        ["RST"] = "The reset button: + while it is pressed.",
        ["STOP"] = "+ asks the processor to stop between two instructions. It comes in at the debug connector J2.",
        ["CFG"] = "The five switches SW1, one trit each: pipelining, forwarding, prediction, instruction cache, data cache. + is on. Read during a reset.",
        ["WAITS"] = "The two switches SW2: extra cycles for each bus transaction, less 4. So -4 means none and 4 means eight.",
        ["MATH"] = "The switch SW4: + gives the math chip U25 its power, - makes its socket as good as empty.",
    };

    /// <summary>Texts that belong to one kind of part.</summary>
    private static readonly Dictionary<string, Dictionary<string, string>> Own = new Dictionary<string, Dictionary<string, string>>
    {
        ["TERN1"] = BoardPins,
        ["RamBank"] = Bank,
        ["RamChip"] = Bank,
        ["UpperRamBank"] = Bank,
        ["UpperRamChip"] = Bank,
        ["Rom"] = RomPins,
        ["RomChip"] = RomPins,
        ["VideoController"] = VideoPins,
        ["VideoChip"] = new Dictionary<string, string>(VideoPins)
        {
            ["SLOT"] = "Which dot within the clock cycle is computed, 0 to 5. The board ties it to 0 V, so the wires show the first dot of every cycle.",
        },
        ["SystemController"] = new Dictionary<string, string>
        {
            ["XI"] = "The wave of the crystal X1 comes in here. The simulator steps it through -, 0, +, 0.",
            ["XO"] = "The inverted wave, back to the other end of the crystal. This push keeps it swinging.",
            ["BUTTON"] = "The reset button SW3: + while it is pressed. A resistor pulls it to - otherwise.",
            ["CLK"] = "The clock for all chips of the board: -, 0, +, 0, five million times a second. Every flip-flop takes its new value on the way to +.",
            ["RESET"] = "Reset for all chips: + while the button is pressed and for two more cycles.",
            ["DROP_DISK"] = "+ while the disk controller U12 writes into memory.",
            ["FLUSH_HOST"] = "+ when the host bridge U13 may have written into memory.",
            ["DROP_NETWORK"] = "+ while the network controller U16 writes into memory.",
            ["DROP_BLOCKS"] = "+ while the block mover U19 writes into memory.",
            ["CFLUSH"] = "+ empties both caches of the processor: when FLUSH_HOST is +, or during a reset.",
            ["CDROP"] = "+ while U12, U16 or U19 writes: the caches of the processor drop the trytes at the address on the bus.",
            ["REG"] = "A strong copy of the two lowest address trits for all chips with ports. It says which of its nine ports is meant.",
            ["SEL_PINS"] = Wakes("the pins U18", "-4 to 4"),
            ["SEL_INTERRUPTS"] = Wakes("the interrupt controller U9", "5 to 13"),
            ["SEL_TIMER"] = Wakes("the timer U10", "14 to 22"),
            ["SEL_KEYBOARD"] = Wakes("the keyboard side of U11", "23 to 31"),
            ["SEL_MOUSE"] = Wakes("the mouse side of U11", "32 to 40"),
            ["SEL_VIDEO"] = Wakes("the video chip U8", "41 to 49"),
            ["SEL_DISK"] = Wakes("the disk controller U12", "50 to 58"),
            ["SEL_HOST"] = Wakes("the host bridge U13", "59 to 67"),
            ["SEL_CLOCK"] = Wakes("the clock U23", "68 to 76"),
            ["SEL_SOUND"] = Wakes("the sound side of U14", "77 to 85"),
            ["SEL_SERIAL"] = Wakes("the serial port U15", "86 to 94"),
            ["SEL_SYSTEM"] = Wakes("the system side of U14", "95 to 103"),
            ["SEL_NETWORK"] = Wakes("the network controller U16", "104 to 112"),
            ["SEL_COUNTERS"] = Wakes("the counters U17", "113 to 121"),
            ["SEL_BLOCKS"] = Wakes("the block mover U19", "-13 to -5"),
            ["SEL_INTERRUPTS2"] = Wakes("the second interrupt controller U24", "122 to 130"),
            ["SEL_MATH"] = Wakes("the math chip U25", "140 to 148"),
            ["SEL_WATCH"] = Wakes("the bus watcher U26", "149 to 157"),
            ["SEL_BINARY"] = Wakes("the binary coprocessor U27", "131 to 139"),
            ["PORT_RW"] = "A strong copy of RW for all chips with ports. Without it every one of them would load the wire RW, and the memory would have to wait for that.",
        },
        ["MemoryController"] = new Dictionary<string, string>
        {
            ["WAITS"] = "Extra cycles for each transaction, less 4: -4 means none, 4 means eight. The switches SW2 set it.",
            ["FROM_BANKS"] = "Three trytes from the memory chips, one from each bank: -, 0 and +. A bank that is not selected gives 0.",
            ["TO_BANKS"] = "Three trytes for the memory chips, turned so that each one lies on the wires of its bank.",
            ["D"] = "The data wires of the bus. The chip drives them during a read of memory, with the first tryte on the lowest nine wires.",
            ["ROW0"] = "The place inside bank - of the memory chips.",
            ["ROW1"] = "The place inside bank 0 of the memory chips.",
            ["ROW2"] = "The place inside bank + of the memory chips.",
            ["RAM"] = "Wakes the RAM banks U4, U5 and U6, one wire each: + when a wanted tryte lies there.",
            ["ROM"] = "Wakes the three banks of the ROM U7, one wire each: + when a wanted tryte lies there.",
            ["VIDEO"] = "Wakes the three banks of the video memory in U8, one wire each: + when a wanted tryte lies there.",
            ["UPPER"] = "Wakes the upper RAM banks U20, U21 and U22, one wire each: + when a wanted tryte lies there.",
            ["READ"] = "+ during a read of memory. The selected chips then drive their outputs.",
            ["WRITE"] = "+ in the last cycle of a write to memory. The selected chips store at the clock edge.",
            ["READY"] = "+ in the last cycle of each transaction, for memory and ports alike. This chip counts the wait states and drives it.",
        },
        ["InterruptController"] = new Dictionary<string, string>
        {
            ["LINE"] = "Nine interrupt lines, the most important one first. + asks for an interrupt. The chips of the board drive them.",
            ["IRQ_IN"] = "+ when the controller behind this one has a request. U9 gets it from U24; at U24 it is tied to -.",
            ["VEC_IN"] = "The vector number that belongs to IRQ_IN. It is passed on when no line of this chip is active.",
            ["SECOND"] = "Tells the chip its place: - for U9, which has the lines 0 to 8, + for U24, which has 9 to 17.",
            ["IRQ"] = "+ while an enabled line waits, here or in the controller behind. U24 leads to U9, and U9 to the processor.",
            ["VEC"] = "The vector number of the request that comes first: -10 for line 0, -11 for line 1, and so on.",
        },
        ["Timer"] = new Dictionary<string, string>
        {
            ["TICK"] = "+ for one cycle each time the count is over. This is interrupt line 0, the heartbeat of the operating system.",
        },
        ["InputController"] = new Dictionary<string, string>
        {
            ["SEL_KEYBOARD"] = "+ while the processor uses a port of the keyboard, 23 to 31. U2 drives it.",
            ["SEL_MOUSE"] = "+ while the processor uses a port of the mouse, 32 to 40. U2 drives it.",
            ["IRQ_KEYBOARD"] = "+ as long as a key waits in the queue. This is interrupt line 1.",
            ["IRQ_MOUSE"] = "+ after the mouse has changed, until a program reads EVENTS. This is interrupt line 3.",
        },
        ["DiskController"] = new Dictionary<string, string>
        {
            ["IRQ"] = "+ for one cycle when a transfer has ended, also when an order was refused. This is interrupt line 2.",
            ["ACTIVE"] = "+ while a transfer runs. It lights the lamp D2 and the lamp of the drive.",
            ["HALTED"] = "From the processor: + while it sleeps after HLT. Then nobody needs the bus, and the disk keeps it until the sector is over.",
        },
        ["HostBridge"] = new Dictionary<string, string>
        {
            ["IRQ"] = "+ for one cycle when a request to the shared folder is done. This is interrupt line 4.",
            ["FLUSH"] = "+ when a request is carried out, because the folder may have written into memory. The caches then forget their copies. It goes to U2.",
        },
        ["SystemPort"] = new Dictionary<string, string>
        {
            ["SEL_SOUND"] = "+ while the processor uses a port of the sound, 77 to 85. U2 drives it.",
            ["SEL_SYSTEM"] = "+ while the processor uses a system port, 95 to 103. U2 drives it.",
            ["LEFT"] = "The sound for the left loudspeaker, as quick steps of +, 0 and -. The loudspeaker is slow and hears only their average.",
            ["RIGHT"] = "The same for the right loudspeaker.",
        },
        ["SerialPort"] = new Dictionary<string, string>
        {
            ["SENSE"] = "What is plugged into the socket J9: - nothing, 0 a loopback plug, + a cable.",
            ["IRQ"] = "+ while a received tryte waits and the program has asked for interrupts. This is interrupt line 5.",
            ["RATE"] = "Clock cycles for each trit on the wire. The socket needs it to keep the same speed.",
        },
        ["SerialSocket"] = new Dictionary<string, string>
        {
            ["SENSE"] = "What is plugged in here: - nothing, 0 a loopback plug, + a cable. U15 reads it.",
            ["RATE"] = "Clock cycles for each trit on the wire, from U15.",
        },
        ["NetworkPort"] = new Dictionary<string, string>
        {
            ["RX_ON"] = "Incoming carrier: + as long as a frame of another computer arrives. Only then RX counts.",
            ["TX_ON"] = "Outgoing carrier: + as long as this chip sends a frame.",
            ["STATION"] = "The number of this computer on the network, 1 to 13, or 0 without a cable. The socket J7 gives it.",
            ["IRQ"] = "+ while a frame waits or the sender is at rest, as the program has asked for it. This is interrupt line 6.",
        },
        ["NetworkSocket"] = new Dictionary<string, string>
        {
            ["TX_ON"] = "Outgoing carrier: + as long as U16 sends a frame.",
            ["RX_ON"] = "Incoming carrier: + as long as a frame of another computer arrives.",
            ["STATION"] = "The number of this computer on the network, 1 to 13, or 0 without a cable.",
        },
        ["Counters"] = new Dictionary<string, string>
        {
            ["IN"] = "Three inputs from the header J10, one for each counter. A counter can count the steps to + on its input.",
            ["OUT"] = "Three outputs to the header J10, one for each counter: + while its count is above COMPARE, - while it is not, 0 while it stands still.",
            ["IRQ"] = "+ while a counter that may interrupt has come to its end and nobody has acknowledged it. This is interrupt line 7.",
        },
        ["GeneralPins"] = new Dictionary<string, string>
        {
            ["A"] = "Nine free pins, bank A. A program decides for each one whether it is an output of this chip or an input from outside.",
            ["B"] = "Nine free pins, bank B. A program decides for each one whether it is an output of this chip or an input from outside.",
            ["DRIVES_A"] = "One wire for each pin of bank A: + while this chip drives it, - while it is an input.",
            ["DRIVES_B"] = "One wire for each pin of bank B: + while this chip drives it, - while it is an input.",
            ["IRQ"] = "+ while a watched input has changed and nobody has acknowledged it. This is interrupt line 8.",
        },
        ["PinHeader"] = new Dictionary<string, string>
        {
            ["A"] = "The nine pins of bank A. U18 drives those that are outputs, your circuit the others.",
            ["B"] = "The nine pins of bank B. U18 drives those that are outputs, your circuit the others.",
            ["DRIVES_A"] = "+ for each pin of bank A that U18 drives. The switches outside then keep their hands off.",
            ["DRIVES_B"] = "+ for each pin of bank B that U18 drives. The switches outside then keep their hands off.",
            ["OUT"] = "The outputs of the three counters in U17.",
            ["IN"] = "The inputs of the three counters in U17. Without a wire from outside they rest at 0.",
        },
        ["PinSwitches"] = new Dictionary<string, string>
        {
            ["LEVEL_A"] = "The level that your switches or wires give to each pin of bank A.",
            ["LEVEL_B"] = "The level that your switches or wires give to each pin of bank B.",
            ["LEVEL_IN"] = "The level that your switches or wires give to each counter input.",
            ["PLUGGED_A"] = "+ for each pin of bank A to which something is connected.",
            ["PLUGGED_B"] = "+ for each pin of bank B to which something is connected.",
            ["PLUGGED_IN"] = "+ for each counter input to which something is connected.",
            ["SEEN"] = "The outputs of the three counters, for the lamps and wires outside.",
        },
        ["BlockMover"] = new Dictionary<string, string>
        {
            ["DONE"] = "+ for one cycle when a transfer is finished and the order asked for an interrupt. This is interrupt line 10.",
        },
        ["RealTimeClock"] = new Dictionary<string, string>
        {
            ["RANG"] = "+ from the moment the alarm goes off until a program turns it off. This is interrupt line 9.",
        },
        ["MathChip"] = new Dictionary<string, string>
        {
            ["POWER"] = "From the switch SW4. At - the chip is as good as pulled out of its socket: it drives nothing, hears nothing and forgets everything.",
            ["DONE"] = "+ for one cycle when a result is there and the order asked for an interrupt. This is interrupt line 11.",
        },
        ["BinaryChip"] = new Dictionary<string, string>
        {
            ["SELECT"] = "+ when a program uses one of the ports 131 to 139.",
        },
        ["BusWatcher"] = new Dictionary<string, string>
        {
            ["A"] = "The address on the bus. All other chips on it want to know whether they are meant; this one only reads along.",
            ["SELECT"] = "+ when a program uses one of the ports 149 to 157.",
            ["LENT"] = "+ while another chip than the processor has the bus. A transfer then does not count for the processor, but a watched place notices it.",
            ["CODE"] = "From the processor: + while it reads an instruction.",
            ["RETIRE"] = "From the processor: + in every cycle in which an instruction finishes.",
            ["HALTED"] = "From the processor: + while it sleeps after HLT.",
            ["IRQ"] = "+ while a watched place was touched, the program wants an interrupt for that, and nobody has acknowledged it. This is interrupt line 12.",
        },
        ["XTAL_5M"] = new Dictionary<string, string>
        {
            ["A"] = "The end at XI of U2, where the wave goes into the clock circuit.",
            ["B"] = "The end at XO of U2, which gives the crystal a push in every swing.",
        },
        ["C_100N"] = TwoWires,
        ["C_1U"] = TwoWires,
        ["C_27P"] = TwoWires,
        ["C_100U"] = Electrolytic,
        ["C_470U"] = Electrolytic,
        ["R_10K"] = TwoWires,
        ["R_1K5"] = TwoWires,
        ["R_1M"] = TwoWires,
        ["R_3K9"] = TwoWires,
        ["RN_9X2K2"] = Strip,
        ["RN_3X2K2"] = Strip,
        ["RN_2X2K2"] = Strip,
        ["LED_RED"] = LampPins,
        ["LED_GREEN"] = LampPins,
        ["REG_7805"] = RegulatorPins,
        ["REG_7905"] = RegulatorPins,
        ["SW_CFG"] = new Dictionary<string, string> { ["OUT"] = "One wire for each switch, at the level that the switch has chosen. It leads to CFG of the processor." },
        ["SW_WAIT"] = new Dictionary<string, string> { ["OUT"] = "One wire for each switch, at the level that the switch has chosen. It leads to WAITS of U3." },
        ["SW_MATH"] = new Dictionary<string, string> { ["OUT"] = "The level that the switch has chosen: + or -. It leads to POWER of U25." },
        ["SW_RESET"] = new Dictionary<string, string> { ["OUT"] = "Connected to PLUS while the button is pressed, and to nothing otherwise. A resistor then pulls the wire to -." },
        ["J_POWER"] = new Dictionary<string, string>
        {
            ["PLUS9"] = "+9 V from the power supply, before the regulator VR1.",
            ["MINUS9"] = "-9 V from the power supply, before the regulator VR2.",
            ["SHIELD"] = "The metal shell of the plug. It is joined to 0 V and keeps noise out.",
        },
        ["J_DEBUG"] = new Dictionary<string, string>
        {
            ["STOP"] = "An instrument sets + here to stop the processor between two instructions. A resistor pulls it to - otherwise.",
        },
        ["J_SPEAKER"] = new Dictionary<string, string> { ["LEFT"] = "The sound for the left side from U14, as quick steps of +, 0 and -. The loudspeaker hears their average.", ["RIGHT"] = "The same for the right side." },
        ["J_DRIVE"] = new Dictionary<string, string> { ["ACTIVE"] = "+ while a transfer runs. U12 drives it, and the lamp of the drive lights up." },
    };

    private static string Wakes(string chip, string ports)
    {
        return $"+ while the processor uses a port of {chip}, {ports}. - lets the chip sleep.";
    }

    /// <summary>The parts that have texts of their own.</summary>
    public static IEnumerable<KeyValuePair<string, Dictionary<string, string>>> Parts => Own.Concat(InProcessor);

    /// <summary>
    /// The texts for the pins of a part: its own first, then those that many parts share. Nothing for a pin that nobody has described.
    /// A pin NEXT_x of a pipeline register is what will be x after the clock edge.
    /// </summary>
    public static Func<string, string> Of(string part)
    {
        bool inside = InProcessor.TryGetValue(part, out Dictionary<string, string>? own);
        own ??= Own.GetValueOrDefault(part);
        return (string pin) => own?.GetValueOrDefault(pin)
            ?? (inside ? Pipeline.GetValueOrDefault(pin) : null)
            ?? Common.GetValueOrDefault(pin)
            ?? (inside && pin.StartsWith(New, StringComparison.Ordinal) ? $"What {pin[New.Length..]} becomes at the next clock edge, if LOAD is +. The stage before drives it." : "");
    }

    /// <summary>The same for a list of pins, as macros and passive parts have it.</summary>
    public static PortDef[] Describe(string part, IEnumerable<PortDef> pins)
    {
        Func<string, string> texts = Of(part);
        return [.. pins.Select((PortDef pin) => pin with { Doc = texts(pin.Name) })];
    }
}
