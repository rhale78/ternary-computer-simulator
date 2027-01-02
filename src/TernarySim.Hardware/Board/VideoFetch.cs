using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;

namespace TernarySim.Hardware.Chips;

/// <summary>The part of U8 that finds the trytes for a place in the picture and gets characters ready.</summary>
internal static class VideoFetch
{
    public static readonly Lazy<ModuleDef> Address = new(CreateAddress);
    public static readonly Lazy<ModuleDef> Edges = new(CreateEdges);
    public static readonly Lazy<ModuleDef> CursorMatch = new(CreateCursorMatch);
    public static readonly Lazy<ModuleDef> Style = new(CreateStyle);
    private static readonly Lazy<ModuleDef> LeanModule = new(CreateLean);

    private const int AddressTrits = 11;

    /// <summary>What a place in the picture lacks to an address, because lines and dots are not counted from 0 but from the middle.</summary>
    private const int FineCentre = (216 * 364) + 121;

    private const int BlockCentre = (243 * 121) + 121;

    private static readonly Lazy<ModuleDef> PlaceModule = new(CreatePlace);
    private static readonly Lazy<ModuleDef> OffsetModule = new(CreateOffset);

    // The windows that look over an edge; see CreateEdges.
    private static readonly Lazy<ModuleDef> WindowModule = new(() => Logic.Synthesize("WindowEdges",
        [new LogicPort("TRYTE", 6, false, NetRole.Address), new LogicPort("IS_FINE", 1, true)],
        [new LogicPort("SEEN0", 1, true), new LogicPort("SEEN1", 1, true), new LogicPort("SEEN2", 1, true)],
        (int[] values) =>
        {
            int last = values[1] > 0 ? 94 : 121;
            // Further out than this the counters never come.
            return values[0] is < -190 or > 130 ? null : Enumerable.Range(values[0], 3).Select((int tryte) => (int?)(tryte >= -121 && tryte <= last ? 1 : -1)).ToArray();
        },
        "Edges of the picture",
        "Tells for three trytes in a row which of them lie in the line.",
        "The trytes of a line are counted from -121, and there are 243 of them in the picture with blocks and 216 in the fine one. "
        + "At both ends of a line the window looks over the edge, and what it sees there belongs to the line above or below. This is a truth table of seven trits, made of three-way selectors."));

    private static ModuleDef CreateAddress()
    {
        ModuleBuilder b = new ModuleBuilder("PictureAddress")
        {
            Title = "Picture address",
            Summary = "Turns the place in the picture into the address of the first tryte that is needed there.",
            Doc = "**Blocks:** a row has 243 trytes, which is a 1 with five zeros in ternary. So the address is simply the block and the row written one after the other.\n\n"
                + "**Fine picture:** a line has 216 trytes, that is 243 - 27. Write line and tryte one after the other as before and take the line away once more, three places further up.\n\n"
                + "**Text:** a row has 80 characters, 81 - 1, so the same trick works again. A character is two trytes, therefore the number is added to itself.\n\n"
                + "Three adders in a row do this for all modes: the correction, the doubling or the middle of the picture, and START. An address past the end of the video memory begins again at its other end, because the chip has only eleven address trits.",
        };
        Sig kind = b.Input("KIND", 1, NetRole.Control);
        Sig text = b.Input("TEXT", 7, NetRole.Address);
        Sig fine = b.Input("FINE", 7, NetRole.Address);
        Sig block = b.Input("BLOCK", 6, NetRole.Address);
        Sig line = b.Input("LINE", 6, NetRole.Address);
        Sig cellRow = b.Input("CELL_ROW", 3, NetRole.Address);
        Sig start = b.Input("START", AddressTrits, NetRole.Address);
        ModuleInstance place = b.Add(PlaceModule.Value, "place", ("KIND", kind), ("TEXT", text), ("FINE", fine), ("BLOCK", block), ("LINE", line), ("CELL_ROW", cellRow));
        Sig none = b.Const(0, 1);
        Sig number = b.Add(Adders.Ripple(AddressTrits), "correct", ("A", place["PLACE"]), ("B", place["CORRECTION"]), ("CIN", none))["S"];
        Sig offset = b.Add(OffsetModule.Value, "offset", ("KIND", kind), ("NUMBER", number), ("FINE_LEFT", fine[6]), ("BLOCK_LEFT", block[5]))["OFFSET"];
        Sig inPicture = b.Add(Adders.Ripple(AddressTrits), "double_or_centre", ("A", number), ("B", offset), ("CIN", none))["S"];
        b.Output("ADDRESS", b.Add(Adders.Ripple(AddressTrits), "add_start", ("A", inPicture), ("B", start), ("CIN", none))["S"], NetRole.Address);
        b.Output("CELL", number, NetRole.Address);
        return b.Build();
    }

