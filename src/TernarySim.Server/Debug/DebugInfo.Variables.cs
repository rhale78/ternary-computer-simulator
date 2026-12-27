using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Toolchain.Debugging;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Server.Debug;

/// <summary>A line of a source file of a program in memory.</summary>
/// <param name="Image">Id of the program.</param>
/// <param name="File">As in its symbol file.</param>
/// <param name="Line">From 1.</param>
public sealed record SourcePlace(string Image, string File, int Line);

/// <summary>
/// Variables by name and type. The symbol file says where each one is at every instruction. Where it does not know, the page says so:
/// it never shows a value that may be wrong.
/// </summary>
public sealed partial class DebugInfo
{
    /// <summary>Calls further down come without their variables.</summary>
    public const int MaxOpenFrames = 30;

    /// <summary>So many parts of an array or struct are read at once.</summary>
    public const int MostParts = 200;

    private const int MostVariables = 150;
    private const int MostCharacters = 120;
    private const int MostTypeLength = 500;

    /// <summary>Trytes of a struct or array that are looked at to see whether anything in it has changed.</summary>
    private const int MostCompared = 20_000;

    Instruction IStackSource.Decode(int address)
    {
        return Decode(address);
    }

    int IStackSource.ReadWord(int address)
    {
        return _computer.Memory.ReadWord(address);
    }

    (int Start, int End)? IStackSource.FunctionAt(int address)
    {
        return At(address)?.FunctionRange(address);
    }

    bool IStackSource.IsProgram(int address)
    {
        return At(address) is not null;
    }

    private IEnumerable<StackFrame> Frames()
    {
        CpuState cpu = _computer.Cpu;
        return new StackWalker(this).Walk(cpu.Pc, (Reg register) => cpu.Registers[(int)register + 4]);
    }

    // ---- frames ----

    private VariableDto[]? VariablesOf(StackFrame frame)
    {
        ProgramImage? image = At(frame.Lookup);
        if (image?.Symbols?.Debug.At(frame.Lookup - image.Base) is not { } function)
        {
            return null;
        }
        int? line = image.LineAt(frame.Lookup)?.Line;
        // A name of an inner block hides the same name outside of it.
        return function.Variables.Where((VariableRecord v) => v.Name != "-" && v.IsVisibleIn(line) && Innermost(function, v.Name, line) == v)
            .Take(MostVariables).Select((VariableRecord v) => Place(image, frame, v).Describe(v.Name)).ToArray();
    }

    private static VariableRecord? Innermost(FunctionRecord function, string name, int? line)
    {
        return function.Variables.LastOrDefault((VariableRecord v) => v.Name == name && v.IsVisibleIn(line));
    }

    private TypedPlace Place(ProgramImage image, StackFrame frame, VariableRecord variable)
    {
        VariablePlace place = variable.PlaceAt(frame.Lookup - image.Base);
        (int? address, int? value) = frame.Locate(place, (string name) => image.Symbols!.Find(name) + image.Base);
        bool isKnown = address is not null || value is not null;
        string state = place.Kind == StorageKind.Unset ? "unset" : isKnown ? "known" : place.Kind == StorageKind.Register ? "lost" : "nowhere";
        bool isNow = frame.Lookup == _computer.Cpu.Pc && place.Kind == StorageKind.Register;
        string role = variable.IsParameter ? "parameter" : place.Kind == StorageKind.Static ? "static" : "local";
        return new TypedPlace(this, image, variable.Name, variable.Type, address, value, role, state, isNow ? ((Reg)place.Value).ToString() : null);
    }

    // ---- parts ----

    /// <summary>The elements of an array, the members of a struct, or what a pointer points to.</summary>
    /// <param name="id">The program that knows the type.</param>
    /// <param name="type">Its code.</param>
    /// <param name="address">Where the array or struct is; for a pointer its value.</param>
    /// <param name="from">The first part.</param>
    /// <param name="count">How many at most.</param>
    public PartsDto Open(string id, string type, int address, int from, int count)
    {
        if (Find(id) is not { Symbols: not null } image || type.Length > MostTypeLength)
        {
            return new PartsDto([], 0);
        }
        TypedPlace whole = new TypedPlace(this, image, "", type, address, null, "part", "known", null);
        if (type.StartsWith('*'))
        {
            whole = whole with { Type = type[1..], Name = "*" };
            if (!whole.IsStruct)
            {
                return whole.Size == 0 ? new PartsDto([], 0) : new PartsDto([whole.Describe("*")], 1);
            }
        }
        int total = whole.Parts;
        from = Math.Clamp(from, 0, total);
        return new PartsDto(Enumerable.Range(from, Math.Min(Math.Clamp(count, 0, MostParts), total - from)).Select(whole.Part).ToArray(), total);
    }

