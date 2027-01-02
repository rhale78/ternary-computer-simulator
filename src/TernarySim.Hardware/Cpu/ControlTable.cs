using TernarySim.Circuits;
using TernarySim.Hardware.Datapath;
using TernarySim.Isa;

namespace TernarySim.Hardware.Cpu;

/// <summary>
/// Everything the pipeline needs to know about one instruction. A null means the value does not matter,
/// which lets the decoder be smaller. Yes and no are +1 and -1.
/// </summary>
public sealed record ControlWord
{
    /// <summary>Register for operand A: -1 SP, 0 the rd field, +1 the rs field.</summary>
    public int? Port1 { get; init; }

    public int? Uses1 { get; init; } = -1;

    /// <summary>Register for read port 2: -1 the rs field, +1 the rd field.</summary>
    public int? Port2 { get; init; }

    public int? Uses2 { get; init; } = -1;

    /// <summary>Operation for the ALU or the multiplier, numbered like the op field.</summary>
    public int? AluOp { get; init; }

    /// <summary>Operand B: -1 read port 2, 0 the immediate, +1 the step constant.</summary>
    public int? OperandB { get; init; }

    /// <summary>Small constant for auto-step, stack and DJNZ: -2..2.</summary>
    public int? Step { get; init; }

    /// <summary>What goes to rd: -1 special register or condition, 0 ALU, +1 multiplier/divider. +1 also starts the latter.</summary>
    public int? Result { get; init; } = 0;

    public int? SetsFlags { get; init; } = -1;

    public int? WritesRd { get; init; } = -1;

    /// <summary>The stepped address goes back to the register that operand A came from.</summary>
    public int? WritesBase { get; init; } = -1;

    /// <summary>+1 read, 0 nothing, -1 write. The same code travels on the bus as RW.</summary>
    public int? Access { get; init; } = 0;

    /// <summary>-1 one tryte, 0 a word. Without an access, +1 tells the Memory stage to add up the trits of the result.</summary>
    public int? Size { get; init; } = 0;


    /// <summary>+1 memory, -1 ports.</summary>
    public int? Memory { get; init; }

    /// <summary>The address is operand A as it was before the step.</summary>
    public int? AddressFromA { get; init; }

    /// <summary>JMP or CALL.</summary>
    public int? Jump { get; init; } = -1;

    /// <summary>The target of JMP or CALL is a register.</summary>
    public int? ViaRegister { get; init; }

    public int? Call { get; init; } = -1;

    public int? Ret { get; init; } = -1;

    public int? Br3 { get; init; } = -1;

    public int? Djnz { get; init; } = -1;

    /// <summary>The SET instruction, as opposed to MFS.</summary>
    public int? Set { get; init; }

    public int? Int { get; init; } = -1;

    public int? Illegal { get; init; } = -1;

    public int? Reti { get; init; } = -1;

    public int? Sei { get; init; } = -1;

    public int? Mts { get; init; } = -1;

    public int? Halt { get; init; } = -1;
}

/// <param name="Name">Port name on the decoder and on the pipeline register.</param>
/// <param name="Width">Trits.</param>
/// <param name="Binary">Only - and +.</param>
/// <param name="InExecute">Travels on to the Execute stage. The others are used in Decode.</param>
/// <param name="Read">Its value in a control word.</param>
/// <param name="Summary">One sentence for the viewer.</param>
public sealed record ControlSignal(string Name, int Width, bool Binary, bool InExecute, Func<ControlWord, int?> Read, string Summary);

