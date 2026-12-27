namespace TernarySim.Toolchain.C;

internal enum TypeKind : byte
{
    Void,
    Char,
    Trit,
    Int,
    Float,
    Pointer,
    Array,
    Struct,
    Function,
}

internal sealed record Field(string Name, CType Type, int Offset);

internal sealed class StructInfo
{
    public required string Name { get; init; }

    public required bool IsUnion { get; init; }

    /// <summary>Null until the body has been seen.</summary>
    public List<Field>? Fields { get; set; }

    public int Size { get; set; }

    public Field? Find(string name)
    {
        return Find(name, []);
    }

    /// <param name="name">The member.</param>
    /// <param name="seen">Unnamed structs already searched: the same one can be inside in many places.</param>
    private Field? Find(string name, HashSet<StructInfo> seen)
    {
        Limits.CheckStack();
        if (Fields is null || !seen.Add(this))
        {
            return null;
        }
        foreach (Field field in Fields)
        {
            if (field.Name == name)
            {
                return field;
            }
            // Members of an unnamed struct or union inside this one are reachable directly.
            if (field.Name.Length == 0 && field.Type.Struct?.Find(name, seen) is { } inner)
            {
                return new Field(name, inner.Type, field.Offset + inner.Offset);
            }
        }
        return null;
    }
}

internal sealed record Parameter(string? Name, CType Type);

/// <summary>A C type. Types are compared by structure, except structs, which are compared by identity.</summary>
internal sealed class CType
{
    public static readonly CType Void = new(TypeKind.Void, 1);
    public static readonly CType Char = new(TypeKind.Char, 1);
    public static readonly CType Trit = new(TypeKind.Trit, 1);
    public static readonly CType Int = new(TypeKind.Int, 2);
    public static readonly CType Float = new(TypeKind.Float, 2);
    public static readonly CType CharPointer = PointerTo(Char);
    public static readonly CType VoidPointer = PointerTo(Void);
    public static readonly CType IntPointer = PointerTo(Int);

    private readonly int _size;

    private CType(TypeKind kind, int size)
    {
        Kind = kind;
        _size = size;
    }

    /// <summary>
    /// How many types this one is written with; a struct counts as one. The parser keeps it small, because comparing
    /// and printing go through all of them.
    /// </summary>
    public int Parts { get; private init; } = 1;

    public TypeKind Kind { get; }

    /// <summary>What a pointer points to, the element of an array or the result of a function.</summary>
    public CType? Element { get; private init; }

    /// <summary>Number of array elements; -1 while unknown.</summary>
    public int Length { get; private init; }

    public StructInfo? Struct { get; private init; }

    public IReadOnlyList<Parameter> Parameters { get; private init; } = [];

    public bool Variadic { get; private init; }

    /// <summary>Declared with (): any arguments are accepted.</summary>
    public bool OpenParameters { get; private init; }

    /// <summary>Every read and write must happen exactly as written.</summary>
    public bool Volatile { get; private init; }

    public int Size
    {
        get
        {
            return Kind switch
            {
                TypeKind.Array => Length < 0 ? 0 : Length * Element!.Size,
                TypeKind.Struct => Struct!.Size,
                _ => _size,
            };
        }
    }

    public bool IsComplete
    {
        get
        {
            return Kind switch
            {
                TypeKind.Void => false,
                TypeKind.Function => false,
                TypeKind.Array => Length >= 0 && Element!.IsComplete,
                TypeKind.Struct => Struct!.Fields is not null,
                _ => true,
            };
        }
    }

    public bool IsInteger => Kind is TypeKind.Char or TypeKind.Trit or TypeKind.Int;

    public bool IsFloat => Kind == TypeKind.Float;

    public bool IsScalar => IsInteger || Kind is TypeKind.Float or TypeKind.Pointer;

    public bool IsPointer => Kind == TypeKind.Pointer;

    public static CType PointerTo(CType target)
    {
        return new CType(TypeKind.Pointer, 2) { Element = target, Parts = Sum(target, []) };
    }

    public static CType ArrayOf(CType element, int length)
    {
        return new CType(TypeKind.Array, 0) { Element = element, Length = length, Volatile = element.Volatile, Parts = Sum(element, []) };
    }

