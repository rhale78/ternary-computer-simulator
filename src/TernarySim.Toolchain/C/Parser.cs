using TernarySim.Core;

namespace TernarySim.Toolchain.C;

/// <summary>
/// Phase 3: grammar. Recursive descent over the preprocessed tokens. It keeps the scopes, because C cannot be parsed
/// without knowing which names are types, and hands every operator to <see cref="ExpressionBuilder"/>.
/// </summary>
internal sealed partial class Parser
{
    private sealed class SyntaxError : Exception;

    private sealed class Scope(Scope? outer)
    {
        public Scope? Outer { get; } = outer;

        public Dictionary<string, Symbol> Names { get; } = [];

        public Dictionary<string, CType> Tags { get; } = [];
    }

    private static readonly HashSet<string> Keywords =
    [
        "auto", "break", "case", "char", "const", "continue", "default", "do", "else", "enum", "extern", "for", "goto",
        "if", "int", "long", "register", "return", "short", "signed", "sizeof", "static", "struct", "switch", "trit",
        "typedef", "union", "unsigned", "void", "volatile", "while", "branch", "asm", "float", "double",
    ];

    private readonly List<Token> _tokens;
    private readonly DiagnosticBag _bag;
    private readonly TranslationUnit _unit = new();
    private readonly ExpressionBuilder _build;
    private readonly IReadOnlySet<string>? _takenNames;
    private readonly bool _decorateStatics;
    private readonly string _unitName;
    private readonly CancellationToken _stop;
    private readonly Scope _global = new(null);
    private readonly HashSet<string> _labels = [];
    private Scope _scope;
    private Token _token;
    private int _next;

    /// <summary>Null when the program is built without index checks.</summary>
    private readonly BoundsPragmas? _bounds;
    private bool _uncheckedFunction;
    private int _unchecked;

    /// <summary>How many functions and single places the source switched off; see <see cref="BoundsPragmas.Stretches"/> for the rest.</summary>
    public int BoundsOff { get; private set; }
    private int _nesting;

    // The function being parsed.
    private Symbol? _function;
    private List<Symbol> _locals = [];
    private List<Symbol> _statics = [];
    private bool _hasAssembly;
    private bool _usesVaStart;
    private int _loops;
    private int _breakable;
    private readonly Stack<(List<CaseStmt> Cases, HashSet<int?> Values)> _switches = new();
    private readonly Dictionary<string, Token> _gotos = [];
    private readonly HashSet<string> _gotoLabels = [];

    /// <summary>The last expression that stood in its own parentheses, to tell if ((a = b)) from if (a = b).</summary>
    private Expr? _parenthesized;

    /// <summary>An initialiser value read before it was known which member it belongs to.</summary>
    private Expr? _pendingValue;

    public Parser(List<Token> tokens, DiagnosticBag bag, string unitName, IReadOnlySet<string>? takenNames = null, bool decorateStatics = false, CancellationToken stop = default, BoundsPragmas? bounds = null)
    {
        _bounds = bounds;
        _stop = stop;
        _tokens = tokens;
        _bag = bag;
        _unitName = unitName;
        _takenNames = takenNames;
        _decorateStatics = decorateStatics;
        _build = new ExpressionBuilder(bag, _unit, unitName);
        _scope = _global;
        _token = tokens[0];
        _next = 1;
        _global.Names["va_list"] = new Symbol { Name = "va_list", Kind = SymbolKind.Typedef, Type = CType.IntPointer, File = "", Line = 0 };
    }

    public TranslationUnit Run()
    {
        while (_token.Kind != TokenKind.End)
        {
            try
            {
                ParseTopLevel();
                _build.ReportWrongIndexes();
            }
            catch (SyntaxError)
            {
                _nesting = 0;
                SkipDeclaration();
            }
        }
        foreach (GlobalVariable variable in _unit.Variables)
        {
            if (!variable.Symbol.Type.IsComplete)
            {
                _bag.Error(variable.Symbol.File, variable.Symbol.Line, $"the size of '{variable.Symbol.Name}' is not known");
            }
        }
        foreach (Symbol symbol in _unit.Symbols)
        {
            if (symbol is { Kind: SymbolKind.Function, IsStatic: true, IsDefined: false, IsUsed: true })
            {
                _bag.Error(symbol.File, symbol.Line, $"static function '{symbol.Name}' is used but never defined");
            }
        }
        return _unit;
    }

    // ---- token helpers ----

    private void Advance()
    {
        if (_next < _tokens.Count)
        {
            _token = _tokens[_next++];
        }
    }

    /// <summary>Whether an index at the current token is checked.</summary>
    private bool ChecksIndex => _bounds is not null && !_uncheckedFunction && _unchecked == 0 && !_bounds.IsOffAt(_next - 1);

    private Token Peek(int ahead = 0)
    {
        int index = _next + ahead;
        return index < _tokens.Count ? _tokens[index] : _tokens[^1];
    }