/// <summary>The instruction decoder as a table: op and form in, control signals out.</summary>
public static class ControlTable
{
    public static readonly IReadOnlyList<ControlSignal> Signals =
    [
        new("PORT1", 1, false, false, (ControlWord w) => w.Port1, "Which register operand A comes from: - SP, 0 rd, + rs."),
        new("USES1", 1, true, true, (ControlWord w) => w.Uses1, "Operand A is really needed, so a hazard on it counts."),
        new("PORT2", 1, true, false, (ControlWord w) => w.Port2, "Which register read port 2 reads: - rs, + rd."),
        new("USES2", 1, true, true, (ControlWord w) => w.Uses2, "Read port 2 is really needed."),
        new("ALU_OP", 4, false, true, (ControlWord w) => w.AluOp, "Operation for the ALU or the multiplier."),
        new("OPERAND_B", 1, false, true, (ControlWord w) => w.OperandB, "Operand B: - register, 0 immediate, + step constant."),
        new("STEP", 2, false, true, (ControlWord w) => w.Step, "Step constant, -2 to 2."),
        new("RESULT", 1, false, true, (ControlWord w) => w.Result, "Result: - special register or condition, 0 ALU, + multiplier."),
        new("SETS_FLAGS", 1, true, true, (ControlWord w) => w.SetsFlags, "S and C change."),
        new("WRITES_RD", 1, true, true, (ControlWord w) => w.WritesRd, "The result goes to rd."),
        new("WRITES_BASE", 1, true, true, (ControlWord w) => w.WritesBase, "The stepped address goes back to its register."),
        new("ACCESS", 1, false, true, (ControlWord w) => w.Access, "Memory or port access: + read, 0 none, - write."),

        new("SIZE", 1, false, true, (ControlWord w) => w.Size, "Access size: - tryte, 0 word. +: no access, but DOT, which adds up trits."),
        new("MEMORY", 1, true, true, (ControlWord w) => w.Memory, "+ memory, - ports."),
        new("ADDRESS_A", 1, true, true, (ControlWord w) => w.AddressFromA, "The address is operand A before the step."),
        new("JUMP", 1, true, true, (ControlWord w) => w.Jump, "JMP or CALL."),
        new("VIA_REGISTER", 1, true, true, (ControlWord w) => w.ViaRegister, "The jump target is a register."),
        new("CALL", 1, true, true, (ControlWord w) => w.Call, "CALL: also stores the return address."),
        new("RET", 1, true, true, (ControlWord w) => w.Ret, "RET: the loaded word becomes the new PC."),
        new("BR3", 1, true, true, (ControlWord w) => w.Br3, "Three-way branch."),
        new("DJNZ", 1, true, true, (ControlWord w) => w.Djnz, "Count down and jump."),
        new("SET", 1, true, true, (ControlWord w) => w.Set, "SET stores a condition; otherwise a special register is read."),
        new("INT", 1, true, true, (ControlWord w) => w.Int, "Software trap."),
        new("ILLEGAL", 1, true, true, (ControlWord w) => w.Illegal, "Not an instruction: trap to vector -1."),
        new("RETI", 1, true, true, (ControlWord w) => w.Reti, "Return from trap."),
        new("SEI", 1, true, true, (ControlWord w) => w.Sei, "Interrupt switch."),
        new("MTS", 1, true, true, (ControlWord w) => w.Mts, "Write a special register."),
        new("HALT", 1, true, true, (ControlWord w) => w.Halt, "Sleep until an interrupt."),
    ];

    private static readonly Lazy<ModuleDef> Module = new(Create);

