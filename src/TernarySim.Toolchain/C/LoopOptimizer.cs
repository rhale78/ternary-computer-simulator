using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Toolchain.C;

/// <summary>
/// Moves work out of loops: results that are the same in every round are computed in front of the loop, an index into an
/// array becomes a pointer that walks along with it, and an index that then only counts rounds runs down to 0.
/// All three keep the values in registers, so they stop when the loop would no longer fit into the registers there are.
/// </summary>
internal sealed class LoopOptimizer
{
    private const int MaxPointers = 3;

    /// <summary>A loop entered only at Head. Before ends with a jump to Head and is the only other way in.</summary>
    private sealed class Loop(Block head, HashSet<int> ids)
    {
        public Block Head { get; } = head;

        public HashSet<int> Ids { get; } = ids;

        public Block Before { get; set; } = head;
    }

    /// <summary>What a register holds: Scale * Counter + Base + Offset, where Base does not change in the loop.</summary>
    private readonly record struct Linear(int Counter, long Scale, int Base, Operand Offset, int Cost);

    private sealed record Access(Ins Ins, Block Block, Linear Address);

    private readonly IrFunction _function;
    private Block?[] _index;

    // Of the loop at hand.
    private readonly List<Block> _blocks = [];
    private readonly Dictionary<int, int> _writes = [];
    private ulong[] _liveAtHead = [];
    private readonly HashSet<int> _liveAfter = [];
    private int _room;
    private bool _isEager;

    private LoopOptimizer(IrFunction function, Block?[] index)
    {
        _function = function;
        _index = index;
    }

    public static void Run(IrFunction function, ref Block?[] index)
    {
        LoopOptimizer optimizer = new(function, index);
        List<Loop> loops = optimizer.FindLoops();
        foreach (Loop loop in loops)
        {
            optimizer.FindWayIn(loop, loops);
        }
        foreach (Loop loop in loops)
        {
            function.CheckSize();
            optimizer.Improve(loop);
        }
        index = optimizer._index;
    }

    /// <summary>
    /// The changes pay for each other: a pointer needs a register and frees that of the index. So first all of them are
    /// made without counting, and if the loop then needs too many registers, only those that fit one by one.
    /// </summary>
    private void Improve(Loop loop)
    {
        Study(loop);
        int room = _room;
        List<(Block Block, List<Ins> Code)> old = [.. _blocks.Append(loop.Before).Select(block => (block, block.Code.ConvertAll(ins => ins.Clone())))];
        _isEager = true;
        ImproveOnce(loop);
        Study(loop);
        if (_room >= Math.Min(room, 0))
        {
            return;
        }
        foreach ((Block block, List<Ins> code) in old)
        {
            block.Code.Clear();
            block.Code.AddRange(code);
        }
        _isEager = false;
        ImproveOnce(loop);
    }

    private void ImproveOnce(Loop loop)
    {
        MoveOut(loop);
        WalkPointers(loop);
        CountToZero(loop);
    }

    // ---- finding loops ----

    /// <summary>Inner loops come first.</summary>
    private List<Loop> FindLoops()
    {
        Block entry = _function.Blocks[0];
        Dictionary<int, Loop> loops = [];
        List<int> next = [];
        foreach (Block latch in _function.Blocks)
        {
            latch.Successors(next);
            foreach (int id in next)
            {
                Block head = _index[id]!;
                if (head == entry || Body(head, latch, entry) is not { } ids)
                {
                    continue;
                }
                if (loops.TryGetValue(id, out Loop? known))
                {
                    known.Ids.UnionWith(ids);
                }
                else
                {
                    loops[id] = new Loop(head, ids);
                }
            }
        }
        return [.. loops.Values.OrderBy(loop => loop.Ids.Count)];
    }

    /// <summary>The blocks between head and latch, or null when a way from the entry to latch avoids head.</summary>
    private HashSet<int>? Body(Block head, Block latch, Block entry)
    {
        HashSet<int> ids = [head.Id];
        Stack<int> waiting = new([latch.Id]);
        while (waiting.TryPop(out int id))
        {
            if (!ids.Add(id))
            {
                continue;
            }
            if (id == entry.Id)
            {
                return null;
            }
            foreach (int predecessor in _index[id]!.Predecessors)
            {
                waiting.Push(predecessor);
            }
        }
        return ids;
    }

