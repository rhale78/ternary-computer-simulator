using System.Collections.Concurrent;
using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;

namespace TernarySim.Hardware.Chips;

/// <summary>U19: copies, fills, searches and compares memory while the processor has let go of the bus.</summary>
internal static class BlockMoverChip
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    private const int Word = 18;
    private const int Lanes = 27;

    private static readonly Lazy<ModuleDef> AccessModule = new(CreateAccess);
    private static readonly Lazy<ModuleDef> OrdersModule = new(CreateOrders);
    private static readonly Lazy<ModuleDef> StepsModule = new(CreateSteps);
    private static readonly Lazy<ModuleDef> LeftModule = new(CreateLeft);
    private static readonly Lazy<ModuleDef> RowsModule = new(CreateRows);
    private static readonly Lazy<ModuleDef> WidthModule = new(CreateWidth);
    private static readonly Lazy<ModuleDef> MovesModule = new(CreateMoves);
    private static readonly Lazy<ModuleDef> MatcherModule = new(CreateMatcher);
    private static readonly Lazy<ModuleDef> PointerModule = new(CreatePointer);
    private static readonly Lazy<ModuleDef> PinsModule = new(CreatePins);
    private static readonly ConcurrentDictionary<int, ModuleDef> Borrows = new();

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("BlockMover")
        {
            PinDocs = PinTexts.Of("BlockMover"),
            Title = "Block mover",
            Summary = "Copies, fills, searches and compares memory by itself, up to three trytes at a time, while the processor lets go of the bus.",
            Doc = "Such a chip is usually called DMA, for direct memory access. A program writes down what to move, and U19 does it without any instructions: "
                + "it asks for the bus with HOLD, waits for the answer HLDA, and then drives address, direction and size itself.\n\n"
                + "SOURCE and DESTINATION are the same circuit twice, a register with one adder. COUNT and ROWS say how much there is to do. The 27 trits on their way wait in the buffer. For a fill they stay there and are written again and again.\n\n"
                + "A search reads where a fill writes, and a comparison reads twice where a copy reads and writes. The matcher holds what comes in against the buffer and stops the chip at the first hit.\n\n"
                + "After 27 moves the chip gives the bus back for 27 cycles, so the processor and its interrupts never wait long. The part called master takes care of that, and U12 and U16 have the same one. DONE is a pulse in the last cycle of an order that has asked for it.",
        };
        b.ShareClock(oneInput: true);
        b.BufferReset();
        Sig register = b.Gate(Gates.Buf, "register_amplifier", b.Input("REG", 2, NetRole.Address));
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig holdIn = b.Input("HOLD_IN", 1, NetRole.Control, true);
        Sig acknowledged = b.Input("HLDA_IN", 1, NetRole.Control, true);
        Sig direction = b.InOut("RW", 1, NetRole.Control);
        Sig bus = b.InOut("D", Lanes);
        Sig written = b.Gate(Gates.Buf, "data_amplifier", bus);
        Sig value = written[0..Word];

        Sig busy = b.Wire("busy", 1, NetRole.Control, true);
        Sig allDone = b.Wire("all_done", 1, NetRole.Control, true);
        Sig rowOver = b.Wire("row_over", 1, NetRole.Control, true);
        Sig moved = b.Wire("move_done", 1, NetRole.Control, true);
        Sig turn = b.Wire("next_row", 1, NetRole.Control, true);
        ModuleInstance access = b.Add(AccessModule.Value, "access", ("REG", register), ("SELECT", select), ("RW", direction), ("READY", ready), ("BUSY", busy));
        Sig count = b.Reg("count", value, access["WRITE_COUNT"], resetTo: 0);
        ModuleInstance rows = b.Add(RowsModule.Value, "rows", ("D", value[0..9]), ("WRITE", access["WRITE_ROWS"]), ("TURN", turn));
        ModuleInstance orders = b.Add(OrdersModule.Value, "orders",
            ("D", value[0..4]), ("WRITE", access["WRITE_CONTROL"]), ("COUNT", count), ("ROWS", rows["ROWS"]), ("ALL_DONE", allDone));
        b.Drive(busy, orders["BUSY"]);
        // 2026-12-26: the module is shared with U12 and U16. This chip stands next to the processor, so what it hears is the answer of the processor itself.
        Sig asks = b.Wire("asks_for_bus", 1, NetRole.Control, true);
        ModuleInstance master = b.Add(BusMasterChip.Master.Value, "master",
            ("START", orders["START"]), ("ASKS", asks), ("BUSY", busy), ("MOVED", moved), ("ALL_DONE", allDone), ("LENT", b.Input("LENT", 1, NetRole.Control, true)), ("HOLD_IN", holdIn), ("HLDA_IN", acknowledged));
        b.Drive(asks, b.Or("asks", orders["START"], master["PAUSE_OVER"]));
        ModuleInstance steps = b.Add(StepsModule.Value, "steps",
            ("START", orders["START"]), ("OWNS", master["OWNS"]), ("READY", ready), ("FILL", orders["FILL"]), ("LOOKS", orders["IS_LOOK"]), ("ROW_OVER", rowOver), ("LAST_ROW", rows["IS_LAST"]));
        b.Drive(moved, steps["MOVED"]);
        b.Drive(turn, steps["TURN"]);
        ModuleInstance left = b.Add(LeftModule.Value, "left", ("COUNT", count), ("LOAD", b.Or("load_left", orders["START"], turn)), ("MOVED", moved));
        b.Drive(rowOver, left["ROW_OVER"]);

        ModuleInstance width = b.Add(WidthModule.Value, "width", ("REMAINDER", left["REMAINDER"]), ("DOWN", orders["DOWN"]), ("AIMS", steps["AIMS"]));
        // 2026-12-25: a move that finds something is the last one.
        Sig buffer = b.Wire("buffer_now", Lanes);
        ModuleInstance matcher = b.Add(MatcherModule.Value, "matcher",
            ("D", written), ("BUFFER", buffer), ("REMAINDER", left["REMAINDER"]), ("LOOKS", orders["LOOKS"]), ("MOVED", moved), ("START", orders["START"]));
        b.Drive(allDone, b.Or("all_done_or_found", steps["ALL_DONE"], matcher["HIT"]));
        ModuleInstance moves = b.Add(MovesModule.Value, "moves",
            ("DOWN", orders["DOWN"]), ("ROW_OVER", rowOver), ("AIMS", steps["AIMS"]), ("TURN", turn), ("READ", steps["READ"]), ("SECOND", steps["SECOND"]));
        ModuleInstance source = b.Add(PointerModule.Value, "source",
            ("D", value), ("WRITE", access["WRITE_SOURCE"]), ("WRITE_STEP", access["WRITE_SOURCE_STEP"]), ("DELTA", width["DELTA"]), ("TURN", turn), ("MOVE", moves["SOURCE"]));
        ModuleInstance destination = b.Add(PointerModule.Value, "destination",
            ("D", value), ("WRITE", access["WRITE_DESTINATION"]), ("WRITE_STEP", access["WRITE_DESTINATION_STEP"]), ("DELTA", width["DELTA"]), ("TURN", turn), ("MOVE", moves["DESTINATION"]));
        Sig one = value[0..9];
        b.Drive(buffer, b.Reg("buffer", b.Pick("buffer_input", access["WRITE_VALUE"], written, Sig.Concat(one, one, one)), b.Or("fill_buffer", access["WRITE_VALUE"], steps["KEEP"]), resetTo: 0));

        ModuleInstance pins = b.Add(PinsModule.Value, "pins",
            ("OWNS", master["OWNS"]), ("PHASE", steps["PHASE"]), ("SOURCE", source["ADDRESS"]), ("DESTINATION", destination["ADDRESS"]), ("WIDTH", width["SIZE"]), ("BUFFER", buffer), ("LOOKS", orders["IS_LOOK"]),
            ("RW", direction), ("D", bus));
        ModuleInstance word = b.Add(RegisterSelector.For(Word), "chosen_register", ("REG", register),
            (RegisterSelector.Port(-4), b.Widen(matcher["FOUND"], Word)), (RegisterSelector.Port(-3), destination["STEP"]), (RegisterSelector.Port(-2), source["STEP"]),
            (RegisterSelector.Port(-1), b.Widen(buffer[0..9], Word)), (RegisterSelector.Port(0), b.Widen(orders["STATUS"], Word)),
            (RegisterSelector.Port(1), source["ADDRESS"]), (RegisterSelector.Port(2), destination["ADDRESS"]), (RegisterSelector.Port(3), count),
            (RegisterSelector.Port(4), b.Widen(rows["ROWS"], Word)));
        b.DriveBus("drive_data", bus[0..Word], access["READS"], word["Q"]);
        b.Output("A", pins["A"], NetRole.Address, triState: true);
        b.Output("SIZE", pins["SIZE"], NetRole.Control, triState: true);
        b.Output("HOLD_OUT", master["HOLD_OUT"], NetRole.Control, true);
        b.Output("HLDA_OUT", master["HLDA_OUT"], NetRole.Control, true);
        b.Output("DROP", pins["DROP"], NetRole.Control, true);
        b.Output("DONE", orders["DONE"], NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateAccess()
    {
        ModuleBuilder b = new ModuleBuilder("BlockMoverAccess")
        {
            Title = "Access to the block mover",
            Summary = "Tells reads from writes and finds the register that a write is meant for.",
            Doc = "The registers are CONTROL 0, SOURCE 1, DESTINATION 2, COUNT 3, ROWS 4, VALUE -1 and the two steps -2 and -3. A read of 0 gives STATUS, and a read of -4 gives FOUND, which cannot be written.\n\n"
                + "While a transfer runs BUSY is + and every write is ignored. Otherwise a program could move a pointer under the hands of the chip. Reading is always possible.",
        };
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        // 2026-12-26: one reader on the wire that all chips share, not two.
        Sig direction = b.Gate(Gates.Buf, "direction_amplifier", b.Input("RW", 1, NetRole.Control));
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig busy = b.Input("BUSY", 1, NetRole.Control, true);
        b.Output("READS", b.And("reads", select, b.Gate(Gates.IsPlus, "is_read", direction)), NetRole.Control, true);
        Sig writes = b.And("writes", b.And("write_ends", select, b.Gate(Gates.Nti, "is_write", direction), ready), b.Not("at_rest", busy));
        GateDef[] detectors = [Gates.Nti, Gates.IsZero, Gates.IsPlus];
        string[] words = ["minus", "zero", "plus"];
        Sig[] low = Enumerable.Range(0, 3).Select((int i) => b.Gate(detectors[i], "low_" + words[i], register[0])).ToArray();
        Sig[] high = Enumerable.Range(0, 3).Select((int i) => b.Gate(detectors[i], "high_" + words[i], register[1])).ToArray();
        (string Name, int Low, int High)[] places =
        [
            ("CONTROL", 0, 0), ("SOURCE", 1, 0), ("DESTINATION", -1, 1), ("COUNT", 0, 1), ("ROWS", 1, 1), ("VALUE", -1, 0), ("SOURCE_STEP", 1, -1), ("DESTINATION_STEP", 0, -1),
        ];
        foreach ((string name, int first, int second) in places)
        {
            b.Output("WRITE_" + name, b.And("write_" + name.ToLowerInvariant(), writes, low[first + 1], high[second + 1]), NetRole.Control, true);
        }
        return b.Build();
    }

    private static ModuleDef CreateOrders()
    {
        ModuleBuilder b = new ModuleBuilder("BlockMoverOrders")
        {
            Title = "Orders",
            Summary = "Starts a transfer when CONTROL is written, and remembers which way it goes and what it is.",
            Doc = "The first trit of CONTROL is the direction: + upwards, - downwards. With 0 nothing starts. The second trit is + when the other side is VALUE and not a second block. The third is 0 for a chip that writes: with + it looks for the first tryte that is equal, with - for the first that is different. With + in the fourth the chip tells the interrupt controller when it is ready.\n\n"
                + "STATUS is one flip-flop for one trit and has three answers: + busy, 0 ready, - refused. An order is refused when COUNT or ROWS is not positive, or when it asks to look downwards. "
                + "The same yes or no that lets a transfer begin is what STATUS stores, because yes is + and no is -.",
        };
        b.BufferReset();
        Sig data = b.Input("D", 4);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig count = b.Input("COUNT", Word);
        Sig rows = b.Input("ROWS", 9);
        Sig allDone = b.Input("ALL_DONE", 1, NetRole.Control, true);
        Sig asked = b.And("asked", write, b.Not("has_direction", b.Gate(Gates.IsZero, "no_direction", data[0])));
        Sig some = b.Gate(Gates.IsPlus, "some_trytes", b.Add(Words.Sign(Word), "count_sign", ("A", count))["S"]);
        Sig someRows = b.Gate(Gates.IsPlus, "some_rows", b.Add(Words.Sign(9), "rows_sign", ("A", rows))["S"]);
        Sig down = b.Gate(Gates.Nti, "goes_down", data[0]);
        Sig possible = b.Or("possible", b.Not("goes_up", down), b.Gate(Gates.IsZero, "will_write", data[2]));
        Sig valid = b.And("valid", some, someRows, possible);
        Sig status = b.Reg("status", b.Pick("next_status", asked, b.Const(0, 1), valid), b.Or("status_changes", asked, allDone), resetTo: 0);
        b.Output("STATUS", status, NetRole.Data, false);
        b.Output("BUSY", b.Gate(Gates.IsPlus, "is_busy", status), NetRole.Control, true);
        b.Output("START", b.And("start", asked, valid), NetRole.Control, true);
        b.Output("DOWN", b.Reg("down", down, asked, resetTo: -1), NetRole.Control, true);
        b.Output("FILL", b.Reg("fill", b.Gate(Gates.IsPlus, "is_fill", data[1]), asked, resetTo: -1), NetRole.Control, true);
        Sig looks = b.Reg("looks", data[2], asked, resetTo: 0);
        b.Output("LOOKS", looks, NetRole.Control);
        b.Output("IS_LOOK", b.Not("is_look", b.Gate(Gates.IsZero, "writes", looks)), NetRole.Control, true);
        // 2026-12-26: line 10 of the interrupt controllers, only for a program that wants it.
        Sig tells = b.Reg("tells", b.Gate(Gates.IsPlus, "will_tell", data[3]), asked, resetTo: -1);
        b.Output("DONE", b.And("done", tells, allDone), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateSteps()
    {
        ModuleBuilder b = new ModuleBuilder("BlockMoverSteps")
        {
            Title = "Steps",
            Summary = "Goes from aim to read to write and round again.",
            Doc = "PHASE is one trit: - aim, 0 read, + the second half of a move. The second half is a write, or for a comparison the read from the other block. A fill has only the second half, a search only the first. "
                + "Aim is a cycle without the bus, in which the pointers get ready for a row.\n\n"
                + "MOVED says that a move is complete, whatever it consists of. KEEP puts what was read into the buffer; a search does not do that, because VALUE is in there.\n\n"
                + "A read or a write lasts until READY. A row that is over leads back to aim. When another row follows, TURN is + for one cycle first: then both pointers go to the next row and COUNT begins again.",
        };
        b.BufferReset();
        Sig start = b.Input("START", 1, NetRole.Control, true);
        Sig owns = b.Input("OWNS", 1, NetRole.Control, true);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig fill = b.Input("FILL", 1, NetRole.Control, true);
        Sig looks = b.Input("LOOKS", 1, NetRole.Control, true);
        Sig rowOver = b.Input("ROW_OVER", 1, NetRole.Control, true);
        Sig lastRow = b.Input("LAST_ROW", 1, NetRole.Control, true);
        Sig phase = b.Wire("phase_now", 1, NetRole.Control);
        Sig turns = b.Wire("turns_now", 1, NetRole.Control, true);
        Sig isSecond = b.Gate(Gates.IsPlus, "is_second", phase);
        Sig ends = b.And("transaction_ends", owns, ready);
        Sig read = b.And("read", ends, b.Gate(Gates.IsZero, "is_read", phase));
        Sig second = b.And("second", ends, isSecond);
        Sig aims = b.And("in_aim", owns, b.Gate(Gates.Nti, "is_aim", phase));
        // An order that found something has ended anywhere, so the next one has to begin with aim.
        Sig advances = b.Or("advances", b.Or("moves_or_starts", aims, start), read, second);

        Sig searches = b.And("searches", fill, looks);
        Sig moved = b.Or("moved", second, b.And("searched", read, searches));
        Sig first = b.Gate(Gates.Max, "first_step", b.And("only_writes", fill, b.Not("writes", looks)), b.Const(0, 1));
        Sig aim = b.Const(-1, 1);
        Sig afterMove = b.Pick("after_move", rowOver, first, aim);
        Sig next = b.Gate(Gates.Mux3, "next_phase", phase, b.Pick("after_aim", turns, first, aim), b.Pick("after_read", searches, b.Const(1, 1), afterMove), afterMove);
        b.Drive(phase, b.Reg("phase", b.Pick("or_start", start, next, aim), advances, resetTo: -1));
        b.Drive(turns, b.Reg("turns", b.And("another_row", moved, rowOver, b.Not("rows_left", lastRow)), advances, resetTo: -1));
        b.Output("PHASE", phase, NetRole.Control);
        b.Output("AIMS", b.And("aims", aims, b.Not("same_row", turns)), NetRole.Control, true);
        b.Output("TURN", b.And("turn", aims, turns), NetRole.Control, true);
        b.Output("READ", read, NetRole.Control, true);
        b.Output("KEEP", b.And("keep", read, b.Not("compares_or_copies", searches)), NetRole.Control, true);
        b.Output("SECOND", second, NetRole.Control, true);
        b.Output("MOVED", moved, NetRole.Control, true);
        b.Output("ALL_DONE", b.And("all_done", moved, rowOver, lastRow), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateLeft()
    {
        ModuleBuilder b = new ModuleBuilder("BlockMoverLeft")
        {
            Title = "What is left of the row",
            Summary = "Counts down the trytes of a row, three with every move.",
            Doc = "The lowest trit of a number is its remainder when divided by 3, as -1, 0 or +1. The first move takes just that: one tryte for +, two for -, three for 0. From then on whole threes are left and the lowest trit stays 0.\n\n"
                + "So nothing has to be subtracted from the lowest trit. The trits above it go down by one, except after a single tryte. When they become 0 the row is over.",
        };
        b.BufferReset();
        Sig count = b.Input("COUNT", Word);
        Sig load = b.Input("LOAD", 1, NetRole.Control, true);
        Sig moved = b.Input("MOVED", 1, NetRole.Control, true);
        Sig left = b.Wire("left_now", Word);
        Sig borrow = b.Gate(Gates.Any, "borrow", left[0], b.Const(-1, 1));
        Sig threes = b.Named("threes_after", b.Add(Borrow(Word - 1), "subtract", ("A", left[1..Word]), ("CARRY", borrow))["S"]);
        Sig next = b.Pick("next", load, Sig.Concat(b.Const(0, 1), threes), count);
        b.Drive(left, b.Reg("left", next, b.Or("changes", load, moved), resetTo: 0));
        Sig zeros = b.Gate(Gates.IsZero, "is_zero", threes);
        b.Output("REMAINDER", left[0], NetRole.Data);
        b.Output("ROW_OVER", b.And("row_over", Enumerable.Range(0, Word - 1).Select((int i) => zeros[i]).ToArray()), NetRole.Control, true);
        return b.Build();
    }

    /// <summary>A and a carry -> S. The chain of half adders for counting down.</summary>
    internal static ModuleDef Borrow(int width)
    {
        return Borrows.GetOrAdd(width, CreateBorrow);
    }

    private static ModuleDef CreateBorrow(int width)
    {
        ModuleBuilder b = new ModuleBuilder("AddCarry" + width)
        {
            Title = "Add a carry",
            Summary = "Adds a single trit to a number with one half adder per trit.",
            Doc = "With - on CARRY it counts down, with 0 it changes nothing. It is the chain of half adders that also adds one, only that the first carry comes from outside. "
                + "The carry walks along the whole number, but it has a whole move, at least one bus cycle, to do so.",
        };
        Sig number = b.Input("A", width);
        Sig carry = b.Input("CARRY");
        List<Sig> sums = new List<Sig>();
        for (int i = 0; i < width; i++)
        {
            sums.Add(b.Gate(Gates.Sum, "sum" + i, number[i], carry));
            if (i < width - 1)
            {
                carry = b.Gate(Gates.Cons, "carry" + i, number[i], carry);
            }
        }
        b.Output("S", Sig.Concat(sums));
        return b.Build();
    }

    private static ModuleDef CreateRows()
    {
        ModuleBuilder b = new ModuleBuilder("BlockMoverRows")
        {
            Title = "Rows",
            Summary = "Counts the rows that are still to be moved, the present one included.",
            Doc = "It starts at 1 after a reset and is 1 again after every transfer, so a program that moves a simple block never has to write it.\n\n"
                + "The counter goes down only on the way to another row. IS_LAST is + while it stands at 1: the lowest trit is + and all others are 0.",
        };
        b.BufferReset();
        Sig data = b.Input("D", 9);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig turn = b.Input("TURN", 1, NetRole.Control, true);
        Sig rows = b.Wire("rows_now", 9);
        Sig less = b.Named("one_less", b.Add(Borrow(9), "subtract_one", ("A", rows), ("CARRY", b.Const(-1, 1)))["S"]);
        Sig next = b.Pick("next", write, less, data);
        Sig changes = b.Or("changes", write, turn);
        b.Drive(rows, Sig.Concat(b.Reg("lowest", next[0], changes, resetTo: 1), b.Reg("others", next[1..9], changes, resetTo: 0)));
        Sig zeros = b.Gate(Gates.IsZero, "is_zero", rows[1..9]);
        b.Output("ROWS", rows, NetRole.Data);
        b.Output("IS_LAST", b.And("is_one", [b.Gate(Gates.IsPlus, "lowest_plus", rows[0]), .. Enumerable.Range(0, 8).Select((int i) => zeros[i])]), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateWidth()
    {
        ModuleBuilder b = new ModuleBuilder("BlockMoverWidth")
        {
            Title = "Width of a move",
            Summary = "Turns the remainder into the SIZE of the move and into the distance that the pointers go.",
            Doc = "| remainder | trytes | SIZE | distance |\n|---|---|---|---|\n| + | 1 | - | 0+ |\n| - | 2 | 0 | +- |\n| 0 | 3 | + | +0 |\n\n"
                + "SIZE is the remainder plus 1, wrapped round: one SUM gate. The distance has the remainder itself as its lower trit, and one more gate finds the upper one.\n\n"
                + "Downwards the pointers stand behind the block at first, so they step back by the first width while the chip aims. After a move they go back by 3, the width of the next one.",
        };
        Sig remainder = b.Input("REMAINDER");
        Sig down = b.Input("DOWN", 1, NetRole.Control, true);
        Sig aims = b.Input("AIMS", 1, NetRole.Control, true);
        Sig after = b.And("back_by_three", down, b.Not("after_a_move", aims));
        Sig sign = b.Gate(Gates.Sti, "sign", down);
        Sig lowSign = b.Gate(Gates.Gate0, "low_sign", b.Not("by_width", after), sign);
        Sig upper = b.Gate(Gates.Max, "upper", b.Gate(Gates.Max, "two_or_more", b.Gate(Gates.Pti, "not_one", remainder), after), b.Const(0, 1));
        b.Output("DELTA", Sig.Concat(b.Gate(Gates.Mul, "low", remainder, lowSign), b.Gate(Gates.Mul, "high", upper, sign)), NetRole.Data, false);
        b.Output("SIZE", b.Gate(Gates.Sum, "size", remainder, b.Const(1, 1)), NetRole.Control, false);
        return b.Build();
    }

    private static ModuleDef CreateMatcher()
    {
        ModuleBuilder b = new ModuleBuilder("BlockMoverMatcher")
        {
            Title = "Matcher",
            Summary = "Holds what comes in against the buffer, and says whether and where the wanted tryte is there.",
            Doc = "Each of the three lanes asks: are all nine trits the same? SAME is + for equal and - for different, and LOOKS is + when equal is wanted and - when different is wanted. So their product is + for a hit. With LOOKS at 0 it is never +, and the chip that only moves finds nothing.\n\n"
                + "A move of one or two trytes leaves lanes over, and those do not count. REMAINDER is + for one tryte, - for two and 0 for three.\n\n"
                + "Both pointers stand behind the move already when it ends, so FOUND counts back from there: 3, 2 or 1 trytes. Its lower trit is the width minus the lane, one SUM gate, and only a 1 has a 0 above it. 0 means that nothing was found.",
        };
        b.BufferReset();
        Sig data = b.Input("D", Lanes);
        Sig buffer = b.Input("BUFFER", Lanes);
        Sig remainder = b.Input("REMAINDER");
        Sig looks = b.Input("LOOKS", 1, NetRole.Control);
        Sig moved = b.Input("MOVED", 1, NetRole.Control, true);
        Sig start = b.Input("START", 1, NetRole.Control, true);
        Sig same = b.Gate(Gates.Same, "same", data, buffer);
        Sig wanted = Sig.Concat(Enumerable.Range(0, 3).Select((int lane) =>
            b.Gate(Gates.Mul, "wanted" + lane, looks, b.And("lane_same" + lane, Enumerable.Range(9 * lane, 9).Select((int i) => same[i]).ToArray()))).ToList());
        Sig hits = b.Gate(Gates.IsPlus, "is_hit", wanted);
        Sig second = b.And("second", hits[1], b.Gate(Gates.Pti, "not_one", remainder));
        Sig third = b.And("third", hits[2], b.Gate(Gates.IsZero, "is_three", remainder));
        Sig hit = b.And("hit", moved, b.Or("any", hits[0], second, third));
        Sig lane = b.Gate(Gates.Gate0, "minus_lane", b.Not("not_first", hits[0]), b.Not("second_or_third", second));
        Sig low = b.Gate(Gates.Sum, "low", remainder, lane);
        Sig high = b.Gate(Gates.Max, "high", b.Gate(Gates.Pti, "two_or_three", low), b.Const(0, 1));
        b.Output("FOUND", b.Reg("found", b.Gate(Gates.Gate0, "place", hit, Sig.Concat(low, high)), b.Or("changes", start, moved), resetTo: 0), NetRole.Data);
        b.Output("HIT", hit, NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateMoves()
    {
        ModuleBuilder b = new ModuleBuilder("BlockMoverMoves")
        {
            Title = "Moves of the pointers",
            Summary = "Says in which cycles SOURCE and DESTINATION go on.",
            Doc = "SOURCE goes on at the end of a read and DESTINATION at the end of the second half of a move. Both go to the next row together.\n\n"
                + "Downwards they also move while the chip aims. The last move of a row then leaves them where they are, at the lowest tryte of the row, so that the steps between two rows mean the same in both directions.",
        };
        Sig down = b.Input("DOWN", 1, NetRole.Control, true);
        Sig rowOver = b.Input("ROW_OVER", 1, NetRole.Control, true);
        Sig aims = b.Input("AIMS", 1, NetRole.Control, true);
        Sig turn = b.Input("TURN", 1, NetRole.Control, true);
        Sig read = b.Input("READ", 1, NetRole.Control, true);
        Sig second = b.Input("SECOND", 1, NetRole.Control, true);
        Sig goes = b.Gate(Gates.Nand2, "not_at_the_bottom", down, rowOver);
        Sig both = b.Or("both", turn, b.And("steps_back", aims, down));
        b.Output("SOURCE", b.Or("source_moves", both, b.And("after_read", read, goes)), NetRole.Control, true);
        b.Output("DESTINATION", b.Or("destination_moves", both, b.And("after_second", second, goes)), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreatePointer()
    {
        ModuleBuilder b = new ModuleBuilder("BlockPointer")
        {
            Title = "Pointer",
            Summary = "An address that goes on by the width of a move, and by STEP from one row to the next.",
            Doc = "One adder does both. The selector before it chooses what is added: DELTA, at most 3 and with its sign, or the register STEP. The adder is the plain chain of full adders. It has a whole bus cycle, so it need not be fast.\n\n"
                + "STEP is the way from the end of a row to the beginning of the next. It may be negative, and then the picture is moved upside down.",
        };
        b.BufferReset();
        Sig data = b.Input("D", Word);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig writeStep = b.Input("WRITE_STEP", 1, NetRole.Control, true);
        Sig delta = b.Input("DELTA", 2);
        Sig turn = b.Input("TURN", 1, NetRole.Control, true);
        Sig move = b.Input("MOVE", 1, NetRole.Control, true);
        Sig address = b.Wire("address_now", Word, NetRole.Address);
        Sig step = b.Reg("step", data, writeStep, resetTo: 0);
        Sig distance = b.Pick("distance", turn, b.Widen(delta, Word), step);
        Sig sum = b.Add(Adders.Ripple(Word), "adder", ("A", address), ("B", distance), ("CIN", b.Const(0, 1)))["S"];
        b.Drive(address, b.Reg("address", b.Pick("next", write, sum, data), b.Or("changes", write, move), resetTo: 0));
        b.Output("ADDRESS", address, NetRole.Address);
        b.Output("STEP", step, NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreatePins()
    {
        ModuleBuilder b = new ModuleBuilder("BlockMoverPins")
        {
            Title = "Bus pins",
            Summary = "Puts address, direction, size and data on the bus while the chip owns it.",
            Doc = "The processor lets go of these wires while HLDA is +, and U19 drives them only while OWNS is +. OWNS begins a cycle after HLDA, and it ends together with the request, so the two never drive a wire at the same time.\n\n"
                + "RW is 0 for nothing while the chip aims and + during the first read. In the second half of a move it is the yes or no of LOOKS itself: + reads the other block, - writes. One MUX3 does it. The data drivers are on only during a write.\n\n"
                + "DROP is + with every write. The processor then reads the address along and drops these trytes from its caches. A chip that only looks changes nothing, and the caches stay as they are.",
        };
        Sig owns = b.Input("OWNS", 1, NetRole.Control, true);
        Sig phase = b.Input("PHASE", 1, NetRole.Control);
        Sig source = b.Input("SOURCE", Word, NetRole.Address);
        Sig destination = b.Input("DESTINATION", Word, NetRole.Address);
        Sig width = b.Input("WIDTH", 1, NetRole.Control);
        Sig buffer = b.Input("BUFFER", Lanes);
        Sig looks = b.Input("LOOKS", 1, NetRole.Control, true);
        Sig direction = b.InOut("RW", 1, NetRole.Control);
        Sig bus = b.InOut("D", Lanes);
        Sig address = b.Wire("address_pins", Word, NetRole.Address);
        Sig size = b.Wire("size_pin", 1, NetRole.Control);
        Sig isSecond = b.Gate(Gates.IsPlus, "is_second", phase);
        Sig writes = b.And("writes", owns, isSecond, b.Not("may_write", looks));
        b.DriveBus("drive_address", address, owns, b.Pick("place", isSecond, source, destination));
        b.DriveBus("drive_direction", direction, owns, b.Gate(Gates.Mux3, "direction", phase, b.Const(0, 1), b.Const(1, 1), looks));
        b.DriveBus("drive_size", size, owns, width);
        b.DriveBus("drive_data", bus, writes, buffer);
        b.Output("A", address, NetRole.Address, triState: true);
        b.Output("SIZE", size, NetRole.Control, triState: true);
        b.Output("DROP", writes, NetRole.Control, true);
        return b.Build();
    }
}
