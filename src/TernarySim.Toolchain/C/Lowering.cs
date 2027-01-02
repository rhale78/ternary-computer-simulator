using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Toolchain.C;

/// <summary>
/// Phase 5: from the tree to the linear form. Every operator becomes an instruction on numbered registers, of which
/// there are as many as needed; control flow becomes blocks. With optimisation, local variables get such a register
/// too; without it they live on the stack, where a debugger or a student can watch them.
/// </summary>
internal sealed class Lowering
{
    private const int InlineCopyLimit = 12;
    private const int CharMask = T3.TryteMax;

    /// <summary>Where a value lives: a register, or memory at [A + B].</summary>
    private readonly record struct Place(int Register, Operand A, Operand B, CType Type)
    {
        public bool IsRegister => Register >= 0;
    }

    private readonly bool _optimize;
    private readonly FunctionDefinition _source;
    private readonly DataImages _images;
    private readonly IrFunction _function;
    private readonly Dictionary<string, Block> _labels = [];
    private readonly Dictionary<CaseStmt, Block> _caseBlocks = [];
    private readonly Stack<Block> _breaks = new();
    private readonly Stack<Block> _continues = new();
    private Block _block;
    private int _nextBlock;
    private int _tables;
    private int _depth;
    private int _line;
    private string _file;

    // For the debugger: the variable that lives in a register or slot, the number of the assignment that is being written, and what
    // happened since the last instruction.
    private readonly Dictionary<int, int> _variableIn = [];
    private readonly Dictionary<int, int> _assignmentTo = [];
    private readonly Dictionary<int, int> _variableAt = [];
    private readonly List<Mark> _marks = [];
    private int _assignments;

    private Lowering(FunctionDefinition source, DataImages images, bool optimize, bool debug, CancellationToken stop)
    {
        _source = source;
        _images = images;
        _optimize = optimize;
        _file = source.Symbol.File;
        _line = source.Symbol.Line;
        _function = new IrFunction
        {
            Name = source.Symbol.Label,
            File = _file,
            Line = _line,
            EndLine = source.EndLine,
            HasAssembly = source.HasAssembly,
            TakesVariableArguments = source.TakesVariableArguments,
            Stop = stop,
            Variables = debug ? [] : null,
        };
        _block = NewBlock();
        _function.Blocks.Add(_block);
    }

    public static IrFunction Run(FunctionDefinition source, DataImages images, bool optimize, bool debug = false, CancellationToken stop = default)
    {
        Lowering lowering = new(source, images, optimize, debug, stop);
        lowering.LowerFunction();
        lowering._function.CheckSize();
        return lowering._function;
    }

    // ---- building blocks ----

    private Block NewBlock()
    {
        return new Block(_nextBlock++) { Depth = _depth };
    }

    private Ins Emit(Ins ins)
    {
        ins.Line = _line;
        ins.File = _file;
        if (_marks.Count > 0)
        {
            ins.Before = [.. _marks];
            _marks.Clear();
        }
        if (_assignmentTo.TryGetValue(ins.D, out int assignment))
        {
            ins.Makes = [assignment];
        }
        if (Flow.Steps(ins) && _assignmentTo.TryGetValue(ins.A.Id, out assignment))
        {
            ins.Moves = [assignment];
        }
        _block.Code.Add(ins);
        return ins;
    }

    // ---- what the debugger is told ----

    private void Track(Symbol symbol, bool isParameter)
    {
        if (_function.Variables is null)
        {
            return;
        }
        int number = _function.Variables.Count;
        bool alwaysInMemory = !symbol.InRegister && (!symbol.Type.IsScalar || symbol.AddressTaken || symbol.Type.Volatile || _source.HasAssembly);
        _function.Variables.Add(new TrackedVariable { Symbol = symbol, Slot = symbol.InRegister ? -1 : symbol.Home, AlwaysInMemory = alwaysInMemory });
        if (symbol.InRegister)
        {
            _variableIn[symbol.Home] = number;
            _assignmentTo[symbol.Home] = ++_assignments;
        }
        else if (!alwaysInMemory && !isParameter)
        {
            _variableAt[symbol.Home] = number;
        }
    }

    /// <summary>The variable in this register has its new value.</summary>
    /// <param name="register">Any register; most hold no variable.</param>
    /// <param name="value">What was assigned, to notice copies of other variables.</param>
    private void Assigned(int register, Expr? value = null)
    {
        if (!_variableIn.TryGetValue(register, out int variable))
        {
            return;
        }
        int same = value is VariableExpr { Symbol: { InRegister: true } other } && other.Home != register ? _variableIn.GetValueOrDefault(other.Home, -1) : -1;
        _marks.Add(new Mark(MarkKind.Assigned, variable, _assignmentTo[register], Same: same));
        _assignmentTo[register] = ++_assignments;
    }

    private bool IsClosed => _block.Code.Count > 0 && _block.End.IsEnd;

    /// <summary>Continues in another block; the current one falls through to it unless it already ended.</summary>
    private void Start(Block block)
    {
        if (!IsClosed)
        {
            Emit(new Ins { Op = IrOp.Jump, T1 = block.Id });
        }
        _marks.Clear();
        block.Depth = _depth;
        _function.Blocks.Add(block);
        _block = block;
    }

    private void Jump(Block target)
    {
        if (!IsClosed)
        {
            Emit(new Ins { Op = IrOp.Jump, T1 = target.Id });
        }
    }

    private void EmitBranch(Cond cond, Operand a, Operand b, Block yes, Block no)
    {
        Emit(new Ins { Op = IrOp.Branch, Cond = cond, A = a, B = b, T1 = yes.Id, T2 = no.Id });
    }