    private bool At(string text)
    {
        return _token.Text == text && _token.Kind is TokenKind.Punctuator or TokenKind.Identifier && _token.Text == text;
    }

    private bool Accept(string text)
    {
        if (!At(text))
        {
            return false;
        }
        Advance();
        return true;
    }

    private static string Describe(Token token)
    {
        return token.Kind == TokenKind.End ? "the end of the file" : "'" + token.Spelling + "'";
    }

    private void Expect(string text, string where)
    {
        if (Accept(text))
        {
            return;
        }
        // A missing ; or ) belongs to the line where the previous token ended, not to the next statement.
        Token previous = _next >= 2 ? _tokens[_next - 2] : _token;
        Token at = text is ";" or ")" ? previous : _token;
        _bag.Error(at, $"'{text}' expected {where}, found {Describe(_token)}");
        throw new SyntaxError();
    }

    private SyntaxError Fail(string message)
    {
        _bag.Error(_token, message);
        return new SyntaxError();
    }

    /// <summary>
    /// Called by everything that can contain itself. <see cref="Leave"/> takes it back; after a syntax error the place
    /// that catches it does.
    /// </summary>
    private void Enter()
    {
        _stop.ThrowIfCancellationRequested();
        _nesting++;
        if (_nesting > Limits.Nesting)
        {
            throw TooMuch($"more than {Limits.Nesting} things are nested inside each other here");
        }
    }

    private void Leave()
    {
        _nesting--;
    }

    private LimitException TooMuch(string message)
    {
        return new LimitException(message, _token.File, _token.Line);
    }

    /// <summary>Every type that grew in the parser passes through here.</summary>
    private CType Checked(CType type)
    {
        return type.Parts <= Limits.TypeParts ? type : throw TooMuch($"this type is made of more than {Limits.TypeParts} others");
    }

    private string ExpectName(string what)
    {
        if (_token.Kind != TokenKind.Identifier || Keywords.Contains(_token.Text))
        {
            throw Fail($"{what} expected, found {Describe(_token)}");
        }
        string name = _token.Text;
        Advance();
        return name;
    }

    /// <summary>After an error outside a function: continue behind the next ; or closing brace of this declaration.</summary>
    private void SkipDeclaration()
    {
        _scope = _global;
        _function = null;
        int depth = 0;
        while (_token.Kind != TokenKind.End)
        {
            if (At("{"))
            {
                depth++;
            }
            else if (At("}"))
            {
                depth--;
                if (depth <= 0)
                {
                    Advance();
                    Accept(";");
                    return;
                }
            }
            else if (At(";") && depth == 0)
            {
                Advance();
                return;
            }
            Advance();
        }
    }

    /// <summary>After an error in a statement: continue behind the next ; or in front of the closing brace.</summary>
    private void SkipStatement()
    {
        int depth = 0;
        while (_token.Kind != TokenKind.End)
        {
            if (At("{"))
            {
                depth++;
            }
            else if (At("}"))
            {
                if (depth == 0)
                {
                    return;
                }
                depth--;
                if (depth == 0)
                {
                    Advance();
                    return;
                }
            }
            else if (At(";") && depth == 0)
            {
                Advance();
                return;
            }
            Advance();
        }
    }

    // ---- scopes ----

    private Symbol? Find(string name)
    {
        for (Scope? scope = _scope; scope is not null; scope = scope.Outer)
        {
            if (scope.Names.TryGetValue(name, out Symbol? symbol))
            {
                return symbol;
            }
        }
        return null;
    }

    private CType? FindTag(string name)
    {
        for (Scope? scope = _scope; scope is not null; scope = scope.Outer)
        {
            if (scope.Tags.TryGetValue(name, out CType? type))
            {
                return type;
            }
        }
        return null;
    }

    /// <summary>A label nobody else uses, for names private to this file.</summary>
    private string PrivateLabel(string name)
    {
        string label = name;
        int number = 2;
        if (_decorateStatics || (_takenNames is not null && _takenNames.Contains(name)))
        {
            label = name + "__" + _unitName;
        }
        while (_labels.Contains(label) || (_takenNames is not null && _takenNames.Contains(label)))
        {
            label = name + "__" + number;
            number++;
        }
        _labels.Add(label);
        return label;
    }

    // ---- types ----

    private bool AtType()
    {
        if (_token.Kind != TokenKind.Identifier)
        {
            return false;
        }
        switch (_token.Text)
        {
            case "auto" or "char" or "const" or "enum" or "extern" or "int" or "long" or "register" or "short" or "signed":
            case "static" or "struct" or "trit" or "typedef" or "union" or "unsigned" or "void" or "volatile" or "float" or "double":
                return true;
        }
        return Find(_token.Text) is { Kind: SymbolKind.Typedef };
    }

    private struct Specifiers
    {
        public CType Type;
        public bool IsTypedef;
        public bool IsStatic;
        public bool IsExtern;
        public bool IsConst;
    }

