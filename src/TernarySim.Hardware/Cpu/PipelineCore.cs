using System.Collections.Concurrent;
using TernarySim.Circuits;
using TernarySim.Hardware.Datapath;

namespace TernarySim.Hardware.Cpu;

/// <summary>The five stages wired together.</summary>
internal static class PipelineCore
{
    private static readonly ConcurrentDictionary<(bool Fast, bool LargeGuard), ModuleDef> Cache = new();

    public static ModuleDef Build(bool fast, bool largeGuard = false)
    {
        return Cache.GetOrAdd((fast, largeGuard), Create);
    }

    private static ModuleDef Create((bool Fast, bool LargeGuard) kind)
    {
        (bool fast, bool largeGuard) = kind;
        ModuleBuilder b = new ModuleBuilder("Core" + (fast ? "Fast" : "") + (largeGuard ? "Guard" : ""))
        {
            PinDocs = PinTexts.Of("Core"),
            Title = "Processor core",
            Summary = "Five stages, four pipeline registers between them, and the units that keep them in step.",
            Doc = "Every instruction passes Fetch, Decode, Execute, Memory and Writeback once, one stage per cycle, so up to five instructions are in work at the same time. "
                + "Follow one from left to right: its address leaves Fetch, its fields are split in Decode, the ALU works in Execute, loads and stores happen in Memory and the result reaches the register file in Writeback.\n\n"
                + "The parts that are not stages deal with the trouble that overlapping causes: the hazard unit with values that are not ready, the predictor with jumps, the page guard with programs that reach for memory that is not theirs, the translation with virtual addresses, and the pipeline control with everything that has to wait.",
        };
        b.ShareClock(9);
        b.BufferReset();
        Sig instruction = b.Input("INSTR", 27);
        Sig instructionReady = b.Input("INSTR_READY", 1, NetRole.Control, true);
        Sig inFlight = b.Input("IN_FLIGHT", 1, NetRole.Control, true);
        Sig loadedData = b.Input("LOAD", 18);
        Sig dataReady = b.Input("DATA_READY", 1, NetRole.Control, true);
        Sig interruptRequest = b.Input("IRQ", 1, NetRole.Control, true);
        Sig interruptVector = b.Input("VEC", 4);
        Sig stop = b.Input("STOP", 1, NetRole.Control, true);
        Sig lent = b.Input("LENT", 1, NetRole.Control, true);
        Sig switches = b.Input("SWITCHES", 5, NetRole.Control);

        // Signals that run against the direction of the pipeline.
        Sig accept = Control(b, "accept");
        Sig loadDecode = Control(b, "load_decode");
        Sig run = Control(b, "run");
        Sig redirect = Control(b, "redirect");
        Sig predict = Control(b, "predict");
        Sig issue = Control(b, "issue");
        Sig takeInterrupt = Control(b, "take_interrupt");
        Sig moveExecute = Control(b, "move_execute");
        Sig moveMemory = Control(b, "move_memory");
        Sig returning = Control(b, "return");
        Sig target = b.Wire("jump_target", 18, NetRole.Address);
        Sig predictedTarget = b.Wire("predicted_target", 18, NetRole.Address);
        Sig memoryWaits = Control(b, "memory_waits");
        Sig loaded = b.Wire("loaded", 18);
        Sig writebackValue = b.Wire("writeback_value", 18);

        Sig mapped = Control(b, "mapped");
        LatePart translation = new LatePart(b, Translation.Module.Value, "translation");
        ModuleInstance fetch = b.Add(FetchStage.Build(fast), "fetch",
            ("MAPPED", mapped), ("TRANSLATED", translation["ACCESSING"]), ("LOOKS", translation["LOOKS_FOR_FETCH"]), ("PHYSICAL", translation["FETCH_FROM"]), ("SECOND", translation["SECOND_FETCH"]), ("CROSSED", translation["CROSSED"]),
            ("INSTR", instruction), ("READY", translation["INSTR_READY_OUT"]), ("IN_FLIGHT", inFlight), ("RUN", run), ("ACCEPT", accept),
            ("RETURN", returning), ("RETURN_TO", loaded), ("REDIRECT", redirect), ("TARGET", target), ("PREDICT", predict), ("PREDICTED", predictedTarget));

        ModuleInstance fd = b.Add(PipelineRegisters.FetchDecode.Value, "fetchDecode",
            ("LOAD", loadDecode), ("NEXT_VALID", fetch["VALID"]), ("NEXT_PC", fetch["PC"]), ("NEXT_NEXT", fetch["NEXT"]), ("NEXT_INSTR", translation["INSTR_OUT"]));

        ModuleInstance decode = b.Add(DecodeStage.Module.Value, "decode", ("INSTR", fd["INSTR"]));

        // The last two registers are placed early because their contents run back to the register file and the hazard unit.
        LatePart xm = new LatePart(b, PipelineRegisters.ExecuteMemory.Value, "executeMemory");
        LatePart mw = new LatePart(b, PipelineRegisters.MemoryWriteback.Value, "memoryWriteback");
        ModuleInstance registers = b.Add(RegisterFile.Build(), "registers",
            ("RA1", decode["SOURCE1"]), ("RA2", decode["SOURCE2"]),
            ("WE1", mw["WRITES_RD"]), ("WA1", mw["INSTR"][2..4]), ("WD1", writebackValue),
            ("WE2", mw["WRITES_BASE"]), ("WA2", mw["BASE"]), ("WD2", mw["RESULT"]));

        Sig learns = Control(b, "learns");
        Sig takenInExecute = Control(b, "taken");
        Sig issuedCounter = b.Wire("counter_in_execute", 1);
        Sig pcInExecute = b.Wire("pc_in_execute", 18, NetRole.Address);
        Sig predictionOn = Control(b, "prediction_on");
        Sig learnNow = b.And("learn_now", learns, moveExecute, predictionOn);
        ModuleInstance predictor = b.Add(Predictor.Build(fast), "predictor",
            ("ENABLE", predictionOn), ("JUMP", decode["JUMP"]), ("VIA_REGISTER", decode["VIA_REGISTER"]), ("DJNZ", decode["DJNZ"]), ("CC", fd["INSTR"][0..2]),
            ("INDEX", fd["PC"][0..3]), ("NEXT", fd["NEXT"]), ("OFFSET", decode["IMM"]),
            ("LEARN", learnNow), ("LEARN_INDEX", pcInExecute[0..3]), ("LEARN_OLD", issuedCounter), ("LEARN_TAKEN", takenInExecute));
        b.Drive(predictedTarget, predictor["TARGET"]);

        // An interrupt that wakes the processor from HLT finds Decode empty; then the PC itself is the return address.
        Sig returnPoint = b.Pick("return_point", fd["VALID"], fetch["PC"], fd["PC"]);
        List<(string Port, Sig Value)> issued =
        [
            ("LOAD", moveExecute), ("NEXT_VALID", issue), ("NEXT_PC", returnPoint), ("NEXT_NEXT", fd["NEXT"]), ("NEXT_INSTR", fd["INSTR"]),
            ("NEXT_A", registers["RD1"]), ("NEXT_B", registers["RD2"]), ("NEXT_IMM", decode["IMM"]),
            ("NEXT_SOURCE1", decode["SOURCE1"]), ("NEXT_SOURCE2", decode["SOURCE2"]),
            ("NEXT_PREDICTED", predictor["TAKE"]), ("NEXT_COUNTER", predictor["COUNTER"]), ("NEXT_IRQ", takeInterrupt), ("NEXT_VECTOR", interruptVector),
        ];
        foreach (ControlSignal signal in ControlTable.Signals.Where((ControlSignal s) => s.InExecute))
        {
            issued.Add(("NEXT_" + signal.Name, decode[signal.Name]));
        }
        ModuleInstance dx = b.Add(PipelineRegisters.DecodeExecute.Value, "decodeExecute", issued.ToArray());
        b.Drive(pcInExecute, dx["PC"]);
        b.Drive(issuedCounter, dx["COUNTER"]);

        Sig forwardingOn = Control(b, "forwarding_on");
        Sig loads = b.Gate(Gates.IsPlus, "x_loads", dx["ACCESS"]);
        ModuleInstance hazards = b.Add(Hazards.Module.Value, "hazards",
            ("FORWARDING", forwardingOn),
            ("SOURCE1", decode["SOURCE1"]), ("USES1", decode["USES1"]), ("SOURCE2", decode["SOURCE2"]), ("USES2", decode["USES2"]),
            ("X_LOADS", loads), ("X_SIZE", dx["SIZE"]),
            ("X_WRITES_RD", b.And("x_writes_rd", dx["VALID"], dx["WRITES_RD"])), ("X_RD", dx["INSTR"][2..4]),
            ("X_WRITES_BASE", b.And("x_writes_base", dx["VALID"], dx["WRITES_BASE"])), ("X_BASE", dx["SOURCE1"]),
            ("X_SOURCE1", dx["SOURCE1"]), ("X_USES1", dx["USES1"]), ("X_SOURCE2", dx["SOURCE2"]), ("X_USES2", dx["USES2"]),
            ("M_WRITES_RD", xm["WRITES_RD"]), ("M_RD", xm["INSTR"][2..4]), ("M_WRITES_BASE", xm["WRITES_BASE"]), ("M_BASE", xm["BASE"]),
            ("W_WRITES_RD", mw["WRITES_RD"]), ("W_RD", mw["INSTR"][2..4]), ("W_WRITES_BASE", mw["WRITES_BASE"]), ("W_BASE", mw["BASE"]));

        Sig refused = Control(b, "refused");
        Sig pageKnown = Control(b, "page_known");
        Sig guarded = Control(b, "guarded");
        Sig mapOn = Control(b, "map_on");
        Sig ordinary = Control(b, "ordinary");
        Sig flags = b.Wire("flags", 4, NetRole.Flag);
        Sig special = b.Wire("special_value", 18);
        Sig epc = b.Wire("epc", 18, NetRole.Address);
        Sig vectorBase = b.Wire("vector_base", 18, NetRole.Address);
        List<(string Port, Sig Value)> executeInputs =
        [
            ("VALID", dx["VALID"]), ("REFUSED", refused), ("FETCHING", translation["FOR_FETCH"]), ("MAP", mapOn), ("PAGE_KNOWN", pageKnown), ("GUARDED", guarded), ("ORDINARY", ordinary), ("IRQ", dx["IRQ"]), ("VECTOR", dx["VECTOR"]), ("CC", dx["INSTR"][0..2]), ("NEXT", dx["NEXT"]), ("IMM", dx["IMM"]), ("PREDICTED", dx["PREDICTED"]),
            ("A", dx["A"]), ("B", dx["B"]), ("S", flags[0]), ("C", flags[1]), ("SPECIAL", special), ("EPC", epc), ("IVEC", vectorBase), ("MEMORY_WAITS", memoryWaits),
            ("FORWARD_A", hazards["FORWARD1"]), ("FORWARD_B", hazards["FORWARD2"]), ("STEPPED_A", hazards["STEPPED1"]), ("STEPPED_B", hazards["STEPPED2"]),
            ("FROM_MEMORY", xm["RESULT"]), ("FROM_WRITEBACK", writebackValue), ("FROM_STEP", mw["RESULT"]),
            .. ExecuteStage.ControlInputs.Select((string n) => (n, dx[n])),
        ];
        ModuleInstance execute = b.Add(ExecuteStage.Build(fast), "execute", executeInputs.ToArray());
        b.Drive(target, execute["TARGET"]);
        b.Drive(learns, execute["LEARNS"]);
        b.Drive(takenInExecute, execute["TAKEN"]);
        xm.Connect(
            ("TRANSLATE", translation["TRANSLATE"]), ("PHYSICAL", translation["PHYSICAL"]),
            ("LOAD", moveMemory), ("NEXT_VALID", execute["COMPLETES"]), ("NEXT_PC", dx["PC"]), ("NEXT_INSTR", dx["INSTR"]),
            ("NEXT_RESULT", execute["RESULT_WORD"]), ("NEXT_ADDRESS", execute["ADDRESS"]), ("NEXT_STORE", execute["STORE"]),
            ("NEXT_ACCESS", execute["DO_ACCESS"]), ("NEXT_SWAP", b.And("x_swaps", loads, dx["USES2"])), ("NEXT_SIZE", dx["SIZE"]), ("NEXT_MEMORY", dx["MEMORY"]), ("NEXT_CHECK", execute["DO_CHECK"]),
            ("NEXT_WRITES_RD", execute["DO_WRITE_RD"]), ("NEXT_WRITES_BASE", execute["DO_WRITE_BASE"]), ("NEXT_BASE", dx["SOURCE1"]), ("NEXT_RET", execute["DO_RET"]));

        Sig commit = b.And("commit", execute["COMPLETES"], moveExecute);
        // Thirty selectors listen to the refusal here. They must not slow down the bus, which waits for it as well.
        Sig accused = b.Amplify("refused_amplifier", refused, 1);
        ModuleInstance system = b.Add(SpecialRegisters.Module.Value, "special",
            ("COMMIT", commit), ("TRAP", b.And("trap_now", execute["TRAP"], moveExecute)), ("TRAP_NUMBER", execute["TRAP_NUMBER"]), ("TRAP_AFTER", execute["TRAP_AFTER"]),
            ("TRAP_PAGE", b.Gate(Gates.Gate0, "trap_page", accused, translation["PAGE_FOR_TRAP"])),
            ("PC", b.Pick("culprit", accused, dx["PC"], b.Pick("refused_pc", translation["FOR_FETCH"], xm["PC"], fetch["PC"]))), ("NEXT", dx["NEXT"]), ("INDEX", dx["INSTR"][0..2]), ("DATA", execute["SECOND"]),
            ("MTS", dx["MTS"]), ("SEI", dx["SEI"]), ("RETI", dx["RETI"]), ("HALT", dx["HALT"]),
            ("SETS_FLAGS", execute["DO_FLAGS"]), ("NEW_S", execute["NEW_S"]), ("NEW_C", execute["NEW_C"]), ("SWITCHES", switches));
        b.Drive(flags, system["FLAGS"]);
        b.Drive(special, system["READ"]);
        b.Drive(epc, system["EPC"]);
        b.Drive(vectorBase, system["IVEC"]);
        b.Drive(forwardingOn, system["FORWARDING"]);
        b.Drive(predictionOn, system["PREDICTION"]);
        b.Drive(guarded, system["GUARDED"]);
        b.Drive(mapped, system["MAPPED"]);
        b.Drive(mapOn, system["MAP"]);
        b.Drive(ordinary, system["ORDINARY"]);

        ModuleInstance guard = b.Add(PageGuard.Module(largeGuard), "guard",
            ("CHECK", b.And("check_now", xm["CHECK"], translation["LOOKS"])), ("CHECK_FETCH", translation["LOOKS_FOR_FETCH"]), ("ACCESS", b.Pick("access_to_judge", b.And("swaps", xm["SWAP"], xm["CHECK"]), xm["ACCESS"], b.Const(-1, 1))), ("PAGE", translation["PAGE"]),
            ("WRITE_FRAME", system["WRITE_FRAME"]), ("NEW_FRAME", execute["SECOND"][0..12]), ("WRITE", system["WRITE_GUARD"]), ("NEW_RIGHT", execute["SECOND"][0]), ("NEW_PAGE", execute["SECOND"][6..18]));
        b.Drive(refused, guard["REFUSED_ANY"]);
        b.Drive(pageKnown, guard["KNOWN"]);

        ModuleInstance memory = b.Add(MemoryStage.Module.Value, "memory",
            ("ACCESS", xm["ACCESS"]), ("SWAP", xm["SWAP"]), ("WRITES_BASE", xm["WRITES_BASE"]), ("STORE", xm["STORE"]), ("RESULT", xm["RESULT"]), ("SIZE", xm["SIZE"]), ("RET", xm["RET"]), ("REFUSED", guard["REFUSED"]), ("LOOKS", translation["LOOKS_FOR_DATA"]), ("READY", translation["DATA_READY_OUT"]), ("DATA", translation["LOAD_OUT"]));
        b.Drive(loaded, memory["LOADED"]);
        b.Drive(memoryWaits, memory["WAITS"]);
        b.Drive(returning, memory["RETURN"]);
        Sig allowed = memory["ALLOWED"];
        mw.Connect(
            ("LOAD", moveMemory), ("NEXT_VALID", b.And("goes_on", xm["VALID"], allowed)), ("NEXT_PC", xm["PC"]), ("NEXT_INSTR", xm["INSTR"]),
            ("NEXT_RESULT", xm["RESULT"]), ("NEXT_LOADED", memory["LOADED"]), ("NEXT_IS_LOAD", memory["IS_LOAD"]),
            ("NEXT_WRITES_RD", b.And("writes_rd_after_all", xm["WRITES_RD"], allowed)), ("NEXT_WRITES_BASE", b.And("writes_base_after_all", xm["WRITES_BASE"], allowed)),
            ("NEXT_BASE", xm["BASE"]));

        ModuleInstance writeback = b.Add(WritebackStage.Module.Value, "writeback",
            ("VALID", mw["VALID"]), ("MOVES", moveMemory), ("RESULT", mw["RESULT"]), ("LOADED", mw["LOADED"]), ("IS_LOAD", mw["IS_LOAD"]));
        b.Drive(writebackValue, writeback["VALUE"]);

        ModuleInstance control = b.Add(PipelineControl.Module.Value, "control",
            ("MAPPED", mapped), ("STARTED", translation["STARTED"]), ("MAY_READ", translation["MAY_READ"]),
            ("D_VALID", fd["VALID"]), ("X_VALID", dx["VALID"]), ("M_VALID", xm["VALID"]), ("W_VALID", mw["VALID"]),
            ("HAZARD", hazards["STALL"]), ("X_BUSY", execute["BUSY"]), ("M_WAITS", memoryWaits), ("X_LEAVES", execute["LEAVES"]), ("M_RET", xm["RET"]),
            ("GUESS", predictor["TAKE"]), ("IN_FLIGHT", inFlight), ("PIPE", system["PIPE"]), ("ASLEEP", system["ASLEEP"]), ("STOP", stop), ("LENT", lent), ("D_HALT", decode["HALT"]),
            ("IRQ", interruptRequest), ("I", flags[2]), ("X_LIVE", execute["LIVE"]), ("X_SEI", dx["SEI"]), ("X_MTS", dx["MTS"]),
            ("X_ACCESS", dx["ACCESS"]), ("X_MEMORY", dx["MEMORY"]), ("M_ACCESS", xm["ACCESS"]), ("M_MEMORY", xm["MEMORY"]));
        translation.Connect(
            ("MAPPED", mapped), ("CHECK", xm["CHECK"]), ("ADDRESS", xm["ADDRESS"]), ("SIZE", xm["SIZE"]), ("STORE", xm["STORE"]), ("PC", fetch["PC"]), ("QUIET", control["QUIET"]),
            ("REFUSED", refused), ("FRAME", guard["FRAME"]), ("MEMORY_WAITS", memoryWaits), ("INSTR_READY", instructionReady), ("INSTR", instruction), ("DATA_READY", dataReady), ("LOAD", loadedData), ("IN_FLIGHT", b.Or("bus_is_taken", inFlight, lent)));
        b.Drive(accept, control["ACCEPT"]);
        b.Drive(loadDecode, control["LOAD_DECODE"]);
        b.Drive(run, control["RUN"]);
        b.Drive(redirect, control["REDIRECT"]);
        b.Drive(predict, control["PREDICT"]);
        b.Drive(issue, control["ISSUE"]);
        b.Drive(takeInterrupt, control["TAKE_IRQ"]);
        b.Drive(moveExecute, control["MOVE_EXECUTE"]);
        b.Drive(moveMemory, control["MOVE_MEMORY"]);

        b.Output("FETCH", fetch["READ"]);
        b.Output("FETCH_ADDRESS", fetch["ADDRESS"]);
        b.Output("ACCESS", memory["REQUEST"], NetRole.Control);
        // 2026-12-31: a word across two pages goes out only when the second page has been asked for.
        b.Output("ALLOWED", b.Gate(Gates.Nor2, "may_go_out", guard["REFUSED"], translation["ASKS_FIRST"]), NetRole.Control, true);
        b.Output("SIZE", translation["SIZE_OUT"]);
        b.Output("MEMORY", xm["MEMORY"]);
        b.Output("ADDRESS", xm["ADDRESS"]);
        b.Output("STORE", translation["STORE_OUT"]);
        b.Output("ICACHE", system["ICACHE"]);
        // SWP and a word across two pages go past the cache. What they write changes a cached copy, as every store does.
        b.Output("DCACHE", b.And("cache_answers", system["DCACHE"], b.Gate(Gates.Nor2, "ordinary_access", xm["SWAP"], translation["ACROSS"])));
        b.Output("CLEAR", system["CLEAR_CACHES"]);
        b.Output("STOPPED", control["STOPPED"]);
        b.Output("HALTED", system["ASLEEP"]);
        b.Output("MEMORY_WAITS", memoryWaits);
        b.Output("RETIRE", writeback["RETIRE"]);
        return b.Build();
    }

    private static Sig Control(ModuleBuilder b, string name)
    {
        return b.Wire(name, 1, NetRole.Control, true);
    }

    /// <summary>A part whose outputs are needed before its inputs exist.</summary>
    private sealed class LatePart
    {
        private readonly ModuleBuilder _builder;
        private readonly Dictionary<string, Sig> _inputs;
        private readonly ModuleInstance _part;

        public LatePart(ModuleBuilder builder, ModuleDef cell, string name)
        {
            _builder = builder;
            _inputs = cell.Ports
                .Where((PortDef p) => p.Direction == PortDirection.In && p.Name is not ("CLK" or "RST"))
                .ToDictionary((PortDef p) => p.Name, (PortDef p) => builder.Wire(p.Name.ToLowerInvariant(), p.Width, p.Role, p.Binary));
            _part = builder.Add(cell, name, _inputs.Select((KeyValuePair<string, Sig> i) => (i.Key, i.Value)).ToArray());
        }

        public Sig this[string output] => _part[output];

        public void Connect(params (string Port, Sig Value)[] sources)
        {
            foreach ((string port, Sig value) in sources)
            {
                _builder.Drive(_inputs[port], value);
            }
        }
    }
}
