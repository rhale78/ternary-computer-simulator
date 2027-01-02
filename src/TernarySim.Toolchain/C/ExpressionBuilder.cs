using TernarySim.Core;

namespace TernarySim.Toolchain.C;

/// <summary>
/// Phase 4: meaning. The parser calls this for every operator it recognises. It checks types, inserts conversions,
/// scales pointer arithmetic and works out constant expressions on the spot, so the tree it returns is fully typed.
/// </summary>
internal sealed class ExpressionBuilder(DiagnosticBag bag, TranslationUnit unit, string unitName)
{
    private readonly Dictionary<string, string> _strings = [];
    private readonly Dictionary<string, Symbol> _runtime = [];

    /// <summary>Constant indexes that are too large, until it is clear that no &amp; belongs to them.</summary>
    private readonly List<(Expr Place, Token At, int Index, int Count)> _wrong = [];

    /// <summary>The index check made last, and the element it belongs to.</summary>
    private CheckExpr? _check;
    private Expr? _checked;

    // ---- leaves ----

    public static NumberExpr Number(Token at, int value, CType? type = null)
    {
        return new NumberExpr { Type = type ?? CType.Int, File = at.File, Line = at.Line, Value = value };
    }

    public static Expr String(Token at, int[] characters)
    {
        return new StringExpr
        {
            Type = CType.ArrayOf(CType.Char, characters.Length + 1),
            File = at.File,
            Line = at.Line,
            Characters = characters,
        };
    }

    public Expr Variable(Token at, Symbol symbol)
    {
        symbol.IsUsed = true;
        if (symbol.Kind == SymbolKind.EnumConstant)
        {
            return Number(at, symbol.Value);
        }
        if (symbol.Kind == SymbolKind.Function)
        {
            return new AddressExpr { Type = symbol.Type, File = at.File, Line = at.Line, Label = symbol.Label, Function = symbol };
        }
        return new VariableExpr { Type = symbol.Type, File = at.File, Line = at.Line, Symbol = symbol };
    }

    /// <summary>Stores a literal once per file and returns its label.</summary>
    public string InternString(int[] characters)
    {
        string key = string.Join(',', characters);
        if (!_strings.TryGetValue(key, out string? label))
        {
            label = $"__str_{unitName}_{_strings.Count + 1}";
            _strings[key] = label;
            unit.Strings.Add(new StringLiteral(label, characters));
        }
        return label;
    }

    // ---- conversions ----

    /// <summary>Arrays become pointers to their first element and functions become pointers to themselves.</summary>
    public Expr Decay(Expr e)
    {
        if (e is StringExpr text)
        {
            return new AddressExpr { Type = CType.CharPointer, File = e.File, Line = e.Line, Label = InternString(text.Characters) };
        }
        if (e.Type.Kind == TypeKind.Array)
        {
            return AddressTo(e, CType.PointerTo(e.Type.Element!));
        }
        if (e.Type.Kind == TypeKind.Function)
        {
            CType pointer = CType.PointerTo(e.Type);
            return e switch
            {
                AddressExpr f => new AddressExpr { Type = pointer, File = f.File, Line = f.Line, Label = f.Label, Offset = f.Offset, Function = f.Function },
                DerefExpr d => d.Pointer,
                _ => e,
            };
        }
        return e;
    }

    private static Expr AddressTo(Expr target, CType type)
    {
        int offset = 0;
        Expr place = target;
        while (place is MemberExpr member)
        {
            offset += member.Offset;
            place = member.Base;
        }
        if (place is VariableExpr { Symbol.Kind: SymbolKind.Global } variable)
        {
            return new AddressExpr { Type = type, File = target.File, Line = target.Line, Label = variable.Symbol.Label, Offset = offset };
        }
        if (place is DerefExpr { Pointer: AddressExpr address })
        {
            return new AddressExpr { Type = type, File = target.File, Line = target.Line, Label = address.Label, Offset = address.Offset + offset };
        }
        if (place is DerefExpr { Pointer: NumberExpr number })
        {
            return new NumberExpr { Type = type, File = target.File, Line = target.Line, Value = T3.Wrap18((long)number.Value + offset) };
        }
        if (place is DerefExpr deref && offset == 0)
        {
            return Retype(deref.Pointer, type);
        }
        if (place is VariableExpr local)
        {
            local.Symbol.AddressTaken = true;
        }
        return new AddressOfExpr { Type = type, File = target.File, Line = target.Line, Target = target, HasEffect = target.HasEffect };
    }

    /// <summary>The same value under another type. Only used where no trits change.</summary>
    public static Expr Retype(Expr e, CType type)
    {
        if (e.Type.IsIdenticalTo(type))
        {
            return e;
        }
        return e switch
        {
            NumberExpr n => new NumberExpr { Type = type, File = e.File, Line = e.Line, Value = n.Value },
            AddressExpr a => new AddressExpr { Type = type, File = e.File, Line = e.Line, Label = a.Label, Offset = a.Offset, Function = a.Function },
            _ => new CommaExpr { Type = type, File = e.File, Line = e.Line, First = NothingAt(e), Second = e, HasEffect = e.HasEffect },
        };
    }

    private static NumberExpr NothingAt(Expr e)
    {
        return new NumberExpr { Type = CType.Void, File = e.File, Line = e.Line, Value = 0 };
    }

