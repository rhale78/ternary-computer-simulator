namespace TernarySim.Toolchain.C;

internal enum MarkKind : byte
{
    /// <summary>From here on the variable has the value that assignment number Assignment made.</summary>
    Assigned,

    /// <summary>The variable is in its own place on the stack from here on.</summary>
    Stored,

    /// <summary>Declared without a first value.</summary>
    Unset,

    /// <summary>The compiler lost track of the variable.</summary>
    Lost,

    /// <summary>Register number Variable holds what assignment number Assignment made.</summary>
    Holds,

    /// <summary>The same for slot number Variable.</summary>
    InSlot,

    /// <summary>The instruction that made the value of assignment number Assignment is gone, so what a register still has from it is old.</summary>
    Forget,
}

/// <summary>
/// A moment in the life of a variable, for the debugger. Marks hang on instructions and change nothing in the code. The optimiser may move,
/// change or drop the instruction that makes a value, but the mark stays where the source has the assignment.
/// </summary>
/// <param name="Kind">What happens.</param>
/// <param name="Variable">Number of the variable in <see cref="IrFunction.Variables"/>, or of a register or slot.</param>
/// <param name="Assignment">Number of the assignment in this function.</param>
/// <param name="Known">The value, when it is a constant.</param>
/// <param name="Same">The assignment only copied this variable, or -1.</param>
internal readonly record struct Mark(MarkKind Kind, int Variable, int Assignment = 0, Operand Known = default, int Same = -1);

/// <summary>A local variable or parameter as the debugger shall see it.</summary>
internal sealed class TrackedVariable
{
    public required Symbol Symbol { get; init; }

    /// <summary>The slot it lives in, or -1 for a register.</summary>
    public int Slot { get; init; } = -1;

    /// <summary>Its slot holds it at all times: arrays, structs, and what a pointer may reach.</summary>
    public bool AlwaysInMemory { get; init; }

    public int Size => Symbol.Type.Size;
}

/// <summary>
/// Keeps the marks right while a phase removes instructions. Whoever forgets to tell loses information, and the debugger says that a value
/// is not known; so lists of marks are never changed in place, and an instruction whose result changes its meaning loses its assignments.
/// </summary>
internal static class Marks
{
    public static Mark[]? Join(Mark[]? first, Mark[]? second)
    {
        return first is null ? second : second is null ? first : [.. first, .. second];
    }

    public static int[]? Join(int[]? first, int[]? second)
    {
        return first is null ? second : second is null ? first : [.. first.Union(second)];
    }

    /// <summary>All marks of an instruction that is gone, in front of those of the one that comes next.</summary>
    public static void Pass(Ins from, Ins to)
    {
        to.Before = Join(Join(from.Before, from.After), to.Before);
    }

    /// <summary>The way to a place no longer leads past these marks, but not every way: nobody knows the variables there.</summary>
    public static Mark[]? AsLost(Mark[]? marks)
    {
        return marks is null ? null : [.. marks.Select(mark => mark.Kind is MarkKind.Holds or MarkKind.InSlot or MarkKind.Forget
            ? new Mark(MarkKind.Forget, -1, mark.Assignment)
            : new Mark(MarkKind.Lost, mark.Variable))];
    }

    /// <summary>For an instruction that no longer makes these values.</summary>
    public static Mark[]? Forget(int[]? made)
    {
        return made is null ? null : [.. made.Select(assignment => new Mark(MarkKind.Forget, -1, assignment))];
    }

    /// <summary>The instruction now makes something else than the source says.</summary>
    public static void ForgetResult(Ins ins)
    {
        ins.Before = Join(ins.Before, Forget(ins.Makes));
        ins.Makes = null;
    }

    /// <summary>What to say in place of an instruction that nobody needs.</summary>
    public static Mark[]? InsteadOf(Ins ins)
    {
        if (ins.Makes is not null && ins is { Op: IrOp.Load, A: { Kind: OperandKind.Slot, Value: 0 } } && (ins.B.IsNone || ins.B.Is(0)))
        {
            return [.. ins.Makes.Select(assignment => new Mark(MarkKind.InSlot, ins.A.Id, assignment))];
        }
        return Forget(ins.Makes);
    }

