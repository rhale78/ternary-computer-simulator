using TernarySim.Circuits;

namespace TernarySim.Hardware.Cpu;

/// <summary>Flags and system registers, with everything a trap does to them.</summary>
internal static class SpecialRegisters
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    private static readonly Lazy<ModuleDef> FlagsModule = new(CreateFlags);
    private static readonly Lazy<ModuleDef> SelectModule = new(CreateSelect);
    private static readonly Lazy<ModuleDef> ReadModule = new(CreateRead);
    private static readonly Lazy<ModuleDef> VectorBaseModule = new(CreateVectorBase);
    private static readonly Lazy<ModuleDef> CauseModule = new(CreateCause);
    private static readonly Lazy<ModuleDef> CycleModule = new(CreateCycles);

    private static readonly Lazy<ModuleDef> FeaturesModule = new(CreateFeatures);
    private static readonly string[] Features = ["PIPE", "FORWARDING", "PREDICTION", "ICACHE", "DCACHE", "GUARDED", "MAPPED", "MAP"];

    /// <summary>Index -4 to 4 of the special registers that MTS can write.</summary>
    private static readonly string[] Names = ["SCR1", "SCR0", "CAUSE", "CYC", "FLAGS", "EPC", "EFL", "IVEC", "CFG"];

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("SpecialRegisters")
        {
            PinDocs = PinTexts.Of("SpecialRegisters"),
            Title = "Special registers",
            Summary = "The flags, the trap registers, the feature switches and the cycle counter.",
            Doc = "They all change at the end of Execute, in program order, so the next instruction sees the new values without any forwarding.\n\n"
                + "A trap writes four of them at once: EPC gets the return address, EFL the flags, CAUSE the vector number, and two of the flags go to -: I, so that the handler is not interrupted, and the mode, so that it may do everything. RETI puts PC and flags back.\n\n"
                + "After a page fault CAUSE also names the page. Writing to CAUSE does not change it: that is how the kernel tells the page guard which page to let through. Writing to CYC gives the guard the frame for that page.\n\n"
                + "ASLEEP is set by HLT and cleared by the next trap.",
        };
        b.ShareClock();
        Sig commit = b.Input("COMMIT", 1, NetRole.Control, true);
        Sig trap = b.Input("TRAP", 1, NetRole.Control, true);
        Sig cause = b.Input("TRAP_NUMBER", 4);
        Sig causePage = b.Input("TRAP_PAGE", 12, NetRole.Address);
        Sig trapAfter = b.Input("TRAP_AFTER", 1, NetRole.Control, true);
        Sig pc = b.Input("PC", 18, NetRole.Address);
        Sig next = b.Input("NEXT", 18, NetRole.Address);
        Sig index = b.Input("INDEX", 2, NetRole.Address);
        Sig data = b.Input("DATA", 18);
        Sig writesSpecial = b.Input("MTS", 1, NetRole.Control, true);
        Sig switches = b.Input("SEI", 1, NetRole.Control, true);
        Sig trapReturn = b.Input("RETI", 1, NetRole.Control, true);
        Sig halt = b.Input("HALT", 1, NetRole.Control, true);
        Sig setsFlags = b.Input("SETS_FLAGS", 1, NetRole.Control, true);
        Sig newSign = b.Input("NEW_S", 1, NetRole.Flag);
        Sig newCarry = b.Input("NEW_C", 1, NetRole.Flag);
        Sig boardSwitches = b.Input("SWITCHES", 5, NetRole.Control);

        b.BufferReset();
        Sig write = b.And("write", commit, writesSpecial);
        ModuleInstance select = b.Add(SelectModule.Value, "select", ("INDEX", index), ("WRITE", write));
        Sig saved = b.Wire("saved_flags", 4, NetRole.Flag);
        ModuleInstance flags = b.Add(FlagsModule.Value, "flags",
            ("SETS_FLAGS", b.And("result_flags", commit, setsFlags)), ("NEW_S", newSign), ("NEW_C", newCarry),
            ("WRITE", select["FLAGS"]), ("DATA", data[0..4]), ("RESTORE", b.And("restore", commit, trapReturn)), ("SAVED", saved),
            ("SWITCH", b.And("switch", commit, switches)), ("LEVEL", index[0]), ("TRAP", trap));

        Sig returnAddress = b.Pick("return_address", trapAfter, pc, next);
        Sig epc = b.Reg("epc", b.Pick("epc_next", trap, data, returnAddress), b.Or("epc_load", trap, select["EPC"]), resetTo: 0);
        b.Drive(saved, b.Reg("efl", b.Pick("efl_next", trap, data[0..4], flags["Q"]), b.Or("efl_load", trap, select["EFL"]), resetTo: 0));
        Sig vectorBase = b.Add(VectorBaseModule.Value, "ivec", ("D", data), ("EN", select["IVEC"]))["Q"];
        Sig causeNow = b.Add(CauseModule.Value, "cause", ("NUMBER", cause), ("PAGE", causePage), ("EN", trap))["Q"];
        Sig scratch0 = b.Reg("scr0", data, select["SCR0"], resetTo: 0);
        Sig scratch1 = b.Reg("scr1", data, select["SCR1"], resetTo: 0);
        Sig cycles = b.Add(CycleModule.Value, "cyc")["Q"];
        Sig configuration = b.Reg("cfg", b.Pick("cfg_next", b.Reset, data[0..7], Sig.Concat(boardSwitches, b.Const(0, 2))), b.Or("cfg_load", b.Reset, select["CFG"]));
        Sig sleeps = b.And("falls_asleep", commit, halt);
        Sig asleep = b.Reg("asleep", sleeps, b.Or("asleep_load", sleeps, trap), resetTo: -1);

        b.Output("READ", b.Add(ReadModule.Value, "read",
            ("INDEX", index), ("SCR1", scratch1), ("SCR0", scratch0), ("CAUSE", causeNow), ("CYC", cycles), ("FLAGS", flags["Q"]),
            ("EPC", epc), ("EFL", saved), ("IVEC", vectorBase), ("CFG", configuration))["Y"]);
        b.Output("FLAGS", flags["Q"], NetRole.Flag);
        b.Output("EPC", epc, NetRole.Address);
        b.Output("IVEC", vectorBase, NetRole.Address);
        ModuleInstance features = b.Add(FeaturesModule.Value, "features", ("CFG", configuration), ("MODE", flags["Q"][3]));
        foreach (string name in Features)
        {
            b.Output(name, features[name], NetRole.Control, true);
        }
        b.Output("WRITE_FRAME", select["CYC"], NetRole.Control, true);
        b.Output("ORDINARY", b.Gate(Gates.IsPlus, "ordinary", flags["Q"][3]), NetRole.Control, true);
        b.Output("WRITE_GUARD", select["CAUSE"], NetRole.Control, true);
        b.Output("CLEAR_CACHES", b.And("clear_caches", select["CFG"], b.Gate(Gates.IsPlus, "asks_to_clear", data[8])));
        b.Output("ASLEEP", asleep, NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateFeatures()
    {
        ModuleBuilder b = new ModuleBuilder("FeatureLines")
        {
            Title = "Feature lines",
            Summary = "What the switches in CFG mean for the program that is running.",
            Doc = "The first five are on for everybody. The page guard and the translation are not for the kernel, whose mode is -: it uses the addresses of memory and may go everywhere.\n\n"
                + "MAPPED turns the checks of the page guard on as well, whatever GUARD says, because the frames are in there. It also turns PIPE off: a mapped program has one instruction in the pipeline at a time.",
        };
        Sig configuration = b.Input("CFG", 7, NetRole.Control);
        // Kernel mode looks at no page. Programs of both other modes have to show theirs.
        Sig limited = b.Not("not_kernel", b.Gate(Gates.Nti, "is_kernel", b.Input("MODE", 1, NetRole.Flag)));
        Sig on = b.Gate(Gates.IsPlus, "on", configuration);
        Sig mapped = b.And("mapped", limited, on[6]);
        b.Output("PIPE", b.And("pipe_now", on[0], b.Not("not_mapped", mapped)));
        for (int i = 1; i < 5; i++)
        {
            b.Output(Features[i], on[i], NetRole.Control, true);
        }
        b.Output("GUARDED", b.Or("guarded", mapped, b.And("checked", limited, on[5])));
        b.Output("MAPPED", mapped);
        b.Output("MAP", on[6], NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateFlags()
    {
        ModuleBuilder b = new ModuleBuilder("FlagRegister")
        {
            Title = "Flags",
            Summary = "S, C, I and the mode: sign of the last result, its carry, whether interrupts are allowed, and who is running.",
            Doc = "S is one trit that holds less than, equal or greater. Binary processors spread the same knowledge over a zero, a sign and an overflow flag.\n\n"
                + "The mode is one trit as well: - is the kernel, which may do everything, 0 a trusted program, which may use ports and switch interrupts, and + an ordinary program, which may do neither.",
        };
        Sig setsFlags = b.Input("SETS_FLAGS", 1, NetRole.Control, true);
        Sig newSign = b.Input("NEW_S", 1, NetRole.Flag);
        Sig newCarry = b.Input("NEW_C", 1, NetRole.Flag);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig data = b.Input("DATA", 4);
        Sig restore = b.Input("RESTORE", 1, NetRole.Control, true);
        Sig saved = b.Input("SAVED", 4, NetRole.Flag);
        Sig switches = b.Input("SWITCH", 1, NetRole.Control, true);
        Sig level = b.Input("LEVEL");
        Sig trap = b.Input("TRAP", 1, NetRole.Control, true);
        Sig replaced = b.Pick("replacement", restore, data, saved);
        Sig replace = b.Or("replace", write, restore);
        Sig load = b.Or("load", replace, setsFlags);
        Sig sign = b.Reg("s", b.Pick("s_next", replace, newSign, replaced[0]), load, resetTo: 0);
        Sig carry = b.Reg("c", b.Pick("c_next", replace, newCarry, replaced[1]), load, resetTo: 0);
        Sig switched = b.Pick("i_replaced", replace, level, replaced[2]);
        Sig enabled = b.Reg("i", b.Pick("i_next", trap, switched, b.Const(-1, 1)), b.Or("i_load", replace, switches, trap), resetTo: -1);
        Sig mode = b.Reg("mode", b.Pick("mode_next", trap, replaced[3], b.Const(-1, 1)), b.Or("mode_load", replace, trap), resetTo: -1);
        b.Output("Q", Sig.Concat(sign, carry, enabled, mode), NetRole.Flag, false);
        return b.Build();
    }

    private static ModuleDef CreateSelect()
    {
        ModuleBuilder b = new ModuleBuilder("SpecialSelect")
        {
            Title = "Special register select",
            Summary = "Raises the load line of the special register that MTS names.",
            Doc = "Three detectors look at each of the two index trits, and every special register combines one detector from each side with the write signal. CAUSE and CYC can only be read. Their lines go to the page guard, for a new page and for its frame.",
        };
        Sig index = b.Input("INDEX", 2, NetRole.Address);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        GateDef[] detectors = [Gates.Nti, Gates.IsZero, Gates.IsPlus];
        Sig[] low = detectors.Select((GateDef g, int i) => b.Gate(g, "low" + i, index[0])).ToArray();
        Sig[] high = detectors.Select((GateDef g, int i) => b.Gate(g, "high" + i, index[1])).ToArray();
        for (int i = 0; i < Names.Length; i++)
        {
            b.Output(Names[i], b.And(Names[i].ToLowerInvariant(), write, low[i % 3], high[i / 3]), NetRole.Control, true);
        }
        return b.Build();
    }

    private static ModuleDef CreateRead()
    {
        ModuleBuilder b = new ModuleBuilder("SpecialRead")
        {
            Title = "Special register read",
            Summary = "Selects one of nine special registers for MFS.",
            Doc = "Two levels of three-way selectors. Registers shorter than a word are filled up with zeros.",
        };
        Sig index = b.Input("INDEX", 2, NetRole.Address);
        int[] widths = [18, 18, 18, 18, 4, 18, 4, 18, 7];
        Sig[] words = Names.Select((string n, int i) => b.Widen(b.Input(n, widths[i]), 18)).ToArray();
        Sig[] rows = new Sig[3];
        for (int i = 0; i < 3; i++)
        {
            rows[i] = b.Gate(Gates.Mux3, "row" + i, index[0], words[3 * i], words[(3 * i) + 1], words[(3 * i) + 2]);
        }
        b.Output("Y", b.Gate(Gates.Mux3, "read", index[1], rows[0], rows[1], rows[2]));
        return b.Build();
    }

    private static ModuleDef CreateVectorBase()
    {
        ModuleBuilder b = new ModuleBuilder("VectorBase")
        {
            Title = "Vector base",
            Summary = "Where the table of trap handlers starts.",
            Doc = "Only the upper twelve trits exist. The lower six are wired to 0, which keeps the table on a multiple of 729 and lets the trap unit insert the vector number without an adder.",
        };
        Sig next = b.Input("D", 18, NetRole.Address);
        Sig load = b.Input("EN", 1, NetRole.Control, true);
        Sig high = b.Reg("high", next[6..18], load, resetTo: 0);
        b.Output("Q", Sig.Concat(b.Const(0, 6), high), NetRole.Address);
        return b.Build();
    }

    private static ModuleDef CreateCause()
    {
        ModuleBuilder b = new ModuleBuilder("CauseRegister")
        {
            Title = "Cause",
            Summary = "Why the last trap was taken.",
            Doc = "The lowest four trits are the vector number. After a page fault the upper twelve are the page that was refused, in the same places as in an address. The two trits between them are always 0.",
        };
        Sig number = b.Input("NUMBER", 4);
        Sig page = b.Input("PAGE", 12, NetRole.Address);
        Sig load = b.Input("EN", 1, NetRole.Control, true);
        Sig low = b.Reg("number", number, load, resetTo: 0);
        b.Output("Q", Sig.Concat(low, b.Const(0, 2), b.Reg("page", page, load, resetTo: 0)));
        return b.Build();
    }

    private static ModuleDef CreateCycles()
    {
        ModuleBuilder b = new ModuleBuilder("CycleCounter")
        {
            Title = "Cycle counter",
            Summary = "Counts clock cycles.",
            Doc = "A register and an adder that always adds one. After 193,710,244 it continues at -193,710,244.",
        };
        Sig count = b.Wire("count", 18);
        b.Drive(count, b.Reg("value", b.Add(Wiring.Incrementer(18), "add_one", ("A", count))["S"], resetTo: 0));
        b.Output("Q", count);
        return b.Build();
    }
}