    private static ModuleDef CreatePlace()
    {
        ModuleBuilder b = new ModuleBuilder("PicturePlace")
        {
            Title = "Place in the picture",
            Summary = "Writes column and row one after the other, for the mode that is set.",
            Doc = "Three-way selectors choose with the one trit of KIND: - the fine picture, 0 text, + the picture in blocks. CORRECTION is what a row lacks to a power of three.\n\n"
                + "In text it also holds the number 1080, because rows of characters are counted from -13 and columns from -40. That number is ++++000, so it uses just the four trits that the row leaves free, and costs no adder.",
        };
        Sig[] kinds = Split(b, b.Input("KIND", 1, NetRole.Control), 3);
        Sig text = b.Input("TEXT", 7, NetRole.Address);
        Sig fine = b.Input("FINE", 7, NetRole.Address);
        Sig block = b.Input("BLOCK", 6, NetRole.Address);
        Sig line = b.Input("LINE", 6, NetRole.Address);
        Sig cellRow = b.Input("CELL_ROW", 3, NetRole.Address);
        Sig zero = b.Const(0, 1);
        Sig plus = b.Const(1, 1);
        Sig Zeros(int count)
        {
            return Sig.Repeat(zero, count);
        }
        b.Output("PLACE", b.Gate(Gates.Mux3, "place", Spread(kinds[..2], AddressTrits),
            Sig.Concat(fine[1..6], line), Sig.Concat(text[2..6], cellRow, Zeros(4)), Sig.Concat(block[0..5], line[1..6], zero)), NetRole.Address);
        Sig lessLine = b.Gate(Gates.Sti, "minus_line", line);
        Sig lessRow = b.Gate(Gates.Sti, "minus_cell_row", cellRow);
        b.Output("CORRECTION", Sig.Concat(b.Gate(Gates.Mux3, "correction", Spread(kinds[2..], 9),
            Sig.Concat(Zeros(3), lessLine), Sig.Concat(lessRow, Sig.Repeat(plus, 4), Zeros(2)), Zeros(9)), Zeros(2)), NetRole.Address);
        return b.Build();
    }

    private static ModuleDef CreateOffset()
    {
        ModuleBuilder b = new ModuleBuilder("PictureOffset")
        {
            Title = "Second number for the address",
            Summary = "The number once more in text, and the middle of the picture in the other modes.",
            Doc = "Text needs two trytes for a character, and a number plus itself is twice the number. The pictures need a constant instead, because their dots and lines are counted from the middle: 78,745 for the fine one and 29,524 for blocks.\n\n"
                + "Shortly before a line the counter of the dots is negative, one trit further than PLACE can hold. That trit is worth 243, one row, and in both constants it meets a place where it can be added without a carry.",
        };
        Sig kind = b.Input("KIND", 1, NetRole.Control);
        Sig number = b.Input("NUMBER", AddressTrits, NetRole.Address);
        Sig fineLeft = b.Input("FINE_LEFT", 1, NetRole.Address);
        Sig blockLeft = b.Input("BLOCK_LEFT", 1, NetRole.Address);
        Sig fine = b.Const(FineCentre, AddressTrits);
        Sig block = b.Const(BlockCentre, AddressTrits);
        // Trit 5 is 0 in one constant and + in the other.
        Sig finePlace = Sig.Concat(fine[0..5], fineLeft, fine[6..AddressTrits]);
        Sig blockPlace = Sig.Concat(block[0..5], b.Gate(Gates.Sum, "row_or_one_less", blockLeft, block[5]), block[6..AddressTrits]);
        b.Output("OFFSET", b.Gate(Gates.Mux3, "offset", Spread(Split(b, kind, 2), AddressTrits), finePlace, number, blockPlace), NetRole.Address);
        return b.Build();
    }

