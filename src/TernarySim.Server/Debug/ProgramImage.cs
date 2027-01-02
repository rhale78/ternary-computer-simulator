using TernarySim.Server.Protocol;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Server.Debug;

/// <summary>A program in memory together with what its symbol file says about it.</summary>
public sealed class ProgramImage
{
    private HashSet<int>? _lineStarts;
    private int[]? _functions;

    public required string Id { get; init; }

    public required string Name { get; init; }

    /// <summary>For example C:\BIN\EDIT.EXE, or a plain word for the ROM and the kernel.</summary>
    public required string Path { get; init; }

    public int? Pid { get; set; }

    public required int Base { get; init; }

    public required int Size { get; init; }

    /// <summary>Null until the file was read, or when there is none.</summary>
    public SymbolFile? Symbols
    {
        get => field;
        set
        {
            field = value;
            _lineStarts = null;
            _functions = null;
        }
    }

    /// <summary>The shared part of a shared library. The kernel gives it its address as a negative process number; once it is gone it has none.</summary>
    public bool IsLibrary => Path.EndsWith(".LIB", StringComparison.OrdinalIgnoreCase);

    public bool Contains(int address)
    {
        return address >= Base && address < Base + Size;
    }

    public (string Name, int Offset)? SymbolAt(int address)
    {
        return Symbols?.SymbolAt(address - Base);
    }

    /// <summary>Like <see cref="SymbolAt"/>, but local labels such as main.loop count as the function before the dot.</summary>
    public (string Name, int Offset)? FunctionAt(int address)
    {
        (string Name, int Offset)? symbol = SymbolAt(address);
        int dot = symbol?.Name.IndexOf('.') ?? -1;
        if (dot <= 0)
        {
            return symbol;
        }
        string name = symbol!.Value.Name[..dot];
        return (name, Symbols!.Find(name) ?? symbol.Value.Offset);
    }

    /// <summary>Where the function around an address begins and where the next one does. Null without names.</summary>
    public (int Start, int End)? FunctionRange(int address)
    {
        if (Symbols is null || !Contains(address))
        {
            return null;
        }
        _functions ??= Symbols.Symbols.Where((SymbolRecord s) => !s.Name.Contains('.')).Select((SymbolRecord s) => s.Offset + Base).Distinct().Order().ToArray();
        int index = Array.BinarySearch(_functions, address);
        index = index >= 0 ? index : ~index - 1;
        return index < 0 ? null : (_functions[index], index + 1 < _functions.Length ? _functions[index + 1] : Base + Size);
    }

    /// <summary>The symbol that starts exactly here.</summary>
    public string? LabelAt(int address)
    {
        (string Name, int Offset)? nearest = SymbolAt(address);
        return nearest is not null && nearest.Value.Offset == address - Base ? nearest.Value.Name : null;
    }

    /// <summary>
    /// What the program says about its data. A run of equal values that several names share is given name by name. The file may come from
    /// anywhere: what lies on top of something else is left out, so that every name is looked at once.
    /// </summary>
    public IEnumerable<DataDto> DescribeData()
    {
        IReadOnlyList<SymbolRecord> symbols = Symbols?.Symbols ?? [];
        int next = 0;
        int told = int.MinValue;
        foreach (TypeRecord type in Symbols?.Types ?? [])
        {
            if (type.Offset < told)
            {
                continue;
            }
            told = type.Offset + type.Size;
            if (type is not { Repeat: 1, Groups: [TypeGroup run] })
            {
                yield return new DataDto(
                    LabelAt(Base + type.Offset), Base + type.Offset, type.Repeat,
                    type.Groups.Select((TypeGroup group) => new DataGroupDto(group.Kind.Name(), group.Count)).ToArray());
                continue;
            }
            int size = run.Kind.Size();
            int first = type.Offset;
            while (first < told)
            {
                // The next name inside the run that stands before a whole value.
                while (next < symbols.Count && (symbols[next].Offset <= first || (symbols[next].Offset < told && (symbols[next].Offset - first) % size != 0)))
                {
                    next++;
                }
                int end = next < symbols.Count && symbols[next].Offset < told ? symbols[next].Offset : told;
                yield return new DataDto(LabelAt(Base + first), Base + first, 1, [new DataGroupDto(run.Kind.Name(), (end - first) / size)]);
                first = end;
            }
        }
    }

    public (string File, int Line)? LineAt(int address)
    {
        return Symbols?.LineAt(address - Base);
    }

    /// <summary>True where the code of some source line begins.</summary>
    public bool StartsLine(int address)
    {
        if (Symbols is null)
        {
            return false;
        }
        _lineStarts ??= Symbols.Lines.Where((LineRecord l) => l.File >= 0 && l.Line > 0).Select((LineRecord l) => l.Offset + Base).ToHashSet();
        return _lineStarts.Contains(address);
    }
}
