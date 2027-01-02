using System.Text;

namespace TernarySim.Toolchain.C;

/// <summary>Phase 11: functions and data as text for the assembler, each in a .func block so that unused ones are dropped.</summary>
internal sealed class AssemblyWriter
{
    private const int ValuesPerLine = 12;

    private readonly StringBuilder _text = new();
    private readonly SourceText _source;
    private readonly string[]? _sourceLines;
    private readonly DebugNotes? _notes;

    /// <summary>Where constants go: in a shared library beside the code, because that part is there once.</summary>
    private readonly string _constants;

    /// <param name="source">The C file.</param>
    /// <param name="optimize">Without it, the C lines go along.</param>
    /// <param name="notes">Writes what the debugger wants to know, or null.</param>
    /// <param name="isLibrary">For the code of a shared library.</param>
    public AssemblyWriter(SourceText source, bool optimize, DebugNotes? notes, bool isLibrary)
    {
        _constants = isLibrary ? ".text" : ".data";
        _notes = notes;
        _source = source;
        if (!optimize)
        {
            // Plain code is meant to be read, so the C lines go along as comments.
            _sourceLines = source.Text.Split('\n');
        }
        _text.Append("; compiled from ").Append(source.Path).Append('\n');
    }

    public override string ToString()
    {
        return _text.ToString();
    }

    public void Verbatim(string text)
    {
        _text.Append("        .text\n");
        CodePrinter.Print(new CodeLine { Kind = LineKind.Verbatim, Text = text }, _text);
    }

    public void Function(FunctionDefinition definition, CompiledFunction code, DataImages images)
    {
        string name = definition.Symbol.Label;
        _text.Append("\n        .func ").Append(name).Append('\n').Append("        .text\n");
        if (_sourceLines is not null)
        {
            foreach (Slot slot in code.Function.Slots.Where(slot => slot.Used && slot.Name is not ("..." or "saved value")))
            {
                _text.Append("; ").Append(slot.Name).Append(" is at [FP").Append(slot.Offset.ToString("+0;-0")).Append("]\n");
            }
        }
        HashSet<int> targets = [];
        foreach (CodeLine line in code.Lines)
        {
            if (line.Kind == LineKind.Instruction)
            {
                targets.Add(line.Target);
                targets.Add(line.Target2);
            }
        }
        List<(string Label, int[] Targets)> tables = [];
        foreach (Block block in code.Function.Blocks)
        {
            if (block.End is { Op: IrOp.JumpTable } end)
            {
                tables.Add((end.Text!, end.Table!));
                targets.UnionWith(end.Table!);
            }
        }
        string file = "";
        int lineNumber = -1;
        bool labelled = false;
        Dictionary<int, List<PlaceNote>> places = VariableTracker.Run(code.Function, code.Lines);
        for (int i = 0; i < code.Lines.Count; i++)
        {
            CodeLine line = code.Lines[i];
            if (line.Kind is LineKind.Instruction or LineKind.Verbatim && line.Line > 0 && (line.Line != lineNumber || line.File != file))
            {
                file = line.File;
                lineNumber = line.Line;
                _text.Append("        .line ").Append(lineNumber).Append(" \"").Append(file.Replace("\\", "\\\\")).Append("\"\n");
                if (_sourceLines is not null && file == _source.Path && lineNumber <= _sourceLines.Length)
                {
                    _text.Append("; ").Append(_sourceLines[lineNumber - 1].Trim()).Append('\n');
                }
            }
            if (!labelled)
            {
                _text.Append(name).Append(":\n");
                labelled = true;
                _notes?.Begin(_text, definition, code);
            }
            if (line.Kind == LineKind.Label && !targets.Contains(line.Target))
            {
                continue;
            }
            if (places.TryGetValue(i, out List<PlaceNote>? changes))
            {
                DebugNotes.Places(_text, changes);
            }
            CodePrinter.Print(line, _text);
        }
        if (_notes is not null)
        {
            DebugNotes.End(_text);
        }
        if (tables.Count > 0)
        {
            _text.Append("        ").Append(_constants).Append('\n');
            foreach ((string label, int[] entries) in tables)
            {
                _text.Append(label).Append(":\n");
                Values(".word", entries.Select(id => ".L" + id).ToList());
            }
        }
        _text.Append("        .endfunc\n");
    }

    public void Data(TranslationUnit unit, DataImages images)
    {
        DataLayout layout = new();
        foreach (GlobalVariable variable in unit.Variables)
        {
            Object(variable.Symbol.Label, variable.Symbol.Type.Size, variable.Initializer, layout.Describe(variable.Symbol.Type), variable.Symbol.Type, variable.Symbol.IsConstant);
        }
        foreach ((string label, int size, Initializer contents) in images.Items)
        {
            Object(label, size, contents, "", null, true);
        }
        foreach ((string file, string label) in images.CheckHelpers)
        {
            CheckHelper(file, label);
        }
        foreach (StringLiteral literal in unit.Strings)
        {
            Begin(literal.Label, _constants);
            Characters([.. literal.Characters, 0]);
            _text.Append("        .endfunc\n");
        }
        if (_notes is not null)
        {
            // Outside every .func block, because blocks that nobody uses are dropped.
            _text.Append("\n        .text\n");
            _notes.Structs(_text);
        }
    }