    private static int NarrowValue(int value, CType type)
    {
        return type.Kind switch
        {
            TypeKind.Char => T3.Lo(value),
            TypeKind.Trit => T3.GetTrit(value, 0),
            _ => value,
        };
    }

    /// <summary>Converts a scalar to another scalar type, dropping trits when the target is smaller. Float and pointers do not mix.</summary>
    private Expr ConvertScalar(Expr e, CType type)
    {
        if (type.IsFloat && !e.Type.IsFloat)
        {
            return e is NumberExpr whole
                ? new NumberExpr { Type = type, File = e.File, Line = e.Line, Value = TernaryFloat.FromInt(whole.Value) }
                : Runtime(e.File, e.Line, "__ffrom", type, e);
        }
        if (e.Type.IsFloat && !type.IsFloat)
        {
            e = e is NumberExpr real
                ? new NumberExpr { Type = CType.Int, File = e.File, Line = e.Line, Value = TernaryFloat.ToInt(real.Value) }
                : Runtime(e.File, e.Line, "__fint", CType.Int, e);
        }
        bool narrows = (type.Kind == TypeKind.Char && e.Type.Kind is not (TypeKind.Char or TypeKind.Trit))
            || (type.Kind == TypeKind.Trit && e.Type.Kind != TypeKind.Trit);
        if (!narrows)
        {
            return Retype(e, type);
        }
        if (e is NumberExpr number)
        {
            return new NumberExpr { Type = type, File = e.File, Line = e.Line, Value = NarrowValue(number.Value, type) };
        }
        return new NarrowExpr { Type = type, File = e.File, Line = e.Line, Operand = e, HasEffect = e.HasEffect };
    }

    public Expr Cast(Token at, CType type, Expr e)
    {
        if (type.Kind == TypeKind.Void)
        {
            return Retype(e, CType.Void);
        }
        e = Decay(e);
        if (!type.IsScalar || !e.Type.IsScalar)
        {
            if (type.Kind == TypeKind.Struct && type.SameAs(e.Type))
            {
                return e;
            }
            bag.Error(at, $"cannot convert '{e.Type}' to '{type}'");
            return Number(at, 0, type.IsScalar ? type : CType.Int);
        }
        if ((type.IsFloat && e.Type.IsPointer) || (type.IsPointer && e.Type.IsFloat))
        {
            bag.Error(at, $"cannot convert '{e.Type}' to '{type}'");
            return Number(at, 0, type);
        }
        return ConvertScalar(e, type);
    }

    // ---- floats ----

    /// <summary>
    /// A call of a function in os/lib/float.c. The T18 has no instructions for floats, so every operator on them becomes
    /// such a call. The functions change nothing, so the call has no effect besides its value.
    /// </summary>
    private CallExpr Runtime(string file, int line, string name, CType type, params Expr[] arguments)
    {
        if (!_runtime.TryGetValue(name, out Symbol? symbol))
        {
            symbol = new Symbol
            {
                Name = name,
                Label = name,
                Kind = SymbolKind.Function,
                Type = CType.Function(CType.Int, [], false, true),
                File = file,
                Line = line,
                IsUsed = true,
            };
            _runtime[name] = symbol;
            unit.Symbols.Add(symbol);
        }
        return new CallExpr
        {
            Type = type,
            File = file,
            Line = line,
            Function = new AddressExpr { Type = CType.PointerTo(symbol.Type), File = file, Line = line, Label = name, Function = symbol },
            Arguments = arguments,
            HasEffect = arguments.Any(argument => argument.HasEffect),
        };
    }

    private Expr FloatArithmetic(Token at, BinaryOp kind, string op, Expr left, Expr right)
    {
        if (left.Type.IsPointer || right.Type.IsPointer)
        {
            bag.Error(at, $"'{op}' does not work on '{left.Type}' and '{right.Type}'");
            return Number(at, 0);
        }
        if (kind > BinaryOp.Div)
        {
            bag.Error(at, $"'{op}' needs whole numbers, not '{left.Type}' and '{right.Type}'{(kind == BinaryOp.Mod ? "; fmod(a, b) works on floats" : "")}");
            return Number(at, 0);
        }
        if (kind == BinaryOp.Div && right is NumberExpr { Value: 0 })
        {
            bag.Warn(at, "dividing a float by zero gives the largest number");
        }
        left = ConvertScalar(left, CType.Float);
        right = ConvertScalar(right, CType.Float);
        if (left is NumberExpr a && right is NumberExpr b)
        {
            return Number(at, kind switch
            {
                BinaryOp.Add => TernaryFloat.Add(a.Value, b.Value),
                BinaryOp.Sub => TernaryFloat.Subtract(a.Value, b.Value),
                BinaryOp.Mul => TernaryFloat.Multiply(a.Value, b.Value),
                _ => TernaryFloat.Divide(a.Value, b.Value),
            }, CType.Float);
        }
        string name = kind switch
        {
            BinaryOp.Add => "__fadd",
            BinaryOp.Sub => "__fsub",
            BinaryOp.Mul => "__fmul",
            _ => "__fdiv",
        };
        return Runtime(at.File, at.Line, name, CType.Float, left, right);
    }

