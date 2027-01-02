using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Toolchain.C;

/// <summary>
/// The main optimising pass. It walks each chain of blocks that can only be entered from the top and remembers what is
/// known on the way: which registers are copies or constants, which results have been computed before, and what memory
/// holds. With that it folds constants, drops repeated work, merges address arithmetic into loads and stores, joins
/// compares with their branches and decides branches whose outcome is known.
/// </summary>
/// <remarks>
/// A register gets a new version number each time it changes. A fact names the versions it was built from, so it stops
/// being true by itself when one of them is overwritten.
/// </remarks>
internal sealed class LocalOptimizer
{
    private const int MemoryFactLimit = 40;

    private readonly record struct CopyFact(Operand Value, int Version);

    private sealed record Definition(IrOp Op, Cond Cond, Operand A, int VersionA, Operand B, int VersionB);

    private readonly record struct Key(IrOp Op, Cond Cond, Operand A, int VersionA, Operand B, int VersionB);

    private readonly record struct MemoryFact(Operand A, int VersionA, Operand B, int Size, Operand Value, int VersionValue);

    private readonly record struct Undo(int Register, int Version, CopyFact Copy, Definition? Definition);

    private readonly IrFunction _function;
    private readonly Block?[] _index;
    private readonly int[] _version;
    private readonly CopyFact[] _copy;
    private readonly Definition?[] _definition;

    /// <summary>Registers that are set once in the whole function, to a constant or fixed address, and how deep that happens.</summary>
    private readonly Operand[] _fixed;
    private readonly int[] _fixedDepth;
    private readonly Dictionary<Key, (int Register, int Version)> _known = [];
    private readonly List<Undo> _undo = [];
    private readonly bool[] _done;

    /// <summary>Blocks that were rewritten with facts from their only predecessor, so no other way in may be added.</summary>
    private readonly bool[] _inherits;
    private List<MemoryFact> _memory = [];

    /// <summary>Indexes that were found to be below Count on every way here.</summary>
    private readonly List<(Operand Index, int Version, int Count)> _checks = [];
    private List<Ins> _output = [];
    private Block _block = null!;
    private Ins _current = null!;
    private int _stamp;

    /// <summary>Marks of an instruction that left nothing behind. They go to the next one.</summary>
    private Mark[]? _waiting;

    public bool Changed { get; private set; }

    public LocalOptimizer(IrFunction function, Block?[] index)
    {
        _function = function;
        _index = index;
        // Some rules make a new register. Those are written once, so they need no version and are not followed here.
        int size = function.RegisterCount;
        _version = new int[size];
        _copy = new CopyFact[size];
        _definition = new Definition?[size];
        _fixed = new Operand[size];
        _fixedDepth = new int[size];
        _done = new bool[index.Length];
        _inherits = new bool[index.Length];
        FindFixed();
    }

    public void Run()
    {
        foreach (Block block in _function.Blocks)
        {
            if (!_done[block.Id] && (block.Predecessors.Count != 1 || block == _function.Blocks[0]))
            {
                Reset();
                Walk(block);
            }
        }
        // What is left hangs on a loop nobody enters from outside; Clean will remove it.
    }

    private void FindFixed()
    {
        int[] count = new int[_function.RegisterCount];
        foreach (Block block in _function.Blocks)
        {
            foreach (Ins ins in block.Code)
            {
                if (ins.D >= 0)
                {
                    count[ins.D]++;
                    bool isFixed = ins.Op == IrOp.Mov && !ins.A.IsReg;
                    _fixed[ins.D] = isFixed && count[ins.D] == 1 ? ins.A : Operand.None;
                    _fixedDepth[ins.D] = block.Depth;
                }
                if (Flow.Steps(ins))
                {
                    count[ins.A.Id] += 2;
                    _fixed[ins.A.Id] = Operand.None;
                }
            }
        }
        for (int i = 0; i < count.Length; i++)
        {
            if (count[i] != 1)
            {
                _fixed[i] = Operand.None;
            }
        }
    }

    private void Reset()
    {
        _undo.Clear();
        _memory = [];
        _checks.Clear();
        _known.Clear();
        Array.Clear(_copy);
        Array.Clear(_definition);
        for (int i = 0; i < _version.Length; i++)
        {
            _version[i] = ++_stamp;
        }
    }

