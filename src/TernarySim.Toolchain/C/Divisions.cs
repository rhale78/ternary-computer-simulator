namespace TernarySim.Toolchain.C;

/// <summary>
/// Phase 6c, only with -O2: n / d and n % d of the same two numbers are one calculation for the processor. DIVM leaves the quotient where the divisor was
/// and the remainder where the number was, in 20 cycles and not 40. What a shift or a small multiplication does better is gone already, see
/// PairDivisions in <see cref="Optimizer"/>.
/// </summary>
internal static class Divisions
{
    public static void Run(IrFunction function)
    {
        foreach (Block block in function.Blocks)
        {
            for (int i = 0; i < block.Code.Count; i++)
            {
                if (block.Code[i] is { Op: IrOp.Div or IrOp.Mod, A.IsReg: true })
                {
                    Join(function, block.Code, i);
                }
            }
        }
    }

    private static void Join(IrFunction function, List<Ins> code, int first)
    {
        (Operand number, Operand divisor) = (code[first].A, code[first].B);
        List<int> same = [first];
        for (int i = first + 1; i < code.Count && !Changes(code[i - 1], number) && !Changes(code[i - 1], divisor); i++)
        {
            if (code[i].Op is IrOp.Div or IrOp.Mod && code[i].A == number && code[i].B == divisor)
            {
                same.Add(i);
            }
        }
        if (!same.Exists(at => code[at].Op == IrOp.Div) || !same.Exists(at => code[at].Op == IrOp.Mod))
        {
            return;
        }
        Operand quotient = Operand.Reg(function.NewRegister());
        Operand remainder = Operand.Reg(function.NewRegister());
        foreach (int at in same)
        {
            Ins ins = code[at];
            (ins.Op, ins.A, ins.B) = (IrOp.Mov, ins.Op == IrOp.Div ? quotient : remainder, Operand.None);
        }
        (int line, string file) = (code[first].Line, code[first].File);
        code.InsertRange(first,
        [
            new Ins { Op = IrOp.Mov, D = remainder.Id, A = number, Line = line, File = file },
            new Ins { Op = IrOp.Mov, D = quotient.Id, A = divisor, Line = line, File = file },
            new Ins { Op = IrOp.DivideBoth, D = quotient.Id, A = remainder, B = quotient, Line = line, File = file },
        ]);
    }

    private static bool Changes(Ins ins, Operand operand)
    {
        return operand.IsReg && (ins.D == operand.Id || (Flow.Steps(ins) && ins.A.Id == operand.Id));
    }
}
