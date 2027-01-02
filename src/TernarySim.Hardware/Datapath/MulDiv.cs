using System.Collections.Concurrent;
using TernarySim.Circuits;
using TernarySim.Isa;

namespace TernarySim.Hardware.Datapath;

/// <summary>Multiplies and divides one trit per cycle with a single adder.</summary>
public static class MulDiv
{
    private const int Width = 18;
    private const int Idle = -13; // every trit is -, which is also the reset value
    private const int Finish = 13; // every trit is +, and one more step wraps round to Idle
    private const int FirstStep = Finish - Width;

    /// <summary>Clock cycles from the first one with START to the one with DONE, both included. Division by zero takes 2.</summary>
    public const int Cycles = Width + 2;

    private static readonly ConcurrentDictionary<bool, ModuleDef> Cache = new();

    /// <summary>
    /// START, OP(4), A, B -> Y, OTHER, S(1), C(1), DONE, ZERODIV. With MULH and MOD, OTHER is what MUL and DIV would give. A and B are taken in the first cycle; START and OP must stay
    /// until DONE. The results are valid in the cycle with DONE. DONE does not depend on START within a cycle, and
    /// dropping START abandons the work.
    /// </summary>
    public static ModuleDef Build(bool fastAdder = false)
    {
        return Cache.GetOrAdd(fastAdder, Create);
    }