    private void Walk(Block block)
    {
        Limits.CheckStack();
        _done[block.Id] = true;
        _block = block;
        List<Ins> old = [.. block.Code];
        _output = block.Code;
        _output.Clear();
        _waiting = null;
        foreach (Ins ins in old)
        {
            _current = ins;
            (Mark[]? before, Mark[]? after, int[]? makes, int result, int first) = (Marks.Join(_waiting, ins.Before), ins.After, ins.Makes, ins.D, _output.Count);
            (ins.Before, ins.After, ins.Makes) = (null, null, null);
            Visit(ins);
            _waiting = Marks.Spread(_output, first, before, after, makes, result);
        }
        Ins end = block.End;
        if (end.Op == IrOp.Jump)
        {
            ThreadJump(end);
        }

        List<int> next = [];
        block.Successors(next);
        foreach (int id in next.Distinct())
        {
            Block successor = _index[id]!;
            if (_done[id] || successor.Predecessors.Count != 1 || successor == _function.Blocks[0])
            {
                continue;
            }
            int mark = _undo.Count;
            List<MemoryFact> memory = [.. _memory];
            int checks = _checks.Count;
            LearnFromBranch(end, id);
            _inherits[id] = true;
            Walk(successor);
            Restore(mark);
            _memory = memory;
            _checks.RemoveRange(checks, _checks.Count - checks);
        }
    }

    // ---- facts ----

    private void Restore(int mark)
    {
        for (int i = _undo.Count - 1; i >= mark; i--)
        {
            Undo item = _undo[i];
            _version[item.Register] = item.Version;
            _copy[item.Register] = item.Copy;
            _definition[item.Register] = item.Definition;
        }
        _undo.RemoveRange(mark, _undo.Count - mark);
    }

    private void Define(int register)
    {
        if (register >= _version.Length)
        {
            return;
        }
        _undo.Add(new Undo(register, _version[register], _copy[register], _definition[register]));
        _version[register] = ++_stamp;
        _copy[register] = default;
        _definition[register] = null;
    }

    private int VersionOf(Operand operand)
    {
        return operand.IsReg && operand.Id < _version.Length ? _version[operand.Id] : 0;
    }

    /// <summary>If x == 5 held on the way here, x is 5 here.</summary>
    private void LearnFromBranch(Ins end, int target)
    {
        if (!end.A.IsReg || end.A.Id >= _version.Length || !end.B.IsConst)
        {
            return;
        }
        bool equal = (end.Op == IrOp.Branch && end.T1 != end.T2
                && ((end.Cond == Cond.EQ && target == end.T1) || (end.Cond == Cond.NE && target == end.T2)))
            || (end.Op == IrOp.Branch3 && target == end.T2 && target != end.T1 && target != end.T3);
        if (equal)
        {
            int register = end.A.Id;
            _undo.Add(new Undo(register, _version[register], _copy[register], _definition[register]));
            _copy[register] = new CopyFact(end.B, 0);
        }
    }

    /// <summary>The simplest name for a value: a constant, an address, or the register it was copied from.</summary>
    private Operand Resolve(Operand operand, bool needsRegister = false)
    {
        if (!operand.IsReg || operand.Id >= _version.Length)
        {
            return operand;
        }
        CopyFact copy = _copy[operand.Id];
        if (!copy.Value.IsNone && (!copy.Value.IsReg || VersionOf(copy.Value) == copy.Version))
        {
            return copy.Value;
        }
        Operand value = _fixed[operand.Id];
        // A constant kept in a register outside a loop is there to save work inside it.
        if (!value.IsNone && !(needsRegister && _block.Depth > _fixedDepth[operand.Id]))
        {
            return value;
        }
        return operand;
    }

    private Definition? DefinitionOf(Operand operand)
    {
        if (!operand.IsReg || operand.Id >= _version.Length || _definition[operand.Id] is not { } definition)
        {
            return null;
        }
        return VersionOf(definition.A) == definition.VersionA && VersionOf(definition.B) == definition.VersionB ? definition : null;
    }

    private bool IsNarrow(Operand operand)
    {
        if (operand.IsConst)
        {
            return Math.Abs(operand.Value) <= T3.TryteMax;
        }
        if (!operand.IsReg)
        {
            return false;
        }
        if (_function.Narrow[operand.Id])
        {
            return true;
        }
        return DefinitionOf(operand) switch
        {
            { Op: IrOp.Set or IrOp.Compare3 or IrOp.Sign } => true,
            { Op: IrOp.Mask, B: { IsConst: true } mask } => Math.Abs(mask.Value) <= T3.TryteMax,
            _ => false,
        };
    }

    // ---- instructions ----

    private void Put(Ins ins)
    {
        ins.Line = _current.Line;
        ins.File = _current.File;
        _output.Add(ins);
    }