    private Expr FloatCompare(Token at, BinaryOp kind, Expr left, Expr right)
    {
        left = ConvertScalar(left, CType.Float);
        right = ConvertScalar(right, CType.Float);
        if (left is NumberExpr a && right is NumberExpr b)
        {
            return Compare(at, kind, Number(at, TernaryFloat.Compare(a.Value, b.Value)), Number(at, 0));
        }
        if (kind is BinaryOp.Eq or BinaryOp.Ne)
        {
            // Every value is written in one way only, so equal floats are equal words.
            return Compare(at, kind, Retype(left, CType.Int), Retype(right, CType.Int));
        }
        return right is NumberExpr { Value: 0 }
            ? Compare(at, kind, SignWord(left), Number(at, 0))
            : Compare(at, kind, Runtime(at.File, at.Line, "__fcmp", CType.Int, left, right), Number(at, 0));
    }

    /// <summary>A whole number with the same sign. Shifting the exponent of a float out leaves its mantissa, which has the sign.</summary>
    public static Expr SignWord(Expr e)
    {
        if (!e.Type.IsFloat)
        {
            return e;
        }
        if (e is NumberExpr number)
        {
            return new NumberExpr { Type = CType.Int, File = e.File, Line = e.Line, Value = TernaryFloat.Sign(number.Value) };
        }
        return new BinaryExpr
        {
            Type = CType.Int,
            File = e.File,
            Line = e.Line,
            Op = BinaryOp.Shl,
            Left = Retype(e, CType.Int),
            Right = new NumberExpr { Type = CType.Int, File = e.File, Line = e.Line, Value = T3.WordTrits - TernaryFloat.MantissaTrits },
            ConstantCount = true,
            HasEffect = e.HasEffect,
        };
    }

    /// <summary>x += y where one of the two is a float: x = (type of x)((float)x + (float)y), with x read and written once.</summary>
    private Expr FloatUpdate(Token at, BinaryOp kind, string op, Expr target, Expr value, bool returnsOld)
    {
        int errors = bag.ErrorCount;
        KnownExpr old = new() { Type = target.Type, File = at.File, Line = at.Line };
        KnownExpr given = new() { Type = value.Type, File = at.File, Line = at.Line };
        Expr result = FloatArithmetic(at, kind, op, old, value is NumberExpr ? value : given);
        if (bag.ErrorCount > errors)
        {
            return Number(at, 0);
        }
        return new UpdateExpr
        {
            Type = target.Type,
            File = at.File,
            Line = at.Line,
            Target = target,
            Op = kind,
            Value = value,
            Old = old,
            Given = given,
            Result = ConvertScalar(result, target.Type),
            ReturnsOld = returnsOld,
            HasEffect = true,
        };
    }

    // ---- conversions as if by assignment ----

    /// <summary>Conversion as if by assignment, with the usual complaints.</summary>
    public Expr ConvertFor(Token at, CType type, Expr e, string what)
    {
        e = Decay(e);
        if (type.Kind == TypeKind.Struct || e.Type.Kind == TypeKind.Struct)
        {
            if (!type.SameAs(e.Type))
            {
                bag.Error(at, $"{what}: '{e.Type}' cannot be converted to '{type}'");
                return Number(at, 0, type.IsScalar ? type : CType.Int);
            }
            return e;
        }
        if (e.Type.Kind == TypeKind.Void)
        {
            bag.Error(at, $"{what}: the expression has no value");
            return Number(at, 0, type.IsScalar ? type : CType.Int);
        }
        if (!type.IsScalar)
        {
            bag.Error(at, $"{what}: cannot give a value to '{type}'");
            return e;
        }
        if ((type.IsFloat && e.Type.IsPointer) || (type.IsPointer && e.Type.IsFloat))
        {
            bag.Error(at, $"{what}: '{e.Type}' cannot be converted to '{type}'");
            return Number(at, 0, type);
        }
        if (type.IsInteger && e is NumberExpr { Type.IsFloat: true } real && TernaryFloat.FromInt(TernaryFloat.ToInt(real.Value)) != real.Value)
        {
            bag.Warn(at, $"{what}: the fraction of this number is cut off; add a cast if that is meant");
        }
        if (type.IsPointer && e.Type.IsPointer)
        {
            CType to = type.Element!;
            CType from = e.Type.Element!;
            if (!to.SameAs(from) && to.Kind != TypeKind.Void && from.Kind != TypeKind.Void)
            {
                bag.Warn(at, $"{what}: '{e.Type}' used as '{type}'; add a cast if that is meant");
            }
        }
        else if (type.IsPointer != e.Type.IsPointer && !(type.IsPointer && e is NumberExpr { Value: 0 }))
        {
            bag.Warn(at, type.IsPointer
                ? $"{what}: a number is used as the pointer '{type}'; add a cast if that is meant"
                : $"{what}: the pointer '{e.Type}' is used as a number; add a cast if that is meant");
        }
        return ConvertScalar(e, type);
    }

    // ---- operators ----

