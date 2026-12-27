using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>
/// U8 made of gates, for a board that is built with CpuOptions.EveryGate. The usual board has the same chip as one part, <see cref="MacroChips.Video"/>.
/// </summary>
internal static class VideoChip
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    /// <summary>The number of pictures so far follows real time, so it comes from outside the machine.</summary>
    public static readonly MacroDef Frames = new MacroDef("PictureCount",
    [
        new PortDef("COUNT", PortDirection.Out, Word),
    ])
    {
        Title = "Picture count",
        Summary = "Sixty per second of real time since the start.",
        Doc = "This is the edge of the simulated machine. Programs use the count to move things at an even pace, and it must not run slower when the simulation does. "
            + "The counters of the beam in this chip count clock cycles; they would do the same job if the machine ran at full speed.",
    };

    public static readonly MacroDef Characters = new MacroDef("CharacterRom",
    [
        new PortDef("CHARACTER", PortDirection.In, 9, NetRole.Address),
        new PortDef("ROW", PortDirection.In, 3, NetRole.Address),
        new PortDef("DOTS", PortDirection.Out, 9),
    ])
    {
        Title = "Character memory",
        Summary = "The drawing of every character: 16 rows of nine dots.",
        Doc = "The code of the character and the row together are the address, and one tryte comes out: nine dots, the leftmost one in the highest trit. A dot is - for dark, 0 for half and + for full, so that slanted lines look smooth.\n\n"
            + "The rows count from -13, the top one, to 2. Codes without a drawing show a small box. "
            + "The contents are an array of numbers, not transistors: 19,683 characters with 16 rows are 2.8 million trits.",
    };

    public static readonly MacroDef Palette = new MacroDef("PaletteMemory",
    [
        new PortDef("INDEX", PortDirection.In, 3, NetRole.Address),
        new PortDef("WRITE", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("D", PortDirection.In, 9),
        new PortDef("Q", PortDirection.Out, 9),
        new PortDef("FRONT", PortDirection.In, 3, NetRole.Address),
        new PortDef("FRONT_COLOUR", PortDirection.Out, 9),
        new PortDef("BACK", PortDirection.In, 3, NetRole.Address),
        new PortDef("BACK_COLOUR", PortDirection.Out, 9),
    ], ["WRITE", "D"])
    {
        AnswersTo = new Dictionary<string, string[]> { ["Q"] = ["INDEX"], ["FRONT_COLOUR"] = ["FRONT"], ["BACK_COLOUR"] = ["BACK"] },
        Title = "Palette memory",
        Summary = "27 colours of nine trits: three trits each for red, green and blue.",
        Doc = "A memory with three doors. The processor reads and writes the colour INDEX, and at the same time the dot on its way to the monitor looks up its front and its back colour. "
            + "Three trits name one of 27 colours; the colour itself has nine, so a program can choose the 27 out of 19,683.",
    };

    private const int Word = 18;

    private static readonly Lazy<ModuleDef> AccessModule = new(CreateAccess);
    private static readonly Lazy<ModuleDef> RegistersModule = new(CreateRegisters);
    private static readonly Lazy<ModuleDef> ModeModule = new(CreateMode);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("VideoChip")
        {
            PinDocs = PinTexts.Of("VideoChip"),
            Title = "Video controller, every gate",
            Summary = "177,147 trytes of video memory and the circuit that turns them into a picture, gate by gate.",
            Doc = "**Slow part, one step for each clock cycle.** The beam counters know which dot comes in two cycles. The address generator makes the place in the video memory out of that, three trytes are fetched, and in text mode the character memory turns the first of them into nine dots. All this waits in the window until the beam is there.\n\n"
                + "**Fast part, one step for each dot.** Five or six dots go by in one clock cycle. SLOT says which of them is meant: the dot picker takes it out of the window, the palette gives it a colour, and the mixer finds the shades between two colours.\n\n"
                + "On a real board SLOT would come from a counter with a clock of 28 MHz. The simulated board has one clock, so SLOT stays at 0, and the four monitor wires show the first dot of each cycle.",
        };
        b.ShareClock(oneInput: true);
        b.BufferReset();
        Sig[] rows = Enumerable.Range(0, 3).Select((int i) => b.Input("ROW" + i, VideoMemory.RowTrits, NetRole.Address)).ToArray();
        Sig bankSelect = b.Input("BANK_SELECT", 3, NetRole.Control, true);
        Sig read = b.Input("READ", 1, NetRole.Control, true);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig bankData = b.Input("BANK_D", 27);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        Sig register = b.Gate(Gates.Buf, "register_amplifier", b.Input("REG", 2, NetRole.Address));
        Sig direction = b.Input("RW", 1, NetRole.Control);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig bus = b.InOut("D", Word);
        Sig slot = b.Input("SLOT", 3, NetRole.Address);

        ModuleInstance access = b.Add(AccessModule.Value, "access", ("REG", register), ("SELECT", select), ("RW", direction), ("READY", ready));
        // The data wires of the board have to charge only this one gate each.
        Sig written = b.Gate(Gates.Buf, "data_amplifier", bus);
        Sig colour = b.Wire("palette_answer", 9);
        ModuleInstance registers = b.Add(RegistersModule.Value, "registers",
            ("D", written), ("REG", register), ("WRITE_MODE", access["WRITE_MODE"]), ("WRITE_START", access["WRITE_START"]),
            ("WRITE_CURSOR", access["WRITE_CURSOR"]), ("WRITE_SHAPE", access["WRITE_SHAPE"]), ("WRITE_INDEX", access["WRITE_INDEX"]), ("WRITE_BORDER", access["WRITE_BORDER"]),
            ("COLOUR", colour), ("FRAME", b.Add(Frames, "frames")["COUNT"]));
        b.DriveBus("drive_data", bus, access["READS"], registers["Q"]);
        Sig kind = b.Named("kind", registers["MODE"][0], NetRole.Control);

        // Two cycles ahead: where the beam will be, and the trytes for that place.
        ModuleInstance beam = b.Add(VideoCounters.Module.Value, "beam");
        ModuleInstance place = b.Add(VideoFetch.Address.Value, "address",
            ("KIND", kind), ("TEXT", beam["TEXT"]), ("FINE", beam["FINE"]), ("BLOCK", beam["BLOCK"]), ("LINE", beam["LINE"]), ("CELL_ROW", beam["CELL_ROW"]), ("START", registers["START"][0..11]));
        ModuleInstance edges = b.Add(VideoFetch.Edges.Value, "edges",
            ("KIND", kind), ("TEXT", beam["TEXT"]), ("FINE", beam["FINE"]), ("BLOCK", beam["BLOCK"]), ("BELOW", beam["LINE"][5]));
        Sig atCursor = b.Add(VideoFetch.CursorMatch.Value, "cursor_match", ("CELL", place["CELL"]), ("CURSOR", registers["CURSOR"]))["HERE"];
        ModuleInstance memory = b.Add(VideoMemory.Module.Value, "memory",
        [
            .. rows.Select((Sig row, int i) => ("ROW" + i, row)), ("BANK_SELECT", bankSelect), ("READ", read), ("WRITE", write), ("BANK_D", bankData), ("ADDRESS", place["ADDRESS"]),
        ]);
        for (int i = 0; i < 3; i++)
        {
            b.Output("Q" + i, memory["Q" + i], triState: true);
        }

        // One cycle ahead: three trytes, and in text the dots of the first one.
        Sig fetched = b.Reg("fetched", memory["PICTURE"]);
        Sig fetchedPlace = b.Reg("fetched_place", edges["LOW"]);
        Sig dots = b.Add(Characters, "characters", ("CHARACTER", fetched[0..9]), ("ROW", beam["GLYPH_ROW"]))["DOTS"];
        Sig glyph = b.Add(VideoFetch.Style.Value, "style",
            ("DOTS", dots), ("STYLE", fetched[15..18]), ("ROW", beam["GLYPH_ROW"]), ("AT_CURSOR", b.Reg("fetched_cursor", atCursor)), ("SHAPE", registers["SHAPE"]), ("BLINK_ON", beam["BLINK_ON"]))["GLYPH"];
        Sig isText = b.Gate(Gates.IsZero, "is_text", kind);

        // The present cycle.
        Sig window = b.Reg("window", Sig.Concat(b.Pick("glyph_or_tryte", isText, fetched[0..9], glyph), fetched[9..27]));
        Sig windowPlace = b.Reg("window_place", fetchedPlace);
        Sig windowSeen = b.Reg("window_seen", b.Reg("fetched_seen", edges["SEEN"]));
        Sig moves = b.Not("next_cell", b.Gate(Gates.Same, "same_cell", fetchedPlace[2], windowPlace[2]));
        // Of the attribute the colours and the weight are still needed.
        Sig next = Sig.Concat(window[0..15], window[17], windowSeen[0]);
        Sig cell = b.Reg("cell", next, moves);

        ModuleInstance dot = b.Add(VideoDots.Picker.Value, "dot",
            ("SLOT", slot), ("KIND", kind), ("PLACE", windowPlace[0..2]), ("CELL", cell), ("NEXT", next), ("WINDOW", window), ("WINDOW_SEEN", windowSeen));
        ModuleInstance palette = b.Add(Palette, "palette",
            ("INDEX", registers["INDEX"]), ("WRITE", access["WRITE_COLOUR"]), ("D", written[0..9]), ("Q", colour), ("FRONT", dot["FRONT"]), ("BACK", dot["BACK"]));
        Sig mixed = b.Add(VideoDots.Mixer.Value, "mixer",
            ("LEVEL", dot["LEVEL"]), ("FAINT", dot["FAINT"]), ("FRONT", palette["FRONT_COLOUR"]), ("BACK", palette["BACK_COLOUR"]))["COLOUR"];
        Sig shown = b.Pick("colour_or_tryte", b.Gate(Gates.IsPlus, "is_blocks", kind), mixed, dot["TRYTE"]);
        // Black is - on all nine wires, so the lower of the two is black wherever there is no picture.
        Sig wires = b.Gate(Gates.Min, "black_outside", shown, dot["SEEN"]);
        b.Output("RED", wires[6..9], NetRole.Data);
        b.Output("GREEN", wires[3..6], NetRole.Data);
        b.Output("BLUE", wires[0..3], NetRole.Data);
        b.Output("SYNC", b.Reg("window_sync", b.Reg("fetched_sync", beam["SYNC"])), NetRole.Control);
        return b.Build();
    }

    private static ModuleDef CreateAccess()
    {
        ModuleBuilder b = new ModuleBuilder("VideoAccess")
        {
            Title = "Access to the video registers",
            Summary = "Tells reads from writes and finds the register that a write is meant for.",
            Doc = "The register number is what the two lowest address trits say: 0 MODE, 1 START, 2 CURSOR, 3 SHAPE, 4 the picture count, -1 the number of a palette colour, -2 that colour itself and -3 the border. "
                + "The count cannot be written, and register -4 does not exist.\n\n"
                + "A read holds the bus as long as the transaction lasts. A write takes effect only once, in the cycle in which READY is +.",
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
        (string Name, int Number)[] targets = [("MODE", 0), ("START", 1), ("CURSOR", 2), ("SHAPE", 3), ("INDEX", -1), ("COLOUR", -2), ("BORDER", -3)];
        foreach ((string name, int number) in targets)
        {
            b.Output("WRITE_" + name, b.And("write_" + name.ToLowerInvariant(), writes, low[Core.T3.GetTrit(number, 0) + 1], high[Core.T3.GetTrit(number, 1) + 1]), NetRole.Control, true);
        }
        return b.Build();
    }

    private static ModuleDef CreateRegisters()
    {
        ModuleBuilder b = new ModuleBuilder("VideoRegisters")
        {
            Title = "Video registers",
            Summary = "What programs set: mode, first tryte, cursor and border, and the way back to the data bus.",
            Doc = "START and CURSOR are whole words. The shape of the cursor is one trit, - hidden, 0 underline and + block, and a colour number has three.\n\n"
                + "The border colour is only kept here. The page paints it around the picture; the beam does not show it.",
        };
        b.ShareClock();
        b.BufferReset();
        Sig data = b.Input("D", Word);
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig Write(string name)
        {
            return b.Input("WRITE_" + name, 1, NetRole.Control, true);
        }
        Sig mode = b.Reg("mode", b.Add(ModeModule.Value, "mode_filter", ("D", data))["MODE"], Write("MODE"), resetTo: 0);
        Sig start = b.Reg("start", data, Write("START"), resetTo: 0);
        Sig cursor = b.Reg("cursor", data, Write("CURSOR"), resetTo: 0);
        Sig shape = b.Reg("shape", data[0], Write("SHAPE"), resetTo: 0);
        Sig index = b.Reg("index", data[0..3], Write("INDEX"), resetTo: 0);
        Sig border = b.Reg("border", data[0..3], Write("BORDER"), resetTo: -1);
        Sig colour = b.Input("COLOUR", 9);
        Sig frame = b.Input("FRAME", Word);
        b.Output("Q", b.Add(RegisterSelector.For(Word), "chosen_register", ("REG", register),
            (RegisterSelector.Port(0), b.Widen(mode, Word)), (RegisterSelector.Port(1), start), (RegisterSelector.Port(2), cursor), (RegisterSelector.Port(3), b.Widen(shape, Word)),
            (RegisterSelector.Port(4), frame), (RegisterSelector.Port(-1), b.Widen(index, Word)), (RegisterSelector.Port(-2), b.Widen(colour, Word)),
            (RegisterSelector.Port(-3), b.Widen(border, Word)), (RegisterSelector.Port(-4), b.Const(0, Word)))["Q"], NetRole.Data);
        b.Output("MODE", mode, NetRole.Control);
        b.Output("START", start, NetRole.Address);
        b.Output("CURSOR", cursor, NetRole.Address);
        b.Output("SHAPE", shape, NetRole.Control);
        b.Output("INDEX", index, NetRole.Address);
        return b.Build();
    }

    private static ModuleDef CreateMode()
    {
        ModuleBuilder b = new ModuleBuilder("VideoModeFilter")
        {
            Title = "Mode filter",
            Summary = "Lets the numbers 1 and 2 through and makes 0, text, of everything else.",
            Doc = "The number 1 is 0+ and 2 is +-, so the two trits are opposite or the upper one is 0, and all others are 0. A program with a wrong number gets text, in which it can still say what went wrong.\n\n"
                + "The lowest trit alone then tells the three modes apart: 0 is text, + the picture with 243 × 162 blocks, - the fine picture. The rest of the chip looks only at that one.",
        };
        Sig word = b.Input("D", Word);
        Sig zeros = b.Gate(Gates.IsZero, "zero", word[2..Word]);
        Sig rest = b.And("rest_is_zero", Enumerable.Range(0, Word - 2).Select((int i) => zeros[i]).ToArray());
        Sig one = b.And("is_one", b.Gate(Gates.IsPlus, "low_plus", word[0]), b.Gate(Gates.IsZero, "high_zero", word[1]));
        Sig two = b.And("is_two", b.Gate(Gates.Nti, "low_minus", word[0]), b.Gate(Gates.IsPlus, "high_plus", word[1]));
        b.Output("MODE", b.Gate(Gates.Gate0, "mode", b.And("is_mode", rest, b.Or("one_or_two", one, two)), word[0..2]), NetRole.Control);
        return b.Build();
    }
}
