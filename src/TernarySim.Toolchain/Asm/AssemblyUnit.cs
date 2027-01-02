using System.Runtime.InteropServices;
using TernarySim.Isa;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Toolchain.Asm;

internal enum SectionKind
{
    Text,
    Data,
    Bss,
}

internal enum ItemKind : byte
{
    Instruction,

    /// <summary>Trytes whose values are already known, stored in <see cref="AssemblyUnit.Pool"/>.</summary>
    Pool,
    Tryte,
    Word,
    Space,
    Align,
    Org,

    /// <summary>Says what stands here and takes no space. Argument is the place in <see cref="AssemblyUnit.Types"/>.</summary>
    Type,

    /// <summary>A line for the symbol file, which takes no space. Argument is the place in <see cref="AssemblyUnit.Notes"/>.</summary>
    Note,

    /// <summary>Part of a dropped .func block.</summary>
    Dropped,

    /// <summary>Closes a section, so that a label at its very end has an item to point to.</summary>
    End,
}

/// <summary>How an instruction finds its form.</summary>
internal enum Sizing : byte
{
    Fixed,

    /// <summary>Form I when the constant is known and fits, form L otherwise.</summary>
    Shortest,

    /// <summary>A relative jump: starts as form I and grows to L when the target turns out to be too far.</summary>
    Relaxed,
}

internal enum ExprOp : byte
{
    Constant,
    Symbol,
    Add,
    Subtract,
    Multiply,
    Divide,
    Remainder,
    Negate,
    Low,
    High,
}

/// <summary>One step of an expression in postfix order. Value is the constant or the symbol number.</summary>
internal readonly record struct ExprNode(ExprOp Op, int Value);

/// <summary>A run of nodes in <see cref="AssemblyUnit.Nodes"/>. Empty means no expression.</summary>
internal readonly record struct ExprRange(int Start, int Count);

/// <summary>
/// Where a statement came from. File and Line are what the user should look at. AsmFile and AsmLine are set
/// (AsmLine > 0) when a .line directive points elsewhere.
/// </summary>
internal readonly record struct Location(int File, int Line, int AsmFile, int AsmLine, int Macro, int MacroLine);

/// <summary>One thing that takes up space. The parser fills in the top half, the layout the bottom half.</summary>
internal struct Item
{
    public ItemKind Kind;

    /// <summary>What the values of a data directive mean.</summary>
    public DataKind Data;
    public Sizing Sizing;
    public Op Op;
    public Form Form;
    public sbyte Rd;
    public sbyte Rs;

    /// <summary>The .func block it belongs to, or -1.</summary>
    public int Block;
    public int Location;
    public ExprRange First;

    /// <summary>The second target of BR3. For Pool items: where the trytes are.</summary>
    public ExprRange Second;

    public int Address;
    public int Size;

    /// <summary>The evaluated argument of .space, .align and .org.</summary>
    public int Argument;
}

internal enum SymbolKind : byte
{
    Undefined,
    Label,
    Constant,

    /// <summary>It lives in a shared library: see <see cref="Symbol.Space"/> and <see cref="Symbol.KnownValue"/>.</summary>
    Imported,
}

internal sealed class Symbol(string name)
{
    public string Name { get; } = name;

    public SymbolKind Kind { get; set; }

    /// <summary>A label that starts with a dot, or the nameless mark behind a $.</summary>
    public bool IsLocal { get; init; }

    /// <summary>Location of the definition.</summary>
    public int Location { get; set; }

    // A label stands before this item of its section.
    public SectionKind Section { get; set; }

    public int Item { get; set; }

    /// <summary>The .func block that defines the label, or -1.</summary>
    public int Block { get; set; } = -1;

    /// <summary>What a constant stands for.</summary>
    public ExprRange Expression { get; set; }

    public int? KnownValue { get; set; }

    /// <summary>For an imported name: whose addresses it counts in, see <see cref="Spaces"/>.</summary>
    public int Space { get; set; }

    /// <summary>A constant with a point: its value is a float.</summary>
    public bool IsReal { get; set; }

    /// <summary>The value of a constant made of numbers and earlier constants only, once it was asked for.</summary>
    public int? EarlyValue { get; set; }

    /// <summary>Being evaluated, to catch constants that go in a circle.</summary>
    public bool Busy { get; set; }

    /// <summary>Already followed by <see cref="Reachability"/>.</summary>
    public bool Visited { get; set; }
}

/// <summary>A .func block. It may have parts in several sections.</summary>
internal sealed class FuncBlock(string name, int location)
{
    public string Name { get; } = name;

    public int Location { get; } = location;

    public bool Kept { get; set; }

    public List<(SectionKind Section, int From, int To)> Parts { get; } = [];
}

/// <summary>Everything the parser found: the hand-over between parsing, layout and emitting.</summary>
internal sealed class AssemblyUnit
{
    private readonly Dictionary<string, int> _symbolIndex = [];
    private readonly Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> _symbolLookup;
    private readonly List<Item>[] _sections = [[], [], []];

    public AssemblyUnit()
    {
        _symbolLookup = _symbolIndex.GetAlternateLookup<ReadOnlySpan<char>>();
    }

    public List<string> Files { get; } = [];

    public List<string> MacroNames { get; } = [];

    public List<Location> Locations { get; } = [];

    public List<Symbol> Symbols { get; } = [];

    public List<ExprNode> Nodes { get; } = [];

    public List<short> Pool { get; } = [];

    public List<FuncBlock> Blocks { get; } = [];

    /// <summary>What the .type directives say. The offsets are not known yet.</summary>
    public List<TypeRecord> Types { get; } = [];

    /// <summary>What the .note directives say. The offsets are not known yet.</summary>
    public List<NoteRecord> Notes { get; } = [];

    /// <summary>Second definitions of a constant. They are fine when the value is the same.</summary>
    public List<(int Symbol, ExprRange Expression, int Location)> RepeatedConstants { get; } = [];

    public List<Item> Section(SectionKind section)
    {
        return _sections[(int)section];
    }

    /// <summary>Items to change in place. Valid until the next item is added.</summary>
    public Span<Item> Items(SectionKind section)
    {
        return CollectionsMarshal.AsSpan(_sections[(int)section]);
    }

    public ReadOnlySpan<ExprNode> NodesOf(ExprRange range)
    {
        return CollectionsMarshal.AsSpan(Nodes).Slice(range.Start, range.Count);
    }

    /// <summary>The number of a symbol, which is added as undefined when it is new.</summary>
    public int SymbolNumber(ReadOnlySpan<char> name, bool isLocal)
    {
        if (_symbolLookup.TryGetValue(name, out int number))
        {
            return number;
        }
        string text = name.ToString();
        number = Symbols.Count;
        Symbols.Add(new Symbol(text) { IsLocal = isLocal });
        _symbolIndex.Add(text, number);
        return number;
    }

    public Symbol? FindSymbol(string name)
    {
        return _symbolIndex.TryGetValue(name, out int number) ? Symbols[number] : null;
    }

    public int FileNumber(string path)
    {
        int index = Files.IndexOf(path);
        if (index < 0)
        {
            index = Files.Count;
            Files.Add(path);
        }
        return index;
    }

    public string Describe(int location)
    {
        Location place = Locations[location];
        return $"{Files[place.File]}({place.Line})";
    }
}
