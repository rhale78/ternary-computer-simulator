using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine;

/// <summary>
/// What the fast engine jumps to for one decoded instruction. Forms I and L share a handler because the
/// constant is already decoded. Numbers are dense so that the switch becomes one table jump.
/// </summary>
internal enum Handler : byte
{
    /// <summary>Not decoded yet.</summary>
    Decode = 0,

    // Handled outside the inner loop: they touch devices, special registers or the interrupt state.
    Illegal,
    Outside,
    Halt,
    Int,
    Reti,
    Sei,
    Mfs,
    Mts,
    InReg,
    InImm,
    OutReg,
    OutImm,

    /// <summary>Rare, so it does not make the switch of the inner loop longer.</summary>
    Swp,

    Nop,
    MovReg,
    MovImm,
    AddReg,
    AddImm,
    SubReg,
    SubImm,
    AdcReg,
    AdcImm,
    SbbReg,
    SbbImm,
    CmpReg,
    CmpImm,
    Neg,
    Abs,
    Sgn,
    Test,
    AndReg,
    AndImm,
    OrReg,
    OrImm,
    XorReg,
    XorImm,
    MskReg,
    MskImm,
    CnsReg,
    CnsImm,
    DotReg,
    DotImm,
    Daa,
    Das,
    ShlReg,
    ShlImm,
    ShrReg,
    ShrImm,
    RolReg,
    RolImm,
    Nti,
    Pti,
    MulReg,
    MulImm,
    MulhReg,
    MulhImm,
    DivReg,
    DivImm,
    ModReg,
    ModImm,
    Mulw,
    Divm,
    Set,

    JmpReg,
    Jmp,
    JmpLt,
    JmpEq,
    JmpGt,
    JmpGe,
    JmpNe,
    JmpLe,
    JmpCs,
    JmpCc,
    CallReg,
    Call,
    CallIf,
    Ret,
    Br3,
    Djnz,

    Ld,
    St,
    Ldt,
    Stt,
    Lda,
    Sta,
    Ldta,
    Stta,
    Ldp,
    Stp,
    Ldm,
    Stm,
    Ldtp,
    Sttp,
    Ldtm,
    Sttm,

    /// <summary>Only for the timing model: a DIV or MOD that traps.</summary>
    DivideByZero,

    /// <summary>Only for the timing model: a load or store that the page guard stops in the Memory stage.</summary>
    Refused,

    Count,
}

/// <summary>What the timing model needs to know about an instruction.</summary>
[Flags]
internal enum Traits : uint
{
    None = 0,
    ReadsRd = 1 << 0,
    ReadsRs = 1 << 1,
    ReadsSp = 1 << 2,
    WritesRd = 1 << 3,
    WritesRs = 1 << 4,
    WritesSp = 1 << 5,

    /// <summary>The result arrives in the Memory stage, too late for the next instruction.</summary>
    LateResult = 1 << 6,
    Loads = 1 << 7,
    Stores = 1 << 8,
    Port = 1 << 9,
    Word = 1 << 10,
    MulDiv = 1 << 11,

    /// <summary>A relative jump or call that is always taken.</summary>
    Always = 1 << 12,

    /// <summary>A relative jump or call that depends on a condition.</summary>
    Conditional = 1 << 13,

    /// <summary>A change of flow that only Execute can find.</summary>
    InExecute = 1 << 14,

    /// <summary>A change of flow whose target comes out of memory.</summary>
    Return = 1 << 15,

    /// <summary>Ends in Execute, because it faults. Memory and Writeback never see it.</summary>
    Dropped = 1 << 16,

    Memory = Loads | Stores,
    Control = Always | Conditional | InExecute | Return,
}

internal static class HandlerTable
{
    /// <summary>Index = handler.</summary>
    public static readonly Traits[] TraitsOf = BuildTraits();

