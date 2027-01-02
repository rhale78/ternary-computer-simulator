namespace TernarySim.Toolchain.C;

/// <summary>
/// Phase 8: maps the many virtual registers onto A, B, C, D, E, X and Y. Two values that are needed at the same time
/// interfere; the registers are colours, and neighbours in the interference graph must differ. This is the iterated
/// coalescing method of George and Appel: it removes copies by giving both sides one register whenever that is safe,
/// and values that find no register move to the stack.
/// </summary>
internal sealed class RegisterAllocator
{
    private const int Colors = Machine.RegisterCount;

    private enum NodeState : byte
    {
        Unused,
        Precolored,
        Simplify,
        Freeze,
        Spill,
        Selected,
        Coalesced,
        Colored,
        Spilled,
    }

    private enum MoveState : byte
    {
        Waiting,
        Active,
        Frozen,
        Done,
    }

    private readonly IrFunction _function;
    private readonly Block?[] _index;

    // Properties of registers that survive from one round to the next.
    private readonly List<byte> _splitLevel = [];

    // The graph of the current round.
    private int _count;
    private ulong[] _matrix = [];
    private List<int>[] _neighbours = [];
    private int[] _degree = [];
    private NodeState[] _state = [];
    private int[] _alias = [];
    private int[] _color = [];
    private double[] _cost = [];
    private List<int>?[] _movesOf = [];
    private readonly List<(int To, int From)> _moves = [];
    private readonly List<MoveState> _moveStates = [];
    private readonly List<double> _moveWeights = [];
    private readonly Stack<int> _simplify = new();
    private readonly Stack<int> _moveWork = new();
    private readonly List<int> _spillCandidates = [];
    private readonly Stack<int> _freezeWork = new();
    private readonly Stack<int> _selected = new();
    private readonly List<int> _spilled = [];

    private RegisterAllocator(IrFunction function, Block?[] index)
    {
        _function = function;
        _index = index;
    }

    /// <summary>Each round needs fewer registers than the last one. Real functions take 2 to 5 rounds.</summary>
    private const int MaxRounds = 60;

    /// <summary>Rewrites the code to use only real registers. Returns which of X and Y must be saved.</summary>
    public static (bool X, bool Y) Run(IrFunction function, Block?[] index)
    {
        RegisterAllocator allocator = new(function, index);
        for (int round = 0; ; round++)
        {
            function.CheckSize();
            allocator.Build();
            allocator.Color();
            if (allocator._spilled.Count == 0)
            {
                break;
            }
            if (round > MaxRounds)
            {
                throw new LimitException($"function '{function.Name}' uses too many values at the same time; split its longest expression into several statements");
            }
            allocator.Rewrite();
        }
        return allocator.Finish();
    }

    // ---- graph ----

    private byte SplitLevel(int register)
    {
        return register < _splitLevel.Count ? _splitLevel[register] : (byte)0;
    }

    private int NewRegister(byte splitLevel, bool narrow)
    {
        int register = _function.NewRegister(narrow);
        while (_splitLevel.Count <= register)
        {
            _splitLevel.Add(0);
        }
        _splitLevel[register] = splitLevel;
        return register;
    }

    private bool Interferes(int a, int b)
    {
        long bit = ((long)a * _count) + b;
        return (_matrix[bit >> 6] & (1UL << (int)(bit & 63))) != 0;
    }

    private void AddEdge(int a, int b)
    {
        if (a == b)
        {
            return;
        }
        long bit = ((long)a * _count) + b;
        ref ulong word = ref _matrix[bit >> 6];
        ulong mask = 1UL << (int)(bit & 63);
        if ((word & mask) != 0)
        {
            return;
        }
        word |= mask;
        bit = ((long)b * _count) + a;
        _matrix[bit >> 6] |= 1UL << (int)(bit & 63);
        if (a >= Colors)
        {
            _neighbours[a].Add(b);
            _degree[a]++;
        }
        if (b >= Colors)
        {
            _neighbours[b].Add(a);
            _degree[b]++;
        }
    }

