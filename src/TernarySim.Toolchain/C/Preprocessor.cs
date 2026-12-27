using TernarySim.Core;

namespace TernarySim.Toolchain.C;

/// <summary>
/// Phase 2: directives and macros. Works on tokens, not on text, so each file is read once. Macro expansion follows
/// the usual hide-set method: a token remembers which macros it came from and is never expanded by them again.
/// </summary>
internal sealed class Preprocessor
{
    private const int MaxIncludeDepth = 40;

    private sealed class Macro
    {
        public required string Name { get; init; }

        /// <summary>Null for a macro without an argument list.</summary>
        public List<string>? Parameters { get; init; }

        public bool Variadic { get; init; }

        public required List<Token> Body { get; init; }

        /// <summary>__LINE__ and __FILE__ are worked out at each use.</summary>
        public Func<Token, Token>? Special { get; init; }
    }

    private struct Condition
    {
        public bool Active;
        public bool AnyTaken;
        public bool ParentActive;
        public bool SeenElse;
        public Token At;
    }

    /// <summary>A cursor over tokens with room to push expansions back in front.</summary>
    private sealed class Stream(List<Token> tokens)
    {
        private readonly Stack<(List<Token> Tokens, int Next)> _outer = new();
        private List<Token> _tokens = tokens;
        private int _next;

        public Token? Peek()
        {
            while (_next >= _tokens.Count)
            {
                if (_outer.Count == 0)
                {
                    return null;
                }
                (_tokens, _next) = _outer.Pop();
            }
            return _tokens[_next];
        }

        public Token? Read()
        {
            Token? token = Peek();
            if (token is not null)
            {
                _next++;
            }
            return token;
        }

        public void Push(List<Token> tokens)
        {
            if (tokens.Count == 0)
            {
                return;
            }
            _outer.Push((_tokens, _next));
            _tokens = tokens;
            _next = 0;
        }
    }

    private readonly DiagnosticBag _bag;
    private readonly IncludeLoader? _loader;
    private readonly CancellationToken _stop;
    private long _spent;
    private int _includes;
    private readonly Dictionary<string, Macro> _macros = [];
    private readonly HashSet<string> _once = [];
    private readonly List<Token> _output = [];

    /// <summary>Where index checks are switched off, for the parser.</summary>
    public BoundsPragmas Bounds { get; } = new();

    /// <summary>The last token looked at, to name the place when a limit is reached.</summary>
    private Token? _at;

    public Preprocessor(CompilerOptions options, DiagnosticBag bag)
    {
        _bag = bag;
        _loader = options.Include;
        _stop = options.Stop;
        Define("__TERNDOS__", "1");
        foreach (KeyValuePair<string, string> item in options.Defines)
        {
            Define(item.Key, item.Value);
        }
        _macros["__LINE__"] = new Macro { Name = "__LINE__", Body = [], Special = at => NumberToken(at, at.Line) };
        _macros["__FILE__"] = new Macro { Name = "__FILE__", Body = [], Special = FileToken };
    }

    public List<Token> Run(SourceText source)
    {
        try
        {
            ProcessFile(source, 0);
        }
        catch (LimitException error) when (error.File is null && _at is not null)
        {
            throw new LimitException(error.Message, _at.File, _at.Line);
        }
        int lastLine = 1;
        if (_output.Count > 0)
        {
            lastLine = _output[^1].Line;
        }
        _output.Add(new Token { Kind = TokenKind.End, Text = "", File = source.Path, Line = lastLine });
        return _output;
    }

    /// <summary>Counts tokens before they are made, so that macros cannot fill the memory.</summary>
    private void Spend(long tokens)
    {
        _stop.ThrowIfCancellationRequested();
        _spent += tokens;
        if (_spent > Limits.Tokens)
        {
            throw new LimitException($"the files and macros make more than {Limits.Tokens:N0} tokens here; does a macro double what it is given?");
        }
    }

    private static long CostOf(Token token)
    {
        return 1 + (token.Text.Length / 16) + (token.Hidden?.Count ?? 0);
    }

    private static long CostOf(List<Token> tokens)
    {
        long cost = 0;
        foreach (Token token in tokens)
        {
            cost += CostOf(token);
        }
        return cost;
    }