    private Operand Compute(IrOp op, Operand a, Operand b, int into = -1)
    {
        int result = into >= 0 ? into : _function.NewRegister();
        Emit(new Ins { Op = op, D = result, A = a, B = b });
        return Operand.Reg(result);
    }

    private void Move(int into, Operand value)
    {
        if (!(value.IsReg && value.Id == into))
        {
            Emit(new Ins { Op = IrOp.Mov, D = into, A = value });
        }
    }

    private Operand Copy(Operand value)
    {
        int copy = _function.NewRegister();
        Move(copy, value);
        return Operand.Reg(copy);
    }

    private void SetPosition(string file, int line)
    {
        _file = file;
        _line = line;
    }

    // ---- function ----

    private void LowerFunction()
    {
        foreach (Symbol parameter in _source.Parameters)
        {
            int slot = _function.Slots.Count;
            _function.Slots.Add(new Slot { Name = parameter.Name, Size = 2, Argument = parameter.Index, Escapes = parameter.AddressTaken });
            if (!InRegister(parameter))
            {
                parameter.Home = slot;
                Track(parameter, true);
                continue;
            }
            bool narrow = parameter.Type.Size == 1;
            parameter.InRegister = true;
            parameter.Home = _function.NewRegister(narrow, slot);
            Track(parameter, true);
            if (parameter.IsUsed)
            {
                Emit(new Ins { Op = IrOp.Load, D = parameter.Home, A = Operand.Slot(slot, 0), Size = parameter.Type.Size, Narrow = narrow });
                Assigned(parameter.Home);
            }
        }
        LowerBlock(_source.Body);
        if (!IsClosed)
        {
            SetPosition(_source.Body.File, _source.EndLine);
            bool isMain = _source.Symbol.Name == "main" && !_source.HasAssembly;
            Emit(new Ins { Op = IrOp.Return, A = isMain ? Operand.Zero : Operand.None });
        }
    }

    private bool InRegister(Symbol symbol)
    {
        return _optimize && symbol.Type.IsScalar && !symbol.AddressTaken && !symbol.Type.Volatile && !_source.HasAssembly;
    }

    // ---- statements ----

    private void LowerBlock(BlockStmt block)
    {
        foreach (Stmt statement in block.Body)
        {
            LowerStatement(statement);
        }
    }

    private void LowerStatement(Stmt statement)
    {
        Limits.CheckStack();
        if (IsClosed)
        {
            // Code behind return, break or goto is dead unless a label brings it back to life.
            Block next = NewBlock();
            _function.Blocks.Add(next);
            _block = next;
        }
        if (statement is not BlockStmt)
        {
            SetPosition(statement.File, statement.Line);
        }
        switch (statement)
        {
            case BlockStmt block:
                LowerBlock(block);
                break;
            case ExprStmt e:
                Effect(e.Expression);
                break;
            case DeclareStmt declaration:
                LowerDeclaration(declaration);
                break;
            case IfStmt choice:
                LowerIf(choice);
                break;
            case LoopStmt loop:
                LowerLoop(loop);
                break;
            case SwitchStmt choice:
                LowerSwitch(choice);
                break;
            case CaseStmt item:
                Start(_caseBlocks[item]);
                break;
            case BranchStmt branch:
                LowerBranch(branch);
                break;
            case BreakStmt:
                Jump(_breaks.Peek());
                break;
            case ContinueStmt:
                Jump(_continues.Peek());
                break;
            case ReturnStmt result:
                Emit(new Ins { Op = IrOp.Return, A = result.Value is null ? Operand.None : ReturnValue(result.Value) });
                break;
            case GotoStmt jump:
                Jump(LabelBlock(jump.Label));
                break;
            case LabelStmt label:
                Start(LabelBlock(label.Name));
                break;
            case AsmStmt text:
                Emit(new Ins { Op = IrOp.Assembly, Text = text.Text });
                break;
        }
    }

    private Operand ReturnValue(Expr value)
    {
        if (value.Type.Kind == TypeKind.Void)
        {
            Effect(value);
            return Operand.None;
        }
        return Value(value);
    }

    private Block LabelBlock(string name)
    {
        if (!_labels.TryGetValue(name, out Block? block))
        {
            block = NewBlock();
            _labels[name] = block;
        }
        return block;
    }

    private void LowerDeclaration(DeclareStmt declaration)
    {
        Symbol symbol = declaration.Symbol;
        if (symbol.Home < 0)
        {
            if (InRegister(symbol))
            {
                symbol.InRegister = true;
                symbol.Home = _function.NewRegister(symbol.Type.Size == 1);
            }
            else
            {
                symbol.Home = _function.Slots.Count;
                _function.Slots.Add(new Slot { Name = symbol.Name, Size = symbol.Type.Size, Escapes = symbol.AddressTaken });
            }
            Track(symbol, false);
        }
        if (declaration.Initializer is null)
        {
            if ((symbol.InRegister ? _variableIn : _variableAt).TryGetValue(symbol.Home, out int variable))
            {
                _marks.Add(new Mark(MarkKind.Unset, variable));
            }
            return;
        }
        List<InitializerItem> items = declaration.Initializer.Items;
        if (symbol.InRegister)
        {
            ValueInto(items[0].Value, symbol.Home);
            Assigned(symbol.Home, items[0].Value);
            return;
        }
        Operand start = Operand.Slot(symbol.Home, 0);
        if (symbol.Type.IsScalar)
        {
            StoreTo(new Place(-1, start, Operand.None, symbol.Type), Value(items[0].Value));
            return;
        }
        if (items.Count > 6 && items.All(item => item.Value is NumberExpr or AddressExpr))
        {
            string image = _images.Add(symbol.Type.Size, declaration.Initializer);
            CopyBlock(start, Operand.Label(image, 0), symbol.Type.Size);
            return;
        }
        if (items.Sum(item => item.Type.Size) < symbol.Type.Size)
        {
            ClearBlock(start, symbol.Type.Size);
        }
        foreach (InitializerItem item in items)
        {
            Operand value = Value(item.Value);
            Operand at = start.Plus(item.Offset);
            if (item.Type.Kind == TypeKind.Struct)
            {
                CopyBlock(at, value, item.Type.Size);
            }
            else
            {
                StoreTo(new Place(-1, at, Operand.None, item.Type), value);
            }
        }
    }