    /// <summary>
    /// Where a failed index check goes: the index is on the stack, A has the number of elements, B the line. It calls
    /// __bad_index(index, elements, line, file) of the library, which does not come back.
    /// </summary>
    private void CheckHelper(string file, string label)
    {
        Begin(label + "f", _constants);
        Characters([.. file.Select(c => (int)c), 0]);
        _text.Append("        .endfunc\n");
        Begin(label, ".text");
        _text.Append($"        MOV   C, {label}f\n        PUSH  C\n        PUSH  B\n        PUSH  A\n")
            .Append("        LD    A, [SP+8]\n        PUSH  A\n        CALL  ").Append(TernCompiler.BadIndex).Append("\n        .endfunc\n");
    }

    private void Begin(string label, string section)
    {
        _text.Append("\n        .func ").Append(label).Append("\n        ").Append(section).Append('\n').Append(label).Append(":\n");
    }

    /// <param name="label">The name.</param>
    /// <param name="size">Trytes.</param>
    /// <param name="contents">The first values, or null for zeros.</param>
    /// <param name="type">What .type says about it.</param>
    /// <param name="declared">The type of a variable of the program.</param>
    /// <param name="isConstant">Nobody changes it.</param>
    private void Object(string label, int size, Initializer? contents, string type, CType? declared = null, bool isConstant = false)
    {
        string section = isConstant ? _constants : ".data";
        List<InitializerItem> items = contents?.Items ?? [];
        if (items.TrueForAll(item => item.Value is NumberExpr { Value: 0 }))
        {
            Begin(label, section == ".data" ? ".bss" : section);
            Type(type, declared);
            _text.Append("        .space ").Append(size).Append("\n        .endfunc\n");
            return;
        }
        Begin(label, section);
        Type(type, declared);
        int at = 0;
        int index = 0;
        while (index < items.Count)
        {
            InitializerItem item = items[index];
            Space(item.Offset - at);
            at = item.Offset;
            if (item.Type.Size == 1)
            {
                List<int> characters = [];
                while (index < items.Count && items[index].Type.Size == 1 && items[index].Offset == at)
                {
                    characters.Add(((NumberExpr)items[index].Value).Value);
                    at++;
                    index++;
                }
                Characters(characters);
                continue;
            }
            List<string> words = [];
            while (index < items.Count && items[index].Type.Size == 2 && items[index].Offset == at)
            {
                words.Add(items[index].Value switch
                {
                    NumberExpr number => number.Value.ToString(),
                    AddressExpr address => CodePrinter.Address(address.Label, address.Offset),
                    _ => throw new InvalidOperationException("The first value of a variable is not a constant."),
                });
                at += 2;
                index++;
            }
            Values(".word", words);
        }
        Space(size - at);
        _text.Append("        .endfunc\n");
    }

    private void Type(string type, CType? declared)
    {
        if (type.Length > 0)
        {
            _text.Append("        .type ").Append(type).Append('\n');
        }
        if (declared is not null)
        {
            _notes?.Global(_text, declared);
        }
    }

    private void Space(int count)
    {
        if (count > 0)
        {
            _text.Append("        .space ").Append(count).Append('\n');
        }
    }

    private void Values(string directive, List<string> values)
    {
        for (int i = 0; i < values.Count; i += ValuesPerLine)
        {
            _text.Append("        ").Append(directive).Append(' ');
            _text.AppendJoin(", ", values.Skip(i).Take(ValuesPerLine)).Append('\n');
        }
    }

    /// <summary>Trytes, written as text where they are readable.</summary>
    private void Characters(List<int> characters)
    {
        List<string> parts = [];
        int width = 0;
        void Flush()
        {
            if (parts.Count > 0)
            {
                _text.Append("        .tryte ").AppendJoin(", ", parts).Append('\n');
                parts.Clear();
                width = 0;
            }
        }
        for (int i = 0; i < characters.Count;)
        {
            int end = i;
            while (end < characters.Count && end - i < 64 && characters[end] is >= 32 and < 127)
            {
                end++;
            }
            if (end - i >= 2)
            {
                string text = string.Concat(characters.Skip(i).Take(end - i).Select(c => c is '"' or '\\' ? "\\" + (char)c : ((char)c).ToString()));
                parts.Add("\"" + text + "\"");
                width += text.Length;
                i = end;
            }
            else
            {
                parts.Add(characters[i].ToString());
                width += 5;
                i++;
            }
            if (width >= 60)
            {
                Flush();
            }
        }
        Flush();
    }
}