    private void Define(string name, string value)
    {
        List<Token> body = Lexer.Tokenize(new SourceText("command line", value), _bag);
        body.RemoveAt(body.Count - 1);
        _macros[name] = new Macro { Name = name, Body = body };
    }

    private static Token NumberToken(Token at, int value)
    {
        return new Token
        {
            Kind = TokenKind.Number,
            Text = value.ToString(),
            Value = value,
            File = at.File,
            Line = at.Line,
            SpaceBefore = at.SpaceBefore,
        };
    }

    private static Token FileToken(Token at)
    {
        int[] characters = new int[at.File.Length];
        for (int i = 0; i < characters.Length; i++)
        {
            characters[i] = at.File[i];
        }
        return new Token
        {
            Kind = TokenKind.String,
            Text = at.File.Replace("\\", "\\\\"),
            Characters = characters,
            File = at.File,
            Line = at.Line,
            SpaceBefore = at.SpaceBefore,
        };
    }

    private void ProcessFile(SourceText source, int depth)
    {
        List<Token> tokens = Lexer.Tokenize(source, _bag);
        _at = tokens[0];
        Spend(tokens.Count);
        Stack<Condition> conditions = new();
        bool active = true;
        int i = 0;
        List<Token> run = [];
        bool wasOff = Bounds.IsOff;
        while (tokens[i].Kind != TokenKind.End)
        {
            Token token = tokens[i];
            if (token.StartsLine && token.Kind == TokenKind.Punctuator && token.Text == "#")
            {
                int start = i + 1;
                int end = start;
                while (tokens[end].Kind != TokenKind.End && !tokens[end].StartsLine)
                {
                    end++;
                }
                i = end;
                if (end == start)
                {
                    continue;
                }
                string name = tokens[start].Text;
                if (IsConditional(name))
                {
                    Flush(run);
                    active = HandleConditional(token, name, tokens.GetRange(start + 1, end - start - 1), conditions, active);
                }
                else if (active)
                {
                    Flush(run);
                    HandleDirective(tokens[start], name, tokens.GetRange(start + 1, end - start - 1), source, depth);
                }
                continue;
            }
            if (active)
            {
                run.Add(token);
            }
            i++;
        }
        Flush(run);
        // What a file switches ends with it, so that an #include changes nothing for the lines behind it.
        Bounds.Switch(wasOff, _output.Count);
        if (conditions.Count > 0)
        {
            _bag.Error(conditions.Peek().At, "this #if has no #endif");
        }
    }

    private void Flush(List<Token> run)
    {
        if (run.Count == 0)
        {
            return;
        }
        Expand(new Stream(run), _output);
        run.Clear();
    }

    private static bool IsConditional(string name)
    {
        return name is "if" or "ifdef" or "ifndef" or "elif" or "else" or "endif";
    }

    private bool HandleConditional(Token at, string name, List<Token> rest, Stack<Condition> conditions, bool active)
    {
        if (name is "if" or "ifdef" or "ifndef")
        {
            bool holds = false;
            if (active)
            {
                holds = name == "if" ? Evaluate(rest, at) : IsDefined(rest, at) == (name == "ifdef");
            }
            conditions.Push(new Condition { Active = active && holds, AnyTaken = holds, ParentActive = active, At = at });
            return active && holds;
        }
        if (conditions.Count == 0)
        {
            _bag.Error(at, $"#{name} without a matching #if");
            return active;
        }
        Condition condition = conditions.Pop();
        if (name == "endif")
        {
            return condition.ParentActive;
        }
        if (condition.SeenElse)
        {
            _bag.Error(at, $"#{name} after #else");
        }
        bool take = false;
        if (condition.ParentActive && !condition.AnyTaken)
        {
            take = name == "else" || Evaluate(rest, at);
        }
        condition.Active = take;
        condition.AnyTaken |= take;
        condition.SeenElse = name == "else";
        conditions.Push(condition);
        return take;
    }

    private bool IsDefined(List<Token> rest, Token at)
    {
        if (rest.Count == 0 || rest[0].Kind != TokenKind.Identifier)
        {
            _bag.Error(at, "a macro name is missing here");
            return false;
        }
        return _macros.ContainsKey(rest[0].Text);
    }

