using TernarySim.Isa;

namespace TernarySim.Toolchain.C;

/// <summary>
/// Phase 10b, only with -O2: what a load brings is there one cycle too late for the next instruction. If that needs it, the processor waits. So an instruction
/// that has nothing to do with the two goes between them, from above or from below, and the cycle is not lost.
/// </summary>
internal sealed class Scheduler
{
    /// <summary>So far up or down it looks.</summary>
    private const int Reach = 6;

    private readonly List<CodeLine> _lines;

    private Scheduler(List<CodeLine> lines)
    {
        _lines = lines;
    }

    public static void Run(IrFunction function, List<CodeLine> lines)
    {
        if (function.HasAssembly)
        {
            return;
        }
        Scheduler scheduler = new(lines);
        for (int i = 0; i + 1 < lines.Count; i++)
        {
            if (scheduler.Waits(i, i + 1) && !scheduler.FromBelow(i))
            {
                scheduler.FromAbove(i);
            }
        }
    }

    private static bool IsLoad(CodeLine line)
    {
        return line.Op is Op.Ld or Op.Ldt or Op.Lda or Op.Ldta or Op.Ldp or Op.Ldtp or Op.Ldm or Op.Ldtm;
    }

    private static bool IsStore(CodeLine line)
    {
        return line.Op is Op.St or Op.Stt or Op.Sta or Op.Stta or Op.Stp or Op.Sttp or Op.Stm or Op.Sttm;
    }

    /// <summary>
    /// What works with registers and flags, and loads. Ports, traps, jumps and marks stay where they are, and so do stores and what changes SP or FP: with
    /// these the debugger finds the variables on the stack.
    /// </summary>
    private static bool MayMove(CodeLine line)
    {
        return line is { Kind: LineKind.Instruction, Volatile: false, Before: null, After: null } && MayBePassed(line) && !IsStore(line)
            && !Peephole.Written(line).ContainsAny(Reg.FP, Reg.SP);
    }

    private static bool MayBePassed(CodeLine line)
    {
        return line is { Kind: LineKind.Instruction, Volatile: false }
            && !(line.Op is Op.Jmp or Op.Call or Op.Ret or Op.Br3 or Op.Djnz or Op.Int or Op.Reti or Op.In or Op.Out or Op.Swp or Op.Mfs or Op.Mts or Op.Sei or Op.Hlt or Op.Nop or Op.Ill);
    }

    /// <summary>Whether the second line has to wait for what the first one loads.</summary>
    private bool Waits(int load, int use)
    {
        return load >= 0 && use < _lines.Count && _lines[load].Kind == LineKind.Instruction && _lines[use].Kind == LineKind.Instruction
            // RET counts as a reader of all registers that a caller expects unchanged, but it does not look at them.
            && IsLoad(_lines[load]) && _lines[use].Op != Op.Ret && Peephole.Reads(_lines[use], _lines[load].Rd);
    }

    private bool FromBelow(int load)
    {
        for (int k = load + 2; k < _lines.Count && k <= load + Reach; k++)
        {
            CodeLine line = _lines[k];
            if (MayMove(line) && IsFree(line, load + 1, k) && !Peephole.Reads(line, _lines[load].Rd) && !LosesFlags(line, load + 1, k, k + 1)
                && !Waits(k - 1, k + 1) && !(IsLoad(line) && Peephole.Reads(_lines[load + 1], line.Rd)))
            {
                Move(k, load + 1);
                return true;
            }
            if (!MayBePassed(line))
            {
                break;
            }
        }
        return false;
    }

    private void FromAbove(int load)
    {
        for (int k = load - 1; k >= 0 && k >= load - Reach; k--)
        {
            CodeLine line = _lines[k];
            if (MayMove(line) && IsFree(line, k + 1, load + 1) && !LosesFlags(line, k + 1, load + 1, load + 1)
                && !Waits(k - 1, k + 1) && !(IsLoad(line) && Peephole.Reads(_lines[load + 1], line.Rd)))
            {
                Move(k, load);
                return;
            }
            if (!MayBePassed(line))
            {
                break;
            }
        }
    }

    /// <summary>Whether the line has nothing to do with any of the lines from..to-1.</summary>
    private bool IsFree(CodeLine line, int from, int to)
    {
        for (int i = from; i < to; i++)
        {
            CodeLine other = _lines[i];
            if (!MayBePassed(other))
            {
                return false;
            }
            foreach (Reg register in Peephole.Written(line))
            {
                if (Peephole.Reads(other, register) || Peephole.Written(other).Contains(register))
                {
                    return false;
                }
            }
            foreach (Reg register in Peephole.Written(other))
            {
                if (Peephole.Reads(line, register))
                {
                    return false;
                }
            }
            bool memory = (IsStore(line) && (IsLoad(other) || IsStore(other))) || (IsLoad(line) && IsStore(other));
            bool flags = (SetsFlags(line) && ReadsFlags(other)) || (ReadsFlags(line) && SetsFlags(other));
            if (memory || flags)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>When both the line and one that it passes set the flags, others are left at the end. Then nobody may want them from <paramref name="after"/> on.</summary>
    private bool LosesFlags(CodeLine line, int from, int to, int after)
    {
        if (!SetsFlags(line) || !_lines.GetRange(from, to - from).Exists(SetsFlags))
        {
            return false;
        }
        for (int i = after; i < _lines.Count; i++)
        {
            CodeLine next = _lines[i];
            if (next.Kind == LineKind.Label)
            {
                // No flags go through a label: the peephole step looks for them only in front of it.
                return false;
            }
            if (next.Kind != LineKind.Instruction || ReadsFlags(next))
            {
                return true;
            }
            if (SetsFlags(next) || next.Op is Op.Call or Op.Ret or Op.Int or Op.Jmp)
            {
                return false;
            }
        }
        return false;
    }

    private static bool SetsFlags(CodeLine line)
    {
        return line.Kind == LineKind.Instruction && InstructionSet.Get(line.Op).SetsFlags;
    }

    private static bool ReadsFlags(CodeLine line)
    {
        return line.Op is Op.Adc or Op.Sbb or Op.Daa or Op.Das or Op.Set or Op.Br3 or Op.Mfs || (line.Op is Op.Jmp or Op.Ret or Op.Call && line.Cond != Cond.AL);
    }

    /// <summary>The line counts as part of its new neighbours, so that a walk through the source does not jump to and fro.</summary>
    private void Move(int from, int to)
    {
        CodeLine line = _lines[from];
        CodeLine beside = _lines[to < from ? to : to - 1 < from ? to : to - 1];
        line.Line = beside.Line;
        line.File = beside.File;
        _lines.RemoveAt(from);
        _lines.Insert(to, line);
    }
}
