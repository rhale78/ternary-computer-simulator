using System.Globalization;
using TernarySim.Isa;

namespace TernarySim.Toolchain.Formats;

/// <summary>A record of a .SYM file that a compiler wrote with .note: its letter, where it stands, and the rest of the line.</summary>
public readonly record struct NoteRecord(char Kind, int Offset, string Text)
{
    /// <summary>
    /// P: a function begins. E: it ends. V: a variable of the function. W: from here on a variable is somewhere else. Y: the members of a
    /// struct. G: the type of the global variable that stands here.
    /// </summary>
    public const string Kinds = "PEVWYG";
}

public enum StorageKind : byte
{
    /// <summary>No value yet: nothing was assigned on the way here.</summary>
    Unset,

    /// <summary>The compiler keeps the value nowhere, or does not know where.</summary>
    Unknown,
    Register,

    /// <summary>In memory, counted from where the return address stands.</summary>
    Stack,

    /// <summary>The compiler worked the value out; it is nowhere in the machine.</summary>
    Constant,

    /// <summary>The value is the address of a symbol, plus an offset.</summary>
    Address,

    /// <summary>In memory at a symbol: a static variable.</summary>
    Static,
}

/// <summary>Where a variable is. Value is the register, the distance, the constant or the offset behind Name, whatever fits Kind.</summary>
public readonly record struct VariablePlace(StorageKind Kind, int Value = 0, string? Name = null)
{
    public static VariablePlace Parse(string text)
    {
        if (text.Length == 1 && "ABCDEXY".Contains(text[0]) && Enum.TryParse(text, out Reg register))
        {
            return new VariablePlace(StorageKind.Register, (int)register);
        }
        if (text == "?")
        {
            return new VariablePlace(StorageKind.Unset);
        }
        if (text.Length > 1 && text[0] == '=' && Number(text.AsSpan(1), out int constant))
        {
            return new VariablePlace(StorageKind.Constant, constant);
        }
        if (text.Length > 1 && text[0] == '&')
        {
            int plus = text.LastIndexOfAny(['+', '-']);
            int offset = 0;
            bool isWhole = plus <= 1 || !Number(text.AsSpan(plus), out offset);
            return new VariablePlace(StorageKind.Address, isWhole ? 0 : offset, isWhole ? text[1..] : text[1..plus]);
        }
        return Number(text, out int distance) ? new VariablePlace(StorageKind.Stack, distance) : new VariablePlace(StorageKind.Unknown);
    }

    private static bool Number(ReadOnlySpan<char> text, out int value)
    {
        return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }
}

/// <summary>From this offset of the image on, up to the next one, the variable is there.</summary>
public readonly record struct PlaceChange(int Offset, VariablePlace Place);

/// <param name="Name">As in the source.</param>
/// <param name="Type">See docs/toolchain/file-formats.md.</param>
/// <param name="IsParameter">Else it is a local variable.</param>
/// <param name="FirstLine">The declaration.</param>
/// <param name="LastLine">The end of the block it belongs to; 0 for the whole function.</param>
/// <param name="Places">In order of offset. Before the first one nothing was assigned.</param>
public sealed record VariableRecord(string Name, string Type, bool IsParameter, int FirstLine, int LastLine, IReadOnlyList<PlaceChange> Places)
{
    public VariablePlace PlaceAt(int offset)
    {
        VariablePlace place = new(StorageKind.Unset);
        foreach (PlaceChange change in Places)
        {
            if (change.Offset > offset)
            {
                break;
            }
            place = change.Place;
        }
        return place;
    }

    /// <summary>Whether the name means this variable in a line. Nobody can tell without a line.</summary>
    public bool IsVisibleIn(int? line)
    {
        return line is null || LastLine == 0 || (line >= FirstLine && line <= LastLine);
    }
}

public sealed record FunctionRecord(string Name, int Offset, int End, IReadOnlyList<VariableRecord> Variables);

public sealed record MemberRecord(string Name, int Offset, string Type);

public sealed record StructRecord(string Id, string Name, bool IsUnion, int Size, IReadOnlyList<MemberRecord> Members);

/// <summary>What a program says about its functions, their variables and its types. A damaged record is left out: the file may come from anywhere.</summary>
public sealed class DebugRecords
{
    private readonly FunctionRecord[] _functions;

    private DebugRecords(IEnumerable<FunctionRecord> functions, Dictionary<string, StructRecord> structs, Dictionary<int, string> globals)
    {
        _functions = [.. functions.OrderBy(function => function.Offset)];
        Structs = structs;
        GlobalTypes = globals;
    }

    public IReadOnlyList<FunctionRecord> Functions => _functions;

    /// <summary>By the number that types use for them.</summary>
    public IReadOnlyDictionary<string, StructRecord> Structs { get; }

