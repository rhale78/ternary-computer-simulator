using TernarySim.Circuits;

namespace TernarySim.Hardware.Cpu;

/// <summary>The four rows of flip-flops between the five stages.</summary>
internal static class PipelineRegisters
{
    /// <summary>One wire cannot switch a hundred flip-flops quickly, so every group of up to this many has a buffer of its own.</summary>
    private const int GroupSize = 27;

    private sealed record Field(string Name, int Width = 1, bool Binary = false, NetRole Role = NetRole.Data, int? ResetTo = null);

    public static readonly Lazy<ModuleDef> FetchDecode = new(() => Create(
        "FetchDecodeRegister",
        "Fetch to Decode register",
        "Holds the instruction that Decode is working on.",
        "Every pipeline register does the same job: at the clock edge it takes a finished piece of work from the stage on its left and offers it to the stage on its right for a whole cycle. "
            + "VALID says whether there is an instruction here at all. A slot without one is called a bubble. "
            + "NEXT is the address of the following instruction, which the adder in Fetch has worked out already.",
        [Valid, Address("PC"), Address("NEXT"), new Field("INSTR", 27)]));

    public static readonly Lazy<ModuleDef> DecodeExecute = new(() => Create(
        "DecodeExecuteRegister",
        "Decode to Execute register",
        "Holds the operands and all control signals of the instruction in Execute.",
        "The widest of the four, because Decode turns 27 trits of instruction into two operands, an immediate and a switch setting for every selector further on. "
            + "IRQ marks an instruction that has been replaced by an interrupt; VECTOR is then the number the interrupt controller offered. "
            + "PREDICTED and COUNTER remember what the branch predictor said, so that Execute can check it.",
        [
            Valid, Address("PC"), Address("NEXT"), new Field("INSTR", 27),
            new Field("A", 18), new Field("B", 18), new Field("IMM", 18),
            Address("SOURCE1", 2), Address("SOURCE2", 2),
            Control("PREDICTED"), new Field("COUNTER"), Control("IRQ"), new Field("VECTOR", 4),
            .. ControlTable.Signals.Where((ControlSignal s) => s.InExecute).Select((ControlSignal s) => new Field(s.Name, s.Width, s.Binary, NetRole.Control)),
        ]));

    public static readonly Lazy<ModuleDef> ExecuteMemory = new(() => Create(
        "ExecuteMemoryRegister",
        "Execute to Memory register",
        "Holds the result, and the address and data of a memory access.",
        "CHECK says that the page guard has to agree to the memory access. The mode of the instruction decides it, and that can be another one by the time the access is made. "
            + "TRANSLATE puts the address in memory in the place of a virtual one. "
            + "RESULT is either the value for rd or the stepped address of an auto-step instruction. It is also the value that is forwarded back to Execute. "
            + "Everything that could change the machine is already switched off for bubbles, so later stages need not look at VALID. "
            + "PC and INSTR ride along only to be looked at; real processors keep them for error reports and debuggers.",
        [
            Valid, Address("PC"), new Field("INSTR", 27), new Field("RESULT", 18), Address("ADDRESS"), new Field("STORE", 18),
            new Field("ACCESS", 1, false, NetRole.Control, 0), Control("SWAP"), new Field("SIZE", 1, false, NetRole.Control), Control("MEMORY"), Effect("CHECK"),
            Effect("WRITES_RD"), Effect("WRITES_BASE"), Address("BASE", 2), Effect("RET"),
        ]));

    public static readonly Lazy<ModuleDef> MemoryWriteback = new(() => Create(
        "MemoryWritebackRegister",
        "Memory to Writeback register",
        "Holds the finished values on their way into the register file.",
        "LOADED came from memory or a port, RESULT from Execute. Keeping both lets one instruction write two registers: POP writes the loaded word and the stepped stack pointer.",
        [
            Valid, Address("PC"), new Field("INSTR", 27), new Field("RESULT", 18), new Field("LOADED", 18), Control("IS_LOAD"),
            Effect("WRITES_RD"), Effect("WRITES_BASE"), Address("BASE", 2),
        ]));

    private static Field Valid => new("VALID", 1, true, NetRole.Control, -1);

    private static Field Address(string name, int width = 18)
    {
        return new Field(name, width, false, NetRole.Address);
    }

    private static Field Control(string name)
    {
        return new Field(name, 1, true, NetRole.Control);
    }

    /// <summary>A control signal that changes state further on, so it must be off after a reset.</summary>
    private static Field Effect(string name)
    {
        return new Field(name, 1, true, NetRole.Control, -1);
    }

    /// <summary>For each field NAME there is an input NEXT_NAME, an output NAME and a part name. All load while LOAD is +.</summary>
    private static ModuleDef Create(string name, string title, string summary, string doc, Field[] fields)
    {
        ModuleBuilder b = new ModuleBuilder(name) { Title = title, Summary = summary, Doc = doc, PinDocs = PinTexts.Of(name) };
        b.ShareClock();
        Sig load = b.Input("LOAD", 1, NetRole.Control, true);
        // The address of a mapped program is replaced while the instruction stays where it is.
        Sig? translate = name == "ExecuteMemoryRegister" ? b.Input("TRANSLATE", 1, NetRole.Control, true) : null;
        int[] groups = Groups(fields);
        Sig near = b.Amplify("load_amplifiers", load, groups[^1] + 1);
        for (int i = 0; i < fields.Length; i++)
        {
            Field field = fields[i];
            Sig next = b.Input("NEXT_" + field.Name, field.Width, field.Role, field.Binary);
            Sig loads = near[groups[i]];
            if (translate is not null && field.Name == "ADDRESS")
            {
                Sig exchange = b.Amplify("translate_amplifier", translate, 1);
                next = b.Pick("or_physical", exchange, next, b.Input("PHYSICAL", field.Width, field.Role));
                loads = b.Or("load_address", loads, exchange);
            }
            b.Output(field.Name, b.Reg(field.Name.ToLowerInvariant(), next, loads, field.ResetTo), field.Role, field.Binary);
        }
        return b.Build();
    }

    /// <summary>Deals the fields out to groups of at most <see cref="GroupSize"/> flip-flops, in the order in which they are drawn.</summary>
    private static int[] Groups(Field[] fields)
    {
        int[] groups = new int[fields.Length];
        int group = 0;
        int used = 0;
        for (int i = 0; i < fields.Length; i++)
        {
            if (used + fields[i].Width > GroupSize)
            {
                group++;
                used = 0;
            }
            used += fields[i].Width;
            groups[i] = group;
        }
        return groups;
    }
}