    private void HandleDirective(Token at, string name, List<Token> rest, SourceText source, int depth)
    {
        switch (name)
        {
            case "define":
                HandleDefine(at, rest);
                break;
            case "undef":
                if (rest.Count > 0)
                {
                    _macros.Remove(rest[0].Text);
                }
                break;
            case "include":
                HandleInclude(at, rest, source, depth);
                break;
            case "error":
                _bag.Error(at, "#error " + Spell(rest));
                break;
            case "warning":
                _bag.Warn(at, "#warning " + Spell(rest));
                break;
            case "pragma":
                if (rest.Count > 0 && rest[0].Text == "once")
                {
                    _once.Add(source.Path);
                }
                if (rest.Count > 0 && rest[0].Text == "bounds" && !Bounds.Read(rest, _output.Count))
                {
                    _bag.Error(at, "#pragma bounds takes on, off or off function");
                }
                break;
            case "line":
                break;
            default:
                _bag.Error(at, $"unknown directive #{name}");
                break;
        }
    }

    private void HandleDefine(Token at, List<Token> rest)
    {
        if (rest.Count == 0 || rest[0].Kind != TokenKind.Identifier)
        {
            _bag.Error(at, "#define needs a name");
            return;
        }
        string name = rest[0].Text;
        int next = 1;
        List<string>? parameters = null;
        bool variadic = false;
        if (rest.Count > 1 && rest[1].Text == "(" && rest[1].Kind == TokenKind.Punctuator && !rest[1].SpaceBefore)
        {
            parameters = [];
            next = 2;
            while (next < rest.Count && rest[next].Text != ")")
            {
                if (rest[next].Text == "...")
                {
                    variadic = true;
                    parameters.Add("__VA_ARGS__");
                }
                else if (rest[next].Kind == TokenKind.Identifier)
                {
                    parameters.Add(rest[next].Text);
                }
                else if (rest[next].Text != ",")
                {
                    _bag.Error(at, $"unexpected '{rest[next].Text}' in the parameter list of macro {name}");
                    return;
                }
                next++;
            }
            if (next >= rest.Count)
            {
                _bag.Error(at, $"the parameter list of macro {name} has no )");
                return;
            }
            next++;
        }
        List<Token> body = rest.GetRange(next, rest.Count - next);
        if (_macros.TryGetValue(name, out Macro? old) && old.Special is null && !SameBody(old.Body, body))
        {
            _bag.Warn(at, $"macro {name} is defined again with a different meaning; #undef it first");
        }
        _macros[name] = new Macro { Name = name, Parameters = parameters, Variadic = variadic, Body = body };
    }

    private static bool SameBody(List<Token> first, List<Token> second)
    {
        if (first.Count != second.Count)
        {
            return false;
        }
        for (int i = 0; i < first.Count; i++)
        {
            if (first[i].Kind != second[i].Kind || first[i].Text != second[i].Text)
            {
                return false;
            }
        }
        return true;
    }

    private void HandleInclude(Token at, List<Token> rest, SourceText source, int depth)
    {
        if (rest.Count > 0 && rest[0].Kind == TokenKind.Identifier)
        {
            List<Token> expanded = [];
            Expand(new Stream(rest), expanded);
            rest = expanded;
        }
        string name;
        if (rest.Count > 0 && rest[0].Kind == TokenKind.String)
        {
            name = rest[0].Text;
        }
        else if (rest.Count > 1 && rest[0].Text == "<")
        {
            int end = rest.FindIndex(token => token.Text == ">");
            name = Spell(rest.GetRange(1, (end < 0 ? rest.Count : end) - 1));
        }
        else
        {
            _bag.Error(at, "#include needs \"file\" or <file>");
            return;
        }
        if (depth >= MaxIncludeDepth)
        {
            _bag.Error(at, $"files include each other in a circle at \"{name}\"; guard the header with #ifndef");
            return;
        }
        _includes++;
        if (_includes > Limits.Includes)
        {
            throw new LimitException($"more than {Limits.Includes:N0} files are included; guard the headers with #ifndef", at.File, at.Line);
        }
        SourceText? included = _loader?.Invoke(name, source.Path);
        if (included is null)
        {
            // Everything stdarg.h would declare is built into the compiler.
            if (name != "stdarg.h")
            {
                _bag.Error(at, $"cannot find the include file \"{name}\"");
            }
            return;
        }
        if (_once.Contains(included.Path))
        {
            return;
        }
        ProcessFile(included, depth + 1);
    }

