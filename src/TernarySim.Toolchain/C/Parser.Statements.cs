namespace TernarySim.Toolchain.C;

internal sealed partial class Parser
{
    // ---- statements ----

    private BlockStmt ParseBlock(bool newScope = true)
    {
        Token at = _token;
        Expect("{", "at the start of a block");
        Scope outer = _scope;
        if (newScope)
        {
            _scope = new Scope(outer);
        }
        Scope own = _scope;
        int nesting = _nesting;
        List<Stmt> body = [];
        while (!At("}"))
        {
            if (_token.Kind == TokenKind.End)
            {
                _bag.Error(at, "this { has no closing }");
                throw new SyntaxError();
            }
            try
            {
                ParseStatementInto(body);
            }
            catch (SyntaxError)
            {
                _scope = own;
                _nesting = nesting;
                _pendingValue = null;
                SkipStatement();
            }
        }
        EndNames(_token.Line);
        Advance();
        _scope = outer;
        return new BlockStmt { File = at.File, Line = at.Line, Body = body };
    }

    private Stmt ParseStatement()
    {
        List<Stmt> body = [];
        Token at = _token;
        ParseStatementInto(body);
        return body.Count == 1 ? body[0] : new BlockStmt { File = at.File, Line = at.Line, Body = body };
    }

    /// <summary>A label is a statement of its own here, so one source statement can add several.</summary>
    private void ParseStatementInto(List<Stmt> body)
    {
        Enter();
        bool isEmpty = false;
        while (!isEmpty && ParseLabel(body))
        {
            isEmpty = At("}");
        }
        if (!isEmpty)
        {
            ParsePlainStatement(body);
            _build.ReportWrongIndexes();
        }
        Leave();
    }

    private bool ParseLabel(List<Stmt> body)
    {
        if (_token.Kind != TokenKind.Identifier)
        {
            return false;
        }
        if (_token.Text is "case" or "default")
        {
            ParseCase(body);
            return true;
        }
        if (!Peek().Is(":") || Keywords.Contains(_token.Text))
        {
            return false;
        }
        Token at = _token;
        Advance();
        Advance();
        if (!_gotoLabels.Add(at.Text))
        {
            _bag.Error(at, $"label '{at.Text}' appears twice in this function");
        }
        body.Add(new LabelStmt { File = at.File, Line = at.Line, Name = at.Text });
        return true;
    }

    private void ParsePlainStatement(List<Stmt> body)
    {
        Token at = _token;
        if (_token.Kind == TokenKind.Punctuator)
        {
            if (At("{"))
            {
                body.Add(ParseBlock());
                return;
            }
            if (Accept(";"))
            {
                return;
            }
        }
        if (_token.Kind == TokenKind.Identifier)
        {
            switch (_token.Text)
            {
                case "if":
                    body.Add(ParseIf());
                    return;
                case "while":
                    body.Add(ParseWhile());
                    return;
                case "do":
                    body.Add(ParseDo());
                    return;
                case "for":
                    body.Add(ParseFor());
                    return;
                case "switch":
                    body.Add(ParseSwitch());
                    return;
                case "branch":
                    body.Add(ParseBranch());
                    return;
                case "break":
                    Advance();
                    if (_breakable == 0)
                    {
                        _bag.Error(at, "break outside a loop or switch");
                    }
                    Expect(";", "after break");
                    body.Add(new BreakStmt { File = at.File, Line = at.Line });
                    return;
                case "continue":
                    Advance();
                    if (_loops == 0)
                    {
                        _bag.Error(at, "continue outside a loop");
                    }
                    Expect(";", "after continue");
                    body.Add(new ContinueStmt { File = at.File, Line = at.Line });
                    return;
                case "return":
                    body.Add(ParseReturn());
                    return;
                case "goto":
                {
                    Advance();
                    Token labelAt = _token;
                    string label = ExpectName("a label");
                    _gotos.TryAdd(label, labelAt);
                    Expect(";", "after goto");
                    body.Add(new GotoStmt { File = at.File, Line = at.Line, Label = label });
                    return;
                }
                case "asm":
                    _hasAssembly = true;
                    body.Add(new AsmStmt { File = at.File, Line = at.Line, Text = ParseAsmText() });
                    return;
            }
            if (AtType())
            {
                ParseLocalDeclaration(body);
                return;
            }
        }
        Expr e = ParseExpression();
        Expect(";", "after the statement");
        if (!e.HasEffect && e is not CommaExpr && _bag.ErrorCount == 0 && e.Type.Kind != TypeKind.Void)
        {
            _bag.Warn(at, "this statement does nothing with its value");
        }
        body.Add(new ExprStmt { File = at.File, Line = at.Line, Expression = e });
    }