    // ---- names ----

    /// <summary>The value of an expression in which names are variables.</summary>
    /// <param name="expression">For example total * 2, p->next or v[i].</param>
    /// <param name="line">Whose variables are meant; null for the function that runs now.</param>
    public EvaluateResult Watch(string expression, SourcePlace? line)
    {
        try
        {
            Func<string, bool, ITypedPlace?> places = line is null ? NamesNow() : NamesIn(line);
            ConditionExpression parsed = ConditionExpression.ParseTyped(expression, (string name) => FindSymbol(name), places, _computer);
            if (parsed.Place is TypedPlace place)
            {
                return new EvaluateResult(place.IsScalar ? place.Value : null, null, place.Describe(expression.Trim()));
            }
            return new EvaluateResult(parsed.Evaluate(_computer), null);
        }
        catch (FormatException e)
        {
            return new EvaluateResult(null, e.Message);
        }
    }

    private Func<string, bool, ITypedPlace?> NamesNow()
    {
        StackFrame? frame = Frames().FirstOrDefault();
        ProgramImage? image = frame is null ? null : At(frame.Lookup);
        FunctionRecord? function = image?.Symbols?.Debug.At(frame!.Lookup - image.Base);
        int? line = image?.LineAt(frame!.Lookup)?.Line;
        return (string name, bool onlyLocal) =>
        {
            if (function is not null && Innermost(function, name, line) is { } variable)
            {
                return Place(image!, frame!, variable);
            }
            return onlyLocal ? null : Global(name, null);
        };
    }

    private Func<string, bool, ITypedPlace?> NamesIn(SourcePlace place)
    {
        ProgramImage image = Find(place.Image) ?? throw new FormatException("This program is not in memory any more.");
        FunctionRecord? function = FunctionOf(image, place);
        // Of several calls of the same function the newest counts.
        StackFrame? frame = function is null
            ? null
            : Frames().FirstOrDefault((StackFrame f) => At(f.Lookup) == image && f.Lookup - image.Base >= function.Offset && f.Lookup - image.Base < function.End);
        return (string name, bool _) =>
        {
            if (function is not null && Innermost(function, name, place.Line) is { } variable)
            {
                return frame is null && variable.PlaceAt(function.Offset).Kind != StorageKind.Static
                    ? throw new FormatException($"'{function.Name}' is not running, so its variables have no values now.")
                    : Place(image, frame ?? new StackFrame(0, function.Offset + image.Base, 0, 0, new Dictionary<Reg, int?>()), variable);
            }
            // In a line of C no name is a register.
            return Global(name, image) ?? throw new FormatException($"There is no variable '{name}' here.");
        };
    }

    /// <summary>The function a line belongs to. The last line of its variables is that of its closing brace.</summary>
    private static FunctionRecord? FunctionOf(ProgramImage image, SourcePlace place)
    {
        SymbolFile? symbols = image.Symbols;
        int file = symbols is null ? -1 : symbols.Files.ToList().FindIndex((string f) => f.Equals(place.File, StringComparison.OrdinalIgnoreCase));
        Dictionary<FunctionRecord, (int First, int Last)> ranges = new Dictionary<FunctionRecord, (int First, int Last)>();
        foreach (LineRecord record in file < 0 ? [] : symbols!.Lines)
        {
            if (record.File == file && symbols!.Debug.At(record.Offset) is { } function)
            {
                (int first, int last) = ranges.GetValueOrDefault(function, (record.Line, function.Variables.Select((VariableRecord v) => v.LastLine).Append(0).Max()));
                ranges[function] = (Math.Min(first, record.Line), Math.Max(last, record.Line));
            }
        }
        return ranges.Where((KeyValuePair<FunctionRecord, (int First, int Last)> r) => place.Line >= r.Value.First && place.Line <= r.Value.Last)
            .OrderByDescending((KeyValuePair<FunctionRecord, (int First, int Last)> r) => r.Value.First).Select((KeyValuePair<FunctionRecord, (int First, int Last)> r) => r.Key)
            .FirstOrDefault();
    }

    /// <summary>A global variable. Functions are none: their name is an address.</summary>
    private TypedPlace? Global(string name, ProgramImage? near)
    {
        if (FindSymbol(name, near) is not int address || At(address) is not { Symbols: not null } image || image.Symbols.Debug.At(address - image.Base) is not null)
        {
            return null;
        }
        return new TypedPlace(this, image, name, GlobalType(image, address - image.Base) ?? "i", address, null, "global", "known", null);
    }

