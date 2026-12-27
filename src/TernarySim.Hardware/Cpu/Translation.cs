using TernarySim.Circuits;

namespace TernarySim.Hardware.Cpu;

/// <summary>Turns the addresses of a mapped program into addresses of memory. The page guard has the table; here are the steps and what has to be kept between them.</summary>
internal static class Translation
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    /// <summary>Part that has to hold the page of the PC before the first fetch, when a state is loaded from outside.</summary>
    public const string OtherPath = "other";

    /// <summary>The offset of the last tryte of a page has six trits at +, the one of the first tryte six at -.</summary>
    private const int OffsetWidth = 6;

    private static readonly Lazy<ModuleDef> StepsModule = new(CreateSteps);
    private static readonly Lazy<ModuleDef> NextStepModule = new(CreateNextStep);
    private static readonly Lazy<ModuleDef> JoinModule = new(CreateJoin);
    private static readonly Lazy<ModuleDef> BorderModule = new(CreateBorder);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("Translation")
        {
            PinDocs = PinTexts.Of("Translation"),
            Title = "Address translation",
            Summary = "Lets a program use virtual addresses: looks up the frame first and goes to memory in the cycle after.",
            Doc = "A page is 729 trytes of a program, a frame 729 trytes of memory. With MAP on, the page guard names the frame for each page. This unit asks it, one cycle before every fetch, load and store, and puts the frame in the place of the page. The offset, the lowest six trits, stays as it is.\n\n"
                + "A word or an instruction can lie in two pages whose frames are far apart. Then OTHER keeps the second page and later its frame, the bus is asked twice, and SAVED keeps the first piece until the second is there. Between two instructions OTHER already holds the page of the PC, for the next fetch.\n\n"
                + "The addresses go back into registers that are there anyway: ADDRESS between Execute and Memory, and `held` in Fetch. So a program without MAP has not one gate more on its way to memory.",
        };
        b.ShareClock();
        b.BufferReset();
        Sig mapped = b.Input("MAPPED", 1, NetRole.Control, true);
        Sig check = b.Input("CHECK", 1, NetRole.Control, true);
        Sig addressNow = b.Input("ADDRESS", 18, NetRole.Address);
        Sig address = b.Gate(Gates.Buf, "address_amplifier", addressNow);
        Sig size = b.Input("SIZE", 1, NetRole.Control);
        Sig store = b.Input("STORE", 18);
        Sig pc = b.Gate(Gates.Buf, "pc_amplifier", b.Input("PC", 18, NetRole.Address));
        Sig quiet = b.Input("QUIET", 1, NetRole.Control, true);
        Sig refused = b.Input("REFUSED", 1, NetRole.Control, true);
        Sig frame = b.Input("FRAME", 12, NetRole.Address);
        Sig memoryWaits = b.Input("MEMORY_WAITS", 1, NetRole.Control, true);
        Sig instructionReady = b.Input("INSTR_READY", 1, NetRole.Control, true);
        Sig instruction = b.Input("INSTR", 27);
        Sig dataReady = b.Input("DATA_READY", 1, NetRole.Control, true);
        Sig loaded = b.Input("LOAD", 18);

        Sig isWord = b.Not("is_word", b.Gate(Gates.Nti, "is_tryte", size));
        Sig isLast = b.Add(BorderModule.Value, "data_border", ("OFFSET", address[0..OffsetWidth]))["LAST"];
        Sig splitsWord = b.And("splits_word", isWord, isLast, mapped);
        Sig splitsInstruction = b.Wire("splits_instruction", 1, NetRole.Control, true);
        ModuleInstance steps = b.Add(StepsModule.Value, "steps",
            ("MAPPED", mapped), ("CHECK", check), ("QUIET", quiet), ("REFUSED", refused), ("SPLITS_WORD", splitsWord), ("SPLITS_INSTR", splitsInstruction),
            ("MEMORY_WAITS", memoryWaits), ("INSTR_READY", instructionReady), ("DATA_READY", dataReady));
        Sig looks = steps["LOOKS"];
        Sig second = steps["SECOND"];
        Sig forData = steps["FOR_DATA"];
        Sig forFetch = steps["FOR_FETCH"];

        Sig other = b.Wire("other_page", 12, NetRole.Address);
        // This is on the way of every access to the page guard, so it may only depend on flip-flops. All but the first page of a word are asked for through OTHER.
        Sig who = b.Amplify("who_amplifiers", b.And("first_of_data", check, steps["FIRST"]), 4);
        Sig page = b.Pick("page", Sig.Concat([.. Enumerable.Range(0, 4).Select((int i) => Sig.Repeat(who[i], 3))]), other, addressNow[6..18]);
        Sig slowly = b.Gate(Gates.Buf, "page_amplifier", page);
        Sig following = b.Add(Wiring.Incrementer(12), "next_page", ("A", slowly))["S"];
        Sig found = b.Pick("page_or_frame", second, following, frame);
        Sig after = b.Pick("other_next", looks, address[6..18], found);
        b.Drive(other, b.Reg(OtherPath, b.Pick("or_page_of_pc", steps["ASKED"], pc[6..18], after), b.Not("may_change", steps["WAITS_FOR_READ"])));

        Sig mirrored = b.Gate(Gates.Sti, "other_end", address[0..OffsetWidth]);
        b.Output("PHYSICAL", Sig.Concat(b.Pick("offset", looks, mirrored, address[0..OffsetWidth]), b.Pick("frame", looks, other, frame)), NetRole.Address);
        b.Output("TRANSLATE", steps["TRANSLATE"], NetRole.Control, true);
        b.Output("FETCH_FROM", Sig.Concat(b.Pick("fetch_offset", second, pc[0..OffsetWidth], b.Const(-364, OffsetWidth)), frame), NetRole.Address);

        Sig saved = b.Wire("saved_piece", 18);
        ModuleInstance join = b.Add(JoinModule.Value, "join",
            ("OFFSET", pc[0..OffsetWidth]), ("SECOND", steps["SECOND_FETCH"]), ("INSTR", instruction), ("SAVED", saved));
        b.Drive(saved, b.Reg("saved", b.Pick("piece", forData, Sig.Concat(instruction[0..8], join["FORM"], instruction[9..18]), loaded), steps["SAVE"]));
        b.Drive(splitsInstruction, join["SPLITS"]);
        b.Output("INSTR_OUT", join["Q"]);
        b.Output("CROSSED", Sig.Concat(join["LOW"], b.Const(-121, 5), other), NetRole.Address);
        Sig secondData = b.Amplify("second_data_amplifiers", steps["SECOND_DATA"], 2);
        b.Output("LOAD_OUT", Sig.Concat(b.Pick("low_tryte", secondData[0], loaded[0..9], saved[0..9]), b.Pick("high_tryte", secondData[0], loaded[9..18], loaded[0..9])));
        b.Output("STORE_OUT", Sig.Concat(b.Pick("store_low", secondData[1], store[0..9], store[9..18]), store[9..18]));
        b.Output("SIZE_OUT", b.Pick("size_now", steps["PIECES"], size, b.Const(-1, 1)), NetRole.Control);

        b.Output("PAGE", page, NetRole.Address);
        b.Output("PAGE_FOR_TRAP", slowly, NetRole.Address);

        b.Output("LOOKS_FOR_DATA", steps["LOOKS_FOR_DATA"], NetRole.Control, true);
        b.Output("LOOKS_FOR_FETCH", steps["LOOKS_FOR_FETCH"], NetRole.Control, true);
        b.Output("LOOKS", looks, NetRole.Control, true);
        b.Output("ACCESSING", steps["ACCESSING"], NetRole.Control, true);
        b.Output("FOR_FETCH", forFetch, NetRole.Control, true);
        b.Output("SECOND_FETCH", steps["SECOND_FETCH"], NetRole.Control, true);
        b.Output("MAY_READ", steps["MAY_READ"], NetRole.Control, true);
        b.Output("STARTED", steps["STARTED"], NetRole.Control, true);
        b.Output("INSTR_READY_OUT", steps["INSTR_READY_OUT"], NetRole.Control, true);
        b.Output("DATA_READY_OUT", steps["DATA_READY_OUT"], NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateSteps()
    {
        ModuleBuilder b = new ModuleBuilder("TranslationSteps")
        {
            Title = "Steps of a translation",
            Summary = "Two flip-flops that say how far an access of a mapped program has come.",
            Doc = "ACCESSING is - while the page guard is asked and + while memory is. SECOND is + for the second page, or the second piece.\n\n"
                + "Data ask for both pages before anything is read or written: look, look, piece, piece. For an instruction only its first tryte tells how long it is, so the order is look, piece, look, piece. SWP goes through its pieces twice.\n\n"
                + "A refusal takes both back to -. So does the last piece. STARTED tells the pipeline control that HOLD has to wait a moment.",
        };
        b.ShareClock();
        Sig mapped = b.Input("MAPPED", 1, NetRole.Control, true);
        Sig check = b.Input("CHECK", 1, NetRole.Control, true);
        Sig quiet = b.Input("QUIET", 1, NetRole.Control, true);
        Sig refused = b.Input("REFUSED", 1, NetRole.Control, true);
        Sig splitsWord = b.Input("SPLITS_WORD", 1, NetRole.Control, true);
        Sig splitsInstruction = b.Input("SPLITS_INSTR", 1, NetRole.Control, true);
        Sig memoryWaits = b.Input("MEMORY_WAITS", 1, NetRole.Control, true);
        Sig instructionReady = b.Input("INSTR_READY", 1, NetRole.Control, true);
        Sig dataReady = b.Input("DATA_READY", 1, NetRole.Control, true);
        b.BufferReset();

        Sig accessing = b.Wire("accessing_now", 1, NetRole.Control, true);
        Sig secondNow = b.Wire("second_now", 1, NetRole.Control, true);
        // Straight from the flip-flop, because the page guard waits for it.
        b.Output("FIRST", b.Not("first_for_guard", secondNow));
        Sig second = b.Gate(Gates.Buf, "second_amplifier", secondNow);
        Sig looks = b.Not("looks", accessing);
        Sig first = b.Not("first", second);
        Sig forData = b.And("for_data", mapped, check);
        Sig forFetch = b.And("for_fetch", mapped, b.Not("no_data", check));
        Sig fetchLooks = b.And("fetch_looks", forFetch, looks, quiet);
        Sig dataLooks = b.And("data_looks", forData, looks);

        Sig pieces = b.And("pieces", forData, b.Or("in_two_pages", second, splitsWord));
        Sig firstPiece = b.And("first_piece", pieces, first);
        Sig lastReady = b.And("last_ready", dataReady, b.Not("no_more", firstPiece));
        Sig piece = b.And("piece_done", dataReady, accessing, pieces);
        Sig splits = b.And("splits", forFetch, first, splitsInstruction);
        Sig read = b.And("read_done", forFetch, accessing, instructionReady);

        ModuleInstance next = b.Add(NextStepModule.Value, "next",
            ("GOES_ON", b.And("goes_on", mapped, b.Not("not_refused", refused))), ("ACCESSING", accessing), ("SECOND", second), ("FOR_DATA", forData),
            ("FIRST_PIECE", firstPiece), ("PIECE_DONE", piece), ("MEMORY_WAITS", memoryWaits), ("FETCH_LOOKS", fetchLooks), ("READ_DONE", read), ("SPLITS", splits));
        b.Drive(accessing, b.Reg("accessing", next["NEXT_ACCESSING"], resetTo: -1));
        b.Drive(secondNow, b.Reg("second", next["NEXT_SECOND"], resetTo: -1));

        b.Output("LOOKS", looks);
        b.Output("ACCESSING", accessing);
        b.Output("SECOND", second);
        b.Output("FOR_DATA", forData);
        b.Output("FOR_FETCH", forFetch);
        b.Output("LOOKS_FOR_DATA", dataLooks);
        b.Output("LOOKS_FOR_FETCH", fetchLooks);

        b.Output("PIECES", pieces);
        b.Output("SECOND_DATA", b.And("second_data", forData, second));
        b.Output("SECOND_FETCH", b.And("second_fetch", forFetch, second));
        b.Output("TRANSLATE", b.Or("translate", b.And("first_look", dataLooks, first), piece));
        // OTHER changes after a question to the guard and after a piece. While Fetch or Memory waits it stays, and otherwise it follows the PC.
        Sig changes = b.Or("asked", b.And("fetch_first", fetchLooks, first), dataLooks, piece);
        b.Output("ASKED", changes);
        b.Output("WAITS_FOR_READ", b.And("waits_for_read", b.Not("no_change", changes), b.Or("under_way", accessing, second)));
        b.Output("SAVE", b.Or("save", b.And("save_read", read, first), b.And("save_piece", piece, first)));
        b.Output("MAY_READ", b.Or("may_read", b.Not("not_mapped", mapped), accessing));
        b.Output("STARTED", b.Or("started", accessing, second));
        b.Output("INSTR_READY_OUT", b.And("whole", instructionReady, b.Not("no_rest", splits)));
        b.Output("DATA_READY_OUT", lastReady);
        return b.Build();
    }

    private static ModuleDef CreateNextStep()
    {
        ModuleBuilder b = new ModuleBuilder("TranslationNext")
        {
            Title = "Next step",
            Summary = "Works out where the two flip-flops of the translation go.",
            Doc = "One half is for data: after the look at the first of two pages comes the second look, otherwise memory, and there the access stays until the Memory stage lets go. "
                + "The other half is for Fetch: a look, a read, and the same again when the instruction goes on in the next page. GOES_ON is - after a refusal, and both begin again.",
        };
        Sig goesOn = b.Input("GOES_ON", 1, NetRole.Control, true);
        Sig accessing = b.Input("ACCESSING", 1, NetRole.Control, true);
        Sig second = b.Input("SECOND", 1, NetRole.Control, true);
        Sig forData = b.Input("FOR_DATA", 1, NetRole.Control, true);
        Sig firstPiece = b.Input("FIRST_PIECE", 1, NetRole.Control, true);
        Sig pieceDone = b.Input("PIECE_DONE", 1, NetRole.Control, true);
        Sig dataAccess = b.Pick("data_access", accessing, b.Not("no_second_look", firstPiece), b.Input("MEMORY_WAITS", 1, NetRole.Control, true));
        Sig readDone = b.Input("READ_DONE", 1, NetRole.Control, true);
        Sig fetchAccess = b.Pick("fetch_access", accessing, b.Input("FETCH_LOOKS", 1, NetRole.Control, true), b.Not("not_read", readDone));
        Sig dataSecond = b.Pick("data_second", b.Or("moves", b.Not("looks", accessing), pieceDone), second, firstPiece);
        Sig fetchSecond = b.Pick("fetch_second", readDone, second, b.Input("SPLITS", 1, NetRole.Control, true));
        b.Output("NEXT_ACCESSING", b.And("next_accessing", goesOn, b.Pick("access", forData, fetchAccess, dataAccess)));
        b.Output("NEXT_SECOND", b.And("next_second", goesOn, b.Pick("is_second", forData, fetchSecond, dataSecond)));
        return b.Build();
    }

    private static ModuleDef CreateBorder()
    {
        ModuleBuilder b = new ModuleBuilder("PageBorder")
        {
            Title = "End of the page",
            Summary = "Says whether an address is one of the last two of its page.",
            Doc = "The last tryte of a page has the offset 364, which is six trits at +. The one before it differs in the lowest trit only: that one is 0. LAST and BEFORE are + for these two.",
        };
        Sig offset = b.Input("OFFSET", OffsetWidth, NetRole.Address);
        Sig plus = b.Gate(Gates.IsPlus, "plus", offset);
        Sig upper = b.And("upper", plus[1], plus[2], plus[3], plus[4], plus[5]);
        b.Output("LAST", b.And("last", upper, plus[0]), NetRole.Control, true);
        b.Output("BEFORE", b.And("before", upper, b.Gate(Gates.IsZero, "zero", offset[0])), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateJoin()
    {
        ModuleBuilder b = new ModuleBuilder("InstructionJoin")
        {
            Title = "Instruction in two pages",
            Summary = "Puts an instruction together whose trytes lie in two frames.",
            Doc = "One trit says which trytes to take: - all three as they were read, 0 two saved ones and one new one, + one saved one and two new ones. For the last two it is simply the lowest trit of the PC, because such an instruction begins at offset 363 or 364.\n\n"
                + "SPLITS is + when the first tryte says that the instruction goes on behind the page. LOW is the lowest trit of the address behind it; the other trits of that offset are always -.",
        };
        Sig offset = b.Input("OFFSET", OffsetWidth, NetRole.Address);
        Sig second = b.Input("SECOND", 1, NetRole.Control, true);
        Sig read = b.Input("INSTR", 27);
        Sig saved = b.Input("SAVED", 18);
        // The top trit of the first tryte is on the longest way of the processor, through the adder of the PC. One amplifier here is all it has to feed.
        Sig form = b.Gate(Gates.Buf, "form_amplifier", read[8]);
        b.Output("FORM", form);
        Sig fresh = Sig.Concat(read[0..8], form, read[9..27]);
        ModuleInstance border = b.Add(BorderModule.Value, "border", ("OFFSET", offset));
        Sig longer = b.Not("longer", b.Gate(Gates.Nti, "one_tryte", form));
        b.Output("SPLITS", b.Or("splits", b.And("last_goes_on", border["LAST"], longer), b.And("before_goes_on", border["BEFORE"], b.Gate(Gates.IsPlus, "three_trytes", form))), NetRole.Control, true);

        Sig where = b.Amplify("where_amplifiers", b.Pick("where", second, b.Const(-1, 1), offset[0]), 3);
        Sig tryte0 = b.Gate(Gates.Mux3, "tryte0", where[0], fresh[0..9], saved[0..9], saved[0..9]);
        Sig tryte1 = b.Gate(Gates.Mux3, "tryte1", where[1], fresh[9..18], saved[9..18], fresh[0..9]);
        Sig tryte2 = b.Gate(Gates.Mux3, "tryte2", where[2], fresh[18..27], fresh[0..9], fresh[9..18]);
        b.Output("Q", Sig.Concat(tryte0, tryte1, tryte2));
        b.Output("LOW", b.Pick("low", b.Gate(Gates.IsPlus, "from_last", offset[0]), b.Const(0, 1), saved[8]), NetRole.Address);
        return b.Build();
    }
}