    private void Visit(Ins ins)
    {
        switch (ins.Op)
        {
            case IrOp.Nop:
                return;
            case IrOp.Mov:
                ins.A = Resolve(ins.A);
                PutMove(ins);
                return;
            case >= IrOp.Add and <= IrOp.Compare3:
                VisitPure(ins);
                return;
            case IrOp.Load:
                VisitLoad(ins);
                return;
            case IrOp.Store:
                VisitStore(ins);
                return;
            case IrOp.LoadStep:
            case IrOp.LoadBack:
                Put(ins);
                Define(ins.A.Id);
                Define(ins.D);
                return;
            case IrOp.StoreStep:
            case IrOp.StoreBack:
                ins.C = StoredValue(Resolve(ins.C, true), ins.Size);
                Forget(ins.A, Operand.None, ins.Size, true);
                Put(ins);
                Define(ins.A.Id);
                return;
            case IrOp.Push:
                ins.C = Resolve(ins.C, true);
                Put(ins);
                return;
            case IrOp.Call:
                ins.A = Resolve(ins.A);
                if (ins.A.Kind == OperandKind.Slot)
                {
                    ins.A = _current.A;
                }
                ForgetShared();
                Put(ins);
                break;
            case IrOp.SystemCall:
                for (int i = 0; i < ins.Arguments!.Length; i++)
                {
                    ins.Arguments[i] = Resolve(ins.Arguments[i]);
                }
                ForgetShared();
                Put(ins);
                break;
            case IrOp.Swap:
                FoldAddress(ins);
                ins.C = Resolve(ins.C, true);
                Forget(ins.A, ins.B, ins.Size, false);
                ForgetShared();
                Put(ins);
                break;
            case IrOp.PortIn:
            case IrOp.PortOut:
                ins.A = Resolve(ins.A);
                ins.C = Resolve(ins.C, true);
                // A port may start a device that writes to memory.
                ForgetShared();
                Put(ins);
                break;
            case IrOp.Check:
                ins.A = Resolve(ins.A, true);
                if (!IsInside(ins))
                {
                    Put(ins);
                    _checks.Add((ins.A, VersionOf(ins.A), ins.B.Value));
                }
                return;
            case IrOp.Assembly:
                _memory.Clear();
                Put(ins);
                break;
            case IrOp.Branch:
                VisitBranch(ins);
                return;
            case IrOp.Branch3:
                VisitBranch3(ins);
                return;
            case IrOp.Return:
                ins.A = Resolve(ins.A);
                Put(ins);
                return;
            default:
                Put(ins);
                break;
        }
        if (ins.D >= 0)
        {
            Define(ins.D);
        }
    }

    /// <summary>An index check that cannot fail: a constant in range, or the same index was checked on every way here.</summary>
    private bool IsInside(Ins check)
    {
        int count = check.B.Value;
        if (check.A.IsConst)
        {
            return check.A.Value >= 0 && check.A.Value < count;
        }
        int version = VersionOf(check.A);
        return (version != 0 && _checks.Exists(item => item.Index == check.A && item.Version == version && item.Count <= count))
            || (DefinitionOf(check.A) is { Op: IrOp.Set } && count >= 2);
    }

    private void PutMove(Ins ins)
    {
        if (ins.A.IsReg && ins.A.Id == ins.D)
        {
            Changed = true;
            return;
        }
        int version = VersionOf(ins.A);
        Put(ins);
        Define(ins.D);
        if (ins.D < _version.Length)
        {
            _copy[ins.D] = new CopyFact(ins.A, version);
        }
    }

    private void PutCopy(Ins ins, Operand value)
    {
        Changed = true;
        PutMove(new Ins { Op = IrOp.Mov, D = ins.D, A = value });
    }

    private void VisitPure(Ins ins)
    {
        ins.A = Resolve(ins.A);
        ins.B = Resolve(ins.B);
        if (Simplify(ins) is { } value)
        {
            PutCopy(ins, value);
            return;
        }
        Key key = new(ins.Op, ins.Op == IrOp.Set ? ins.Cond : Cond.AL, ins.A, VersionOf(ins.A), ins.B, VersionOf(ins.B));
        if (_known.TryGetValue(key, out (int Register, int Version) known) && _version[known.Register] == known.Version)
        {
            PutCopy(ins, Operand.Reg(known.Register));
            return;
        }
        Definition definition = new(ins.Op, ins.Cond, ins.A, key.VersionA, ins.B, key.VersionB);
        Put(ins);
        Define(ins.D);
        if (ins.D < _version.Length)
        {
            _definition[ins.D] = definition;
            _known[key] = (ins.D, _version[ins.D]);
        }
    }

    // ---- arithmetic rules ----

