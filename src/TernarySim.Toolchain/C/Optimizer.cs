using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Toolchain.C;

/// <summary>Phase 6: makes the linear form shorter and faster without changing what the program does.</summary>
internal static class Optimizer
{
    private const int MaxRounds = 5;

    public static Block?[] Run(IrFunction function)
    {
        Block?[] index = Flow.Clean(function, true);
        Improve(function, ref index);
        LoopOptimizer.Run(function, ref index);
        index = Flow.Clean(function, true);
        Improve(function, ref index);
        ReduceStrength(function);
        CountLoops(function, index);
        index = Flow.Clean(function, true);
        Improve(function, ref index);
        FormSteps(function);
        CountDown(function, index);
        index = Flow.Clean(function, true);
        HoistConstants(function, index);
        return index;
    }

    private static void Improve(IrFunction function, ref Block?[] index)
    {
        for (int round = 0; round < MaxRounds; round++)
        {
            function.CheckSize();
            LocalOptimizer local = new(function, index);
            local.Run();
            index = Flow.Clean(function, true);
            bool removed = RemoveDead(function, index);
            if (!local.Changed && !removed)
            {
                break;
            }
        }
    }

    // ---- dead code ----

    /// <summary>Removes instructions whose result nobody reads, and stores to locals nobody reads.</summary>
    private static bool RemoveDead(IrFunction function, Block?[] index)
    {
        bool changed = false;
        bool[] slotRead = new bool[function.Slots.Count];
        foreach (Block block in function.Blocks)
        {
            foreach (Ins ins in block.Code)
            {
                foreach (Operand operand in (ReadOnlySpan<Operand>)[ins.A, ins.B, ins.C, .. ins.Arguments ?? []])
                {
                    if (operand.Kind == OperandKind.Slot && !(ins.Op == IrOp.Store && operand == ins.A))
                    {
                        slotRead[operand.Id] = true;
                    }
                }
            }
        }
        ulong[]?[] liveOut = Flow.LiveOut(function, index);
        Span<int> uses = stackalloc int[8];
        foreach (Block block in function.Blocks)
        {
            ulong[] live = liveOut[block.Id]!;
            bool removed = false;
            for (int i = block.Code.Count - 1; i >= 0; i--)
            {
                Ins ins = block.Code[i];
                bool wanted = ins.D >= 0 && Bits.Has(live, ins.D);
                bool isDead = (Flow.IsPure(ins) && !wanted)
                    || (ins.Op == IrOp.Mov && ins.A.IsReg && ins.A.Id == ins.D)
                    || (ins.Op == IrOp.Store && !ins.Volatile && ins.A.Kind == OperandKind.Slot
                        && !slotRead[ins.A.Id] && !function.HasAssembly && function.Slots[ins.A.Id].Argument < 0);
                if (isDead)
                {
                    if (ins.Op == IrOp.Store)
                    {
                        function.Slots[ins.A.Id].IsStale = true;
                    }
                    block.Code[i] = Marks.Gone(block.Code, i);
                    removed = true;
                    continue;
                }
                if (ins.Op == IrOp.Call && !wanted)
                {
                    Marks.ForgetResult(ins);
                    ins.D = -1;
                }
                if (ins.Op is IrOp.LoadStep or IrOp.LoadBack && !wanted)
                {
                    // Only the pointer matters.
                    ins.D = ins.A.Id;
                    ins.B = Operand.Const(ins.Op == IrOp.LoadStep ? ins.Size : -ins.Size);
                    ins.Op = IrOp.Add;
                    ins.Size = 0;
                    Marks.ForgetResult(ins);
                    (ins.Makes, ins.Moves) = (ins.Moves, null);
                    changed = true;
                    i++;
                    continue;
                }
                if (ins.D >= 0)
                {
                    Bits.Remove(live, ins.D);
                }
                int count = Flow.Uses(ins, uses);
                for (int k = 0; k < count; k++)
                {
                    Bits.Add(live, uses[k]);
                }
            }
            if (removed)
            {
                Marks.RemoveNops(block.Code);
                changed = true;
            }
        }
        return changed;
    }

    // ---- cheaper arithmetic ----