    private static string? GlobalType(ProgramImage image, int offset)
    {
        if (image.Symbols!.Debug.GlobalTypes.TryGetValue(offset, out string? type))
        {
            return type;
        }
        if (image.Symbols.Types.FirstOrDefault((TypeRecord t) => t.Offset == offset) is not { Repeat: 1, Groups: [TypeGroup run] })
        {
            return null;
        }
        string? code = run.Kind switch
        {
            DataKind.Word => "i",
            DataKind.Char => "c",
            DataKind.Trit => "t",
            DataKind.Float => "f",
            DataKind.Pointer => "*v",
            _ => null,
        };
        return code is null || run.Count == 1 ? code : $"[{run.Count}]{code}";
    }

    /// <summary>total, or list[2]: what stands at an address and has a name.</summary>
    private string? NameOfTarget(int address)
    {
        ProgramImage? image = At(address);
        if (image?.FunctionAt(address) is not (string name, int offset))
        {
            return null;
        }
        int distance = address - image.Base - offset;
        if (distance == 0)
        {
            return name;
        }
        if (GlobalType(image, offset) is { } type && DebugRecords.SplitArray(type, out int length, out ReadOnlySpan<char> element)
            && image.Symbols!.Debug.SizeOf(element) is > 0 and int size && distance % size == 0 && distance / size < length)
        {
            return $"{name}[{distance / size}]";
        }
        return null;
    }

    // ---- one value ----