    public Expr Unary(Token at, string op, Expr e)
    {
        switch (op)
        {
            case "&":
                return AddressOf(at, e);
            case "*":
                return Dereference(at, e);
        }
        e = Decay(e);
        if (op == "!")
        {
            if (!RequireScalar(at, e, "!"))
            {
                return Number(at, 0);
            }
            return Compare(at, BinaryOp.Eq, e, Number(at, 0, e.Type));
        }
        if (e.Type.IsFloat)
        {
            if (op == "~")
            {
                bag.Error(at, "unary ~ needs a whole number, not 'float'");
                return Number(at, 0);
            }
            return op == "+" ? e
                : e is NumberExpr real ? Number(at, TernaryFloat.Negate(real.Value), e.Type)
                : Runtime(at.File, at.Line, "__fneg", e.Type, e);
        }
        if (!e.Type.IsInteger)
        {
            bag.Error(at, $"unary {op} needs a number, not '{e.Type}'");
            return Number(at, 0);
        }
        if (op == "+")
        {
            return Retype(e, CType.Int);
        }
        // Inverting every trit is the same as negating, so ~ and - are one operation.
        return Unary(at, UnaryOp.Neg, e);
    }

    public Expr Unary(Token at, UnaryOp op, Expr e)
    {
        e = Decay(e);
        if (!e.Type.IsScalar)
        {
            bag.Error(at, $"a number is needed here, not '{e.Type}'");
            return Number(at, 0);
        }
        if (e is NumberExpr n)
        {
            int value = op switch
            {
                UnaryOp.Neg => -n.Value,
                UnaryOp.Nti => T3.Nti(n.Value),
                _ => T3.Pti(n.Value),
            };
            return Number(at, value);
        }
        return new UnaryExpr { Type = CType.Int, File = at.File, Line = at.Line, Op = op, Operand = e, HasEffect = e.HasEffect };
    }

    public Expr AddressOf(Token at, Expr e)
    {
        AllowBehind(e);
        if (e.Type.Kind == TypeKind.Function)
        {
            return Decay(e);
        }
        if (e is StringExpr text)
        {
            return new AddressExpr { Type = CType.PointerTo(e.Type), File = at.File, Line = at.Line, Label = InternString(text.Characters) };
        }
        if (!IsPlace(e))
        {
            bag.Error(at, "& needs something with an address: a variable, an array element or a member");
            return Number(at, 0, CType.VoidPointer);
        }
        return AddressTo(e, CType.PointerTo(e.Type));
    }

    public Expr Dereference(Token at, Expr e)
    {
        e = Decay(e);
        if (!e.Type.IsPointer)
        {
            bag.Error(at, $"* needs a pointer, not '{e.Type}'");
            return Number(at, 0);
        }
        CType target = e.Type.Element!;
        if (target.Kind == TypeKind.Void)
        {
            bag.Error(at, "a void pointer has no type to read; cast it first, for example *(int *)p");
            return Number(at, 0);
        }
        if (target.Kind == TypeKind.Function)
        {
            return new DerefExpr { Type = target, File = at.File, Line = at.Line, Pointer = e, HasEffect = e.HasEffect };
        }
        if (target.Kind == TypeKind.Struct && !target.IsComplete)
        {
            bag.Error(at, $"'{target}' is declared but its members are not known here");
            return Number(at, 0);
        }
        return new DerefExpr { Type = target, File = at.File, Line = at.Line, Pointer = e, HasEffect = e.HasEffect };
    }

    /// <param name="check">Index checks are on at this place.</param>
    public Expr Index(Token at, Expr array, Expr index, bool check = false)
    {
        if (!check || CountOf(array, index) is not int count)
        {
            return Dereference(at, Binary(at, "+", array, index));
        }
        if (array.Type.Kind != TypeKind.Array)
        {
            (array, index) = (index, array);
        }
        index = Decay(index);
        if (index is NumberExpr number)
        {
            Expr place = Dereference(at, Binary(at, "+", array, index));
            if (number.Value < 0 || number.Value >= count)
            {
                _wrong.Add((place, at, number.Value, count));
            }
            return place;
        }
        if (!index.Type.IsInteger)
        {
            return Dereference(at, Binary(at, "+", array, index));
        }
        // It counts as an effect, so that nobody works it out where the source does not: i < 3 && a[i].
        _check = new CheckExpr { Type = CType.Int, File = at.File, Line = at.Line, Operand = index, Count = count, HasEffect = true };
        return _checked = Dereference(at, Binary(at, "+", array, _check));
    }

    /// <summary>
    /// The number of elements when one of the two is an array whose size is known. An array of 1 at the end of a struct is
    /// the usual way to say "as many as there is memory for", so nothing is known about that one.
    /// </summary>
    private static int? CountOf(Expr array, Expr index)
    {
        Expr e = array.Type.Kind == TypeKind.Array ? array : index;
        if (e.Type is not { Kind: TypeKind.Array, Length: > 0 and int count })
        {
            return null;
        }
        bool isOpen = count == 1 && e is MemberExpr { Base.Type.Struct: { IsUnion: false, Fields: [.., Field last] } } member && last.Offset == member.Offset;
        return isOpen ? null : count;
    }

    /// <summary>&amp;a[n] may name the place right behind the last element.</summary>
    private void AllowBehind(Expr place)
    {
        _wrong.RemoveAll(item => ReferenceEquals(item.Place, place) && item.Index == item.Count);
        if (ReferenceEquals(place, _checked))
        {
            _check!.MayBeBehind = true;
        }
    }

    /// <summary>For sizeof, which works nothing out: takes back the wrong constants found since there were this many.</summary>
    public int WrongIndexes
    {
        get => _wrong.Count;
        set => _wrong.RemoveRange(value, _wrong.Count - value);
    }