    /// <summary>Whether the object is const that <see cref="ParseDeclarator"/> has read: of <c>const char *const p</c>, the second const counts.</summary>
    private bool _isConst;

    private Specifiers ParseSpecifiers()
    {
        Specifiers result = default;
        CType? type = null;
        bool isVolatile = false;
        bool plainInt = false;
        while (_token.Kind == TokenKind.Identifier)
        {
            switch (_token.Text)
            {
                case "typedef":
                    result.IsTypedef = true;
                    Advance();
                    continue;
                case "static":
                    result.IsStatic = true;
                    Advance();
                    continue;
                case "extern":
                    result.IsExtern = true;
                    Advance();
                    continue;
                case "const" or "register" or "auto":
                    result.IsConst |= _token.Text == "const";
                    Advance();
                    continue;
                case "volatile":
                    isVolatile = true;
                    Advance();
                    continue;
                case "unsigned":
                    _bag.Error(_token, "there is no 'unsigned' in balanced ternary: every number carries its sign in its own trits, and a word reaches from -193710244 to 193710244. Use int");
                    plainInt = true;
                    Advance();
                    continue;
                case "float" or "double":
                    type = CType.Float;
                    Advance();
                    continue;
                case "int" or "long" or "short" or "signed":
                    plainInt = true;
                    Advance();
                    continue;
                case "char":
                    type = CType.Char;
                    Advance();
                    continue;
                case "trit":
                    type = CType.Trit;
                    Advance();
                    continue;
                case "void":
                    type = CType.Void;
                    Advance();
                    continue;
                case "struct" or "union":
                    type = ParseStruct();
                    continue;
                case "enum":
                    type = ParseEnum();
                    continue;
            }
            if (type is null && !plainInt && Find(_token.Text) is { Kind: SymbolKind.Typedef } alias)
            {
                type = alias.Type;
                Advance();
                continue;
            }
            break;
        }
        if (type is null && !plainInt)
        {
            if (_token.Kind == TokenKind.Identifier && !Keywords.Contains(_token.Text) && Peek().Kind == TokenKind.Identifier)
            {
                throw Fail($"unknown type '{_token.Text}'; is an #include or a typedef missing?");
            }
            if (!result.IsStatic && !result.IsExtern && !result.IsTypedef && !isVolatile && _function is null && !(_token.Kind == TokenKind.Identifier && !Keywords.Contains(_token.Text)))
            {
                throw Fail($"a declaration was expected, found {Describe(_token)}");
            }
            _bag.Error(_token, "a type is missing here; Tern C does not assume int");
        }
        type ??= CType.Int;
        result.Type = isVolatile ? type.AsVolatile() : type;
        result.IsConst &= !isVolatile;
        return result;
    }

    private CType ParseStruct()
    {
        Enter();
        CType type = ParseStructInside();
        Leave();
        return type;
    }

    private CType ParseStructInside()
    {
        bool isUnion = At("union");
        Token at = _token;
        Advance();
        string name = "";
        if (_token.Kind == TokenKind.Identifier && !At("{"))
        {
            name = ExpectName("a struct name");
        }
        CType? type = null;
        if (name.Length > 0)
        {
            if (At("{") || At(";"))
            {
                _scope.Tags.TryGetValue(name, out type);
            }
            else
            {
                type = FindTag(name);
            }
        }
        if (type is null)
        {
            type = CType.ForStruct(new StructInfo { Name = name, IsUnion = isUnion });
            if (name.Length > 0)
            {
                _scope.Tags[name] = type;
            }
        }
        if (type.Struct is null || type.Struct.IsUnion != isUnion)
        {
            _bag.Error(at, $"'{name}' was declared as something else before");
            type = CType.ForStruct(new StructInfo { Name = name, IsUnion = isUnion });
        }
        if (!At("{"))
        {
            if (name.Length == 0)
            {
                throw Fail($"a struct needs a name or a list of members in braces, found {Describe(_token)}");
            }
            return type;
        }
        if (type.Struct!.Fields is not null)
        {
            _bag.Error(at, $"'{type}' is defined twice");
        }
        Advance();
        List<Field> fields = [];
        HashSet<string> names = [];
        int offset = 0;
        int size = 0;
        while (!At("}"))
        {
            if (_token.Kind == TokenKind.End)
            {
                throw Fail("the member list has no closing }");
            }
            Specifiers specifiers = ParseSpecifiers();
            if (At(";") && specifiers.Type.Kind == TypeKind.Struct && specifiers.Type.Struct!.Name.Length == 0)
            {
                fields.Add(new Field("", specifiers.Type, isUnion ? 0 : offset));
                size = isUnion ? Math.Max(size, specifiers.Type.Size) : offset += specifiers.Type.Size;
                Advance();
                continue;
            }
            do
            {
                (Token? nameToken, CType fieldType, _) = ParseDeclarator(specifiers.Type);
                if (nameToken is null)
                {
                    throw Fail("a member name is missing");
                }
                string fieldName = nameToken.Text;
                if (At(":"))
                {
                    throw Fail("Tern C has no bit-fields; use a trit member, or mask with @");
                }
                if (!fieldType.IsComplete)
                {
                    _bag.Error(nameToken, $"the size of member '{fieldName}' is not known");
                    fieldType = CType.Int;
                }
                if (!names.Add(fieldName))
                {
                    _bag.Error(nameToken, $"two members are called '{fieldName}'");
                }
                fields.Add(new Field(fieldName, fieldType, isUnion ? 0 : offset));
                if (isUnion)
                {
                    size = Math.Max(size, fieldType.Size);
                }
                else
                {
                    offset += fieldType.Size;
                    size = offset;
                }
            }
            while (Accept(","));
            Expect(";", "after a member");
        }
        Advance();
        type.Struct.Size = size;
        type.Struct.Fields = fields;
        return type;
    }