    private void LowerIf(IfStmt choice)
    {
        // An else-if chain can be long, so its links are walked without nesting. Their ends follow, the last one first.
        Stack<Block> ends = new();
        for (IfStmt? link = choice; link is not null;)
        {
            SetPosition(link.File, link.Line);
            Block then = NewBlock();
            Block end = NewBlock();
            Block otherwise = link.Else is null ? end : NewBlock();
            ends.Push(end);
            Condition(link.Condition, then, otherwise);
            Start(then);
            LowerStatement(link.Then);
            IfStmt? next = link.Else as IfStmt;
            if (link.Else is not null)
            {
                Jump(end);
                Start(otherwise);
                if (next is null)
                {
                    LowerStatement(link.Else);
                }
            }
            link = next;
        }
        while (ends.TryPop(out Block? end))
        {
            Start(end);
        }
    }

    private void LowerLoop(LoopStmt loop)
    {
        if (loop.Start is not null)
        {
            LowerStatement(loop.Start);
            SetPosition(loop.File, loop.Line);
        }
        _depth++;
        Block body = NewBlock();
        Block test = NewBlock();
        Block step = loop.Step is null ? test : NewBlock();
        _depth--;
        Block end = NewBlock();
        bool testAtTop = !loop.TestsLast && !_optimize && loop.Condition is not null;
        // Optimised loops test at the bottom, which saves one jump per round.
        _depth++;
        if (testAtTop)
        {
            Start(test);
            Condition(loop.Condition!, body, end);
        }
        else if (!loop.TestsLast && loop.Condition is not null)
        {
            Jump(test);
        }
        Start(body);
        _breaks.Push(end);
        _continues.Push(step);
        LowerStatement(loop.Body);
        _breaks.Pop();
        _continues.Pop();
        if (loop.Step is not null)
        {
            Start(step);
            SetPosition(loop.File, loop.Line);
            Effect(loop.Step);
        }
        if (testAtTop)
        {
            SetPosition(loop.File, loop.Line);
            Jump(test);
        }
        else
        {
            Start(test);
            SetPosition(loop.File, loop.TestsLast ? loop.EndLine : loop.Line);
            if (loop.Condition is null)
            {
                Jump(body);
            }
            else
            {
                Condition(loop.Condition, body, end);
            }
        }
        _depth--;
        Start(end);
    }

    private void LowerBranch(BranchStmt branch)
    {
        Block end = NewBlock();
        Block negative = branch.Negative is null ? end : NewBlock();
        Block zero = branch.Zero is null ? end : NewBlock();
        Block positive = branch.Positive is null ? end : NewBlock();
        ThreeWay(branch.Selector, negative, zero, positive);
        // The zero part comes first, because BR3 falls through to it.
        foreach ((Stmt? part, Block block) in ((Stmt?, Block)[])[(branch.Zero, zero), (branch.Negative, negative), (branch.Positive, positive)])
        {
            if (part is not null)
            {
                Start(block);
                LowerStatement(part);
                Jump(end);
            }
        }
        Start(end);
    }

    private void ThreeWay(Expr selector, Block negative, Block zero, Block positive)
    {
        Operand a;
        Operand b = Operand.Zero;
        if (selector is BinaryExpr { Op: BinaryOp.Compare3 } compare)
        {
            (a, b) = Pair(compare.Left, compare.Right);
        }
        else
        {
            a = Value(selector);
        }
        Emit(new Ins { Op = IrOp.Branch3, A = a, B = b, T1 = negative.Id, T2 = zero.Id, T3 = positive.Id });
    }

    private void LowerSwitch(SwitchStmt choice)
    {
        Block end = NewBlock();
        Block otherwise = end;
        List<(int Value, Block Block)> cases = [];
        foreach (CaseStmt item in choice.Cases)
        {
            Block block = NewBlock();
            _caseBlocks[item] = block;
            if (item.Value is int value)
            {
                cases.Add((value, block));
            }
            else
            {
                otherwise = block;
            }
        }
        cases.Sort((x, y) => x.Value.CompareTo(y.Value));
        Operand selector = Value(choice.Value);
        if (cases.Count == 0)
        {
            Jump(otherwise);
        }
        else
        {
            if (!selector.IsReg)
            {
                selector = Copy(selector);
            }
            Dispatch(selector, cases, 0, cases.Count - 1, otherwise, int.MinValue, int.MaxValue);
        }
        _breaks.Push(end);
        LowerStatement(choice.Body);
        _breaks.Pop();
        Start(end);
    }