    private Expr ParseParenthesizedCondition(string keyword)
    {
        Expect("(", $"after {keyword}");
        Token at = _token;
        Expr e = ParseExpression();
        if (e is AssignExpr && !ReferenceEquals(_parenthesized, e))
        {
            _bag.Warn(at, "this condition assigns with =; use == to compare, or put a second pair of parentheses around it if the assignment is meant");
        }
        Expect(")", $"after the {keyword} condition");
        return _build.Condition(at, e);
    }

    /// <summary>An else-if chain is read link by link, so its length does not count as nesting.</summary>
    private IfStmt ParseIf()
    {
        List<(Token At, Expr Condition, Stmt Then)> links = [];
        Stmt? otherwise = null;
        do
        {
            Token at = _token;
            Advance();
            Expr condition = ParseParenthesizedCondition("if");
            links.Add((at, condition, ParseStatement()));
            if (!Accept("else"))
            {
                break;
            }
            if (!At("if"))
            {
                otherwise = ParseStatement();
            }
        }
        while (otherwise is null);
        IfStmt? result = null;
        for (int i = links.Count - 1; i >= 0; i--)
        {
            (Token at, Expr condition, Stmt then) = links[i];
            result = new IfStmt { File = at.File, Line = at.Line, Condition = condition, Then = then, Else = result ?? otherwise };
        }
        return result!;
    }

    private Stmt ParseLoopBody()
    {
        _loops++;
        _breakable++;
        Stmt body = ParseStatement();
        _loops--;
        _breakable--;
        return body;
    }

    private int PreviousLine => _tokens[Math.Max(0, _next - 2)].Line;

    private LoopStmt ParseWhile()
    {
        Token at = _token;
        Advance();
        Expr condition = ParseParenthesizedCondition("while");
        Stmt body = ParseLoopBody();
        return new LoopStmt { File = at.File, Line = at.Line, Condition = condition, Body = body, TestsLast = false, EndLine = PreviousLine };
    }

    private LoopStmt ParseDo()
    {
        Token at = _token;
        Advance();
        Stmt body = ParseLoopBody();
        int line = _token.Line;
        if (!At("while"))
        {
            throw Fail($"'while' expected at the end of the do loop, found {Describe(_token)}");
        }
        Advance();
        Expr condition = ParseParenthesizedCondition("while");
        Expect(";", "after do ... while (...)");
        return new LoopStmt { File = at.File, Line = at.Line, Condition = condition, Body = body, TestsLast = true, EndLine = line };
    }

    private LoopStmt ParseFor()
    {
        Token at = _token;
        Advance();
        Expect("(", "after for");
        Scope outer = _scope;
        _scope = new Scope(outer);
        Stmt? start = null;
        if (!Accept(";"))
        {
            Token startAt = _token;
            if (AtType())
            {
                List<Stmt> declarations = [];
                ParseLocalDeclaration(declarations);
                start = new BlockStmt { File = startAt.File, Line = startAt.Line, Body = declarations };
            }
            else
            {
                Expr e = ParseExpression();
                Expect(";", "after the first part of for");
                start = new ExprStmt { File = startAt.File, Line = startAt.Line, Expression = e };
            }
        }
        Expr? condition = null;
        if (!At(";"))
        {
            Token conditionAt = _token;
            condition = _build.Condition(conditionAt, ParseExpression());
        }
        Expect(";", "after the for condition");
        Expr? step = null;
        if (!At(")"))
        {
            step = ParseExpression();
        }
        Expect(")", "after the for parts");
        Stmt body = ParseLoopBody();
        EndNames(_tokens[_next - 2].Line);
        _scope = outer;
        return new LoopStmt
        {
            File = at.File,
            Line = at.Line,
            Start = start,
            Condition = condition,
            Step = step,
            Body = body,
            TestsLast = false,
            EndLine = at.Line,
        };
    }

    private SwitchStmt ParseSwitch()
    {
        Token at = _token;
        Advance();
        Expr value = ParseParenthesizedCondition("switch");
        if (value.Type.IsFloat)
        {
            _bag.Error(at, "switch needs a whole number, not 'float'");
            value = ExpressionBuilder.Number(at, 0);
        }
        List<CaseStmt> cases = [];
        _switches.Push((cases, []));
        _breakable++;
        Stmt body = ParseStatement();
        _breakable--;
        _switches.Pop();
        return new SwitchStmt { File = at.File, Line = at.Line, Value = value, Body = body, Cases = cases };
    }