    private void FindWayIn(Loop loop, List<Loop> loops)
    {
        List<int> outside = [.. loop.Head.Predecessors.Where(id => !loop.Ids.Contains(id))];
        if (outside.Count == 1 && _index[outside[0]]!.End.Op == IrOp.Jump)
        {
            loop.Before = _index[outside[0]]!;
            return;
        }
        Block before = new(_index.Length) { Depth = Math.Max(0, loop.Head.Depth - 1) };
        Array.Resize(ref _index, _index.Length + 1);
        _index[before.Id] = before;
        before.Code.Add(new Ins { Op = IrOp.Jump, T1 = loop.Head.Id, Line = loop.Head.Code[0].Line, File = loop.Head.Code[0].File });
        before.Predecessors.AddRange(outside);
        foreach (int id in outside)
        {
            Flow.Retarget(_index[id]!.End, target => target == loop.Head.Id ? before.Id : target);
        }
        loop.Head.Predecessors.RemoveAll(id => !loop.Ids.Contains(id));
        loop.Head.Predecessors.Add(before.Id);
        _function.Blocks.Insert(_function.Blocks.IndexOf(_index[outside[0]]!) + 1, before);
        foreach (Loop around in loops)
        {
            if (around != loop && around.Ids.Contains(loop.Head.Id) && outside.Exists(around.Ids.Contains))
            {
                around.Ids.Add(before.Id);
            }
        }
        loop.Before = before;
    }

    // ---- facts about one loop ----

    private void Study(Loop loop)
    {
        _blocks.Clear();
        _writes.Clear();
        _liveAfter.Clear();
        foreach (Block block in _function.Blocks)
        {
            if (loop.Ids.Contains(block.Id))
            {
                _blocks.Add(block);
            }
        }
        List<int> next = [];
        HashSet<int> wanted = [.. loop.Ids];
        foreach (Block block in _blocks)
        {
            block.Successors(next);
            wanted.UnionWith(next);
        }
        ulong[]?[] liveOut = Flow.LiveOut(_function, _index, wanted);
        int most = 0;
        int mostInCalls = 0;
        bool calls = false;
        Span<int> uses = stackalloc int[8];
        foreach (Block block in _blocks)
        {
            block.Successors(next);
            ulong[] live = (ulong[])liveOut[block.Id]!.Clone();
            foreach (int id in next)
            {
                if (!loop.Ids.Contains(id))
                {
                    _liveAfter.UnionWith(Bits.Items(LiveIn(_index[id]!, liveOut[id]!)));
                }
            }
            most = Math.Max(most, Bits.Count(live));
            for (int i = block.Code.Count - 1; i >= 0; i--)
            {
                Ins ins = block.Code[i];
                if (ins.D >= 0)
                {
                    _writes[ins.D] = _writes.GetValueOrDefault(ins.D) + 1;
                    Bits.Remove(live, ins.D);
                }
                if (Flow.Steps(ins))
                {
                    _writes[ins.A.Id] = _writes.GetValueOrDefault(ins.A.Id) + 1;
                }
                if (ins.Op is IrOp.Call or IrOp.SystemCall or IrOp.Assembly)
                {
                    calls = true;
                    mostInCalls = Math.Max(mostInCalls, Bits.Count(live));
                }
                int count = Flow.Uses(ins, uses);
                for (int k = 0; k < count; k++)
                {
                    Bits.Add(live, uses[k]);
                }
                most = Math.Max(most, Bits.Count(live));
            }
            if (block == loop.Head)
            {
                _liveAtHead = live;
            }
        }
        _room = Machine.RegisterCount - most;
        if (calls)
        {
            _room = Math.Min(_room, Machine.RegisterCount - Machine.CallerSaved - mostInCalls);
        }
    }

