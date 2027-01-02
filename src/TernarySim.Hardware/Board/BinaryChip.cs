using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>U27: calculates with 32 bits, one small step in every clock cycle. BinaryDevice does the same steps in C#. In here a bit is - for 0 and + for 1.</summary>
internal static class BinaryChip
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    private const int Word = 18;
    private const int Bits = BinaryDevice.Bits;
    private const int Half = Bits / 2;
    private const int CountBits = 6;

    // A wire for all 32 places is slow, so an amplifier serves only so many.
    private const int Share = 8;

    private static readonly Lazy<ModuleDef> JobModule = new(CreateJob);
    private static readonly Lazy<ModuleDef> AccessModule = new(CreateAccess);
    private static readonly Lazy<ModuleDef> MovesModule = new(CreateMoves);
    private static readonly Lazy<ModuleDef> ResultsModule = new(CreateResults);
    private static readonly Lazy<ModuleDef> StepsModule = new(CreateSteps);
    private static readonly Lazy<ModuleDef> NextModule = new(CreateNext);
    private static readonly Lazy<ModuleDef> CounterModule = new(CreateCounter);
    private static readonly Lazy<ModuleDef> PlanModule = new(CreatePlan);
    private static readonly Lazy<ModuleDef> PhasesModule = new(CreatePhases);
    private static readonly Lazy<ModuleDef> CommandsModule = new(CreateCommands);
    private static readonly Lazy<ModuleDef> SequencerModule = new(CreateSequencer);
    private static readonly Lazy<ModuleDef> NumberModule = new(CreateNumber);
    private static readonly Lazy<ModuleDef> AdderModule = new(CreateAdder);
    private static readonly Lazy<ModuleDef> SumModule = new(CreateSum);
    private static readonly Lazy<ModuleDef> ChecksumModule = new(CreateChecksum);
    private static readonly Lazy<ModuleDef> CalculationModule = new(CreateCalculation);
    private static readonly Lazy<ModuleDef> MainModule = new(CreateMain);
    private static readonly Lazy<ModuleDef> SecondModule = new(CreateSecond);
    private static readonly Lazy<ModuleDef> UpperModule = new(CreateUpper);
    private static readonly Lazy<ModuleDef> FlagsModule = new(CreateFlags);
    private static readonly Lazy<ModuleDef> StatusModule = new(CreateStatus);
    private static readonly Lazy<ModuleDef> AnswerModule = new(CreateAnswer);

    /// <summary>What the tables say about a job. FILL, FIRST_FROM, SECOND_FROM, LOGIC and RESULT have three levels, all others two.</summary>
    private static readonly string[] Moves = ["UP", "DOWN", "TRIPLES", "MAKES_NUMBER", "TIMES", "OVER", "LANES", "MOVES_BIT", "FILL"];

    private static readonly string[] Results = ["TURNS", "ENDS_IN_A", "ENDS_IN_B", "SWAPS", "HALVES", "FROM_UPPER", "ADDS", "FIRST_FROM", "SECOND_FROM", "LOGIC", "RESULT"];

    private static readonly string[] Three = ["FIRST_FROM", "SECOND_FROM", "LOGIC", "RESULT", "FILL"];

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("BinaryChip")
        {
            PinDocs = PinTexts.Of("BinaryChip"),
            Title = "Binary coprocessor",
            Summary = "Calculates as binary computers do, with 32 bits, and translates between ternary and binary numbers.",
            Doc = "U27 is the one chip of this board that thinks in binary. Its registers A, B and UPPER have 32 flip-flops each, and each of these holds only - for 0 or + for 1. "
                + "So the third level is wasted in them, but the gates become simple: multiplying two such trits is already an exclusive or.\n\n"
                + "A program writes two numbers and then an order: and, or, exclusive or, not, add, subtract, multiply, divide, four kinds of shifts, and the way to a ternary number and back. "
                + "A product and a quotient take 32 steps, one for each bit, as on paper. The processor's own multiplier does the same with 18 trits in 18 steps: fewer digits, each of which says more.\n\n"
                + "The port BYTES takes two bytes at once and puts them into a checksum, CRC-32, which is the one in ZIP and PNG files. In a program that takes some forty cycles for each byte, here two bytes take twelve.\n\n"
                + "Nothing in here knows the time or asks for attention. A program looks at STATUS until it is not above 0 any more.",
        };
        b.ShareClock(oneInput: true);
        b.BufferReset();
        Sig register = b.Gate(Gates.Buf, "register_amplifier", b.Input("REG", 2, NetRole.Address));
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig direction = b.Input("RW", 1, NetRole.Control);
        Sig bus = b.InOut("D", Word);
        Sig written = b.Gate(Gates.Buf, "data_amplifier", bus);

        Sig a = b.Wire("a_now", Bits, NetRole.Data, true);
        Sig second = b.Wire("b_now", Bits, NetRole.Data, true);
        Sig upper = b.Wire("upper_now", Bits, NetRole.Data, true);
        Sig locked = b.Wire("locked", 1, NetRole.Control, true);
        ModuleInstance access = b.Add(AccessModule.Value, "access", ("REG", register), ("SELECT", select), ("RW", direction), ("READY", ready), ("LOCKED", locked), ("ORDER", written[0..3]));
        ModuleInstance steps = b.Add(SequencerModule.Value, "sequencer", ("JOB", access["JOB"]), ("START", access["START"]), ("PLACES", second[0..(CountBits - 1)]));
        b.Drive(locked, steps["LOCKED"]);

        ModuleInstance number = b.Add(NumberModule.Value, "number",
            ("D", written), ("KIND", access["KIND"]), ("LOAD", access["LOADS"]), ("CLEAR", steps["CLEAR_NUMBER"]), ("SHIFT", steps["TRIPLE"]), ("DOUBLE", steps["DOUBLE"]),
            ("BIT", a[Bits - 1]), ("SIGNED", steps["SIGNED"]));
        ModuleInstance sum = b.Add(SumModule.Value, "sum",
            ("A", a), ("B", second), ("UPPER", upper), ("LOW_TRIT", number["LOW_TRIT"]), ("HIGH_TRIT", number["HIGH_TRIT"]),
            ("FIRST_FROM", steps["FIRST_FROM"]), ("SECOND_FROM", steps["SECOND_FROM"]), ("TIMES", steps["TIMES"]), ("LANES", steps["LANES"]), ("TRIPLES", steps["TRIPLES"]), ("TURNS", steps["TURNS"]));
        ModuleInstance main = b.Add(MainModule.Value, "main",
            ("D", written[0..Half]), ("B", second), ("UPPER", upper), ("SUM", sum["S"]), ("FITS", sum["FITS"]),
            ("WRITE_LOW", access["WRITE_LOW"]), ("WRITE_UPPER", access["WRITE_UPPER"]), ("KEEP", steps["KEEP_A"]), ("LOGIC", steps["LOGIC"]), ("RESULT", steps["RESULT"]), ("FILL", steps["FILL"]),
            ("DOWN", steps["DOWN"]), ("HALVES", steps["HALVES"]), ("FROM_UPPER", steps["FROM_UPPER"]), ("CALCULATES", steps["CALCULATES"]), ("JOINS", steps["JOINS"]), ("CHECKS", steps["CHECKS"]));
        b.Drive(a, main["A"]);
        b.Drive(second, b.Add(SecondModule.Value, "second", ("A", a), ("UPPER", upper), ("KEEP", steps["KEEP_B"]), ("FROM_UPPER", steps["FROM_UPPER"]), ("HALVES", steps["HALVES"]))["B"]);
        b.Drive(upper, b.Add(UpperModule.Value, "upper",
            ("A", a), ("SUM", sum["S"]), ("CARRY", sum["CARRY"]), ("FITS", sum["FITS"]), ("KEEP", steps["KEEP_UPPER"]), ("BEGIN", steps["BEGIN"]), ("SWAPS", steps["SWAPS"]),
            ("TIMES", steps["TIMES"]), ("OVER", steps["OVER"]), ("LANES", steps["LANES"]), ("HALVES", steps["HALVES"]), ("TRIPLES", steps["TRIPLES"]))["UPPER"]);

        ModuleInstance answer = b.Add(AnswerModule.Value, "answer",
            ("REG", register), ("A", a), ("NUMBER", number["N"]), ("LEAVES", main["LEAVES"]), ("CARRY", sum["CARRY"]), ("WRONG_SIGN", sum["WRONG_SIGN"]), ("TOO_LARGE", number["TOO_LARGE"]),
            ("TURNS", steps["TURNS"]), ("BEGIN", steps["BEGIN"]), ("KEEP_BIT", steps["KEEP_BIT"]), ("KEEP_SUM", steps["KEEP_SUM"]), ("DOUBLE", steps["DOUBLE"]),
            ("BUSY", steps["BUSY"]), ("DONE", steps["DONE"]), ("WRITTEN", b.Or("written_directly", access["WRITE_LOW"], access["WRITE_UPPER"])));
        b.DriveBus("drive_data", bus, access["READS"], answer["Q"]);
        return b.Build();
    }

    /// <summary>A control wire for all places of a register, from several amplifiers.</summary>
    private static Sig Spread(ModuleBuilder b, string name, Sig signal, int width = Bits)
    {
        Sig copies = b.Amplify(name, signal, width / Share);
        return Sig.Concat(Enumerable.Range(0, width / Share).Select((int i) => Sig.Repeat(copies[i], Share)));
    }

    /// <summary>A number as bits, - and +.</summary>
    private static Sig Fixed(ModuleBuilder b, uint value)
    {
        Sig no = b.Const(-1, 1);
        Sig yes = b.Const(1, 1);
        return Sig.Concat(Enumerable.Range(0, Bits).Select((int i) => ((value >> i) & 1) > 0 ? yes : no));
    }

    private static int Yes(bool value)
    {
        return value ? 1 : -1;
    }

    private static ModuleDef CreateJob()
    {
        return Logic.Synthesize(
            "BinaryJob",
            [new LogicPort("REG", 2), new LogicPort("ORDER", 3)],
            [new LogicPort("JOB", 3), new LogicPort("STARTS", 1, true), new LogicPort("LOADS", 1, true), new LogicPort("KIND")],
            (int[] v) =>
            {
                (int job, int kind) = v[0] switch
                {
                    BinaryDevice.OrderPort => (v[1] >= BinaryDevice.ToHalf ? v[1] : 0, 0),
                    BinaryDevice.NumberPort => (BinaryDevice.FromNumber, 0),
                    BinaryDevice.SecondPort => (BinaryDevice.SecondFromNumber, 0),
                    BinaryDevice.HalfPort => (BinaryDevice.FromHalf, 1),
                    BinaryDevice.SecondHalfPort => (BinaryDevice.SecondFromHalf, 1),
                    BinaryDevice.BytesPort => (BinaryDevice.FromBytes, -1),
                    _ => (0, 0),
                };
                bool loads = job != 0 && v[0] != BinaryDevice.OrderPort;
                return [job == 0 ? null : job, Yes(job != 0), Yes(loads), loads ? kind : null];
            },
            "Job",
            "Turns a write to a port into the job that it starts.",
            "Writing to ORDER starts what the three lowest trits say. Writing to one of the ports for numbers starts the way of that number into binary. "
                + "These jobs have numbers like the orders, from -4 to -8, but as orders they are ignored. KIND says what the number is: 0 a whole word, + a number from 0 to 65535, - two bytes.");
    }

    private static ModuleDef CreateAccess()
    {
        ModuleBuilder b = new ModuleBuilder("BinaryAccess")
        {
            Title = "Access to the binary coprocessor",
            Summary = "Tells reads from writes, and a write that starts something from one that only stores bits.",
            Doc = "While the chip works LOCKED is + and every write is ignored. Only in the last cycle a new one may already come in.\n\n"
                + "WRITE_LOW and WRITE_UPPER put 16 trits straight into one half of A. Each trit is one bit then, and nothing has to be worked out.",
        };
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        Sig direction = b.Gate(Gates.Buf, "direction_amplifier", b.Input("RW", 1, NetRole.Control));
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig locked = b.Input("LOCKED", 1, NetRole.Control, true);
        ModuleInstance job = b.Add(JobModule.Value, "job", ("REG", register), ("ORDER", b.Input("ORDER", 3)));
        b.Output("READS", b.And("reads", select, b.Gate(Gates.IsPlus, "is_read", direction)), NetRole.Control, true);
        Sig writes = b.And("writes", b.And("write_ends", select, b.Gate(Gates.Nti, "is_write", direction), ready), b.Not("at_rest", locked));
        b.Output("JOB", job["JOB"], NetRole.Control);
        b.Output("KIND", job["KIND"], NetRole.Control);
        b.Output("START", b.And("start", writes, job["STARTS"]), NetRole.Control, true);
        b.Output("LOADS", b.And("loads", writes, job["LOADS"]), NetRole.Control, true);
        Sig highMinus = b.Gate(Gates.Nti, "high_minus", register[1]);
        b.Output("WRITE_LOW", b.And("write_low", writes, highMinus, b.Gate(Gates.IsPlus, "low_plus", register[0])), NetRole.Control, true);
        b.Output("WRITE_UPPER", b.And("write_upper", writes, highMinus, b.Gate(Gates.IsZero, "low_zero", register[0])), NetRole.Control, true);
        return b.Build();
    }

    // 2027-01-01: the two tables were one, of 49 gates.
    private static ModuleDef CreateMoves()
    {
        return Logic.Synthesize(
            "BinaryMoves",
            [new LogicPort("JOB", 3)],
            [.. Moves.Select((string name) => new LogicPort(name, 1, !Three.Contains(name)))],
            (int[] v) =>
            {
                int job = v[0];
                bool triples = job is <= BinaryDevice.FromNumber and >= BinaryDevice.FromBytes;
                bool makesNumber = job is BinaryDevice.ToNumber or BinaryDevice.ToHalf;
                bool up = makesNumber || job is BinaryDevice.Divide or BinaryDevice.ShiftLeft or BinaryDevice.Rotate;
                bool down = job is BinaryDevice.Multiply or BinaryDevice.ShiftRight or BinaryDevice.ShiftSigned;
                return
                [
                    Yes(up), Yes(down), Yes(triples), Yes(makesNumber), Yes(job == BinaryDevice.Multiply), Yes(job == BinaryDevice.Divide), Yes(job == BinaryDevice.FromBytes),
                    Yes(job is BinaryDevice.ShiftLeft or BinaryDevice.ShiftRight or BinaryDevice.ShiftSigned or BinaryDevice.Rotate),
                    job is BinaryDevice.ShiftLeft or BinaryDevice.ShiftRight ? -1 : job is BinaryDevice.Divide or BinaryDevice.Multiply ? 1 : up || down ? 0 : null,
                ];
            },
            "What moves",
            "Turns the number of a job into the questions about its steps.",
            "UP and DOWN move A by one bit in each step. TRIPLES is the way into binary, MAKES_NUMBER the way back. "
                + "FILL is the bit that comes in where A makes room: - a 0, 0 the highest bit of A, + the new digit of a product or quotient.");
    }

    private static ModuleDef CreateResults()
    {
        return Logic.Synthesize(
            "BinaryResults",
            [new LogicPort("JOB", 3)],
            [.. Results.Select((string name) => new LogicPort(name, 1, !Three.Contains(name)))],
            (int[] v) =>
            {
                int job = v[0];
                bool triples = job is <= BinaryDevice.FromNumber and >= BinaryDevice.FromBytes;
                bool isLogic = job is BinaryDevice.And or BinaryDevice.Or or BinaryDevice.Xor;
                bool turns = job is BinaryDevice.Subtract or BinaryDevice.Divide;
                bool adds = job is BinaryDevice.Add or BinaryDevice.Subtract;
                bool fromUpper = job is BinaryDevice.Exchange or BinaryDevice.FromNumber or BinaryDevice.SecondFromNumber;
                bool halves = job is BinaryDevice.FromHalf or BinaryDevice.SecondFromHalf;
                bool endsInB = job is BinaryDevice.Copy or BinaryDevice.SecondFromNumber or BinaryDevice.SecondFromHalf;
                return
                [
                    Yes(turns), Yes(isLogic || adds || job is BinaryDevice.Not or BinaryDevice.Exchange or BinaryDevice.FromNumber or BinaryDevice.FromHalf), Yes(endsInB),
                    Yes(job == BinaryDevice.Exchange), Yes(halves), Yes(fromUpper), Yes(adds),
                    adds ? -1 : job == BinaryDevice.Multiply || triples ? 0 : job == BinaryDevice.Divide ? 1 : null,
                    turns ? 1 : job is BinaryDevice.Add or BinaryDevice.Multiply ? -1 : triples ? 0 : null,
                    isLogic ? job - BinaryDevice.Or : null,
                    isLogic ? -1 : adds ? 0 : job == BinaryDevice.Not ? 1 : null,
                ];
            },
            "What comes out",
            "Turns the number of a job into the questions about the calculation and its result.",
            "FIRST_FROM and SECOND_FROM choose what the adder gets, RESULT and LOGIC what becomes of it. ENDS_IN_A and ENDS_IN_B say which register keeps the result.");
    }

    private static ModuleDef CreateSteps()
    {
        return Logic.Synthesize(
            "BinarySteps",
            [new LogicPort("JOB", 3)],
            [new LogicPort("STEPS", CountBits, true)],
            (int[] v) =>
            {
                int steps = v[0] switch
                {
                    BinaryDevice.Multiply or BinaryDevice.Divide or BinaryDevice.ToNumber => 32,
                    BinaryDevice.ToHalf => 16,
                    BinaryDevice.FromNumber or BinaryDevice.SecondFromNumber => 18,
                    BinaryDevice.FromHalf or BinaryDevice.SecondFromHalf => 11,
                    BinaryDevice.FromBytes => 6,
                    _ => 0,
                };
                int trits = 0;
                for (int i = CountBits - 1; i >= 0; i--)
                {
                    trits = (3 * trits) + Yes(((steps >> i) & 1) > 0);
                }
                return [trits];
            },
            "Number of steps",
            "Says how many steps a job takes, as a binary number.",
            "One for each bit of a product, a quotient or a number on its way out: 32, or 16 for one half. One for each trit on the way in: 18 for a whole word, 11 for a number up to 65535 and 6 for a byte. "
                + "A shift takes as many steps as B says, which another part looks after.");
    }

    private static ModuleDef CreateNext()
    {
        return Logic.Synthesize(
            "BinaryNext",
            [new LogicPort("PHASE", 2), new LogicPort("NONE", 1, true), new LogicPort("LAST", 1, true), new LogicPort("LANES", 1, true)],
            [new LogicPort("NEXT", 2)],
            (int[] v) =>
            {
                BinaryPhase next = (BinaryPhase)v[0] switch
                {
                    BinaryPhase.Begin => v[1] > 0 ? BinaryPhase.End : BinaryPhase.Step,
                    BinaryPhase.Step => v[2] < 0 ? BinaryPhase.Step : v[3] > 0 ? BinaryPhase.Join : BinaryPhase.End,
                    BinaryPhase.Join => BinaryPhase.Sum,
                    BinaryPhase.Sum => v[2] < 0 ? BinaryPhase.Sum : BinaryPhase.Idle,
                    _ => BinaryPhase.Idle,
                };
                return [(int)next];
            },
            "Next phase",
            "Says what the chip does in the next clock cycle.",
            "Begin, as many steps as the counter says, and the end. A job without steps goes straight from the beginning to the end. Two bytes are first added to the checksum without carry, and then four cycles work them in.");
    }

    private static ModuleDef CreateCounter()
    {
        ModuleBuilder b = new ModuleBuilder("BinaryCounter")
        {
            Title = "Step counter",
            Summary = "Counts down the steps that are left, in binary.",
            Doc = "Taking 1 away in binary turns round every bit from the lowest up to the first 1. So a bit changes when all bits below it are 0.\n\n"
                + "NONE says at the beginning that there is nothing to count, for example a shift by 0 places. FIRST is + only while 32 steps are left, which is the first step of the way to a signed number.",
        };
        b.BufferReset();
        Sig steps = b.Input("STEPS", CountBits, NetRole.Control, true);
        Sig load = b.Input("LOAD", 1, NetRole.Control, true);
        Sig four = b.Input("FOUR", 1, NetRole.Control, true);
        Sig count = b.Input("COUNT", 1, NetRole.Control, true);
        Sig now = b.Wire("count_now", CountBits, NetRole.Control, true);
        Sig zero = b.Gate(Gates.Inv, "is_zero", now);
        Sig below = zero[0];
        List<Sig> less = [zero[0]];
        for (int i = 1; i < CountBits; i++)
        {
            less.Add(b.Gate(Gates.Xor2, "less" + i, now[i], below));
            if (i < CountBits - 1)
            {
                below = b.Gate(Gates.And2, "below" + (i + 1), below, zero[i]);
            }
        }
        Sig no = b.Const(-1, 1);
        Sig fixedFour = Sig.Concat(no, no, b.Const(1, 1), no, no, no);
        Sig next = b.Pick("next_or_four", four, Sig.Concat(less), fixedFour);
        b.Drive(now, b.Reg("count", b.Pick("next_count", load, next, steps), b.Or("changes", load, four, count), resetTo: -1));
        b.Output("NONE", b.Not("none", b.Or("any", [.. Enumerable.Range(0, CountBits).Select((int i) => steps[i])])), NetRole.Control, true);
        b.Output("LAST", b.And("is_one", [now[0], .. Enumerable.Range(1, CountBits - 1).Select((int i) => zero[i])]), NetRole.Control, true);
        b.Output("FIRST", now[CountBits - 1], NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreatePlan()
    {
        ModuleBuilder b = new ModuleBuilder("BinaryPlan")
        {
            Title = "What the job needs",
            Summary = "The answers of two tables, each with an amplifier, because many parts of the chip listen.",
            Doc = "One table knows what moves during the job, the other what comes out. The answers stay the same from the beginning of a job to its end, so they have a whole clock cycle to get everywhere.",
        };
        Sig job = b.Input("JOB", 3, NetRole.Control);
        ModuleInstance moves = b.Add(MovesModule.Value, "moves", ("JOB", job));
        ModuleInstance results = b.Add(ResultsModule.Value, "results", ("JOB", job));
        foreach (string name in Moves.Concat(Results))
        {
            b.Output(name, b.Gate(Gates.Buf, name.ToLowerInvariant() + "_amplifier", (Moves.Contains(name) ? moves : results)[name]), NetRole.Control, !Three.Contains(name));
        }
        return b.Build();
    }

    private static ModuleDef CreatePhases()
    {
        ModuleBuilder b = new ModuleBuilder("BinaryPhases")
        {
            Title = "Which phase is it?",
            Summary = "One wire for each phase, and exactly one of them is +.",
            Doc = "Each of the two trits of PHASE is compared with -, 0 and +. Two of these answers together tell a phase. Three phases have many listeners, and amplifiers.",
        };
        Sig phase = b.Input("PHASE", 2, NetRole.Control);
        Sig[] low = [b.Gate(Gates.Nti, "low_minus", phase[0]), b.Gate(Gates.IsZero, "low_zero", phase[0]), b.Gate(Gates.IsPlus, "low_plus", phase[0])];
        Sig[] high = [b.Gate(Gates.Nti, "high_minus", phase[1]), b.Gate(Gates.IsZero, "high_zero", phase[1]), b.Gate(Gates.IsPlus, "high_plus", phase[1])];
        foreach (BinaryPhase which in Enum.GetValues<BinaryPhase>())
        {
            int first = T3.GetTrit((int)which, 0);
            string name = which.ToString().ToLowerInvariant();
            Sig found = b.And("is_" + name, low[first + 1], high[(((int)which - first) / 3) + 1]);
            bool many = which is BinaryPhase.Begin or BinaryPhase.Step or BinaryPhase.End;
            b.Output(name.ToUpperInvariant(), many ? b.Gate(Gates.Buf, name + "_amplifier", found) : found, NetRole.Control, true);
        }
        return b.Build();
    }

    private static ModuleDef CreateCommands()
    {
        ModuleBuilder b = new ModuleBuilder("BinaryCommands")
        {
            Title = "Commands",
            Summary = "Puts the phase and the plan of the job together: what should each part do in this clock cycle?",
            Doc = "Nearly every command is a phase and an answer: in the phase step, if the job moves a bit, keep that bit. The outputs called KEEP let a register take its input.",
        };
        Sig Plan(string name)
        {
            return b.Input(name, 1, NetRole.Control, true);
        }
        Sig begin = Plan("BEGIN");
        Sig step = Plan("STEP");
        Sig end = Plan("END");
        Sig join = Plan("JOIN");
        Sig check = Plan("SUM");
        Sig up = Plan("UP");
        Sig down = Plan("DOWN");
        Sig triples = Plan("TRIPLES");
        Sig makesNumber = Plan("MAKES_NUMBER");
        Sig moves = b.Or("moves_a", up, down);
        Sig stepsInUpper = b.Or("steps_in_upper", Plan("TIMES"), Plan("OVER"), triples);
        b.Output("KEEP_A", b.Or("keep_a", b.And("step_of_a", step, moves), b.And("end_in_a", end, Plan("ENDS_IN_A")), join, check), NetRole.Control, true);
        b.Output("KEEP_B", b.And("keep_b", end, Plan("ENDS_IN_B")), NetRole.Control, true);
        b.Output("KEEP_UPPER", b.Or("keep_upper", b.And("used", b.Or("begin_or_step", begin, step), stepsInUpper), b.And("end_of_exchange", end, Plan("SWAPS"))), NetRole.Control, true);
        b.Output("CALCULATES", b.And("calculates", end, b.Not("no_copy", b.Or("copies", Plan("FROM_UPPER"), Plan("HALVES")))), NetRole.Control, true);
        b.Output("CHECKS", b.Or("checks", join, check), NetRole.Control, true);
        b.Output("TRIPLE", b.And("triple", step, triples), NetRole.Control, true);
        b.Output("DOUBLE", b.And("double", step, makesNumber), NetRole.Control, true);
        b.Output("CLEAR_NUMBER", b.And("clear_number", begin, makesNumber), NetRole.Control, true);
        b.Output("KEEP_BIT", b.And("keep_bit", step, Plan("MOVES_BIT")), NetRole.Control, true);
        b.Output("KEEP_SUM", b.And("keep_sum", end, Plan("ADDS")), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateSequencer()
    {
        ModuleBuilder b = new ModuleBuilder("BinarySequencer")
        {
            Title = "Sequencer",
            Summary = "Remembers the job and the phase, and tells every part of the chip what to do in this clock cycle.",
            Doc = "PHASE has two trits and six values that are used: idle, begin, step, end, join and sum. The outputs called KEEP let a register take its input.",
        };
        b.BufferReset();
        Sig start = b.Input("START", 1, NetRole.Control, true);
        Sig job = b.Reg("job", b.Input("JOB", 3, NetRole.Control), start, resetTo: 0);
        Sig places = b.Input("PLACES", CountBits - 1, NetRole.Data, true);
        // 2027-01-01: the amplifiers, the phases and the commands were all on this level, 72 parts. Now each of the three is a block.
        ModuleInstance meaning = b.Add(PlanModule.Value, "meaning", ("JOB", job));

        Sig phase = b.Wire("phase_now", 2, NetRole.Control);
        ModuleInstance phases = b.Add(PhasesModule.Value, "which", ("PHASE", phase));
        Sig idle = phases["IDLE"];
        Sig begin = phases["BEGIN"];
        Sig step = phases["STEP"];
        Sig end = phases["END"];
        Sig join = phases["JOIN"];
        Sig check = phases["SUM"];

        Sig no = b.Const(-1, 1);
        Sig steps = b.Pick("steps", meaning["MOVES_BIT"], b.Add(StepsModule.Value, "fixed_steps", ("JOB", job))["STEPS"], Sig.Concat(places, no));
        ModuleInstance counter = b.Add(CounterModule.Value, "counter", ("STEPS", steps), ("LOAD", begin), ("FOUR", join), ("COUNT", b.Or("counts", step, check)));
        Sig next = b.Add(NextModule.Value, "next", ("PHASE", phase), ("NONE", counter["NONE"]), ("LAST", counter["LAST"]), ("LANES", meaning["LANES"]))["NEXT"];
        b.Drive(phase, b.Reg("phase", b.Pick("next_phase", start, next, b.Const((int)BinaryPhase.Begin, 2)), resetTo: 0));

        Sig lastCheck = b.And("last_check", check, counter["LAST"]);
        Sig done = b.Or("done", end, lastCheck);
        b.Output("BUSY", b.Not("is_busy", idle), NetRole.Control, true);
        b.Output("DONE", done, NetRole.Control, true);
        b.Output("LOCKED", b.Not("is_locked", b.Or("may_begin", idle, done)), NetRole.Control, true);
        b.Output("BEGIN", begin, NetRole.Control, true);
        foreach (string name in new[] { "DOWN", "TRIPLES", "TIMES", "OVER", "LANES", "TURNS", "SWAPS", "HALVES", "FROM_UPPER" })
        {
            b.Output(name, meaning[name], NetRole.Control, true);
        }
        foreach (string name in Three)
        {
            b.Output(name, meaning[name], NetRole.Control);
        }
        string[] inPhases = ["BEGIN", "STEP", "END", "JOIN", "SUM"];
        string[] inPlan = ["UP", "DOWN", "TRIPLES", "MAKES_NUMBER", "TIMES", "OVER", "ENDS_IN_A", "ENDS_IN_B", "SWAPS", "FROM_UPPER", "HALVES", "MOVES_BIT", "ADDS"];
        ModuleInstance commands = b.Add(CommandsModule.Value, "commands", [.. inPhases.Select((string name) => (name, phases[name])), .. inPlan.Select((string name) => (name, meaning[name]))]);
        foreach (string name in (string[])["KEEP_A", "KEEP_B", "KEEP_UPPER", "CALCULATES", "CHECKS", "TRIPLE", "DOUBLE", "CLEAR_NUMBER", "KEEP_BIT", "KEEP_SUM"])
        {
            b.Output(name, commands[name], NetRole.Control, true);
        }
        b.Output("JOINS", join, NetRole.Control, true);
        b.Output("SIGNED", counter["FIRST"], NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateNumber()
    {
        ModuleBuilder b = new ModuleBuilder("BinaryNumber")
        {
            Title = "Ternary number",
            Summary = "The only ternary register of the chip: a number on its way into binary, or one that is being made out of bits.",
            Doc = "On the way in the number moves up by one trit in each step, and its highest trit goes to the binary adder, which triples what it has and adds the trit. "
                + "So a number that does not use the whole word begins higher up: with its first trit that can be there. Two bytes stand side by side, each with its first trit on top of its own tryte, and both move at once.\n\n"
                + "On the way out it is the other way round. The bits of A come one by one, the highest first, and the adder in here doubles the number and adds the bit: N + N + bit. "
                + "The highest bit of a signed number counts less than nothing, so in the first step a 1 is taken away. TOO_LARGE says that a carry left the word.",
        };
        b.BufferReset();
        Sig data = b.Input("D", Word);
        Sig kind = b.Input("KIND", 1, NetRole.Control);
        Sig load = b.Input("LOAD", 1, NetRole.Control, true);
        Sig clear = b.Input("CLEAR", 1, NetRole.Control, true);
        Sig shift = b.Input("SHIFT", 1, NetRole.Control, true);
        Sig doubles = b.Input("DOUBLE", 1, NetRole.Control, true);
        Sig bit = b.Input("BIT", 1, NetRole.Data, true);
        Sig signed = b.Input("SIGNED", 1, NetRole.Control, true);
        Sig number = b.Wire("number_now", Word);
        Sig bytes = Sig.Concat(b.Const(0, 3), data[0..6], b.Const(0, 3), data[9..15]);
        Sig half = Sig.Concat(b.Const(0, 7), data[0..11]);
        Sig kinds = b.Amplify("kind_amplifiers", kind, 2);
        Sig begun = b.Gate(Gates.Mux3, "first_trit_on_top", Sig.Concat(Sig.Repeat(kinds[0], 9), Sig.Repeat(kinds[1], 9)), bytes, data, half);
        Sig moved = Sig.Concat(b.Const(0, 1), number[0..(Word - 1)]);
        Sig trit = b.Gate(Gates.Gate0, "bit_as_trit", bit, b.Gate(Gates.Sti, "first_counts_less", signed));
        ModuleInstance twice = b.Add(Adders.Ripple(Word), "double_and_add", ("A", number), ("B", number), ("CIN", trit));
        Sig made = b.Gate(Gates.Gate0, "or_zero", b.Gate(Gates.Buf, "double_amplifier", doubles), twice["S"]);
        Sig next = b.Pick("moved_or_made", b.Gate(Gates.Buf, "shift_amplifier", shift), made, moved);
        b.Drive(number, b.Reg("n", b.Pick("next_number", b.Gate(Gates.Buf, "load_amplifier", load), next, begun), b.Or("changes", load, clear, b.Or("steps", shift, doubles)), resetTo: 0));
        b.Output("N", number);
        b.Output("HIGH_TRIT", number[Word - 1]);
        b.Output("LOW_TRIT", number[(Word / 2) - 1]);
        b.Output("TOO_LARGE", b.Not("too_large", b.Gate(Gates.IsZero, "no_carry", twice["COUT"])), NetRole.Flag, true);
        return b.Build();
    }

    private static ModuleDef CreateAdder()
    {
        ModuleBuilder b = new ModuleBuilder("BinaryAdder")
        {
            Title = "Binary adder, 16 bits",
            Summary = "Adds binary numbers quickly, because a trit says everything about a carry.",
            Doc = "What does one place of a binary sum do with a carry? Two zeros stop it, two ones make one in any case, and a zero and a one pass on what comes in. Three answers: one trit, -, + or 0. "
                + "The gate CONS gives exactly this trit for the two bits.\n\n"
                + "Two such trits in a row are again one: the higher place decides, and only if it passes on, the lower one does. That is the gate LEAD. "
                + "So the gates can put the places together in pairs, then in fours, eights and sixteens, and after four levels every place knows what all places below it do together. A binary computer needs two wires, called generate and propagate, for each of these trits.\n\n"
                + "At the end LEAD asks the carry that comes in from outside, and then there is no 0 any more: each carry is - or +.",
        };
        Sig a = b.Input("A", Half, NetRole.Data, true);
        Sig other = b.Input("B", Half, NetRole.Data, true);
        Sig carryIn = b.Input("CIN", 1, NetRole.Data, true);
        Sig place = b.Gate(Gates.Cons, "place", a, other);
        Sig[] upTo = [.. Enumerable.Range(0, Half).Select((int i) => place[i])];
        for (int size = 1; size < Half; size *= 2)
        {
            Sig[] before = [.. upTo];
            for (int i = 0; i < Half; i++)
            {
                if ((i & size) > 0)
                {
                    // The block below ends just under this one.
                    upTo[i] = b.Gate(Gates.Lead, $"upto{i}_by{2 * size}", before[i], before[(i & ~(size - 1)) - 1]);
                }
            }
        }
        Sig carries = b.Wire("carries", Half, NetRole.Data, true);
        Sig carry = b.Amplify("carry_in_amplifier", carryIn, 2);
        b.Drive(carries, b.Gate(Gates.Lead, "carry", Sig.Concat(upTo), Sig.Concat(Sig.Repeat(carry[0], Share), Sig.Repeat(carry[1], Share))));
        Sig differ = b.Gate(Gates.Xor2, "differ", a, other);
        b.Output("S", b.Gate(Gates.Xor2, "sum", differ, Sig.Concat(carryIn, carries[0..(Half - 1)])), NetRole.Data, true);
        b.Output("COUT", carries[Half - 1], NetRole.Data, true);
        return b.Build();
    }

    private static ModuleDef CreateSum()
    {
        ModuleBuilder b = new ModuleBuilder("BinarySum")
        {
            Title = "Sum",
            Summary = "The one binary adder of the chip, and what goes into it.",
            Doc = "FIRST_FROM chooses the first number: - A for a sum, 0 UPPER for a product and on the way into binary, + UPPER moved up by one place with the highest bit of A behind it, the rest of a division. "
                + "SECOND_FROM chooses the second: - B, 0 twice UPPER, + B with every bit turned round. With a carry that comes in, turning round is subtracting.\n\n"
                + "Into binary: three times UPPER is UPPER and twice UPPER. The new trit should count -1, 0 or 1, but taking away would need another circuit. So each trit counts one more, 0, 1 or 2: "
                + "the carry brings one, and the empty place at the bottom of twice UPPER the other. What is too much in the end is the same for every number. UPPER begins with a value that makes up for it.\n\n"
                + "With LANES the carry from the lower half does not reach the upper one, and two bytes are worked out side by side.\n\n"
                + "FITS says that the divisor fits into the rest, and WRONG_SIGN that two numbers of one sign have a sum of the other.",
        };
        Sig a = b.Input("A", Bits, NetRole.Data, true);
        Sig second = b.Input("B", Bits, NetRole.Data, true);
        Sig upper = b.Input("UPPER", Bits, NetRole.Data, true);
        Sig lowTrit = b.Input("LOW_TRIT");
        Sig highTrit = b.Input("HIGH_TRIT");
        Sig firstFrom = Spread(b, "first_amplifiers", b.Input("FIRST_FROM", 1, NetRole.Control));
        Sig secondFrom = Spread(b, "second_amplifiers", b.Input("SECOND_FROM", 1, NetRole.Control));
        Sig times = b.Input("TIMES", 1, NetRole.Control, true);
        Sig lanes = b.Input("LANES", 1, NetRole.Control, true);
        Sig triples = b.Input("TRIPLES", 1, NetRole.Control, true);
        Sig turns = b.Input("TURNS", 1, NetRole.Control, true);

        Sig first = b.Wire("first", Bits, NetRole.Data, true);
        Sig rest = Sig.Concat(a[Bits - 1], upper[0..(Bits - 1)]);
        b.Drive(first, b.Gate(Gates.Mux3, "pick_first", firstFrom, a, upper, rest));
        // Without LANES both halves are one number, and its trit comes from the top.
        Sig trit = b.Pick("trit", lanes, highTrit, lowTrit);
        Sig isTwo = b.Gate(Gates.IsPlus, "is_two", trit);
        Sig isOne = b.Not("is_one_or_two", b.Gate(Gates.Nti, "is_nothing", trit));
        Sig highIsTwo = b.Gate(Gates.IsPlus, "high_is_two", highTrit);
        Sig highIsOne = b.Not("high_is_one_or_two", b.Gate(Gates.Nti, "high_is_nothing", highTrit));
        Sig middle = b.Pick("middle_bit", lanes, upper[Half - 1], highIsTwo);
        Sig twice = Sig.Concat(isTwo, upper[0..(Half - 1)], middle, upper[Half..(Bits - 1)]);
        Sig counts = Spread(b, "counts_amplifiers", b.Or("counts", b.Not("no_product", times), a[0]));
        Sig number = b.Wire("second", Bits, NetRole.Data, true);
        b.Drive(number, b.Gate(Gates.Mux3, "pick_second", secondFrom, b.Gate(Gates.And2, "if_it_counts", second, counts), twice, b.Gate(Gates.Inv, "turned", second)));

        Sig carryIn = b.Pick("carry_in", triples, turns, isOne);
        ModuleInstance low = b.Add(AdderModule.Value, "low", ("A", first[0..Half]), ("B", number[0..Half]), ("CIN", carryIn));
        ModuleInstance high = b.Add(AdderModule.Value, "high", ("A", first[Half..Bits]), ("B", number[Half..Bits]), ("CIN", b.Pick("carry_between", lanes, low["COUT"], highIsOne)));
        Sig sum = Sig.Concat(low["S"], high["S"]);
        b.Output("S", sum, NetRole.Data, true);
        b.Output("CARRY", high["COUT"], NetRole.Flag, true);
        b.Output("FITS", b.Or("fits", upper[Bits - 1], high["COUT"]), NetRole.Flag, true);
        Sig sameSign = b.Gate(Gates.Xnor2, "same_sign", first[Bits - 1], number[Bits - 1]);
        b.Output("WRONG_SIGN", b.And("wrong_sign", sameSign, b.Gate(Gates.Xor2, "other_sign", first[Bits - 1], sum[Bits - 1])), NetRole.Flag, true);
        return b.Build();
    }

    private static ModuleDef CreateChecksum()
    {
        ModuleBuilder b = new ModuleBuilder("ChecksumStep")
        {
            Title = "One step of the checksum",
            Summary = "Moves the checksum down by one bit, and turns some bits round if a 1 falls out.",
            Doc = "CRC-32 is the rest of a division, in an arithmetic without carries: there adding and taking away are both an exclusive or. The bits that turn round are those of the divisor, EDB88320 in hexadecimal. "
                + "One of them is at the very top, where nothing else comes in.\n\nFour of these parts in a row work four bits in during one clock cycle. Each needs 13 gates.",
        };
        Sig sum = b.Input("A", Bits, NetRole.Data, true);
        Sig falls = b.Gate(Gates.Buf, "falls_out", sum[0]);
        Sig[] bits = new Sig[Bits];
        for (int i = 0; i < Bits; i++)
        {
            bool turns = ((BinaryDevice.Polynomial >> i) & 1) > 0;
            bits[i] = i == Bits - 1 ? falls : turns ? b.Gate(Gates.Xor2, "bit" + i, sum[i + 1], falls) : sum[i + 1];
        }
        b.Output("Y", Sig.Concat(bits), NetRole.Data, true);
        return b.Build();
    }

    private static ModuleDef CreateCalculation()
    {
        ModuleBuilder b = new ModuleBuilder("BinaryCalculation")
        {
            Title = "Calculation",
            Summary = "And, or, exclusive or, not, or the sum: all five are ready, and one is chosen.",
            Doc = "Each of the 32 places has its own four gates, and no place asks another one. Only the sum needs its neighbours, and it comes from the adder.",
        };
        Sig a = b.Input("A", Bits, NetRole.Data, true);
        Sig second = b.Input("B", Bits, NetRole.Data, true);
        Sig sum = b.Input("SUM", Bits, NetRole.Data, true);
        Sig logic = Spread(b, "logic_amplifiers", b.Input("LOGIC", 1, NetRole.Control));
        Sig result = Spread(b, "result_amplifiers", b.Input("RESULT", 1, NetRole.Control));
        Sig answer = b.Gate(Gates.Mux3, "pick_logic", logic, b.Gate(Gates.And2, "and", a, second), b.Gate(Gates.Or2, "or", a, second), b.Gate(Gates.Xor2, "exclusive_or", a, second));
        b.Output("Y", b.Gate(Gates.Mux3, "pick_result", result, answer, sum, b.Gate(Gates.Inv, "not", a)), NetRole.Data, true);
        return b.Build();
    }

    private static ModuleDef CreateMain()
    {
        ModuleBuilder b = new ModuleBuilder("BinaryMain")
        {
            Title = "Register A",
            Summary = "The 32 bits that everything is about: each result of a calculation ends here.",
            Doc = "What comes next is one of these: the answer of a gate for each bit (and, or, exclusive or, not), the sum, A moved by one place up or down, what stands in UPPER, or the checksum.\n\n"
                + "When A moves, one place becomes free, and FILL says what goes in there. LEAVES is the bit that falls out on the other side. "
                + "A program can also write 16 bits at once, each as one trit of a word.",
        };
        b.BufferReset();
        Sig data = b.Input("D", Half);
        Sig second = b.Input("B", Bits, NetRole.Data, true);
        Sig upper = b.Input("UPPER", Bits, NetRole.Data, true);
        Sig sum = b.Input("SUM", Bits, NetRole.Data, true);
        Sig fits = b.Input("FITS", 1, NetRole.Flag, true);
        Sig writeLow = b.Input("WRITE_LOW", 1, NetRole.Control, true);
        Sig writeUpper = b.Input("WRITE_UPPER", 1, NetRole.Control, true);
        Sig keep = b.Input("KEEP", 1, NetRole.Control, true);
        Sig logic = b.Input("LOGIC", 1, NetRole.Control);
        Sig result = b.Input("RESULT", 1, NetRole.Control);
        Sig fill = b.Input("FILL", 1, NetRole.Control);
        Sig down = b.Input("DOWN", 1, NetRole.Control, true);
        Sig halves = b.Input("HALVES", 1, NetRole.Control, true);
        Sig fromUpper = b.Input("FROM_UPPER", 1, NetRole.Control, true);
        Sig calculates = Spread(b, "calculates_amplifiers", b.Input("CALCULATES", 1, NetRole.Control, true));
        Sig joins = Spread(b, "joins_amplifiers", b.Input("JOINS", 1, NetRole.Control, true));
        Sig checks = b.Input("CHECKS", 1, NetRole.Control, true);

        Sig a = b.Wire("a_now", Bits, NetRole.Data, true);
        // 2027-01-01: its eight parts stood on this level, which had 44.
        Sig calculated = b.Add(CalculationModule.Value, "calculation", ("A", a), ("B", second), ("SUM", sum), ("LOGIC", logic), ("RESULT", result))["Y"];

        Sig no = b.Const(-1, 1);
        Sig top = a[Bits - 1];
        Sig intoLow = b.Gate(Gates.Mux3, "into_low", fill, no, top, fits);
        Sig intoTop = b.Gate(Gates.Mux3, "into_top", fill, no, top, sum[0]);
        Sig moved = b.Pick("moved", Spread(b, "down_amplifiers", down), Sig.Concat(intoLow, a[0..(Bits - 1)]), Sig.Concat(a[1..Bits], intoTop));
        b.Output("LEAVES", b.Pick("leaves", down, top, a[0]), NetRole.Flag, true);

        Sig taken = Sig.Concat(upper[0..Half], b.Pick("upper_or_low_half", Spread(b, "halves_amplifiers", halves, Half), upper[Half..Bits], a[0..Half]));
        Sig bytes = Sig.Concat(upper[0..8], upper[Half..(Half + 8)]);
        Sig joined = Sig.Concat(b.Gate(Gates.Xor2, "add_bytes", a[0..Half], bytes), a[Half..Bits]);
        Sig checksum = a;
        for (int i = 0; i < 4; i++)
        {
            checksum = b.Add(ChecksumModule.Value, "checksum" + (i + 1), ("A", checksum))["Y"];
        }
        // - moved, 0 taken from UPPER, + the checksum.
        Sig copies = b.Or("copies", fromUpper, halves);
        Sig source = b.Pick("source", checks, b.Pick("moved_or_taken", copies, no, b.Const(0, 1)), b.Const(1, 1));
        Sig others = b.Gate(Gates.Mux3, "pick_other", Spread(b, "source_amplifiers", source), moved, taken, b.Pick("joined_or_checked", joins, checksum, joined));
        Sig next = b.Pick("result_or_other", calculates, others, calculated);
        Sig writtenBits = b.Gate(Gates.IsPlus, "written_bits", data);
        Sig[] writes = [writeLow, writeUpper];
        List<Sig> parts = [];
        for (int i = 0; i < 2; i++)
        {
            string name = i == 0 ? "low" : "high";
            Sig from = b.Pick("next_" + name, Spread(b, "write_" + name + "_amplifiers", writes[i], Half), next[(i * Half)..((i + 1) * Half)], writtenBits);
            parts.Add(b.Reg(name, from, Spread(b, "keep_" + name + "_amplifiers", b.Or("changes_" + name, keep, writes[i]), Half), resetTo: -1));
        }
        b.Drive(a, Sig.Concat(parts));
        b.Output("A", a, NetRole.Data, true);
        return b.Build();
    }

    private static ModuleDef CreateSecond()
    {
        ModuleBuilder b = new ModuleBuilder("BinarySecond")
        {
            Title = "Register B",
            Summary = "The second number of a calculation, or how many places A moves.",
            Doc = "It takes a number that has become binary in UPPER, as a whole or as the new lower half, or a copy of A. No calculation changes it.",
        };
        b.BufferReset();
        Sig a = b.Input("A", Bits, NetRole.Data, true);
        Sig upper = b.Input("UPPER", Bits, NetRole.Data, true);
        Sig keep = b.Input("KEEP", 1, NetRole.Control, true);
        Sig fromUpper = b.Input("FROM_UPPER", 1, NetRole.Control, true);
        Sig halves = b.Input("HALVES", 1, NetRole.Control, true);
        Sig now = b.Wire("b_now", Bits, NetRole.Data, true);
        Sig copies = Spread(b, "copies_amplifiers", b.Or("from_upper", fromUpper, halves), Half);
        Sig low = b.Pick("next_low", copies, a[0..Half], upper[0..Half]);
        Sig source = b.Pick("source", halves, b.Pick("copy_or_upper", fromUpper, b.Const(-1, 1), b.Const(0, 1)), b.Const(1, 1));
        Sig high = b.Gate(Gates.Mux3, "next_high", Spread(b, "source_amplifiers", source, Half), a[Half..Bits], upper[Half..Bits], now[0..Half]);
        b.Drive(now, b.Reg("b", Sig.Concat(low, high), Spread(b, "keep_amplifiers", keep), resetTo: -1));
        b.Output("B", now, NetRole.Data, true);
        return b.Build();
    }

    private static ModuleDef CreateUpper()
    {
        ModuleBuilder b = new ModuleBuilder("BinaryUpper")
        {
            Title = "Register UPPER",
            Summary = "The upper half of a product, the rest of a division, and the place where a ternary number becomes binary.",
            Doc = "In a product the sum moves down by one place in each step, and its lowest bit goes over to A. In a division it takes the rest, with or without the divisor: whichever is not below 0. "
                + "On the way into binary it takes the sum as it is, 18 times for a word.\n\n"
                + "At the beginning of a product and a division it becomes 0. On the way into binary it begins with the number that makes up for counting each trit one too much: 8F13187C for a word, 48222F99 for half a number and 2EB4, twice, for two bytes. "
                + "These look as if somebody had rolled dice, but each is the only one that, tripled 18, 11 or 6 times, has just lost what is too much.",
        };
        b.BufferReset();
        Sig a = b.Input("A", Bits, NetRole.Data, true);
        Sig sum = b.Input("SUM", Bits, NetRole.Data, true);
        Sig carry = b.Input("CARRY", 1, NetRole.Flag, true);
        Sig fits = b.Input("FITS", 1, NetRole.Flag, true);
        Sig keep = b.Input("KEEP", 1, NetRole.Control, true);
        Sig begin = b.Input("BEGIN", 1, NetRole.Control, true);
        Sig swaps = b.Input("SWAPS", 1, NetRole.Control, true);
        Sig times = b.Input("TIMES", 1, NetRole.Control, true);
        Sig over = b.Input("OVER", 1, NetRole.Control, true);
        Sig lanes = b.Input("LANES", 1, NetRole.Control, true);
        Sig halves = b.Input("HALVES", 1, NetRole.Control, true);
        Sig triples = b.Input("TRIPLES", 1, NetRole.Control, true);
        Sig now = b.Wire("upper_now", Bits, NetRole.Data, true);
        Sig rest = Sig.Concat(a[Bits - 1], now[0..(Bits - 1)]);
        Sig takesSum = Spread(b, "takes_sum_amplifiers", b.Or("takes_sum", b.Not("no_division", over), fits));
        Sig stepped = b.Pick("stepped", Spread(b, "times_amplifiers", times), b.Pick("sum_or_rest", takesSum, rest, sum), Sig.Concat(sum[1..Bits], carry));

        Sig no = b.Const(-1, 1);
        Sig kind = b.Pick("kind", lanes, b.Pick("whole_or_half", halves, b.Const(0, 1), b.Const(1, 1)), no);
        Sig start = b.Gate(Gates.Mux3, "start_value", Spread(b, "kind_amplifiers", kind), Fixed(b, BinaryDevice.StartOfByte * 0x10001), Fixed(b, BinaryDevice.StartOfNumber), Fixed(b, BinaryDevice.StartOfHalf));
        Sig begun = b.Gate(Gates.And2, "or_nothing", start, Spread(b, "triples_amplifiers", triples));
        Sig source = b.Pick("source", begin, b.Pick("step_or_exchange", swaps, no, b.Const(1, 1)), b.Const(0, 1));
        Sig next = b.Gate(Gates.Mux3, "next_upper", Spread(b, "source_amplifiers", source), stepped, begun, a);
        b.Drive(now, b.Reg("upper", next, Spread(b, "keep_amplifiers", keep), resetTo: -1));
        b.Output("UPPER", now, NetRole.Data, true);
        return b.Build();
    }

    private static ModuleDef CreateFlags()
    {
        ModuleBuilder b = new ModuleBuilder("BinaryFlags")
        {
            Title = "Flags",
            Summary = "Remembers a carry, an overflow, and that a result is there.",
            Doc = "CARRY is the bit that left a sum or a shift, or a borrow. OVERFLOW says that the result has the wrong sign, or that a number does not fit into a word of 18 trits. A new job clears all three.",
        };
        b.BufferReset();
        Sig leaves = b.Input("LEAVES", 1, NetRole.Flag, true);
        Sig carryOut = b.Input("CARRY_OUT", 1, NetRole.Flag, true);
        Sig wrongSign = b.Input("WRONG_SIGN", 1, NetRole.Flag, true);
        Sig tooLarge = b.Input("TOO_LARGE", 1, NetRole.Flag, true);
        Sig turns = b.Input("TURNS", 1, NetRole.Control, true);
        Sig begin = b.Input("BEGIN", 1, NetRole.Control, true);
        Sig keepBit = b.Input("KEEP_BIT", 1, NetRole.Control, true);
        Sig keepSum = b.Input("KEEP_SUM", 1, NetRole.Control, true);
        Sig doubles = b.Input("DOUBLE", 1, NetRole.Control, true);
        Sig done = b.Or("done_or_written", b.Input("DONE", 1, NetRole.Control, true), b.Input("WRITTEN", 1, NetRole.Control, true));

        // A difference without a carry has borrowed.
        Sig fromSum = b.Gate(Gates.Xor2, "carry_or_borrow", carryOut, turns);
        Sig going = b.Not("not_begin", begin);
        Sig carry = b.Reg("carry", b.And("next_carry", going, b.Pick("bit_or_sum", keepSum, leaves, fromSum)), b.Or("carry_changes", begin, keepBit, keepSum), resetTo: -1);
        Sig overflow = b.Wire("overflow_now", 1, NetRole.Flag, true);
        Sig wrong = b.Pick("sign_or_size", keepSum, b.Or("once_too_large", overflow, tooLarge), wrongSign);
        b.Drive(overflow, b.Reg("overflow", b.And("next_overflow", going, wrong), b.Or("overflow_changes", begin, doubles, keepSum), resetTo: -1));
        b.Output("CARRY", carry, NetRole.Flag, true);
        b.Output("OVERFLOW", overflow, NetRole.Flag, true);
        b.Output("FINISHED", b.Reg("finished", b.And("ends", done, going), b.Or("ends_or_begins", done, begin), resetTo: -1), NetRole.Flag, true);
        return b.Build();
    }

    private static ModuleDef CreateStatus()
    {
        ModuleBuilder b = new ModuleBuilder("BinaryStatus")
        {
            Title = "Status",
            Summary = "Makes the four trits of STATUS out of A and the flags.",
            Doc = "That A is 0 takes a tree of gates over all 32 bits. A ternary number would show its sign with its first trit that is not 0, and a binary one has to be asked twice: is the top bit 1, and is there any 1 at all?",
        };
        Sig a = b.Input("A", Bits, NetRole.Data, true);
        Sig carry = b.Input("CARRY", 1, NetRole.Flag, true);
        Sig overflow = b.Input("OVERFLOW", 1, NetRole.Flag, true);
        Sig finished = b.Input("FINISHED", 1, NetRole.Flag, true);
        Sig busy = b.Input("BUSY", 1, NetRole.Control, true);
        Sig one = b.Const(1, 1);
        Sig any = b.Or("any_bit", [.. Enumerable.Range(0, Bits).Select((int i) => a[i])]);
        Sig sign = b.Pick("sign", a[Bits - 1], b.Gate(Gates.Gate0, "above_or_zero", any, one), b.Const(-1, 1));
        Sig state = b.Pick("state", busy, b.Gate(Gates.Gate0, "result_is_there", finished, b.Const(-1, 1)), one);
        b.Output("STATUS", Sig.Concat(sign, b.Gate(Gates.Gate0, "carry_as_digit", carry, one), b.Gate(Gates.Gate0, "overflow_as_digit", overflow, one), state), NetRole.Flag);
        return b.Build();
    }

    private static ModuleDef CreateAnswer()
    {
        ModuleBuilder b = new ModuleBuilder("BinaryAnswer")
        {
            Title = "Answer",
            Summary = "Gives the register that a program reads, and keeps what STATUS says.",
            Doc = "STATUS has four trits: the sign of A, seen as two's complement, CARRY, OVERFLOW and the state: + while the chip works, - when a result is there or somebody has written bits into A, 0 when nothing has happened since the reset. "
                + "That A is 0 takes a tree of gates over all 32 bits. A ternary number would show its sign with its first trit that is not 0, and a binary one has to be asked twice: is the top bit 1, and is there any 1 at all?\n\n"
                + "CARRY is the bit that left a sum or a shift, or a borrow. OVERFLOW says that the result has the wrong sign, or that a number does not fit into a word of 18 trits.\n\n"
                + "The ports for the bits show 16 of them in the lower 16 trits of a word, as 0 and 1. The register behind them always reads 32, and a board without the chip 0.",
        };
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig a = b.Input("A", Bits, NetRole.Data, true);
        Sig number = b.Input("NUMBER", Word);
        (string Name, string Port, NetRole Role)[] told =
        [
            ("LEAVES", "LEAVES", NetRole.Flag), ("CARRY", "CARRY_OUT", NetRole.Flag), ("WRONG_SIGN", "WRONG_SIGN", NetRole.Flag), ("TOO_LARGE", "TOO_LARGE", NetRole.Flag),
            ("TURNS", "TURNS", NetRole.Control), ("BEGIN", "BEGIN", NetRole.Control), ("KEEP_BIT", "KEEP_BIT", NetRole.Control), ("KEEP_SUM", "KEEP_SUM", NetRole.Control),
            ("DOUBLE", "DOUBLE", NetRole.Control), ("DONE", "DONE", NetRole.Control), ("WRITTEN", "WRITTEN", NetRole.Control),
        ];
        // 2027-01-01: the flags and the status were on this level, which had 50 parts.
        ModuleInstance flags = b.Add(FlagsModule.Value, "flags", [.. told.Select(t => (t.Port, b.Input(t.Name, 1, t.Role, true)))]);
        Sig one = b.Const(1, 1);
        ModuleInstance state = b.Add(StatusModule.Value, "status", ("A", a), ("CARRY", flags["CARRY"]), ("OVERFLOW", flags["OVERFLOW"]), ("FINISHED", flags["FINISHED"]),
            ("BUSY", b.Input("BUSY", 1, NetRole.Control, true)));
        Sig status = b.Widen(state["STATUS"], Word);
        Sig zero = b.Const(0, Word);
        ModuleInstance chosen = b.Add(RegisterSelector.For(Word), "chosen_register", ("REG", register),
            (RegisterSelector.Port(-4), b.Const(Bits, Word)),
            (RegisterSelector.Port(-3), b.Widen(b.Gate(Gates.Gate0, "upper_digits", a[Half..Bits], one), Word)),
            (RegisterSelector.Port(-2), b.Widen(b.Gate(Gates.Gate0, "low_digits", a[0..Half], one), Word)),
            (RegisterSelector.Port(-1), zero), (RegisterSelector.Port(0), status), (RegisterSelector.Port(1), number),
            (RegisterSelector.Port(2), zero), (RegisterSelector.Port(3), zero), (RegisterSelector.Port(4), zero));
        b.Output("Q", chosen["Q"]);
        return b.Build();
    }
}
