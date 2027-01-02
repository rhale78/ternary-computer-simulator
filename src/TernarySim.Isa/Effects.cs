using TernarySim.Core;

namespace TernarySim.Isa;

public enum PlaceKind
{
    Register,
    Flag,
    Special,
    Memory,
    Port,
    Pc,

    /// <summary>One of the 27 entries of the page guard.</summary>
    Guard,
}

/// <summary>The trits of FLAGS, lowest first.</summary>
public enum Flag
{
    S,
    C,
    I,
    M,
}

/// <summary>One place that an instruction reads or writes.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Number">Field value of a register or special register, a <see cref="Flag"/>, or the address of memory and ports.</param>
/// <param name="Base">Memory and ports: the register whose value is added to the number, or null.</param>
/// <param name="IsTryte">Memory: one tryte instead of a word.</param>
public readonly record struct Place(PlaceKind Kind, int Number, int? Base = null, bool IsTryte = false)
{
    public static readonly Place Pc = new Place(PlaceKind.Pc, 0);

    /// <param name="registers">SP to E, as in CpuState.</param>
    public int AddressWith(ReadOnlySpan<int> registers)
    {
        return Base is int register ? T3.Wrap18((long)registers[register + 4] + Number) : Number;
    }
}

/// <summary>
/// What each instruction reads and writes, straight from docs/spec/01-isa.md. PC moves with every instruction, so it is only
/// named where an instruction may send it somewhere else.
/// </summary>
public static class Effects
{
    private static readonly Place[] AllFlags = [Of(Flag.S), Of(Flag.C), Of(Flag.I), Of(Flag.M)];

    /// <summary>What every trap writes, also one that an instruction runs into because it is refused.</summary>
    public static readonly IReadOnlyList<Place> OfTrap =
        [Place.Pc, Of(SpecialReg.Epc), Of(SpecialReg.Efl), Of(SpecialReg.Cause), Of(Flag.I), Of(Flag.M)];

    public static Place[] Reads(Instruction i)
    {
        if (!i.IsLegal)
        {
            return [Of(SpecialReg.Ivec), .. AllFlags];
        }
        OpInfo info = InstructionSet.Get(i.Op);
        bool registerForm = i.Form == Form.R;
        Place rd = Register(i.Rd);
        Place rs = Register(i.Rs);
        switch (info.Shape)
        {
            case Shape.Alu:
            case Shape.Pair:
            case Shape.Compare:
            {
                Place[] operands = registerForm && i.Rd != i.Rs ? [rd, rs] : [rs];
                return i.Op is Op.Adc or Op.Sbb ? [.. operands, Of(Flag.C)] : operands;
            }
            case Shape.Move:
                return registerForm ? [rs] : [];
            case Shape.Unary:
                return i.Op is Op.Daa or Op.Das ? [rs, Of(Flag.S)] : [rs];
            case Shape.SetCond:
                return Condition((Cond)i.Rs);
            case Shape.Jump:
            {
                List<Place> places = [.. Condition((Cond)i.Rs)];
                if (registerForm)
                {
                    places.Add(rd);
                }
                if (i.Op == Op.Call && !(registerForm && i.Rd == (int)Reg.SP))
                {
                    places.Add(Register((int)Reg.SP));
                }
                return places.ToArray();
            }
            case Shape.Return:
                return [.. Condition((Cond)i.Rs), Register((int)Reg.SP), Memory(i, 0, (int)Reg.SP)];
            case Shape.ThreeWay:
                return [Of(Flag.S)];
            case Shape.CountLoop:
                return [rd];
            case Shape.Load:
                return [rs, Memory(i, i.Imm, i.Rs)];
            case Shape.Swap:
                return i.Rd == i.Rs ? [rs, Memory(i, i.Imm, i.Rs)] : [rd, rs, Memory(i, i.Imm, i.Rs)];
            case Shape.Store:
            case Shape.StorePostInc:
            case Shape.StorePreDec:
                return i.Rd == i.Rs ? [rs] : [rd, rs];
            case Shape.LoadAbsolute:
                return [Memory(i, i.Imm, null)];
            case Shape.StoreAbsolute:
                return [rd];
            case Shape.LoadPostInc:
                return [rs, Memory(i, 0, i.Rs)];
            case Shape.LoadPreDec:
                return [rs, Memory(i, -Step(info), i.Rs)];
            case Shape.PortIn:
                return registerForm ? [rs, Port(i)] : [Port(i)];
            case Shape.PortOut:
                return registerForm && i.Rd != i.Rs ? [rd, rs] : [rd];
            case Shape.Trap:
                return [Of(SpecialReg.Ivec), .. AllFlags];
            case Shape.ReadSpecial:
                return (SpecialReg)i.Rs == SpecialReg.Flags ? AllFlags : [Of((SpecialReg)i.Rs)];
            case Shape.WriteSpecial:
                // 2026-12-26: also for CYC. Its writes were ignored, now they go into FRAME.
                return [rd];
            default:
                return i.Op == Op.Reti ? [Of(SpecialReg.Epc), Of(SpecialReg.Efl)] : [];
        }
    }