    /// <summary>
    /// Chooses among sorted cases: a jump table when they lie close together, a few compares when there are few, and
    /// otherwise a tree that throws away half of them with each three-way compare. The selector is known to lie between
    /// least and most.
    /// </summary>
    private void Dispatch(Operand selector, List<(int Value, Block Block)> cases, int first, int last, Block otherwise, int least, int most)
    {
        int count = last - first + 1;
        if (count == 0)
        {
            Jump(otherwise);
            return;
        }
        long span = (long)cases[last].Value - cases[first].Value + 1;
        if (count >= 5 && span <= count * 3L)
        {
            int low = cases[first].Value;
            int high = cases[last].Value;
            if (least < low)
            {
                Block next = NewBlock();
                EmitBranch(Cond.LT, selector, Operand.Const(low), otherwise, next);
                Start(next);
            }
            if (most > high)
            {
                Block next = NewBlock();
                EmitBranch(Cond.GT, selector, Operand.Const(high), otherwise, next);
                Start(next);
            }
            int[] table = new int[span];
            Array.Fill(table, otherwise.Id);
            for (int i = first; i <= last; i++)
            {
                table[cases[i].Value - low] = cases[i].Block.Id;
            }
            Operand offset = Compute(IrOp.Add, selector, selector);
            string label = $".T{++_tables}";
            Operand target = Operand.Reg(_function.NewRegister());
            Emit(new Ins { Op = IrOp.Load, D = target.Id, A = offset, B = Operand.Label(label, -2 * low), Size = 2 });
            Emit(new Ins { Op = IrOp.JumpTable, A = target, Table = table, Text = label });
            return;
        }
        if (count <= 3)
        {
            for (int i = first; i <= last; i++)
            {
                bool isLast = i == last;
                if (isLast && least == most && least == cases[i].Value)
                {
                    Jump(cases[i].Block);
                    return;
                }
                Block next = isLast ? otherwise : NewBlock();
                EmitBranch(Cond.EQ, selector, Operand.Const(cases[i].Value), cases[i].Block, next);
                if (!isLast)
                {
                    Start(next);
                }
            }
            return;
        }
        int middle = (first + last) / 2;
        Block below = NewBlock();
        Block above = NewBlock();
        int pivot = cases[middle].Value;
        Emit(new Ins
        {
            Op = IrOp.Branch3,
            A = selector,
            B = Operand.Const(pivot),
            T1 = below.Id,
            T2 = cases[middle].Block.Id,
            T3 = above.Id,
        });
        Start(below);
        Dispatch(selector, cases, first, middle - 1, otherwise, least, pivot - 1);
        Start(above);
        Dispatch(selector, cases, middle + 1, last, otherwise, pivot + 1, most);
    }

    // ---- conditions ----

    private static Cond? CondOf(BinaryOp op)
    {
        return op switch
        {
            BinaryOp.Eq => Cond.EQ,
            BinaryOp.Ne => Cond.NE,
            BinaryOp.Lt => Cond.LT,
            BinaryOp.Le => Cond.LE,
            BinaryOp.Gt => Cond.GT,
            BinaryOp.Ge => Cond.GE,
            _ => null,
        };
    }

    /// <summary>Jumps to one of two blocks. &amp;&amp;, || and ! become jumps and leave no value behind.</summary>
    private void Condition(Expr e, Block yes, Block no)
    {
        Limits.CheckStack();
        switch (e)
        {
            case NumberExpr n:
                Jump(n.Value != 0 ? yes : no);
                return;
            case LogicalExpr logical:
            {
                Block second = NewBlock();
                if (logical.IsAnd)
                {
                    Condition(logical.Left, second, no);
                }
                else
                {
                    Condition(logical.Left, yes, second);
                }
                Start(second);
                Condition(logical.Right, yes, no);
                return;
            }
            case BinaryExpr { Op: BinaryOp.Eq, Right: NumberExpr { Value: 0 } } negation:
                Condition(negation.Left, no, yes);
                return;
            case BinaryExpr { Op: BinaryOp.Ne, Right: NumberExpr { Value: 0 } } test:
                Condition(test.Left, yes, no);
                return;
            case BinaryExpr compare when CondOf(compare.Op) is { } cond:
            {
                (Operand a, Operand b) = Pair(compare.Left, compare.Right);
                EmitBranch(cond, a, b, yes, no);
                return;
            }
            case CommaExpr comma:
                Effect(comma.First);
                Condition(comma.Second, yes, no);
                return;
            default:
                EmitBranch(Cond.NE, Value(e), Operand.Zero, yes, no);
                return;
        }
    }

    // ---- expressions ----

    /// <summary>Two operands, left first. If the right one changes variables, the left value is put aside.</summary>
    private (Operand Left, Operand Right) Pair(Expr left, Expr right)
    {
        Operand a = Value(left);
        if (right.HasEffect && a.IsReg)
        {
            a = Copy(a);
        }
        return (a, Value(right));
    }

    /// <summary>Evaluates an expression for what it does; its value is not needed.</summary>
    private void Effect(Expr e)
    {
        Limits.CheckStack();
        switch (e)
        {
            case CommaExpr comma:
                Effect(comma.First);
                Effect(comma.Second);
                return;
            case AssignExpr assign:
                Assign(assign, false);
                return;
            case UpdateExpr update:
                Update(update, false);
                return;
            case CallExpr call:
                Call(call, false, -1);
                return;
            case BuiltinExpr { Which: Builtin.Out } output:
                PortOut(output);
                return;
            case NarrowExpr narrow:
                Effect(narrow.Operand);
                return;
            case LogicalExpr logical when logical.Right.HasEffect:
            {
                Block second = NewBlock();
                Block end = NewBlock();
                Condition(logical.Left, logical.IsAnd ? second : end, logical.IsAnd ? end : second);
                Start(second);
                Effect(logical.Right);
                Start(end);
                return;
            }
            case ConditionalExpr choice when choice.WhenTrue.HasEffect || choice.WhenFalse.HasEffect:
            {
                Block yes = NewBlock();
                Block no = NewBlock();
                Block end = NewBlock();
                Condition(choice.Condition, yes, no);
                Start(yes);
                Effect(choice.WhenTrue);
                Jump(end);
                Start(no);
                Effect(choice.WhenFalse);
                Start(end);
                return;
            }
            case SelectExpr select when select.Negative.HasEffect || select.Zero.HasEffect || select.Positive.HasEffect:
            {
                Block negative = NewBlock();
                Block zero = NewBlock();
                Block positive = NewBlock();
                Block end = NewBlock();
                ThreeWay(select.Selector, negative, zero, positive);
                foreach ((Expr arm, Block block) in ((Expr, Block)[])[(select.Zero, zero), (select.Negative, negative), (select.Positive, positive)])
                {
                    Start(block);
                    Effect(arm);
                    Jump(end);
                }
                Start(end);
                return;
            }
            case NumberExpr or AddressExpr or StringExpr:
                return;
            case VariableExpr variable when !variable.Type.Volatile || !variable.Type.IsScalar:
                return;
            default:
                if (e.Type.Kind != TypeKind.Void || e is ConditionalExpr or SelectExpr)
                {
                    Value(e);
                }
                return;
        }
    }