    private CType ParseEnum()
    {
        Advance();
        if (_token.Kind == TokenKind.Identifier && !At("{"))
        {
            string name = ExpectName("an enum name");
            if (!At("{"))
            {
                return CType.Int;
            }
            _scope.Tags[name] = CType.Int;
        }
        Expect("{", "after enum");
        int value = 0;
        while (!At("}"))
        {
            Token at = _token;
            string name = ExpectName("a name");
            if (Accept("="))
            {
                value = ParseConstant("the value of an enum name");
            }
            Declare(new Symbol { Name = name, Kind = SymbolKind.EnumConstant, Type = CType.Int, File = at.File, Line = at.Line, Value = value }, at);
            value++;
            if (!Accept(","))
            {
                break;
            }
        }
        Expect("}", "at the end of the enum");
        return CType.Int;
    }

    /// <summary>
    /// Reads "*name[3](int)" and wraps the type accordingly. The name is null in casts and unnamed parameters. The list
    /// holds the parameters when the outermost thing declared is a function.
    /// </summary>
    private (Token? Name, CType Type, List<(Token At, Parameter Parameter)>? Parameters) ParseDeclarator(CType type)
    {
        Enter();
        (Token? Name, CType Type, List<(Token At, Parameter Parameter)>? Parameters) result = ParseDeclaratorInside(type);
        Leave();
        return result;
    }

    private (Token? Name, CType Type, List<(Token At, Parameter Parameter)>? Parameters) ParseDeclaratorInside(CType type)
    {
        while (Accept("*"))
        {
            type = Checked(CType.PointerTo(type));
            _isConst = false;
            while (At("const") || At("volatile"))
            {
                _isConst |= At("const");
                if (At("volatile"))
                {
                    type = type.AsVolatile();
                }
                Advance();
            }
        }
        if (At("(") && (Peek().Is("*") || Peek().Is("(") || (Peek().Kind == TokenKind.Identifier && !IsTypeToken(Peek()))))
        {
            // The part behind the parentheses comes first, because the part inside is wrapped around its type.
            int start = _next;
            int close = ClosingParenthesis();
            if (close < 0)
            {
                Advance();
                ParseDeclarator(type);
                Expect(")", "in a declaration");
                throw Fail("a ) is missing in this declaration");
            }
            GoTo(close + 1);
            bool isConst = _isConst;
            CType outer = ParseSuffix(type, out List<(Token, Parameter)>? outerParameters);
            _isConst = isConst;
            int end = _next - 1;
            GoTo(start);
            (Token? name, CType inner, List<(Token, Parameter)>? innerParameters) = ParseDeclarator(outer);
            Expect(")", "in a declaration");
            GoTo(end);
            // int (f)(int n): parentheses around nothing but the name.
            return (name, inner, innerParameters ?? (ReferenceEquals(inner, outer) ? outerParameters : null));
        }
        Token? own = null;
        if (_token.Kind == TokenKind.Identifier && !Keywords.Contains(_token.Text))
        {
            own = _token;
            Advance();
        }
        bool constant = _isConst;
        CType full = ParseSuffix(type, out List<(Token, Parameter)>? parameters);
        _isConst = constant;
        return (own, full, parameters);
    }

    /// <summary>Index of the token that closes the parenthesis at the current token, or -1.</summary>
    private int ClosingParenthesis()
    {
        int parentheses = 0;
        int braces = 0;
        for (int i = _next - 1; i < _tokens.Count; i++)
        {
            Token token = _tokens[i];
            if (token.Kind != TokenKind.Punctuator)
            {
                continue;
            }
            switch (token.Text)
            {
                case "(":
                    parentheses++;
                    break;
                case ")":
                    parentheses--;
                    if (parentheses == 0)
                    {
                        return i;
                    }
                    break;
                case "{":
                    braces++;
                    break;
                case "}":
                    braces--;
                    break;
                case ";" when braces <= 0:
                    return -1;
            }
        }
        return -1;
    }