    /// <summary>All that it may write. What a condition really lets happen is told by <see cref="WritesNow"/>.</summary>
    public static Place[] Writes(Instruction i)
    {
        if (!i.IsLegal)
        {
            return [.. OfTrap];
        }
        OpInfo info = InstructionSet.Get(i.Op);
        Place rd = Register(i.Rd);
        Place rs = Register(i.Rs);
        switch (info.Shape)
        {
            case Shape.Alu when !info.SetsFlags:
                return [rd];
            case Shape.Alu:
            case Shape.Unary:
                return [rd, Of(Flag.S), Of(Flag.C)];
            case Shape.Pair:
                return i.Rd == i.Rs ? [rd, Of(Flag.S), Of(Flag.C)] : [rd, rs, Of(Flag.S), Of(Flag.C)];
            case Shape.Compare:
                return [Of(Flag.S), Of(Flag.C)];
            case Shape.Move:
            case Shape.SetCond:
            case Shape.Load:
            case Shape.LoadAbsolute:
            case Shape.PortIn:
            case Shape.ReadSpecial:
                return [rd];
            case Shape.Jump:
                return i.Op == Op.Call ? [Place.Pc, Register((int)Reg.SP), Memory(i, -2, (int)Reg.SP)] : [Place.Pc];
            case Shape.Return:
                return [Place.Pc, Register((int)Reg.SP)];
            case Shape.ThreeWay:
                return [Place.Pc];
            case Shape.CountLoop:
                return [rd, Place.Pc];
            case Shape.Swap:
                return [rd, Memory(i, i.Imm, i.Rs)];
            case Shape.Store:
                return [Memory(i, i.Imm, i.Rs)];
            case Shape.StoreAbsolute:
                return [Memory(i, i.Imm, null)];
            case Shape.LoadPostInc:
            case Shape.LoadPreDec:
                return i.Rd == i.Rs ? [rd] : [rd, rs];
            case Shape.StorePostInc:
                return [Memory(i, 0, i.Rs), rs];
            case Shape.StorePreDec:
                return [Memory(i, -Step(info), i.Rs), rs];
            case Shape.PortOut:
                return [Port(i)];
            case Shape.Trap:
                return [.. OfTrap];
            case Shape.SetInterrupt:
                return [Of(Flag.I)];
            case Shape.WriteSpecial:
                return (SpecialReg)i.Rs switch
                {
                    SpecialReg.Flags => AllFlags,
                    SpecialReg.Cyc => [],
                    SpecialReg.Cause => [new Place(PlaceKind.Guard, 0)],
                    _ => [Of((SpecialReg)i.Rs)],
                };
            default:
                return i.Op == Op.Reti ? [Place.Pc, .. AllFlags] : [];
        }
    }

    /// <summary>What it writes when it runs in this state and is not refused.</summary>
    /// <param name="i">The instruction.</param>
    /// <param name="registers">SP to E, as they are before it.</param>
    /// <param name="s">The sign flag before it.</param>
    /// <param name="c">The carry flag before it.</param>
    public static Place[] WritesNow(Instruction i, ReadOnlySpan<int> registers, int s, int c)
    {
        if (i.IsLegal)
        {
            switch (InstructionSet.Get(i.Op).Shape)
            {
                case Shape.Jump:
                case Shape.Return:
                    return Semantics.Holds((Cond)i.Rs, s, c) ? Writes(i) : [];
                case Shape.ThreeWay:
                    return s == 0 ? [] : Writes(i);
                case Shape.CountLoop:
                    return registers[i.Rd + 4] == 1 ? [Register(i.Rd)] : Writes(i);
            }
        }
        return Writes(i);
    }

    private static Place[] Condition(Cond condition)
    {
        return condition switch
        {
            Cond.AL => [],
            Cond.CS or Cond.CC => [Of(Flag.C)],
            _ => [Of(Flag.S)],
        };
    }

    private static int Step(OpInfo info)
    {
        return info.IsTryteAccess ? 1 : 2;
    }

    private static Place Register(int field)
    {
        return new Place(PlaceKind.Register, field);
    }

    private static Place Of(Flag flag)
    {
        return new Place(PlaceKind.Flag, (int)flag);
    }

    private static Place Of(SpecialReg register)
    {
        return new Place(PlaceKind.Special, (int)register);
    }

    private static Place Memory(Instruction i, int offset, int? register)
    {
        return new Place(PlaceKind.Memory, offset, register, InstructionSet.Get(i.Op).IsTryteAccess);
    }

    private static Place Port(Instruction i)
    {
        return i.Form == Form.R ? new Place(PlaceKind.Port, 0, i.Rs) : new Place(PlaceKind.Port, i.Imm);
    }
}
