using System.Collections.Concurrent;
using TernarySim.Circuits;
using TernarySim.Isa;

namespace TernarySim.Hardware.Datapath;

/// <param name="FastAdder">Uses the carry-select adder instead of the ripple adder.</param>
public sealed record AluOptions(bool FastAdder = false);

/// <summary>The arithmetic and logic unit for ops 5 to 22 and 28 to 30, and the products of DOT.</summary>
public static class Alu
{
    private const int Width = 18;

    private static readonly ConcurrentDictionary<bool, ModuleDef> Cache = new();
    private static readonly Lazy<ModuleDef> LogicUnitModule = new(CreateLogicUnit);
    private static readonly Lazy<ModuleDef> DecoderModule = new(CreateDecoder);

    /// <summary>OP(4), A, B, the flags SIN(1) and CIN(1) -> Y, S(1), C(1), SUM_S(1), the sign of the adder's result. Other ops give meaningless results.</summary>
    public static ModuleDef Build(AluOptions? options = null)
    {
        return Cache.GetOrAdd(options?.FastAdder ?? false, Create);
    }

    private static ModuleDef Create(bool fast)
    {
        ModuleBuilder b = new ModuleBuilder(fast ? "AluFast" : "Alu")
        {
            PinDocs = PinTexts.Of("Alu"),
            Title = "Arithmetic and logic unit",
            Summary = "Computes one result and the S and C flags from two words.",
            Doc = "Four units sit side by side: shifter, adder, logic unit and decimal adjust. One trit, unit, picks the result with a single row of three-way selectors; the last two share an input, because the one at rest gives 0. "
                + "The operands of the units that are not wanted are held at 0, so their gates do not switch and draw no current. "
                + "Subtracting needs no extra step: a trit product inverts every trit of B, and that already is -B, while binary must also add 1. "
                + "MOV and NEG use the adder too, as 0 + B and 0 - B. "
                + "The sign flag looks at the carry first and at the result only when the carry is 0, so comparisons are right even when the result does not fit in a word.",
        };
        Sig op = b.Input("OP", 4, NetRole.Control);
        Sig a = b.Input("A", Width);
        Sig other = b.Input("B", Width);
        Sig signIn = b.Input("SIN", 1, NetRole.Flag);
        Sig carryIn = b.Input("CIN", 1, NetRole.Flag);

        ModuleInstance decode = b.Add(DecoderModule.Value, "decode", ("OP", op));
        Sig unit = b.Named("unit", decode["UNIT"]);
        // Each of these signals switches a whole word, which is too much for one selector of the decoder.
        Sig useA = b.Amplify("use_a_amplifier", decode["USE_A"], 1);
        Sig factor = b.Amplify("factor_amplifier", decode["FACTOR"], 1);
        Sig logicOn = b.Amplify("logic_amplifiers", decode["LOGIC"], 2);
        Sig shiftOn = b.Amplify("shift_amplifier", decode["SHIFT"], 1);

        Sig addend = b.Gate(Gates.Gate0, "adder_a", useA, a);
        Sig signed = b.Gate(Gates.Mul, "adder_b", other, factor);
        Sig carry = b.Gate(Gates.Gate0, "adder_carry", decode["USE_CARRY"], carryIn);
        ModuleInstance adder = b.Add(Adders.Get(Width, fast), "adder", ("A", addend), ("B", signed), ("CIN", carry));

        Sig logicA = b.Gate(Gates.Gate0, "logic_a", logicOn[0], a);
        Sig logicB = b.Gate(Gates.Gate0, "logic_b", logicOn[1], other);
        Sig logic = b.Add(LogicUnitModule.Value, "logic", ("FN", decode["FN"]), ("A", logicA), ("B", logicB))["Y"];

        // At rest it gets nothing but zeros and gives zeros, so an ANY gate per trit is enough to join it to the logic unit.
        Sig decimalWord = b.Gate(Gates.Gate0, "decimal_word", b.Amplify("decimal_amplifier", decode["DECIMAL"], 1), other);
        Sig decimalSign = b.Named("sign_of_sum", b.Gate(Gates.Gate0, "decimal_sign", decode["DECIMAL"], signIn), NetRole.Flag);
        ModuleInstance decimals = b.Add(DecimalAdjust.Build(), "decimal", ("MODE", decode["MODE"]), ("A", decimalWord), ("SIGN", decimalSign));
        Sig logicOrDecimal = b.Gate(Gates.Any, "logic_or_decimal", logic, decimals["Y"]);
        Sig carryOut = b.Gate(Gates.Any, "carry_flag", adder["COUT"], decimals["COUT"]);

        Sig shiftWord = b.Gate(Gates.Gate0, "shift_word", shiftOn, a);
        Sig shiftCount = b.Named("count", b.Gate(Gates.Gate0, "shift_count", shiftOn, other[0..3]), NetRole.Control);
        Sig shifted = b.Add(Shifter.Barrel(), "shifter", ("A", shiftWord), ("N", shiftCount), ("RIGHT", decode["RIGHT"]), ("ROT", decode["ROT"]))["Y"];

        Sig result = b.Gate(Gates.Mux3, "result", b.Amplify("unit_amplifier", unit, 1), shifted, adder["S"], logicOrDecimal);
        Sig resultSign = b.Add(Words.Sign(Width), "result_sign", ("A", result))["S"];
        b.Output("Y", result);
        b.Output("S", b.Gate(Gates.Lead, "sign_flag", carryOut, resultSign), NetRole.Flag);
        b.Output("C", carryOut, NetRole.Flag);
        // 2026-12-25: DJNZ asks only about the adder. With a sign finder of its own it need not wait for the selectors behind it, and that was the slowest way in the processor.
        Sig sumSign = b.Add(Words.Sign(Width), "sum_sign", ("A", adder["S"]))["S"];
        b.Output("SUM_S", b.Gate(Gates.Lead, "sum_sign_flag", adder["COUT"], sumSign), NetRole.Flag);
        return b.Build();
    }