    private static int Fold(IrOp op, int a, int b)
    {
        return op switch
        {
            IrOp.Add => T3.Wrap18((long)a + b),
            IrOp.Sub => T3.Wrap18((long)a - b),
            IrOp.Mul => T3.Wrap18((long)a * b),
            IrOp.MulHigh => (int)((((long)a * b) - T3.Wrap18((long)a * b)) / T3.WordMod),
            IrOp.Div => a / b,
            IrOp.Mod => a % b,
            IrOp.And => T3.Min(a, b),
            IrOp.Or => T3.Max(a, b),
            IrOp.Xor => T3.Sum(a, b),
            IrOp.Mask => T3.Mask(a, b),
            IrOp.Consensus => T3.Consensus(a, b),
            IrOp.Dot => T3.Dot(a, b),
            IrOp.Shl => T3.Shl(a, b),
            IrOp.Shr => T3.Shr(a, b),
            IrOp.Compare3 => Math.Sign((long)a - b),
            IrOp.Neg => -a,
            IrOp.Abs => Math.Abs(a),
            IrOp.Sign => Math.Sign(a),
            IrOp.Nti => T3.Nti(a),
            IrOp.Pti => T3.Pti(a),
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Not foldable."),
        };
    }

    /// <summary>Rewrites the instruction in place where that helps. Returns a value if no instruction is needed at all.</summary>
    private Operand? Simplify(Ins ins)
    {
        if (ins.Op == IrOp.Set)
        {
            bool? outcome = SimplifyCompare(ref ins.Cond, ref ins.A, ref ins.B);
            return outcome is null ? null : Operand.Const(outcome.Value ? 1 : 0);
        }
        if (Legalizer.Commutes(ins.Op) && !ins.A.IsReg && ins.B.IsReg)
        {
            (ins.A, ins.B) = (ins.B, ins.A);
        }
        for (int round = 0; round < 8; round++)
        {
            bool isUnary = ins.B.IsNone;
            bool dividesByZero = ins.Op is IrOp.Div or IrOp.Mod && ins.B.Is(0);
            if (ins.A.IsConst && (isUnary || ins.B.IsConst) && !dividesByZero)
            {
                return Operand.Const(Fold(ins.Op, ins.A.Value, ins.B.Value));
            }
            if (Rule(ins, out bool again) is { } value)
            {
                return value;
            }
            if (!again)
            {
                break;
            }
            Changed = true;
        }
        return null;
    }

