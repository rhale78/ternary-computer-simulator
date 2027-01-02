using System.Collections.Concurrent;
using TernarySim.Circuits;
using TernarySim.Hardware.Datapath;

namespace TernarySim.Hardware.Cpu;

/// <summary>Stage 3: arithmetic, jumps and traps. An instruction that leaves this stage can no longer fail.</summary>
internal static class ExecuteStage
{
    private static readonly ConcurrentDictionary<bool, ModuleDef> Cache = new();
    private static readonly ConcurrentDictionary<bool, ModuleDef> BranchCache = new();
    private static readonly Lazy<ModuleDef> OperandsModule = new(CreateOperands);
    private static readonly Lazy<ModuleDef> TrapModule = new(CreateTrap);
    private static readonly Lazy<ModuleDef> PrivilegeModule = new(CreatePrivilege);
    private static readonly Lazy<ModuleDef> EffectsModule = new(CreateEffects);
    private static readonly Lazy<ModuleDef> ResultModule = new(CreateResult);

    /// <summary>Control signals of the pipeline register that this stage needs.</summary>
    private static readonly string[] Controls =
    [
        "ALU_OP", "OPERAND_B", "STEP", "RESULT", "SETS_FLAGS", "WRITES_RD", "WRITES_BASE", "ACCESS", "ADDRESS_A",
        "JUMP", "VIA_REGISTER", "CALL", "RET", "BR3", "DJNZ", "SET", "INT", "ILLEGAL", "RETI", "MTS", "HALT", "SEI", "MEMORY",
    ];

    public static IReadOnlyList<string> ControlInputs => Controls;

    public static ModuleDef Build(bool fast)
    {
        return Cache.GetOrAdd(fast, Create);
    }

