using TernarySim.Core;

namespace TernarySim.Toolchain.Asm;

/// <summary>
/// Expressions, by the usual precedence. Nodes are written in postfix order, and parts made of numbers only
/// are worked out on the spot, so most expressions are a single node.
/// </summary>
internal sealed partial class Parser
{
    private int _expressionDepth;

    /// <summary>The expression just parsed is a number with a point, so its value is a <see cref="TernaryFloat"/>.</summary>
    private bool _isReal;

    private ExprRange ParseExpression()
    {
        int start = unit.Nodes.Count;
        _expressionDepth = 0;
        _isReal = false;
        ParseSum(start);
        return new ExprRange(start, unit.Nodes.Count - start);
    }

    /// <summary>The part of an address after the register, starting at its sign: [FP-6+2].</summary>
    private ExprRange ParseOffset()
    {
        int start = unit.Nodes.Count;
        _expressionDepth = 0;
        _isReal = false;
        if (!Accept('+'))
        {
            unit.Nodes.Add(new ExprNode(ExprOp.Constant, 0));
            ParseSumTail(start);
        }
        else
        {
            ParseSum(start);
        }
        return new ExprRange(start, unit.Nodes.Count - start);
    }

    /// <summary>The value of an expression made of numbers only.</summary>
    private bool TryKnown(ExprRange range, out int value)
    {
        ExprNode node = unit.Nodes[range.Start];
        value = node.Value;
        return range.Count == 1 && node.Op == ExprOp.Constant;
    }

    /// <summary>The value of an expression made of numbers and of constants that were defined before.</summary>
    private bool TryNow(ExprRange range, int depth, out int value)
    {
        value = 0;
        if (range.Count == 0 || depth > NestingLimit)
        {
            return false;
        }
        Stack<int> stack = new Stack<int>();
        for (int i = range.Start; i < range.Start + range.Count; i++)
        {
            ExprNode node = unit.Nodes[i];
            switch (node.Op)
            {
                case ExprOp.Constant:
                    stack.Push(node.Value);
                    break;
                case ExprOp.Symbol:
                    Symbol symbol = unit.Symbols[node.Value];
                    if (symbol.Kind != SymbolKind.Constant)
                    {
                        return false;
                    }
                    if (symbol.EarlyValue is null)
                    {
                        if (!TryNow(symbol.Expression, depth + 1, out int constant))
                        {
                            return false;
                        }
                        symbol.EarlyValue = constant;
                    }
                    stack.Push(symbol.EarlyValue.Value);
                    break;
                case ExprOp.Negate or ExprOp.Low or ExprOp.High:
                    stack.Push(Evaluator.Compute(node.Op, 0, stack.Pop()));
                    break;
                default:
                    int right = stack.Pop();
                    stack.Push(Evaluator.Compute(node.Op, stack.Pop(), right));
                    break;
            }
        }
        value = stack.Pop();
        return true;
    }

    /// <summary>Takes back the expression just parsed; large tables would otherwise leave a node per number.</summary>
    private void Forget(ExprRange range)
    {
        unit.Nodes.RemoveRange(range.Start, unit.Nodes.Count - range.Start);
    }

    private void ParseSum(int start)
    {
        ParseProduct();
        ParseSumTail(start);
    }

    private void ParseSumTail(int start)
    {
        while (_lexer.Is('+') || _lexer.Is('-'))
        {
            ExprOp op = _lexer.Mark == '+' ? ExprOp.Add : ExprOp.Subtract;
            _lexer.Advance();
            int right = unit.Nodes.Count;
            ParseProduct();
            Combine(op, start, right);
        }
    }

    private void ParseProduct()
    {
        int start = unit.Nodes.Count;
        ParseUnary();
        while (_lexer.Is('*') || _lexer.Is('/') || _lexer.Is('%'))
        {
            ExprOp op = _lexer.Mark switch
            {
                '*' => ExprOp.Multiply,
                '/' => ExprOp.Divide,
                _ => ExprOp.Remainder,
            };
            _lexer.Advance();
            int right = unit.Nodes.Count;
            ParseUnary();
            Combine(op, start, right);
        }
    }

    private void ParseUnary()
    {
        if (++_expressionDepth > NestingLimit)
        {
            throw new AsmException($"The expression is nested more than {NestingLimit} deep.");
        }
        if (Accept('-'))
        {
            int start = unit.Nodes.Count;
            ParseUnary();
            Apply(ExprOp.Negate, start);
        }
        else
        {
            ParsePrimary();
        }
        _expressionDepth--;
    }