    private Operand? Rule(Ins ins, out bool again)
    {
        again = false;
        Operand a = ins.A;
        Operand b = ins.B;
        Definition? inner = DefinitionOf(a);
        switch (ins.Op)
        {
            case IrOp.Sub:
                if (a == b)
                {
                    return Operand.Zero;
                }
                if (b.IsConst)
                {
                    // One form for x - 5 and x + -5, so that they are recognised as related.
                    ins.Op = IrOp.Add;
                    ins.B = Operand.Const(-b.Value);
                    again = true;
                    return null;
                }
                if (a.Is(0))
                {
                    ins.Op = IrOp.Neg;
                    ins.A = b;
                    ins.B = Operand.None;
                    again = true;
                    return null;
                }
                if (a.Kind == OperandKind.Label && b.Kind == OperandKind.Label && a.Name == b.Name)
                {
                    return Operand.Const(a.Value - b.Value);
                }
                if (DefinitionOf(b) is { Op: IrOp.Neg } negated)
                {
                    ins.Op = IrOp.Add;
                    ins.B = negated.A;
                    again = true;
                }
                return null;
            case IrOp.Add:
                if (b.Is(0))
                {
                    return a;
                }
                if (b.IsConst && a.Kind is OperandKind.Label or OperandKind.Slot)
                {
                    return a.Plus(b.Value);
                }
                if (a.IsConst && b.Kind is OperandKind.Label or OperandKind.Slot)
                {
                    return b.Plus(a.Value);
                }
                if (inner is { Op: IrOp.Add, B.IsReg: false } && (b.IsConst || (b.Kind is OperandKind.Label or OperandKind.Slot && inner.B.IsConst)))
                {
                    ins.A = inner.A;
                    ins.B = b.IsConst ? inner.B.Plus(b.Value) : b.Plus(inner.B.Value);
                    again = true;
                    return null;
                }
                if (a.IsReg && b.IsReg && a != b)
                {
                    // p + (i + 2) becomes (p + i) + 2, for the same reason.
                    bool isSecond = DefinitionOf(b) is { Op: IrOp.Add, A.IsReg: true, B.IsConst: true };
                    Definition? shifted = isSecond ? DefinitionOf(b) : inner is { Op: IrOp.Add, A.IsReg: true, B.IsConst: true } ? inner : null;
                    if (shifted is not null)
                    {
                        int sum = _function.NewRegister();
                        Put(new Ins { Op = IrOp.Add, D = sum, A = isSecond ? a : shifted.A, B = isSecond ? shifted.A : b });
                        ins.A = Operand.Reg(sum);
                        ins.B = shifted.B;
                        again = true;
                        return null;
                    }
                }
                if (b.IsReg && DefinitionOf(b) is { Op: IrOp.Neg } subtracted)
                {
                    ins.Op = IrOp.Sub;
                    ins.B = subtracted.A;
                    again = true;
                }
                return null;
            case IrOp.Mul:
                if (b.Is(0))
                {
                    return Operand.Zero;
                }
                if (b.Is(1))
                {
                    return a;
                }
                if (b.Is(-1))
                {
                    ins.Op = IrOp.Neg;
                    ins.B = Operand.None;
                    again = true;
                    return null;
                }
                if (b.IsConst && inner is { Op: IrOp.Add, A.IsReg: true, B.IsConst: true })
                {
                    // (i + 1) * 2 becomes i * 2 + 2: the constant can then move into an address.
                    int product = _function.NewRegister();
                    Put(new Ins { Op = IrOp.Mul, D = product, A = inner.A, B = b });
                    ins.Op = IrOp.Add;
                    ins.A = Operand.Reg(product);
                    ins.B = Operand.Const(T3.Wrap18((long)inner.B.Value * b.Value));
                    again = true;
                    return null;
                }
                if (b.IsConst && inner is { Op: IrOp.Mul, B.IsConst: true })
                {
                    ins.A = inner.A;
                    ins.B = Operand.Const(T3.Wrap18((long)inner.B.Value * b.Value));
                    again = true;
                }
                return null;
            case IrOp.MulHigh:
                return b.Is(0) || b.Is(1) || b.Is(-1) ? Operand.Zero : null;
            case IrOp.Div:
                if (b.Is(1))
                {
                    return a;
                }
                if (b.Is(-1))
                {
                    ins.Op = IrOp.Neg;
                    ins.B = Operand.None;
                    again = true;
                }
                return null;
            case IrOp.Mod:
                return b.Is(1) || b.Is(-1) ? Operand.Zero : null;
            case IrOp.And or IrOp.Or or IrOp.Consensus:
                return a == b ? a : null;
            case IrOp.Xor:
                return b.Is(0) ? a : null;
            case IrOp.Dot:
                return b.Is(0) ? Operand.Zero : null;
            case IrOp.Mask:
                if (b.Is(0))
                {
                    return Operand.Zero;
                }
                if (b.Is(T3.WordMax) || (b.Is(T3.TryteMax) && IsNarrow(a)))
                {
                    return a;
                }
                if (b.IsConst && inner is { Op: IrOp.Mask, B.IsConst: true })
                {
                    ins.A = inner.A;
                    ins.B = Operand.Const(T3.Mask(inner.B.Value, b.Value));
                    again = true;
                    return null;
                }
                if (b.Is(1) && inner is { Op: IrOp.Set or IrOp.Compare3 or IrOp.Sign })
                {
                    return a;
                }
                return null;
            case IrOp.Shl or IrOp.Shr:
            {
                if (!b.IsConst)
                {
                    return null;
                }
                int count = T3.ShiftCount(b.Value);
                if (count == 0)
                {
                    return a;
                }
                if (count < 0)
                {
                    ins.Op = ins.Op == IrOp.Shl ? IrOp.Shr : IrOp.Shl;
                    ins.B = Operand.Const(-count);
                    again = true;
                    return null;
                }
                if (count != b.Value)
                {
                    ins.B = Operand.Const(count);
                }
                // Dropping low trits twice is the same as dropping them at once: balanced ternary rounds without a bias.
                if (inner is { B.IsConst: true } && inner.Op == ins.Op && T3.ShiftCount(inner.B.Value) is int before and > 0 && before + count <= 13)
                {
                    ins.A = inner.A;
                    ins.B = Operand.Const(before + count);
                    again = true;
                }
                return null;
            }
            case IrOp.Neg:
                return inner is { Op: IrOp.Neg } ? inner.A : null;
            case IrOp.Abs:
                if (inner is { Op: IrOp.Neg or IrOp.Abs })
                {
                    ins.A = inner.A;
                    again = true;
                }
                return null;
            case IrOp.Sign:
                return inner is { Op: IrOp.Sign or IrOp.Compare3 or IrOp.Set } ? a : null;
            case IrOp.Compare3:
                if (a == b)
                {
                    return Operand.Zero;
                }
                if (b.Is(0) && a.IsReg)
                {
                    ins.Op = IrOp.Sign;
                    ins.B = Operand.None;
                    again = true;
                }
                return null;
            default:
                return null;
        }
    }