    /// <summary>
    /// The value of an expression: a register, a constant or a fixed address. It may be the register of a variable itself.
    /// A struct is represented by its address.
    /// </summary>
    private Operand Value(Expr e)
    {
        Limits.CheckStack();
        switch (e)
        {
            case NumberExpr n:
                return Operand.Const(n.Value);
            case AddressExpr a:
                return Operand.Label(a.Label, a.Offset);
            case VariableExpr { Symbol.InRegister: true } variable:
                return Operand.Reg(variable.Symbol.Home);
            case VariableExpr or DerefExpr or MemberExpr when e.Type.Kind is TypeKind.Struct or TypeKind.Array:
                return AddressOf(PlaceOf(e));
            case CheckExpr check:
            {
                Operand index = Value(check.Operand);
                Emit(new Ins
                {
                    Op = IrOp.Check,
                    A = index,
                    B = Operand.Const(check.Count + (check.MayBeBehind ? 1 : 0)),
                    Check = new IndexCheck(check.Count, check.Line, _images.CheckHelper(check.File)),
                });
                return index;
            }
            case KnownExpr known:
                return Operand.Reg(known.Register);
            case CommaExpr comma:
                Effect(comma.First);
                return Value(comma.Second);
            case AssignExpr assign:
                return Assign(assign, true);
            case UpdateExpr update:
                return Update(update, true);
            case AddressOfExpr address:
                return AddressOf(PlaceOf(address.Target));
            default:
            {
                // A struct is handled by its address, which is a word however small the struct is.
                int result = _function.NewRegister(e.Type.IsScalar && e.Type.Size == 1);
                ValueInto(e, result);
                return Operand.Reg(result);
            }
        }
    }

    /// <summary>
    /// Leaves the value in a given register. That register is written only when every part of the expression has been
    /// read, so x = x * 2 + x needs no care from the caller.
    /// </summary>
    private void ValueInto(Expr e, int into)
    {
        Limits.CheckStack();
        switch (e)
        {
            case VariableExpr or DerefExpr or MemberExpr when e.Type.IsScalar && e is not VariableExpr { Symbol.InRegister: true }:
                LoadInto(e, into);
                return;
            case UnaryExpr unary:
            {
                IrOp op = unary.Op switch
                {
                    UnaryOp.Neg => IrOp.Neg,
                    UnaryOp.Nti => IrOp.Nti,
                    _ => IrOp.Pti,
                };
                Compute(op, Value(unary.Operand), Operand.None, into);
                return;
            }
            case BinaryExpr binary:
                BinaryInto(binary, into);
                return;
            case NarrowExpr narrow:
                Compute(IrOp.Mask, Value(narrow.Operand), Operand.Const(narrow.Type.Kind == TypeKind.Trit ? 1 : CharMask), into);
                return;
            case LogicalExpr logical:
            {
                Block yes = NewBlock();
                Block no = NewBlock();
                Block end = NewBlock();
                Condition(logical, yes, no);
                Start(yes);
                Move(into, Operand.Const(1));
                Jump(end);
                Start(no);
                Move(into, Operand.Zero);
                Start(end);
                return;
            }
            case ConditionalExpr choice:
            {
                Block yes = NewBlock();
                Block no = NewBlock();
                Block end = NewBlock();
                Condition(choice.Condition, yes, no);
                Start(yes);
                ArmInto(choice.WhenTrue, into);
                Jump(end);
                Start(no);
                ArmInto(choice.WhenFalse, into);
                Start(end);
                return;
            }
            case SelectExpr select:
            {
                Block negative = NewBlock();
                Block zero = NewBlock();
                Block positive = NewBlock();
                Block end = NewBlock();
                ThreeWay(select.Selector, negative, zero, positive);
                foreach ((Expr arm, Block block) in ((Expr, Block)[])[(select.Zero, zero), (select.Negative, negative), (select.Positive, positive)])
                {
                    Start(block);
                    ArmInto(arm, into);
                    Jump(end);
                }
                Start(end);
                return;
            }
            case CallExpr call:
                Call(call, true, into);
                return;
            case BuiltinExpr builtin:
                BuiltinInto(builtin, into);
                return;
            case CommaExpr comma:
                Effect(comma.First);
                ValueInto(comma.Second, into);
                return;
            default:
                Move(into, Value(e));
                return;
        }
    }

    private void ArmInto(Expr arm, int into)
    {
        if (arm.Type.Kind == TypeKind.Void)
        {
            Effect(arm);
        }
        else
        {
            ValueInto(arm, into);
        }
    }

