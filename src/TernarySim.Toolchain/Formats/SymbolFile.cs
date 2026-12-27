using System.Globalization;
using System.Text;

namespace TernarySim.Toolchain.Formats;

/// <summary>An image offset where the code of a source line starts. File is an index into the file list, or -1 where no source line applies.</summary>
public readonly record struct LineRecord(int Offset, int File, int Line);

public readonly record struct SymbolRecord(int Offset, string Name);

/// <summary>
/// The .SYM layout: which source line and which symbol each image offset belongs to, and what kind of data stands where. Offsets
/// count from the first tryte of the image, also in absolute builds.
/// </summary>
public sealed class SymbolFile
{
    /// <summary>Characters of a damaged line in the message about it.</summary>
    private const int MaxQuote = 80;

    /// <summary>All of the upper RAM. No data is larger.</summary>
    private const int MaxSize = 4782969;

    private readonly string[] _files;
    private readonly LineRecord[] _lines;
    private readonly SymbolRecord[] _symbols;
    private readonly TypeRecord[] _types;
    private readonly NoteRecord[] _notes;
    private readonly Dictionary<string, int> _byName;
    private readonly Dictionary<string, Dictionary<int, List<int>>> _byLine;

    public SymbolFile(IReadOnlyList<string> files, IEnumerable<LineRecord> lines, IEnumerable<SymbolRecord> symbols, IEnumerable<TypeRecord>? types = null,
        IEnumerable<NoteRecord>? notes = null)
    {
        _files = [.. files];
        // OrderBy is stable, so the first of several names for one offset stays first.
        _lines = [.. lines.OrderBy(record => record.Offset)];
        _symbols = [.. symbols.OrderBy(record => record.Offset)];
        _types = [.. (types ?? []).OrderBy(record => record.Offset)];
        // In the order of the program: the variables of a function stand behind it.
        _notes = [.. notes ?? []];
        _byName = new Dictionary<string, int>(_symbols.Length);
        foreach (SymbolRecord symbol in _symbols)
        {
            _byName.TryAdd(symbol.Name, symbol.Offset);
        }
        _byLine = new Dictionary<string, Dictionary<int, List<int>>>(StringComparer.OrdinalIgnoreCase);
        foreach (LineRecord record in _lines)
        {
            if (record.File < 0)
            {
                continue;
            }
            string file = _files[record.File];
            if (!_byLine.TryGetValue(file, out Dictionary<int, List<int>>? perFile))
            {
                perFile = [];
                _byLine.Add(file, perFile);
            }
            if (!perFile.TryGetValue(record.Line, out List<int>? offsets))
            {
                offsets = [];
                perFile.Add(record.Line, offsets);
            }
            offsets.Add(record.Offset);
        }
    }

    public IReadOnlyList<string> Files => _files;

    public IReadOnlyList<LineRecord> Lines => _lines;

    /// <summary>Symbols in order of offset.</summary>
    public IReadOnlyList<SymbolRecord> Symbols => _symbols;

    /// <summary>Types of the data in order of offset. What is missing here is nothing but trytes.</summary>
    public IReadOnlyList<TypeRecord> Types => _types;

    /// <summary>What the compilers say about functions, variables and types, as it stands in the file.</summary>
    public IReadOnlyList<NoteRecord> Notes => _notes;

    /// <summary>The notes, put together. Worked out when somebody asks for the first time.</summary>
    public DebugRecords Debug => field ??= DebugRecords.From(_notes, offset => SymbolAt(offset) is { } symbol && symbol.Offset == offset ? symbol.Name : null);