    private static string Spell(List<Token> tokens)
    {
        System.Text.StringBuilder text = new();
        for (int i = 0; i < tokens.Count; i++)
        {
            if (i > 0 && (tokens[i].SpaceBefore || tokens[i].StartsLine))
            {
                text.Append(' ');
            }
            text.Append(tokens[i].Spelling);
        }
        return text.ToString();
    }

    // ---- macro expansion ----

    private void Expand(Stream input, List<Token> output)
    {
        Limits.CheckStack();
        while (input.Read() is { } token)
        {
            _at = token;
            if (token.Kind != TokenKind.Identifier
                || !_macros.TryGetValue(token.Text, out Macro? macro)
                || HideSet.Contains(token.Hidden, token.Text))
            {
                output.Add(token);
                continue;
            }
            if (macro.Special is not null)
            {
                output.Add(macro.Special(token));
                continue;
            }
            if (macro.Parameters is null)
            {
                HideSet hidden = new(macro.Name, token.Hidden);
                input.Push(Substitute(macro, null, token, hidden));
                continue;
            }
            Token? next = input.Peek();
            if (next is null || next.Kind != TokenKind.Punctuator || next.Text != "(")
            {
                output.Add(token);
                continue;
            }
            input.Read();
            List<List<Token>>? arguments = ReadArguments(input, macro, token, out Token? close);
            if (arguments is null || close is null)
            {
                continue;
            }
            input.Push(Substitute(macro, arguments, token, new HideSet(macro.Name, HideSet.Union(token.Hidden, close.Hidden))));
        }
    }

    private List<List<Token>>? ReadArguments(Stream input, Macro macro, Token at, out Token? close)
    {
        List<List<Token>> arguments = [];
        List<Token> current = [];
        int depth = 0;
        int wanted = macro.Parameters!.Count;
        while (true)
        {
            Token? token = input.Read();
            if (token is null)
            {
                _bag.Error(at, $"the call of macro {macro.Name} has no closing )");
                close = null;
                return null;
            }
            if (token.Kind == TokenKind.Punctuator)
            {
                if (token.Text is "(" or "[" or "{")
                {
                    depth += token.Text == "(" ? 1 : 0;
                }
                else if (token.Text == ")")
                {
                    if (depth == 0)
                    {
                        close = token;
                        break;
                    }
                    depth--;
                }
                else if (token.Text == "," && depth == 0 && !(macro.Variadic && arguments.Count == wanted - 1))
                {
                    arguments.Add(current);
                    current = [];
                    continue;
                }
            }
            Spend(1);
            current.Add(token);
        }
        if (wanted > 0 || current.Count > 0)
        {
            arguments.Add(current);
        }
        if (macro.Variadic && arguments.Count == wanted - 1)
        {
            arguments.Add([]);
        }
        if (arguments.Count != wanted)
        {
            _bag.Error(at, $"macro {macro.Name} takes {wanted} argument{(wanted == 1 ? "" : "s")}, not {arguments.Count}");
            return null;
        }
        return arguments;
    }

