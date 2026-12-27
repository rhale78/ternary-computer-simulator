using TernarySim.Core;

namespace TernarySim.Toolchain.Asm;

/// <param name="Number">The number itself. An address counts from the base of the build.</param>
/// <param name="Bases">How many times the load address is contained in it: 1 for an address, 0 for a constant.</param>
/// <param name="Moves">It depends on the layout, so it is not known until all sizes are.</param>
internal readonly record struct Value(int Number, int Bases, bool Moves);

/// <summary>Works out expressions. Before the layout is done, labels count as 0 and are marked as moving.</summary>
internal sealed class Evaluator(AssemblyUnit unit, bool isAbsolute, CancellationToken stop = default)
{
    private const int ChainLimit = 200;

    private Value[] _stack = new Value[256];
    private int _top;
    private int _chain;
    private int _steps;

    /// <summary>Set once addresses are final.</summary>
    public bool LaidOut { get; set; }

    public Value Evaluate(ExprRange range)
    {
        ReadOnlySpan<ExprNode> nodes = unit.NodesOf(range);
        if (nodes.Length == 1)
        {
            return Load(nodes[0]);
        }
        if (_chain == 0)
        {
            _steps = 0;
        }
        _steps += nodes.Length;
        if (_steps > Limits.ExpressionSteps)
        {
            throw new AsmException($"The expression takes more than {Limits.ExpressionSteps:N0} steps, because its constants use each other too often.");
        }
        stop.ThrowIfCancellationRequested();
        int bottom = _top;
        try
        {
            foreach (ExprNode node in nodes)
            {
                switch (node.Op)
                {
                    case ExprOp.Constant:
                    case ExprOp.Symbol:
                        Push(Load(node));
                        break;
                    case ExprOp.Negate:
                    case ExprOp.Low:
                    case ExprOp.High:
                        Push(Combine(node.Op, default, _stack[--_top]));
                        break;
                    default:
                    {
                        Value right = _stack[--_top];
                        Value left = _stack[--_top];
                        Push(Combine(node.Op, left, right));
                        break;
                    }
                }
            }
            return _stack[_top - 1];
        }
        finally
        {
            _top = bottom;
        }
    }

    /// <summary>One operation on plain numbers. Unary operations use only <paramref name="right"/>.</summary>
    public static int Compute(ExprOp op, int left, int right)
    {
        if (right == 0 && op is ExprOp.Divide or ExprOp.Remainder)
        {
            throw new AsmException("The expression divides by zero.");
        }
        long result = op switch
        {
            ExprOp.Add => (long)left + right,
            ExprOp.Subtract => (long)left - right,
            ExprOp.Multiply => (long)left * right,
            ExprOp.Divide => left / right,
            ExprOp.Remainder => left % right,
            ExprOp.Negate => -right,
            ExprOp.Low => T3.Lo(right),
            ExprOp.High => T3.Hi(right),
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Not an operation."),
        };
        if (Math.Abs(result) > T3.WordMax)
        {
            throw new AsmException($"The expression gives {result}, which does not fit in a word (up to {T3.WordMax}).");
        }
        return (int)result;
    }

    private Value Combine(ExprOp op, Value left, Value right)
    {
        bool moves = left.Moves || right.Moves;
        int bases = op switch
        {
            ExprOp.Add => left.Bases + right.Bases,
            ExprOp.Subtract => left.Bases - right.Bases,
            ExprOp.Negate => -right.Bases,
            _ => 0,
        };
        if ((left.Bases != 0 || right.Bases != 0) && op is not (ExprOp.Add or ExprOp.Subtract or ExprOp.Negate))
        {
            throw new AsmException("Only a constant can be added to or subtracted from an address, because the loader decides where the program goes.");
        }
        if (!LaidOut && right.Moves && op is ExprOp.Divide or ExprOp.Remainder)
        {
            // The divisor is only 0 because nothing has an address yet.
            return new Value(0, 0, true);
        }
        return new Value(Compute(op, left.Number, right.Number), bases, moves);
    }

    private void Push(Value value)
    {
        if (_top == _stack.Length)
        {
            Array.Resize(ref _stack, _top * 2);
        }
        _stack[_top++] = value;
    }

    private Value Load(ExprNode node)
    {
        if (node.Op == ExprOp.Constant)
        {
            return new Value(node.Value, 0, false);
        }
        Symbol symbol = unit.Symbols[node.Value];
        switch (symbol.Kind)
        {
            case SymbolKind.Label:
                return new Value(unit.Items(symbol.Section)[symbol.Item].Address, isAbsolute ? 0 : 1, true);
            case SymbolKind.Constant:
                return LoadConstant(symbol);
            default:
                throw new AsmException($"'{symbol.Name}' is not defined.");
        }
    }

    private Value LoadConstant(Symbol symbol)
    {
        if (symbol.KnownValue is int known)
        {
            return new Value(known, 0, false);
        }
        if (symbol.Busy)
        {
            throw new AsmException($"The constant '{symbol.Name}' is defined by itself.");
        }
        if (_chain >= ChainLimit)
        {
            throw new AsmException($"The constant '{symbol.Name}' goes through more than {ChainLimit} other constants.");
        }
        symbol.Busy = true;
        _chain++;
        try
        {
            Value value = Evaluate(symbol.Expression);
            if (!value.Moves)
            {
                symbol.KnownValue = value.Number;
            }
            return value;
        }
        finally
        {
            symbol.Busy = false;
            _chain--;
        }
    }
}