    // ---- compares and branches ----

    private static bool Holds(Cond cond, int sign)
    {
        return Semantics.Holds(cond, sign, 0);
    }

    /// <summary>Finds an easier compare with the same outcome, or the outcome itself.</summary>
    private bool? SimplifyCompare(ref Cond cond, ref Operand a, ref Operand b)
    {
        for (int round = 0; round < 8; round++)
        {
            if (a.IsConst && b.IsConst)
            {
                return Holds(cond, Math.Sign((long)a.Value - b.Value));
            }
            if (a == b)
            {
                return Holds(cond, 0);
            }
            if (!a.IsReg && b.IsReg)
            {
                (a, b) = (b, a);
                cond = Legalizer.Mirror(cond);
            }
            if (!CompareRule(ref cond, ref a, ref b, out bool? outcome))
            {
                return outcome;
            }
            Changed = true;
        }
        return null;
    }

    private bool CompareRule(ref Cond cond, ref Operand a, ref Operand b, out bool? outcome)
    {
        outcome = null;
        if (!b.IsConst || !a.IsReg)
        {
            return false;
        }
        int value = b.Value;
        // Compares with 0 are the shortest.
        (Cond Cond, int From)? nearZero = (cond, value) switch
        {
            (Cond.GE, 1) => (Cond.GT, 1),
            (Cond.LT, 1) => (Cond.LE, 1),
            (Cond.LE, -1) => (Cond.LT, -1),
            (Cond.GT, -1) => (Cond.GE, -1),
            _ => null,
        };
        if (nearZero is not null)
        {
            cond = nearZero.Value.Cond;
            b = Operand.Zero;
            return true;
        }
        bool isEquality = cond is Cond.EQ or Cond.NE;
        if (isEquality && a.Id < _version.Length && _copy[a.Id] is { Value.IsReg: true } old && old.Value.Id < _definition.Length
            && _definition[old.Value.Id] is { Op: IrOp.Add, B.IsConst: true } step
            && step.A == old.Value && step.VersionA == old.Version)
        {
            // n-- compares the old n: that is the new one plus the step.
            a = old.Value;
            b = Operand.Const(T3.Wrap18((long)value + step.B.Value));
            return true;
        }
        if (DefinitionOf(a) is not { } definition)
        {
            return false;
        }
        switch (definition.Op)
        {
            case IrOp.Set when value is 0 or 1:
            {
                bool whenZero = Holds(cond, Math.Sign(0 - value));
                bool whenOne = Holds(cond, Math.Sign(1 - value));
                if (whenZero == whenOne)
                {
                    outcome = whenOne;
                    return false;
                }
                cond = whenOne ? definition.Cond : CodeEmitter.Opposite(definition.Cond);
                a = definition.A;
                b = definition.B;
                return true;
            }
            case IrOp.Compare3 or IrOp.Sign when value is >= -1 and <= 1:
            {
                Cond? direct = FromSigns(Holds(cond, Math.Sign(-1 - value)), Holds(cond, Math.Sign(0 - value)), Holds(cond, Math.Sign(1 - value)), out outcome);
                if (direct is null)
                {
                    return false;
                }
                cond = direct.Value;
                a = definition.A;
                b = definition.Op == IrOp.Sign ? Operand.Zero : definition.B;
                return true;
            }
            case IrOp.Neg:
                cond = Legalizer.Mirror(cond);
                a = definition.A;
                b = Operand.Const(-value);
                return true;
            case IrOp.Add when isEquality && definition.B.IsConst:
                a = definition.A;
                b = Operand.Const(T3.Wrap18((long)value - definition.B.Value));
                return true;
            case IrOp.Sub when isEquality && value == 0:
                a = definition.A;
                b = definition.B;
                return true;
            case IrOp.Mod when isEquality && value == 0 && definition.B.IsConst && Lowering.PowerOf3(Math.Abs(definition.B.Value)) is int power and > 0:
            {
                // Divisible by 9 means the two lowest trits are 0.
                int low = _function.NewRegister();
                Put(new Ins { Op = IrOp.Mask, D = low, A = definition.A, B = Operand.Const((T3.Pow3(power) - 1) / 2) });
                a = Operand.Reg(low);
                Changed = true;
                return false;
            }
            default:
                return false;
        }
    }

