namespace TernarySim.Isa;

/// <summary>Instruction form: the top trit of the first tryte. Length in trytes is 2 + form.</summary>
public enum Form : sbyte
{
    R = -1,
    I = 0,
    L = 1,
}

public enum Reg : sbyte
{
    SP = -4,
    FP = -3,
    Y = -2,
    X = -1,
    A = 0,
    B = 1,
    C = 2,
    D = 3,
    E = 4,
}

/// <summary>Condition codes carried in the rs field of JMP, CALL, RET and SET.</summary>
public enum Cond : sbyte
{
    GE = -4,
    NE = -3,
    LE = -2,
    CC = -1,
    AL = 0,
    CS = 1,
    LT = 2,
    EQ = 3,
    GT = 4,
}

public enum SpecialReg : sbyte
{
    Scr1 = -4,
    Scr0 = -3,
    Cause = -2,
    Cyc = -1,
    Flags = 0,
    Epc = 1,
    Efl = 2,
    Ivec = 3,
    Cfg = 4,
}

public enum Op : sbyte
{
    Ill = 0,
    Nop = 1,
    Hlt = 2,
    Int = 3,
    Reti = 4,
    Sei = -1,
    Mfs = -2,
    Mts = -3,

    Mov = 5,
    Add = 6,
    Sub = 7,
    Adc = 8,
    Sbb = 9,
    Cmp = 10,
    Neg = 11,
    Abs = 12,
    Sgn = 13,

    And = 14,
    Or = 15,
    Xor = 16,
    Msk = 17,
    Shl = 18,
    Shr = 19,
    Rol = 20,
    Nti = 21,
    Pti = 22,

    Mul = 23,
    Mulh = 24,
    Div = 25,
    Mod = 26,
    Set = 27,
    Cns = 28,
    Daa = 29,
    Das = 30,
    Dot = 31,

    // Their lowest two trits are those of MULH and MOD. So the decoder of the multiplier needs no gate to know them.
    Mulw = 33,
    Divm = 35,

    Jmp = -5,
    Call = -6,
    Ret = -7,
    Br3 = -8,
    Djnz = -9,

    Ld = -14,
    St = -15,
    Ldt = -16,
    Stt = -17,
    Lda = -18,
    Sta = -19,
    Ldta = -20,
    Stta = -21,
    Swp = -22,

    Ldp = -23,
    Stp = -24,
    Ldm = -25,
    Stm = -26,
    Ldtp = -27,
    Sttp = -28,
    Ldtm = -29,
    Sttm = -30,

    In = -32,
    Out = -33,
}

/// <summary>How the operands are written in assembly, and which fields the instruction uses.</summary>
public enum Shape
{
    None,
    Alu,

    /// <summary>Two registers in, and a result for each of them.</summary>
    Pair,
    Move,
    Compare,
    Unary,
    SetCond,
    Jump,
    Return,
    ThreeWay,
    CountLoop,
    Load,
    Store,
    Swap,
    LoadAbsolute,
    StoreAbsolute,
    LoadPostInc,
    StorePostInc,
    LoadPreDec,
    StorePreDec,
    PortIn,
    PortOut,
    Trap,
    SetInterrupt,
    ReadSpecial,
    WriteSpecial,
}

public sealed record OpInfo(Op Op, string Name, string Forms, Shape Shape, bool SetsFlags, string Summary)
{
    public bool Allows(Form form)
    {
        return form switch
        {
            Form.R => Forms.Contains('R'),
            Form.I => Forms.Contains('I'),
            Form.L => Forms.Contains('L'),
            _ => false,
        };
    }

    /// <summary>True for the tryte-sized (9-trit) memory operations.</summary>
    public bool IsTryteAccess => Op is Op.Ldt or Op.Stt or Op.Ldta or Op.Stta or Op.Ldtp or Op.Sttp or Op.Ldtm or Op.Sttm;
}