    /// <summary>The control word of an op and form. Pairs outside the instruction set give a word that only traps.</summary>
    public static ControlWord For(Op op, Form form)
    {
        if (!InstructionSet.IsLegal(op, form))
        {
            return new ControlWord { Illegal = 1, Result = 0 };
        }
        bool register = form == Form.R;
        int size = InstructionSet.Get(op).IsTryteAccess ? -1 : 0;
        int stride = size < 0 ? 1 : 2;
        switch (op)
        {
            case Op.Nop:
                return new ControlWord();
            case Op.Hlt:
                return new ControlWord { Halt = 1 };
            case Op.Int:
                return new ControlWord { Int = 1 };
            case Op.Reti:
                return new ControlWord { Reti = 1 };
            case Op.Sei:
                return new ControlWord { Sei = 1 };
            case Op.Mfs:
                return new ControlWord { WritesRd = 1, Result = -1, Set = -1 };
            case Op.Mts:
                return new ControlWord { Mts = 1, Port2 = 1, Uses2 = 1 };
            case Op.Set:
                return new ControlWord { WritesRd = 1, Result = -1, Set = 1 };

            case Op.Mov or Op.Neg or Op.Abs or Op.Sgn or Op.Nti or Op.Pti or Op.Daa or Op.Das:
                return new ControlWord
                {
                    AluOp = (int)op,
                    OperandB = register ? -1 : 0,
                    Port2 = -1,
                    Uses2 = register ? 1 : -1,
                    WritesRd = 1,
                    SetsFlags = op == Op.Mov ? -1 : 1,
                };

            case Op.Mulw or Op.Divm:
                // Operand A comes from rs, because the second result goes back to where operand A came from.
                return new ControlWord
                {
                    Port1 = 1,
                    Uses1 = 1,
                    Port2 = 1,
                    Uses2 = 1,
                    AluOp = (int)op,
                    OperandB = -1,
                    Result = 1,
                    SetsFlags = 1,
                    WritesRd = 1,
                    WritesBase = 1,
                };

            case Op.Jmp:
                return new ControlWord { Jump = 1, ViaRegister = register ? 1 : -1, Port2 = 1, Uses2 = register ? 1 : -1 };
            case Op.Call:
                return StackAccess(-2) with
                {
                    Jump = 1,
                    Call = 1,
                    ViaRegister = register ? 1 : -1,
                    Port2 = 1,
                    Uses2 = register ? 1 : -1,
                    Access = -1,
                    AddressFromA = -1,
                };
            case Op.Ret:
                return StackAccess(2) with { Ret = 1, Access = 1, AddressFromA = 1 };
            case Op.Br3:
                return new ControlWord { Br3 = 1 };
            case Op.Djnz:
                return new ControlWord { Djnz = 1, Port1 = 0, Uses1 = 1, AluOp = (int)Op.Add, OperandB = 1, Step = -1, WritesRd = 1 };

            case Op.Ld or Op.Ldt:
                return Access(1, size) with { Port1 = 1, Uses1 = 1, AluOp = (int)Op.Add, OperandB = 0, AddressFromA = -1 };
            case Op.Swp:
                // A load that also needs a store value: nothing else has ACCESS + and USES2 +, so it takes no signal of its own to know it.
                return Access(1, 0) with { Port1 = 1, Uses1 = 1, Uses2 = 1, AluOp = (int)Op.Add, OperandB = 0, AddressFromA = -1 };
            case Op.St or Op.Stt:
                return Access(-1, size) with { Port1 = 1, Uses1 = 1, AluOp = (int)Op.Add, OperandB = 0, AddressFromA = -1 };
            case Op.Lda or Op.Ldta:
                return Access(1, size) with { AluOp = (int)Op.Mov, OperandB = 0, AddressFromA = -1 };
            case Op.Sta or Op.Stta:
                return Access(-1, size) with { AluOp = (int)Op.Mov, OperandB = 0, AddressFromA = -1 };
            case Op.Ldp or Op.Ldtp:
                return AutoStep(1, size, stride) with { AddressFromA = 1 };
            case Op.Stp or Op.Sttp:
                return AutoStep(-1, size, stride) with { AddressFromA = 1 };
            case Op.Ldm or Op.Ldtm:
                return AutoStep(1, size, -stride) with { AddressFromA = -1 };
            case Op.Stm or Op.Sttm:
                return AutoStep(-1, size, -stride) with { AddressFromA = -1 };

            case Op.In or Op.Out:
                return Access(op == Op.In ? 1 : -1, 0) with
                {
                    Memory = -1,
                    Port1 = 1,
                    Uses1 = register ? 1 : -1,
                    AluOp = register ? (int)Op.Add : (int)Op.Mov,
                    OperandB = 0,
                    AddressFromA = -1,
                };

            default:
                return new ControlWord
                {
                    Port1 = register ? 0 : 1,
                    Uses1 = 1,
                    Port2 = -1,
                    Uses2 = register ? 1 : -1,
                    AluOp = (int)op,
                    OperandB = register ? -1 : 0,
                    Result = op is Op.Mul or Op.Mulh or Op.Div or Op.Mod ? 1 : 0,
                    SetsFlags = op == Op.Dot ? -1 : 1,
                    WritesRd = op == Op.Cmp ? -1 : 1,
                    Size = op == Op.Dot ? 1 : 0,
                };
        }
    }

    /// <summary>The table as gates.</summary>
    public static ModuleDef Circuit()
    {
        return Module.Value;
    }

    private static ControlWord Access(int direction, int size)
    {
        return new ControlWord
        {
            Access = direction,
            Size = size,
            Memory = 1,
            WritesRd = direction > 0 ? 1 : -1,
            Port2 = 1,
            Uses2 = direction < 0 ? 1 : -1,
        };
    }

    private static ControlWord AutoStep(int direction, int size, int step)
    {
        return Access(direction, size) with { Port1 = 1, Uses1 = 1, WritesBase = 1, AluOp = (int)Op.Add, OperandB = 1, Step = step };
    }

    private static ControlWord StackAccess(int step)
    {
        return new ControlWord { Port1 = -1, Uses1 = 1, WritesBase = 1, AluOp = (int)Op.Add, OperandB = 1, Step = step, Size = 0, Memory = 1 };
    }