    /// <summary>Index = handler. Which operation to count it as.</summary>
    public static readonly Op[] OpOf = BuildOps();

    public static Handler For(Instruction instruction)
    {
        if (!instruction.IsLegal)
        {
            return Handler.Illegal;
        }
        bool reg = instruction.Form == Form.R;
        switch (instruction.Op)
        {
            case Op.Nop: return Handler.Nop;
            case Op.Hlt: return Handler.Halt;
            case Op.Int: return Handler.Int;
            case Op.Reti: return Handler.Reti;
            case Op.Sei: return Handler.Sei;
            case Op.Mfs: return Handler.Mfs;
            case Op.Mts: return Handler.Mts;
            case Op.In: return reg ? Handler.InReg : Handler.InImm;
            case Op.Out: return reg ? Handler.OutReg : Handler.OutImm;
            case Op.Mov: return reg ? Handler.MovReg : Handler.MovImm;
            case Op.Add: return reg ? Handler.AddReg : Handler.AddImm;
            case Op.Sub: return reg ? Handler.SubReg : Handler.SubImm;
            case Op.Adc: return reg ? Handler.AdcReg : Handler.AdcImm;
            case Op.Sbb: return reg ? Handler.SbbReg : Handler.SbbImm;
            case Op.Cmp: return reg ? Handler.CmpReg : Handler.CmpImm;
            case Op.Neg: return Handler.Neg;
            case Op.Abs: return Handler.Abs;
            case Op.Sgn: return Handler.Sgn;
            case Op.And: return !reg ? Handler.AndImm : instruction.Rd == instruction.Rs ? Handler.Test : Handler.AndReg;
            case Op.Or: return reg ? Handler.OrReg : Handler.OrImm;
            case Op.Xor: return reg ? Handler.XorReg : Handler.XorImm;
            case Op.Msk: return reg ? Handler.MskReg : Handler.MskImm;
            case Op.Cns: return reg ? Handler.CnsReg : Handler.CnsImm;
            case Op.Dot: return reg ? Handler.DotReg : Handler.DotImm;
            case Op.Daa: return Handler.Daa;
            case Op.Das: return Handler.Das;
            case Op.Shl: return reg ? Handler.ShlReg : Handler.ShlImm;
            case Op.Shr: return reg ? Handler.ShrReg : Handler.ShrImm;
            case Op.Rol: return reg ? Handler.RolReg : Handler.RolImm;
            case Op.Nti: return Handler.Nti;
            case Op.Pti: return Handler.Pti;
            case Op.Mul: return reg ? Handler.MulReg : Handler.MulImm;
            case Op.Mulh: return reg ? Handler.MulhReg : Handler.MulhImm;
            case Op.Div: return reg ? Handler.DivReg : Handler.DivImm;
            case Op.Mod: return reg ? Handler.ModReg : Handler.ModImm;
            case Op.Mulw: return Handler.Mulw;
            case Op.Divm: return Handler.Divm;
            case Op.Set: return Handler.Set;
            case Op.Jmp:
                if (reg)
                {
                    return Handler.JmpReg;
                }
                return (Cond)instruction.Rs switch
                {
                    Cond.AL => Handler.Jmp,
                    Cond.LT => Handler.JmpLt,
                    Cond.EQ => Handler.JmpEq,
                    Cond.GT => Handler.JmpGt,
                    Cond.GE => Handler.JmpGe,
                    Cond.NE => Handler.JmpNe,
                    Cond.LE => Handler.JmpLe,
                    Cond.CS => Handler.JmpCs,
                    _ => Handler.JmpCc,
                };
            case Op.Call: return reg ? Handler.CallReg : instruction.Rs == (int)Cond.AL ? Handler.Call : Handler.CallIf;
            case Op.Ret: return Handler.Ret;
            case Op.Br3: return Handler.Br3;
            case Op.Djnz: return Handler.Djnz;
            case Op.Ld: return Handler.Ld;
            case Op.St: return Handler.St;
            case Op.Ldt: return Handler.Ldt;
            case Op.Stt: return Handler.Stt;
            case Op.Lda: return Handler.Lda;
            case Op.Sta: return Handler.Sta;
            case Op.Ldta: return Handler.Ldta;
            case Op.Stta: return Handler.Stta;
            case Op.Swp: return Handler.Swp;
            case Op.Ldp: return Handler.Ldp;
            case Op.Stp: return Handler.Stp;
            case Op.Ldm: return Handler.Ldm;
            case Op.Stm: return Handler.Stm;
            case Op.Ldtp: return Handler.Ldtp;
            case Op.Sttp: return Handler.Sttp;
            case Op.Ldtm: return Handler.Ldtm;
            case Op.Sttm: return Handler.Sttm;
            default: return Handler.Illegal;
        }
    }