    /// <summary>
    /// Replaces multiplications and divisions by suitable constants with shifts and additions. MUL and DIV work trit by
    /// trit and take many cycles, the others take one.
    /// </summary>
    private static void ReduceStrength(IrFunction function)
    {
        foreach (Block block in function.Blocks)
        {
            if (!block.Code.Exists(ins => ins.Op is IrOp.Mul or IrOp.Div or IrOp.Mod && ins.B.IsConst))
            {
                continue;
            }
            PairDivisions(function, block);
            List<Ins> old = [.. block.Code];
            block.Code.Clear();
            foreach (Ins ins in old)
            {
                int first = block.Code.Count;
                (Mark[]? before, Mark[]? after, int[]? makes) = (ins.Before, ins.After, ins.Makes);
                bool replaced = ins.B.IsConst && ins.A.IsReg && ins.Op switch
                {
                    IrOp.Mul => Multiply(function, block.Code, ins),
                    IrOp.Div => Divide(function, block.Code, ins),
                    IrOp.Mod => Remainder(function, block.Code, ins),
                    _ => false,
                };
                if (!replaced)
                {
                    block.Code.Add(ins);
                }
                else
                {
                    Marks.Spread(block.Code, first, before, after, makes, ins.D);
                }
                for (int i = first; i < block.Code.Count; i++)
                {
                    block.Code[i].Line = ins.Line;
                    block.Code[i].File = ins.File;
                }
            }
        }
    }

    /// <summary>
    /// n / 10 and n % 10 of the same n: one division of 20 cycles, and the remainder is n - 10q, where 10q takes a shift and an addition. The two may stand
    /// in any order, because a division by a constant can be done early. Only for divisors that need no multiplier.
    /// </summary>
    private static void PairDivisions(IrFunction function, Block block)
    {
        List<Ins> code = block.Code;
        for (int i = 0; i < code.Count; i++)
        {
            Ins first = code[i];
            if (first.Op is not (IrOp.Div or IrOp.Mod) || !first.A.IsReg || !first.B.IsConst || !IsCheapFactor(first.B.Value))
            {
                continue;
            }
            // All the others with the same two numbers, until the number changes.
            List<int> same = [i];
            // Until 2027-01-01 a pointer that steps on (*p++) was not seen as a change, and the remainder belonged to the old number.
            for (int j = i + 1; j < code.Count && code[j - 1].D != first.A.Id && !(Flow.Steps(code[j - 1]) && code[j - 1].A.Id == first.A.Id); j++)
            {
                if (code[j].Op is IrOp.Div or IrOp.Mod && code[j].A == first.A && code[j].B == first.B)
                {
                    same.Add(j);
                }
            }
            if (!same.Exists(at => code[at].Op == IrOp.Div) || !same.Exists(at => code[at].Op == IrOp.Mod))
            {
                continue;
            }
            (Operand number, Operand divisor) = (first.A, first.B);
            Operand quotient = Operand.Reg(function.NewRegister());
            for (int k = same.Count - 1; k >= 0; k--)       // from the end, because places behind an insertion move
            {
                Ins ins = code[same[k]];
                if (ins.Op == IrOp.Div)
                {
                    (ins.Op, ins.A, ins.B) = (IrOp.Mov, quotient, Operand.None);
                    continue;
                }
                Operand product = Operand.Reg(function.NewRegister());
                (ins.Op, ins.B) = (IrOp.Sub, product);
                code.Insert(same[k], new Ins { Op = IrOp.Mul, D = product.Id, A = quotient, B = divisor, Line = ins.Line, File = ins.File });
            }
            code.Insert(i, new Ins { Op = IrOp.Div, D = quotient.Id, A = number, B = divisor, Line = first.Line, File = first.File });
        }
    }

    /// <summary>A constant with two or three trits. Powers of 3 divide without DIV, and more trits need more than MOD takes.</summary>
    private static bool IsCheapFactor(int factor)
    {
        Span<sbyte> trits = stackalloc sbyte[T3.WordTrits];
        T3.ToTrits(factor, trits);
        int used = 0;
        foreach (sbyte trit in trits)
        {
            used += trit != 0 ? 1 : 0;
        }
        return used is 2 or 3;
    }