    /// <summary>The condition that is true for exactly the given signs of a difference.</summary>
    private static Cond? FromSigns(bool negative, bool zero, bool positive, out bool? outcome)
    {
        outcome = null;
        switch ((negative, zero, positive))
        {
            case (true, true, true):
                outcome = true;
                return null;
            case (false, false, false):
                outcome = false;
                return null;
            case (true, false, false):
                return Cond.LT;
            case (false, true, false):
                return Cond.EQ;
            case (false, false, true):
                return Cond.GT;
            case (true, true, false):
                return Cond.LE;
            case (false, true, true):
                return Cond.GE;
            default:
                return Cond.NE;
        }
    }

    private void PutJump(int target)
    {
        Changed = true;
        Put(new Ins { Op = IrOp.Jump, T1 = target });
    }

    private void VisitBranch(Ins ins)
    {
        ins.A = Resolve(ins.A);
        ins.B = Resolve(ins.B);
        if (SimplifyCompare(ref ins.Cond, ref ins.A, ref ins.B) is { } outcome)
        {
            PutJump(outcome ? ins.T1 : ins.T2);
            return;
        }
        Put(ins);
    }

    private void VisitBranch3(Ins ins)
    {
        ins.A = Resolve(ins.A);
        ins.B = Resolve(ins.B);
        if (SimplifyBranch3(ins) is { } target)
        {
            PutJump(target);
            return;
        }
        Put(ins);
    }

    private int? SimplifyBranch3(Ins ins)
    {
        for (int round = 0; round < 4; round++)
        {
            if (ins.A.IsConst && ins.B.IsConst)
            {
                return ins.A.Value < ins.B.Value ? ins.T1 : ins.A.Value > ins.B.Value ? ins.T3 : ins.T2;
            }
            if (ins.A == ins.B)
            {
                return ins.T2;
            }
            if (!ins.B.Is(0) || DefinitionOf(ins.A) is not { } definition)
            {
                return null;
            }
            switch (definition.Op)
            {
                case IrOp.Compare3:
                    ins.A = definition.A;
                    ins.B = definition.B;
                    break;
                case IrOp.Sign:
                    ins.A = definition.A;
                    break;
                case IrOp.Neg:
                    ins.A = definition.A;
                    (ins.T1, ins.T3) = (ins.T3, ins.T1);
                    break;
                default:
                    return null;
            }
            Changed = true;
        }
        return null;
    }

    /// <summary>
    /// A jump to a block that only decides something: if the decision is known here, jump to where it leads. This lets
    /// for (i = 0; i &lt; 10; i++) enter its body without a first test.
    /// </summary>
    private void ThreadJump(Ins jump)
    {
        for (int hops = 0; hops < 4; hops++)
        {
            Block target = _index[jump.T1]!;
            if (target.Code.Count != 1 || target == _block)
            {
                return;
            }
            Ins decision = target.Code[0].Clone();
            decision.A = Resolve(decision.A);
            decision.B = Resolve(decision.B);
            int? next = null;
            if (decision.Op == IrOp.Branch && decision.A.IsConst && decision.B.IsConst)
            {
                next = Holds(decision.Cond, Math.Sign((long)decision.A.Value - decision.B.Value)) ? decision.T1 : decision.T2;
            }
            else if (decision.Op == IrOp.Branch3 && decision.A.IsConst && decision.B.IsConst)
            {
                next = SimplifyBranch3(decision);
            }
            if (next is null || _inherits[next.Value])
            {
                return;
            }
            jump.T1 = next.Value;
            jump.After = Marks.Join(jump.After, Marks.Join(decision.Before, decision.After));
            Changed = true;
            // The walk below relies on predecessor lists; a second way into the block means nothing is known there.
            Block landing = _index[next.Value]!;
            landing.Predecessors.Add(-1);
        }
    }

    // ---- memory ----

    /// <summary>Moves constant parts of an address into the instruction.</summary>
    private void FoldAddress(Ins ins)
    {
        for (int round = 0; round < 8 && ins.A.IsReg; round++)
        {
            Operand simpler = Resolve(ins.A);
            if (simpler != ins.A)
            {
                if (simpler.IsReg)
                {
                    ins.A = simpler;
                    continue;
                }
                if (ins.B.Kind != OperandKind.Label)
                {
                    ins.A = simpler.Plus(ins.B.Value);
                    ins.B = Operand.None;
                    Changed = true;
                    return;
                }
                if (simpler.IsConst)
                {
                    ins.A = ins.B.Plus(simpler.Value);
                    ins.B = Operand.None;
                    Changed = true;
                    return;
                }
            }
            if (DefinitionOf(ins.A) is not { Op: IrOp.Add, B.IsReg: false } sum || sum.B.Kind == OperandKind.Slot || !sum.A.IsReg)
            {
                return;
            }
            if (sum.B.IsConst)
            {
                ins.B = ins.B.Plus(sum.B.Value);
            }
            else if (ins.B.Kind != OperandKind.Label)
            {
                ins.B = sum.B.Plus(ins.B.Value);
            }
            else
            {
                return;
            }
            ins.A = sum.A;
            Changed = true;
        }
    }