    private static IrOp OpOf(BinaryOp op)
    {
        return op switch
        {
            BinaryOp.Add => IrOp.Add,
            BinaryOp.Sub => IrOp.Sub,
            BinaryOp.Mul => IrOp.Mul,
            BinaryOp.MulHigh => IrOp.MulHigh,
            BinaryOp.Div => IrOp.Div,
            BinaryOp.Mod => IrOp.Mod,
            BinaryOp.And => IrOp.And,
            BinaryOp.Or => IrOp.Or,
            BinaryOp.Xor => IrOp.Xor,
            BinaryOp.Mask => IrOp.Mask,
            BinaryOp.Consensus => IrOp.Consensus,
            BinaryOp.Dot => IrOp.Dot,
            BinaryOp.Shl => IrOp.Shl,
            BinaryOp.Shr => IrOp.Shr,
            BinaryOp.Compare3 => IrOp.Compare3,
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Not arithmetic."),
        };
    }

    private void BinaryInto(BinaryExpr binary, int into)
    {
        (Operand a, Operand b) = Pair(binary.Left, binary.Right);
        if (CondOf(binary.Op) is { } cond)
        {
            Emit(new Ins { Op = IrOp.Set, D = into, Cond = cond, A = a, B = b });
            return;
        }
        BinaryOperation(binary.Op, a, b, binary.ConstantCount, binary.Exact, into);
    }

    private void BinaryOperation(BinaryOp op, Operand a, Operand b, bool constantCount, bool exact, int into)
    {
        if (op is BinaryOp.Shl or BinaryOp.Shr && constantCount && b.IsConst)
        {
            ShiftBy(a, op == BinaryOp.Shl ? b.Value : -b.Value, into);
            return;
        }
        if (exact && _optimize && b.IsConst && PowerOf3(b.Value) is int power and > 0)
        {
            Compute(IrOp.Shr, a, Operand.Const(power), into);
            return;
        }
        Compute(OpOf(op), a, b, into);
    }

    /// <summary>A shift by a written constant, left when positive. Counts above 13 take two instructions.</summary>
    private void ShiftBy(Operand a, int count, int into)
    {
        IrOp op = count >= 0 ? IrOp.Shl : IrOp.Shr;
        int size = Math.Abs(count);
        if (size >= T3.WordTrits)
        {
            Move(into, Operand.Zero);
            return;
        }
        if (size > 13)
        {
            a = Compute(op, a, Operand.Const(13));
            size -= 13;
        }
        Compute(op, a, Operand.Const(size), into);
    }

    public static int? PowerOf3(int value)
    {
        int power = 0;
        while (value > 1 && value % 3 == 0)
        {
            value /= 3;
            power++;
        }
        return value == 1 ? power : null;
    }

    // ---- memory ----

    private Place PlaceOf(Expr e)
    {
        Limits.CheckStack();
        switch (e)
        {
            case VariableExpr variable:
            {
                Symbol symbol = variable.Symbol;
                if (symbol.Kind == SymbolKind.Global)
                {
                    return new Place(-1, Operand.Label(symbol.Label, 0), Operand.None, e.Type);
                }
                return symbol.InRegister
                    ? new Place(symbol.Home, Operand.None, Operand.None, e.Type)
                    : new Place(-1, Operand.Slot(symbol.Home, 0), Operand.None, e.Type);
            }
            case MemberExpr member:
            {
                Place place = PlaceOf(member.Base);
                return place.B.IsNone
                    ? new Place(-1, place.A.Plus(member.Offset), Operand.None, e.Type)
                    : new Place(-1, place.A, place.B.Plus(member.Offset), e.Type);
            }
            case DerefExpr deref:
            {
                // p[3] and *(p + 3): the constant goes into the instruction.
                if (deref.Pointer is BinaryExpr { Op: BinaryOp.Add, Right: NumberExpr offset } sum)
                {
                    return PlaceAt(Value(sum.Left), offset.Value, e.Type);
                }
                if (deref.Pointer is BinaryExpr { Op: BinaryOp.Sub, Right: NumberExpr back } difference)
                {
                    return PlaceAt(Value(difference.Left), -back.Value, e.Type);
                }
                return PlaceAt(Value(deref.Pointer), 0, e.Type);
            }
            case CommaExpr comma:
                Effect(comma.First);
                return PlaceOf(comma.Second);
            default:
                // A struct that is the result of ?: or an assignment.
                return PlaceAt(Value(e), 0, e.Type);
        }
    }

    private static Place PlaceAt(Operand address, int offset, CType type)
    {
        return address.IsReg
            ? new Place(-1, address, Operand.Const(offset), type)
            : new Place(-1, address.Plus(offset), Operand.None, type);
    }

    private Operand AddressOf(Place place)
    {
        if (place.B.IsNone || place.B.Is(0))
        {
            return place.A;
        }
        return Compute(IrOp.Add, place.A, place.B);
    }

    /// <summary>
    /// Recognises *p++ and *--p on a pointer variable in a register, when the step is exactly one element of one or two
    /// trytes: the machine has instructions for that.
    /// </summary>
    private bool TryStep(Expr e, out int pointer, out bool back)
    {
        pointer = -1;
        back = false;
        if (!_optimize || e is not DerefExpr { Pointer: { } inner } || !e.Type.IsScalar || e.Type.Volatile)
        {
            return false;
        }
        if (inner is CommaExpr { First: NumberExpr } retyped)
        {
            inner = retyped.Second;
        }
        if (inner is not UpdateExpr { Target: VariableExpr { Symbol: { InRegister: true } symbol }, Value: NumberExpr step } update
            || step.Value != e.Type.Size)
        {
            return false;
        }
        back = update is { Op: BinaryOp.Sub, ReturnsOld: false };
        if (!back && update is not { Op: BinaryOp.Add, ReturnsOld: true })
        {
            return false;
        }
        pointer = symbol.Home;
        return true;
    }