    /// <summary>Instead of an instruction whose result nobody reads: a Nop with its marks. What it said about values goes where it can.</summary>
    public static Ins Gone(List<Ins> code, int index)
    {
        Ins ins = code[index];
        bool isGiven = false;
        if (ins.Makes is not null && ins.Op == IrOp.Mov)
        {
            if (ins.A.IsReg)
            {
                isGiven = GiveToSource(code, index, ins.A.Id, ins.Makes);
            }
            else if (ins.A.Kind is OperandKind.Const or OperandKind.Label)
            {
                NoteConstant(code, index, ins.A, ins.Makes);
            }
        }
        Mark[]? before = isGiven ? ins.Before : Join(ins.Before, InsteadOf(ins));
        return new Ins { Op = IrOp.Nop, Before = before, After = ins.After, Line = ins.Line, File = ins.File };
    }

    /// <summary>The copy is not needed because the original serves as well. So the original holds the value of the variable.</summary>
    private static bool GiveToSource(List<Ins> code, int index, int source, int[] made)
    {
        for (int i = index - 1; i >= 0; i--)
        {
            if (code[i].D == source)
            {
                code[i].Makes = Join(code[i].Makes, made);
                return true;
            }
            if (Flow.Steps(code[i]) && code[i].A.Id == source)
            {
                code[i].Moves = Join(code[i].Moves, made);
                return true;
            }
        }
        return false;
    }

    /// <summary>The number was put in wherever the variable was read, and is nowhere in the machine now. The mark remembers it.</summary>
    private static void NoteConstant(List<Ins> code, int index, Operand value, int[] made)
    {
        foreach (int assignment in made)
        {
            for (int i = index + 1; i < code.Count; i++)
            {
                Mark[]? marks = code[i].Before;
                int at = marks is null ? -1 : Array.FindIndex(marks, mark => mark.Kind == MarkKind.Assigned && mark.Assignment == assignment);
                if (at >= 0)
                {
                    Mark[] changed = [.. marks!];
                    changed[at] = changed[at] with { Known = value };
                    code[i].Before = changed;
                    break;
                }
                if (code[i].Makes?.Contains(assignment) == true || code[i].Moves?.Contains(assignment) == true)
                {
                    break;
                }
            }
        }
    }

    /// <summary>Removes every Nop. Its marks go to the instruction behind it; a block always ends with one that stays.</summary>
    public static void RemoveNops(List<Ins> code)
    {
        for (int i = 0; i + 1 < code.Count; i++)
        {
            if (code[i].Op == IrOp.Nop && (code[i].Before ?? code[i].After) is not null)
            {
                Pass(code[i], code[i + 1]);
            }
        }
        code.RemoveAll(ins => ins.Op == IrOp.Nop);
    }

    public static void RemoveAt(List<Ins> code, int index)
    {
        if (index + 1 < code.Count)
        {
            Pass(code[index], code[index + 1]);
        }
        code.RemoveAt(index);
    }

    /// <summary>
    /// After one instruction became several: the first gets the marks before it, the last those behind it, and the last one that writes the
    /// result says what it makes.
    /// </summary>
    /// <returns>When nothing was written, the marks that have to go to the next instruction.</returns>
    public static Mark[]? Spread(List<Ins> code, int first, Mark[]? before, Mark[]? after, int[]? makes, int result)
    {
        if (first >= code.Count)
        {
            return Join(Join(before, Forget(makes)), after);
        }
        code[first].Before = Join(before, code[first].Before);
        code[^1].After = Join(code[^1].After, after);
        if (makes is not null)
        {
            int last = code.FindLastIndex(ins => ins.D == result);
            if (last >= first)
            {
                code[last].Makes = makes;
            }
            else
            {
                code[first].Before = Join(code[first].Before, Forget(makes));
            }
        }
        return null;
    }

    // ---- the same for finished instructions ----

    public static void RemoveAt(List<CodeLine> lines, int index)
    {
        if (index + 1 < lines.Count)
        {
            CodeLine from = lines[index];
            CodeLine to = lines[index + 1];
            to.Before = Join(Join(Join(from.Before, Join(Forget(from.Makes), Forget(from.Moves))), from.After), to.Before);
        }
        lines.RemoveAt(index);
    }
}