    private void ParseCase(List<Stmt> body)
    {
        Token at = _token;
        bool isDefault = At("default");
        Advance();
        int? value = isDefault ? null : ParseConstant("a case value");
        Expect(":", isDefault ? "after default" : "after the case value");
        CaseStmt item = new() { File = at.File, Line = at.Line, Value = value };
        if (_switches.Count == 0)
        {
            _bag.Error(at, "case outside a switch");
        }
        else
        {
            (List<CaseStmt> cases, HashSet<int?> values) = _switches.Peek();
            if (!values.Add(value))
            {
                _bag.Error(at, value is null ? "this switch already has a default" : $"case {value} appears twice in this switch");
            }
            cases.Add(item);
        }
        body.Add(item);
    }

    private BranchStmt ParseBranch()
    {
        Token at = _token;
        Advance();
        Expr selector = ExpressionBuilder.SignWord(ParseParenthesizedCondition("branch"));
        Expect("{", "after branch (...)");
        Stmt?[] parts = new Stmt?[3];
        Scope outer = _scope;
        while (!At("}"))
        {
            Token partAt = _token;
            int which = _token.Text switch
            {
                "neg" => 0,
                "zero" => 1,
                "pos" => 2,
                _ => -1,
            };
            if (which < 0 || !Peek().Is(":"))
            {
                throw Fail($"a branch has the parts neg:, zero: and pos:, found {Describe(_token)}");
            }
            Advance();
            Advance();
            _scope = new Scope(outer);
            List<Stmt> body = [];
            while (!At("}") && _token.Kind != TokenKind.End && !(_token.Text is "neg" or "zero" or "pos" && Peek().Is(":")))
            {
                ParseStatementInto(body);
            }
            EndNames(_token.Line);
            _scope = outer;
            if (parts[which] is not null)
            {
                _bag.Error(partAt, $"the part {partAt.Text}: appears twice");
            }
            parts[which] = new BlockStmt { File = partAt.File, Line = partAt.Line, Body = body };
        }
        Advance();
        return new BranchStmt { File = at.File, Line = at.Line, Selector = selector, Negative = parts[0], Zero = parts[1], Positive = parts[2] };
    }

    private ReturnStmt ParseReturn()
    {
        Token at = _token;
        Advance();
        CType result = _function!.Type.Element!;
        Expr? value = null;
        if (!At(";"))
        {
            value = ParseExpression();
            if (result.Kind == TypeKind.Void)
            {
                if (value.Type.Kind != TypeKind.Void)
                {
                    _bag.Error(at, $"'{_function.Name}' is void and cannot return a value");
                }
            }
            else
            {
                value = _build.ConvertFor(at, result, value, "return");
            }
        }
        else if (result.Kind != TypeKind.Void)
        {
            _bag.Warn(at, $"return without a value in '{_function.Name}', which promises '{result}'");
        }
        Expect(";", "after return");
        return new ReturnStmt { File = at.File, Line = at.Line, Value = value };
    }

