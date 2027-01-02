using TernarySim.Core;

namespace TernarySim.Isa;

/// <summary>Turns instructions back into assembly text that the assembler accepts.</summary>
public static class Disassembler
{
    /// <param name="instruction">The instruction to print.</param>
    /// <param name="address">Its own address, used to work out branch targets.</param>
    /// <param name="symbols">Optional lookup from an address to a symbol name.</param>
    public static string Format(Instruction instruction, int address, Func<int, string?>? symbols = null)
    {
        if (!instruction.IsLegal)
        {
            return "ILL";
        }
        OpInfo info = InstructionSet.Get(instruction.Op);
        string rd = RegisterName(instruction.Rd);
        string rs = RegisterName(instruction.Rs);
        int next = T3.Wrap18((long)address + instruction.Length);
        bool registerForm = instruction.Form == Form.R;
        switch (info.Shape)
        {
            case Shape.Move:
                return registerForm ? $"{info.Name} {rd}, {rs}" : $"{info.Name} {rd}, {Constant(instruction, symbols)}";
            case Shape.Alu:
                if (registerForm)
                {
                    return $"{info.Name} {rd}, {rs}";
                }
                return instruction.Rd == instruction.Rs
                    ? $"{info.Name} {rd}, {Constant(instruction, symbols)}"
                    : $"{info.Name} {rd}, {rs}, {Constant(instruction, symbols)}";
            case Shape.Pair:
                return $"{info.Name} {rd}, {rs}";
            case Shape.Compare:
                return registerForm ? $"{info.Name} {rd}, {rs}" : $"{info.Name} {rs}, {Constant(instruction, symbols)}";
            case Shape.Unary:
                return instruction.Rd == instruction.Rs ? $"{info.Name} {rd}" : $"{info.Name} {rd}, {rs}";
            case Shape.SetCond:
                return $"SET{(Cond)instruction.Rs} {rd}";
            case Shape.Jump:
            {
                string name = JumpName(instruction.Op, (Cond)instruction.Rs);
                return registerForm ? $"{name} [{rd}]" : $"{name} {Target(next, instruction.Imm, symbols)}";
            }
            case Shape.Return:
                return instruction.Rs == 0 ? "RET" : $"RET{(Cond)instruction.Rs}";
            case Shape.ThreeWay:
                return $"BR3 {Target(next, instruction.ImmLow, symbols)}, {Target(next, instruction.ImmHigh, symbols)}";
            case Shape.CountLoop:
                return $"DJNZ {rd}, {Target(next, instruction.Imm, symbols)}";
            case Shape.Load:
            case Shape.Swap:
                return $"{info.Name} {rd}, {Memory(instruction, rs)}";
            case Shape.Store:
                return $"{info.Name} {Memory(instruction, rs)}, {rd}";
            case Shape.LoadAbsolute:
                return $"{(info.IsTryteAccess ? "LDT" : "LD")} {rd}, [{Constant(instruction, symbols)}]";
            case Shape.StoreAbsolute:
                return $"{(info.IsTryteAccess ? "STT" : "ST")} [{Constant(instruction, symbols)}], {rd}";
            case Shape.LoadPostInc:
                return instruction.Op == Op.Ldp && instruction.Rs == (int)Reg.SP
                    ? $"POP {rd}"
                    : $"{(info.IsTryteAccess ? "LDT" : "LD")} {rd}, [{rs}]+";
            case Shape.StorePostInc:
                return $"{(info.IsTryteAccess ? "STT" : "ST")} [{rs}]+, {rd}";
            case Shape.LoadPreDec:
                return $"{(info.IsTryteAccess ? "LDT" : "LD")} {rd}, -[{rs}]";
            case Shape.StorePreDec:
                return instruction.Op == Op.Stm && instruction.Rs == (int)Reg.SP
                    ? $"PUSH {rd}"
                    : $"{(info.IsTryteAccess ? "STT" : "ST")} -[{rs}], {rd}";
            case Shape.PortIn:
                return registerForm ? $"IN {rd}, [{rs}]" : $"IN {rd}, {instruction.Imm}";
            case Shape.PortOut:
                return registerForm ? $"OUT [{rs}], {rd}" : $"OUT {instruction.Imm}, {rd}";
            case Shape.Trap:
                return $"INT {instruction.Imm}";
            case Shape.SetInterrupt:
                return T3.GetTrit(instruction.Rs, 0) > 0 ? "EI" : "DI";
            case Shape.ReadSpecial:
                return $"MFS {rd}, {SpecialName(instruction.Rs)}";
            case Shape.WriteSpecial:
                return $"MTS {SpecialName(instruction.Rs)}, {rd}";
            default:
                return info.Name;
        }
    }

    public static string RegisterName(int field)
    {
        return ((Reg)field).ToString();
    }

    public static string SpecialName(int field)
    {
        return ((SpecialReg)field).ToString().ToUpperInvariant();
    }

    private static string JumpName(Op op, Cond cond)
    {
        if (op == Op.Jmp)
        {
            return cond == Cond.AL ? "JMP" : "J" + cond;
        }
        return cond == Cond.AL ? "CALL" : "CALL" + cond;
    }

    private static string Constant(Instruction instruction, Func<int, string?>? symbols)
    {
        string? symbol = instruction.Form == Form.L ? symbols?.Invoke(instruction.Imm) : null;
        return symbol ?? instruction.Imm.ToString();
    }

    private static string Target(int next, int offset, Func<int, string?>? symbols)
    {
        int target = T3.Wrap18((long)next + offset);
        return symbols?.Invoke(target) ?? target.ToString();
    }

    private static string Memory(Instruction instruction, string register)
    {
        if (instruction.Form == Form.R)
        {
            return $"[{register}]";
        }
        return instruction.Imm < 0 ? $"[{register}{instruction.Imm}]" : $"[{register}+{instruction.Imm}]";
    }
}