    private void VisitLoad(Ins ins)
    {
        FoldAddress(ins);
        if (ins.Volatile)
        {
            Put(ins);
            Define(ins.D);
            return;
        }
        int version = VersionOf(ins.A);
        foreach (MemoryFact fact in _memory)
        {
            if (fact.A == ins.A && fact.VersionA == version && fact.B == ins.B && fact.Size == ins.Size && VersionOf(fact.Value) == fact.VersionValue)
            {
                PutCopy(ins, fact.Value);
                return;
            }
        }
        Put(ins);
        Define(ins.D);
        // A load that overwrites its own base register leaves nothing to remember.
        if (ins.D < _version.Length && !(ins.A.IsReg && ins.A.Id == ins.D))
        {
            Remember(new MemoryFact(ins.A, version, ins.B, ins.Size, Operand.Reg(ins.D), _version[ins.D]));
        }
    }

    private void Remember(MemoryFact fact)
    {
        if (_memory.Count >= MemoryFactLimit)
        {
            _memory.RemoveAt(0);
        }
        _memory.Add(fact);
    }

    /// <summary>A tryte store ignores the upper half of the register, so a mask that only clears it is not needed.</summary>
    private Operand StoredValue(Operand value, int size)
    {
        if (size == 1)
        {
            if (value.IsConst)
            {
                return Operand.Const(T3.Lo(value.Value));
            }
            if (DefinitionOf(value) is { Op: IrOp.Mask, A.IsReg: true } mask && mask.B.Is(T3.TryteMax))
            {
                Changed = true;
                return mask.A;
            }
        }
        return value;
    }

    private void VisitStore(Ins ins)
    {
        FoldAddress(ins);
        Operand original = Resolve(ins.C, true);
        ins.C = StoredValue(original, ins.Size);
        int version = VersionOf(ins.A);
        Forget(ins.A, ins.B, ins.Size, false);
        Put(ins);
        if (ins.Volatile)
        {
            return;
        }
        if (ins.Size == 2 || IsNarrow(original))
        {
            Operand value = ins.Size == 2 ? ins.C : original;
            if (!value.IsReg || value.Id < _version.Length)
            {
                Remember(new MemoryFact(ins.A, version, ins.B, ins.Size, value, VersionOf(value)));
            }
        }
    }

    /// <summary>Drops what is known about memory a store may have changed.</summary>
    private void Forget(Operand a, Operand b, int size, bool unknownPlace)
    {
        int version = VersionOf(a);
        for (int i = _memory.Count - 1; i >= 0; i--)
        {
            MemoryFact fact = _memory[i];
            if (unknownPlace ? IsShared(fact.A) : MayOverlap(fact, a, version, b, size))
            {
                _memory.RemoveAt(i);
            }
        }
    }

    /// <summary>Drops everything other code can reach.</summary>
    private void ForgetShared()
    {
        _memory.RemoveAll(fact => IsShared(fact.A));
    }

    private bool IsShared(Operand address)
    {
        return address.Kind != OperandKind.Slot || _function.Slots[address.Id].Escapes;
    }

    private bool MayOverlap(MemoryFact fact, Operand a, int version, Operand b, int size)
    {
        string? variable = fact.A.Name ?? fact.B.Name;
        string? other = a.Name ?? b.Name;
        if (variable is not null && other is not null && variable != other)
        {
            // An index into one global array stays inside that array.
            return false;
        }
        if (fact.A.IsReg && a.IsReg)
        {
            bool sameBase = fact.A == a && fact.VersionA == version && fact.B.Kind == b.Kind && fact.B.Name == b.Name;
            return !sameBase || Overlap(fact.B.Value, fact.Size, b.Value, size);
        }
        if (fact.A.IsReg || a.IsReg)
        {
            return IsShared(fact.A.IsReg ? a : fact.A);
        }
        if (fact.A.Kind != a.Kind)
        {
            // A variable and the stack are different places; a plain number may be anywhere.
            return fact.A.IsConst || a.IsConst;
        }
        return fact.A.Id == a.Id && fact.A.Name == a.Name && Overlap(fact.A.Value, fact.Size, a.Value, size);
    }

    private static bool Overlap(int from, int size, int other, int otherSize)
    {
        return from < other + otherSize && other < from + size;
    }
}