    private void GoTo(int index)
    {
        _token = _tokens[index];
        _next = index + 1;
    }

    private bool IsTypeToken(Token token)
    {
        return token.Text is "void" or "char" or "int" or "trit" or "struct" or "union" or "enum" or "const" or "volatile"
            or "long" or "short" or "signed" or "unsigned" or "register" or "float" or "double"
            || Find(token.Text) is { Kind: SymbolKind.Typedef };
    }

    private CType ParseSuffix(CType type, out List<(Token At, Parameter Parameter)>? parameters)
    {
        parameters = null;
        if (At("["))
        {
            Token at = _token;
            Advance();
            int length = -1;
            if (!At("]"))
            {
                length = ParseConstant("an array length");
                if (length < 0)
                {
                    _bag.Error(at, "an array length cannot be negative");
                    length = 1;
                }
            }
            Expect("]", "after an array length");
            Enter();
            CType element = ParseSuffix(type, out _);
            Leave();
            if (!element.IsComplete)
            {
                _bag.Error(at, $"an array cannot hold '{element}': its size is not known");
                element = CType.Int;
            }
            return Checked(CType.ArrayOf(element, length));
        }
        if (!Accept("("))
        {
            return type;
        }
        parameters = [];
        bool variadic = false;
        bool open = false;
        if (Accept(")"))
        {
            open = true;
        }
        else if (At("void") && Peek().Is(")"))
        {
            Advance();
            Advance();
        }
        else
        {
            do
            {
                if (Accept("..."))
                {
                    variadic = true;
                    break;
                }
                Token at = _token;
                if (!AtType())
                {
                    throw Fail(_token.Kind == TokenKind.Identifier
                        ? $"unknown type '{_token.Text}' in the parameter list"
                        : $"a parameter was expected, found {Describe(_token)}");
                }
                Specifiers specifiers = ParseSpecifiers();
                (Token? name, CType parameterType, _) = ParseDeclarator(specifiers.Type);
                if (parameterType.Kind == TypeKind.Array)
                {
                    parameterType = CType.PointerTo(parameterType.Element!);
                }
                else if (parameterType.Kind == TypeKind.Function)
                {
                    parameterType = CType.PointerTo(parameterType);
                }
                else if (!parameterType.IsScalar)
                {
                    _bag.Error(at, parameterType.Kind == TypeKind.Struct
                        ? "structs cannot be passed by value in Tern C; use a pointer"
                        : $"a parameter cannot be '{parameterType}'");
                    parameterType = CType.Int;
                }
                parameters.Add((name ?? at, new Parameter(name?.Text, parameterType)));
            }
            while (Accept(","));
            Expect(")", "after the parameters");
        }
        Enter();
        CType result = ParseSuffix(type, out _);
        Leave();
        if (result.Kind is TypeKind.Struct or TypeKind.Array)
        {
            _bag.Error(_token, "a function cannot return a struct or an array in Tern C; let the caller pass a pointer to the result");
            result = CType.Int;
        }
        return Checked(CType.Function(result, parameters.Select(p => p.Item2).ToList(), variadic, open));
    }

    private CType ParseTypeName()
    {
        Specifiers specifiers = ParseSpecifiers();
        (Token? name, CType type, _) = ParseDeclarator(specifiers.Type);
        if (name is not null)
        {
            _bag.Error(name, $"only a type belongs here, not the name '{name.Text}'");
        }
        return type;
    }

    private int ParseConstant(string what)
    {
        Token at = _token;
        Expr e = ParseConditional();
        if (e is NumberExpr number)
        {
            if (!e.Type.IsFloat)
            {
                return number.Value;
            }
            _bag.Error(at, $"{what} must be a whole number");
            return 1;
        }
        _bag.Error(at, $"{what} must be a constant");
        return 1;
    }

    // ---- declarations ----

    private void Declare(Symbol symbol, Token at)
    {
        if (_scope.Names.TryGetValue(symbol.Name, out Symbol? old))
        {
            _bag.Error(at, $"'{symbol.Name}' is already declared in line {old.Line}{(old.File == at.File ? "" : " of " + old.File)}");
        }
        _scope.Names[symbol.Name] = symbol;
    }