    private static Op[] BuildOps()
    {
        Op[] ops = new Op[(int)Handler.Count];
        foreach (OpInfo info in InstructionSet.All)
        {
            foreach (Form form in Enum.GetValues<Form>())
            {
                if (!info.Allows(form))
                {
                    continue;
                }
                for (int rs = -4; rs <= 4; rs++)
                {
                    ops[(int)For(new Instruction(info.Op, form, 0, rs, 0))] = info.Op;
                }
            }
        }
        return ops;
    }

    private static Traits[] BuildTraits()
    {
        Traits[] traits = new Traits[(int)Handler.Count];
        for (int i = 0; i < traits.Length; i++)
        {
            traits[i] = For((Handler)i);
        }
        return traits;
    }

    private static Traits For(Handler handler)
    {
        const Traits twoOperands = Traits.ReadsRd | Traits.ReadsRs | Traits.WritesRd;
        const Traits oneOperand = Traits.ReadsRs | Traits.WritesRd;
        const Traits push = Traits.ReadsSp | Traits.WritesSp | Traits.Stores | Traits.Word;
        const Traits load = Traits.WritesRd | Traits.LateResult | Traits.Loads;
        const Traits store = Traits.ReadsRd | Traits.Stores;
        const Traits step = Traits.ReadsRs | Traits.WritesRs;
        switch (handler)
        {
            case Handler.AddReg:
            case Handler.SubReg:
            case Handler.AdcReg:
            case Handler.SbbReg:
            case Handler.Test:
            case Handler.AndReg:
            case Handler.OrReg:
            case Handler.XorReg:
            case Handler.MskReg:
            case Handler.CnsReg:
            case Handler.ShlReg:
            case Handler.ShrReg:
            case Handler.RolReg:
                return twoOperands;
            case Handler.CmpReg:
                return Traits.ReadsRd | Traits.ReadsRs;
            case Handler.CmpImm:
                return Traits.ReadsRs;
            case Handler.MulReg:
            case Handler.MulhReg:
            case Handler.DivReg:
            case Handler.ModReg:
                return twoOperands | Traits.MulDiv;
            case Handler.MulImm:
            case Handler.MulhImm:
            case Handler.DivImm:
            case Handler.ModImm:
                return oneOperand | Traits.MulDiv;
            case Handler.DotReg:
                // Memory adds up the products, so the sum comes as late as a loaded word.
                return twoOperands | Traits.LateResult;
            case Handler.DotImm:
                return oneOperand | Traits.LateResult;
            case Handler.Mulw:
            case Handler.Divm:
                // The result for rd takes the way of a loaded word, so the next instruction has to wait for it.
                return twoOperands | Traits.WritesRs | Traits.LateResult | Traits.MulDiv;
            case Handler.MovReg:
            case Handler.AddImm:
            case Handler.SubImm:
            case Handler.AdcImm:
            case Handler.SbbImm:
            case Handler.Neg:
            case Handler.Abs:
            case Handler.Sgn:
            case Handler.AndImm:
            case Handler.OrImm:
            case Handler.XorImm:
            case Handler.MskImm:
            case Handler.CnsImm:
            case Handler.Daa:
            case Handler.Das:
            case Handler.ShlImm:
            case Handler.ShrImm:
            case Handler.RolImm:
            case Handler.Nti:
            case Handler.Pti:
                return oneOperand;
            case Handler.MovImm:
            case Handler.Set:
            case Handler.Mfs:
                return Traits.WritesRd;
            case Handler.Mts:
                return Traits.ReadsRd;
            case Handler.Illegal:
            case Handler.Outside:
                return Traits.InExecute | Traits.Dropped;
            case Handler.Int:
            case Handler.Reti:
            case Handler.Br3:
                return Traits.InExecute;
            case Handler.DivideByZero:
                return Traits.ReadsRd | Traits.ReadsRs | Traits.InExecute | Traits.Dropped;
            case Handler.Refused:
                return Traits.ReadsRd | Traits.ReadsRs | Traits.Return | Traits.Dropped;
            case Handler.InReg:
                return Traits.ReadsRs | Traits.WritesRd | Traits.LateResult | Traits.Port;
            case Handler.InImm:
                return Traits.WritesRd | Traits.LateResult | Traits.Port;
            case Handler.OutReg:
                return Traits.ReadsRs | Traits.ReadsRd | Traits.Port;
            case Handler.OutImm:
                return Traits.ReadsRd | Traits.Port;
            case Handler.JmpReg:
                return Traits.ReadsRd | Traits.InExecute;
            case Handler.Jmp:
                return Traits.Always;
            case Handler.JmpLt:
            case Handler.JmpEq:
            case Handler.JmpGt:
            case Handler.JmpGe:
            case Handler.JmpNe:
            case Handler.JmpLe:
            case Handler.JmpCs:
            case Handler.JmpCc:
                return Traits.Conditional;
            case Handler.CallReg:
                return push | Traits.ReadsRd | Traits.InExecute;
            case Handler.Call:
                return push | Traits.Always;
            case Handler.CallIf:
                return push | Traits.Conditional;
            case Handler.Ret:
                return Traits.ReadsSp | Traits.WritesSp | Traits.Loads | Traits.Word | Traits.Return;
            case Handler.Djnz:
                return Traits.ReadsRd | Traits.WritesRd | Traits.Conditional;
            case Handler.Ld:
                return load | Traits.Word | Traits.ReadsRs;
            case Handler.Ldt:
                return load | Traits.ReadsRs;
            case Handler.Lda:
                return load | Traits.Word;
            case Handler.Ldta:
                return load;
            case Handler.Swp:
                // No "Loads": what it reads comes over the bus and does not go into the cache.
                return store | Traits.Word | Traits.ReadsRs | Traits.WritesRd | Traits.LateResult;
            case Handler.St:
                return store | Traits.Word | Traits.ReadsRs;
            case Handler.Stt:
                return store | Traits.ReadsRs;
            case Handler.Sta:
                return store | Traits.Word;
            case Handler.Stta:
                return store;
            case Handler.Ldp:
            case Handler.Ldm:
                return load | step | Traits.Word;
            case Handler.Ldtp:
            case Handler.Ldtm:
                return load | step;
            case Handler.Stp:
            case Handler.Stm:
                return store | step | Traits.Word;
            case Handler.Sttp:
            case Handler.Sttm:
                return store | step;
            default:
                return Traits.None;
        }
    }
}

/// <summary>One decoded instruction, kept per address.</summary>
internal struct Decoded
{
    public Handler Handler;

    /// <summary>Register field + 4.</summary>
    public byte Rd;

    public byte Rs;

    /// <summary>Length in trytes.</summary>
    public byte Length;

    /// <summary>The constant; for relative jumps the target address; for BR3 the two offsets as 16-bit halves.</summary>
    public int Value;
}