    private List<Token> Substitute(Macro macro, List<List<Token>>? arguments, Token at, HideSet hidden)
    {
        List<Token> result = new(macro.Body.Count);
        List<Token> body = macro.Body;
        List<Token>?[]? expanded = arguments is null ? null : new List<Token>?[arguments.Count];
        // Where the tokens of the last operand begin. If it has none, ## has nothing to join on its left side.
        int operandStart = 0;
        for (int i = 0; i < body.Count; i++)
        {
            Token token = body[i];
            if (arguments is not null && token.Text == "#" && token.Kind == TokenKind.Punctuator && i + 1 < body.Count)
            {
                int quoted = macro.Parameters!.IndexOf(body[i + 1].Text);
                if (quoted >= 0)
                {
                    operandStart = result.Count;
                    Spend(CostOf(arguments[quoted]));
                    result.Add(Stringize(arguments[quoted], at, token.SpaceBefore));
                    i++;
                    continue;
                }
            }
            if (token.Text == "##" && token.Kind == TokenKind.Punctuator && i > 0 && i + 1 < body.Count)
            {
                Token right = body[i + 1];
                i++;
                int pasted = arguments is null ? -1 : macro.Parameters!.IndexOf(right.Text);
                List<Token> rightTokens = pasted >= 0 ? arguments![pasted] : [right];
                Spend(CostOf(rightTokens) + (result.Count > 0 ? CostOf(result[^1]) : 0));
                if (result.Count == operandStart)
                {
                    result.AddRange(rightTokens);
                }
                else if (rightTokens.Count > 0)
                {
                    Token left = result[^1];
                    result.RemoveAt(result.Count - 1);
                    result.AddRange(Paste(left, rightTokens[0], at));
                    for (int k = 1; k < rightTokens.Count; k++)
                    {
                        result.Add(rightTokens[k]);
                    }
                }
                continue;
            }
            operandStart = result.Count;
            Spend(CostOf(token));
            int index = arguments is not null && token.Kind == TokenKind.Identifier ? macro.Parameters!.IndexOf(token.Text) : -1;
            if (index < 0)
            {
                result.Add(token);
                continue;
            }
            bool beforePaste = i + 1 < body.Count && body[i + 1].Is("##");
            List<Token> source;
            if (beforePaste)
            {
                source = arguments![index];
            }
            else
            {
                if (expanded![index] is null)
                {
                    List<Token> full = [];
                    Expand(new Stream(arguments![index]), full);
                    expanded[index] = full;
                }
                source = expanded[index]!;
            }
            Spend(CostOf(source));
            for (int k = 0; k < source.Count; k++)
            {
                result.Add(k == 0 ? source[k].With(source[k].File, source[k].Line, false, token.SpaceBefore, source[k].Hidden) : source[k]);
            }
        }
        for (int i = 0; i < result.Count; i++)
        {
            Token token = result[i];
            bool space = i == 0 ? at.SpaceBefore : token.SpaceBefore;
            result[i] = token.With(at.File, at.Line, false, space, HideSet.Union(token.Hidden, hidden));
        }
        return result;
    }

    private static Token Stringize(List<Token> tokens, Token at, bool space)
    {
        string text = Spell(tokens);
        int[] characters = text.EnumerateRunes().Select(rune => rune.Value).ToArray();
        return new Token
        {
            Kind = TokenKind.String,
            Text = text.Replace("\\", "\\\\").Replace("\"", "\\\""),
            Characters = characters,
            File = at.File,
            Line = at.Line,
            SpaceBefore = space,
        };
    }

    private List<Token> Paste(Token left, Token right, Token at)
    {
        List<Token> joined = Lexer.Tokenize(new SourceText(at.File, left.Spelling + right.Spelling), _bag);
        joined.RemoveAt(joined.Count - 1);
        if (joined.Count != 1)
        {
            _bag.Error(at, $"'{left.Spelling}' ## '{right.Spelling}' does not make one token");
        }
        return joined;
    }

    // ---- #if expressions ----