    private static Operand Put(IrFunction function, List<Ins> code, IrOp op, Operand a, Operand b, int into = -1)
    {
        int result = into >= 0 ? into : function.NewRegister();
        code.Add(new Ins { Op = op, D = result, A = a, B = b });
        return Operand.Reg(result);
    }

    /// <summary>
    /// x * 80 is x * (81 - 1): one shift and one subtraction. Works from the highest trit of the constant down, adding or
    /// subtracting x wherever there is a trit. Constants with more than three trits set are left to MUL.
    /// </summary>
    private static bool Multiply(IrFunction function, List<Ins> code, Ins ins)
    {
        int factor = ins.B.Value;
        Operand x = ins.A;
        int doubles = 0;
        int rest = factor;
        while (rest != 0 && rest % 3 == 0)
        {
            rest /= 3;
            doubles++;
        }
        if (rest is 2 or -2)
        {
            // Twice a number is the number plus itself, better than 3x - x.
            Operand twice = rest == 2 ? Put(function, code, IrOp.Add, x, x) : Put(function, code, IrOp.Add, Put(function, code, IrOp.Neg, x, Operand.None), Operand.None);
            if (rest == -2)
            {
                code[^1].B = code[^1].A;
            }
            Shift(function, code, twice, doubles, ins.D);
            return true;
        }
        Span<sbyte> trits = stackalloc sbyte[T3.WordTrits];
        T3.ToTrits(factor, trits);
        int used = 0;
        int high = 0;
        for (int i = 0; i < trits.Length; i++)
        {
            if (trits[i] != 0)
            {
                used++;
                high = i;
            }
        }
        if (used is 0 or > 3)
        {
            return false;
        }
        Operand sum = trits[high] > 0 ? x : Put(function, code, IrOp.Neg, x, Operand.None);
        int pending = 0;
        for (int i = high - 1; i >= 0; i--)
        {
            pending++;
            if (trits[i] == 0)
            {
                continue;
            }
            sum = Shift(function, code, sum, pending, -1);
            pending = 0;
            sum = Put(function, code, trits[i] > 0 ? IrOp.Add : IrOp.Sub, sum, x);
        }
        Shift(function, code, sum, pending, ins.D);
        return true;
    }

    private static Operand Shift(IrFunction function, List<Ins> code, Operand value, int count, int into)
    {
        while (count > 13)
        {
            value = Put(function, code, IrOp.Shl, value, Operand.Const(13));
            count -= 13;
        }
        if (count > 0)
        {
            return Put(function, code, IrOp.Shl, value, Operand.Const(count), into);
        }
        if (into >= 0)
        {
            code.Add(new Ins { Op = IrOp.Mov, D = into, A = value });
        }
        return value;
    }

    /// <summary>
    /// Division by 3^n that truncates, although a right shift rounds to nearest. The shift went one too far from zero when
    /// the dropped trits point against the sign of the number, and the consensus of the two signs finds that out.
    /// </summary>
    private static bool Divide(IrFunction function, List<Ins> code, Ins ins)
    {
        int divisor = ins.B.Value;
        if (Lowering.PowerOf3(Math.Abs(divisor)) is not (int power and > 0 and <= 13))
        {
            return false;
        }
        Operand x = ins.A;
        int into = divisor > 0 ? ins.D : -1;
        Operand quotient;
        if (power == 1)
        {
            Operand sign = Put(function, code, IrOp.Sign, x, Operand.None);
            quotient = Put(function, code, IrOp.Shr, Put(function, code, IrOp.Sub, x, sign), Operand.Const(1), into);
        }
        else
        {
            Operand against = Against(function, code, x, power);
            Operand near = Put(function, code, IrOp.Shr, x, Operand.Const(power));
            quotient = Put(function, code, IrOp.Sub, near, against, into);
        }
        if (divisor < 0)
        {
            Put(function, code, IrOp.Neg, quotient, Operand.None, ins.D);
        }
        return true;
    }

    private static bool Remainder(IrFunction function, List<Ins> code, Ins ins)
    {
        // The sign of the divisor makes no difference to a truncated remainder.
        if (Lowering.PowerOf3(Math.Abs(ins.B.Value)) is not (int power and > 0 and <= 13))
        {
            return false;
        }
        Operand x = ins.A;
        Operand low = Put(function, code, IrOp.Mask, x, Operand.Const((T3.Pow3(power) - 1) / 2));
        Operand against = Against(function, code, x, power);
        Put(function, code, IrOp.Add, low, Put(function, code, IrOp.Shl, against, Operand.Const(power)), ins.D);
        return true;
    }