    /// <summary>A variable or a part of one: in memory at an address, or a value from somewhere else.</summary>
    private sealed record TypedPlace(
        DebugInfo Debug, ProgramImage Image, string Name, string Type, int? Address, int? Loose, string Role, string State, string? Register) : ITypedPlace
    {
        private DebugRecords Records => Image.Symbols!.Debug;

        private StructRecord? Struct => Type.StartsWith('#') ? Records.Structs.GetValueOrDefault(Type) : null;

        public bool IsStruct => Type.StartsWith('#');

        private bool IsArray => Type.StartsWith('[');

        private bool IsPointer => Type.StartsWith('*');

        public bool IsScalar => !IsStruct && !IsArray && Size > 0;

        public int Size => Records.SizeOf(Type);

        /// <summary>For scalars. Null when nobody knows it.</summary>
        public int? Value
        {
            get
            {
                bool isSmall = Type is "c" or "t";
                if (!IsScalar || State != "known")
                {
                    return null;
                }
                return Address is int address
                    ? isSmall ? Debug.Memory.ReadTryte(address) : Debug.Memory.ReadWord(address)
                    : Loose is int loose && isSmall ? T3.Lo(loose) : Loose;
            }
        }

        public int Parts
        {
            get
            {
                if (State != "known")
                {
                    return 0;
                }
                if (DebugRecords.SplitArray(Type, out int length, out ReadOnlySpan<char> element))
                {
                    return Records.SizeOf(element) > 0 ? length : 0;
                }
                if (IsPointer)
                {
                    TypedPlace target = this with { Type = Type[1..] };
                    return Value is null or 0 || target.Size == 0 ? 0 : target.IsStruct ? target.Struct?.Members.Count ?? 0 : 1;
                }
                return Struct?.Members.Count ?? 0;
            }
        }

        public VariableDto Part(int index)
        {
            if (Struct is { } record)
            {
                MemberRecord member = record.Members[index];
                return At(member.Type, member.Offset, member.Name).Describe(member.Name == "-" ? "(no name)" : member.Name);
            }
            return ((TypedPlace)Element(index)).Describe($"[{index}]");
        }

        private TypedPlace At(string type, long offset, string name)
        {
            return this with { Type = type, Address = Address is int address ? T3.Wrap18(address + offset) : null, Loose = null, Name = name, Role = "part", Register = null };
        }

        public VariableDto Describe(string name)
        {
            (int[]? text, bool isCut) = Characters();
            int? value = Value;
            return new VariableDto(
                Image.Id, name, TypeText(Type, ""), Type, Role, State, value, State == "known" ? Address : null, Register, Parts, text, isCut,
                IsPointer && value is int target and not 0 ? Debug.NameOfTarget(target) : null, Contents());
        }

        /// <summary>For the page, which marks a struct or an array that is closed when something inside it has changed. FNV-1a over all trytes.</summary>
        private int? Contents()
        {
            if ((!IsStruct && !IsArray) || State != "known" || Address is not int address || Size is not (> 0 and <= MostCompared and int size))
            {
                return null;
            }
            uint sum = 2166136261;
            for (int i = 0; i < size; i++)
            {
                sum = (sum ^ (ushort)Debug.Memory.ReadTryte(T3.Wrap18((long)address + i))) * 16777619;
            }
            return (int)sum;
        }

        /// <summary>The text in an array of char, or behind a pointer to char.</summary>
        private (int[]?, bool) Characters()
        {
            int most = MostCharacters;
            bool isCut = true;
            int? start = Address;
            if (Type == "*c")
            {
                start = Value is int pointer and not 0 ? pointer : null;
            }
            else if (DebugRecords.SplitArray(Type, out int length, out ReadOnlySpan<char> element) && element is "c")
            {
                most = Math.Min(length, MostCharacters);
                isCut = length > most;
            }
            else
            {
                return (null, false);
            }
            if (start is not int from || State != "known")
            {
                return (null, false);
            }
            List<int> characters = new List<int>();
            for (int i = 0; i < most; i++)
            {
                int c = Debug.Memory.ReadTryte(T3.Wrap18((long)from + i));
                if (c == 0)
                {
                    return (characters.ToArray(), false);
                }
                characters.Add(c);
            }
            return (characters.ToArray(), isCut);
        }

        /// <param name="type">A type code.</param>
        /// <param name="inner">What stands between the type and the brackets of arrays.</param>
        private string TypeText(ReadOnlySpan<char> type, string inner)
        {
            if (type.StartsWith("*"))
            {
                bool toArray = type.Length > 1 && type[1] == '[';
                return TypeText(type[1..], toArray ? $"(*{inner})" : "*" + inner);
            }
            if (DebugRecords.SplitArray(type, out int length, out ReadOnlySpan<char> element))
            {
                return TypeText(element, $"{inner}[{length}]");
            }
            string name = type switch
            {
                "v" => "void",
                "c" => "char",
                "t" => "trit",
                "i" => "int",
                "f" => "float",
                "x" => "function",
                _ => Records.Structs.TryGetValue(type.ToString(), out StructRecord? record)
                    ? (record.IsUnion ? "union" : "struct") + (record.Name == "-" ? "" : " " + record.Name)
                    : "struct",
            };
            return inner.Length == 0 || inner[0] == '[' ? name + inner : $"{name} {inner}";
        }

        // ---- for expressions ----

        public ITypedPlace Member(string name)
        {
            if (!IsStruct)
            {
                throw new FormatException(IsPointer ? $"'{Name}' is a pointer: write -> and not a dot." : $"'{Name}' is no struct, so it has no member '{name}'.");
            }
            MemberRecord member = Struct?.Members.FirstOrDefault((MemberRecord m) => m.Name == name)
                ?? throw new FormatException($"{TypeText(Type, "")} has no member '{name}'.");
            return At(member.Type, member.Offset, name);
        }

        public ITypedPlace Element(int index)
        {
            if (IsPointer)
            {
                TypedPlace first = (TypedPlace)Target();
                return first.At(first.Type, (long)index * first.Size, $"{Name}[{index}]");
            }
            if (!DebugRecords.SplitArray(Type, out int length, out ReadOnlySpan<char> element))
            {
                throw new FormatException($"'{Name}' is neither an array nor a pointer.");
            }
            if (index < 0 || index >= length)
            {
                throw new FormatException($"'{Name}' has the elements 0 to {length - 1}, not {index}.");
            }
            string type = element.ToString();
            return At(type, (long)index * Records.SizeOf(type), $"{Name}[{index}]");
        }

        public ITypedPlace Target()
        {
            if (IsArray)
            {
                return Element(0);
            }
            if (!IsPointer)
            {
                throw new FormatException($"'{Name}' is no pointer.");
            }
            TypedPlace target = this with { Type = Type[1..], Name = "*" + Name, Loose = null, Role = "part", Register = null };
            if (target.Size == 0)
            {
                throw new FormatException($"Nobody knows what '{Name}' points to: it is a {TypeText(Type, "")}.");
            }
            int address = Value ?? throw Unknown();
            return address == 0 ? throw new FormatException($"'{Name}' is 0: it points to nothing.") : target with { Address = address };
        }

        public int Read()
        {
            if (IsStruct)
            {
                throw new FormatException($"'{Name}' is a struct. Only its members can be part of a sum.");
            }
            if (Type == "f")
            {
                throw new FormatException($"'{Name}' is a float. Sums work with whole numbers only.");
            }
            return IsArray ? Address ?? throw Unknown() : Value ?? throw Unknown();
        }

        private FormatException Unknown()
        {
            return new FormatException(State == "unset" ? $"'{Name}' has no value yet." : $"The value of '{Name}' is not in memory or a register at this point.");
        }
    }
}