    /// <summary>At the end of a statement or declaration, when no &amp; can come any more.</summary>
    public void ReportWrongIndexes()
    {
        foreach ((_, Token at, int index, int count) in _wrong)
        {
            bag.Error(at, $"index {index} is outside of the array: it has {count} element{(count == 1 ? "" : "s")}, 0{(count == 1 ? "" : $" to {count - 1}")}");
        }
        _wrong.Clear();
    }

    public Expr Member(Token at, Expr e, string name, bool throughPointer)
    {
        if (throughPointer)
        {
            e = Decay(e);
            if (!e.Type.IsPointer || e.Type.Element!.Kind != TypeKind.Struct)
            {
                bag.Error(at, e.Type.Kind == TypeKind.Struct
                    ? $"use . instead of ->: this is a struct, not a pointer to one"
                    : $"-> needs a pointer to a struct, not '{e.Type}'");
                return Number(at, 0);
            }
            e = Dereference(at, e);
        }
        if (e.Type.Kind != TypeKind.Struct)
        {
            if (e is not NumberExpr)
            {
                bag.Error(at, e.Type.IsPointer && e.Type.Element!.Kind == TypeKind.Struct
                    ? "use -> instead of .: this is a pointer to a struct"
                    : $". needs a struct, not '{e.Type}'");
            }
            return Number(at, 0);
        }
        Field? field = e.Type.Struct!.Find(name);
        if (field is null)
        {
            bag.Error(at, $"'{e.Type}' has no member '{name}'");
            return Number(at, 0);
        }
        CType type = e.Type.Volatile ? field.Type.AsVolatile() : field.Type;
        return new MemberExpr { Type = type, File = at.File, Line = at.Line, Base = e, Offset = field.Offset, Name = name, HasEffect = e.HasEffect };
    }

    private static bool IsPlace(Expr e)
    {
        while (e is MemberExpr member)
        {
            e = member.Base;
        }
        return e is VariableExpr or DerefExpr;
    }

    private bool RequireScalar(Token at, Expr e, string what)
    {
        if (e.Type.IsScalar)
        {
            return true;
        }
        bag.Error(at, $"{what} needs a number or a pointer, not '{e.Type}'");
        return false;
    }

    /// <summary>A condition: any scalar, compared with zero.</summary>
    public Expr Condition(Token at, Expr e)
    {
        e = Decay(e);
        return RequireScalar(at, e, "a condition") ? e : Number(at, 0);
    }