    private void ParseTopLevel()
    {
        if (Accept(";"))
        {
            return;
        }
        if (At("asm"))
        {
            _unit.Assembly.Add(ParseAsmText());
            return;
        }
        Specifiers specifiers = ParseSpecifiers();
        if (Accept(";"))
        {
            return;
        }
        while (true)
        {
            _isConst = specifiers.IsConst;
            (Token? at, CType type, List<(Token At, Parameter Parameter)>? parameters) = ParseDeclarator(specifiers.Type);
            if (at is null)
            {
                throw Fail($"a name was expected, found {Describe(_token)}");
            }
            string name = at.Text;
            if (specifiers.IsTypedef)
            {
                DeclareTypedef(at, name, type);
            }
            else if (type.Kind == TypeKind.Function)
            {
                Symbol symbol = DeclareFunction(at, name, type, specifiers);
                if (At("{"))
                {
                    if (parameters is null)
                    {
                        throw Fail($"the parameters of '{name}' must be written out where its body is");
                    }
                    ParseFunctionBody(at, symbol, type, parameters);
                    return;
                }
                if (AtType())
                {
                    throw Fail("write the parameter types inside the parentheses: int f(int a, char *b)");
                }
            }
            else
            {
                DeclareGlobal(at, name, type, specifiers);
            }
            if (!Accept(","))
            {
                break;
            }
        }
        Expect(";", "after the declaration");
    }

    private void DeclareTypedef(Token at, string name, CType type)
    {
        if (_scope.Names.TryGetValue(name, out Symbol? old) && old.Kind == SymbolKind.Typedef && old.Type.SameAs(type))
        {
            return;
        }
        Declare(new Symbol { Name = name, Kind = SymbolKind.Typedef, Type = type, File = at.File, Line = at.Line }, at);
    }

    private Symbol DeclareFunction(Token at, string name, CType type, Specifiers specifiers)
    {
        if (_global.Names.TryGetValue(name, out Symbol? old))
        {
            if (old.Kind == SymbolKind.Function && old.Type.SameAs(type))
            {
                if (old.Type.OpenParameters && !type.OpenParameters)
                {
                    old.Type = type;
                }
                return old;
            }
            _bag.Error(at, old.Kind == SymbolKind.Function
                ? $"'{name}' was declared in line {old.Line}{(old.File == at.File ? "" : " of " + old.File)} as '{old.Type.Declare(name)}', now as '{type.Declare(name)}'"
                : $"'{name}' is already declared in line {old.Line}");
        }
        Symbol symbol = new()
        {
            Name = name,
            Kind = SymbolKind.Function,
            Type = type,
            File = at.File,
            Line = at.Line,
            IsStatic = specifiers.IsStatic,
            Label = specifiers.IsStatic ? PrivateLabel(name) : name,
        };
        _global.Names[name] = symbol;
        _unit.Symbols.Add(symbol);
        return symbol;
    }

    private void DeclareGlobal(Token at, string name, CType type, Specifiers specifiers)
    {
        if (type.Kind == TypeKind.Void)
        {
            _bag.Error(at, $"a variable cannot be void");
            type = CType.Int;
        }
        Symbol symbol;
        if (_global.Names.TryGetValue(name, out Symbol? old))
        {
            if (old.Kind != SymbolKind.Global || !old.Type.SameAs(type))
            {
                _bag.Error(at, $"'{name}' is already declared in line {old.Line}{(old.File == at.File ? "" : " of " + old.File)}{(old.Kind == SymbolKind.Global ? $" as '{old.Type}'" : "")}");
                return;
            }
            symbol = old;
            symbol.IsConstant &= _isConst;
            if (old.Type.Kind == TypeKind.Array && old.Type.Length < 0)
            {
                old.Type = type;
            }
        }
        else
        {
            symbol = new Symbol
            {
                Name = name,
                Kind = SymbolKind.Global,
                Type = type,
                File = at.File,
                Line = at.Line,
                IsStatic = specifiers.IsStatic,
                IsConstant = _isConst,
                Label = specifiers.IsStatic ? PrivateLabel(name) : name,
            };
            _global.Names[name] = symbol;
            _unit.Symbols.Add(symbol);
        }
        Initializer? initializer = null;
        if (Accept("="))
        {
            if (symbol.IsDefined && _unit.Variables.Any(v => v.Symbol == symbol && v.Initializer is not null))
            {
                _bag.Error(at, $"'{name}' already has a value from line {symbol.Line}");
            }
            initializer = ParseInitializer(symbol, type, true);
        }
        else if (specifiers.IsExtern)
        {
            return;
        }
        int index = _unit.Variables.FindIndex(v => v.Symbol == symbol);
        if (index < 0)
        {
            _unit.Variables.Add(new GlobalVariable(symbol, initializer));
        }
        else if (initializer is not null)
        {
            _unit.Variables[index] = new GlobalVariable(symbol, initializer);
        }
        symbol.IsDefined = true;
    }

    private Initializer ParseInitializer(Symbol symbol, CType type, bool mustBeConstant)
    {
        Initializer initializer = new();
        Token at = _token;
        if (!type.IsComplete && !(type.Kind == TypeKind.Array && type.Length < 0))
        {
            _bag.Error(at, $"the size of '{symbol.Name}' is not known");
        }
        CType completed = ParseInitializerPart(type, 0, initializer, false);
        symbol.Type = completed;
        if (mustBeConstant)
        {
            foreach (InitializerItem item in initializer.Items)
            {
                if (item.Value is not (NumberExpr or AddressExpr))
                {
                    _bag.Error(item.Value.File, item.Value.Line, "the first value of a global or static variable must be a constant or the address of something fixed");
                    break;
                }
                if (item.Value is AddressExpr && item.Type.Size < 2)
                {
                    _bag.Error(item.Value.File, item.Value.Line, "an address does not fit in one tryte");
                    break;
                }
            }
        }
        return initializer;
    }