    private void LoadInto(Expr e, int into)
    {
        bool narrow = e.Type.Size == 1;
        if (TryStep(e, out int pointer, out bool back))
        {
            if (into == pointer)
            {
                int loaded = _function.NewRegister(narrow);
                Emit(new Ins { Op = back ? IrOp.LoadBack : IrOp.LoadStep, D = loaded, A = Operand.Reg(pointer), Size = e.Type.Size, Narrow = narrow });
                Assigned(pointer);
                Move(into, Operand.Reg(loaded));
                return;
            }
            Emit(new Ins { Op = back ? IrOp.LoadBack : IrOp.LoadStep, D = into, A = Operand.Reg(pointer), Size = e.Type.Size, Narrow = narrow });
            Assigned(pointer);
            return;
        }
        Load(PlaceOf(e), into);
    }

    private void Load(Place place, int into)
    {
        if (place.IsRegister)
        {
            Move(into, Operand.Reg(place.Register));
            return;
        }
        Emit(new Ins
        {
            Op = IrOp.Load,
            D = into,
            A = place.A,
            B = place.B,
            Size = place.Type.Size,
            Volatile = place.Type.Volatile,
            Narrow = place.Type.Size == 1,
        });
    }

    private void StoreTo(Place place, Operand value)
    {
        if (place.IsRegister)
        {
            Move(place.Register, value);
            Assigned(place.Register);
            return;
        }
        Emit(new Ins { Op = IrOp.Store, A = place.A, B = place.B, C = value, Size = place.Type.Size, Volatile = place.Type.Volatile });
        if (place.A.Kind == OperandKind.Slot && _variableAt.TryGetValue(place.A.Id, out int variable))
        {
            _marks.Add(new Mark(MarkKind.Stored, variable));
        }
    }

    private Operand Assign(AssignExpr assign, bool wanted)
    {
        Expr value = assign.Value;
        if (assign.Type.Kind == TypeKind.Struct)
        {
            Operand from = Value(value);
            Operand to = AddressOf(PlaceOf(assign.Target));
            CopyBlock(to, from, assign.Type.Size);
            return to;
        }
        if (assign.Target is VariableExpr { Symbol: { InRegister: true } symbol })
        {
            ValueInto(value, symbol.Home);
            Assigned(symbol.Home, value);
            return Operand.Reg(symbol.Home);
        }
        if (!wanted && value is NarrowExpr { Type.Kind: TypeKind.Char } narrow)
        {
            // STT stores the low tryte anyway.
            value = narrow.Operand;
        }
        Operand result = Value(value);
        if (assign.Target.HasEffect && result.IsReg)
        {
            result = Copy(result);
        }
        if (TryStep(assign.Target, out int pointer, out bool back))
        {
            Emit(new Ins { Op = back ? IrOp.StoreBack : IrOp.StoreStep, A = Operand.Reg(pointer), C = result, Size = assign.Type.Size });
            Assigned(pointer);
            return result;
        }
        StoreTo(PlaceOf(assign.Target), result);
        return result;
    }

    private Operand Update(UpdateExpr update, bool wanted)
    {
        Operand value = Value(update.Value);
        if (update.Target.HasEffect && value.IsReg)
        {
            value = Copy(value);
        }
        Place place = PlaceOf(update.Target);
        CType type = update.Type;
        Operand old;
        if (place.IsRegister)
        {
            old = Operand.Reg(place.Register);
            if (wanted && update.ReturnsOld)
            {
                old = Copy(old);
            }
        }
        else
        {
            int loaded = _function.NewRegister(type.Size == 1);
            Load(place, loaded);
            old = Operand.Reg(loaded);
        }
        if (update.Result is not null)
        {
            // The new value contains calls, so nothing may stand for a variable that changes before it is used.
            update.Given!.Register = Copy(value).Id;
            update.Old!.Register = old.Id;
            Operand changed = Value(update.Result);
            if (place.IsRegister)
            {
                Move(place.Register, changed);
                Assigned(place.Register);
            }
            else
            {
                StoreTo(place, changed);
            }
            return update.ReturnsOld ? old : changed;
        }
        bool narrows = type.Size == 1 && (place.IsRegister || wanted || type.Kind == TypeKind.Trit);
        int result = !narrows && place.IsRegister ? place.Register : _function.NewRegister();
        BinaryOperation(update.Op, old, value, update.ConstantCount, false, result);
        if (narrows)
        {
            int narrowed = place.IsRegister ? place.Register : _function.NewRegister(true);
            Compute(IrOp.Mask, Operand.Reg(result), Operand.Const(type.Kind == TypeKind.Trit ? 1 : CharMask), narrowed);
            result = narrowed;
        }
        if (!place.IsRegister)
        {
            StoreTo(place, Operand.Reg(result));
        }
        else
        {
            Assigned(place.Register);
        }
        return update.ReturnsOld ? old : Operand.Reg(result);
    }