    private static ulong[] LiveIn(Block block, ulong[] liveOut)
    {
        ulong[] live = (ulong[])liveOut.Clone();
        Span<int> uses = stackalloc int[8];
        for (int i = block.Code.Count - 1; i >= 0; i--)
        {
            Ins ins = block.Code[i];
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
        return live;
    }

    private bool IsFixed(Operand operand)
    {
        return !operand.IsReg || (operand.Id >= Machine.RegisterCount && !_writes.ContainsKey(operand.Id));
    }

    private int CountReaders(int register, Func<Ins, bool> except)
    {
        Span<int> uses = stackalloc int[8];
        int readers = 0;
        foreach (Block block in _blocks)
        {
            foreach (Ins ins in block.Code)
            {
                int count = Flow.Uses(ins, uses);
                if (uses[..count].Contains(register) && !except(ins))
                {
                    readers++;
                }
            }
        }
        return readers;
    }

    private static void AddBeforeEnd(Block block, Ins ins)
    {
        ins.Line = block.End.Line;
        ins.File = block.End.File;
        block.Code.Insert(block.Code.Count - 1, ins);
    }

    // ---- results that never change ----

    private void MoveOut(Loop loop)
    {
        Study(loop);
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (Block block in _blocks)
            {
                for (int i = 0; i < block.Code.Count; i++)
                {
                    Ins ins = block.Code[i];
                    if (ins.Op is < IrOp.Add or > IrOp.Compare3 || !Flow.IsPure(ins) || !IsFixed(ins.A) || !IsFixed(ins.B))
                    {
                        continue;
                    }
                    // Written only here, and nobody in the loop or behind it can see the value from before.
                    if (ins.D < Machine.RegisterCount || _writes[ins.D] != 1 || Bits.Has(_liveAtHead, ins.D) || _function.HomeSlot[ins.D] >= 0)
                    {
                        continue;
                    }
                    int room = _room - 1 + Freed(ins.A, ins) + (ins.B == ins.A ? 0 : Freed(ins.B, ins));
                    if (!_isEager && room < 0 && room < _room)
                    {
                        continue;
                    }
                    _room = room;
                    Marks.RemoveAt(block.Code, i--);
                    (ins.Before, ins.After) = (null, null);
                    AddBeforeEnd(loop.Before, ins);
                    _writes.Remove(ins.D);
                    changed = true;
                }
            }
        }
    }

    /// <summary>1 if the loop no longer needs the register once this instruction is gone.</summary>
    private int Freed(Operand operand, Ins user)
    {
        return operand.IsReg && !_liveAfter.Contains(operand.Id) && CountReaders(operand.Id, ins => ins == user) == 0 ? 1 : 0;
    }

    // ---- pointers instead of indexes ----

    private void WalkPointers(Loop loop)
    {
        for (int made = 0; made < MaxPointers; made++)
        {
            Study(loop);
            if (!WalkOne(loop))
            {
                return;
            }
        }
    }

    private bool WalkOne(Loop loop)
    {
        Dictionary<int, (Ins Step, Block Block)> counters = FindCounters();
        if (counters.Count == 0)
        {
            return false;
        }
        HashSet<Ins> arithmetic = [];
        List<Access> accesses = FindAccesses(counters, arithmetic);
        foreach (IGrouping<(int, long, int, OperandKind, int, string?), Access> group in accesses.GroupBy(
            access => (access.Address.Counter, access.Address.Scale, access.Address.Base, access.Address.Offset.Kind, access.Address.Offset.Id, access.Address.Offset.Name)))
        {
            // A step in every round has to save something in every round.
            Access? always = group.FirstOrDefault(access => access.Address.Cost > 0 && RunsEveryRound(loop, access.Block));
            if (always is null)
            {
                continue;
            }
            Linear address = always.Address;
            int room = _room - 1;
            if (address.Base >= 0 && !_liveAfter.Contains(address.Base) && CountReaders(address.Base, arithmetic.Contains) == 0
                && accesses.TrueForAll(access => access.Address.Base != address.Base || group.Contains(access)))
            {
                room++;
            }
            if (!_isEager && room < 0)
            {
                continue;
            }
            (Ins step, Block home) = counters[address.Counter];
            int pointer = _function.NewRegister();
            Operand start = Operand.Reg(address.Counter);
            if (address.Scale != 1)
            {
                start = Emit(loop, IrOp.Mul, start, Operand.Const((int)address.Scale), -1);
            }
            if (address.Base >= 0)
            {
                start = Emit(loop, IrOp.Add, start, Operand.Reg(address.Base), -1);
            }
            int place = home.Code.IndexOf(step);
            int last = group.Max(access => access.Block == home ? home.Code.IndexOf(access.Ins) : -1);
            bool stepsLate = last > place && group.All(access => access.Block == home);
            HashSet<Ins> late = [];
            if (stepsLate)
            {
                // a[i++] = x: the pointer moves on behind the last access, which may do that by itself.
                late.UnionWith(group.Select(access => access.Ins).Where(ins => home.Code.IndexOf(ins) > place));
                place = last;
            }
            int distance = T3.Wrap18(address.Scale * step.B.Value);
            int first = address.Offset.Value + (late.Contains(always.Ins) ? distance : 0);
            Emit(loop, IrOp.Add, start, address.Offset with { Value = T3.Wrap18(first) }, pointer);
            home.Code.Insert(place + 1, new Ins
            {
                Op = IrOp.Add,
                D = pointer,
                A = Operand.Reg(pointer),
                B = Operand.Const(distance),
                Line = step.Line,
                File = step.File,
            });
            foreach (Access access in group)
            {
                access.Ins.A = Operand.Reg(pointer);
                access.Ins.B = Operand.Const(T3.Wrap18((long)access.Address.Offset.Value + (late.Contains(access.Ins) ? distance : 0) - first));
            }
            RemoveUnread(arithmetic);
            return true;
        }
        return false;
    }