    /// <summary>Reads the initialiser of one object at a given offset. Returns its type with the array length filled in.</summary>
    private CType ParseInitializerPart(CType type, int offset, Initializer into, bool nested)
    {
        Enter();
        CType result = ParseInitializerInside(type, offset, into, nested);
        Leave();
        return result;
    }

    private CType ParseInitializerInside(CType type, int offset, Initializer into, bool nested)
    {
        Token at = _token;
        if (type.Kind == TypeKind.Array)
        {
            bool braced = _pendingValue is null && At("{");
            StringExpr? pendingText = _pendingValue as StringExpr;
            bool isText = type.Element!.Size == 1 && type.Element.IsInteger
                && (pendingText is not null
                    || (_pendingValue is null && (_token.Kind == TokenKind.String || (braced && Peek().Kind == TokenKind.String))));
            if (isText)
            {
                if (braced)
                {
                    Advance();
                }
                int[] characters = pendingText?.Characters ?? ParseStringText();
                _pendingValue = null;
                if (braced)
                {
                    Accept(",");
                    Expect("}", "after the text");
                }
                int length = type.Length < 0 ? characters.Length + 1 : type.Length;
                if (characters.Length > length)
                {
                    _bag.Error(at, $"the text has {characters.Length} characters and the array only {length}");
                }
                for (int i = 0; i < Math.Min(length, characters.Length); i++)
                {
                    into.Items.Add(new InitializerItem(offset + i, type.Element, ExpressionBuilder.Number(at, characters[i], type.Element)));
                }
                return CType.ArrayOf(type.Element, length);
            }
            if (!braced && !nested)
            {
                throw Fail("an array needs its values in braces { }");
            }
            if (braced)
            {
                Advance();
            }
            int count = 0;
            while (braced ? !At("}") : count < type.Length)
            {
                if (type.Length >= 0 && count >= type.Length)
                {
                    _bag.Error(_token, $"too many values: the array has {type.Length} element{(type.Length == 1 ? "" : "s")}");
                    throw new SyntaxError();
                }
                ParseInitializerPart(type.Element, offset + (count * type.Element.Size), into, true);
                count++;
                if (!ContinueList(braced, type.Length >= 0 && count >= type.Length))
                {
                    break;
                }
            }
            if (braced)
            {
                Expect("}", "at the end of the values");
            }
            return type.Length < 0 ? CType.ArrayOf(type.Element, count) : type;
        }
        if (type.Kind == TypeKind.Struct)
        {
            bool braced = _pendingValue is null && At("{");
            if (!braced)
            {
                Expr value = _pendingValue ?? ParseAssignment();
                _pendingValue = null;
                if (value.Type.Kind == TypeKind.Struct)
                {
                    into.Items.Add(new InitializerItem(offset, type, _build.ConvertFor(at, type, value, "initialiser")));
                    return type;
                }
                if (!nested)
                {
                    _bag.Error(at, "a struct needs its values in braces { }");
                    return type;
                }
                _pendingValue = value;
            }
            else
            {
                Advance();
            }
            List<Field> fields = type.Struct!.Fields ?? [];
            int limit = type.Struct.IsUnion ? Math.Min(1, fields.Count) : fields.Count;
            int index = 0;
            while (braced ? !At("}") : index < limit)
            {
                if (index >= limit)
                {
                    _bag.Error(_token, $"too many values for '{type}'");
                    throw new SyntaxError();
                }
                ParseInitializerPart(fields[index].Type, offset + fields[index].Offset, into, true);
                index++;
                if (!ContinueList(braced, index >= limit))
                {
                    break;
                }
            }
            if (braced)
            {
                Expect("}", "at the end of the values");
            }
            return type;
        }
        if (_pendingValue is null && Accept("{"))
        {
            ParseInitializerPart(type, offset, into, true);
            Accept(",");
            Expect("}", "after the value");
            return type;
        }
        if (_pendingValue is null && (At(".") || At("[")))
        {
            throw Fail("designated initialisers are not part of Tern C; list the values in order");
        }
        Expr scalar = _pendingValue ?? ParseAssignment();
        _pendingValue = null;
        into.Items.Add(new InitializerItem(offset, type, _build.ConvertFor(at, type, scalar, "initialiser")));
        return type;
    }

    /// <summary>
    /// Handles the comma between values. A list without its own braces must leave the comma behind its last value to
    /// the list around it.
    /// </summary>
    private bool ContinueList(bool braced, bool full)
    {
        if (!At(","))
        {
            return false;
        }
        if (braced)
        {
            Advance();
            return true;
        }
        if (full || Peek().Is("}"))
        {
            return false;
        }
        Advance();
        return true;
    }