    private string ParseAsmText()
    {
        Advance();
        Expect("(", "after asm");
        if (_token.Kind != TokenKind.String)
        {
            throw Fail("asm needs its lines as text: asm(\"NOP\")");
        }
        System.Text.StringBuilder text = new();
        while (_token.Kind == TokenKind.String)
        {
            // Pieces of text on separate source lines become separate assembly lines.
            if (text.Length > 0 && text[^1] != '\n')
            {
                text.Append('\n');
            }
            foreach (int c in _token.Characters!)
            {
                text.Append(char.ConvertFromUtf32(Math.Max(0, c)));
            }
            Advance();
        }
        foreach (System.Text.RegularExpressions.ValueMatch word in AssemblyWord().EnumerateMatches(text.ToString()))
        {
            _unit.MentionedInAssembly.Add(text.ToString(word.Index, word.Length));
        }
        Expect(")", "after the assembly text");
        Expect(";", "after asm(...)");
        return text.ToString();
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"[A-Za-z_][A-Za-z0-9_]*")]
    private static partial System.Text.RegularExpressions.Regex AssemblyWord();

    private void ParseLocalDeclaration(List<Stmt> body)
    {
        Specifiers specifiers = ParseSpecifiers();
        if (Accept(";"))
        {
            return;
        }
        do
        {
            _isConst = specifiers.IsConst;
            (Token? at, CType type, _) = ParseDeclarator(specifiers.Type);
            if (at is null)
            {
                throw Fail($"a name was expected, found {Describe(_token)}");
            }
            string name = at.Text;
            if (specifiers.IsTypedef)
            {
                DeclareTypedef(at, name, type);
                continue;
            }
            if (type.Kind == TypeKind.Function)
            {
                _scope.Names[name] = DeclareFunction(at, name, type, specifiers);
                continue;
            }
            if (specifiers.IsExtern)
            {
                Scope here = _scope;
                _scope = _global;
                DeclareGlobal(at, name, type, specifiers);
                _scope = here;
                if (_global.Names.TryGetValue(name, out Symbol? outside))
                {
                    _scope.Names[name] = outside;
                }
                continue;
            }
            if (type.Kind == TypeKind.Void)
            {
                _bag.Error(at, "a variable cannot be void");
                type = CType.Int;
            }
            if (specifiers.IsStatic)
            {
                DeclareStaticLocal(at, name, type);
                continue;
            }
            Symbol symbol = new() { Name = name, Kind = SymbolKind.Local, Type = type, File = at.File, Line = at.Line };
            Declare(symbol, at);
            Initializer? initializer = null;
            if (Accept("="))
            {
                initializer = ParseInitializer(symbol, type, false);
            }
            if (!symbol.Type.IsComplete)
            {
                _bag.Error(at, $"the size of '{name}' is not known");
                symbol.Type = CType.Int;
            }
            _locals.Add(symbol);
            body.Add(new DeclareStmt { File = at.File, Line = at.Line, Symbol = symbol, Initializer = initializer });
        }
        while (Accept(","));
        Expect(";", "after the declaration");
    }

    /// <summary>A static local is a global that only its function can name.</summary>
    private void DeclareStaticLocal(Token at, string name, CType type)
    {
        Symbol symbol = new()
        {
            Name = name,
            Kind = SymbolKind.Global,
            Type = type,
            File = at.File,
            Line = at.Line,
            IsStatic = true,
            IsDefined = true,
            IsConstant = _isConst,
            Label = PrivateLabel(_function!.Name + "__" + name),
        };
        Declare(symbol, at);
        _unit.Symbols.Add(symbol);
        Initializer? initializer = null;
        if (Accept("="))
        {
            initializer = ParseInitializer(symbol, type, true);
        }
        _statics.Add(symbol);
        _unit.Variables.Add(new GlobalVariable(symbol, initializer));
    }

    /// <summary>The names of the present scope end with this line.</summary>
    private void EndNames(int line)
    {
        foreach (Symbol symbol in _scope.Names.Values)
        {
            if (symbol.LastLine == 0)
            {
                symbol.LastLine = line;
            }
        }
    }

    // ---- expressions ----

    private Expr ParseExpression()
    {
        Expr e = ParseAssignment();
        while (At(","))
        {
            Token at = _token;
            Advance();
            e = _build.Comma(at, e, ParseAssignment());
        }
        return e;
    }

    private Expr ParseAssignment()
    {
        Expr left = ParseConditional();
        if (_token.Kind != TokenKind.Punctuator)
        {
            return left;
        }
        Token at = _token;
        switch (_token.Text)
        {
            case "=":
                Advance();
                return _build.Assign(at, left, ParseAssignedValue());
            case "+=":
            case "-=":
            case "*=":
            case "/=":
            case "%=":
            case "&=":
            case "|=":
            case "^=":
            case "@=":
            case "<<=":
            case ">>=":
                Advance();
                return _build.Update(at, at.Text[..^1], left, ParseAssignedValue(), false);
        }
        return left;
    }

    private Expr ParseAssignedValue()
    {
        Enter();
        Expr value = ParseAssignment();
        Leave();
        return value;
    }

    private Expr ParseConditional()
    {
        Expr condition = ParseBinary(1);
        Token at = _token;
        if (Accept("?"))
        {
            Enter();
            Expr yes = ParseExpression();
            Expect(":", "between the two choices of ?");
            Expr no = ParseConditional();
            Leave();
            return _build.Conditional(at, condition, yes, no);
        }
        if (Accept("??"))
        {
            Enter();
            Expr negative = ParseConditional();
            Expect(":", "between the three choices of ??");
            Expr zero = ParseConditional();
            Expect(":", "between the three choices of ??");
            Expr positive = ParseConditional();
            Leave();
            return _build.Select(at, condition, negative, zero, positive);
        }
        return condition;
    }

    private static int Precedence(Token token)
    {
        if (token.Kind != TokenKind.Punctuator)
        {
            return 0;
        }
        return token.Text switch
        {
            "||" => 1,
            "&&" => 2,
            "|" => 3,
            "^" => 4,
            "&" or "@" => 5,
            "==" or "!=" => 6,
            "<" or ">" or "<=" or ">=" => 7,
            "<=>" => 8,
            "<<" or ">>" => 9,
            "+" or "-" => 10,
            "*" or "/" or "%" => 11,
            _ => 0,
        };
    }

    private Expr ParseBinary(int minimum)
    {
        Expr left = ParseUnary();
        while (true)
        {
            Token at = _token;
            int precedence = Precedence(at);
            if (precedence == 0 || precedence < minimum)
            {
                return left;
            }
            Advance();
            Expr right = ParseBinary(precedence + 1);
            left = precedence <= 2
                ? _build.Logical(at, at.Text == "&&", left, right)
                : _build.Binary(at, at.Text, left, right);
        }
    }

    private Expr ParseUnary()
    {
        Enter();
        Expr e = ParseUnaryInside();
        Leave();
        return e;
    }

    private Expr ParseUnaryInside()
    {
        Token at = _token;
        if (_token.Kind == TokenKind.Punctuator)
        {
            switch (_token.Text)
            {
                case "++":
                case "--":
                {
                    Advance();
                    Expr target = ParseUnary();
                    return _build.Update(at, at.Text[..1], target, ExpressionBuilder.Number(at, 1), false);
                }
                case "&":
                case "*":
                case "+":
                case "-":
                case "~":
                case "!":
                    Advance();
                    return _build.Unary(at, at.Text, ParseUnary());
                case "(" when IsTypeStart(Peek()):
                {
                    Advance();
                    CType type = ParseTypeName();
                    Expect(")", "after the type of a cast");
                    if (At("{"))
                    {
                        throw Fail("compound literals are not part of Tern C; declare a variable instead");
                    }
                    return _build.Cast(at, type, ParseUnary());
                }
            }
        }
        else if (At("sizeof"))
        {
            Advance();
            CType type;
            if (At("(") && IsTypeStart(Peek()))
            {
                Advance();
                type = ParseTypeName();
                Expect(")", "after sizeof(type");
            }
            else
            {
                int wrong = _build.WrongIndexes;
                type = ParseUnary().Type;
                _build.WrongIndexes = wrong;
            }
            if (!type.IsComplete)
            {
                _bag.Error(at, $"the size of '{type}' is not known");
            }
            return ExpressionBuilder.Number(at, type.Size);
        }
        return ParsePostfix(ParsePrimary());
    }

    private bool IsTypeStart(Token token)
    {
        return token.Kind == TokenKind.Identifier && IsTypeToken(token);
    }

    private Expr ParsePostfix(Expr e)
    {
        while (_token.Kind == TokenKind.Punctuator)
        {
            Token at = _token;
            switch (_token.Text)
            {
                case "[":
                {
                    bool check = ChecksIndex;
                    Advance();
                    Expr index = ParseExpression();
                    Expect("]", "after the index");
                    e = _build.Index(at, e, index, check);
                    continue;
                }
                case "(":
                    Advance();
                    e = _build.Call(at, e, ParseArguments());
                    continue;
                case ".":
                case "->":
                    Advance();
                    e = _build.Member(at, e, ExpectName("a member name"), at.Text == "->");
                    continue;
                case "++":
                case "--":
                    Advance();
                    e = _build.Update(at, at.Text[..1], e, ExpressionBuilder.Number(at, 1), true);
                    continue;
            }
            break;
        }
        return e;
    }

    private List<Expr> ParseArguments()
    {
        List<Expr> arguments = [];
        if (!At(")"))
        {
            do
            {
                arguments.Add(ParseAssignment());
            }
            while (Accept(","));
        }
        Expect(")", "after the arguments");
        return arguments;
    }

    private int[] ParseStringText()
    {
        List<int> characters = [];
        while (_token.Kind == TokenKind.String)
        {
            characters.AddRange(_token.Characters!);
            Advance();
        }
        return [.. characters];
    }

    private Expr ParsePrimary()
    {
        Token at = _token;
        switch (_token.Kind)
        {
            case TokenKind.Number:
            case TokenKind.Character:
                Advance();
                return ExpressionBuilder.Number(at, at.Value, at.IsFloat ? CType.Float : null);
            case TokenKind.String:
                return ExpressionBuilder.String(at, ParseStringText());
            case TokenKind.Punctuator when At("("):
            {
                Advance();
                Expr e = ParseExpression();
                Expect(")", "to close the parenthesis");
                _parenthesized = e;
                return e;
            }
            case TokenKind.Identifier when !Keywords.Contains(_token.Text):
                return ParseNameExpression();
        }
        if (_token.Kind == TokenKind.Bad)
        {
            throw Fail(_token.Text is "\"" or "'" ? $"this {_token.Text} is not closed on the same line" : $"the character {_token.Text} has no meaning here");
        }
        throw Fail($"an expression was expected, found {Describe(_token)}");
    }

    private Expr ParseNameExpression()
    {
        Token at = _token;
        string name = at.Text;
        Symbol? symbol = Find(name);
        if (symbol is not null)
        {
            if (symbol.Kind == SymbolKind.Typedef)
            {
                throw Fail($"'{name}' is a type; a value was expected");
            }
            Advance();
            return _build.Variable(at, symbol);
        }
        if (name.StartsWith("__", StringComparison.Ordinal) || name.StartsWith("va_", StringComparison.Ordinal))
        {
            if (ParseBuiltin(at, name) is { } builtin)
            {
                return builtin;
            }
        }
        if (name == "UNCHECKED" && Peek().Is("("))
        {
            return ParseUnchecked();
        }
        Advance();
        if (At("("))
        {
            _bag.Error(at, $"function '{name}' is not declared; add its #include or a prototype such as int {name}(int x);");
            Advance();
            ParseArguments();
            return ExpressionBuilder.Number(at, 0);
        }
        _bag.Error(at, $"'{name}' is not declared");
        // Declare it silently so that one mistake is reported once.
        _scope.Names[name] = new Symbol { Name = name, Kind = SymbolKind.EnumConstant, Type = CType.Int, File = at.File, Line = at.Line };
        return ExpressionBuilder.Number(at, 0);
    }

    /// <summary>UNCHECKED(a[i]): the same as (a[i]) without index checks. It is a place, too, so it can stand left of =.</summary>
    private Expr ParseUnchecked()
    {
        Advance();
        Advance();
        BoundsOff += ChecksIndex ? 1 : 0;
        _unchecked++;
        try
        {
            Expr e = ParseExpression();
            Expect(")", "to close UNCHECKED(");
            return e;
        }
        finally
        {
            _unchecked--;
        }
    }

    private Expr? ParseBuiltin(Token at, string name)
    {
        switch (name)
        {
            case "__in" or "__out" or "__syscall" or "__trit" or "__nti" or "__pti" or "__cons" or "__dot" or "__mulh" or "__swap":
                Advance();
                Expect("(", $"after {name}");
                return _build.BuiltinCall(at, name, ParseArguments());
            case "va_start":
            {
                Advance();
                Expect("(", "after va_start");
                Expr list = ParseAssignment();
                if (Accept(","))
                {
                    ParseAssignment();
                }
                Expect(")", "after va_start(list, last");
                if (_function is null || !_function.Type.Variadic)
                {
                    _bag.Error(at, "va_start only works in a function whose parameters end with ...");
                }
                _usesVaStart = true;
                BuiltinExpr first = new() { Type = CType.IntPointer, File = at.File, Line = at.Line, Which = Builtin.VaStart, Arguments = [] };
                return _build.Cast(at, CType.Void, _build.Assign(at, list, first));
            }
            case "va_arg":
            {
                Advance();
                Expect("(", "after va_arg");
                Expr list = ParseAssignment();
                Expect(",", "between the list and the type");
                CType type = ParseTypeName();
                Expect(")", "after va_arg(list, type");
                if (!type.IsScalar)
                {
                    _bag.Error(at, $"va_arg cannot read '{type}'");
                    type = CType.Int;
                }
                Expr step = _build.Update(at, "+", list, ExpressionBuilder.Number(at, 1), true);
                return _build.Dereference(at, _build.Cast(at, CType.PointerTo(type), step));
            }
            case "va_end":
                Advance();
                Expect("(", "after va_end");
                ParseAssignment();
                Expect(")", "after va_end(list");
                return new CommaExpr
                {
                    Type = CType.Void,
                    File = at.File,
                    Line = at.Line,
                    First = ExpressionBuilder.Number(at, 0, CType.Void),
                    Second = ExpressionBuilder.Number(at, 0, CType.Void),
                    HasEffect = true,
                };
            default:
                return null;
        }
    }
}
