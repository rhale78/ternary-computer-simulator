using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;

namespace TernarySim.Hardware.Chips;

/// <summary>The part of U8 that makes a colour for one dot. It holds no state: SLOT goes in and the colour comes out.</summary>
internal static class VideoDots
{
    /// <summary>Dots 0 to 8 of a character with colours, weight and the mark that it is seen.</summary>
    public const int CellTrits = 17;

    public static readonly Lazy<ModuleDef> Picker = new(CreatePicker);
    public static readonly Lazy<ModuleDef> Mixer = new(CreateMixer);
    public static readonly Lazy<ModuleDef> HalfwayModule = new(CreateHalfway);

    private static readonly Lazy<ModuleDef> ChannelModule = new(CreateChannel);
    private static readonly Lazy<ModuleDef> GlyphDotModule = new(CreateGlyphDot);

    private static ModuleDef CreatePicker()
    {
        ModuleBuilder b = new ModuleBuilder("DotPicker")
        {
            Title = "Dot picker",
            Summary = "Takes one dot out of the window: dot SLOT of this clock cycle.",
            Doc = "In a video card a shift register does this work, one step for each dot. Here five or six dots go by in one cycle of the only clock, and not always the same number. So the dots stay where they are, and the place moves: PLACE is where the cycle begins, and an adder counts SLOT on from there.\n\n"
                + "**Text:** the window holds two characters, the present one in CELL and the next one. The two lower trits of the sum pick one of nine dots, the third says whether the beam has already reached the next character.\n\n"
                + "**Fine picture:** the lowest trit picks one of the three dots in a tryte, the second one of three trytes. The dot is the number of a colour, and LEVEL is + so that the mixer passes it on.\n\n"
                + "**Blocks:** a tryte is the colour itself.",
        };
        Sig slot = b.Input("SLOT", 3, NetRole.Address);
        Sig kind = b.Input("KIND", 1, NetRole.Control);
        Sig place = b.Input("PLACE", 2, NetRole.Address);
        Sig cell = b.Input("CELL", CellTrits);
        Sig next = b.Input("NEXT", CellTrits);
        Sig window = b.Input("WINDOW", 27);
        Sig seen = b.Input("WINDOW_SEEN", 3, NetRole.Control, true);

        Sig sum = b.Add(Adders.Ripple(3), "count_on", ("A", b.Widen(place, 3)), ("B", slot), ("CIN", b.Const(0, 1)))["S"];
        Sig isText = b.Gate(Gates.IsZero, "is_text", kind);
        Sig unit = b.Pick("which_tryte", b.Gate(Gates.Nti, "is_fine", kind), sum[0], sum[1]);
        Sig tryte = b.Gate(Gates.Mux3, "tryte", unit, window[18..27], window[0..9], window[9..18]);
        Sig fine = b.Gate(Gates.Mux3, "fine_dot", sum[0], tryte[0..3], tryte[3..6], tryte[6..9]);
        Sig character = b.Pick("character", b.Gate(Gates.IsPlus, "in_next", sum[2]), cell, next);
        Sig level = b.Add(GlyphDotModule.Value, "glyph_dot", ("GLYPH", character[0..9]), ("PLACE", sum[0..2]))["DOT"];

        b.Output("LEVEL", b.Pick("level", isText, b.Const(1, 1), level), NetRole.Data);
        b.Output("FRONT", b.Pick("front", isText, fine, character[9..12]), NetRole.Address);
        b.Output("BACK", character[12..15], NetRole.Address);
        b.Output("FAINT", b.And("is_faint", isText, b.Gate(Gates.Nti, "faint", character[15])), NetRole.Control, true);
        b.Output("SEEN", b.Pick("is_seen", isText, b.Gate(Gates.Mux3, "tryte_seen", unit, seen[2], seen[0], seen[1]), character[16]), NetRole.Control, true);
        b.Output("TRYTE", tryte, NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreateGlyphDot()
    {
        ModuleBuilder b = new ModuleBuilder("GlyphDot")
        {
            Title = "One of nine dots",
            Summary = "Passes on the dot whose place stands on two wires.",
            Doc = "The leftmost dot, place -4, is in the highest trit. The lower trit of the place picks one of three dots in each of three groups, the upper trit picks the group.",
        };
        Sig glyph = b.Input("GLYPH", 9);
        Sig place = b.Input("PLACE", 2, NetRole.Address);
        Sig[] groups = Enumerable.Range(-1, 3).Select((int j) => b.Gate(Gates.Mux3, j < 0 ? "left" : j == 0 ? "middle" : "right", place[0], glyph[5 - (3 * j)], glyph[4 - (3 * j)], glyph[3 - (3 * j)])).ToArray();
        b.Output("DOT", b.Gate(Gates.Mux3, "dot", place[1], groups[0], groups[1], groups[2]));
        return b.Build();
    }

    private static ModuleDef CreateMixer()
    {
        ModuleBuilder b = new ModuleBuilder("ColourMixer")
        {
            Title = "Colour mixer",
            Summary = "Gives a dot of a character its colour: back, front or halfway between them.",
            Doc = "A dot has three levels: - shows the back colour, + the front colour and 0 the step in the middle, which makes slanted lines smooth.\n\n"
                + "In faint text the front colour is itself only halfway to the back colour. So there are two of the halfway blocks in a row.",
        };
        Sig level = b.Input("LEVEL");
        Sig faint = b.Input("FAINT", 1, NetRole.Control, true);
        Sig front = b.Input("FRONT", 9);
        Sig back = b.Input("BACK", 9);
        Sig dimmed = b.Add(HalfwayModule.Value, "dim", ("A", front), ("B", back))["MIDDLE"];
        Sig used = b.Pick("front_or_dimmed", faint, front, dimmed);
        Sig middle = b.Add(HalfwayModule.Value, "shade", ("A", used), ("B", back))["MIDDLE"];
        b.Output("COLOUR", b.Gate(Gates.Mux3, "colour", level, back, middle, used));
        return b.Build();
    }

    private static ModuleDef CreateHalfway()
    {
        ModuleBuilder b = new ModuleBuilder("Halfway")
        {
            Title = "Halfway between two colours",
            Summary = "Finds the middle of two colours, for red, green and blue by themselves.",
            Doc = "A colour is three numbers from -13 to 13 side by side. Each pair has its own small circuit, and nothing is carried from one to the next.",
        };
        Sig one = b.Input("A", 9);
        Sig other = b.Input("B", 9);
        string[] names = ["blue", "green", "red"];
        b.Output("MIDDLE", Sig.Concat(names.Select((string name, int i) => b.Add(ChannelModule.Value, name, ("A", one[(3 * i)..((3 * i) + 3)]), ("B", other[(3 * i)..((3 * i) + 3)]))["MIDDLE"])));
        return b.Build();
    }

    private static ModuleDef CreateChannel()
    {
        ModuleBuilder b = new ModuleBuilder("HalfwayChannel")
        {
            Title = "Half of a sum",
            Summary = "Adds two numbers of three trits and halves the result, rounding down.",
            Doc = "Halving is a shift in binary. In ternary it is a small division, and this circuit does it together with the addition, from the lowest trit up.\n\n"
                + "2 is 3 - 1. So a digit q of the half satisfies 2q = a + b plus carries exactly when q is the sum digit of -a, -b and the carry from below. That is a full adder with two inverted inputs. "
                + "The carry to the next digit is q plus the adder's own carry, which never leaves the range of one trit.\n\n"
                + "That works for even sums only. A number is odd when it has an odd number of trits that are not 0, so the XOR gates find out, and an odd sum starts with a carry of +, which takes the 1 away.",
        };
        Sig one = b.Input("A", 3);
        Sig other = b.Input("B", 3);
        Sig zeros = b.Gate(Gates.IsZero, "zero", Sig.Concat(one, other));
        Sig parity = zeros[0];
        for (int i = 1; i < 6; i++)
        {
            parity = b.Gate(Gates.Xor2, "odd" + i, parity, zeros[i]);
        }
        Sig carry = b.Gate(Gates.Max, "one_if_odd", parity, b.Const(0, 1));
        Sig lessOne = b.Gate(Gates.Sti, "minus_a", one);
        Sig lessOther = b.Gate(Gates.Sti, "minus_b", other);
        List<Sig> digits = new List<Sig>();
        for (int i = 0; i < 3; i++)
        {
            ModuleInstance adder = b.Add(Adders.FullAdder, "digit" + i, ("A", lessOne[i]), ("B", lessOther[i]), ("CIN", carry));
            digits.Add(adder["S"]);
            if (i < 2)
            {
                carry = b.Gate(Gates.Any, "carry" + i, adder["S"], adder["COUT"]);
            }
        }
        b.Output("MIDDLE", Sig.Concat(digits));
        return b.Build();
    }
}