    /// <summary>The sign of x when its low trits have the opposite sign, else 0.</summary>
    private static Operand Against(IrFunction function, List<Ins> code, Operand x, int power)
    {
        Operand opposite = Put(function, code, IrOp.Mask, x, Operand.Const(-(T3.Pow3(power) - 1) / 2));
        if (power > 1)
        {
            opposite = Put(function, code, IrOp.Sign, opposite, Operand.None);
        }
        Operand sign = Put(function, code, IrOp.Sign, x, Operand.None);
        return Put(function, code, IrOp.Consensus, sign, opposite);
    }

    // ---- stepping pointers ----

    /// <summary>Joins a load or store through p with a following p += size: the machine does both in one instruction.</summary>
    private static void FormSteps(IrFunction function)
    {
        Span<int> uses = stackalloc int[8];
        foreach (Block block in function.Blocks)
        {
            for (int i = 1; i < block.Code.Count; i++)
            {
                Ins step = block.Code[i];
                if (step.Op != IrOp.Add || !step.A.IsReg || step.A.Id != step.D || !step.B.IsConst || step.B.Value is not (1 or 2))
                {
                    continue;
                }
                int pointer = step.D;
                for (int k = i - 1; k >= 0; k--)
                {
                    Ins access = block.Code[k];
                    bool isAccess = access.Op is IrOp.Load or IrOp.Store && access.A == step.A && access.B.Is(0) && access.Size == step.B.Value;
                    if (isAccess && access.D != pointer && !(access.C.IsReg && access.C.Id == pointer))
                    {
                        access.Op = access.Op == IrOp.Load ? IrOp.LoadStep : IrOp.StoreStep;
                        access.B = Operand.None;
                        access.Moves = step.Makes;
                        Marks.RemoveAt(block.Code, i);
                        i--;
                        break;
                    }
                    int count = Flow.Uses(access, uses);
                    if (uses[..count].Contains(pointer) || access.D == pointer)
                    {
                        break;
                    }
                }
            }
        }
    }

    // ---- loops ----

    /// <summary>The blocks of the loop that a jump from latch back to head closes, or null if it can be entered elsewhere.</summary>
    private static HashSet<int>? LoopBlocks(Block?[] index, Block head, Block latch, int entry)
    {
        HashSet<int> blocks = [head.Id];
        Stack<int> waiting = new();
        waiting.Push(latch.Id);
        while (waiting.TryPop(out int id))
        {
            if (!blocks.Add(id))
            {
                continue;
            }
            if (id == entry || index[id]!.Predecessors.Count == 0)
            {
                return null;
            }
            foreach (int predecessor in index[id]!.Predecessors)
            {
                waiting.Push(predecessor);
            }
        }
        return blocks;
    }

    private static bool Writes(Ins ins, int register)
    {
        return ins.D == register || (Flow.Steps(ins) && ins.A.Id == register);
    }