    private static ModuleDef Create(bool fast)
    {
        ModuleBuilder b = new ModuleBuilder(fast ? "ExecuteStageFast" : "ExecuteStage")
        {
            PinDocs = PinTexts.Of("ExecuteStage"),
            Title = "Execute",
            Summary = "Computes results and addresses, settles jumps and raises traps.",
            Doc = "The operands arrive from Decode, but a newer value may still be on its way through Memory or Writeback; the operand selectors take the newest one. "
                + "The ALU then does double duty: it computes results, and it computes addresses for loads and stores.\n\n"
                + "MULW and DIVM have two results and need no memory. So the second one leaves on the wires for a value to store, and Memory passes it on as if it had been loaded.\n\n"
                + "Flags are written at the end of this stage and read by jumps in this stage, so a jump right behind a compare always sees the right flags.\n\n"
                + "Everything that can go wrong with an instruction goes wrong here: illegal codes, division by zero, instructions that a program is not allowed to use, and interrupts that took an instruction's place in Decode. "
                + "Older instructions are further on and finish normally, younger ones are thrown away. That is what makes traps precise.\n\n"
                + "Only the page guard speaks up later, when the address is in the Memory stage. That instruction is older than the one here, so REFUSED empties this stage and its trap goes first.",
        };
        Sig occupied = b.Input("VALID", 1, NetRole.Control, true);
        Sig refused = b.Input("REFUSED", 1, NetRole.Control, true);
        Sig pageKnown = b.Input("PAGE_KNOWN", 1, NetRole.Control, true);
        Sig guarded = b.Input("GUARDED", 1, NetRole.Control, true);
        Sig ordinary = b.Input("ORDINARY", 1, NetRole.Control, true);
        Sig valid = b.And("valid", occupied, b.Not("not_refused", refused));
        Sig interrupted = b.Input("IRQ", 1, NetRole.Control, true);
        Sig offered = b.Input("VECTOR", 4);
        Sig condition = b.Input("CC", 2, NetRole.Control);
        Sig next = b.Input("NEXT", 18, NetRole.Address);
        Sig immediate = b.Input("IMM", 18);
        Sig predicted = b.Input("PREDICTED", 1, NetRole.Control, true);
        Dictionary<string, Sig> control = new Dictionary<string, Sig>();
        foreach (string name in Controls)
        {
            ControlSignal signal = ControlTable.Signals.Single((ControlSignal s) => s.Name == name);
            control.Add(name, b.Input(name, signal.Width, NetRole.Control, signal.Binary));
        }
        Sig sign = b.Input("S", 1, NetRole.Flag);
        Sig carry = b.Input("C", 1, NetRole.Flag);
        Sig special = b.Input("SPECIAL", 18);
        Sig returnAddress = b.Input("EPC", 18, NetRole.Address);
        Sig vectorBase = b.Input("IVEC", 18, NetRole.Address);
        Sig memoryWaits = b.Input("MEMORY_WAITS", 1, NetRole.Control, true);

        ModuleInstance operands = b.Add(OperandsModule.Value, "operands",
            ("A", b.Input("A", 18)), ("B", b.Input("B", 18)), ("IMM", immediate), ("STEP", control["STEP"]), ("OPERAND_B", control["OPERAND_B"]),
            ("FORWARD_A", b.Input("FORWARD_A", 1, NetRole.Control)), ("FORWARD_B", b.Input("FORWARD_B", 1, NetRole.Control)),
            ("STEPPED_A", b.Input("STEPPED_A", 1, NetRole.Control, true)), ("STEPPED_B", b.Input("STEPPED_B", 1, NetRole.Control, true)),
            ("FROM_MEMORY", b.Input("FROM_MEMORY", 18)), ("FROM_WRITEBACK", b.Input("FROM_WRITEBACK", 18)), ("FROM_STEP", b.Input("FROM_STEP", 18)));

        Sig live = b.And("live", valid, b.Not("not_interrupted", interrupted));
        ModuleInstance alu = b.Add(Alu.Build(new AluOptions(fast)), "alu", ("OP", control["ALU_OP"]), ("A", operands["LEFT"]), ("B", operands["RIGHT"]), ("SIN", sign), ("CIN", carry));

        // The multiplier takes its operands in its first cycle, so it starts only when the values forwarded to it are final.
        Sig multiplies = b.And("multiplies", live, b.Gate(Gates.IsPlus, "wants_muldiv", control["RESULT"]));
        Sig start = b.And("start", multiplies, b.Not("memory_ready", memoryWaits));
        ModuleInstance muldiv = b.Add(MulDiv.Build(fast), "muldiv", ("START", start), ("OP", control["ALU_OP"]), ("A", operands["LEFT"]), ("B", operands["RIGHT"]));
        Sig busy = b.And("busy", multiplies, b.Not("not_done", muldiv["DONE"]));
        Sig zeroDivide = b.And("zero_divide", multiplies, muldiv["ZERODIV"]);

        Sig yes = b.Add(Conditions.Build(), "condition", ("CC", condition), ("S", sign), ("C", carry))["YES"];
        ModuleInstance branch = b.Add(BranchCache.GetOrAdd(fast, CreateBranch), "branch",
            ("NEXT", next), ("IMM", immediate), ("REGISTER", operands["SECOND"]), ("YES", yes), ("S", sign), ("COUNT_SIGN", alu["SUM_S"]), ("CC", condition),
            ("JUMP", control["JUMP"]), ("VIA_REGISTER", control["VIA_REGISTER"]), ("BR3", control["BR3"]), ("DJNZ", control["DJNZ"]), ("PREDICTED", predicted));
        Sig forbidden = b.Add(PrivilegeModule.Value, "privilege",
            ("ORDINARY", ordinary), ("HALT", control["HALT"]), ("RETI", control["RETI"]), ("SEI", control["SEI"]), ("MTS", control["MTS"]),
            ("ACCESS", control["ACCESS"]), ("MEMORY", control["MEMORY"]))["FORBIDDEN"];
        ModuleInstance trap = b.Add(TrapModule.Value, "trap",
            ("REFUSED", refused), ("PAGE_KNOWN", pageKnown), ("FETCHING", b.Input("FETCHING", 1, NetRole.Control, true)), ("FORBIDDEN", forbidden),
            ("VALID", valid), ("IRQ", interrupted), ("VECTOR", offered), ("INT", control["INT"]), ("NUMBER", immediate[0..4]),
            ("ILLEGAL", control["ILLEGAL"]), ("ZERO_DIVIDE", zeroDivide), ("IVEC", vectorBase));
        ModuleInstance effects = b.Add(EffectsModule.Value, "effects",
            ("LIVE", live), ("ILLEGAL", b.Or("not_an_option", control["ILLEGAL"], forbidden)), ("GUARDED", guarded), ("MEMORY", control["MEMORY"]), ("ZERO_DIVIDE", zeroDivide), ("BUSY", busy), ("YES", yes),
            ("CALL", control["CALL"]), ("RET", control["RET"]), ("RETI", control["RETI"]), ("HALT", control["HALT"]), ("MTS", control["MTS"]), ("INDEX", condition), ("MAP", b.Input("MAP", 1, NetRole.Control, true)),
            ("WRONG_GUESS", branch["WRONG"]), ("TRAP", trap["TRAP"]),
            ("ACCESS", control["ACCESS"]), ("WRITES_RD", control["WRITES_RD"]), ("WRITES_BASE", control["WRITES_BASE"]), ("SETS_FLAGS", control["SETS_FLAGS"]));
        ModuleInstance result = b.Add(ResultModule.Value, "result",
            ("RESULT", control["RESULT"]), ("SET", control["SET"]), ("YES", yes), ("SPECIAL", special),
            ("ALU", alu["Y"]), ("ALU_S", alu["S"]), ("ALU_C", alu["C"]), ("MULDIV", muldiv["Y"]), ("MULDIV_S", muldiv["S"]), ("MULDIV_C", muldiv["C"]));

        Sig afterTrapReturn = b.Pick("or_epc", b.And("returns", live, control["RETI"]), branch["TARGET"], returnAddress);
        b.Output("TARGET", b.Pick("target", trap["TRAP"], afterTrapReturn, trap["ADDRESS"]), NetRole.Address);
        b.Output("LEAVES", effects["LEAVES"]);
        b.Output("BUSY", busy);
        b.Output("LIVE", live);

        b.Output("RESULT_WORD", result["Y"]);
        b.Output("NEW_S", result["S"], NetRole.Flag);
        b.Output("NEW_C", result["C"], NetRole.Flag);
        b.Output("ADDRESS", b.Pick("address", control["ADDRESS_A"], alu["Y"], operands["LEFT"]), NetRole.Address);
        Sig pair = b.And("has_two_results", b.Gate(Gates.IsPlus, "from_muldiv", control["RESULT"]), control["WRITES_BASE"]);
        b.Output("STORE", b.Pick("store_or_other", pair, b.Pick("store", control["CALL"], operands["SECOND"], next), muldiv["OTHER"]));
        b.Output("SECOND", operands["SECOND"]);

        b.Output("COMPLETES", effects["COMPLETES"]);
        b.Output("DO_ACCESS", effects["DO_ACCESS"]);
        b.Output("DO_CHECK", effects["DO_CHECK"]);
        b.Output("DO_WRITE_RD", effects["DO_WRITE_RD"]);
        b.Output("DO_WRITE_BASE", effects["DO_WRITE_BASE"]);
        b.Output("DO_FLAGS", effects["DO_FLAGS"]);
        b.Output("DO_RET", effects["DO_RET"]);

        b.Output("TRAP", trap["TRAP"]);
        b.Output("TRAP_NUMBER", trap["NUMBER_OUT"]);
        b.Output("TRAP_AFTER", trap["AFTER"]);
        b.Output("TAKEN", branch["TAKEN"]);
        b.Output("LEARNS", b.And("learns", live, branch["CONDITIONAL"]), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateOperands()
    {
        ModuleBuilder b = new ModuleBuilder("OperandSelect")
        {
            PinDocs = PinTexts.Of("OperandSelect"),
            Title = "Operand selectors",
            Summary = "Gives each operand its newest value, then picks what goes into the ALU.",
            Doc = "The value read in Decode may be out of date by now, because an older instruction had not reached Writeback yet. One trit per operand says where the newest value is: "
                + "0 in the pipeline register, + in the Memory stage, - in the Writeback stage. That is exactly one three-way selector per trit.\n\n"
                + "Writeback holds two values, the main result and the stepped address of auto-step instructions; a two-way selector in front takes the right one.\n\n"
                + "Operand B then has three sources of its own: the register, the immediate or a small step constant.",
        };
        Sig a = b.Input("A", 18);
        Sig second = b.Input("B", 18);
        Sig immediate = b.Input("IMM", 18);
        Sig step = b.Input("STEP", 2);
        Sig choice = b.Input("OPERAND_B", 1, NetRole.Control);
        Sig forwardA = b.Input("FORWARD_A", 1, NetRole.Control);
        Sig forwardB = b.Input("FORWARD_B", 1, NetRole.Control);
        Sig steppedA = b.Input("STEPPED_A", 1, NetRole.Control, true);
        Sig steppedB = b.Input("STEPPED_B", 1, NetRole.Control, true);
        Sig fromMemory = b.Input("FROM_MEMORY", 18);
        Sig fromWriteback = b.Input("FROM_WRITEBACK", 18);
        Sig fromStep = b.Input("FROM_STEP", 18);
        Sig lateA = b.Pick("writeback_a", steppedA, fromWriteback, fromStep);
        Sig lateB = b.Pick("writeback_b", steppedB, fromWriteback, fromStep);
        Sig left = b.Gate(Gates.Mux3, "newest_a", forwardA, lateA, a, fromMemory);
        Sig newest = b.Gate(Gates.Mux3, "newest_b", forwardB, lateB, second, fromMemory);
        b.Output("LEFT", left);
        b.Output("SECOND", newest);
        b.Output("RIGHT", b.Gate(Gates.Mux3, "right", choice, newest, immediate, b.Widen(step, 18)));
        return b.Build();
    }

    private static ModuleDef CreateBranch(bool fast)
    {
        ModuleBuilder b = new ModuleBuilder(fast ? "BranchUnitFast" : "BranchUnit")
        {
            PinDocs = PinTexts.Of("BranchUnit"),
            Title = "Branch unit",
            Summary = "Decides whether a jump is taken, where to, and whether the guess was right.",
            Doc = "Targets are counted from the next instruction, so target = NEXT + offset. For BR3 the sign flag selects the offset: one trit chooses between the first tryte, nothing and the second tryte. "
                + "A binary machine needs two jumps for the same decision.\n\n"
                + "Fetch has already followed the predictor's guess. Only if the guess was wrong does the PC have to be corrected.",
        };
        Sig next = b.Input("NEXT", 18, NetRole.Address);
        Sig immediate = b.Input("IMM", 18);
        Sig register = b.Input("REGISTER", 18, NetRole.Address);
        Sig yes = b.Input("YES", 1, NetRole.Control, true);
        Sig sign = b.Input("S", 1, NetRole.Flag);
        Sig countSign = b.Input("COUNT_SIGN", 1, NetRole.Flag);
        Sig condition = b.Input("CC", 2, NetRole.Control);
        Sig jump = b.Input("JUMP", 1, NetRole.Control, true);
        Sig viaRegister = b.Input("VIA_REGISTER", 1, NetRole.Control, true);
        Sig threeWay = b.Input("BR3", 1, NetRole.Control, true);
        Sig countLoop = b.Input("DJNZ", 1, NetRole.Control, true);
        Sig predicted = b.Input("PREDICTED", 1, NetRole.Control, true);

        Sig zero = b.Const(0, 9);
        Sig threeWayLow = b.Gate(Gates.Mux3, "br3_offset", sign, immediate[0..9], zero, immediate[9..18]);
        Sig offsetLow = b.Pick("offset_low", threeWay, immediate[0..9], threeWayLow);
        Sig offsetHigh = b.Pick("offset_high", threeWay, immediate[9..18], zero);
        Sig relative = b.Add(Adders.Get(18, fast), "adder", ("A", next), ("B", Sig.Concat(offsetLow, offsetHigh)), ("CIN", b.Const(0, 1)))["S"];
        Sig target = b.Pick("where_to", viaRegister, relative, register);

        Sig jumps = b.And("jumps", jump, yes);
        Sig loops = b.And("loops", countLoop, b.Not("count_left", b.Gate(Gates.IsZero, "count_is_zero", countSign)));
        Sig splits = b.And("splits", threeWay, b.Not("not_equal", b.Gate(Gates.IsZero, "equal", sign)));
        Sig taken = b.Or("taken", jumps, loops, splits);
        Sig always = b.And("always", b.Gate(Gates.IsZero, "cc_low_zero", condition[0]), b.Gate(Gates.IsZero, "cc_high_zero", condition[1]));
        Sig conditionalJump = b.Gate(Gates.And3, "conditional_jump", jump, b.Not("has_offset", viaRegister), b.Not("has_condition", always));
        b.Output("TAKEN", taken);
        b.Output("WRONG", b.Gate(Gates.Xor2, "wrong", taken, predicted));
        b.Output("TARGET", b.Pick("target", taken, next, target), NetRole.Address);
        b.Output("CONDITIONAL", b.Or("conditional", conditionalJump, countLoop));
        return b.Build();
    }

    private static ModuleDef CreatePrivilege()
    {
        ModuleBuilder b = new ModuleBuilder("PrivilegeCheck")
        {
            PinDocs = PinTexts.Of("PrivilegeCheck"),
            Title = "Privilege check",
            Summary = "Finds instructions that belong to the kernel.",
            Doc = "HLT, RETI, EI and DI, MTS, IN and OUT can stop the machine or take it over. An ordinary program that tries one of them ends in trap -3 instead. "
                + "The kernel and trusted programs may use them all.",
        };
        Sig ordinary = b.Input("ORDINARY", 1, NetRole.Control, true);
        Sig halt = b.Input("HALT", 1, NetRole.Control, true);
        Sig trapReturn = b.Input("RETI", 1, NetRole.Control, true);
        Sig switches = b.Input("SEI", 1, NetRole.Control, true);
        Sig writesSpecial = b.Input("MTS", 1, NetRole.Control, true);
        Sig access = b.Input("ACCESS", 1, NetRole.Control);
        Sig memory = b.Input("MEMORY", 1, NetRole.Control, true);
        Sig port = b.Gate(Gates.Nor2, "uses_port", b.Gate(Gates.IsZero, "no_access", access), memory);
        b.Output("FORBIDDEN", b.And("forbidden", ordinary, b.Or("belongs_to_kernel", halt, trapReturn, switches, writesSpecial, port)), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateTrap()
    {
        ModuleBuilder b = new ModuleBuilder("TrapUnit")
        {
            PinDocs = PinTexts.Of("TrapUnit"),
            Title = "Trap unit",
            Summary = "Collects the reasons for a trap and forms the address of the handler.",
            Doc = "The handler for vector n starts at IVEC + 9n. The low six trits of IVEC are always 0 and 9n fits into trits 2 to 5, so nothing has to be added: "
                + "the four trits of n are simply wired in between. The largest vector, 40, is the number with four + trits.\n\n"
                + "REFUSED belongs to the instruction before the one in Execute and wins over everything else: -4 if the page guard does not know the page, -5 if it is only for reading. With FETCHING it was the page of the next instruction of a mapped program that is not known: -6.",
        };
        Sig valid = b.Input("VALID", 1, NetRole.Control, true);
        Sig interrupted = b.Input("IRQ", 1, NetRole.Control, true);
        Sig offered = b.Input("VECTOR", 4);
        Sig software = b.Input("INT", 1, NetRole.Control, true);
        Sig number = b.Input("NUMBER", 4);
        Sig illegal = b.Input("ILLEGAL", 1, NetRole.Control, true);
        Sig zeroDivide = b.Input("ZERO_DIVIDE", 1, NetRole.Control, true);
        Sig vectorBase = b.Input("IVEC", 18, NetRole.Address);
        Sig forbidden = b.Input("FORBIDDEN", 1, NetRole.Control, true);
        Sig refused = b.Input("REFUSED", 1, NetRole.Control, true);
        Sig pageKnown = b.Input("PAGE_KNOWN", 1, NetRole.Control, true);
        Sig fault = b.Pick("or_forbidden", forbidden, b.Pick("fault_number", zeroDivide, b.Const(-1, 4), b.Const(-2, 4)), b.Const(-3, 4));
        Sig own = b.Pick("own_number", software, fault, number);
        Sig newer = b.Pick("or_offered", interrupted, own, offered);
        Sig pageNumber = b.Pick("page_number", pageKnown, b.Const(-4, 4), b.Const(-5, 4));
        Sig vector = b.Pick("number", refused, newer, b.Pick("or_fetch", b.Input("FETCHING", 1, NetRole.Control, true), pageNumber, b.Const(-6, 4)));
        b.Output("TRAP", b.Or("trap", refused, b.And("trap_here", valid, b.Or("reason", interrupted, software, illegal, zeroDivide, forbidden))), NetRole.Control, true);
        b.Output("NUMBER_OUT", vector);
        b.Output("AFTER", b.And("after", software, b.Gate(Gates.Nor2, "nothing_else", interrupted, refused)), NetRole.Control, true);
        b.Output("ADDRESS", Sig.Concat(b.Const(0, 2), vector, vectorBase[6..18]), NetRole.Address);
        return b.Build();
    }

    private static ModuleDef CreateEffects()
    {
        ModuleBuilder b = new ModuleBuilder("EffectGate")
        {
            PinDocs = PinTexts.Of("EffectGate"),
            Title = "Effect switches",
            Summary = "Lets an instruction change the machine only if it really runs to the end.",
            Doc = "The control signals say what an instruction would do. Here they are switched off if the slot is a bubble, if the instruction traps, "
                + "if the multiplier is still busy, or if a CALL or RET finds its condition false. DO_CHECK asks the page guard to look at the memory access.\n\n"
                + "LEAVES means that the instructions behind this one were fetched for nothing: after a wrong guess, a RET, a trap or a return from one, HLT, "
                + "and after writing CFG, so that what follows is fetched again under the new settings. With MAP on that is true of FLAGS as well, because the mode decides whether addresses are virtual.",
        };
        Sig live = b.Input("LIVE", 1, NetRole.Control, true);
        Sig illegal = b.Input("ILLEGAL", 1, NetRole.Control, true);
        Sig zeroDivide = b.Input("ZERO_DIVIDE", 1, NetRole.Control, true);
        Sig busy = b.Input("BUSY", 1, NetRole.Control, true);
        Sig yes = b.Input("YES", 1, NetRole.Control, true);
        Sig call = b.Input("CALL", 1, NetRole.Control, true);
        Sig ret = b.Input("RET", 1, NetRole.Control, true);
        Sig trapReturn = b.Input("RETI", 1, NetRole.Control, true);
        Sig halt = b.Input("HALT", 1, NetRole.Control, true);
        Sig writesSpecial = b.Input("MTS", 1, NetRole.Control, true);
        Sig index = b.Input("INDEX", 2, NetRole.Address);
        Sig wrongGuess = b.Input("WRONG_GUESS", 1, NetRole.Control, true);
        Sig trap = b.Input("TRAP", 1, NetRole.Control, true);
        Sig guarded = b.Input("GUARDED", 1, NetRole.Control, true);
        Sig memory = b.Input("MEMORY", 1, NetRole.Control, true);
        Sig access = b.Input("ACCESS", 1, NetRole.Control);
        Sig writesRd = b.Input("WRITES_RD", 1, NetRole.Control, true);
        Sig writesBase = b.Input("WRITES_BASE", 1, NetRole.Control, true);
        Sig setsFlags = b.Input("SETS_FLAGS", 1, NetRole.Control, true);

        Sig completes = b.And("completes", live, b.Not("legal", illegal), b.Not("no_zero_divide", zeroDivide), b.Not("finished", busy));
        Sig refused = b.And("refused", b.Or("uses_stack", call, ret), b.Not("condition_fails", yes));
        Sig acts = b.And("acts", completes, b.Not("not_refused", refused));
        Sig isCfg = b.And("is_cfg", b.Gate(Gates.IsPlus, "index_low", index[0]), b.Gate(Gates.IsPlus, "index_high", index[1]));
        Sig isMode = b.And("is_mode", b.Input("MAP", 1, NetRole.Control, true), b.Gate(Gates.IsZero, "low_zero", index[0]), b.Gate(Gates.IsZero, "high_zero", index[1]));
        Sig configures = b.And("configures", writesSpecial, b.Or("changes_rules", isCfg, isMode));
        Sig returns = b.And("returns", ret, yes);
        Sig moves = b.Or("moves", wrongGuess, returns, trapReturn, halt, configures);
        b.Output("COMPLETES", completes);
        b.Output("DO_ACCESS", b.Gate(Gates.Gate0, "do_access", acts, access), NetRole.Control);
        b.Output("DO_CHECK", b.And("do_check", acts, guarded, memory, b.Not("has_access", b.Gate(Gates.IsZero, "no_access", access))));
        b.Output("DO_WRITE_RD", b.And("do_write_rd", completes, writesRd));
        b.Output("DO_WRITE_BASE", b.And("do_write_base", acts, writesBase));
        b.Output("DO_FLAGS", b.And("do_flags", completes, setsFlags));
        b.Output("DO_RET", b.And("do_ret", acts, ret));
        b.Output("LEAVES", b.Or("leaves", trap, b.And("live_moves", live, moves)));
        return b.Build();
    }

    private static ModuleDef CreateResult()
    {
        ModuleBuilder b = new ModuleBuilder("ResultSelect")
        {
            PinDocs = PinTexts.Of("ResultSelect"),
            Title = "Result selector",
            Summary = "Picks the value for the destination register and the new flags.",
            Doc = "One trit chooses between the ALU, the multiplier and a special register. SET shares the last path: a condition that holds becomes 1, one that fails becomes 0.",
        };
        Sig choice = b.Input("RESULT", 1, NetRole.Control);
        Sig set = b.Input("SET", 1, NetRole.Control, true);
        Sig yes = b.Input("YES", 1, NetRole.Control, true);
        Sig special = b.Input("SPECIAL", 18);
        Sig alu = b.Input("ALU", 18);
        Sig aluSign = b.Input("ALU_S", 1, NetRole.Flag);
        Sig aluCarry = b.Input("ALU_C", 1, NetRole.Flag);
        Sig product = b.Input("MULDIV", 18);
        Sig productSign = b.Input("MULDIV_S", 1, NetRole.Flag);
        Sig productCarry = b.Input("MULDIV_C", 1, NetRole.Flag);
        Sig one = b.Gate(Gates.Max, "one_or_zero", yes, b.Const(0, 1));
        Sig other = b.Pick("special_or_set", set, special, b.Widen(one, 18));
        b.Output("Y", b.Gate(Gates.Mux3, "result", choice, other, alu, product), NetRole.Data);
        b.Output("S", b.Gate(Gates.Mux3, "new_s", choice, aluSign, aluSign, productSign), NetRole.Flag);
        b.Output("C", b.Gate(Gates.Mux3, "new_c", choice, aluCarry, aluCarry, productCarry), NetRole.Flag);
        return b.Build();
    }
}