    public static CType ForStruct(StructInfo info)
    {
        return new CType(TypeKind.Struct, 0) { Struct = info };
    }

    public static CType Function(CType result, IReadOnlyList<Parameter> parameters, bool variadic, bool open)
    {
        return new CType(TypeKind.Function, 0)
        {
            Element = result,
            Parameters = parameters,
            Variadic = variadic,
            OpenParameters = open,
            Parts = Sum(result, parameters),
        };
    }

    /// <summary>Stops growing at a number above every limit, so that it cannot run over.</summary>
    private static int Sum(CType element, IReadOnlyList<Parameter> parameters)
    {
        long sum = 1L + element.Parts;
        foreach (Parameter parameter in parameters)
        {
            sum += parameter.Type.Parts;
        }
        return (int)Math.Min(sum, int.MaxValue);
    }

    public CType AsVolatile()
    {
        if (Volatile || Kind is TypeKind.Function or TypeKind.Void)
        {
            return this;
        }
        return new CType(Kind, _size)
        {
            Element = Kind == TypeKind.Array ? Element!.AsVolatile() : Element,
            Length = Length,
            Struct = Struct,
            Parameters = Parameters,
            Variadic = Variadic,
            OpenParameters = OpenParameters,
            Volatile = true,
            Parts = Parts,
        };
    }

    /// <summary>The same type, and what it points to is volatile in the same places.</summary>
    public bool IsIdenticalTo(CType other)
    {
        if (!SameAs(other))
        {
            return false;
        }
        CType? mine = Element;
        CType? theirs = other.Element;
        while (mine is not null && theirs is not null)
        {
            if (mine.Volatile != theirs.Volatile)
            {
                return false;
            }
            mine = mine.Element;
            theirs = theirs.Element;
        }
        return true;
    }

    /// <summary>Compatible types; volatile makes no difference.</summary>
    public bool SameAs(CType other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }
        if (Kind != other.Kind)
        {
            return false;
        }
        switch (Kind)
        {
            case TypeKind.Pointer:
                return Element!.SameAs(other.Element!);
            case TypeKind.Array:
                return (Length == other.Length || Length < 0 || other.Length < 0) && Element!.SameAs(other.Element!);
            case TypeKind.Struct:
                return ReferenceEquals(Struct, other.Struct);
            case TypeKind.Function:
                if (!Element!.SameAs(other.Element!))
                {
                    return false;
                }
                if (OpenParameters || other.OpenParameters)
                {
                    return true;
                }
                if (Parameters.Count != other.Parameters.Count || Variadic != other.Variadic)
                {
                    return false;
                }
                for (int i = 0; i < Parameters.Count; i++)
                {
                    if (!Parameters[i].Type.SameAs(other.Parameters[i].Type))
                    {
                        return false;
                    }
                }
                return true;
            default:
                return true;
        }
    }

    public override string ToString()
    {
        return Declare("");
    }

    /// <summary>The C declaration of a name with this type, for messages.</summary>
    public string Declare(string name)
    {
        switch (Kind)
        {
            case TypeKind.Pointer:
                return Element!.Kind is TypeKind.Array or TypeKind.Function
                    ? Element.Declare("(*" + name + ")")
                    : Element.Declare("*" + name);
            case TypeKind.Array:
                return Element!.Declare(name + "[" + (Length < 0 ? "" : Length.ToString()) + "]");
            case TypeKind.Function:
                return Element!.Declare(name + "(" + string.Join(", ", Parameters.Select(p => p.Type.ToString())) + (Variadic ? ", ..." : "") + ")");
            default:
            {
                string text = Kind switch
                {
                    TypeKind.Void => "void",
                    TypeKind.Char => "char",
                    TypeKind.Trit => "trit",
                    TypeKind.Int => "int",
                    TypeKind.Float => "float",
                    _ => (Struct!.IsUnion ? "union " : "struct ") + (Struct.Name.Length == 0 ? "(unnamed)" : Struct.Name),
                };
                return name.Length == 0 ? text : text + " " + name;
            }
        }
    }
}