    private Operand Emit(Loop loop, IrOp op, Operand a, Operand b, int into)
    {
        int result = into >= 0 ? into : _function.NewRegister();
        AddBeforeEnd(loop.Before, new Ins { Op = op, D = result, A = a, B = b });
        return Operand.Reg(result);
    }

    /// <summary>Registers whose only change in the loop is += constant.</summary>
    private Dictionary<int, (Ins Step, Block Block)> FindCounters()
    {
        Dictionary<int, (Ins, Block)> counters = [];
        foreach (Block block in _blocks)
        {
            foreach (Ins ins in block.Code)
            {
                if (ins.Op == IrOp.Add && ins.D >= Machine.RegisterCount && ins.A.IsReg && ins.A.Id == ins.D && ins.B.IsConst && _writes[ins.D] == 1)
                {
                    counters[ins.D] = (ins, block);
                }
            }
        }
        return counters;
    }

    /// <summary>
    /// Memory accesses whose address is a multiple of a counter plus something fixed. The instructions that only compute
    /// such values go into arithmetic.
    /// </summary>
    private List<Access> FindAccesses(Dictionary<int, (Ins Step, Block Block)> counters, HashSet<Ins> arithmetic)
    {
        List<Access> accesses = [];
        Dictionary<int, Dictionary<int, Linear>> knownAtEnd = [];
        foreach (Block block in _blocks)
        {
            // With one way in, whatever was known at the end of that block still holds.
            Dictionary<int, Linear> known = block.Predecessors.Count == 1 && knownAtEnd.TryGetValue(block.Predecessors[0], out Dictionary<int, Linear>? earlier)
                ? new(earlier) : [];
            knownAtEnd[block.Id] = known;
            foreach (Ins ins in block.Code)
            {
                if (ins.Op is IrOp.Load or IrOp.Store && Describe(ins.A, counters, known) is { } index && Sum(index, ins.B) is { } address)
                {
                    // [r + label] costs nothing extra.
                    accesses.Add(new Access(ins, block, address with { Cost = index.Cost }));
                }
                if (ins.D < 0 && !Flow.Steps(ins))
                {
                    continue;
                }
                int written = ins.D >= 0 ? ins.D : ins.A.Id;
                if (counters.TryGetValue(written, out (Ins Step, Block Block) counter) && counter.Step == ins)
                {
                    foreach (int register in known.Keys.ToArray())
                    {
                        Linear value = known[register];
                        if (value.Counter == written)
                        {
                            known[register] = value with { Offset = value.Offset.Plus(T3.Wrap18(-value.Scale * ins.B.Value)) };
                        }
                    }
                    continue;
                }
                Linear? result = Evaluate(ins, counters, known);
                known.Remove(written);
                if (result is { } form)
                {
                    known[written] = form;
                    arithmetic.Add(ins);
                }
            }
        }
        return accesses;
    }

    private static Linear? Describe(Operand operand, Dictionary<int, (Ins Step, Block Block)> counters, Dictionary<int, Linear> known)
    {
        if (!operand.IsReg)
        {
            return null;
        }
        return known.TryGetValue(operand.Id, out Linear form) ? form
            : counters.ContainsKey(operand.Id) ? new Linear(operand.Id, 1, -1, Operand.Zero, 0)
            : null;
    }

    private static Linear? Sum(Linear form, Operand offset)
    {
        if (offset.IsConst)
        {
            return form with { Offset = form.Offset.Plus(offset.Value) };
        }
        return form.Offset.IsConst && offset.Kind is OperandKind.Label or OperandKind.Slot ? form with { Offset = offset.Plus(form.Offset.Value) } : null;
    }