    private void ParseFunctionBody(Token at, Symbol symbol, CType type, List<(Token At, Parameter Parameter)> parameters)
    {
        if (symbol.IsDefined)
        {
            _bag.Error(at, $"function '{symbol.Name}' is defined twice");
        }
        symbol.IsDefined = true;
        _function = symbol;
        _locals = [];
        _statics = [];
        _hasAssembly = false;
        _usesVaStart = false;
        _loops = 0;
        _breakable = 0;
        _switches.Clear();
        _gotos.Clear();
        _gotoLabels.Clear();
        _scope = new Scope(_global);
        List<Symbol> arguments = [];
        for (int i = 0; i < parameters.Count; i++)
        {
            (Token parameterAt, Parameter parameter) = parameters[i];
            Symbol argument = new()
            {
                Name = parameter.Name ?? "",
                Kind = SymbolKind.Parameter,
                Type = parameter.Type,
                File = parameterAt.File,
                Line = parameterAt.Line,
                Index = i,
            };
            if (parameter.Name is null)
            {
                _bag.Error(parameterAt, $"parameter {i + 1} of '{symbol.Name}' needs a name");
            }
            else
            {
                Declare(argument, parameterAt);
            }
            arguments.Add(argument);
        }
        _uncheckedFunction = _bounds is not null && _bounds.TakeFunction(_next - 1);
        BoundsOff += _uncheckedFunction ? 1 : 0;
        BlockStmt body = ParseBlock(false);
        _uncheckedFunction = false;
        int endLine = _tokens[_next - 2].Line;
        foreach (KeyValuePair<string, Token> item in _gotos)
        {
            if (!_gotoLabels.Contains(item.Key))
            {
                _bag.Error(item.Value, $"goto to '{item.Key}', but there is no such label in this function");
            }
        }
        foreach (Symbol local in _locals)
        {
            if (!local.IsUsed)
            {
                _bag.Warn(local.File, local.Line, $"variable '{local.Name}' is never used");
            }
        }
        if (type.Element!.Kind != TypeKind.Void && symbol.Name != "main" && !_hasAssembly && CanReachEnd(body))
        {
            _bag.Warn(body.File, endLine, $"function '{symbol.Name}' can end without return and a value");
        }
        _unit.Functions.Add(new FunctionDefinition
        {
            Symbol = symbol,
            Parameters = arguments,
            Body = body,
            Locals = _locals,
            Statics = _statics,
            HasAssembly = _hasAssembly,
            TakesVariableArguments = _usesVaStart,
            EndLine = endLine,
        });
        _scope = _global;
        _function = null;
    }

    /// <summary>A rough check of whether control can fall out of a statement, for the missing-return warning.</summary>
    private static bool CanReachEnd(Stmt? statement)
    {
        // Else-if chains can be long, so they are followed without nesting.
        while (statement is IfStmt { Else: not null } link)
        {
            if (CanReachEnd(link.Then))
            {
                return true;
            }
            statement = link.Else;
        }
        switch (statement)
        {
            case null:
                return true;
            case ReturnStmt or GotoStmt or BreakStmt or ContinueStmt:
                return false;
            case BlockStmt block:
            {
                bool reachable = true;
                foreach (Stmt inner in block.Body)
                {
                    if (inner is LabelStmt or CaseStmt)
                    {
                        reachable = true;
                    }
                    if (reachable)
                    {
                        reachable = CanReachEnd(inner);
                    }
                }
                return reachable;
            }
            case IfStmt choice:
                return CanReachEnd(choice.Then) || CanReachEnd(choice.Else);
            case BranchStmt branch:
                return CanReachEnd(branch.Negative) || CanReachEnd(branch.Zero) || CanReachEnd(branch.Positive);
            case LoopStmt loop:
                return loop.Condition is not (null or NumberExpr { Value: not 0 }) || HasBreak(loop.Body);
            case SwitchStmt choice:
                return choice.Cases.All(item => item.Value is not null) || HasBreak(choice.Body) || CanReachEnd(choice.Body);
            case ExprStmt { Expression: CallExpr { Function: AddressExpr { Function.Name: "exit" or "sys_exit" or "abort" or "panic" } } }:
                return false;
            default:
                return true;
        }
    }

    private static bool HasBreak(Stmt? statement)
    {
        while (statement is IfStmt { Else: not null } link)
        {
            if (HasBreak(link.Then))
            {
                return true;
            }
            statement = link.Else;
        }
        return statement switch
        {
            BreakStmt => true,
            BlockStmt block => block.Body.Any(HasBreak),
            IfStmt choice => HasBreak(choice.Then) || HasBreak(choice.Else),
            BranchStmt branch => HasBreak(branch.Negative) || HasBreak(branch.Zero) || HasBreak(branch.Positive),
            _ => false,
        };
    }
}
