using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>U25: calculates with floating point numbers, one small step in every clock cycle. MathDevice does the same steps in C#.</summary>
internal static class MathChip
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    private const int Word = 18;
    private const int Mantissa = MathDevice.MantissaTrits;
    private const int ExponentTrits = 5;

    // How far the numbers of a sum are moved up at first. The three trits below keep what a shift would lose.
    private const int Spare = 3;

    // How far the second factor and the divisor are moved up.
    private const int Raised = 2;

    private static readonly Lazy<ModuleDef> AccessModule = new(CreateAccess);
    private static readonly Lazy<ModuleDef> OrderModule = new(CreateOrder);
    private static readonly Lazy<ModuleDef> NextModule = new(CreateNext);
    private static readonly Lazy<ModuleDef> MeaningModule = new(CreateMeaning);
    private static readonly Lazy<ModuleDef> PhasesModule = new(CreatePhases);
    private static readonly Lazy<ModuleDef> SequencerModule = new(CreateSequencer);
    private static readonly Lazy<ModuleDef> ExponentModule = new(CreateExponent);
    private static readonly Lazy<ModuleDef> TakeApartModule = new(CreateTakeApart);
    private static readonly Lazy<ModuleDef> CounterModule = new(CreateCounter);
    private static readonly Lazy<ModuleDef> TritPickerModule = new(CreateTritPicker);
    private static readonly Lazy<ModuleDef> SumModule = new(CreateSum);
    private static readonly Lazy<ModuleDef> DigitModule = new(CreateDigit);
    private static readonly Lazy<ModuleDef> LeaderModule = new(CreateLeader);
    private static readonly Lazy<ModuleDef> LeaderGroupModule = new(CreateLeaderGroup);
    private static readonly Lazy<ModuleDef> LeaderPlaceModule = new(CreateLeaderPlace);
    private static readonly Lazy<ModuleDef> VerdictModule = new(CreateVerdict);
    private static readonly Lazy<ModuleDef> PackerModule = new(CreatePacker);
    private static readonly Lazy<ModuleDef> WorkModule = new(CreateWork);
    private static readonly Lazy<ModuleDef> AnswerModule = new(CreateAnswer);

    /// <summary>What <see cref="OrderModule"/> says about an order.</summary>
    private static readonly string[] Meanings = ["SUMS", "TURN_B", "COMPARES", "TIMES", "OVER", "WHOLE", "CUTS", "FROM"];

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("MathChip")
        {
            Title = "Math chip",
            Summary = "Adds, subtracts, multiplies, divides and compares floating point numbers, and turns them into whole numbers and back.",
            PinDocs = PinTexts.Of("MathChip"),
            Doc = "A program writes two numbers to A and B and an order to COMMAND, waits until STATUS is no longer above 0, and reads RESULT. Early home computers had an empty socket for such a chip, called a coprocessor.\n\n"
                + "There is one adder and one shifter, and every order uses them again and again. The sequencer says in each clock cycle what goes in and where the answer is kept. X and Y are the two registers for work in progress. "
                + "A sum takes 4 cycles, a product 16, one for each trit of a factor and two more, and a quotient 34.\n\n"
                + "At the end every result goes the same way: the leader finds its first trit that is not 0, the shifter moves that trit to its place, and the exponent changes by the same distance. "
                + "What falls out at the lower end was less than half of the last trit, so the result is rounded correctly without any more work.\n\n"
                + "When POWER is - the chip is as good as pulled out of its socket: it drives nothing and forgets everything.",
        };
        b.ShareClock(oneInput: true);
        Sig power = b.Input("POWER", 1, NetRole.Control, true);
        b.ResetFrom(b.Or("reset_or_no_power", b.Reset, b.Not("no_power", power)));
        Sig register = b.Gate(Gates.Buf, "register_amplifier", b.Input("REG", 2, NetRole.Address));
        Sig select = b.And("is_chosen", b.Input("SELECT", 1, NetRole.Control, true), power);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig direction = b.Input("RW", 1, NetRole.Control);
        Sig bus = b.InOut("D", Word);
        Sig written = b.Gate(Gates.Buf, "data_amplifier", bus);

        Sig busy = b.Wire("busy", 1, NetRole.Control, true);
        Sig locked = b.Wire("locked", 1, NetRole.Control, true);
        ModuleInstance access = b.Add(AccessModule.Value, "access", ("REG", register), ("SELECT", select), ("RW", direction), ("READY", ready), ("LOCKED", locked), ("ORDER", written[0..2]));
        Sig a = b.Reg("a", written, access["WRITE_A"], resetTo: 0);
        Sig other = b.Reg("b", written, access["WRITE_B"], resetTo: 0);
        Sig signA = a[Mantissa - 1];
        Sig signB = other[Mantissa - 1];

        Sig isLast = b.Wire("is_last_step", 1, NetRole.Control, true);
        ModuleInstance steps = b.Add(SequencerModule.Value, "sequencer", ("D", written[0..3]), ("START", access["START"]), ("LAST", isLast));
        b.Drive(busy, steps["BUSY"]);
        b.Drive(locked, steps["LOCKED"]);

        // The registers for work in progress.
        Sig x = b.Wire("x_now", Word);
        Sig y = b.Wire("y_now", Word);
        Sig result = b.Wire("result_now", Word);
        Sig aside = b.Wire("aside_now", 1);

        Sig number = b.Wire("number", Word);
        ModuleInstance leader = b.Add(LeaderModule.Value, "leader", ("A", number));
        ModuleInstance exponent = b.Add(ExponentModule.Value, "exponent",
            ("A", a[Mantissa..Word]), ("B", other[Mantissa..Word]), ("SIGN_A", signA), ("SIGN_B", signB), ("CHANGE", leader["CHANGE"]), ("PACK", steps["PACK"]), ("LOAD", steps["LOAD"]),
            ("SUMS", steps["SUMS"]), ("TIMES", steps["TIMES"]), ("WHOLE", steps["WHOLE"]), ("FROM", steps["FROM"]));
        ModuleInstance counter = b.Add(CounterModule.Value, "counter",
            ("DISTANCE", exponent["DISTANCE"]), ("LOAD", steps["LOAD"]), ("NEXT", steps["NEXT_STEP"]), ("TIMES", steps["TIMES"]), ("OVER", steps["OVER"]));
        b.Drive(isLast, counter["LAST"]);
        ModuleInstance parts = b.Add(TakeApartModule.Value, "take_apart",
            ("A", a), ("B", other[0..Mantissa]), ("SWAP", exponent["SWAP"]), ("FAR", exponent["FAR"]), ("SUMS", steps["SUMS"]), ("TIMES", steps["TIMES"]), ("WHOLE", steps["WHOLE"]), ("FROM", steps["FROM"]), ("TURN_B", steps["TURN_B"]));

        ModuleInstance digit = b.Add(DigitModule.Value, "digit",
            ("X", x), ("Y", y), ("SIGN_A", signA), ("SIGN_B", signB), ("ASIDE", aside), ("DIVIDES", steps["DIVIDES"]), ("CUTS", steps["CUTS"]));
        b.Drive(aside, b.Reg("aside", digit["NEXT_ASIDE"], steps["KEEP_ASIDE"], resetTo: 0));
        Sig trit = b.Add(TritPickerModule.Value, "factor_trit", ("A", a[0..Mantissa]), ("N", counter["STEP"]))["Q"];
        ModuleInstance sum = b.Add(SumModule.Value, "sum",
            ("X", x), ("Y", y), ("B", other[0..Mantissa]), ("KIND", steps["KIND"]), ("ADDS_Y", steps["ADDS_Y"]), ("BACK", steps["BACK"]), ("TRIT", trit), ("LESS", digit["LESS"]), ("DIGIT", digit["DIGIT"]),
            ("ONE", b.Gate(Gates.Gate0, "correction", steps["CORRECTS"], aside)));

        Sig quotient = Sig.Concat(b.Const(0, Raised), result[0..(Word - Raised)]);
        Sig ways = b.Amplify("shifter_amplifiers", steps["SHIFTS"], 2);
        b.Drive(number, b.Gate(Gates.Mux3, "shifter_input", Sig.Concat(Sig.Repeat(ways[0], 9), Sig.Repeat(ways[1], 9)), y, x, quotient));
        Sig distance = b.Pick("distance", steps["PACK"], counter["STEP"], leader["RIGHT"]);
        Sig shifted = b.Add(Shifter.Barrel(), "shifter", ("A", number), ("N", distance), ("RIGHT", b.Const(1, 1)), ("ROT", steps["TURNS_ROUND"]))["Y"];

        ModuleInstance work = b.Add(WorkModule.Value, "work",
            ("START_X", parts["X"]), ("START_Y", parts["Y"]), ("SUM", sum["S"]), ("SHIFTED", shifted), ("X_FROM", steps["X_FROM"]), ("Y_FROM", steps["Y_FROM"]),
            ("KEEP_X", steps["KEEP_X"]), ("KEEP_Y", steps["KEEP_Y"]), ("BACK", steps["BACK"]), ("TAKES", digit["TAKES"]));
        b.Drive(x, work["X"]);
        b.Drive(y, work["Y"]);

        ModuleInstance packer = b.Add(PackerModule.Value, "packer",
            ("SHIFTED", shifted[0..Mantissa]), ("X", x), ("EXPONENT", exponent["SUM"]), ("SIGN_A", signA), ("SIGN_B", signB), ("BIG", exponent["BIG"]), ("LOAD", steps["LOAD"]), ("PACK", steps["PACK"]),
            ("WHOLE", steps["WHOLE"]), ("COMPARES", steps["COMPARES"]), ("OVER", steps["OVER"]));
        Sig nextResult = b.Pick("next_result", steps["BACK"], packer["RESULT"], Sig.Concat(b.Gate(Gates.Gate0, "new_digit", digit["TAKES"], digit["DIGIT"]), result[0..(Word - 1)]));
        b.Drive(result, b.Reg("result", nextResult, b.Or("result_changes", steps["BACK"], steps["PACK"]), resetTo: 0));

        ModuleInstance answer = b.Add(AnswerModule.Value, "answer",
            ("REG", register), ("A", a), ("B", other), ("RESULT", result), ("SIGN", packer["SIGN"]), ("RANGE", packer["RANGE"]), ("BY_NOTHING", packer["BY_NOTHING"]),
            ("BUSY", busy), ("PACK", steps["PACK"]), ("START", access["START"]));
        b.DriveBus("drive_data", bus, access["READS"], answer["Q"]);
        b.Output("DONE", b.And("done", steps["DONE"], power), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateWork()
    {
        ModuleBuilder b = new ModuleBuilder("MathWork")
        {
            Title = "Work registers",
            Summary = "X and Y hold the numbers that an order is working on.",
            Doc = "X takes the first number, then every sum, or a whole number from the shifter. Y takes the second number, then the same after the shifter has moved it.\n\n"
                + "In a division Y also remembers the rest as it was before the divisor was taken off, moved up by one trit. When the new rest is further from 0 than the old one, X takes it back.",
        };
        b.BufferReset();
        Sig startX = b.Input("START_X", Word);
        Sig startY = b.Input("START_Y", Word);
        Sig sum = b.Input("SUM", Word);
        Sig shifted = b.Input("SHIFTED", Word);
        Sig fromX = b.Input("X_FROM", 1, NetRole.Control);
        Sig fromY = b.Input("Y_FROM", 1, NetRole.Control);
        Sig keepX = b.Input("KEEP_X", 1, NetRole.Control, true);
        Sig keepY = b.Input("KEEP_Y", 1, NetRole.Control, true);
        Sig back = b.Input("BACK", 1, NetRole.Control, true);
        Sig takes = b.Input("TAKES", 1, NetRole.Control, true);
        Sig nextX = b.Gate(Gates.Mux3, "next_x", fromX, startX, sum, shifted);
        Sig x = b.Reg("x", nextX, b.Or("x_changes", keepX, b.And("divisor_comes_back", back, b.Not("too_much", takes))), resetTo: 0);
        Sig nextY = b.Gate(Gates.Mux3, "next_y", fromY, startY, Sig.Concat(b.Const(0, 1), x[0..(Word - 1)]), shifted);
        b.Output("X", x);
        b.Output("Y", b.Reg("y", nextY, keepY, resetTo: 0));
        return b.Build();
    }

    private static ModuleDef CreateAnswer()
    {
        ModuleBuilder b = new ModuleBuilder("MathAnswer")
        {
            Title = "Answer",
            Summary = "Gives the register that a program reads, and knows whether a result is there.",
            Doc = "STATUS is put together here: the sign of the result, RANGE, BY_NOTHING, and as the fourth trit the state. It is + while the chip works, - when a result is there, and 0 when nothing has been asked since the reset. So a program only looks whether STATUS is above 0.\n\n"
                + "The register behind RESULT always reads 14, the trits of a mantissa. An empty socket gives 0 there, which is how a program finds out that there is a chip.",
        };
        b.BufferReset();
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig a = b.Input("A", Word);
        Sig other = b.Input("B", Word);
        Sig result = b.Input("RESULT", Word);
        Sig sign = b.Input("SIGN");
        Sig range = b.Input("RANGE");
        Sig byNothing = b.Input("BY_NOTHING");
        Sig busy = b.Input("BUSY", 1, NetRole.Control, true);
        Sig pack = b.Input("PACK", 1, NetRole.Control, true);
        Sig start = b.Input("START", 1, NetRole.Control, true);
        Sig finished = b.Reg("finished", b.And("ends", pack, b.Not("no_start", start)), b.Or("ends_or_starts", pack, start), resetTo: -1);
        Sig state = b.Pick("state", busy, b.Gate(Gates.Gate0, "result_is_there", finished, b.Const(-1, 1)), b.Const(1, 1));
        Sig zero = b.Const(0, Word);
        ModuleInstance chosen = b.Add(RegisterSelector.For(Word), "chosen_register", ("REG", register),
            (RegisterSelector.Port(-4), zero), (RegisterSelector.Port(-3), zero), (RegisterSelector.Port(-2), zero), (RegisterSelector.Port(-1), zero),
            (RegisterSelector.Port(0), b.Widen(Sig.Concat(sign, range, byNothing, state), Word)),
            (RegisterSelector.Port(1), a), (RegisterSelector.Port(2), other), (RegisterSelector.Port(3), result),
            (RegisterSelector.Port(4), b.Const(MathDevice.MantissaTrits, Word)));
        b.Output("Q", chosen["Q"]);
        b.Output("STATE", state);
        return b.Build();
    }

    private static ModuleDef CreateAccess()
    {
        ModuleBuilder b = new ModuleBuilder("MathAccess")
        {
            Title = "Access to the math chip",
            Summary = "Tells reads from writes and finds the register that a write is meant for.",
            Doc = "COMMAND is register 0, A is 1 and B is 2. RESULT, 3, can only be read, and so can register 4, which always holds 14: an empty socket gives 0 there, so a program sees whether the chip exists.\n\n"
                + "While the chip works LOCKED is + and every write is ignored, because the numbers in A and B are needed until the end. Only in the last cycle new ones may already come in. A command whose two lowest trits are 0 is no order, and nothing starts.",
        };
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        Sig direction = b.Gate(Gates.Buf, "direction_amplifier", b.Input("RW", 1, NetRole.Control));
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig locked = b.Input("LOCKED", 1, NetRole.Control, true);
        Sig order = b.Input("ORDER", 2);
        b.Output("READS", b.And("reads", select, b.Gate(Gates.IsPlus, "is_read", direction)), NetRole.Control, true);
        Sig writes = b.And("writes", b.And("write_ends", select, b.Gate(Gates.Nti, "is_write", direction), ready), b.Not("at_rest", locked));
        Sig highZero = b.Gate(Gates.IsZero, "high_zero", register[1]);
        b.Output("WRITE_A", b.And("write_a", writes, b.Gate(Gates.IsPlus, "low_plus", register[0]), highZero), NetRole.Control, true);
        b.Output("WRITE_B", b.And("write_b", writes, b.Gate(Gates.Nti, "low_minus", register[0]), b.Gate(Gates.IsPlus, "high_plus", register[1])), NetRole.Control, true);
        Sig isOrder = b.Not("is_order", b.Gate(Gates.IsZero, "no_order", b.Gate(Gates.Lead, "first_of_order", order[1], order[0])));
        b.Output("START", b.And("start", b.And("write_command", writes, b.Gate(Gates.IsZero, "low_zero", register[0]), highZero), isOrder), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateOrder()
    {
        static int Yes(bool value)
        {
            return value ? 1 : -1;
        }
        return Logic.Synthesize(
            "MathOrder",
            [new LogicPort("ORDER", 2)],
            [
                new LogicPort("SUMS", 1, true), new LogicPort("TURN_B", 1, true), new LogicPort("COMPARES", 1, true), new LogicPort("TIMES", 1, true), new LogicPort("OVER", 1, true),
                new LogicPort("WHOLE", 1, true), new LogicPort("CUTS", 1, true), new LogicPort("FROM", 1, true),
            ],
            (int[] v) =>
            {
                int order = v[0];
                return
                [
                    Yes(order is MathDevice.Add or MathDevice.Subtract or MathDevice.Compare), Yes(order is MathDevice.Subtract or MathDevice.Compare), Yes(order == MathDevice.Compare),
                    Yes(order == MathDevice.Multiply), Yes(order == MathDevice.Divide), Yes(order is MathDevice.ToWhole or MathDevice.Round), Yes(order == MathDevice.ToWhole),
                    Yes(order == MathDevice.FromWhole),
                ];
            },
            "Meaning of an order",
            "Turns the two trits of an order into the questions that the parts of the chip ask.",
            "Two trits have nine values: one for nothing and eight orders. The orders are numbered so that relatives stand close together: + and - in the lower trit are add and subtract, + and - in the upper one are multiply and divide.");
    }

    private static ModuleDef CreateNext()
    {
        return Logic.Synthesize(
            "MathNext",
            [new LogicPort("PHASE", 2), new LogicPort("ORDER", 2), new LogicPort("LAST", 1, true)],
            [new LogicPort("NEXT", 2)],
            (int[] v) =>
            {
                bool whole = v[1] is MathDevice.ToWhole or MathDevice.Round;
                MathPhase afterDigit = v[2] > 0 ? MathPhase.Pack : MathPhase.Work;
                MathPhase next = (MathPhase)v[0] switch
                {
                    MathPhase.Load => v[1] switch { MathDevice.FromWhole => MathPhase.Pack, MathDevice.Multiply or MathDevice.Divide => MathPhase.Work, _ => MathPhase.Align },
                    MathPhase.Align => whole ? MathPhase.Shift : MathPhase.Sum,
                    MathPhase.Shift => MathPhase.Look,
                    MathPhase.Look => MathPhase.Sum,
                    MathPhase.Sum => MathPhase.Pack,
                    MathPhase.Work => v[1] == MathDevice.Divide ? MathPhase.Back : afterDigit,
                    MathPhase.Back => afterDigit,
                    _ => MathPhase.Idle,
                };
                return [(int)next];
            },
            "Next step",
            "Says what the chip does in the next clock cycle.",
            "It is a table of all steps and what follows them. Idle follows idle, so without a start nothing happens. "
                + "Work repeats itself for the 14 trits of a product. In a division it takes turns with back, 16 times.");
    }

    private static ModuleDef CreateMeaning()
    {
        ModuleBuilder b = new ModuleBuilder("MathMeaning")
        {
            Title = "Meaning, amplified",
            Summary = "Asks what kind of order this is, with an amplifier behind each answer.",
            Doc = "The answers go to all parts of the chip. One gate alone would need too long for so many readers.",
        };
        ModuleInstance table = b.Add(OrderModule.Value, "table", ("ORDER", b.Input("ORDER", 2)));
        foreach (string name in Meanings)
        {
            b.Output(name, b.Gate(Gates.Buf, name.ToLowerInvariant() + "_amplifier", table[name]), NetRole.Control, true);
        }
        return b.Build();
    }

    private static ModuleDef CreatePhases()
    {
        ModuleBuilder b = new ModuleBuilder("MathPhases")
        {
            Title = "Which phase",
            Summary = "Turns the two trits of PHASE into nine wires, of which one is +.",
            Doc = "Six gates look at the two trits, and each of the nine wires needs only one gate more.",
        };
        Sig phase = b.Input("PHASE", 2, NetRole.Control);
        Sig[] low = [b.Gate(Gates.Nti, "low_minus", phase[0]), b.Gate(Gates.IsZero, "low_zero", phase[0]), b.Gate(Gates.IsPlus, "low_plus", phase[0])];
        Sig[] high = [b.Gate(Gates.Nti, "high_minus", phase[1]), b.Gate(Gates.IsZero, "high_zero", phase[1]), b.Gate(Gates.IsPlus, "high_plus", phase[1])];
        foreach (MathPhase step in Enum.GetValues<MathPhase>())
        {
            int number = (int)step;
            int first = Core.T3.GetTrit(number, 0);
            string name = step.ToString();
            b.Output(name.ToUpperInvariant(), b.And("is_" + name.ToLowerInvariant(), low[first + 1], high[((number - first) / 3) + 1]), NetRole.Control, true);
        }
        return b.Build();
    }

    private static ModuleDef CreateSequencer()
    {
        ModuleBuilder b = new ModuleBuilder("MathSequencer")
        {
            Title = "Sequencer",
            Summary = "Remembers the order and the present step, and tells every part of the chip what to do in this clock cycle.",
            Doc = "PHASE has two trits and nine values: idle, load, align, shift, look, sum, work, back and pack. "
                + "A sum goes through load, align, sum and pack. A product has work 14 times in between, a quotient work and back 16 times. To a whole number the way is load, align, shift, look, sum and pack.\n\n"
                + "The outputs called KEEP let a register take its input. Those called FROM choose the input: - is the numbers just taken apart, 0 the adder, + the shifter. DONE is + in the last cycle of an order that wants an interrupt.",
        };
        b.BufferReset();
        Sig data = b.Input("D", 3);
        Sig start = b.Input("START", 1, NetRole.Control, true);
        Sig last = b.Input("LAST", 1, NetRole.Control, true);
        Sig order = b.Reg("order", data[0..2], start, resetTo: 0);
        Sig tells = b.Reg("tells", b.Gate(Gates.IsPlus, "will_tell", data[2]), start, resetTo: -1);
        Sig phase = b.Wire("phase_now", 2, NetRole.Control);
        Sig next = b.Add(NextModule.Value, "next", ("PHASE", phase), ("ORDER", order), ("LAST", last))["NEXT"];
        b.Drive(phase, b.Reg("phase", b.Pick("next_phase", start, next, b.Const((int)MathPhase.Load, 2)), resetTo: 0));
        ModuleInstance meaning = b.Add(MeaningModule.Value, "meaning", ("ORDER", order));
        foreach (string name in Meanings)
        {
            b.Output(name, meaning[name], NetRole.Control, true);
        }
        ModuleInstance phases = b.Add(PhasesModule.Value, "phases", ("PHASE", phase));

        Sig load = phases["LOAD"];
        Sig align = phases["ALIGN"];
        Sig shift = phases["SHIFT"];
        Sig look = phases["LOOK"];
        Sig sum = phases["SUM"];
        Sig work = phases["WORK"];
        Sig back = phases["BACK"];
        Sig pack = phases["PACK"];
        Sig idle = phases["IDLE"];
        Sig multiplies = b.And("multiplies", work, meaning["TIMES"]);
        Sig divides = b.And("divides", work, meaning["OVER"]);
        Sig one = b.Const(1, 1);
        Sig minus = b.Const(-1, 1);
        Sig zero = b.Const(0, 1);
        Sig Three(string name, Sig isMinus, Sig isPlus)
        {
            return b.Pick(name, isPlus, b.Pick(name + "_or_less", isMinus, zero, minus), one);
        }
        b.Output("BUSY", b.Not("is_busy", idle), NetRole.Control, true);
        b.Output("LOCKED", b.Not("is_locked", b.Or("may_begin", idle, pack)), NetRole.Control, true);
        b.Output("LOAD", b.Gate(Gates.Buf, "load", load), NetRole.Control, true);
        b.Output("BACK", b.Gate(Gates.Buf, "back", back), NetRole.Control, true);
        b.Output("PACK", b.Gate(Gates.Buf, "pack", pack), NetRole.Control, true);
        b.Output("DIVIDES", divides, NetRole.Control, true);
        b.Output("KIND", Three("kind", multiplies, divides), NetRole.Control);
        b.Output("ADDS_Y", b.And("adds_y", sum, meaning["SUMS"]), NetRole.Control, true);
        b.Output("CORRECTS", b.And("corrects", sum, meaning["WHOLE"]), NetRole.Control, true);
        b.Output("TURNS_ROUND", b.And("turns_round", align, meaning["WHOLE"]), NetRole.Control, true);
        b.Output("SHIFTS", Three("shifts", b.And("shifts_y", align, meaning["SUMS"]), b.And("shifts_quotient", pack, meaning["OVER"])), NetRole.Control);
        b.Output("X_FROM", Three("x_from", load, shift), NetRole.Control);
        b.Output("Y_FROM", Three("y_from", load, align), NetRole.Control);
        b.Output("KEEP_X", b.Or("keep_x", b.Or("moves_x", load, shift), sum, work), NetRole.Control, true);
        b.Output("KEEP_Y", b.Or("keep_y", load, align, divides), NetRole.Control, true);
        b.Output("KEEP_ASIDE", b.Or("keep_aside", look, divides), NetRole.Control, true);
        b.Output("NEXT_STEP", b.Or("next_step", multiplies, back), NetRole.Control, true);
        b.Output("DONE", b.And("done", pack, tells), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateExponent()
    {
        ModuleBuilder b = new ModuleBuilder("MathExponent")
        {
            Title = "Exponent",
            Summary = "Works out the exponent of the result, and first how far apart the exponents of the two numbers are.",
            Doc = "One small adder serves twice. In the first cycle it subtracts the exponents, or adds them for a product. In the last cycle it adds the distance over which the result had to move.\n\n"
                + "For a sum the number with the larger exponent must go to X, so SWAP is + when that is B. A 0 has no exponent, so it always counts as the smaller number. FAR says that the exponents are more than 13 apart. The smaller number then lies wholly below the last trit of the larger one.\n\n"
                + "To a whole number the exponent of A is compared with 13, where the point stands behind the last trit. BIG says that the number is too large for a word.",
        };
        b.BufferReset();
        Sig a = b.Input("A", 4);
        Sig other = b.Input("B", 4);
        Sig signA = b.Input("SIGN_A");
        Sig signB = b.Input("SIGN_B");
        Sig change = b.Input("CHANGE", 4);
        Sig pack = b.Input("PACK", 1, NetRole.Control, true);
        Sig load = b.Input("LOAD", 1, NetRole.Control, true);
        Sig sums = b.Input("SUMS", 1, NetRole.Control, true);
        Sig times = b.Input("TIMES", 1, NetRole.Control, true);
        Sig whole = b.Input("WHOLE", 1, NetRole.Control, true);
        Sig from = b.Input("FROM", 1, NetRole.Control, true);

        Sig exponent = b.Wire("exponent_now", ExponentTrits);
        // TIMES is + or -, so it is the sign itself.
        Sig turned = b.Gate(Gates.Mul, "add_or_subtract", other, times);
        Sig second = b.Pick("exponent_or_point", whole, turned, b.Const(-(MathDevice.MantissaTrits - 1), 4));
        Sig sum = b.Add(Adders.Ripple(ExponentTrits), "adder",
            ("A", b.Pick("first", pack, b.Widen(a, ExponentTrits), exponent)), ("B", b.Pick("second", pack, b.Widen(second, ExponentTrits), b.Widen(change, ExponentTrits))),
            ("CIN", b.Gate(Gates.Gate0, "one_more", b.And("loads_product", load, times), b.Const(1, 1))))["S"];
        b.Output("SUM", sum);
        Sig firstOfUpper = b.Gate(Gates.Lead, "first_of_upper", sum[4], sum[3]);
        Sig firstOfLower = b.Gate(Gates.Lead, "first_of_lower", b.Gate(Gates.Lead, "first_of_middle", sum[2], sum[1]), sum[0]);
        Sig sign = b.Gate(Gates.Lead, "sign", firstOfUpper, firstOfLower);
        Sig isLess = b.And("b_is_larger", b.Gate(Gates.Nti, "is_negative", sign), b.Not("b_not_zero", b.Gate(Gates.IsZero, "b_is_zero", signB)));
        Sig swap = b.And("swap", sums, b.Or("a_is_smaller", b.Gate(Gates.IsZero, "a_is_zero", signA), isLess));
        b.Output("SWAP", b.Gate(Gates.Buf, "swap_amplifier", swap), NetRole.Control, true);
        b.Output("FAR", b.Not("is_far", b.Gate(Gates.IsZero, "is_near", firstOfUpper)), NetRole.Control, true);
        b.Output("BIG", b.And("big", whole, b.Gate(Gates.IsPlus, "over_four", b.Gate(Gates.Lead, "first_from_nine", firstOfUpper, sum[2]))), NetRole.Control, true);
        // The shifter always counts to the right.
        Sig turns = b.Gate(Gates.Sti, "turn_distance", b.Or("other_way", whole, swap));
        b.Output("DISTANCE", b.Gate(Gates.Mul, "distance", sum[0..3], turns));
        Sig larger = b.Pick("larger", swap, a, other);
        Sig kept = b.Pick("sum_or_larger", sums, sum, b.Widen(larger, ExponentTrits));
        b.Drive(exponent, b.Reg("exponent", b.Pick("or_whole_word", from, kept, b.Const(16, ExponentTrits)), load, resetTo: 0));
        return b.Build();
    }

    private static ModuleDef CreateTakeApart()
    {
        ModuleBuilder b = new ModuleBuilder("MathTakeApart")
        {
            Title = "Take apart",
            Summary = "Picks the mantissas out of the two numbers and puts them where X and Y need them.",
            Doc = "In balanced ternary the mantissa carries its own sign, so there is no sign to take care of. Subtracting is adding B with every trit of its mantissa turned round.\n\n"
                + "For a sum the number with the larger exponent goes to X and the other one to Y. Both move up by three trits, so the trits that Y loses when it moves down later are at first caught by these three. "
                + "That is enough for a result that is right in its last trit.\n\n"
                + "For a quotient and for a whole number X begins with the mantissa of A, and for a product with 0. A whole number that shall become a floating point number goes in as it is.",
        };
        Sig a = b.Input("A", Word);
        Sig other = b.Input("B", Mantissa);
        Sig swap = b.Input("SWAP", 1, NetRole.Control, true);
        Sig far = b.Input("FAR", 1, NetRole.Control, true);
        Sig sums = b.Input("SUMS", 1, NetRole.Control, true);
        Sig times = b.Input("TIMES", 1, NetRole.Control, true);
        Sig whole = b.Input("WHOLE", 1, NetRole.Control, true);
        Sig from = b.Input("FROM", 1, NetRole.Control, true);
        Sig turn = b.Input("TURN_B", 1, NetRole.Control, true);
        Sig mantissa = a[0..Mantissa];
        Sig second = b.Gate(Gates.Mul, "turn_b", other, b.Gate(Gates.Sti, "sign_of_b", turn));
        Sig[] swaps = Enumerable.Range(0, 2).Select((int i) => b.Gate(Gates.Buf, "swap_amplifier" + i, swap)).ToArray();
        Sig larger = b.Pick("larger", swaps[0], mantissa, second);
        Sig smaller = b.Pick("smaller", swaps[1], second, mantissa);
        Sig near = b.Not("near", far);
        b.Output("Y", b.Widen(Sig.Concat(b.Const(0, Spare), b.Gate(Gates.Gate0, "smaller_if_near", near, smaller)), Word));
        Sig one = b.Const(1, 1);
        Sig nothing = b.Or("nothing", times, b.And("only_a_fraction", whole, far));
        Sig source = b.Pick("source", sums, b.Pick("a_or_nothing", nothing, b.Const(-1, 1), b.Const(0, 1)), one);
        Sig asItIs = Sig.Concat(mantissa, b.Gate(Gates.Gate0, "exponent_of_word", from, a[Mantissa..Word]));
        b.Output("X", b.Gate(Gates.Mux3, "x", source, asItIs, b.Const(0, Word), b.Widen(Sig.Concat(b.Const(0, Spare), larger), Word)));
        return b.Build();
    }

    private static ModuleDef CreateCounter()
    {
        ModuleBuilder b = new ModuleBuilder("MathCounter")
        {
            Title = "Step counter",
            Summary = "Holds how far the shifter moves a number, or counts the digits of a product or quotient.",
            Doc = "Three trits count from -13 to 13. A product begins at 0 and a quotient at -2, and both end at 13, so 14 trits or 16 digits are done by then. The end is easy to see: all three trits are +.\n\n"
                + "For a product the counter is also the number of the trit of A whose turn it is.",
        };
        b.BufferReset();
        Sig distance = b.Input("DISTANCE", 3);
        Sig load = b.Input("LOAD", 1, NetRole.Control, true);
        Sig next = b.Input("NEXT", 1, NetRole.Control, true);
        Sig times = b.Input("TIMES", 1, NetRole.Control, true);
        Sig over = b.Input("OVER", 1, NetRole.Control, true);
        Sig step = b.Wire("step_now", 3);
        Sig begin = b.Pick("begin", over, b.Gate(Gates.Gate0, "distance_or_zero", b.Not("no_product", times), distance), b.Const(-2, 3));
        Sig more = b.Add(Wiring.Incrementer(3), "add_one", ("A", step))["S"];
        b.Drive(step, b.Reg("step", b.Pick("next_value", load, more, begin), b.Or("changes", load, next), resetTo: 0));
        b.Output("STEP", b.Gate(Gates.Buf, "amplifier", step), NetRole.Control);
        Sig plus = b.Gate(Gates.IsPlus, "is_plus", step);
        b.Output("LAST", b.And("is_thirteen", plus[0], plus[1], plus[2]), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateTritPicker()
    {
        ModuleBuilder b = new ModuleBuilder("MathTritPicker")
        {
            Title = "Trit picker",
            Summary = "Picks one trit out of a mantissa: the one with the number N.",
            Doc = "Each trit of N asks one row of three-way selectors, as in every selector of this machine. Only the numbers 0 to 13 occur, so half of the tree is not there.",
        };
        Sig a = b.Input("A", Mantissa);
        Sig number = b.Input("N", 3);
        Sig zero = b.Const(0, 1);
        Sig Trit(int i)
        {
            return i is >= 0 and < Mantissa ? a[i] : zero;
        }
        Sig[] groups = Enumerable.Range(0, 5).Select((int i) => b.Gate(Gates.Mux3, "three" + i, number[0], Trit((3 * i) - 1), Trit(3 * i), Trit((3 * i) + 1))).ToArray();
        Sig lower = b.Gate(Gates.Mux3, "nine0", number[1], zero, groups[0], groups[1]);
        Sig upper = b.Gate(Gates.Mux3, "nine1", number[1], groups[2], groups[3], groups[4]);
        b.Output("Q", b.Gate(Gates.Mux2, "pick", b.Gate(Gates.IsPlus, "is_upper", number[2]), lower, upper));
        return b.Build();
    }

    private static ModuleDef CreateSum()
    {
        ModuleBuilder b = new ModuleBuilder("MathSum")
        {
            Title = "Sum",
            Summary = "The one adder of the chip, and what goes into it.",
            Doc = "The first number is X, or X moved by one trit: down for a product, up for a quotient. Moving by a trit is only wiring.\n\n"
                + "The second number is Y, or the mantissa of B times a single trit. Multiplying by a trit needs no table: + leaves the number, - turns it round, 0 clears it. "
                + "KIND says where that trit comes from. For a product, -, it is a trit of A. For a quotient, +, it is the new digit with the other sign. In the second half of a digit the same trit gives back what was too much.\n\n"
                + "ONE goes in where the carry comes in. It corrects a whole number by one.",
        };
        Sig x = b.Input("X", Word);
        Sig y = b.Input("Y", Word);
        Sig other = b.Input("B", Mantissa);
        Sig kind = b.Input("KIND", 1, NetRole.Control);
        Sig addsY = b.Input("ADDS_Y", 1, NetRole.Control, true);
        Sig back = b.Input("BACK", 1, NetRole.Control, true);
        Sig trit = b.Input("TRIT");
        Sig less = b.Input("LESS");
        Sig digit = b.Input("DIGIT");
        Sig one = b.Input("ONE");
        Sig zero = b.Const(0, 1);
        Sig[] kinds = Enumerable.Range(0, 2).Select((int i) => b.Gate(Gates.Buf, "kind_amplifier" + i, kind)).ToArray();
        Sig first = b.Gate(Gates.Mux3, "first", Sig.Concat(Sig.Repeat(kinds[0], 9), Sig.Repeat(kinds[1], 9)), Sig.Concat(x[1..Word], zero), x, Sig.Concat(zero, x[0..(Word - 1)]));
        Sig factor = b.Gate(Gates.Mux3, "factor", kind, trit, b.Gate(Gates.Gate0, "gives_back", back, digit), less);
        Sig[] factors = Enumerable.Range(0, 2).Select((int i) => b.Gate(Gates.Buf, "factor_amplifier" + i, factor)).ToArray();
        Sig product = b.Gate(Gates.Mul, "times_trit", other, Sig.Concat(Sig.Repeat(factors[0], 7), Sig.Repeat(factors[1], 7)));
        Sig raised = b.Widen(Sig.Concat(b.Const(0, Raised), product), Word);
        Sig second = b.Pick("second", b.Gate(Gates.Buf, "adds_amplifier", addsY), raised, y);
        b.Output("S", b.Add(Adders.Ripple(Word), "adder", ("A", first), ("B", second), ("CIN", one))["S"]);
        return b.Build();
    }

    private static ModuleDef CreateDigit()
    {
        ModuleBuilder b = new ModuleBuilder("MathDigit")
        {
            Title = "Digit",
            Summary = "Finds the next digit of a quotient without knowing the size of anything, only signs.",
            Doc = "A digit is +, 0 or -. First the chip tries: when the rest and the divisor have the same sign the digit could be +, otherwise -. LESS is the sign with which the divisor is added.\n\n"
                + "Then two rests are there: Y without the divisor and X with it. The one closer to 0 is the right one, and the sign of their sum says which that is. TAKES is + when the digit counts. Otherwise the digit is 0 and the divisor comes back.\n\n"
                + "When both are equally close the rest with the sign of A stays, so the last digit goes towards 0. "
                + "The same sign finder helps when a number becomes whole: it tells whether the trits that were cut off pull to the other side of 0. Then the number is one too far from 0.",
        };
        Sig x = b.Input("X", Word);
        Sig y = b.Input("Y", Word);
        Sig signA = b.Input("SIGN_A");
        Sig signB = b.Input("SIGN_B");
        Sig aside = b.Input("ASIDE");
        Sig divides = b.Input("DIVIDES", 1, NetRole.Control, true);
        Sig cuts = b.Input("CUTS", 1, NetRole.Control, true);
        Sig rest = b.Add(Words.Sign(Word), "sign_of_rest", ("A", x))["S"];
        b.Output("LESS", b.Gate(Gates.Mul, "less", rest, b.Gate(Gates.Sti, "other_sign_b", signB)));
        b.Output("DIGIT", b.Gate(Gates.Mul, "digit", aside, signB));
        Sig both = b.Add(Words.SumSign(Word), "sign_of_both", ("A", x), ("B", y))["S"];
        Sig towardsZero = b.Gate(Gates.Sti, "other_sign_a", signA);
        Sig nearer = b.Gate(Gates.Lead, "nearer", both, towardsZero);
        b.Output("TAKES", b.Not("takes", b.Gate(Gates.IsZero, "not_the_same", b.Gate(Gates.Cons, "same", nearer, aside))), NetRole.Control, true);
        Sig correction = b.Gate(Gates.Gate0, "if_cut", cuts, b.Gate(Gates.Cons, "pulls_back", both, towardsZero));
        b.Output("NEXT_ASIDE", b.Pick("next_aside", divides, correction, rest));
        return b.Build();
    }

    private static ModuleDef CreateLeaderGroup()
    {
        return Logic.Synthesize(
            "MathLeaderGroup",
            [new LogicPort("A", 3)],
            [new LogicPort("EMPTY", 1, true), new LogicPort("PLACE")],
            (int[] v) => [v[0] == 0 ? 1 : -1, Core.T3.GetTrit(v[0], 2) != 0 ? 1 : Core.T3.GetTrit(v[0], 1) != 0 ? 0 : -1],
            "First of three",
            "Says whether three trits are all 0, and which of them is the first that is not.",
            "PLACE is - for the lowest, 0 for the middle and + for the highest trit. It is already the last trit of the number of that place, because the places are counted in balanced ternary too.");
    }

    private static ModuleDef CreateLeaderPlace()
    {
        // The highest group that is not empty decides. Group 5 is the highest one.
        static int Group(int[] v)
        {
            for (int group = 5; group > 0; group--)
            {
                if (v[group - 1] < 0)
                {
                    return group;
                }
            }
            return 0;
        }
        return Logic.Synthesize(
            "MathLeaderPlace",
            [new LogicPort("EMPTY1", 1, true), new LogicPort("EMPTY2", 1, true), new LogicPort("EMPTY3", 1, true), new LogicPort("EMPTY4", 1, true), new LogicPort("EMPTY5", 1, true)],
            [new LogicPort("GROUP", 2), new LogicPort("BELOW", 3)],
            (int[] v) => [Group(v) - 4, Group(v) - 5],
            "First group",
            "Finds the highest of six groups that is not empty.",
            "GROUP counts from the fourth group, in which the first trit of a mantissa belongs. BELOW is one less, and it goes to the exponent.");
    }

    private static ModuleDef CreateLeader()
    {
        ModuleBuilder b = new ModuleBuilder("MathLeader")
        {
            Title = "Leader",
            Summary = "Finds the first trit that is not 0 and says how far it is from its place.",
            Doc = "The first trit of a mantissa must not be 0, otherwise trits would be wasted. This part looks for it in groups of three. Each group says whether it is empty and where its first trit is, and the highest group that is not empty wins.\n\n"
                + "RIGHT is the number of places that the shifter has to move the result to the right, from -13 to 4. CHANGE goes to the exponent. It is three less, because the numbers were moved up by three trits at the beginning.",
        };
        Sig a = b.Input("A", Word);
        ModuleInstance[] groups = Enumerable.Range(0, 6).Select((int i) => b.Add(LeaderGroupModule.Value, "group" + i, ("A", a.Slice(3 * i, 3)))).ToArray();
        ModuleInstance place = b.Add(LeaderPlaceModule.Value, "place", Enumerable.Range(1, 5).Select((int i) => ("EMPTY" + i, groups[i]["EMPTY"])).ToArray());
        Sig group = place["GROUP"];
        Sig Three(string name, int first)
        {
            return b.Gate(Gates.Mux3, name, group[0], groups[first]["PLACE"], groups[first + 1]["PLACE"], groups[first + 2]["PLACE"]);
        }
        Sig last = b.Pick("last_trit", b.Gate(Gates.Nti, "is_low", group[1]), Three("of_upper", 3), Three("of_lower", 0));
        Sig strong = b.Gate(Gates.Buf, "amplifier", last);
        b.Output("RIGHT", Sig.Concat(strong, group));
        b.Output("CHANGE", Sig.Concat(strong, place["BELOW"]));
        return b.Build();
    }

    private static ModuleDef CreateVerdict()
    {
        return Logic.Synthesize(
            "MathVerdict",
            [new LogicPort("FIRST"), new LogicPort("SIGN_A"), new LogicPort("OVERFLOW"), new LogicPort("BIG"), new LogicPort("NOTHING", 1, true), new LogicPort("WHOLE", 1, true), new LogicPort("COMPARES", 1, true)],
            [new LogicPort("SIGN"), new LogicPort("RANGE"), new LogicPort("KIND"), new LogicPort("LOWEST"), new LogicPort("UPPER")],
            (int[] v) =>
            {
                // BIG is never -, and no order is two at once.
                if (v[3] < 0 || (v[4] > 0 && (v[5] > 0 || v[6] > 0 || v[3] > 0)) || (v[5] > 0 && v[6] > 0) || (v[3] > 0 && v[5] < 0))
                {
                    return null;
                }
                bool isEnd = v[4] > 0 || v[3] > 0;
                int sign = isEnd ? v[1] : v[0];
                int range = sign == 0 ? 0 : isEnd ? v[3] : v[5] > 0 || v[6] > 0 ? 0 : v[2];
                sign = range < 0 ? 0 : sign;
                bool isNothing = sign == 0 || v[6] > 0;
                return [sign, range, isNothing ? -1 : range > 0 || isEnd ? 1 : 0, isNothing ? sign : null, isNothing ? null : v[5] > 0 ? sign : 1];
            },
            "Verdict",
            "Decides what the result looks like: a number, 0, or the largest number there is.",
            "KIND is 0 for an ordinary result, - for 0 and for a comparison, + for a number that is too large. Then all trits of the mantissa get the sign of the result and those of the exponent are +, or the sign for a whole number.\n\n"
                + "OVERFLOW is the fifth trit of the exponent. A word has room for four, so + means too large and - too small. No other trit has to be looked at.");
    }

    private static ModuleDef CreatePacker()
    {
        ModuleBuilder b = new ModuleBuilder("MathPacker")
        {
            Title = "Packer",
            Summary = "Puts mantissa and exponent together into one word and keeps what STATUS says about it.",
            Doc = "The lower 14 trits are the mantissa and the upper 4 the exponent. A whole number comes from X as it is.\n\n"
                + "RANGE is + when the result was too large, and the largest number stands in its place. It is - when the result was too small and has become 0. BY_NOTHING is + after a division by 0, which gives the largest number too, with the sign of A. "
                + "These three stay until the next order ends. In the first cycle RANGE already takes the news that a number is too large for a whole one.",
        };
        b.BufferReset();
        Sig shifted = b.Input("SHIFTED", Mantissa);
        Sig x = b.Input("X", Word);
        Sig exponent = b.Input("EXPONENT", ExponentTrits);
        Sig signA = b.Input("SIGN_A");
        Sig signB = b.Input("SIGN_B");
        Sig big = b.Input("BIG", 1, NetRole.Control, true);
        Sig load = b.Input("LOAD", 1, NetRole.Control, true);
        Sig pack = b.Input("PACK", 1, NetRole.Control, true);
        Sig whole = b.Input("WHOLE", 1, NetRole.Control, true);
        Sig compares = b.Input("COMPARES", 1, NetRole.Control, true);
        Sig over = b.Input("OVER", 1, NetRole.Control, true);
        Sig range = b.Wire("range_now", 1);
        Sig nothing = b.And("divided_by_nothing", over, b.Gate(Gates.IsZero, "b_is_zero", signB));
        ModuleInstance verdict = b.Add(VerdictModule.Value, "verdict",
            ("FIRST", shifted[Mantissa - 1]), ("SIGN_A", signA), ("OVERFLOW", exponent[4]), ("BIG", range), ("NOTHING", nothing), ("WHOLE", whole), ("COMPARES", compares));
        Sig one = b.Const(1, 1);
        b.Drive(range, b.Reg("range", b.Pick("next_range", load, verdict["RANGE"], b.Gate(Gates.Gate0, "too_big", big, one)), b.Or("range_changes", load, pack), resetTo: 0));
        b.Output("SIGN", b.Reg("sign", verdict["SIGN"], pack, resetTo: 0));
        b.Output("RANGE", range);
        b.Output("BY_NOTHING", b.Reg("by_nothing", b.Gate(Gates.Gate0, "was_nothing", nothing, one), pack, resetTo: 0));
        Sig value = b.Pick("number", b.Gate(Gates.Buf, "whole_amplifier", whole), Sig.Concat(shifted, exponent[0..4]), x);
        Sig kinds = b.Amplify("kind_amplifiers", verdict["KIND"], 2);
        Sig fill = b.Gate(Gates.Buf, "sign_amplifier", verdict["SIGN"]);
        b.Output("RESULT", b.Gate(Gates.Mux3, "result", Sig.Concat(Sig.Repeat(kinds[0], 9), Sig.Repeat(kinds[1], 9)),
            b.Widen(verdict["LOWEST"], Word), value, Sig.Concat(Sig.Repeat(fill, Mantissa), Sig.Repeat(verdict["UPPER"], 4))));
        return b.Build();
    }
}