    public static BinaryOp OpOf(string op)
    {
        return op switch
        {
            "+" => BinaryOp.Add,
            "-" => BinaryOp.Sub,
            "*" => BinaryOp.Mul,
            "/" => BinaryOp.Div,
            "%" => BinaryOp.Mod,
            "&" => BinaryOp.And,
            "|" => BinaryOp.Or,
            "^" => BinaryOp.Xor,
            "@" => BinaryOp.Mask,
            "<<" => BinaryOp.Shl,
            ">>" => BinaryOp.Shr,
            "<=>" => BinaryOp.Compare3,
            "==" => BinaryOp.Eq,
            "!=" => BinaryOp.Ne,
            "<" => BinaryOp.Lt,
            "<=" => BinaryOp.Le,
            ">" => BinaryOp.Gt,
            ">=" => BinaryOp.Ge,
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "No such operator."),
        };
    }

    public Expr Binary(Token at, string op, Expr left, Expr right)
    {
        left = Decay(left);
        right = Decay(right);
        if (!RequireScalar(at, left, op) || !RequireScalar(at, right, op))
        {
            return Number(at, 0);
        }
        BinaryOp kind = OpOf(op);
        if (left.Type.IsFloat || right.Type.IsFloat)
        {
            bool compares = kind >= BinaryOp.Compare3 && !left.Type.IsPointer && !right.Type.IsPointer;
            return compares ? FloatCompare(at, kind, left, right) : FloatArithmetic(at, kind, op, left, right);
        }
        if (kind is BinaryOp.Compare3 or >= BinaryOp.Eq)
        {
            return Compare(at, kind, left, right);
        }
        if (kind == BinaryOp.Add)
        {
            if (right.Type.IsPointer && !left.Type.IsPointer)
            {
                (left, right) = (right, left);
            }
            if (left.Type.IsPointer && !right.Type.IsPointer)
            {
                return Offset(at, kind, left, right);
            }
        }
        if (kind == BinaryOp.Sub && left.Type.IsPointer)
        {
            if (!right.Type.IsPointer)
            {
                return Offset(at, kind, left, right);
            }
            return PointerDifference(at, left, right);
        }
        if (left.Type.IsPointer || right.Type.IsPointer)
        {
            bag.Error(at, $"'{op}' does not work on '{left.Type}' and '{right.Type}'");
            return Number(at, 0);
        }
        return Arithmetic(at, kind, op, left, right);
    }

    public Expr Arithmetic(Token at, BinaryOp kind, string op, Expr left, Expr right)
    {
        if (kind is BinaryOp.Div or BinaryOp.Mod && right is NumberExpr { Value: 0 })
        {
            bag.Error(at, "division by zero");
            return Number(at, 0);
        }
        if (left is NumberExpr a && right is NumberExpr b)
        {
            int value = kind switch
            {
                BinaryOp.Consensus => T3.Consensus(a.Value, b.Value),
                BinaryOp.Dot => T3.Dot(a.Value, b.Value),
                BinaryOp.MulHigh => (int)((((long)a.Value * b.Value) - T3.Wrap18((long)a.Value * b.Value)) / T3.WordMod),
                _ => Folding.Binary(op, a.Value, b.Value),
            };
            return Number(at, value);
        }
        return new BinaryExpr
        {
            Type = CType.Int,
            File = at.File,
            Line = at.Line,
            Op = kind,
            Left = left,
            Right = right,
            ConstantCount = right is NumberExpr,
            HasEffect = left.HasEffect || right.HasEffect,
        };
    }

    private Expr Compare(Token at, BinaryOp kind, Expr left, Expr right)
    {
        if (left.Type.IsPointer != right.Type.IsPointer && left is not NumberExpr { Value: 0 } && right is not NumberExpr { Value: 0 })
        {
            bag.Warn(at, "a pointer is compared with a number; add a cast if that is meant");
        }
        if (left is NumberExpr a && right is NumberExpr b)
        {
            string op = kind switch
            {
                BinaryOp.Compare3 => "<=>",
                BinaryOp.Eq => "==",
                BinaryOp.Ne => "!=",
                BinaryOp.Lt => "<",
                BinaryOp.Le => "<=",
                BinaryOp.Gt => ">",
                _ => ">=",
            };
            return Number(at, Folding.Binary(op, a.Value, b.Value));
        }
        return new BinaryExpr
        {
            Type = kind == BinaryOp.Compare3 ? CType.Trit : CType.Int,
            File = at.File,
            Line = at.Line,
            Op = kind,
            Left = left,
            Right = right,
            HasEffect = left.HasEffect || right.HasEffect,
        };
    }

    private int ElementSize(Token at, CType pointer)
    {
        CType element = pointer.Element!;
        if (element.Kind is TypeKind.Void)
        {
            return 1;
        }
        if (element.Kind == TypeKind.Function || !element.IsComplete || element.Size == 0)
        {
            bag.Error(at, $"cannot step a pointer to '{element}': its size is not known");
            return 1;
        }
        return element.Size;
    }

    private Expr Scale(Token at, Expr index, int size)
    {
        return size == 1 ? Retype(index, CType.Int) : Arithmetic(at, BinaryOp.Mul, "*", index, Number(at, size));
    }

    private Expr Offset(Token at, BinaryOp kind, Expr pointer, Expr index)
    {
        Expr scaled = Scale(at, index, ElementSize(at, pointer.Type));
        if (scaled is NumberExpr n)
        {
            int delta = kind == BinaryOp.Sub ? -n.Value : n.Value;
            if (pointer is AddressExpr address)
            {
                return new AddressExpr
                {
                    Type = pointer.Type,
                    File = at.File,
                    Line = at.Line,
                    Label = address.Label,
                    Offset = address.Offset + delta,
                    Function = address.Function,
                };
            }
            if (pointer is NumberExpr number)
            {
                return Number(at, T3.Wrap18((long)number.Value + delta), pointer.Type);
            }
            if (delta == 0)
            {
                return pointer;
            }
        }
        return new BinaryExpr
        {
            Type = pointer.Type,
            File = at.File,
            Line = at.Line,
            Op = kind,
            Left = pointer,
            Right = scaled,
            HasEffect = pointer.HasEffect || scaled.HasEffect,
        };
    }

    private Expr PointerDifference(Token at, Expr left, Expr right)
    {
        if (!left.Type.Element!.SameAs(right.Type.Element!))
        {
            bag.Warn(at, $"subtracting '{right.Type}' from '{left.Type}'");
        }
        int size = ElementSize(at, left.Type);
        if (left is AddressExpr a && right is AddressExpr b && a.Label == b.Label)
        {
            return Number(at, (a.Offset - b.Offset) / size);
        }
        Expr difference = Arithmetic(at, BinaryOp.Sub, "-", left, right);
        if (size == 1 || difference is NumberExpr)
        {
            return difference is NumberExpr n ? Number(at, n.Value / size) : difference;
        }
        return new BinaryExpr
        {
            Type = CType.Int,
            File = at.File,
            Line = at.Line,
            Op = BinaryOp.Div,
            Left = difference,
            Right = Number(at, size),
            Exact = true,
            HasEffect = difference.HasEffect,
        };
    }

    public Expr Logical(Token at, bool isAnd, Expr left, Expr right)
    {
        left = Condition(at, left);
        right = Condition(at, right);
        if (left is NumberExpr n)
        {
            if ((n.Value != 0) != isAnd)
            {
                return Number(at, isAnd ? 0 : 1);
            }
            return Compare(at, BinaryOp.Ne, right, Number(at, 0, right.Type));
        }
        return new LogicalExpr
        {
            Type = CType.Int,
            File = at.File,
            Line = at.Line,
            IsAnd = isAnd,
            Left = left,
            Right = right,
            HasEffect = left.HasEffect || right.HasEffect,
        };
    }

    /// <summary>The type that all arms of ?: or ?? are converted to.</summary>
    private CType? CommonType(Token at, IReadOnlyList<Expr> arms)
    {
        if (arms.Any(arm => arm.Type.Kind == TypeKind.Void))
        {
            return CType.Void;
        }
        if (arms[0].Type.Kind == TypeKind.Struct)
        {
            if (arms.All(arm => arm.Type.SameAs(arms[0].Type)))
            {
                return arms[0].Type;
            }
        }
        else if (arms.All(arm => arm.Type.IsScalar))
        {
            CType? pointer = null;
            foreach (Expr arm in arms)
            {
                if (arm.Type.IsPointer && (pointer is null || pointer.Element!.Kind == TypeKind.Void))
                {
                    pointer = arm.Type;
                }
            }
            bool anyFloat = arms.Any(arm => arm.Type.IsFloat);
            if (pointer is null)
            {
                return anyFloat ? CType.Float : arms.All(arm => arm.Type.Kind == TypeKind.Trit) ? CType.Trit : CType.Int;
            }
            if (!anyFloat)
            {
                foreach (Expr arm in arms)
                {
                    if (!arm.Type.IsPointer && arm is not NumberExpr { Value: 0 })
                    {
                        bag.Warn(at, "a pointer and a number are mixed in one choice; add a cast if that is meant");
                    }
                }
                return pointer;
            }
        }
        bag.Error(at, $"the choices have types that do not go together: {string.Join(" and ", arms.Select(arm => "'" + arm.Type + "'"))}");
        return null;
    }

    private Expr ConvertArm(Expr arm, CType type)
    {
        return type.IsFloat ? ConvertScalar(arm, type) : Retype(arm, type);
    }

    public Expr Conditional(Token at, Expr condition, Expr yes, Expr no)
    {
        condition = Condition(at, condition);
        yes = Decay(yes);
        no = Decay(no);
        CType? type = CommonType(at, [yes, no]);
        if (type is null)
        {
            return Number(at, 0);
        }
        yes = ConvertArm(yes, type);
        no = ConvertArm(no, type);
        if (condition is NumberExpr n)
        {
            return n.Value != 0 ? yes : no;
        }
        return new ConditionalExpr
        {
            Type = type,
            File = at.File,
            Line = at.Line,
            Condition = condition,
            WhenTrue = yes,
            WhenFalse = no,
            HasEffect = condition.HasEffect || yes.HasEffect || no.HasEffect,
        };
    }

    public Expr Select(Token at, Expr selector, Expr negative, Expr zero, Expr positive)
    {
        selector = SignWord(Condition(at, selector));
        negative = Decay(negative);
        zero = Decay(zero);
        positive = Decay(positive);
        CType? type = CommonType(at, [negative, zero, positive]);
        if (type is null)
        {
            return Number(at, 0);
        }
        negative = ConvertArm(negative, type);
        zero = ConvertArm(zero, type);
        positive = ConvertArm(positive, type);
        if (selector is NumberExpr n)
        {
            return n.Value < 0 ? negative : n.Value > 0 ? positive : zero;
        }
        return new SelectExpr
        {
            Type = type,
            File = at.File,
            Line = at.Line,
            Selector = selector,
            Negative = negative,
            Zero = zero,
            Positive = positive,
            HasEffect = selector.HasEffect || negative.HasEffect || zero.HasEffect || positive.HasEffect,
        };
    }

    private bool RequirePlace(Token at, Expr target, string what)
    {
        if (target.Type.Kind == TypeKind.Array)
        {
            bag.Error(at, $"{what} does not work on a whole array; copy it element by element or with memcpy");
            return false;
        }
        if (!IsPlace(target) || target.Type.Kind == TypeKind.Function)
        {
            if (bag.ErrorCount == 0 || target is not NumberExpr)
            {
                bag.Error(at, $"{what} needs a variable on its left side");
            }
            return false;
        }
        return true;
    }

    public Expr Assign(Token at, Expr target, Expr value)
    {
        if (!RequirePlace(at, target, "="))
        {
            return Number(at, 0);
        }
        Expr converted = ConvertFor(at, target.Type, value, "assignment");
        return new AssignExpr { Type = target.Type, File = at.File, Line = at.Line, Target = target, Value = converted, HasEffect = true };
    }

    /// <summary>Compound assignment and ++ and --. The operator text comes without the =.</summary>
    public Expr Update(Token at, string op, Expr target, Expr value, bool returnsOld)
    {
        if (!RequirePlace(at, target, op + (returnsOld ? op : "=")))
        {
            return Number(at, 0);
        }
        value = Decay(value);
        if (!RequireScalar(at, target, op) || !RequireScalar(at, value, op))
        {
            return Number(at, 0);
        }
        BinaryOp kind = OpOf(op);
        if (!target.Type.IsPointer && (target.Type.IsFloat || value.Type.IsFloat))
        {
            return FloatUpdate(at, kind, op, target, value, returnsOld);
        }
        if (target.Type.IsPointer)
        {
            if (kind is not (BinaryOp.Add or BinaryOp.Sub) || value.Type.IsPointer || value.Type.IsFloat)
            {
                bag.Error(at, $"'{op}=' does not work on a pointer");
                return Number(at, 0);
            }
            value = Scale(at, value, ElementSize(at, target.Type));
        }
        else if (value.Type.IsPointer)
        {
            bag.Error(at, $"'{op}=' cannot use the pointer '{value.Type}' as a number");
            return Number(at, 0);
        }
        if (kind is BinaryOp.Div or BinaryOp.Mod && value is NumberExpr { Value: 0 })
        {
            bag.Error(at, "division by zero");
            return Number(at, 0);
        }
        return new UpdateExpr
        {
            Type = target.Type,
            File = at.File,
            Line = at.Line,
            Target = target,
            Op = kind,
            Value = value,
            ConstantCount = value is NumberExpr,
            ReturnsOld = returnsOld,
            HasEffect = true,
        };
    }

    public Expr Comma(Token at, Expr first, Expr second)
    {
        second = Decay(second);
        return new CommaExpr
        {
            Type = second.Type,
            File = at.File,
            Line = at.Line,
            First = first,
            Second = second,
            HasEffect = first.HasEffect || second.HasEffect,
        };
    }

    public Expr Call(Token at, Expr function, List<Expr> arguments)
    {
        CType type = function.Type;
        if (type.IsPointer && type.Element!.Kind == TypeKind.Function)
        {
            type = type.Element;
        }
        if (type.Kind != TypeKind.Function)
        {
            bag.Error(at, $"this is not a function but '{function.Type}'");
            return Number(at, 0);
        }
        string name = (function as AddressExpr)?.Function?.Name ?? "the function";
        int wanted = type.Parameters.Count;
        if (!type.OpenParameters && (arguments.Count < wanted || (arguments.Count > wanted && !type.Variadic)))
        {
            bag.Error(at, $"{name} takes {(type.Variadic ? "at least " : "")}{wanted} argument{(wanted == 1 ? "" : "s")}, not {arguments.Count}");
        }
        List<Expr> converted = new(arguments.Count);
        for (int i = 0; i < arguments.Count; i++)
        {
            Expr argument = arguments[i];
            if (i < wanted)
            {
                argument = ConvertFor(at, type.Parameters[i].Type, argument, $"argument {i + 1} of {name}");
            }
            else
            {
                argument = Decay(argument);
                if (type.Variadic && argument.Type.IsFloat)
                {
                    // Tells printf that this program needs its part for %f, which it leaves out of all others.
                    argument = Runtime(at.File, at.Line, "__fpass", argument.Type, argument);
                }
            }
            if (!argument.Type.IsScalar)
            {
                bag.Error(at, argument.Type.Kind == TypeKind.Struct
                    ? "structs cannot be passed by value in Tern C; pass a pointer with &"
                    : $"argument {i + 1} of {name} has no value");
                argument = Number(at, 0);
            }
            converted.Add(argument);
        }
        return new CallExpr
        {
            Type = type.Element!,
            File = at.File,
            Line = at.Line,
            Function = Decay(function),
            Arguments = converted,
            HasEffect = true,
        };
    }

    public Expr BuiltinCall(Token at, string name, List<Expr> arguments)
    {
        for (int i = 0; i < arguments.Count; i++)
        {
            arguments[i] = Decay(arguments[i]);
            if (!arguments[i].Type.IsScalar)
            {
                bag.Error(at, $"argument {i + 1} of {name} has no value");
                arguments[i] = Number(at, 0);
            }
        }
        (int least, int most) = name switch
        {
            "__in" or "__nti" or "__pti" => (1, 1),
            "__syscall" => (1, 5),
            _ => (2, 2),
        };
        if (arguments.Count < least || arguments.Count > most)
        {
            bag.Error(at, $"{name} takes {(least == most ? least.ToString() : $"{least} to {most}")} argument{(most == 1 ? "" : "s")}, not {arguments.Count}");
            return Number(at, 0);
        }
        CType word = CType.Int;
        if (name == "__swap")
        {
            if (arguments[0].Type is not { Kind: TypeKind.Pointer, Element: { IsScalar: true, Size: 2 } element })
            {
                bag.Error(at, $"__swap needs the address of a word, such as &lock with int lock, not '{arguments[0].Type}'");
                return Number(at, 0);
            }
            word = element;
        }
        switch (name)
        {
            case "__nti":
                return Unary(at, UnaryOp.Nti, arguments[0]);
            case "__pti":
                return Unary(at, UnaryOp.Pti, arguments[0]);
            case "__cons":
                return Arithmetic(at, BinaryOp.Consensus, "", arguments[0], arguments[1]);
            case "__dot":
                return Arithmetic(at, BinaryOp.Dot, "", arguments[0], arguments[1]);
            case "__mulh":
                return Arithmetic(at, BinaryOp.MulHigh, "", arguments[0], arguments[1]);
            case "__trit" when arguments[1] is NumberExpr:
                return Retype(Binary(at, "@", Binary(at, ">>", Retype(arguments[0], CType.Int), arguments[1]), Number(at, 1)), CType.Trit);
        }
        Builtin which = name switch
        {
            "__in" => Builtin.In,
            "__out" => Builtin.Out,
            "__trit" => Builtin.Trit,
            "__swap" => Builtin.Swap,
            _ => Builtin.SystemCall,
        };
        return new BuiltinExpr
        {
            Type = which == Builtin.Out ? CType.Void : which == Builtin.Trit ? CType.Trit : word,
            File = at.File,
            Line = at.Line,
            Which = which,
            Arguments = arguments,
            HasEffect = which != Builtin.Trit || arguments.Any(argument => argument.HasEffect),
        };
    }
}