    private Linear? Evaluate(Ins ins, Dictionary<int, (Ins Step, Block Block)> counters, Dictionary<int, Linear> known)
    {
        Linear? left = Describe(ins.A, counters, known);
        Linear? right = Describe(ins.B, counters, known);
        Linear? result = null;
        switch (ins.Op)
        {
            case IrOp.Mov:
                return left;
            case IrOp.Add when left is { } a && right is { } b:
                if (a.Counter == b.Counter && (a.Base < 0 || b.Base < 0) && b.Offset.IsConst && Sum(a, b.Offset) is { } both)
                {
                    result = both with { Scale = a.Scale + b.Scale, Base = Math.Max(a.Base, b.Base), Cost = a.Cost + b.Cost };
                }
                break;
            case IrOp.Add when left is { } a && !ins.B.IsReg:
                result = Sum(a, ins.B);
                break;
            case IrOp.Add when (left ?? right) is { Base: < 0 } a:
            {
                Operand other = left is null ? ins.A : ins.B;
                result = other.IsReg && IsFixed(other) ? a with { Base = other.Id } : null;
                break;
            }
            case IrOp.Sub when left is { } a && ins.B.IsConst:
                result = Sum(a, Operand.Const(-ins.B.Value));
                break;
            case IrOp.Mul or IrOp.Shl when left is { Base: < 0, Offset.IsConst: true } a && ins.B.IsConst:
            {
                long factor = ins.Op == IrOp.Mul ? ins.B.Value : ins.B.Value is >= 0 and <= 13 ? T3.Pow3(ins.B.Value) : 0;
                result = a with { Scale = a.Scale * factor, Offset = Operand.Const(T3.Wrap18(a.Offset.Value * factor)) };
                break;
            }
        }
        return result is { } form && form.Scale != 0 && Math.Abs(form.Scale) < T3.WordMax / 100 ? form with { Cost = form.Cost + 1 } : null;
    }

    private bool RunsEveryRound(Loop loop, Block block)
    {
        if (block == loop.Head)
        {
            return true;
        }
        // Without this block, can the loop still get back to its head?
        HashSet<int> seen = [loop.Head.Id, block.Id];
        Stack<int> waiting = new([loop.Head.Id]);
        List<int> next = [];
        while (waiting.TryPop(out int id))
        {
            _index[id]!.Successors(next);
            foreach (int successor in next)
            {
                if (successor == loop.Head.Id)
                {
                    return false;
                }
                if (loop.Ids.Contains(successor) && seen.Add(successor))
                {
                    waiting.Push(successor);
                }
            }
        }
        return true;
    }

    /// <summary>Drops address arithmetic nobody needs any more, so that the next look at the loop sees what is left.</summary>
    private void RemoveUnread(HashSet<Ins> arithmetic)
    {
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (Block block in _blocks)
            {
                bool removed = false;
                for (int i = 0; i < block.Code.Count; i++)
                {
                    Ins ins = block.Code[i];
                    if (arithmetic.Contains(ins) && ins.Op != IrOp.Nop && !_liveAfter.Contains(ins.D) && !Bits.Has(_liveAtHead, ins.D)
                        && CountReaders(ins.D, other => other == ins) == 0)
                    {
                        block.Code[i] = Marks.Gone(block.Code, i);
                        removed = true;
                    }
                }
                if (removed)
                {
                    Marks.RemoveNops(block.Code);
                    changed = true;
                }
            }
        }
    }

    // ---- counting down ----

    /// <summary>
    /// for (i = 0; i &lt; n; i++) with an i that is not used otherwise: n - i rounds are left, and a test against 0 is
    /// cheaper. The test must stand at the head, so that i never gets above n and n - i always fits.
    /// </summary>
    private void CountToZero(Loop loop)
    {
        Ins test = loop.Head.End;
        if (test.Op != IrOp.Branch || test.Cond != Cond.LT || !test.A.IsReg || !test.B.IsReg || !loop.Ids.Contains(test.T1) || loop.Ids.Contains(test.T2))
        {
            return;
        }
        Study(loop);
        int counter = test.A.Id;
        if (!FindCounters().TryGetValue(counter, out (Ins Step, Block Block) found) || !found.Step.B.Is(1) || !IsFixed(test.B) || _liveAfter.Contains(counter))
        {
            return;
        }
        Ins? start = loop.Before.Code.FindLast(ins => ins.D == counter || (Flow.Steps(ins) && ins.A.Id == counter));
        if (start is not { Op: IrOp.Mov } || !start.A.Is(0) || CountReaders(counter, ins => ins == test || ins == found.Step) != 0)
        {
            return;
        }
        int left = _function.NewRegister();
        AddBeforeEnd(loop.Before, new Ins { Op = IrOp.Mov, D = left, A = test.B });
        test.Cond = Cond.GT;
        test.A = Operand.Reg(left);
        test.B = Operand.Zero;
        Marks.ForgetResult(found.Step);
        found.Step.D = left;
        found.Step.A = Operand.Reg(left);
        found.Step.B = Operand.Const(-1);
    }
}