    private static ReadOnlySpan<int> Clobbers(Ins ins)
    {
        switch (ins.Op)
        {
            case IrOp.Call:
                return [Machine.A, Machine.B, Machine.C, Machine.D, Machine.E];
            case IrOp.SystemCall:
                return [Machine.A];
            case IrOp.Assembly:
            {
                (bool x, bool y) = MentionsSaved(ins.Text!);
                return (x, y) switch
                {
                    (true, true) => [Machine.A, Machine.B, Machine.C, Machine.D, Machine.E, Machine.X, Machine.Y],
                    (true, false) => [Machine.A, Machine.B, Machine.C, Machine.D, Machine.E, Machine.X],
                    (false, true) => [Machine.A, Machine.B, Machine.C, Machine.D, Machine.E, Machine.Y],
                    _ => [Machine.A, Machine.B, Machine.C, Machine.D, Machine.E],
                };
            }
            default:
                return [];
        }
    }

    /// <summary>Whether assembly text uses X or Y, which the function must then save.</summary>
    private static (bool X, bool Y) MentionsSaved(string text)
    {
        bool x = false;
        bool y = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = char.ToUpperInvariant(text[i]);
            bool alone = (i == 0 || !(char.IsLetterOrDigit(text[i - 1]) || text[i - 1] is '_' or '.'))
                && (i + 1 == text.Length || !(char.IsLetterOrDigit(text[i + 1]) || text[i + 1] is '_' or '.'));
            x |= alone && c == 'X';
            y |= alone && c == 'Y';
        }
        return (x, y);
    }

    private void Build()
    {
        _count = _function.RegisterCount;
        _matrix = new ulong[(((long)_count * _count) + 63) >> 6];
        _neighbours = new List<int>[_count];
        _degree = new int[_count];
        _state = new NodeState[_count];
        _alias = new int[_count];
        _color = new int[_count];
        _cost = new double[_count];
        _movesOf = new List<int>?[_count];
        _moves.Clear();
        _moveStates.Clear();
        _moveWeights.Clear();
        _simplify.Clear();
        _moveWork.Clear();
        _spillCandidates.Clear();
        _freezeWork.Clear();
        _selected.Clear();
        _spilled.Clear();
        for (int i = 0; i < _count; i++)
        {
            _neighbours[i] = [];
            _alias[i] = i;
            _color[i] = i < Colors ? i : -1;
            if (i < Colors)
            {
                _state[i] = NodeState.Precolored;
                _degree[i] = int.MaxValue / 2;
            }
        }
        ulong[]?[] liveOut = Flow.LiveOut(_function, _index);
        Span<int> uses = stackalloc int[8];
        Span<int> defs = stackalloc int[12];
        foreach (Block block in _function.Blocks)
        {
            ulong[] live = liveOut[block.Id]!;
            double weight = Math.Pow(10, Math.Min(block.Depth, 6));
            bool removed = false;
            for (int i = block.Code.Count - 1; i >= 0; i--)
            {
                Ins ins = block.Code[i];
                if (ins.D >= 0 && Flow.IsPure(ins) && !Bits.Has(live, ins.D))
                {
                    block.Code[i] = Marks.Gone(block.Code, i);
                    removed = true;
                    continue;
                }
                bool isMove = ins.Op == IrOp.Mov && ins.A.IsReg;
                if (isMove)
                {
                    Bits.Remove(live, ins.A.Id);
                    int move = _moves.Count;
                    _moves.Add((ins.D, ins.A.Id));
                    _moveStates.Add(MoveState.Waiting);
                    _moveWeights.Add(weight);
                    (_movesOf[ins.D] ??= []).Add(move);
                    (_movesOf[ins.A.Id] ??= []).Add(move);
                    _moveWork.Push(move);
                }
                int defined = 0;
                if (ins.D >= 0)
                {
                    defs[defined++] = ins.D;
                }
                if (Flow.Steps(ins))
                {
                    defs[defined++] = ins.A.Id;
                }
                foreach (int register in Clobbers(ins))
                {
                    defs[defined++] = register;
                }
                for (int d = 0; d < defined; d++)
                {
                    for (int e = 0; e < d; e++)
                    {
                        AddEdge(defs[d], defs[e]);
                    }
                    int def = defs[d];
                    _cost[def] += weight;
                    for (int word = 0; word < live.Length; word++)
                    {
                        ulong rest = live[word];
                        while (rest != 0)
                        {
                            AddEdge((word << 6) + System.Numerics.BitOperations.TrailingZeroCount(rest), def);
                            rest &= rest - 1;
                        }
                    }
                }
                for (int d = 0; d < defined; d++)
                {
                    Bits.Remove(live, defs[d]);
                }
                int used = Flow.Uses(ins, uses);
                for (int u = 0; u < used; u++)
                {
                    Bits.Add(live, uses[u]);
                    _cost[uses[u]] += weight;
                }
                foreach (int node in uses[..used])
                {
                    MarkUsed(node);
                }
                foreach (int node in defs[..defined])
                {
                    MarkUsed(node);
                }
            }
            if (removed)
            {
                Marks.RemoveNops(block.Code);
            }
        }
        for (int v = Colors; v < _count; v++)
        {
            if (_state[v] == NodeState.Unused)
            {
                continue;
            }
            if (SplitLevel(v) >= 2)
            {
                _cost[v] = double.PositiveInfinity;
            }
            Classify(v);
        }
    }

    private void MarkUsed(int node)
    {
        if (_state[node] == NodeState.Unused)
        {
            _state[node] = NodeState.Simplify;
        }
    }

    private void Classify(int node)
    {
        if (_degree[node] >= Colors)
        {
            _state[node] = NodeState.Spill;
            _spillCandidates.Add(node);
        }
        else if (MoveRelated(node))
        {
            _state[node] = NodeState.Freeze;
            _freezeWork.Push(node);
        }
        else
        {
            _state[node] = NodeState.Simplify;
            _simplify.Push(node);
        }
    }

    private bool MoveRelated(int node)
    {
        List<int>? moves = _movesOf[node];
        if (moves is null)
        {
            return false;
        }
        foreach (int move in moves)
        {
            if (_moveStates[move] is MoveState.Waiting or MoveState.Active)
            {
                return true;
            }
        }
        return false;
    }

    // ---- colouring ----

    private void Color()
    {
        while (true)
        {
            if (_simplify.TryPop(out int node))
            {
                if (_state[node] == NodeState.Simplify)
                {
                    Simplify(node);
                }
            }
            else if (_moveWork.TryPop(out int move))
            {
                if (_moveStates[move] == MoveState.Waiting)
                {
                    Coalesce(move);
                }
            }
            else if (_freezeWork.TryPop(out int frozen))
            {
                if (_state[frozen] == NodeState.Freeze)
                {
                    _state[frozen] = NodeState.Simplify;
                    _simplify.Push(frozen);
                    FreezeMoves(frozen);
                }
            }
            else if (!SelectSpill())
            {
                break;
            }
        }
        AssignColors();
    }

    private bool InGraph(int node)
    {
        return _state[node] is not (NodeState.Selected or NodeState.Coalesced);
    }

    private void Simplify(int node)
    {
        _state[node] = NodeState.Selected;
        _selected.Push(node);
        foreach (int other in _neighbours[node])
        {
            if (InGraph(other))
            {
                LowerDegree(other);
            }
        }
    }

    private void LowerDegree(int node)
    {
        if (node < Colors)
        {
            return;
        }
        int before = _degree[node]--;
        if (before != Colors)
        {
            return;
        }
        EnableMoves(node);
        foreach (int other in _neighbours[node])
        {
            if (InGraph(other))
            {
                EnableMoves(other);
            }
        }
        if (_state[node] == NodeState.Spill)
        {
            if (MoveRelated(node))
            {
                _state[node] = NodeState.Freeze;
                _freezeWork.Push(node);
            }
            else
            {
                _state[node] = NodeState.Simplify;
                _simplify.Push(node);
            }
        }
    }

    private void EnableMoves(int node)
    {
        List<int>? moves = _movesOf[node];
        if (moves is null)
        {
            return;
        }
        foreach (int move in moves)
        {
            if (_moveStates[move] == MoveState.Active)
            {
                _moveStates[move] = MoveState.Waiting;
                _moveWork.Push(move);
            }
        }
    }

    private int Alias(int node)
    {
        while (_state[node] == NodeState.Coalesced)
        {
            node = _alias[node];
        }
        return node;
    }

    private void AddToWork(int node)
    {
        if (node >= Colors && !MoveRelated(node) && _degree[node] < Colors && _state[node] == NodeState.Freeze)
        {
            _state[node] = NodeState.Simplify;
            _simplify.Push(node);
        }
    }

    private void Coalesce(int move)
    {
        int x = Alias(_moves[move].To);
        int y = Alias(_moves[move].From);
        (int u, int v) = y < Colors ? (y, x) : (x, y);
        if (u == v)
        {
            _moveStates[move] = MoveState.Done;
            AddToWork(u);
            return;
        }
        if (v < Colors || Interferes(u, v))
        {
            _moveStates[move] = MoveState.Done;
            AddToWork(u);
            AddToWork(v);
            return;
        }
        if (u < Colors ? SafeForFixed(u, v) : SafeForBoth(u, v))
        {
            _moveStates[move] = MoveState.Done;
            Combine(u, v);
            // The copy is gone, and with it one write and one read.
            _cost[u] -= 2 * _moveWeights[move];
            AddToWork(u);
        }
        else
        {
            _moveStates[move] = MoveState.Active;
        }
    }

    /// <summary>George's test: every neighbour of v is easy to colour or already excluded from the fixed register.</summary>
    private bool SafeForFixed(int fixedRegister, int v)
    {
        foreach (int other in _neighbours[v])
        {
            if (InGraph(other) && other >= Colors && _degree[other] >= Colors && !Interferes(other, fixedRegister))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Briggs' test: the joined node has fewer than seven neighbours that are hard to colour.</summary>
    private bool SafeForBoth(int u, int v)
    {
        int hard = 0;
        foreach (int other in _neighbours[u])
        {
            if (InGraph(other) && _degree[other] >= Colors)
            {
                hard++;
            }
        }
        foreach (int other in _neighbours[v])
        {
            if (InGraph(other) && _degree[other] >= Colors && !Interferes(other, u))
            {
                hard++;
            }
        }
        return hard < Colors;
    }

    private void Combine(int u, int v)
    {
        _state[v] = NodeState.Coalesced;
        _alias[v] = u;
        _cost[u] += _cost[v];
        if (_movesOf[v] is { } moves)
        {
            (_movesOf[u] ??= []).AddRange(moves);
        }
        EnableMoves(v);
        foreach (int other in _neighbours[v])
        {
            if (InGraph(other))
            {
                AddEdge(other, u);
                LowerDegree(other);
            }
        }
        if (u >= Colors && _degree[u] >= Colors && _state[u] == NodeState.Freeze)
        {
            _state[u] = NodeState.Spill;
            _spillCandidates.Add(u);
        }
    }

    private void FreezeMoves(int node)
    {
        List<int>? moves = _movesOf[node];
        if (moves is null)
        {
            return;
        }
        foreach (int move in moves)
        {
            if (_moveStates[move] is not (MoveState.Active or MoveState.Waiting))
            {
                continue;
            }
            _moveStates[move] = MoveState.Frozen;
            int x = Alias(_moves[move].To);
            int y = Alias(_moves[move].From);
            AddToWork(x == Alias(node) ? y : x);
        }
    }

    private bool SelectSpill()
    {
        int best = -1;
        double bestValue = double.PositiveInfinity;
        int kept = 0;
        for (int i = 0; i < _spillCandidates.Count; i++)
        {
            int node = _spillCandidates[i];
            if (_state[node] != NodeState.Spill)
            {
                continue;
            }
            _spillCandidates[kept++] = node;
            double value = _cost[node] / _degree[node];
            if (best < 0 || value < bestValue)
            {
                best = node;
                bestValue = value;
            }
        }
        _spillCandidates.RemoveRange(kept, _spillCandidates.Count - kept);
        if (best < 0)
        {
            return false;
        }
        _state[best] = NodeState.Simplify;
        _simplify.Push(best);
        FreezeMoves(best);
        return true;
    }

    private void AssignColors()
    {
        bool usesX = false;
        bool usesY = false;
        double cheap = 0;
        while (_selected.TryPop(out int node))
        {
            int free = (1 << Colors) - 1;
            foreach (int other in _neighbours[node])
            {
                int alias = Alias(other);
                if (_state[alias] is NodeState.Colored or NodeState.Precolored)
                {
                    free &= ~(1 << _color[alias]);
                }
            }
            if (free == 0)
            {
                _state[node] = NodeState.Spilled;
                _spilled.Add(node);
                continue;
            }
            int color = Choose(node, free, usesX, usesY);
            bool opensNew = (color == Machine.X && !usesX) || (color == Machine.Y && !usesY);
            // Saving and restoring X or Y costs two memory accesses; a value used once or twice is cheaper on the stack.
            if (opensNew && cheap + _cost[node] <= 4 && SplitLevel(node) == 0)
            {
                cheap += _cost[node];
                _state[node] = NodeState.Spilled;
                _spilled.Add(node);
                continue;
            }
            usesX |= color == Machine.X;
            usesY |= color == Machine.Y;
            _state[node] = NodeState.Colored;
            _color[node] = color;
        }
        for (int v = Colors; v < _count; v++)
        {
            if (_state[v] == NodeState.Coalesced)
            {
                int alias = Alias(v);
                if (_state[alias] == NodeState.Spilled)
                {
                    _spilled.Add(v);
                }
                else
                {
                    _color[v] = _color[alias];
                }
            }
        }
    }

    private int Choose(int node, int free, bool usesX, bool usesY)
    {
        // The register of the other side of a copy makes that copy disappear.
        if (_movesOf[node] is { } moves)
        {
            foreach (int move in moves)
            {
                int other = Alias(_moves[move].To);
                if (other == node)
                {
                    other = Alias(_moves[move].From);
                }
                if (other != node && _color[other] >= 0 && _state[other] is NodeState.Colored or NodeState.Precolored
                    && (free & (1 << _color[other])) != 0)
                {
                    return _color[other];
                }
            }
        }
        for (int color = 0; color < Machine.CallerSaved; color++)
        {
            if ((free & (1 << color)) != 0)
            {
                return color;
            }
        }
        bool x = (free & (1 << Machine.X)) != 0;
        bool y = (free & (1 << Machine.Y)) != 0;
        if (x && y)
        {
            return usesX || !usesY ? Machine.X : Machine.Y;
        }
        return x ? Machine.X : Machine.Y;
    }

    // ---- spilling ----

    /// <summary>
    /// Moves the spilled values to the stack. A constant is simply made again where it is needed. Any other value gets
    /// a slot, and a fresh register for each stretch of a block between two calls: loaded at its first use, stored
    /// after each change. If even that is too long, the next round uses a register per instruction.
    /// </summary>
    private void Rewrite()
    {
        int[] home = new int[_count];
        Ins?[] constant = new Ins?[_count];
        bool[] spilled = new bool[_count];
        int[] definitions = new int[_count];
        foreach (int v in _spilled)
        {
            spilled[v] = true;
        }
        foreach (Block block in _function.Blocks)
        {
            foreach (Ins ins in block.Code)
            {
                if (ins.D >= 0 && spilled[ins.D])
                {
                    definitions[ins.D]++;
                    constant[ins.D] = ins.Op == IrOp.Mov && !ins.A.IsReg ? ins : null;
                }
                if (Flow.Steps(ins) && spilled[ins.A.Id])
                {
                    definitions[ins.A.Id] += 2;
                }
            }
        }
        foreach (int v in _spilled)
        {
            if (definitions[v] != 1)
            {
                constant[v] = null;
            }
            if (constant[v] is not null)
            {
                continue;
            }
            home[v] = _function.HomeSlot[v];
            if (home[v] < 0)
            {
                home[v] = _function.Slots.Count;
                _function.Slots.Add(new Slot { Name = "saved value", Size = 2 });
                _function.HomeSlot[v] = home[v];
            }
        }

        Dictionary<int, int> current = [];
        List<Ins> code = [];
        foreach (Block block in _function.Blocks)
        {
            current.Clear();
            code.Clear();
            for (int i = 0; i < block.Code.Count; i++)
            {
                if (block.Code[i] is { Op: IrOp.Mov, D: >= 0, Makes: not null } made && spilled[made.D] && constant[made.D] is not null)
                {
                    // It is made again wherever it is needed, and this instruction goes.
                    Marks.Gone(block.Code, i);
                }
            }
            Mark[]? waiting = null;
            foreach (Ins ins in block.Code)
            {
                ins.Before = Marks.Join(waiting, ins.Before);
                waiting = null;
                if (ins.Op == IrOp.CountDown && spilled[ins.D])
                {
                    // The new value must reach its slot before the jump, so the instruction is taken apart.
                    Ins step = new() { Op = IrOp.Add, D = ins.D, A = ins.A, B = Operand.Const(-1), Line = ins.Line, File = ins.File, Before = ins.Before, Makes = ins.Makes };
                    (ins.Before, ins.After, ins.Makes) = (ins.After, null, null);
                    RewriteInstruction(step, code, current, spilled, constant, home);
                    ins.Op = IrOp.Branch;
                    ins.Cond = Isa.Cond.NE;
                    ins.B = Operand.Zero;
                    ins.D = -1;
                }
                if (!RewriteInstruction(ins, code, current, spilled, constant, home))
                {
                    waiting = Marks.Join(Marks.Join(ins.Before, Marks.InsteadOf(ins)), ins.After);
                }
                if (ins.Op is IrOp.Call or IrOp.Assembly or IrOp.SystemCall)
                {
                    current.Clear();
                }
            }
            block.Code.Clear();
            block.Code.AddRange(code);
        }
    }

    private bool IsHomeOf(int v, Operand address, int[] home, Ins?[] constant)
    {
        return constant[v] is null && address.Kind == OperandKind.Slot && address.Id == home[v] && address.Value == 0;
    }

    /// <returns>False when nothing is left of the instruction.</returns>
    private bool RewriteInstruction(Ins ins, List<Ins> code, Dictionary<int, int> current, bool[] spilled, Ins?[] constant, int[] home)
    {
        if (ins.D >= 0 && ins.D < spilled.Length && spilled[ins.D])
        {
            if (constant[ins.D] is not null)
            {
                return false;
            }
            if (ins.Op == IrOp.Load && IsHomeOf(ins.D, ins.A, home, constant))
            {
                // The value is in its slot already.
                current.Remove(ins.D);
                return false;
            }
        }
        if (ins.Op == IrOp.Store && ins.C.IsReg && spilled[ins.C.Id] && IsHomeOf(ins.C.Id, ins.A, home, constant))
        {
            return false;
        }

        Operand Replace(Operand operand)
        {
            if (!operand.IsReg || !spilled[operand.Id])
            {
                return operand;
            }
            int v = operand.Id;
            if (current.TryGetValue(v, out int known))
            {
                return Operand.Reg(known);
            }
            bool perInstruction = SplitLevel(v) >= 1 || constant[v] is not null;
            int register = NewRegister((byte)(perInstruction ? 2 : 1), _function.Narrow[v]);
            if (constant[v] is { } made)
            {
                code.Add(new Ins { Op = IrOp.Mov, D = register, A = made.A, Line = ins.Line, File = ins.File });
            }
            else
            {
                _function.HomeSlot[register] = home[v];
                code.Add(new Ins
                {
                    Op = IrOp.Load,
                    D = register,
                    A = Operand.Slot(home[v], 0),
                    Size = _function.Narrow[v] ? 1 : 2,
                    Line = ins.Line,
                    File = ins.File,
                });
            }
            current[v] = register;
            return Operand.Reg(register);
        }

        ins.A = Replace(ins.A);
        ins.B = Replace(ins.B);
        ins.C = Replace(ins.C);
        if (ins.Arguments is not null)
        {
            for (int i = 0; i < ins.Arguments.Length; i++)
            {
                ins.Arguments[i] = Replace(ins.Arguments[i]);
            }
        }
        code.Add(ins);
        if (ins.D >= 0 && spilled[ins.D])
        {
            int v = ins.D;
            bool overwrites = current.TryGetValue(v, out int register) && ((ins.A.IsReg && ins.A.Id == register) || (ins.Op == IrOp.DivideBoth && ins.B.Id == register));
            if (!overwrites)
            {
                register = NewRegister((byte)(SplitLevel(v) >= 1 ? 2 : 1), _function.Narrow[v]);
                _function.HomeSlot[register] = home[v];
                current[v] = register;
            }
            ins.D = register;
            StoreHome(ins, code, register, home[v], _function.Narrow[v]);
        }
        if (Flow.Steps(ins))
        {
            foreach (KeyValuePair<int, int> item in current)
            {
                if (item.Value == ins.A.Id)
                {
                    StoreHome(ins, code, ins.A.Id, home[item.Key], _function.Narrow[item.Key]);
                    break;
                }
            }
        }
        // Registers for one instruction only.
        foreach (int v in (int[])[.. current.Keys])
        {
            if (SplitLevel(v) >= 1 || constant[v] is not null)
            {
                current.Remove(v);
            }
        }
        return true;
    }

    private static void StoreHome(Ins at, List<Ins> code, int register, int slot, bool narrow)
    {
        Ins store = new()
        {
            Op = IrOp.Store,
            A = Operand.Slot(slot, 0),
            C = Operand.Reg(register),
            Size = narrow ? 1 : 2,
            Line = at.Line,
            File = at.File,
        };
        code.Add(store);
    }

    // ---- result ----

    private Operand Final(Operand operand)
    {
        return operand.IsReg ? Operand.Reg(_color[operand.Id]) : operand;
    }

    private (bool X, bool Y) Finish()
    {
        bool x = false;
        bool y = false;
        foreach (Block block in _function.Blocks)
        {
            foreach (Ins ins in block.Code)
            {
                ins.A = Final(ins.A);
                ins.B = Final(ins.B);
                ins.C = Final(ins.C);
                if (ins.D >= 0)
                {
                    ins.D = _color[ins.D];
                    x |= ins.D == Machine.X;
                    y |= ins.D == Machine.Y;
                }
                if (ins.Op == IrOp.Assembly)
                {
                    (bool usesX, bool usesY) = MentionsSaved(ins.Text!);
                    x |= usesX;
                    y |= usesY;
                }
            }
            for (int i = 0; i + 1 < block.Code.Count; i++)
            {
                Ins ins = block.Code[i];
                if (ins.Op == IrOp.Mov && ins.A.IsReg && ins.A.Id == ins.D)
                {
                    // Both sides of the copy got one register, so that one holds what the copy would have made.
                    Mark[]? holds = ins.Makes is null ? null : [.. ins.Makes.Select(assignment => new Mark(MarkKind.Holds, ins.D, assignment))];
                    block.Code[i + 1].Before = Marks.Join(Marks.Join(Marks.Join(ins.Before, holds), ins.After), block.Code[i + 1].Before);
                }
            }
            block.Code.RemoveAll(ins => ins.Op == IrOp.Mov && ins.A.IsReg && ins.A.Id == ins.D);
        }
        return (x, y);
    }
}