    private static ModuleDef CreateEdges()
    {
        ModuleBuilder b = new ModuleBuilder("PictureEdges")
        {
            Title = "Place and edges",
            Summary = "Says where in the fetched trytes the beam will be, and which of them belong to the picture at all.",
            Doc = "LOW is the place of the dot inside a character, or inside a tryte of the fine picture; its third trit changes from one character to the next.\n\n"
                + "SEEN has one answer for each fetched tryte. In text only the first counts: it stands for the character, which must not lie in front of column 0 or be number 80. Below line 485 nothing is seen. "
                + "Where the answer is no, the dots will be black.",
        };
        Sig kind = b.Input("KIND", 1, NetRole.Control);
        Sig text = b.Input("TEXT", 7, NetRole.Address);
        Sig fine = b.Input("FINE", 7, NetRole.Address);
        Sig block = b.Input("BLOCK", 6, NetRole.Address);
        Sig isBelow = b.Gate(Gates.IsPlus, "is_below", b.Input("BELOW", 1, NetRole.Address));
        Sig notBelow = b.Not("in_picture_lines", isBelow);
        Sig zero = b.Const(0, 1);
        b.Output("LOW", Sig.Concat(
            b.Gate(Gates.Mux3, "place0", kind, fine[0], text[0], zero),
            b.Gate(Gates.Mux3, "place1", kind, zero, text[1], zero),
            // Dot 719 and the first dot of the pause have the same trit 2; trit 6 tells them apart.
            b.Gate(Gates.Sum, "character_mark", text[2], text[6])), NetRole.Address);

        Sig isFine = b.Gate(Gates.Nti, "is_fine", kind);
        Sig isText = b.Gate(Gates.IsZero, "is_text", kind);
        ModuleInstance window = b.Add(WindowModule.Value, "window", ("TRYTE", b.Pick("tryte", isFine, block, fine[1..7])), ("IS_FINE", isFine));
        Sig plus = b.Gate(Gates.IsPlus, "column_plus", text[2..6]);
        Sig character = b.And("character", b.Gate(Gates.IsZero, "not_left", text[6]), b.Not("not_right", b.And("column_80", plus[0], plus[1], plus[2], plus[3])));
        b.Output("SEEN", Sig.Concat(
            b.And("first", notBelow, b.Pick("first_of_mode", isText, window["SEEN0"], character)),
            b.And("second", notBelow, window["SEEN1"]),
            b.And("third", notBelow, window["SEEN2"])), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateCursorMatch()
    {
        ModuleBuilder b = new ModuleBuilder("CursorMatch")
        {
            Title = "Cursor comparison",
            Summary = "+ when the character that is fetched stands where the cursor is.",
            Doc = "Eight equality gates compare the two numbers. The largest character number is 1999, so the upper ten trits of the register must be 0; otherwise the cursor is nowhere on the screen. Programs use that to park it.",
        };
        Sig cell = b.Input("CELL", AddressTrits, NetRole.Address);
        Sig cursor = b.Input("CURSOR", 18, NetRole.Address);
        Sig same = b.Gate(Gates.Same, "same", cell[0..8], cursor[0..8]);
        Sig zeros = b.Gate(Gates.IsZero, "zero", cursor[8..18]);
        b.Output("HERE", b.And("here", [.. Enumerable.Range(0, 8).Select((int i) => same[i]), .. Enumerable.Range(0, 10).Select((int i) => zeros[i])]), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateLean()
    {
        ModuleBuilder b = new ModuleBuilder("GlyphLean")
        {
            Title = "Leaning letters",
            Summary = "Moves the upper rows of a letter one dot to the right and the lower ones one to the left.",
            Doc = "Italic letters need no second font. Rows 0 to 5 go one dot to the right, rows 6 to 8 stay, and the rows below go one to the left, which makes a letter lean by two dots. "
                + "One trit tells nine selectors which way: + right, 0 stay, - left. The rows are counted from -13, so their upper two trits say which third of the letter it is.\n\n"
                + "Every letter leaves its first and last dot free. Only drawings that fill the whole cell, such as the lines of a frame, lose something at the edge.",
        };
        Sig dots = b.Input("DOTS", 9);
        Sig row = b.Input("ROW", 2, NetRole.Address);
        Sig blink = b.Input("BLINK", 1, NetRole.Control);
        Sig rowTop = b.Gate(Gates.Nti, "row_in_front", row[1]);
        Sig rowMiddle = b.Gate(Gates.IsPlus, "row_in_middle", row[0]);
        Sig slope = b.Pick("slope", rowTop, b.Const(-1, 1), b.Pick("slope_above", rowMiddle, b.Const(1, 1), b.Const(0, 1)));
        Sig lean = b.Amplify("lean_amplifier", b.Gate(Gates.Gate0, "lean", b.Gate(Gates.Nti, "is_italic", blink), slope), 1);
        Sig dark = b.Const(-1, 1);
        b.Output("LEANED", b.Gate(Gates.Mux3, "leaned", lean, Sig.Concat(dark, dots[0..8]), dots, Sig.Concat(dots[1..9], dark)));
        b.Output("IS_MIDDLE", b.And("is_middle", rowTop, rowMiddle), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateStyle()
    {
        ModuleBuilder b = new ModuleBuilder("GlyphStyle")
        {
            Title = "Style of a character",
            Summary = "Leans, hides, thickens, underlines and inverts the nine dots of a character.",
            Doc = "The three upper trits of the attribute are the style. Each has two meanings and a 0 for neither: + underlined or - struck through, + blinking or - leaning, + bold or - dim. A step for each, and always for all nine dots at once:\n\n"
                + "- **Lean:** the upper rows move one dot to the right, the lower ones one to the left. One trit says so to nine selectors: +, 0 or -.\n"
                + "- **Hide:** while BLINK_ON is -, the minimum with - makes a blinking character dark.\n"
                + "- **Bold:** every dot also lights its right neighbour. The dots stand in the trits from left to right, so the neighbour is one trit further up.\n"
                + "- **Line:** the maximum with + draws the underline in row 14, the line through the middle in row 8, or the line cursor in rows 13 and 14.\n"
                + "- **Block cursor:** front and back change places. Dark is - and bright is +, so multiplying with - does it.",
        };
        Sig dots = b.Input("DOTS", 9);
        Sig style = b.Input("STYLE", 3);
        Sig row = b.Input("ROW", 3, NetRole.Address);
        Sig atCursor = b.Input("AT_CURSOR", 1, NetRole.Control, true);
        Sig shape = b.Input("SHAPE", 1, NetRole.Control);
        Sig blinkOn = b.Input("BLINK_ON", 1, NetRole.Control, true);

        ModuleInstance leaning = b.Add(LeanModule.Value, "leaning", ("DOTS", dots), ("ROW", row[1..3]), ("BLINK", style[1]));
        Sig isShown = b.Or("is_shown", blinkOn, b.Not("steady", b.Gate(Gates.IsPlus, "blinks", style[1])));
        Sig shown = b.Gate(Gates.Min, "hide", leaning["LEANED"], isShown);
        Sig neighbour = b.Gate(Gates.Min, "neighbour", shown[1..9], b.Gate(Gates.IsPlus, "is_bold", style[2]));
        Sig thick = Sig.Concat(b.Gate(Gates.Max, "thicken", shown[0..8], neighbour), shown[8]);

        // The rows are counted from -13, so 13 is 0 and 14 is +.
        Sig lineRows = b.And("line_rows", b.Gate(Gates.IsZero, "row_high", row[2]), b.Gate(Gates.IsZero, "row_middle", row[1]));
        Sig isLast = b.Gate(Gates.IsPlus, "row_14", row[0]);
        Sig isEither = b.Or("row_13_or_14", isLast, b.Gate(Gates.IsZero, "row_13", row[0]));
        Sig cursor = b.And("cursor", atCursor, blinkOn);
        Sig cursorLine = b.And("cursor_line", cursor, isEither, b.Gate(Gates.IsZero, "is_line", shape));
        Sig underline = b.And("underline", isLast, b.Gate(Gates.IsPlus, "is_underlined", style[0]));
        Sig strike = b.And("strike", leaning["IS_MIDDLE"], isLast, b.Gate(Gates.Nti, "is_struck", style[0]));
        Sig line = b.Or("line", b.And("line_below", lineRows, b.Or("either_line", cursorLine, underline)), strike);
        Sig upright = b.Not("upright", b.And("inverted", cursor, b.Gate(Gates.IsPlus, "is_block", shape)));
        b.Output("GLYPH", b.Gate(Gates.Mul, "turn_over", b.Gate(Gates.Max, "draw_line", thick, line), upright));
        return b.Build();
    }

    /// <summary>A wire with many readers gets some amplifiers.</summary>
    internal static Sig[] Split(ModuleBuilder b, Sig signal, int copies)
    {
        Sig amplified = b.Amplify("kind_amplifiers", signal, copies);
        return Enumerable.Range(0, copies).Select((int i) => amplified[i]).ToArray();
    }

    /// <summary>One select input for each of the selectors, shared out among the amplifiers.</summary>
    internal static Sig Spread(Sig[] copies, int width)
    {
        return Sig.Concat(Enumerable.Range(0, width).Select((int i) => copies[i * copies.Length / width]));
    }
}
