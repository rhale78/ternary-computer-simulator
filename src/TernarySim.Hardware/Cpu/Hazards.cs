using TernarySim.Circuits;

namespace TernarySim.Hardware.Cpu;

/// <summary>Watches for instructions that need a register an older instruction has not written yet.</summary>
internal static class Hazards
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    private static readonly Lazy<ModuleDef> MatchModule = new(CreateMatch);
    private static readonly Lazy<ModuleDef> WaitModule = new(CreateWait);
    private static readonly Lazy<ModuleDef> ForwardModule = new(CreateForward);

    /// <summary>Who writes what in one stage: X, M or W.</summary>
    private sealed record Writer(Sig WritesRd, Sig Rd, Sig WritesBase, Sig Base);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("HazardUnit")
        {
            PinDocs = PinTexts.Of("HazardUnit"),
            Title = "Hazard unit",
            Summary = "Makes Decode wait, or tells Execute where to find a value that is not in the register file yet.",
            Doc = "A register is written three stages after it is computed. In between, the register file holds the old value. There are two ways out.\n\n"
                + "**Waiting.** Decode holds the instruction until the value has arrived in Writeback. Always right, but it costs up to two cycles per dependency.\n\n"
                + "**Forwarding.** The value already exists in the Memory or Writeback stage, so Execute takes it from there. "
                + "Only a load that is used by the very next instruction still costs one cycle, because its value does not exist before Memory has read it. The same is true of the second result of MULW and DIVM and of the sum of DOT, which take the way of a loaded word.\n\n"
                + "The FWD switch in CFG selects between the two, so you can see the difference.",
        };
        Sig forwarding = b.Input("FORWARDING", 1, NetRole.Control, true);
        Sig isLoad = b.Input("X_LOADS", 1, NetRole.Control, true);
        Writer execute = ReadWriter(b, "X");
        // Whoever writes a base register as well has its value for rd only behind Memory, and so has DOT, whose SIZE is +.
        Sig loads = b.Or("comes_late", isLoad, execute.WritesBase, b.Gate(Gates.IsPlus, "adds_trits", b.Input("X_SIZE", 1, NetRole.Control)));
        Writer memory = ReadWriter(b, "M");
        Writer writeback = ReadWriter(b, "W");
        Sig[] busy = new Sig[2];
        Sig[] loadUse = new Sig[2];
        for (int i = 1; i <= 2; i++)
        {
            ModuleInstance wait = b.Add(WaitModule.Value, "wait" + i,
            [
                ("SOURCE", b.Input("SOURCE" + i, 2, NetRole.Address)), ("USES", b.Input("USES" + i, 1, NetRole.Control, true)), ("X_LOADS", loads),
                .. Ports("X", execute), .. Ports("M", memory),
            ]);
            busy[i - 1] = wait["BUSY"];
            loadUse[i - 1] = wait["LOAD_USE"];
        }
        b.Output("STALL", b.Pick("stall", forwarding, b.Or("not_written_yet", busy), b.Or("load_use", loadUse)), NetRole.Control, true);
        for (int i = 1; i <= 2; i++)
        {
            ModuleInstance forward = b.Add(ForwardModule.Value, "forward" + i,
            [
                ("SOURCE", b.Input("X_SOURCE" + i, 2, NetRole.Address)), ("USES", b.Input("X_USES" + i, 1, NetRole.Control, true)), ("ENABLE", forwarding),
                .. Ports("M", memory), .. Ports("W", writeback),
            ]);
            b.Output("FORWARD" + i, forward["SELECT"]);
            b.Output("STEPPED" + i, forward["STEPPED"]);
        }
        return b.Build();
    }

    private static Writer ReadWriter(ModuleBuilder b, string stage)
    {
        return new Writer(
            b.Input(stage + "_WRITES_RD", 1, NetRole.Control, true),
            b.Input(stage + "_RD", 2, NetRole.Address),
            b.Input(stage + "_WRITES_BASE", 1, NetRole.Control, true),
            b.Input(stage + "_BASE", 2, NetRole.Address));
    }

    private static (string Port, Sig Value)[] Ports(string stage, Writer writer)
    {
        return
        [
            (stage + "_WRITES_RD", writer.WritesRd), (stage + "_RD", writer.Rd),
            (stage + "_WRITES_BASE", writer.WritesBase), (stage + "_BASE", writer.Base),
        ];
    }

    private static Sig Match(ModuleBuilder b, string name, Sig writes, Sig register, Sig source)
    {
        return b.Add(MatchModule.Value, name, ("WRITES", writes), ("REGISTER", register), ("SOURCE", source))["SAME"];
    }

    private static ModuleDef CreateMatch()
    {
        ModuleBuilder b = new ModuleBuilder("RegisterMatch")
        {
            Title = "Register match",
            Summary = "+ when an older instruction writes the register that is being asked for.",
            Doc = "Two trits name one of the nine registers, so two equality gates compare two names. The third question is whether the older instruction writes that register at all. Binary processors with eight registers need three equality gates here.",
        };
        Sig writes = b.Input("WRITES", 1, NetRole.Control, true);
        Sig register = b.Input("REGISTER", 2, NetRole.Address);
        Sig source = b.Input("SOURCE", 2, NetRole.Address);
        Sig low = b.Gate(Gates.Same, "low_trit", register[0], source[0]);
        Sig high = b.Gate(Gates.Same, "high_trit", register[1], source[1]);
        b.Output("SAME", b.And("same", writes, low, high), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateWait()
    {
        ModuleBuilder b = new ModuleBuilder("WaitCheck")
        {
            Title = "Wait check",
            Summary = "Does an instruction in Execute or Memory still have to write this register?",
            Doc = "BUSY is the answer without forwarding: any older writer counts. LOAD_USE is the answer with forwarding: only a load in Execute counts. "
                + "A writer that has reached Writeback never counts, because the register file passes a value on in the cycle it is written.",
        };
        Sig source = b.Input("SOURCE", 2, NetRole.Address);
        Sig uses = b.Input("USES", 1, NetRole.Control, true);
        Sig loads = b.Input("X_LOADS", 1, NetRole.Control, true);
        Writer execute = ReadWriter(b, "X");
        Writer memory = ReadWriter(b, "M");
        Sig inExecute = Match(b, "execute_rd", execute.WritesRd, execute.Rd, source);
        Sig baseInExecute = Match(b, "execute_base", execute.WritesBase, execute.Base, source);
        Sig inMemory = Match(b, "memory_rd", memory.WritesRd, memory.Rd, source);
        Sig baseInMemory = Match(b, "memory_base", memory.WritesBase, memory.Base, source);
        b.Output("BUSY", b.And("busy", uses, b.Or("any_writer", inExecute, baseInExecute, inMemory, baseInMemory)), NetRole.Control, true);
        b.Output("LOAD_USE", b.And("load_use", uses, loads, inExecute), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateForward()
    {
        ModuleBuilder b = new ModuleBuilder("ForwardCheck")
        {
            Title = "Forwarding check",
            Summary = "Finds the newest value of one operand: + Memory, - Writeback, 0 the register file.",
            Doc = "If both later stages write the register, the one in Memory is newer, so it is asked first. The answer has three values and travels on one wire. "
                + "STEPPED picks between the two values that Writeback can hold: the main result wins if both go to the same register.",
        };
        Sig source = b.Input("SOURCE", 2, NetRole.Address);
        Sig uses = b.Input("USES", 1, NetRole.Control, true);
        Sig enable = b.Input("ENABLE", 1, NetRole.Control, true);
        Writer memory = ReadWriter(b, "M");
        Writer writeback = ReadWriter(b, "W");
        Sig wanted = b.And("wanted", uses, enable);
        Sig memoryRd = Match(b, "memory_rd", memory.WritesRd, memory.Rd, source);
        Sig memoryBase = Match(b, "memory_base", memory.WritesBase, memory.Base, source);
        Sig writebackRd = Match(b, "writeback_rd", writeback.WritesRd, writeback.Rd, source);
        Sig writebackBase = Match(b, "writeback_base", writeback.WritesBase, writeback.Base, source);
        Sig fromMemory = b.And("from_memory", wanted, b.Or("in_memory", memoryRd, memoryBase));
        Sig fromWriteback = b.And("from_writeback", wanted, b.Or("in_writeback", writebackRd, writebackBase));
        Sig older = b.Gate(Gates.Gate0, "older", fromWriteback, b.Const(-1, 1));
        b.Output("SELECT", b.Pick("select", fromMemory, older, b.Const(1, 1)), NetRole.Control, false);
        b.Output("STEPPED", b.Not("stepped", writebackRd), NetRole.Control, true);
        return b.Build();
    }
}