    /// <summary>The table is cut into pieces that each answer one question, so that a piece fits on a screen.</summary>
    private static readonly (string Name, string Title, string Summary, string Doc, string[] Signals)[] Pieces =
    [
        ("source1", "Source 1 control", "Says which register read port 1 delivers, and whether the instruction needs it.",
            "Port 1 can read the register in rd, the one in rs, or SP for stack instructions: three choices, one trit. USES1 is - when the value does not matter; then nothing has to wait for it.",
            ["PORT1", "USES1"]),
        ("source2", "Source 2 control", "Says which register read port 2 delivers, and whether the instruction needs it.",
            "Port 2 reads rs for arithmetic, and rd where an instruction has something to store or a register to jump to. USES2 is - when the value does not matter; then nothing has to wait for it.",
            ["PORT2", "USES2"]),
        ("operand_b", "Operand B control", "Says what the ALU gets as its second operand.",
            "It can be a register, the immediate or a small constant. The constants are for auto-step and stack instructions, which move an address by one or two trytes, and for DJNZ, which counts down by one.",
            ["OPERAND_B", "STEP"]),
        ("compute", "Computation control", "Says what the ALU or the multiplier does.",
            "For arithmetic the operation code itself is the ALU's operation, so most of these wires pass straight through. Loads and stores use the same adder to work out their address, and need ADD or MOV instead.",
            ["ALU_OP", "RESULT"]),
        ("results", "Result control", "Says which registers an instruction writes.",
            "An instruction can write two registers: its result goes to rd, and a stepped address goes back to the register it came from. The hazard unit watches the same two signals. "
                + "MULW and DIVM use the second way for the high word or the remainder.",
            ["WRITES_RD", "WRITES_BASE"]),
        ("memory", "Memory control", "Says whether an instruction reads or writes memory or a port, and how much.",
            "ACCESS is one trit with three meanings: + read, 0 nothing, - write. It travels down the pipeline and out to the bus unchanged, where it is called RW. "
                + "Only SWP needs both. It starts as a read, and is known by the fact that it also reads a register to store, which no other load does.",
            ["ACCESS", "SIZE", "MEMORY", "ADDRESS_A"]),
        ("jumps", "Jump control", "Recognizes the instructions that can change the program counter.",
            "Whether a jump is really taken depends on the flags and is decided in Execute. The predictor in Decode uses the same signals to make its guess.",
            ["JUMP", "VIA_REGISTER", "CALL", "RET", "BR3", "DJNZ"]),
        ("traps", "Trap control", "Recognizes INT, RETI and codes that are not instructions.",
            "ILLEGAL is + for every combination of operation and form that is not in the instruction set. Such a code traps to vector -1 and does nothing else, so no other piece needs to look out for it.",
            ["INT", "ILLEGAL", "RETI"]),
        ("system", "System control", "Recognizes the instructions for special registers and HLT, and those that change the flags.",
            "SETS_FLAGS is + for everything that calculates. Each of the other signals belongs to one instruction. SET shares its path to rd with MFS, which is why it has a signal here: it says which of the two values to take.",
            ["SET", "SETS_FLAGS", "SEI", "MTS", "HALT"]),
    ];

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("ControlTable")
        {
            Title = "Control table",
            Summary = "Turns the operation and form of an instruction into the switch settings of the whole pipeline.",
            Doc = "There is no microcode in the T18. Five trits, the op field and the form, go in, and every control signal comes out of a network of three-way selectors. "
                + "Each selector asks one question about one input trit. Where a signal does not matter for an instruction, the network is free to give either answer, "
                + "which removes many gates.\n\nThe table is cut into nine pieces, one for each question. One big network would share a few more gates, but nobody could read it.",
        };
        Sig op = b.Input("OP", 4, NetRole.Control);
        Sig form = b.Input("FORM", 1, NetRole.Control);
        foreach ((string name, string title, string summary, string doc, string[] signals) in Pieces)
        {
            ControlSignal[] outputs = signals.Select((string n) => Signals.Single((ControlSignal s) => s.Name == n)).ToArray();
            ModuleDef piece = Logic.Synthesize(
                "ControlTable_" + name,
                [new LogicPort("OP", 4), new LogicPort("FORM")],
                outputs.Select((ControlSignal s) => new LogicPort(s.Name, s.Width, s.Binary)).ToArray(),
                (int[] inputs) =>
                {
                    ControlWord word = For((Op)inputs[0], (Form)inputs[1]);
                    return outputs.Select((ControlSignal s) => s.Read(word)).ToArray();
                },
                title, summary, doc);
            ModuleInstance part = b.Add(piece, name, ("OP", op), ("FORM", form));
            foreach (ControlSignal signal in outputs)
            {
                b.Output(signal.Name, part[signal.Name], NetRole.Control, signal.Binary);
            }
        }
        return b.Build();
    }
}
