using System.Numerics;

namespace TernarySim.Toolchain.C;

/// <summary>A set of register numbers.</summary>
internal static class Bits
{
    public static bool Has(ulong[] set, int item)
    {
        return (set[item >> 6] & (1UL << (item & 63))) != 0;
    }

    public static void Add(ulong[] set, int item)
    {
        set[item >> 6] |= 1UL << (item & 63);
    }

    public static void Remove(ulong[] set, int item)
    {
        set[item >> 6] &= ~(1UL << (item & 63));
    }

    public static int Count(ulong[] set)
    {
        int count = 0;
        foreach (ulong word in set)
        {
            count += BitOperations.PopCount(word);
        }
        return count;
    }

    public static IEnumerable<int> Items(ulong[] set)
    {
        for (int word = 0; word < set.Length; word++)
        {
            ulong rest = set[word];
            while (rest != 0)
            {
                yield return (word << 6) + BitOperations.TrailingZeroCount(rest);
                rest &= rest - 1;
            }
        }
    }
}

/// <summary>What an instruction reads and writes, and the shape of the flow between blocks.</summary>
internal static class Flow
{
    /// <summary>True for instructions that also change A: they move the pointer they go through, or leave the remainder there.</summary>
    public static bool Steps(Ins ins)
    {
        return ins.Op is IrOp.LoadStep or IrOp.StoreStep or IrOp.LoadBack or IrOp.StoreBack or IrOp.DivideBoth;
    }

    public static int Uses(Ins ins, Span<int> into)
    {
        int count = 0;
        if (ins.A.IsReg)
        {
            into[count++] = ins.A.Id;
        }
        if (ins.B.IsReg)
        {
            into[count++] = ins.B.Id;
        }
        if (ins.C.IsReg)
        {
            into[count++] = ins.C.Id;
        }
        if (ins.Arguments is not null)
        {
            foreach (Operand argument in ins.Arguments)
            {
                if (argument.IsReg)
                {
                    into[count++] = argument.Id;
                }
            }
        }
        return count;
    }

    /// <summary>True when the instruction may be dropped once nobody wants its result.</summary>
    public static bool IsPure(Ins ins)
    {
        return ins.Op switch
        {
            IrOp.Nop => true,
            // Dividing by zero traps, and a program may rely on that.
            IrOp.Div or IrOp.Mod => ins.B.IsConst && ins.B.Value != 0,
            >= IrOp.Mov and <= IrOp.Compare3 => true,
            IrOp.Load => !ins.Volatile,
            _ => false,
        };
    }

    public static Block?[] Index(IrFunction function)
    {
        int most = 0;
        foreach (Block block in function.Blocks)
        {
            most = Math.Max(most, block.Id);
        }
        Block?[] index = new Block?[most + 1];
        foreach (Block block in function.Blocks)
        {
            index[block.Id] = block;
        }
        return index;
    }

    public static void Retarget(Ins end, Func<int, int> map)
    {
        if (end.T1 >= 0)
        {
            end.T1 = map(end.T1);
        }
        if (end.T2 >= 0)
        {
            end.T2 = map(end.T2);
        }
        if (end.T3 >= 0)
        {
            end.T3 = map(end.T3);
        }
        if (end.Table is not null)
        {
            for (int i = 0; i < end.Table.Length; i++)
            {
                end.Table[i] = map(end.Table[i]);
            }
        }
    }

    /// <summary>
    /// Straightens the flow: jumps to jumps go to the final place, blocks nobody reaches disappear, and a block with
    /// one way in from a block with one way out joins it. Fills in the predecessors.
    /// </summary>
    public static Block?[] Clean(IrFunction function, bool merge)
    {
        Block?[] index = Index(function);
        List<int> next = [];

        // What happened to variables in the blocks that are passed over.
        Mark[]? passed = null;

        int Final(int id)
        {
            for (int hops = 0; hops < 100; hops++)
            {
                Block block = index[id]!;
                if (block.Code.Count != 1 || block.End.Op != IrOp.Jump || block.End.T1 == id)
                {
                    break;
                }
                passed = Marks.Join(passed, Marks.Join(block.End.Before, block.End.After));
                id = block.End.T1;
            }
            return id;
        }

        foreach (Block block in function.Blocks)
        {
            Ins end = block.End;
            if (merge || end.Op != IrOp.Jump)
            {
                passed = null;
                Retarget(end, Final);
                if (passed is not null)
                {
                    end.After = Marks.Join(end.After, end.Op == IrOp.Jump ? passed : Marks.AsLost(passed));
                }
            }
            bool sameWay = (end.Op == IrOp.Branch && end.T1 == end.T2) || (end.Op == IrOp.Branch3 && end.T1 == end.T2 && end.T2 == end.T3);
            if (sameWay)
            {
                block.Code[^1] = new Ins { Op = IrOp.Jump, T1 = end.T1, Line = end.Line, File = end.File, Before = end.Before, After = end.After };
            }
        }

        bool[] reached = new bool[index.Length];
        Stack<Block> waiting = new();
        waiting.Push(function.Blocks[0]);
        reached[function.Blocks[0].Id] = true;
        foreach (Block block in function.Blocks)
        {
            block.Predecessors.Clear();
        }
        while (waiting.TryPop(out Block? block))
        {
            block.Successors(next);
            foreach (int id in next)
            {
                Block successor = index[id]!;
                if (!successor.Predecessors.Contains(block.Id))
                {
                    successor.Predecessors.Add(block.Id);
                }
                if (!reached[id])
                {
                    reached[id] = true;
                    waiting.Push(successor);
                }
            }
        }
        function.Blocks.RemoveAll(block => !reached[block.Id]);

        if (merge)
        {
            HashSet<Block> joined = [];
            foreach (Block block in function.Blocks)
            {
                if (joined.Contains(block))
                {
                    continue;
                }
                while (block.End.Op == IrOp.Jump)
                {
                    Block successor = index[block.End.T1]!;
                    if (successor == block || successor == function.Blocks[0] || successor.Predecessors.Count != 1)
                    {
                        break;
                    }
                    Marks.Pass(block.End, successor.Code[0]);
                    block.Code.RemoveAt(block.Code.Count - 1);
                    block.Code.AddRange(successor.Code);
                    joined.Add(successor);
                    index[successor.Id] = null;
                    block.Successors(next);
                    foreach (int id in next)
                    {
                        List<int> predecessors = index[id]?.Predecessors ?? block.Predecessors;
                        predecessors.Remove(successor.Id);
                        if (!predecessors.Contains(block.Id))
                        {
                            predecessors.Add(block.Id);
                        }
                    }
                }
            }
            function.Blocks.RemoveAll(joined.Contains);
        }
        for (int i = 0; i < index.Length; i++)
        {
            if (!reached[i])
            {
                index[i] = null;
            }
        }
        return index;
    }

