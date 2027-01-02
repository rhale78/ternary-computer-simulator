namespace TernarySim.Toolchain.C;

/// <summary>
/// Phase 5b, only with -O2: writes the body of a tiny function where it is called. The way to a function and back takes about twenty cycles, and a
/// function that compares two numbers is done in five.
/// </summary>
internal static class Inliner
{
    /// <summary>So many instructions of the linear form, parameters and jumps not counted. About as long as the call itself.</summary>
    public const int Most = 14;

    /// <summary>A body may have calls in it, and those bodies again.</summary>
    private const int MostLevels = 3;

    /// <summary>A function grows by no more than this.</summary>
    private const int MostGrowth = 400;

    private const int MostBlocks = 9;

    /// <summary>More blocks or registers than this do not come into a function by <see cref="MostGrowth"/>.</summary>
    private const int Room = 4 * MostGrowth;

    /// <param name="functions">All functions of a file, in the linear form and not improved yet. They are changed in place.</param>
    /// <param name="most">See <see cref="Most"/>.</param>
    /// <param name="mayGoElsewhere">Whether a function of this name may be written inside others at all.</param>
    public static void Run(IReadOnlyList<IrFunction> functions, int most, Func<string, bool> mayGoElsewhere)
    {
        // The bodies as they were: what becomes of a function here must not depend on the order of the file.
        Dictionary<string, List<Block>> bodies = [];
        Dictionary<string, IrFunction> owners = [];
        foreach (IrFunction function in functions)
        {
            if (mayGoElsewhere(function.Name) && IsSmall(function, most))
            {
                bodies[function.Name] = Copy(function.Blocks);
                owners[function.Name] = function;
            }
        }
        if (bodies.Count == 0)
        {
            return;
        }
        foreach (IrFunction function in functions)
        {
            Work(function, bodies, owners);
            function.CheckSize();
        }
    }

    /// <summary>
    /// Short, without loops, and every parameter goes straight from the stack into its register. A function that takes the address of a
    /// parameter or has an array needs a place on the stack of its own, and keeps its call.
    /// </summary>
    private static bool IsSmall(IrFunction function, int most)
    {
        if (function.HasAssembly || function.TakesVariableArguments || TailCalls.ComesBackTwice(function) || function.Blocks.Count > MostBlocks || function.Slots.Exists(slot => slot.Argument < 0 || slot.Escapes))
        {
            return false;
        }
        int count = 0;
        HashSet<int> seen = [];
        List<int> next = [];
        foreach (Block block in function.Blocks)
        {
            // Code behind a return that nobody reaches has no end yet.
            if (block.Code.Count == 0 || !block.End.IsEnd || block.Depth > 0)
            {
                return false;
            }
            seen.Add(block.Id);
            block.Successors(next);
            if (next.Exists(seen.Contains) || block.End.Op == IrOp.JumpTable)
            {
                return false;
            }
            foreach (Ins ins in block.Code)
            {
                if (IsParameter(function, ins) || ins.Op is IrOp.Jump or IrOp.Return or IrOp.Nop)
                {
                    continue;
                }
                bool hasSlot = ins.A.Kind == OperandKind.Slot || ins.B.Kind == OperandKind.Slot || ins.C.Kind == OperandKind.Slot
                    || (ins.Arguments?.Any(operand => operand.Kind == OperandKind.Slot) ?? false);
                bool isItself = ins.Op == IrOp.Call && ins.A.Kind == OperandKind.Label && ins.A.Name == function.Name;
                if (hasSlot || isItself || ++count > most)
                {
                    return false;
                }
            }
        }
        return true;
    }

    private static bool IsParameter(IrFunction function, Ins ins)
    {
        return ins is { Op: IrOp.Load, Volatile: false, A: { Kind: OperandKind.Slot, Value: 0 }, B.IsNone: true } && function.HomeSlot[ins.D] == ins.A.Id;
    }

    private static List<Block> Copy(List<Block> blocks)
    {
        List<Block> copies = [];
        foreach (Block block in blocks)
        {
            Block copy = new(block.Id) { Depth = block.Depth };
            copy.Code.AddRange(block.Code.Select(ins => ins.Clone()));
            copies.Add(copy);
        }
        return copies;
    }