    private static ModuleDef Create(bool fast)
    {
        ModuleBuilder b = new ModuleBuilder(fast ? "MulDivFast" : "MulDiv")
        {
            PinDocs = PinTexts.Of("MulDiv"),
            Title = "Multiplier and divider",
            Summary = "Works through one trit per cycle and finishes after 20 cycles.",
            Doc = "Both jobs share three registers and one adder. Multiplying looks at the lowest trit of A, adds B, nothing or -B to the high word, and moves both words down one place. "
                + "There are no partial products to prepare and no sign rules, because a trit times a word is only pass, clear or invert. "
                + "Dividing runs the other way: it moves the dividend up into the high word and tries to take the divisor away. "
                + "Each quotient trit may be -, 0 or +, so the remainder is kept as close to zero as possible, which gives the nearest quotient instead of the truncated one. "
                + "The last cycle repairs that: if the remainder has the wrong sign, the same adder moves the remainder by one divisor or the quotient by one.",
        };
        b.ShareClock();
        Sig start = b.Input("START", 1, NetRole.Control, true);
        Sig op = b.Input("OP", 4, NetRole.Control);
        Sig a = b.Input("A", Width);
        Sig other = b.Input("B", Width);

        ModuleInstance decode = b.Add(CreateDecoder(), "decode", ("OP", op));
        Sig count = b.Wire("step", 3, NetRole.Control);
        Sig noDivisor = b.Wire("no_divisor", 1, NetRole.Control, true);
        ModuleInstance counter = b.Add(CreateCounter(), "counter", ("COUNT", count), ("START", start), ("NO_DIVISOR", noDivisor));
        b.Drive(count, b.Reg("count", counter["NEXT"], resetTo: -1));
        ModuleInstance control = b.Add(CreateControl(), "control",
            ("STATE", counter["STATE"]), ("START", start), ("DIVIDE", decode["DIVIDE"]), ("HIGH", decode["HIGH"]), ("NO_DIVISOR", noDivisor));
        // PHASE and TIMES each steer more than a word's width of gates, so a few buffers share that out.
        Sig phase = b.Amplify("phase", control["PHASE"], 3);

        Sig high = b.Wire("high_word", Width);
        Sig low = b.Wire("low_word", Width);
        Sig factor = b.Reg("operand", other, control["LOAD"]);
        Sig nextTrit = low[Width - 1];

        Sig highSign = b.Add(Words.Sign(Width), "high_sign", ("A", high))["S"];
        Sig divisorSign = b.Add(Words.Sign(Width), "divisor_sign", ("A", factor))["S"];
        // Below the dividend trits still to come, the low word holds finished quotient trits. They only decide when the
        // rest of the dividend is 0, and then both digits of a tie lead to the right answer after the repair.
        Sig restSign = b.Add(Words.Sign(Width - 1), "rest_sign", ("A", low[0..(Width - 1)]))["S"];
        b.Drive(noDivisor, b.Gate(Gates.And2, "divide_by_zero", decode["DIVIDE"], b.Gate(Gates.IsZero, "divisor_is_zero", divisorSign)));

        // The first non-zero trit that leaves the dividend is its sign, so one flip-flop is enough to learn it.
        Sig dividendSign = b.Wire("dividend_sign_now", 1, NetRole.Flag);
        Sig seen = b.Gate(Gates.Lead, "first_trit_seen", dividendSign, nextTrit);
        b.Drive(dividendSign, b.Reg("dividend_sign", b.Gate(Gates.Gate0, "forget_sign", control["RUN"], seen), control["ADVANCE"]));

        ModuleInstance trial = b.Add(CreateTrial(), "trial", ("HIGH_SIGN", highSign), ("NEXT_TRIT", nextTrit), ("DIVISOR_SIGN", divisorSign));
        Sig repair = b.Add(CreateRepair(), "repair",
            ("REMAINDER_SIGN", highSign), ("DIVIDEND_SIGN", dividendSign), ("DIVISOR_SIGN", divisorSign))["REPAIR"];

        Sig repairRemainder = b.Gate(Gates.Gate0, "repair_remainder", control["FIX_REMAINDER"], repair);
        Sig times = b.Gate(Gates.Mux3, "times", phase[0], low[0], repairRemainder, trial["TIMES"]);
        Sig scaled = b.Gate(Gates.Mul, "scaled", factor, b.Gate(Gates.Buf, "times_buffer", times));
        Sig repairQuotient = b.Gate(Gates.Gate0, "repair_quotient", control["FIX_QUOTIENT"], b.Gate(Gates.Sti, "against", repair));
        Sig movedUp = Sig.Concat(nextTrit, high[0..(Width - 1)]);
        Sig source = b.Gate(Gates.Mux3, "source", control["SOURCE"], movedUp, high, low);
        ModuleInstance adder = b.Add(Adders.Get(Width, fast), "adder", ("A", source), ("B", scaled), ("CIN", repairQuotient));
        Sig sum = b.Named("sum", adder["S"]);

        Sig doubled = b.Add(Words.SumSign(Width), "compare", ("A", source), ("B", sum))["S"];
        ModuleInstance verdict = b.Add(CreateVerdict(), "verdict",
            ("TOP", high[Width - 1]), ("COMPARE", doubled), ("REST_SIGN", restSign), ("SIGN", trial["SIGN"]), ("DIGIT", trial["DIGIT"]));

        Sig remainder = b.Gate(Gates.Mux2, "remainder", verdict["TAKE"], source, sum);
        Sig highAfterMultiply = Sig.Concat(sum[1..Width], adder["COUT"]);
        Sig lowAfterMultiply = Sig.Concat(low[1..Width], sum[0]);
        Sig lowAfterDivide = Sig.Concat(verdict["QUOTIENT"], low[0..(Width - 1)]);
        Sig highNext = b.Gate(Gates.Mux3, "high_next", phase[1], highAfterMultiply, b.Const(0, Width), remainder);
        Sig lowNext = b.Gate(Gates.Mux3, "low_next", phase[2], lowAfterMultiply, a, lowAfterDivide);
        b.Drive(high, b.Reg("high", highNext, control["ADVANCE"]));
        b.Drive(low, b.Reg("low", lowNext, control["ADVANCE"]));

        Sig carryFlag = b.Gate(Gates.Gate0, "carry_flag", decode["CARRY"], highSign);
        Sig resultSign = b.Add(Words.Sign(Width), "result_sign", ("A", sum))["S"];
        b.Output("Y", sum);
        // 2026-12-31: for MULW and DIVM. With HIGH the adder repairs the remainder in the last cycle, so the quotient has a small one of its own.
        Sig otherRepair = b.Gate(Gates.Gate0, "other_repair", decode["DIVIDE"], b.Gate(Gates.Sti, "other_way", repair));
        b.Output("OTHER", b.Add(CreateStep(), "other", ("A", low), ("BY", otherRepair))["S"]);
        b.Output("S", b.Gate(Gates.Lead, "sign_flag", carryFlag, resultSign), NetRole.Flag);
        b.Output("C", carryFlag, NetRole.Flag);
        b.Output("DONE", control["DONE"], NetRole.Control, true);
        b.Output("ZERODIV", control["ZERODIV"], NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateDecoder()
    {
        return Logic.Synthesize(
            "MulDivDecoder",
            [new LogicPort("OP", 4)],
            [new LogicPort("DIVIDE", 1, true), new LogicPort("HIGH", 1, true), new LogicPort("CARRY", 1, true)],
            (int[] v) => (Op)v[0] switch
            {
                Op.Mul => [-1, -1, 1],
                Op.Mulh or Op.Mulw => [-1, 1, -1],
                Op.Div => [1, -1, -1],
                Op.Mod or Op.Divm => [1, 1, -1],
                _ => null,
            },
            "Operation decoder",
            "Tells the operations apart.",
            "DIVIDE chooses between the two procedures. HIGH says that the answer is in the high word, which holds the upper half of a product or the remainder of a division. "
                + "Only MUL sets the carry flag. For this unit MULW is a MULH and DIVM a MOD; that both results are kept is decided outside. The other 75 operation numbers never start this unit, so the table leaves them open and a few gates are enough.");
    }

    private static ModuleDef CreateStep()
    {
        ModuleBuilder b = new ModuleBuilder("MulDivStep")
        {
            Title = "One more or less",
            Summary = "Adds a single trit to a word: 1, 0 or -1.",
            Doc = "The low word holds the quotient while the main adder is busy with the remainder. All that can be missing is 1, up or down, and for that a chain of half adders is enough: "
                + "SUM makes the trit, CONS the carry. The carry is a trit like any other, so the same chain counts up and down.",
        };
        Sig number = b.Input("A", Width);
        Sig carry = b.Input("BY", 1);
        List<Sig> sums = new List<Sig>();
        for (int i = 0; i < Width; i++)
        {
            sums.Add(b.Gate(Gates.Sum, "sum" + i, number[i], carry));
            if (i < Width - 1)
            {
                carry = b.Gate(Gates.Cons, "carry" + i, number[i], carry);
            }
        }
        b.Output("S", Sig.Concat(sums));
        return b.Build();
    }

    private static ModuleDef CreateCounter()
    {
        return Logic.Synthesize(
            "MulDivCounter",
            [new LogicPort("COUNT", 3), new LogicPort("START", 1, true), new LogicPort("NO_DIVISOR", 1, true)],
            [new LogicPort("NEXT", 3), new LogicPort("STATE")],
            (int[] v) =>
            {
                int count = v[0];
                bool start = v[1] > 0;
                bool noDivisor = v[2] > 0;
                return count switch
                {
                    Idle => [start ? FirstStep : Idle, -1],
                    Finish => [Idle, 1],
                    _ => [start && !noDivisor ? count + 1 : Idle, 0],
                };
            },
            "Step counter",
            "Works out the next step and says whether the unit rests, works or finishes.",
            "The counter rests at -13, where all three trits are -. START sets it to -5; eighteen steps later it reaches 13, the finishing cycle, where all three are +, and one more step wraps round to rest. "
                + "That choice makes STATE cheap: it is the consensus of the three trits, - at rest, + in the finishing cycle and 0 while working. "
                + "Three trits count to 27, just enough for the 20 cycles; binary would need five bits.");
    }

    private static ModuleDef CreateControl()
    {
        return Logic.Synthesize(
            "MulDivControl",
            [
                new LogicPort("STATE"),
                new LogicPort("START", 1, true),
                new LogicPort("DIVIDE", 1, true),
                new LogicPort("HIGH", 1, true),
                new LogicPort("NO_DIVISOR", 1, true),
            ],
            [
                new LogicPort("LOAD", 1, true),
                new LogicPort("RUN", 1, true),
                new LogicPort("ADVANCE", 1, true),
                new LogicPort("PHASE"),
                new LogicPort("SOURCE"),
                new LogicPort("FIX_REMAINDER", 1, true),
                new LogicPort("FIX_QUOTIENT", 1, true),
                new LogicPort("DONE", 1, true),
                new LogicPort("ZERODIV", 1, true),
            ],
            (int[] v) =>
            {
                int load = v[1];
                bool divide = v[2] > 0;
                bool high = v[3] > 0;
                int stop = v[4];
                return v[0] switch
                {
                    < 0 => [load, -1, load, 0, null, -1, -1, -1, -1],
                    0 => [-1, 1, 1, divide ? 1 : -1, divide ? -1 : 0, -1, -1, stop, stop],
                    _ => [-1, -1, -1, 0, high ? 0 : 1, divide && high ? 1 : -1, divide && !high ? 1 : -1, 1, -1],
                };
            },
            "Step control",
            "Tells every part what to do while the unit rests, works or finishes.",
            "START loads the operands at rest. "
                + "PHASE is one trit that steers both registers: - means a multiply step, + a divide step and 0 means load. "
                + "SOURCE picks what the adder works on, and in the finishing cycle one of the FIX signals may let the repair through. "
                + "A divisor of 0 ends the work in the first step with DONE and ZERODIV together.");
    }

    private static ModuleDef CreateTrial()
    {
        ModuleBuilder b = new ModuleBuilder("DivideTrial")
        {
            Title = "Trial digit",
            Summary = "Guesses the next quotient trit from two signs.",
            Doc = "The divisor should be taken away in the direction that brings the remainder closer to zero. "
                + "If both have the same sign the quotient trit would be +, if they differ it would be -. "
                + "TIMES is the opposite of that trit, because the adder adds and we want to subtract.",
        };
        Sig highSign = b.Input("HIGH_SIGN", 1, NetRole.Flag);
        Sig nextTrit = b.Input("NEXT_TRIT");
        Sig divisorSign = b.Input("DIVISOR_SIGN", 1, NetRole.Flag);
        Sig sign = b.Gate(Gates.Lead, "sign", highSign, nextTrit);
        Sig digit = b.Gate(Gates.Mul, "digit", sign, divisorSign);
        b.Output("SIGN", sign, NetRole.Flag);
        b.Output("DIGIT", digit);
        b.Output("TIMES", b.Gate(Gates.Sti, "opposite", digit), NetRole.Control);
        return b.Build();
    }

    private static ModuleDef CreateVerdict()
    {
        ModuleBuilder b = new ModuleBuilder("DivideVerdict")
        {
            Title = "Keep or undo",
            Summary = "Accepts the trial subtraction only if the remainder got closer to zero.",
            Doc = "Old remainder plus new remainder has the sign of the old one exactly when the new one is smaller in size, and that sign can be found without a carry. "
                + "TOP is the nineteenth trit of the old remainder, so it is asked first. "
                + "If the sum is 0, both are equally far from zero; then the dividend trits still to come decide, because they tip the balance to one side. "
                + "Without that last rule a later quotient trit could need the value 2, which does not exist.",
        };
        Sig top = b.Input("TOP");
        Sig compare = b.Input("COMPARE", 1, NetRole.Flag);
        Sig restSign = b.Input("REST_SIGN", 1, NetRole.Flag);
        Sig sign = b.Input("SIGN", 1, NetRole.Flag);
        Sig digit = b.Input("DIGIT");
        Sig exact = b.Gate(Gates.Lead, "with_top", top, compare);
        Sig decided = b.Gate(Gates.Lead, "break_tie", exact, restSign);
        Sig take = b.Gate(Gates.Same, "take", decided, sign);
        b.Output("TAKE", take, NetRole.Control, true);
        b.Output("QUOTIENT", b.Gate(Gates.Gate0, "quotient", take, digit));
        return b.Build();
    }

    private static ModuleDef CreateRepair()
    {
        ModuleBuilder b = new ModuleBuilder("DivideRepair")
        {
            Title = "Truncation repair",
            Summary = "Finds out whether the nearest quotient went past the truncated one, and in which direction.",
            Doc = "Programs expect -7 / 2 to be -3 with remainder -1, so a remainder must have the sign of the dividend. "
                + "If the signs of remainder and dividend are opposite, the quotient is one step too far from zero. "
                + "REPAIR is then the product of the operand signs: the remainder gets that many divisors added and the quotient gets it subtracted. Otherwise it is 0.",
        };
        Sig remainderSign = b.Input("REMAINDER_SIGN", 1, NetRole.Flag);
        Sig dividendSign = b.Input("DIVIDEND_SIGN", 1, NetRole.Flag);
        Sig divisorSign = b.Input("DIVISOR_SIGN", 1, NetRole.Flag);
        Sig agreement = b.Gate(Gates.Mul, "agreement", remainderSign, dividendSign);
        Sig opposite = b.Gate(Gates.Nti, "opposite", agreement);
        Sig direction = b.Gate(Gates.Mul, "direction", dividendSign, divisorSign);
        b.Output("REPAIR", b.Gate(Gates.Gate0, "repair", opposite, direction), NetRole.Control);
        return b.Build();
    }
}
