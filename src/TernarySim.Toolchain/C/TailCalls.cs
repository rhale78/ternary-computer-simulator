namespace TernarySim.Toolchain.C;

/// <summary>
/// Phase 6b, only with -O2: a call that is the last thing a function does becomes a jump. The arguments go where the own ones were, and the other function
/// returns straight to our caller. A function whose only calls are of this kind needs no stack frame any more.
/// </summary>
internal static class TailCalls
{
    /// <summary>Returns the blocks by number, as <see cref="Flow.Clean"/> does.</summary>
    public static Block?[] Run(IrFunction function, Block?[] index)
    {
        if (function.HasAssembly || function.TakesVariableArguments || function.Slots.Exists(slot => slot.Escapes) || ComesBackTwice(function))
        {
            return index;
        }
        if (ReturnAtOnce(function, index))
        {
            index = Flow.Clean(function, true);
        }
        int[] places = PlacesOfArguments(function);
        int[] writes = new int[function.RegisterCount];
        bool[] comesFromPlace = new bool[function.RegisterCount];
        foreach (Ins ins in function.Blocks.SelectMany(block => block.Code))
        {
            if (ins.D >= 0)
            {
                writes[ins.D]++;
                // A char takes only a tryte of what the caller left, so the word there is another number.
                comesFromPlace[ins.D] |= ins is { Op: IrOp.Load, Size: 2, A: { Kind: OperandKind.Slot, Value: 0 }, B.IsNone: true } && ins.A.Id == function.HomeSlot[ins.D];
            }
            if (Flow.Steps(ins))
            {
                writes[ins.A.Id]++;
            }
        }
        // 2027-01-01: one write was enough. But when nobody reads the first value, its load is gone, and the one write is a new value.
        bool[] unchanged = [.. writes.Select((count, register) => count == 1 && comesFromPlace[register])];
        foreach (Block block in function.Blocks)
        {
            Change(function, block, places, unchanged);
        }
        return index;
    }

    /// <summary>After setjmp the function can go on once more from there, and then it needs its arguments and its place on the stack.</summary>
    internal static bool ComesBackTwice(IrFunction function)
    {
        return function.Blocks.Exists(block => block.Code.Exists(ins => ins is { Op: IrOp.Call, A: { Kind: OperandKind.Label, Name: "setjmp" } }));
    }

    /// <summary>In return a ? f() : b; the call and the other way meet before the return. The call gets a return of its own.</summary>
    private static bool ReturnAtOnce(IrFunction function, Block?[] index)
    {
        bool changed = false;
        foreach (Block block in function.Blocks)
        {
            if (block.Code.Count < 2 || block.End is not { Op: IrOp.Jump } jump || block.Code[^2] is not { Op: IrOp.Call } call)
            {
                continue;
            }
            Block target = index[jump.T1]!;
            if (target.Code.Count == 1 && target.End is { Op: IrOp.Return, Before: null } end && (end.A.IsNone ? call.D < 0 : end.A.IsReg && end.A.Id == call.D))
            {
                block.Code[^1] = new Ins { Op = IrOp.Return, A = end.A, Line = end.Line, File = end.File, Before = jump.Before, After = Marks.Join(jump.After, end.After) };
                changed = true;
            }
        }
        return changed;
    }

    /// <summary>For each argument the slot in which the caller left it.</summary>
    private static int[] PlacesOfArguments(IrFunction function)
    {
        int[] places = new int[function.Slots.Count(slot => slot.Argument >= 0)];
        for (int i = 0; i < function.Slots.Count; i++)
        {
            if (function.Slots[i].Argument >= 0)
            {
                places[function.Slots[i].Argument] = i;
            }
        }
        return places;
    }

    private static void Change(IrFunction function, Block block, int[] places, bool[] unchanged)
    {
        List<Ins> code = block.Code;
        if (code.Count < 2 || code[^1].Op != IrOp.Return || code[^2] is not { Op: IrOp.Call, A.Kind: OperandKind.Label } call || call.Size > places.Length)
        {
            return;
        }
        Ins end = code[^1];
        bool givesResult = end.A.IsNone ? call.D < 0 : end.A.IsReg && end.A.Id == call.D;
        if (!givesResult || call.After is not null || end.Before is not null)
        {
            return;
        }

        // Its arguments, the first one last, perhaps with other calls and their arguments between.
        Ins[] arguments = new Ins[call.Size];
        int found = 0;
        int others = 0;
        for (int i = code.Count - 3; i >= 0 && found < call.Size; i--)
        {
            if (code[i].Op == IrOp.Call)
            {
                others += code[i].Size;
            }
            else if (code[i].Op == IrOp.Push && others > 0)
            {
                others--;
            }
            else if (code[i].Op == IrOp.Push)
            {
                arguments[found++] = code[i];
            }
        }
        if (found < call.Size)
        {
            return;
        }

        // An argument that is the own one at the same place is there already. Another own one could be read from the stack again after its place has
        // got something new, so then everything stays as it is.
        bool[] stays = new bool[call.Size];
        for (int k = 0; k < call.Size; k++)
        {
            Operand value = arguments[k].C;
            stays[k] = value.IsReg && function.HomeSlot[value.Id] == places[k] && unchanged[value.Id];
        }
        for (int k = 0; k < call.Size; k++)
        {
            Operand value = arguments[k].C;
            int home = value.IsReg ? function.HomeSlot[value.Id] : -1;
            if (!stays[k] && home >= 0)
            {
                int place = function.Slots[home].Argument;
                if (place < 0 || (place < call.Size && !stays[place]))
                {
                    return;
                }
            }
        }

        List<Ins> stores = [];
        for (int k = 0; k < call.Size; k++)
        {
            Ins push = arguments[k];
            if (stays[k])
            {
                push.Op = IrOp.Nop;
                push.C = Operand.None;
                continue;
            }
            int value = function.NewRegister();
            push.Op = IrOp.Mov;
            push.D = value;
            push.A = push.C;
            push.C = Operand.None;
            stores.Add(new Ins { Op = IrOp.Store, A = Operand.Slot(places[k], 0), C = Operand.Reg(value), Size = 2, Line = call.Line, File = call.File });
        }
        code.RemoveRange(code.Count - 2, 2);
        code.AddRange(stores);
        code.Add(new Ins { Op = IrOp.TailCall, A = call.A, Line = call.Line, File = call.File, Before = call.Before, After = end.After });
        Marks.RemoveNops(code);
    }
}