    private void ParsePrimary()
    {
        switch (_lexer.Kind)
        {
            case TokenKind.Number:
                _isReal |= _lexer.IsReal;
                unit.Nodes.Add(new ExprNode(ExprOp.Constant, _lexer.Number));
                _lexer.Advance();
                return;
            case TokenKind.Identifier:
                ParseName();
                return;
            case TokenKind.Mark when _lexer.Mark == '(':
                _lexer.Advance();
                ParseParenthesised();
                return;
            case TokenKind.Mark when _lexer.Mark == '$':
                _lexer.Advance();
                unit.Nodes.Add(new ExprNode(ExprOp.Symbol, MarkThisLine()));
                return;
            case TokenKind.Mark when _lexer.Mark == '@':
                _lexer.Advance();
                if (_lexer.Kind != TokenKind.Identifier)
                {
                    throw new AsmException($"@ stands before the name of a symbol, but found {_lexer.Describe()}.");
                }
                AddSymbolNode();
                return;
            case TokenKind.String:
                throw new AsmException("Text cannot be used here. Put it in .data with .asciz and use its label, or write one character as 'A'.");
            default:
                throw new AsmException($"A number, a name or an expression was expected, but found {_lexer.Describe()}.");
        }
    }

    private void ParseName()
    {
        ReadOnlySpan<char> name = _lexer.Text;
        if (name.Length == 2 && _lexer.IsFollowedBy('('))
        {
            ExprOp? half = name.Equals("lo", StringComparison.OrdinalIgnoreCase) ? ExprOp.Low
                : name.Equals("hi", StringComparison.OrdinalIgnoreCase) ? ExprOp.High
                : null;
            if (half is ExprOp op)
            {
                _lexer.Advance();
                _lexer.Advance();
                int start = unit.Nodes.Count;
                ParseParenthesised();
                Apply(op, start);
                // Half of a float is a tryte like any other.
                _isReal = false;
                return;
            }
        }
        if (name.Equals("bits", StringComparison.OrdinalIgnoreCase) && _lexer.IsFollowedBy('('))
        {
            _lexer.Advance();
            _lexer.Advance();
            ParseBits();
            return;
        }
        if (Mnemonics.TryRegister(name, out _))
        {
            throw new AsmException($"{name.ToString().ToUpperInvariant()} is a register and cannot be part of a constant. For a symbol with this name write @{name}.");
        }
        AddSymbolNode();
    }

    /// <summary>bits(n): the binary digits of n, one in each trit. It has to be known at once, because the layout cannot do it later.</summary>
    private void ParseBits()
    {
        int start = unit.Nodes.Count;
        ParseParenthesised();
        ExprRange inside = new ExprRange(start, unit.Nodes.Count - start);
        if (_isReal)
        {
            throw new AsmException("bits() takes a whole number.");
        }
        if (!TryNow(inside, 0, out int value))
        {
            throw new AsmException("The value must be known here: write a number in bits(), not a name.");
        }
        if (value is < CodedBinary.Min or > CodedBinary.Max)
        {
            throw new AsmException($"A word holds 18 bits, {CodedBinary.Min} to {CodedBinary.Max}, not {value}.");
        }
        Forget(inside);
        unit.Nodes.Add(new ExprNode(ExprOp.Constant, CodedBinary.FromInt(value)));
    }

    private void ParseParenthesised()
    {
        ParseSum(unit.Nodes.Count);
        if (!Accept(')'))
        {
            throw new AsmException($"A closing ) was expected, but found {_lexer.Describe()}.");
        }
    }

    private void AddSymbolNode()
    {
        int number = SymbolNumber(_lexer.Text);
        _isReal |= unit.Symbols[number].IsReal;
        unit.Nodes.Add(new ExprNode(ExprOp.Symbol, number));
        _lexer.Advance();
    }

    /// <summary>A nameless label for $.</summary>
    private int MarkThisLine()
    {
        Symbol mark = new("$") { IsLocal = true };
        PlaceLabel(mark);
        mark.Item = _statementItem;
        unit.Symbols.Add(mark);
        return unit.Symbols.Count - 1;
    }

    private void Apply(ExprOp op, int start)
    {
        if (_isReal && op == ExprOp.Negate && TryNow(new ExprRange(start, unit.Nodes.Count - start), 0, out int real))
        {
            // The mantissa alone changes its sign, which is nothing the layout could do later.
            unit.Nodes.RemoveRange(start, unit.Nodes.Count - start);
            unit.Nodes.Add(new ExprNode(ExprOp.Constant, TernaryFloat.Negate(real)));
            return;
        }
        ExprNode operand = unit.Nodes[start];
        if (unit.Nodes.Count == start + 1 && operand.Op == ExprOp.Constant)
        {
            unit.Nodes[start] = new ExprNode(ExprOp.Constant, Evaluator.Compute(op, 0, operand.Value));
            return;
        }
        unit.Nodes.Add(new ExprNode(op, 0));
    }

    /// <summary>Joins two operands. The left one starts at <paramref name="left"/>, the right one at <paramref name="right"/>.</summary>
    private void Combine(ExprOp op, int left, int right)
    {
        if (_isReal)
        {
            throw new AsmException("The assembler calculates with whole numbers only. Write the result, such as 2.5.");
        }
        List<ExprNode> nodes = unit.Nodes;
        if (right == left + 1 && nodes.Count == right + 1 && nodes[left].Op == ExprOp.Constant && nodes[right].Op == ExprOp.Constant)
        {
            int value = Evaluator.Compute(op, nodes[left].Value, nodes[right].Value);
            nodes.RemoveAt(right);
            nodes[left] = new ExprNode(ExprOp.Constant, value);
            return;
        }
        nodes.Add(new ExprNode(op, 0));
    }
}