    /// <summary>Copies trytes: a few loads and stores when it is short, otherwise a loop over words.</summary>
    private void CopyBlock(Operand to, Operand from, int size)
    {
        if (size <= InlineCopyLimit)
        {
            for (int offset = 0; offset < size;)
            {
                int step = size - offset >= 2 ? 2 : 1;
                int value = _function.NewRegister();
                Place source = PlaceAt(from, offset, CType.Int);
                Place target = PlaceAt(to, offset, CType.Int);
                Emit(new Ins { Op = IrOp.Load, D = value, A = source.A, B = source.B, Size = step });
                Emit(new Ins { Op = IrOp.Store, A = target.A, B = target.B, C = Operand.Reg(value), Size = step });
                offset += step;
            }
            return;
        }
        Operand read = Copy(from);
        Operand write = Copy(to);
        int item = _function.NewRegister();
        CountedLoop(size / 2, () =>
        {
            Emit(new Ins { Op = IrOp.LoadStep, D = item, A = read, Size = 2 });
            Emit(new Ins { Op = IrOp.StoreStep, A = write, C = Operand.Reg(item), Size = 2 });
        });
        if (size % 2 != 0)
        {
            int last = _function.NewRegister();
            Emit(new Ins { Op = IrOp.Load, D = last, A = read, B = Operand.Zero, Size = 1 });
            Emit(new Ins { Op = IrOp.Store, A = write, B = Operand.Zero, C = Operand.Reg(last), Size = 1 });
        }
    }

    private void ClearBlock(Operand to, int size)
    {
        if (size <= InlineCopyLimit)
        {
            for (int offset = 0; offset < size;)
            {
                int step = size - offset >= 2 ? 2 : 1;
                Place target = PlaceAt(to, offset, CType.Int);
                Emit(new Ins { Op = IrOp.Store, A = target.A, B = target.B, C = Operand.Zero, Size = step });
                offset += step;
            }
            return;
        }
        Operand write = Copy(to);
        Operand zero = Copy(Operand.Zero);
        CountedLoop(size / 2, () => Emit(new Ins { Op = IrOp.StoreStep, A = write, C = zero, Size = 2 }));
        if (size % 2 != 0)
        {
            Emit(new Ins { Op = IrOp.Store, A = write, B = Operand.Zero, C = zero, Size = 1 });
        }
    }

    private void CountedLoop(int count, Action body)
    {
        Operand counter = Copy(Operand.Const(count));
        Block loop = NewBlock();
        Block end = NewBlock();
        _depth++;
        Start(loop);
        body();
        Emit(new Ins { Op = IrOp.CountDown, D = counter.Id, A = counter, T1 = loop.Id, T2 = end.Id });
        _depth--;
        Start(end);
    }

    // ---- calls ----

    private void Call(CallExpr call, bool wanted, int into)
    {
        for (int i = call.Arguments.Count - 1; i >= 0; i--)
        {
            Emit(new Ins { Op = IrOp.Push, C = Value(call.Arguments[i]) });
        }
        Emit(new Ins
        {
            Op = IrOp.Call,
            A = Value(call.Function),
            Size = call.Arguments.Count,
            D = wanted && call.Type.Kind != TypeKind.Void ? into : -1,
            Narrow = call.Type.Size == 1,
        });
    }

    private void PortOut(BuiltinExpr output)
    {
        (Operand port, Operand value) = Pair(output.Arguments[0], output.Arguments[1]);
        Emit(new Ins { Op = IrOp.PortOut, A = port, C = value });
    }

    private void BuiltinInto(BuiltinExpr builtin, int into)
    {
        switch (builtin.Which)
        {
            case Builtin.In:
                Emit(new Ins { Op = IrOp.PortIn, D = into, A = Value(builtin.Arguments[0]) });
                break;
            case Builtin.Out:
                PortOut(builtin);
                break;
            case Builtin.SystemCall:
            {
                Operand[] arguments = new Operand[builtin.Arguments.Count];
                for (int i = 0; i < arguments.Length; i++)
                {
                    arguments[i] = Value(builtin.Arguments[i]);
                    if (arguments[i].IsReg && builtin.Arguments.Skip(i + 1).Any(later => later.HasEffect))
                    {
                        arguments[i] = Copy(arguments[i]);
                    }
                }
                Emit(new Ins { Op = IrOp.SystemCall, D = into, Arguments = arguments });
                break;
            }
            case Builtin.Swap:
            {
                (Operand address, Operand value) = Pair(builtin.Arguments[0], builtin.Arguments[1]);
                Emit(new Ins { Op = IrOp.Swap, D = into, A = address, B = Operand.Zero, C = value, Size = 2 });
                break;
            }
            case Builtin.Trit:
            {
                // The shift instruction only counts to 13, so the way to trit 17 is made in two steps: a third of it, then the rest.
                (Operand value, Operand index) = Pair(builtin.Arguments[0], builtin.Arguments[1]);
                Operand part = Compute(IrOp.Shr, index, Operand.Const(1));
                Operand rest = Compute(IrOp.Sub, index, part);
                Operand shifted = Compute(IrOp.Shr, value, part);
                shifted = Compute(IrOp.Shr, shifted, rest);
                Compute(IrOp.Mask, shifted, Operand.Const(1), into);
                break;
            }
            case Builtin.VaStart:
            {
                int slot = _function.Slots.Count;
                _function.Slots.Add(new Slot { Name = "...", Size = 2, Argument = _source.Parameters.Count, Escapes = true });
                Move(into, Operand.Slot(slot, 0));
                break;
            }
        }
    }
}

/// <summary>Ready-made contents of local arrays and structs that start with constants.</summary>
internal sealed class DataImages(string unitName)
{
    public List<(string Label, int Size, Initializer Contents)> Items { get; } = [];

    /// <summary>Per source file with an index check: the label of the few instructions that add the name of the file to the message.</summary>
    public Dictionary<string, string> CheckHelpers { get; } = [];

    public string CheckHelper(string file)
    {
        if (!CheckHelpers.TryGetValue(file, out string? label))
        {
            label = $"__bounds_{unitName}_{CheckHelpers.Count + 1}";
            CheckHelpers[file] = label;
        }
        return label;
    }

    public string Add(int size, Initializer contents)
    {
        string label = $"__init_{unitName}_{Items.Count + 1}";
        Items.Add((label, size, contents));
        return label;
    }
}