    /// <summary>By the offset of the variable.</summary>
    public IReadOnlyDictionary<int, string> GlobalTypes { get; }

    /// <summary>The function whose code stands at an offset.</summary>
    public FunctionRecord? At(int offset)
    {
        int low = 0;
        int high = _functions.Length;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (_functions[middle].Offset <= offset)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }
        return low > 0 && offset < _functions[low - 1].End ? _functions[low - 1] : null;
    }

    /// <summary>How many trytes a value of a type takes; 0 if nobody knows.</summary>
    public int SizeOf(ReadOnlySpan<char> type)
    {
        long count = 1;
        while (SplitArray(type, out int length, out ReadOnlySpan<char> element))
        {
            count = Math.Min(count * length, int.MaxValue);
            type = element;
        }
        int size = type.IsEmpty ? 0 : type[0] switch
        {
            'c' or 't' => 1,
            'i' or 'f' or '*' => 2,
            '#' => Structs.TryGetValue(type.ToString(), out StructRecord? record) ? Math.Max(0, record.Size) : 0,
            _ => 0,
        };
        return (int)Math.Min(count * size, Core.T3.WordMax);
    }

    /// <summary>Takes [3]i apart: 3 and i.</summary>
    public static bool SplitArray(ReadOnlySpan<char> type, out int length, out ReadOnlySpan<char> element)
    {
        int end = type.IndexOf(']');
        length = 0;
        element = end > 0 ? type[(end + 1)..] : default;
        return end > 1 && type[0] == '[' && int.TryParse(type[1..end], NumberStyles.None, CultureInfo.InvariantCulture, out length);
    }

    public static DebugRecords From(IReadOnlyList<NoteRecord> notes, Func<int, string?> nameAt)
    {
        List<FunctionRecord> functions = [];
        Dictionary<string, StructRecord> structs = [];
        Dictionary<int, string> globals = [];
        (int Offset, string Name)? open = null;
        List<(string[] Fields, List<PlaceChange> Places)> variables = [];
        int parameters = 0;
        foreach (NoteRecord note in notes)
        {
            string[] fields = note.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (note.Kind)
            {
                case 'P':
                    open = (note.Offset, fields.Length > 0 ? fields[0] : nameAt(note.Offset) ?? "?");
                    variables = [];
                    parameters = 0;
                    break;
                case 'V' when open is { } function && fields.Length >= 3:
                {
                    List<PlaceChange> places = [];
                    if (fields[2] == "p")
                    {
                        // The caller put it there before the function began.
                        places.Add(new PlaceChange(function.Offset, new VariablePlace(StorageKind.Stack, 2 + (2 * parameters++))));
                    }
                    else if (fields[2] == "s" && fields.Length >= 6)
                    {
                        places.Add(new PlaceChange(function.Offset, new VariablePlace(StorageKind.Static, 0, fields[5])));
                    }
                    variables.Add((fields, places));
                    break;
                }
                case 'W':
                    for (int i = 0; i + 1 < fields.Length; i += 2)
                    {
                        if (TryNumber(fields[i], out int number) && number >= 0 && number < variables.Count)
                        {
                            variables[number].Places.Add(new PlaceChange(note.Offset, VariablePlace.Parse(fields[i + 1])));
                        }
                    }
                    break;
                case 'E' when open is { } function:
                    functions.Add(new FunctionRecord(function.Name, function.Offset, note.Offset, [.. variables.Select(item => Describe(item.Fields, item.Places))]));
                    open = null;
                    variables = [];
                    break;
                case 'Y' when fields.Length >= 4 && TryNumber(fields[2], out int size):
                {
                    List<MemberRecord> members = [];
                    for (int i = 4; i + 2 < fields.Length; i += 3)
                    {
                        if (TryNumber(fields[i + 1], out int offset))
                        {
                            members.Add(new MemberRecord(fields[i], offset, fields[i + 2]));
                        }
                    }
                    structs.TryAdd(fields[0], new StructRecord(fields[0], fields[3], fields[1] == "u", size, members));
                    break;
                }
                case 'G' when fields.Length == 1:
                    globals.TryAdd(note.Offset, fields[0]);
                    break;
            }
        }
        return new DebugRecords(functions, structs, globals);
    }

    private static VariableRecord Describe(string[] fields, List<PlaceChange> places)
    {
        int first = 0;
        int last = 0;
        if (fields.Length >= 5)
        {
            _ = TryNumber(fields[3], out first);
            _ = TryNumber(fields[4], out last);
        }
        return new VariableRecord(fields[0], fields[1], fields[2] == "p", first, last, places);
    }

    private static bool TryNumber(string text, out int value)
    {
        return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }
}