    /// <summary>
    /// for (i = 0; i &lt; n; i++) with an i that nobody looks at inside the loop only counts rounds. Such a loop gets a
    /// counter that runs down to 0, which DJNZ handles in one instruction.
    /// </summary>
    private static void CountLoops(IrFunction function, Block?[] index)
    {
        Span<int> uses = stackalloc int[8];
        ulong[]?[] liveOut = Flow.LiveOut(function, index);
        foreach (Block latch in function.Blocks.ToArray())
        {
            if (!FindStep(index, latch, 1, out Ins? step, out Ins test, out Block? testBlock) || test.Cond is not (Cond.LT or Cond.NE) || test.T1 == test.T2)
            {
                continue;
            }
            int counter = step!.D;
            Block head = index[test.T1]!;
            Block testing = testBlock ?? latch;
            // Entered from one place that knows the first value and that there is at least one round.
            List<int> outside = [.. head.Predecessors.Where(id => id != testing.Id)];
            if (outside.Count != 1 || (testBlock is not null && testBlock.Predecessors.Count != 1) || !test.B.IsConst)
            {
                continue;
            }
            Block before = index[outside[0]]!;
            HashSet<int>? loop = LoopBlocks(index, head, latch, before.Id);
            if (loop is null || before.End.Op != IrOp.Jump || loop.Contains(test.T2))
            {
                continue;
            }
            Ins? start = before.Code.FindLast(ins => Writes(ins, counter));
            if (start is not { Op: IrOp.Mov, A.IsConst: true } || WantedOutside(loop, counter))
            {
                continue;
            }
            bool isRead = false;
            foreach (int id in loop)
            {
                foreach (Ins ins in index[id]!.Code)
                {
                    int count = Flow.Uses(ins, uses);
                    isRead |= ins != step && ins != test && (uses[..count].Contains(counter) || Writes(ins, counter));
                }
            }
            long rounds = (long)test.B.Value - start.A.Value;
            if (isRead || rounds <= 0 || rounds > T3.WordMax)
            {
                continue;
            }
            int down = function.NewRegister();
            before.Code.Insert(before.Code.Count - 1, new Ins { Op = IrOp.Mov, D = down, A = Operand.Const((int)rounds), Line = start.Line, File = start.File });
            Marks.ForgetResult(step);
            step.D = down;
            step.A = Operand.Reg(down);
            step.B = Operand.Const(-1);
            test.Cond = Cond.NE;
            test.A = Operand.Reg(down);
            test.B = Operand.Zero;
        }

        // break, return and goto leave from the middle, so every way out counts, not only the test.
        bool WantedOutside(HashSet<int> loop, int register)
        {
            List<int> next = [];
            foreach (int id in loop)
            {
                index[id]!.Successors(next);
                foreach (int exit in next)
                {
                    if (!loop.Contains(exit) && Bits.Has(liveIn(index, exit, liveOut), register))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        static ulong[] liveIn(Block?[] index, int id, ulong[]?[] liveOut)
        {
            Block block = index[id]!;
            ulong[] live = (ulong[])liveOut[id]!.Clone();
            Span<int> uses = stackalloc int[8];
            for (int i = block.Code.Count - 1; i >= 0; i--)
            {
                Ins ins = block.Code[i];
                if (ins.D >= 0 && ins.D >> 6 < live.Length)
                {
                    Bits.Remove(live, ins.D);
                }
                int count = Flow.Uses(ins, uses);
                for (int k = 0; k < count; k++)
                {
                    if (uses[k] >> 6 < live.Length)
                    {
                        Bits.Add(live, uses[k]);
                    }
                }
            }
            return live;
        }
    }

    /// <summary>
    /// Looks for i += delta near the end of a block, followed by a test of i that ends the block or is all there is in the
    /// block it jumps to.
    /// </summary>
    private static bool FindStep(Block?[] index, Block latch, int delta, out Ins? step, out Ins test, out Block? testBlock)
    {
        step = null;
        test = latch.End;
        testBlock = null;
        if (test.Op == IrOp.Jump && index[test.T1] is { Code.Count: 1 } target && target != latch)
        {
            testBlock = target;
            test = target.End;
        }
        if (test.Op != IrOp.Branch || !test.A.IsReg)
        {
            return false;
        }
        Span<int> uses = stackalloc int[8];
        for (int i = latch.Code.Count - 1; i >= 0; i--)
        {
            Ins ins = latch.Code[i];
            if (ins == test)
            {
                continue;
            }
            if (Writes(ins, test.A.Id))
            {
                bool isStep = ins.Op == IrOp.Add && ins.A == test.A && ins.B.Is(delta);
                step = isStep ? ins : null;
                return isStep;
            }
            int count = Flow.Uses(ins, uses);
            if (uses[..count].Contains(test.A.Id))
            {
                return false;
            }
        }
        return false;
    }

    /// <summary>i--; if (i != 0) goto loop is one instruction, DJNZ. So is i &gt; 0 when i was positive before.</summary>
    private static void CountDown(IrFunction function, Block?[] index)
    {
        foreach (Block latch in function.Blocks)
        {
            if (!FindStep(index, latch, -1, out Ins? step, out Ins test, out Block? testBlock) || !test.B.Is(0) || test.T1 == test.T2)
            {
                continue;
            }
            if (test.Cond != Cond.NE && !(test.Cond == Cond.GT && StaysPositive(index, latch, test, step!)))
            {
                continue;
            }
            Ins count = new()
            {
                Op = IrOp.CountDown,
                D = step!.D,
                A = step.A,
                T1 = test.T1,
                T2 = test.T2,
                Line = step.Line,
                File = step.File,
                Makes = step.Makes,
            };
            int stepAt = latch.Code.IndexOf(step);
            Marks.RemoveAt(latch.Code, stepAt);
            // The new instruction counts and jumps at once, so what the source does between the two happens behind it.
            Mark[]? late = null;
            for (int i = stepAt; i < latch.Code.Count - 1; i++)
            {
                late = Marks.Join(late, latch.Code[i].Before?.Where(mark => IsMadeBy(step, mark)).ToArray());
                latch.Code[i].Before = latch.Code[i].Before?.Select(mark => IsMadeBy(step, mark) ? new Mark(MarkKind.Lost, mark.Variable) : mark).ToArray();
            }
            Ins end = latch.Code[^1];
            count.After = Marks.Join(Marks.Join(Marks.Join(late, end.Before), end.After), testBlock is null ? null : Marks.Join(test.Before, test.After));
            latch.Code[^1] = count;
            if (testBlock is not null)
            {
                index[test.T1]!.Predecessors.Add(latch.Id);
                index[test.T2]!.Predecessors.Add(latch.Id);
                testBlock.Predecessors.Remove(latch.Id);
            }
        }
    }

    private static bool IsMadeBy(Ins step, Mark mark)
    {
        return mark.Kind == MarkKind.Assigned && step.Makes?.Contains(mark.Assignment) == true;
    }

    private static bool StaysPositive(Block?[] index, Block latch, Ins test, Ins step)
    {
        // Every way into the loop body must have checked that the counter is above 0.
        Block head = index[test.T1]!;
        foreach (int id in head.Predecessors)
        {
            Ins? end = id >= 0 ? index[id]?.End : null;
            if (end is not { Op: IrOp.Branch, Cond: Cond.GT } || end.A != test.A || !end.B.Is(0) || end.T1 != head.Id || end.T2 == head.Id)
            {
                return false;
            }
        }
        if (LoopBlocks(index, head, latch, -1) is not { } loop)
        {
            return false;
        }
        foreach (int id in loop)
        {
            foreach (Ins ins in index[id]!.Code)
            {
                if (ins != step && Writes(ins, step.D))
                {
                    return false;
                }
            }
        }
        return true;
    }

    /// <summary>Constants that a loop stores or passes on are loaded once in front of it, if the loop calls nothing.</summary>
    private static void HoistConstants(IrFunction function, Block?[] index)
    {
        foreach (Block latch in function.Blocks)
        {
            List<int> next = [];
            latch.Successors(next);
            foreach (int id in next.Distinct().ToArray())
            {
                Block head = index[id]!;
                List<int> outside = [.. head.Predecessors.Where(other => other != latch.Id)];
                if (outside.Count != 1 || index[outside[0]] is not { End.Op: IrOp.Jump } before || before.End.T1 != id || before == head)
                {
                    continue;
                }
                if (LoopBlocks(index, head, latch, before.Id) is not { } loop || loop.Contains(before.Id))
                {
                    continue;
                }
                if (loop.Any(item => index[item]!.Code.Exists(ins => ins.Op is IrOp.Call or IrOp.Assembly or IrOp.SystemCall)))
                {
                    continue;
                }
                Dictionary<Operand, int> hoisted = [];
                foreach (int item in loop)
                {
                    foreach (Ins ins in index[item]!.Code)
                    {
                        if (ins.Op is IrOp.Store or IrOp.StoreStep or IrOp.StoreBack or IrOp.PortOut && !ins.C.IsReg)
                        {
                            if (!hoisted.TryGetValue(ins.C, out int register))
                            {
                                if (hoisted.Count == 2)
                                {
                                    continue;
                                }
                                register = function.NewRegister();
                                hoisted[ins.C] = register;
                                before.Code.Insert(before.Code.Count - 1, new Ins { Op = IrOp.Mov, D = register, A = ins.C, Line = before.End.Line, File = before.End.File });
                            }
                            ins.C = Operand.Reg(register);
                        }
                    }
                }
            }
        }
    }
}
