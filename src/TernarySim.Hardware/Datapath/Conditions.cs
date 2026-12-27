using TernarySim.Circuits;

namespace TernarySim.Hardware.Datapath;

/// <summary>Decides whether a condition code holds.</summary>
public static class Conditions
{
    private static readonly Lazy<ModuleDef> Module = new(Create);

    /// <summary>CC(2), S(1), C(1) -> YES.</summary>
    public static ModuleDef Build()
    {
        return Module.Value;
    }

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("ConditionCheck")
        {
            PinDocs = PinTexts.Of("ConditionCheck"),
            Title = "Condition check",
            Summary = "Compares the flags with a two-trit condition code.",
            Doc = "One sign trit already holds less, equal or greater, so a single equality gate against the low code trit covers LT, EQ and GT. "
                + "A high trit of - inverts the answer, which gives GE, NE and LE. "
                + "A high trit of 0 leaves room for the rest: always, carry set and carry clear. "
                + "Two trits thus hold all nine conditions, and the code was laid out so that this circuit stays small.",
        };
        Sig code = b.Input("CC", 2, NetRole.Control);
        Sig sign = b.Input("S", 1, NetRole.Flag);
        Sig carry = b.Input("C", 1, NetRole.Flag);
        Sig same = b.Gate(Gates.Same, "sign_matches", sign, code[0]);
        Sig differs = b.Gate(Gates.Inv, "sign_differs", same);
        Sig noCarry = b.Gate(Gates.IsZero, "carry_clear", carry);
        Sig hasCarry = b.Gate(Gates.Inv, "carry_set", noCarry);
        Sig other = b.Gate(Gates.Mux3, "carry_or_always", code[0], noCarry, b.Const(1, 1), hasCarry);
        b.Output("YES", b.Gate(Gates.Mux3, "answer", code[1], differs, other, same), NetRole.Control, true);
        return b.Build();
    }
}