    private static ModuleDef CreateDecoder()
    {
        // Rows of the logic unit: the high trit of FN picks a group of three, the low trit one of them.
        Dictionary<Op, int> functions = new Dictionary<Op, int>
        {
            [Op.Nti] = -4, [Op.Sgn] = -3, [Op.Pti] = -2,
            [Op.And] = -1, [Op.Cns] = 0, [Op.Or] = 1,
            [Op.Msk] = 2, [Op.Xor] = 3, [Op.Abs] = 4,
            // The Memory stage adds them up.
            [Op.Dot] = 2,
        };
        return Logic.Synthesize(
            "AluDecoder",
            [new LogicPort("OP", 4)],
            [
                new LogicPort("UNIT"),
                new LogicPort("USE_A", 1, true),
                new LogicPort("FACTOR"),
                new LogicPort("USE_CARRY", 1, true),
                new LogicPort("LOGIC", 1, true),
                new LogicPort("FN", 2),
                new LogicPort("SHIFT", 1, true),
                new LogicPort("RIGHT", 1, true),
                new LogicPort("ROT", 1, true),
                new LogicPort("DECIMAL", 1, true),
                new LogicPort("MODE"),
            ],
            (int[] v) =>
            {
                Op op = (Op)v[0];
                if (functions.TryGetValue(op, out int function))
                {
                    return [1, -1, 0, -1, 1, function, -1, null, null, -1, 0];
                }
                switch (op)
                {
                    case Op.Mov:
                        return [0, -1, 1, -1, -1, null, -1, null, null, -1, 0];
                    case Op.Neg:
                        return [0, -1, -1, -1, -1, null, -1, null, null, -1, 0];
                    case Op.Add:
                    case Op.Adc:
                        return [0, 1, 1, op == Op.Adc ? 1 : -1, -1, null, -1, null, null, -1, 0];
                    case Op.Sub:
                    case Op.Cmp:
                    case Op.Sbb:
                        return [0, 1, -1, op == Op.Sbb ? 1 : -1, -1, null, -1, null, null, -1, 0];
                    case Op.Shl:
                    case Op.Shr:
                    case Op.Rol:
                        return [-1, -1, 0, -1, -1, null, 1, op == Op.Shr ? 1 : -1, op == Op.Rol ? 1 : -1, -1, 0];
                    case Op.Daa:
                    case Op.Das:
                        // The logic unit answers 0 for two words of 0 when it multiplies.
                        return [1, -1, 0, -1, -1, functions[Op.Msk], -1, null, null, 1, op == Op.Daa ? 1 : -1];
                    default:
                        return null;
                }
            },
            "ALU decoder",
            "Turns the operation number into control signals for the units.",
            "A truth table with four input trits, built as a decision diagram: each selector asks about one trit of the operation number, and its name says which: by_OP2_5 asks about trit 2. "
                + "FACTOR is a full trit: + passes B, - negates it and 0 switches the adder's B input off. "
                + "Operations that never reach the ALU are left open, which lets the gates be shared more freely.");
    }

    private static ModuleDef CreateLogicUnit()
    {
        ModuleBuilder b = new ModuleBuilder("LogicUnit")
        {
            Title = "Logic unit",
            Summary = "Nine functions that need no carry between trits, chosen by two trits.",
            Doc = "All nine answers are computed at the same time, and two levels of three-way selectors pass one of them on. "
                + "Minimum and maximum are the ternary AND and OR; on - and + alone they behave exactly like the binary ones. "
                + "The trit product is a mask that can keep, clear or negate each trit, and it also gives the absolute value: multiply every trit by the sign of the word. "
                + "There are 19,683 possible functions of two trits (binary has 16), so an instruction set can only offer the useful few.",
        };
        Sig function = b.Input("FN", 2, NetRole.Control);
        Sig a = b.Input("A", Width);
        Sig other = b.Input("B", Width);
        Sig sign = b.Add(Words.Sign(Width), "sign_of_b", ("A", other))["S"];
        Sig strongSign = b.Amplify("sign_amplifier", sign, 1);
        Sig signWord = Sig.Concat(sign, b.Const(0, Width - 1));

        // 2026-12-24: one trit drove all 54 selectors and took 100 ns to do so. Now each row has an amplifier of its own.
        Sig rows = b.Amplify("fn_amplifiers", function[0], 3);
        Sig single = b.Gate(Gates.Mux3, "nti_sgn_pti", rows[0], b.Gate(Gates.Nti, "nti", other), signWord, b.Gate(Gates.Pti, "pti", other));
        Sig choice = b.Gate(Gates.Mux3, "and_cns_or", rows[1], b.Gate(Gates.Min, "and", a, other), b.Gate(Gates.Cons, "consensus", a, other), b.Gate(Gates.Max, "or", a, other));
        Sig arithmetic = b.Gate(Gates.Mux3, "msk_xor_abs", rows[2], b.Gate(Gates.Mul, "mask", a, other), b.Gate(Gates.Sum, "xor", a, other), b.Gate(Gates.Mul, "absolute", other, strongSign));
        b.Output("Y", b.Gate(Gates.Mux3, "group", function[1], single, choice, arithmetic));
        return b.Build();
    }
}