    /// <summary>For every block (by id) the registers whose value is still wanted when it ends.</summary>
    /// <remarks>
    /// Most registers live in few blocks. So each is followed by itself, from the blocks that read what they have not written backwards to those
    /// that write it. That takes as long as there is something to find, where sets for all blocks and registers would take the product of both.
    /// </remarks>
    /// <param name="wanted">Only for these blocks. The others stay null.</param>
    public static ulong[]?[] LiveOut(IrFunction function, Block?[] index, IReadOnlySet<int>? wanted = null)
    {
        int registers = function.RegisterCount;
        int words = (registers + 63) >> 6;
        ulong[]?[] liveOut = new ulong[index.Length][];
        Links predecessors = new(index.Length);
        Links readers = new(registers);
        Links writers = new(registers);

        // Per register: 1 + the last block seen that reads or writes it.
        int[] readIn = new int[registers];
        int[] writtenIn = new int[registers];
        List<int> next = [];
        Span<int> uses = stackalloc int[8];
        foreach (Block block in function.Blocks)
        {
            int mark = block.Id + 1;
            foreach (Ins ins in block.Code)
            {
                int count = Uses(ins, uses);
                for (int i = 0; i < count; i++)
                {
                    int register = uses[i];
                    if (writtenIn[register] != mark && readIn[register] != mark)
                    {
                        readIn[register] = mark;
                        readers.Add(register, block.Id);
                    }
                }
                if (ins.D >= 0 && writtenIn[ins.D] != mark)
                {
                    writtenIn[ins.D] = mark;
                    writers.Add(ins.D, block.Id);
                }
                if (Steps(ins) && writtenIn[ins.A.Id] != mark)
                {
                    writtenIn[ins.A.Id] = mark;
                    writers.Add(ins.A.Id, block.Id);
                }
            }
            block.Successors(next);
            foreach (int id in next)
            {
                predecessors.Add(id, block.Id);
            }
            if (wanted is null || wanted.Contains(block.Id))
            {
                liveOut[block.Id] = new ulong[words];
            }
        }

        // Per block: 1 + the last register that it writes, that is wanted when it ends, and that is wanted when it begins.
        int[] writes = new int[index.Length];
        int[] ends = new int[index.Length];
        int[] begins = new int[index.Length];
        Stack<int> waiting = new();
        for (int register = 0; register < registers; register++)
        {
            int mark = register + 1;
            for (int link = writers.First(register); link >= 0; link = writers.Next(link))
            {
                writes[writers.Item(link)] = mark;
            }
            for (int link = readers.First(register); link >= 0; link = readers.Next(link))
            {
                int reader = readers.Item(link);
                begins[reader] = mark;
                waiting.Push(reader);
            }
            while (waiting.TryPop(out int id))
            {
                for (int link = predecessors.First(id); link >= 0; link = predecessors.Next(link))
                {
                    int before = predecessors.Item(link);
                    if (ends[before] == mark)
                    {
                        continue;
                    }
                    ends[before] = mark;
                    if (liveOut[before] is { } live)
                    {
                        Bits.Add(live, register);
                    }
                    if (writes[before] != mark && begins[before] != mark)
                    {
                        begins[before] = mark;
                        waiting.Push(before);
                    }
                }
            }
        }
        return liveOut;
    }

    /// <summary>Many short lists of numbers in two arrays.</summary>
    private sealed class Links(int lists)
    {
        private readonly int[] _first = new int[lists];
        private readonly List<(int Item, int Next)> _links = [];

        public void Add(int list, int item)
        {
            _links.Add((item, _first[list] - 1));
            _first[list] = _links.Count;
        }

        /// <summary>-1 for an empty list.</summary>
        public int First(int list)
        {
            return _first[list] - 1;
        }

        public int Item(int link)
        {
            return _links[link].Item;
        }

        public int Next(int link)
        {
            return _links[link].Next;
        }
    }
}
