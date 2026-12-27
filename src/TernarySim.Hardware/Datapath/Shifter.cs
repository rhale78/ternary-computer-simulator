using TernarySim.Circuits;

namespace TernarySim.Hardware.Datapath;

/// <summary>Shifts and rotates a word by -13 to 13 places in one pass.</summary>
public static class Shifter
{
    private const int Width = 18;

    private static readonly Lazy<ModuleDef> Module = new(CreateBarrel);

    /// <summary>A, N(3), RIGHT, ROT -> Y. A negative count goes the other way.</summary>
    public static ModuleDef Barrel()
    {
        return Module.Value;
    }

    private static ModuleDef CreateBarrel()
    {
        ModuleBuilder b = new ModuleBuilder("BarrelShifter")
        {
            Title = "Barrel shifter",
            Summary = "Moves all trits of a word by -13 to 13 places at once.",
            Doc = "Each count trit controls one row of three-way selectors: move by 1, 3 or 9 places down, stay, or move up. "
                + "Three rows cover 27 distances in both directions; binary needs five rows and a separate way to turn around. "
                + "The rows only rotate. That matters because balanced counts mix directions: 2 is 3 - 1, so the word first moves down one place, and a plain shift would already have lost a trit there. "
                + "After the last row a mask clears the places that a shift must leave empty; a rotation keeps them all. "
                + "Shifting right simply drops trits, and in balanced ternary that rounds to the nearest number.",
        };
        Sig word = b.Input("A", Width);
        Sig count = b.Input("N", 3, NetRole.Control);
        Sig right = b.Input("RIGHT", 1, NetRole.Control, true);
        Sig rotate = b.Input("ROT", 1, NetRole.Control, true);

        Sig direction = b.Gate(Gates.Inv, "direction", right);
        Sig left = b.Gate(Gates.Mul, "left_count", count, direction);
        Sig value = word;
        int distance = 1;
        for (int i = 0; i < 3; i++)
        {
            value = b.Gate(Gates.Mux3, "turn" + distance, left[i], RotateLeft(value, Width - distance), value, RotateLeft(value, distance));
            distance *= 3;
        }
        Sig shifting = b.Gate(Gates.Inv, "shifting", rotate);
        Sig lost = b.Named("shift_only_count", b.Gate(Gates.Gate0, "mask_count", shifting, left), NetRole.Control);
        Sig keep = b.Add(CreateMask(), "mask", ("N", lost))["KEEP"];
        b.Output("Y", b.Gate(Gates.Gate0, "clear", keep, value));
        return b.Build();
    }

    /// <summary>Only wiring: the word moved up by some places, with the top trits coming in at the bottom.</summary>
    private static Sig RotateLeft(Sig word, int places)
    {
        return Sig.Concat(word.Slice(word.Width - places, places), word.Slice(0, word.Width - places));
    }

    private static ModuleDef CreateMask()
    {
        return Logic.Synthesize(
            "ShiftMask",
            [new LogicPort("N", 3)],
            [new LogicPort("KEEP", Width, true)],
            (int[] v) =>
            {
                int keep = 0;
                for (int i = Width - 1; i >= 0; i--)
                {
                    keep = (keep * 3) + (i >= v[0] && i < Width + v[0] ? 1 : -1);
                }
                return [keep];
            },
            "Shift mask",
            "Marks the places that still hold trits of the original word after a shift.",
            "After moving up by n, the lowest n places are empty; after moving down, the highest ones. "
                + "Each output answers one question about the count, such as is it 5 or less, and the outputs share most of their gates.");
    }
}