    private static void Work(IrFunction function, Dictionary<string, List<Block>> bodies, Dictionary<string, IrFunction> owners)
    {
        if (function.RegisterCount + Room > Limits.FunctionParts || function.Blocks.Count + Room > Limits.FunctionParts)
        {
            // It is nearly too large for the compiler already.
            return;
        }
        int nextBlock = function.Blocks.Max(block => block.Id) + 1;
        int grown = 0;
        Dictionary<int, int> level = [];

        // Arguments that wait for their call. The blocks stand in the order in which they were written, and a push never leaves its expression, so this is
        // the stack of the program at every place.
        Stack<Ins> pushed = new();
        for (int b = 0; b < function.Blocks.Count; b++)
        {
            Block block = function.Blocks[b];
            for (int i = 0; i < block.Code.Count; i++)
            {
                Ins ins = block.Code[i];
                if (ins.Op == IrOp.Push)
                {
                    pushed.Push(ins);
                    continue;
                }
                if (ins.Op != IrOp.Call)
                {
                    continue;
                }
                if (pushed.Count < ins.Size)
                {
                    // Something else than expected; leave everything as it is.
                    return;
                }
                Ins[] arguments = [.. Enumerable.Range(0, ins.Size).Select(_ => pushed.Pop())];
                if (ins.A is not { Kind: OperandKind.Label, Value: 0, Name: { } name } || name == function.Name || !bodies.TryGetValue(name, out List<Block>? body)
                    || owners[name].Slots.Count != arguments.Length || level.GetValueOrDefault(block.Id) >= MostLevels || grown > MostGrowth)
                {
                    continue;
                }
                List<Block> inside = Expand(function, owners[name], body, block, i, arguments, ref nextBlock);
                function.Blocks.InsertRange(b + 1, inside);
                for (int k = 0; k < inside.Count - 1; k++)
                {
                    level[inside[k].Id] = level.GetValueOrDefault(block.Id) + 1;
                }
                level[inside[^1].Id] = level.GetValueOrDefault(block.Id);
                grown += body.Sum(item => item.Code.Count);
                break;
            }
        }
    }

    /// <summary>Cuts the block in two at the call and puts the body between. Returns the new blocks; the last one is the rest of the old one.</summary>
    private static List<Block> Expand(IrFunction function, IrFunction owner, List<Block> body, Block block, int at, Ins[] arguments, ref int nextBlock)
    {
        Ins call = block.Code[at];
        Dictionary<int, int> registers = [];
        Dictionary<int, int> blocks = [];
        foreach (Block item in body)
        {
            blocks[item.Id] = nextBlock++;
        }
        Block rest = new(nextBlock++) { Depth = block.Depth };

        int Register(int old)
        {
            if (!registers.TryGetValue(old, out int register))
            {
                register = function.NewRegister(owner.Narrow[old]);
                registers[old] = register;
            }
            return register;
        }

        Operand Map(Operand operand)
        {
            return operand.IsReg ? Operand.Reg(Register(operand.Id)) : operand;
        }

        // Each argument goes into a register where it was pushed before.
        int[] given = new int[arguments.Length];
        for (int k = 0; k < arguments.Length; k++)
        {
            Ins push = arguments[k];
            given[k] = function.NewRegister();
            push.Op = IrOp.Mov;
            push.D = given[k];
            push.A = push.C;
            push.C = Operand.None;
        }

        int result = call.D >= 0 ? function.NewRegister() : -1;
        List<Block> made = [];
        foreach (Block item in body)
        {
            Block copy = new(blocks[item.Id]) { Depth = block.Depth };
            foreach (Ins old in item.Code)
            {
                Ins ins = old.Clone();
                ins.Line = call.Line;
                ins.File = call.File;
                (ins.Before, ins.After, ins.Makes, ins.Moves) = (null, null, null, null);
                if (IsParameter(owner, old))
                {
                    // A char takes the low tryte of what was pushed.
                    Operand value = Operand.Reg(given[owner.Slots[old.A.Id].Argument]);
                    copy.Code.Add(old.Size == 1
                        ? new Ins { Op = IrOp.Mask, D = Register(old.D), A = value, B = Operand.Const(Core.T3.TryteMax), Line = call.Line, File = call.File }
                        : new Ins { Op = IrOp.Mov, D = Register(old.D), A = value, Line = call.Line, File = call.File });
                    continue;
                }
                if (old.Op == IrOp.Return)
                {
                    if (result >= 0)
                    {
                        copy.Code.Add(new Ins { Op = IrOp.Mov, D = result, A = old.A.IsNone ? Operand.Zero : Map(old.A), Line = call.Line, File = call.File });
                    }
                    copy.Code.Add(new Ins { Op = IrOp.Jump, T1 = rest.Id, Line = call.Line, File = call.File });
                    continue;
                }
                if (ins.D >= 0)
                {
                    ins.D = Register(ins.D);
                }
                ins.A = Map(ins.A);
                ins.B = Map(ins.B);
                ins.C = Map(ins.C);
                ins.Arguments = ins.Arguments?.Select(Map).ToArray();
                Flow.Retarget(ins, id => blocks[id]);
                copy.Code.Add(ins);
            }
            made.Add(copy);
        }

        // What the debugger knows about the call stays at its two ends.
        Ins into = new() { Op = IrOp.Jump, T1 = blocks[body[0].Id], Line = call.Line, File = call.File, Before = call.Before };
        if (result >= 0)
        {
            rest.Code.Add(new Ins { Op = IrOp.Mov, D = call.D, A = Operand.Reg(result), Narrow = call.Narrow, Line = call.Line, File = call.File, After = call.After, Makes = call.Makes });
        }
        else if (call.After is not null)
        {
            into.Before = Marks.Join(into.Before, call.After);
        }
        rest.Code.AddRange(block.Code.Skip(at + 1));
        block.Code.RemoveRange(at, block.Code.Count - at);
        block.Code.Add(into);
        made.Add(rest);
        return made;
    }
}