    public string ToText()
    {
        StringBuilder text = new();
        for (int i = 0; i < _files.Length; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"F {i + 1} {_files[i]}\n");
        }
        foreach (LineRecord record in _lines)
        {
            text.Append(CultureInfo.InvariantCulture, $"L {record.Offset} {record.File + 1} {record.Line}\n");
        }
        foreach (SymbolRecord symbol in _symbols)
        {
            text.Append(CultureInfo.InvariantCulture, $"S {symbol.Offset} {symbol.Name}\n");
        }
        foreach (TypeRecord type in _types)
        {
            text.Append(CultureInfo.InvariantCulture, $"T {type.Offset} {type.Repeat}");
            foreach (TypeGroup group in type.Groups)
            {
                text.Append(CultureInfo.InvariantCulture, $" {group.Kind.Name()} {group.Count}");
            }
            text.Append('\n');
        }
        foreach (NoteRecord note in _notes)
        {
            text.Append(CultureInfo.InvariantCulture, $"{note.Kind} {note.Offset}");
            if (note.Text.Length > 0)
            {
                text.Append(' ').Append(note.Text);
            }
            text.Append('\n');
        }
        return text.ToString();
    }

    /// <exception cref="InvalidDataException">A record cannot be read.</exception>
    public static SymbolFile Parse(string text)
    {
        List<string> files = [];
        Dictionary<int, int> fileIndex = [];
        List<LineRecord> lines = [];
        List<SymbolRecord> symbols = [];
        List<TypeRecord> types = [];
        List<NoteRecord> notes = [];
        int number = 0;
        foreach (ReadOnlySpan<char> raw in text.AsSpan().EnumerateLines())
        {
            number++;
            ReadOnlySpan<char> rest = raw.Trim();
            if (rest.IsEmpty)
            {
                continue;
            }
            ReadOnlySpan<char> kind = NextField(ref rest);
            if (kind is "F" && TryNumber(ref rest, out int id) && !rest.IsEmpty)
            {
                fileIndex[id] = files.Count;
                files.Add(rest.ToString());
            }
            else if (kind is "L" && TryNumber(ref rest, out int offset) && TryNumber(ref rest, out int file) && TryNumber(ref rest, out int line)
                && (file == 0 || fileIndex.ContainsKey(file)))
            {
                lines.Add(new LineRecord(offset, file == 0 ? -1 : fileIndex[file], line));
            }
            else if (kind is "S" && TryNumber(ref rest, out int address) && !rest.IsEmpty)
            {
                symbols.Add(new SymbolRecord(address, rest.ToString()));
            }
            else if (kind is "T" && TryNumber(ref rest, out int place) && TryNumber(ref rest, out int repeat) && TryGroups(rest, out List<TypeGroup> groups)
                && repeat is > 0 and <= MaxSize && repeat * groups.Sum(static group => (long)group.Size) <= MaxSize)
            {
                types.Add(new TypeRecord(place, repeat, groups));
            }
            else if (kind.Length == 1 && NoteRecord.Kinds.Contains(kind[0]) && TryNumber(ref rest, out int from))
            {
                notes.Add(new NoteRecord(kind[0], from, rest.ToString()));
            }
            else
            {
                // The file may come from anywhere, and be one endless line.
                string start = raw.Length <= MaxQuote ? raw.ToString() : string.Concat(raw[..MaxQuote], "...");
                throw new InvalidDataException($"Damaged symbol file: line {number} is \"{start}\".");
            }
        }
        return new SymbolFile(files, lines, symbols, types, notes);
    }

    /// <summary>The source line whose code covers this offset, or null in data and outside the image.</summary>
    public (string File, int Line)? LineAt(int offset)
    {
        int index = LastAtOrBelow(_lines, offset, static record => record.Offset);
        if (index < 0 || _lines[index].File < 0)
        {
            return null;
        }
        return (_files[_lines[index].File], _lines[index].Line);
    }

    /// <summary>The nearest symbol at or below this offset.</summary>
    public (string Name, int Offset)? SymbolAt(int offset)
    {
        int index = LastAtOrBelow(_symbols, offset, static record => record.Offset);
        if (index < 0)
        {
            return null;
        }
        while (index > 0 && _symbols[index - 1].Offset == _symbols[index].Offset)
        {
            index--;
        }
        return (_symbols[index].Name, _symbols[index].Offset);
    }

    public int? Find(string name)
    {
        return _byName.TryGetValue(name, out int offset) ? offset : null;
    }

    /// <summary>Every place where code of this line starts, for breakpoints. File names ignore case.</summary>
    public IReadOnlyList<int> OffsetsOfLine(string file, int line)
    {
        if (_byLine.TryGetValue(file, out Dictionary<int, List<int>>? perFile) && perFile.TryGetValue(line, out List<int>? offsets))
        {
            return offsets;
        }
        return [];
    }

    private static int LastAtOrBelow<T>(T[] records, int offset, Func<T, int> offsetOf)
    {
        int low = 0;
        int high = records.Length;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (offsetOf(records[middle]) <= offset)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }
        return low - 1;
    }

    private static bool TryGroups(ReadOnlySpan<char> rest, out List<TypeGroup> groups)
    {
        groups = [];
        while (!rest.IsEmpty)
        {
            if (!DataKinds.TryParse(NextField(ref rest), out DataKind kind) || !TryNumber(ref rest, out int count) || count is < 1 or > MaxSize)
            {
                return false;
            }
            groups.Add(new TypeGroup(kind, count));
        }
        return groups.Count > 0;
    }

    private static ReadOnlySpan<char> NextField(ref ReadOnlySpan<char> rest)
    {
        int end = rest.IndexOf(' ');
        ReadOnlySpan<char> field = end < 0 ? rest : rest[..end];
        rest = end < 0 ? default : rest[(end + 1)..].TrimStart();
        return field;
    }

    private static bool TryNumber(ref ReadOnlySpan<char> rest, out int value)
    {
        return int.TryParse(NextField(ref rest), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }
}
