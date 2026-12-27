using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;

namespace TernarySim.Hardware.Chips;

/// <summary>
/// The counters of U8 that follow the beam. They are two clock cycles ahead of the wires, so there is time to fetch what belongs there.
/// <see cref="BeamPlace"/> has the same values as numbers.
/// </summary>
internal static class VideoCounters
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    /// <summary>How many clock cycles the counters are ahead.</summary>
    public const int Lead = 2;

    private static readonly Lazy<ModuleDef> TextModule = new(CreateText);
    private static readonly Lazy<ModuleDef> FineModule = new(CreateFine);
    private static readonly Lazy<ModuleDef> BlockModule = new(CreateBlock);
    private static readonly Lazy<ModuleDef> LinesModule = new(CreateLines);
    private static readonly Lazy<ModuleDef> SixteenModule = new(CreateSixteen);
    private static readonly Lazy<ModuleDef> BlinkModule = new(CreateBlink);
    private static readonly Lazy<ModuleDef> SyncModule = new(CreateSync);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("BeamCounters")
        {
            Title = "Beam counters",
            Summary = "Where the beam will be in two clock cycles: the dot in each of the three modes, the line, and whether the cursor is lit.",
            Doc = "The beam needs 158.76 clock cycles for a line, and no mode has a whole number of dots per cycle. So every mode has its own counter with a remainder, and all three always run. A program can then change the mode at any moment, and the picture goes on at the right place.\n\n"
                + "The text counter is the master. When it reaches the end of the picture, it jumps back to a negative number: the pause at the end of a line already belongs to the next one. NEW_LINE tells the others one cycle later. "
                + "Nobody sees the difference, because the picture is black in the pause.",
        };
        b.ShareClock();
        b.BufferReset();
        ModuleInstance text = b.Add(TextModule.Value, "text");
        Sig newLine = b.Reg("new_line", text["ENDS"], resetTo: -1);
        ModuleInstance fine = b.Add(FineModule.Value, "fine", ("NEW_LINE", newLine));
        ModuleInstance block = b.Add(BlockModule.Value, "block", ("NEW_LINE", newLine));
        ModuleInstance lines = b.Add(LinesModule.Value, "lines", ("NEW_LINE", newLine));
        ModuleInstance blink = b.Add(BlinkModule.Value, "blink", ("NEW_PICTURE", lines["NEW_PICTURE"]));
        ModuleInstance sync = b.Add(SyncModule.Value, "sync", ("TEXT", text["DOT"]), ("BELOW", lines["LINE"][5]));
        b.Output("TEXT", text["DOT"], NetRole.Address);
        b.Output("FINE", fine["DOT"], NetRole.Address);
        b.Output("BLOCK", block["DOT"], NetRole.Address);
        b.Output("LINE", lines["LINE"], NetRole.Address);
        b.Output("CELL_ROW", lines["CELL_ROW"], NetRole.Address);
        b.Output("GLYPH_ROW", lines["GLYPH_ROW"], NetRole.Address);
        b.Output("BLINK_ON", blink["ON"], NetRole.Control, true);
        b.Output("SYNC", sync["SYNC"], NetRole.Control);
        return b.Build();
    }

    private static ModuleDef CreateText()
    {
        ModuleBuilder b = new ModuleBuilder("TextDotCounter")
        {
            Title = "Dot counter for text",
            Summary = "Counts 900 dots per line, 5 and 295/441 in each clock cycle; 720 of them carry the picture.",
            Doc = "DOT is the dot minus 355. Its two lowest trits are then the place inside a character, and the next four its column plus one, which is the column that has to be fetched now. "
                + "The zero point does all that; there is no divider.\n\n"
                + "REST counts the 441sts and overflows when a whole dot is full, which adds one more to DOT. A carry out of six trits means 729, but only 441 were meant, so the second adder puts the other 288 back.\n\n"
                + "When DOT overflows, the picture of this line is over. The upper trits then start again at -59, which is dot -180: the pause.",
        };
        b.ShareClock();
        b.BufferReset();
        BeamPlace first = BeamPlace.At(Lead);
        Sig dot = b.Wire("dot", 7, NetRole.Address);
        Sig rest = b.Wire("rest", 6);
        ModuleInstance add = b.Add(Adders.Ripple(6), "add_rest", ("A", rest), ("B", b.Const(295, 6)), ("CIN", b.Const(0, 1)));
        Sig carry = add["COUT"];
        b.Drive(rest, Register(b, "rest_register", b.Add(Adders.Ripple(6), "correct_rest", ("A", add["S"]), ("B", Times(b, carry, 288, 6)), ("CIN", b.Const(0, 1)))["S"], first.TextRest));
        Sig sum = b.Add(Adders.Ripple(7), "add_dots", ("A", dot), ("B", b.Const(5, 7)), ("CIN", carry))["S"];
        Sig ends = b.Gate(Gates.IsPlus, "ends", sum[6]);
        b.Drive(dot, Register(b, "dot_register", Sig.Concat(sum[0..2], b.Pick("pause", ends, sum[2..7], b.Const(-59, 5))), first.Text));
        b.Output("DOT", dot, NetRole.Address);
        b.Output("REST", rest, NetRole.Data);
        b.Output("ENDS", ends, NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateFine()
    {
        ModuleBuilder b = new ModuleBuilder("FineDotCounter")
        {
            Title = "Dot counter for the fine picture",
            Summary = "Counts 810 dots per line, 5 and 5/49 in each clock cycle; 648 of them carry the picture.",
            Doc = "DOT is the dot minus 364. The lowest trit is then the place inside a tryte, which holds three dots, and the others number the trytes from -121 on.\n\n"
                + "Four trits of REST overflow at 81, but 49 of the small parts are a whole dot, so 32 come back. With NEW_LINE the counter goes back by the 810 dots of a line.",
        };
        b.ShareClock();
        b.BufferReset();
        BeamPlace first = BeamPlace.At(Lead);
        Sig newLine = b.Input("NEW_LINE", 1, NetRole.Control, true);
        Sig dot = b.Wire("dot", 7, NetRole.Address);
        Sig rest = b.Wire("rest", 4);
        ModuleInstance add = b.Add(Adders.Ripple(4), "add_rest", ("A", rest), ("B", b.Const(5, 4)), ("CIN", b.Const(0, 1)));
        Sig carry = add["COUT"];
        b.Drive(rest, Register(b, "rest_register", b.Add(Adders.Ripple(4), "correct_rest", ("A", add["S"]), ("B", Times(b, carry, 32, 4)), ("CIN", b.Const(0, 1)))["S"], first.FineRest));
        Sig step = b.Pick("step", newLine, b.Const(5, 7), b.Const(5 - 810, 7));
        b.Drive(dot, Register(b, "dot_register", b.Add(Adders.Ripple(7), "add_dots", ("A", dot), ("B", step), ("CIN", carry))["S"], first.Fine));
        b.Output("DOT", dot, NetRole.Address);
        b.Output("REST", rest, NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreateBlock()
    {
        ModuleBuilder b = new ModuleBuilder("BlockCounter")
        {
            Title = "Counter for the picture in blocks",
            Summary = "Counts 303 3/4 blocks per line, 1 and 179/196 in each clock cycle; 243 of them carry the picture.",
            Doc = "DOT is the block minus 121, so the picture fills five trits exactly.\n\n"
                + "The step is written as 2 minus 17/196, because that fits into five trits: a carry of - out of REST takes the dot back that was too much. A line is not a whole number of blocks, so with NEW_LINE the rest changes too: the step is then -302 and 32/196.\n\n"
                + "Without a carry of -, or with one of + in a new line, 47 parts are added, because five trits hold 243 values and a block has 196 parts.",
        };
        b.ShareClock();
        b.BufferReset();
        BeamPlace first = BeamPlace.At(Lead);
        Sig newLine = b.Input("NEW_LINE", 1, NetRole.Control, true);
        Sig dot = b.Wire("dot", 6, NetRole.Address);
        Sig rest = b.Wire("rest", 5);
        ModuleInstance add = b.Add(Adders.Ripple(5), "add_rest", ("A", rest), ("B", b.Pick("rest_step", newLine, b.Const(179 - 243, 5), b.Const(32, 5))), ("CIN", b.Const(0, 1)));
        Sig carry = add["COUT"];
        Sig full = b.Pick("block_is_full", newLine, b.Gate(Gates.IsZero, "no_carry", carry), b.Gate(Gates.IsPlus, "carry", carry));
        Sig correction = b.Gate(Gates.Max, "yes_or_zero", full, b.Const(0, 1));
        b.Drive(rest, Register(b, "rest_register", b.Add(Adders.Ripple(5), "correct_rest", ("A", add["S"]), ("B", Times(b, correction, 47, 5)), ("CIN", b.Const(0, 1)))["S"], first.BlockRest));
        Sig step = b.Pick("step", newLine, b.Const(2, 6), b.Const(-302, 6));
        b.Drive(dot, Register(b, "dot_register", b.Add(Adders.Ripple(6), "add_dots", ("A", dot), ("B", step), ("CIN", carry))["S"], first.Block));
        b.Output("DOT", dot, NetRole.Address);
        b.Output("REST", rest, NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreateLines()
    {
        ModuleBuilder b = new ModuleBuilder("LineCounters")
        {
            Title = "Line counters",
            Summary = "Count 525 lines, and the 400 rows of dots that a text picture has in 486 of them.",
            Doc = "LINE runs from -364 to 160. So its highest trit is + exactly from line 486 on, where the picture is over, and the five upper trits are the row of the picture in blocks, which is three lines high.\n\n"
                + "Text is stretched: 200 rows of dots go into 243 lines, a number that fills five trits. FRACTION takes away 43 in every line, and only when nothing is borrowed does the next row of dots begin. After 16 of them the next row of characters does.\n\n"
                + "All counters start with - everywhere. So the minimum of the next value and \"not the last line\" takes them back.",
        };
        b.ShareClock();
        b.BufferReset();
        Sig newLine = b.Input("NEW_LINE", 1, NetRole.Control, true);
        Sig line = b.Wire("line", 6, NetRole.Address);
        // Line 524 is 160 here: + - 0 0 - +.
        Sig last = b.And("last_line", Enumerable.Range(0, 6).Select((int i) => Detect(b, "last" + i, line[i], T3.GetTrit(160, i))).ToArray());
        Sig goesOn = b.Not("not_last", last);
        b.Drive(line, b.Reg("line_register", b.Gate(Gates.Min, "line_or_first", b.Add(Wiring.Incrementer(6), "next_line", ("A", line))["S"], goesOn), newLine, resetTo: -1));

        Sig fraction = b.Wire("fraction", 5);
        ModuleInstance less = b.Add(Adders.Ripple(5), "take_away", ("A", fraction), ("B", b.Const(-43, 5)), ("CIN", b.Const(0, 1)));
        b.Drive(fraction, b.Reg("fraction_register", b.Gate(Gates.Min, "fraction_or_first", less["S"], goesOn), newLine, resetTo: -1));
        Sig nextRow = b.And("next_dots", newLine, b.Gate(Gates.IsZero, "nothing_borrowed", less["COUT"]));
        Sig newPicture = b.And("new_picture", newLine, last);
        ModuleInstance rows = b.Add(SixteenModule.Value, "glyph_row", ("STEP", nextRow), ("CLEAR", newPicture));

        Sig cellRow = b.Wire("cell_row", 3, NetRole.Address);
        Sig nextCells = b.Or("next_cells", newPicture, b.And("cells_are_over", nextRow, rows["FULL"]));
        b.Drive(cellRow, b.Reg("cell_row_register", b.Gate(Gates.Min, "cell_row_or_first", b.Add(Wiring.Incrementer(3), "next_cell_row", ("A", cellRow))["S"], goesOn), nextCells, resetTo: -1));
        b.Output("LINE", line, NetRole.Address);
        b.Output("FRACTION", fraction, NetRole.Data);
        b.Output("GLYPH_ROW", rows["COUNT"], NetRole.Address);
        b.Output("CELL_ROW", cellRow, NetRole.Address);
        b.Output("NEW_PICTURE", newPicture, NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateSixteen()
    {
        ModuleBuilder b = new ModuleBuilder("CountSixteen")
        {
            Title = "Counter of sixteen",
            Summary = "Counts from -13 to 2 and starts again.",
            Doc = "Three trits could count to 27, but a character is 16 dots high, and the cursor blinks with 16 pictures on and 16 off. So a detector looks for the 2, and the next step begins at the bottom again, where all trits are -.",
        };
        Sig step = b.Input("STEP", 1, NetRole.Control, true);
        Sig clear = b.Input("CLEAR", 1, NetRole.Control, true);
        Sig count = b.Wire("count", 3, NetRole.Address);
        Sig full = b.And("full", Enumerable.Range(0, 3).Select((int i) => Detect(b, "full" + i, count[i], T3.GetTrit(2, i))).ToArray());
        Sig goesOn = b.Not("goes_on", b.Or("starts_again", full, clear));
        Sig next = b.Gate(Gates.Min, "next_or_first", b.Add(Wiring.Incrementer(3), "next", ("A", count))["S"], goesOn);
        b.Drive(count, b.Reg("count_register", next, b.Or("changes", step, clear), resetTo: -1));
        b.Output("COUNT", count, NetRole.Address);
        b.Output("FULL", full, NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateBlink()
    {
        ModuleBuilder b = new ModuleBuilder("BlinkCounter")
        {
            Title = "Blink counter",
            Summary = "Lights the cursor and blinking characters for 16 pictures and hides them for as many.",
            Doc = "A counter of sixteen counts pictures. Each time it is full, a flip-flop with its own inverse at the input changes sides. One change takes about a quarter of a second.",
        };
        b.BufferReset();
        Sig newPicture = b.Input("NEW_PICTURE", 1, NetRole.Control, true);
        ModuleInstance pictures = b.Add(SixteenModule.Value, "pictures", ("STEP", newPicture), ("CLEAR", b.Const(-1, 1)));
        Sig on = b.Wire("on", 1, NetRole.Control, true);
        b.Drive(on, b.Reg("on_register", b.Not("other", on), b.And("changes", newPicture, pictures["FULL"]), resetTo: 1));
        b.Output("ON", on, NetRole.Control, true);
        b.Output("COUNT", pictures["COUNT"], NetRole.Address);
        return b.Build();
    }

    private static ModuleDef CreateSync()
    {
        ModuleBuilder b = new ModuleBuilder("SyncMaker")
        {
            Title = "Sync",
            Summary = "Makes the one wire that tells the monitor when a line and when a picture is over.",
            Doc = "0 while the picture is drawn, - in the pause at the end of a line, + in the pause at the end of a picture. One trit does what a binary cable needs two wires for.\n\n"
                + "In the pause of a line the counters are already in the next one. So a flip-flop remembers from the last dot whether the beam was below the picture.",
        };
        Sig text = b.Input("TEXT", 7, NetRole.Address);
        Sig below = b.Gate(Gates.IsPlus, "is_below", b.Input("BELOW", 1, NetRole.Address));
        // Dots -9 to -1 have -40 in the four trits above the place in the character, everything further left has - in the highest trit.
        Sig minus = b.Gate(Gates.Nti, "minus", text[2..7]);
        Sig pause = b.Or("pause", minus[4], b.And("just_before", minus[0], minus[1], minus[2], minus[3]));
        Sig wasBelow = b.Reg("was_below", below, b.Not("in_line", pause), resetTo: -1);
        b.Output("WAS_BELOW", wasBelow, NetRole.Control, true);
        b.Output("SYNC", b.Pick("sync", pause, b.Gate(Gates.Max, "picture_or_below", below, b.Const(0, 1)), wasBelow), NetRole.Control);
        return b.Build();
    }

    /// <summary>+ where the trit has this value.</summary>
    internal static Sig Detect(ModuleBuilder b, string name, Sig trit, int value)
    {
        return b.Gate(value < 0 ? Gates.Nti : value == 0 ? Gates.IsZero : Gates.IsPlus, name, trit);
    }

    /// <summary>A number times a trit: the wire itself where the number has a +, its inverse where it has a -.</summary>
    private static Sig Times(ModuleBuilder b, Sig trit, int number, int width)
    {
        Sig inverse = b.Gate(Gates.Sti, "inverse", trit);
        Sig zero = b.Const(0, 1);
        return Sig.Concat(Enumerable.Range(0, width).Select((int i) => T3.GetTrit(number, i) switch { < 0 => inverse, 0 => zero, _ => trit }));
    }

    /// <summary>A register that a reset sets to a number, not to the same trit everywhere.</summary>
    private static Sig Register(ModuleBuilder b, string name, Sig next, int resetTo)
    {
        Sig[] result = new Sig[next.Width];
        string[] levels = ["minus", "zero", "plus"];
        for (int level = -1; level <= 1; level++)
        {
            int[] places = Enumerable.Range(0, next.Width).Where((int i) => T3.GetTrit(resetTo, i) == level).ToArray();
            if (places.Length == 0)
            {
                continue;
            }
            Sig part = b.Reg($"{name}_{levels[level + 1]}", Sig.Concat(places.Select((int i) => next[i])), resetTo: level);
            for (int i = 0; i < places.Length; i++)
            {
                result[places[i]] = part[i];
            }
        }
        return Sig.Concat(result);
    }
}

/// <summary>
/// The numbers in the counters of U8 for a clock cycle, worked out from the cycle count as <see cref="Machine.VideoBeam"/> does it.
/// The counters show the place in the line that is <see cref="VideoCounters.Lead"/> cycles ahead of the wires.
/// </summary>
internal readonly record struct BeamPlace(int Text, int TextRest, int Fine, int FineRest, int Block, int BlockRest, int Line, int Fraction, int GlyphRow, int CellRow,
    bool NewLine, bool WasBelow, int Pictures, bool BlinkOn)
{
    // As in VideoBeam: 3969 parts of a line, 25 in each cycle, and the picture ends at four fifths.
    private const int LineParts = 3969;
    private const int CycleParts = 25;

    /// <param name="cycle">The cycle whose first dot is meant.</param>
    public static BeamPlace At(long cycle)
    {
        int parts = (int)(cycle % Machine.VideoBeam.CyclesPerFrame) * CycleParts;
        long picture = cycle / Machine.VideoBeam.CyclesPerFrame;
        int line = parts / LineParts;
        int along = parts - (line * LineParts);
        bool wasBelow = line >= Machine.VideoBeam.PictureLines;
        bool isOver = along * 5 >= LineParts * 4;
        bool newLine = isOver && (along - CycleParts) * 5 < LineParts * 4;
        // The text counter is in the next line at once, the others one cycle later.
        int textAlong = isOver ? along - LineParts : along;
        int otherAlong = isOver && !newLine ? along - LineParts : along;
        if (isOver && !newLine)
        {
            line++;
            if (line == Machine.VideoBeam.Lines)
            {
                line = 0;
                picture++;
            }
        }
        (int text, int textRest) = Divide(textAlong * 100, 441);
        (int fine, int fineRest) = Divide(otherAlong * 10, 49);
        (int block, int blockRest) = Divide(otherAlong * 15, 196);
        int row = line * 200 / 243;
        return new BeamPlace(text - 355, textRest - 76, fine - 364, fineRest - 8, block - 121, blockRest - 74, line - 364, (line * 200 % 243) - 121, (row % 16) - 13, (row / 16) - 13,
            newLine, wasBelow, (int)(picture % 16) - 13, picture / 16 % 2 == 0);
    }

    /// <summary>Rounds down for negative numbers, too.</summary>
    private static (int Quotient, int Remainder) Divide(int number, int by)
    {
        int rest = ((number % by) + by) % by;
        return ((number - rest) / by, rest);
    }
}
