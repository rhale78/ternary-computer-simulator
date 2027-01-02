using TernarySim.Core;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Toolchain.Asm;

/// <param name="Number">The number itself. An address counts from the base of the build.</param>
/// <param name="Bases">How many times the load address is contained in it: 1 for an address, 0 for a constant.</param>
/// <param name="Moves">It depends on the layout, so it is not known until all sizes are.</param>
/// <param name="Space">Whose addresses it counts in, see <see cref="Spaces"/>. 0 for a constant.</param>
internal readonly record struct Value(int Number, int Bases, bool Moves, int Space = Spaces.Image);

/// <summary>An address counts from the beginning of one of these. Only the loader knows how far apart they are.</summary>
internal static class Spaces
{
    /// <summary>The program, or the shared part of the library that is being built.</summary>
    public const int Image = 0;

    /// <summary>The variables of the library that is being built.</summary>
    public const int Own = 1;

    private const int FirstLibrary = 2;

    public static int Of(int library, LibraryPart part)
    {
        return FirstLibrary + (2 * library) + (part == LibraryPart.Own ? 1 : 0);
    }

    public static bool IsLibrary(int space)
    {
        return space >= FirstLibrary;
    }

    public static (int Library, LibraryPart Part) Parts(int space)
    {
        return ((space - FirstLibrary) / 2, (space - FirstLibrary) % 2 == 0 ? LibraryPart.Shared : LibraryPart.Own);
    }
}

/// <summary>Works out expressions. Before the layout is done, labels count as 0 and are marked as moving.</summary>
internal sealed class Evaluator(AssemblyUnit unit, bool isAbsolute, CancellationToken stop = default)
{
    private const int ChainLimit = 200;

    private Value[] _stack = new Value[256];
    private int _top;
    private int _chain;
    private int _steps;

    public bool IsLibrary { get; init; }

    /// <summary>Where the variables of a library begin, with the sizes known so far.</summary>
    public int OwnStart { get; set; }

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
        Patience.Check(stop);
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
        if (left.Bases != 0 && right.Bases != 0 && left.Space != right.Space)
        {
            throw new AsmException("The two addresses are in different parts: only the loader knows how far a library is from the program, and its variables from its code.");
        }
        if (!LaidOut && right.Moves && op is ExprOp.Divide or ExprOp.Remainder)
        {
            // The divisor is only 0 because nothing has an address yet.
            return new Value(0, 0, true);
        }
        int space = bases == 0 ? Spaces.Image : Math.Max(left.Space, right.Space);
        return new Value(Compute(op, left.Number, right.Number), bases, moves, space);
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
            case SymbolKind.Label when IsLibrary && symbol.Section != SectionKind.Text:
                return new Value(unit.Items(symbol.Section)[symbol.Item].Address - OwnStart, 1, true, Spaces.Own);
            case SymbolKind.Label:
                return new Value(unit.Items(symbol.Section)[symbol.Item].Address, isAbsolute ? 0 : 1, true);
            case SymbolKind.Imported:
                return new Value(symbol.KnownValue!.Value, 1, false, symbol.Space);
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
            // An address in a library does not move, but it is no number either.
            if (!value.Moves && value.Bases == 0)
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