    private bool Evaluate(List<Token> tokens, Token at)
    {
        List<Token> prepared = [];
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Text != "defined")
            {
                prepared.Add(tokens[i]);
                continue;
            }
            bool parenthesis = i + 1 < tokens.Count && tokens[i + 1].Text == "(";
            int nameAt = i + (parenthesis ? 2 : 1);
            bool defined = nameAt < tokens.Count && _macros.ContainsKey(tokens[nameAt].Text);
            prepared.Add(NumberToken(at, defined ? 1 : 0));
            i = nameAt + (parenthesis ? 1 : 0);
        }
        List<Token> expanded = [];
        Expand(new Stream(prepared), expanded);
        if (expanded.Count == 0)
        {
            _bag.Error(at, "#if needs an expression");
            return false;
        }
        int next = 0;
        int value = Ternary(expanded, ref next, at, true);
        if (next < expanded.Count)
        {
            _bag.Error(at, $"unexpected '{expanded[next].Text}' in the #if expression");
        }
        return value != 0;
    }

    /// <param name="counts">False in a part whose value cannot matter, where dividing by zero is allowed.</param>
    private int Ternary(List<Token> tokens, ref int next, Token at, bool counts)
    {
        Limits.CheckStack();
        int condition = Climb(tokens, ref next, 0, at, counts);
        if (next < tokens.Count && tokens[next].Text == "?")
        {
            next++;
            int yes = Ternary(tokens, ref next, at, counts && condition != 0);
            if (next < tokens.Count && tokens[next].Text == ":")
            {
                next++;
            }
            int no = Ternary(tokens, ref next, at, counts && condition == 0);
            return condition != 0 ? yes : no;
        }
        return condition;
    }

    private static int Precedence(Token token)
    {
        if (token.Kind != TokenKind.Punctuator)
        {
            return -1;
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
            _ => -1,
        };
    }

    private int Climb(List<Token> tokens, ref int next, int minimum, Token at, bool counts)
    {
        int left = Prefix(tokens, ref next, at, counts);
        while (next < tokens.Count)
        {
            string op = tokens[next].Text;
            int precedence = Precedence(tokens[next]);
            if (precedence < 0 || precedence < minimum)
            {
                break;
            }
            next++;
            bool decided = (op == "&&" && left == 0) || (op == "||" && left != 0);
            int right = Climb(tokens, ref next, precedence + 1, at, counts && !decided);
            if (op is "/" or "%" && right == 0)
            {
                if (counts)
                {
                    _bag.Error(at, "division by zero in #if");
                }
                left = 0;
                continue;
            }
            left = op switch
            {
                "||" => left != 0 || right != 0 ? 1 : 0,
                "&&" => left != 0 && right != 0 ? 1 : 0,
                _ => Folding.Binary(op, left, right),
            };
        }
        return left;
    }

    private int Prefix(List<Token> tokens, ref int next, Token at, bool counts)
    {
        Limits.CheckStack();
        if (next >= tokens.Count)
        {
            _bag.Error(at, "the #if expression ends too early");
            return 0;
        }
        Token token = tokens[next++];
        switch (token.Text)
        {
            case "(":
            {
                int value = Ternary(tokens, ref next, at, counts);
                if (next < tokens.Count && tokens[next].Text == ")")
                {
                    next++;
                }
                else
                {
                    _bag.Error(at, "a ) is missing in the #if expression");
                }
                return value;
            }
            case "!":
                return Prefix(tokens, ref next, at, counts) == 0 ? 1 : 0;
            case "-":
            case "~":
                return -Prefix(tokens, ref next, at, counts);
            case "+":
                return Prefix(tokens, ref next, at, counts);
        }
        if (token.Kind is TokenKind.Number or TokenKind.Character)
        {
            if (token.IsFloat)
            {
                _bag.Error(at, $"#if needs whole numbers, not {token.Text}");
            }
            return token.Value;
        }
        if (token.Kind != TokenKind.Identifier)
        {
            _bag.Error(at, $"unexpected '{token.Text}' in the #if expression");
        }
        return 0;
    }
}

/// <summary>Arithmetic on constants with exactly the behaviour of the machine.</summary>
internal static class Folding
{
    public static int Binary(string op, int a, int b)
    {
        return op switch
        {
            "+" => T3.Wrap18((long)a + b),
            "-" => T3.Wrap18((long)a - b),
            "*" => T3.Wrap18((long)a * b),
            "/" => a / b,
            "%" => a % b,
            "&" => T3.Min(a, b),
            "|" => T3.Max(a, b),
            "^" => T3.Sum(a, b),
            "@" => T3.Mask(a, b),
            "<<" => ShiftLeft(a, b),
            ">>" => ShiftLeft(a, -b),
            "<=>" => Math.Sign((long)a - b),
            "==" => a == b ? 1 : 0,
            "!=" => a != b ? 1 : 0,
            "<" => a < b ? 1 : 0,
            ">" => a > b ? 1 : 0,
            "<=" => a <= b ? 1 : 0,
            ">=" => a >= b ? 1 : 0,
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "No such operator."),
        };
    }

    /// <summary>
    /// A shift whose count is written as a constant: any size, because the compiler splits long ones.
    /// (A count worked out at run time uses only its low three trits, as the instruction does.)
    /// </summary>
    public static int ShiftLeft(int value, int count)
    {
        if (count >= T3.WordTrits || count <= -T3.WordTrits)
        {
            return 0;
        }
        while (count > 13)
        {
            value = T3.Shl(value, 13);
            count -= 13;
        }
        while (count < -13)
        {
            value = T3.Shr(value, 13);
            count += 13;
        }
        return T3.Shl(value, count);
    }
}