/// <summary>The T18 opcode table. Single source for the assembler, engines, decoder generator and documentation.</summary>
public static class InstructionSet
{
    public static readonly IReadOnlyList<OpInfo> All =
    [
        new(Op.Ill, "ILL", "", Shape.None, false, "Illegal instruction: traps to vector -1."),
        new(Op.Nop, "NOP", "R", Shape.None, false, "Do nothing for one instruction."),
        new(Op.Hlt, "HLT", "R", Shape.None, false, "Stop until an interrupt arrives."),
        new(Op.Int, "INT", "I", Shape.Trap, false, "Call the operating system through a trap vector."),
        new(Op.Reti, "RETI", "R", Shape.None, false, "Return from a trap or interrupt."),
        new(Op.Sei, "SEI", "R", Shape.SetInterrupt, false, "Turn interrupts on (EI) or off (DI)."),
        new(Op.Mfs, "MFS", "R", Shape.ReadSpecial, false, "Copy a special register into a register."),
        new(Op.Mts, "MTS", "R", Shape.WriteSpecial, false, "Copy a register into a special register."),

        new(Op.Mov, "MOV", "RIL", Shape.Move, false, "Copy a register or constant."),
        new(Op.Add, "ADD", "RIL", Shape.Alu, true, "Add."),
        new(Op.Sub, "SUB", "RIL", Shape.Alu, true, "Subtract: add with every trit of the second operand inverted."),
        new(Op.Adc, "ADC", "RIL", Shape.Alu, true, "Add with the carry trit, for numbers wider than a word."),
        new(Op.Sbb, "SBB", "RIL", Shape.Alu, true, "Subtract with the carry trit. A borrow is a carry of -1."),
        new(Op.Cmp, "CMP", "RIL", Shape.Compare, true, "Compare: one sign trit says less, equal or greater."),
        new(Op.Neg, "NEG", "R", Shape.Unary, true, "Negate by inverting every trit."),
        new(Op.Abs, "ABS", "R", Shape.Unary, true, "Absolute value."),
        new(Op.Sgn, "SGN", "R", Shape.Unary, true, "Sign as -1, 0 or 1."),

        new(Op.And, "AND", "RIL", Shape.Alu, true, "Tritwise minimum."),
        new(Op.Or, "OR", "RIL", Shape.Alu, true, "Tritwise maximum."),
        new(Op.Xor, "XOR", "RIL", Shape.Alu, true, "Tritwise sum modulo 3, without carries."),
        new(Op.Msk, "MSK", "RIL", Shape.Alu, true, "Tritwise product: a mask trit keeps (1), clears (0) or negates (-1)."),
        new(Op.Shl, "SHL", "RI", Shape.Alu, true, "Shift left: multiply by a power of 3."),
        new(Op.Shr, "SHR", "RI", Shape.Alu, true, "Shift right: divide by a power of 3, rounding to nearest."),
        new(Op.Rol, "ROL", "RI", Shape.Alu, true, "Rotate left."),
        new(Op.Nti, "NTI", "R", Shape.Unary, true, "Negative ternary inverter on every trit."),
        new(Op.Pti, "PTI", "R", Shape.Unary, true, "Positive ternary inverter on every trit."),

        new(Op.Mul, "MUL", "RIL", Shape.Alu, true, "Multiply, keeping the low word."),
        new(Op.Mulh, "MULH", "RIL", Shape.Alu, true, "Multiply, keeping the high word."),
        new(Op.Div, "DIV", "RIL", Shape.Alu, true, "Divide, truncating toward zero."),
        new(Op.Mod, "MOD", "RIL", Shape.Alu, true, "Remainder, with the sign of the dividend."),
        new(Op.Set, "SET", "R", Shape.SetCond, false, "Store 1 if a condition holds, else 0."),
        new(Op.Cns, "CNS", "RIL", Shape.Alu, true, "Tritwise consensus: the value where both agree, else 0."),
        new(Op.Dot, "DOT", "RIL", Shape.Alu, false, "Multiply trit by trit and add up the 18 products: a sum with weights of -1, 0 and +1."),
        new(Op.Daa, "DAA", "R", Shape.Unary, true, "Decimal adjust after addition: puts coded decimal digits right and carries the seventh out."),
        new(Op.Das, "DAS", "R", Shape.Unary, true, "Decimal adjust after subtraction."),

        new(Op.Mulw, "MULW", "R", Shape.Pair, true, "Multiply, keeping both words: the low one in rd, the high one in rs."),
        new(Op.Divm, "DIVM", "R", Shape.Pair, true, "Divide rs by rd, keeping both results: the quotient in rd, the remainder in rs."),

        new(Op.Jmp, "JMP", "RIL", Shape.Jump, false, "Jump, always or on a condition."),
        new(Op.Call, "CALL", "RIL", Shape.Jump, false, "Call a subroutine, always or on a condition."),
        new(Op.Ret, "RET", "R", Shape.Return, false, "Return from a subroutine, always or on a condition."),
        new(Op.Br3, "BR3", "L", Shape.ThreeWay, false, "Three-way branch on the sign trit."),
        new(Op.Djnz, "DJNZ", "IL", Shape.CountLoop, false, "Decrement a register and jump while it is not zero."),

        new(Op.Ld, "LD", "RIL", Shape.Load, false, "Load a word."),
        new(Op.St, "ST", "RIL", Shape.Store, false, "Store a word."),
        new(Op.Ldt, "LDT", "RIL", Shape.Load, false, "Load a tryte."),
        new(Op.Stt, "STT", "RIL", Shape.Store, false, "Store a tryte."),
        new(Op.Lda, "LDA", "L", Shape.LoadAbsolute, false, "Load a word from a fixed address."),
        new(Op.Sta, "STA", "L", Shape.StoreAbsolute, false, "Store a word to a fixed address."),
        new(Op.Ldta, "LDTA", "L", Shape.LoadAbsolute, false, "Load a tryte from a fixed address."),
        new(Op.Stta, "STTA", "L", Shape.StoreAbsolute, false, "Store a tryte to a fixed address."),

        new(Op.Swp, "SWP", "RIL", Shape.Swap, false, "Exchange a register and a word of memory in one step."),

        new(Op.Ldp, "LDP", "R", Shape.LoadPostInc, false, "Load a word, then step the pointer up."),
        new(Op.Stp, "STP", "R", Shape.StorePostInc, false, "Store a word, then step the pointer up."),
        new(Op.Ldm, "LDM", "R", Shape.LoadPreDec, false, "Step the pointer down, then load a word."),
        new(Op.Stm, "STM", "R", Shape.StorePreDec, false, "Step the pointer down, then store a word."),
        new(Op.Ldtp, "LDTP", "R", Shape.LoadPostInc, false, "Load a tryte, then step the pointer up."),
        new(Op.Sttp, "STTP", "R", Shape.StorePostInc, false, "Store a tryte, then step the pointer up."),
        new(Op.Ldtm, "LDTM", "R", Shape.LoadPreDec, false, "Step the pointer down, then load a tryte."),
        new(Op.Sttm, "STTM", "R", Shape.StorePreDec, false, "Step the pointer down, then store a tryte."),

        new(Op.In, "IN", "RI", Shape.PortIn, false, "Read a device port."),
        new(Op.Out, "OUT", "RI", Shape.PortOut, false, "Write a device port."),
    ];

    private static readonly OpInfo?[] ByOp = BuildIndex();

    public static OpInfo? Find(Op op)
    {
        return ByOp[(int)op + 40];
    }

    public static OpInfo Get(Op op)
    {
        return ByOp[(int)op + 40] ?? throw new ArgumentOutOfRangeException(nameof(op), op, "No such operation.");
    }

    public static bool IsLegal(Op op, Form form)
    {
        OpInfo? info = ByOp[(int)op + 40];
        return info is not null && info.Allows(form);
    }

    private static OpInfo?[] BuildIndex()
    {
        OpInfo?[] index = new OpInfo?[81];
        foreach (OpInfo info in All)
        {
            index[(int)info.Op + 40] = info;
        }
        return index;
    }
}
