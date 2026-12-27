using System.Text;

namespace TernarySim.Toolchain.C;

/// <summary>
/// The .note lines of one C file: what the debugger needs to show variables with their names and types.
/// docs/toolchain/file-formats.md describes them.
/// </summary>
/// <param name="prefix">Goes in front of the numbers of structs, so that several C files of one program do not mix them up.</param>
internal sealed class DebugNotes(string prefix)
{
    private readonly Dictionary<StructInfo, string> _structs = [];
    private readonly List<StructInfo> _order = [];

    private static void Note(StringBuilder text, string note)
    {
        text.Append("        .note \"").Append(note).Append("\"\n");
    }

    /// <summary>The start of a function with all its variables.</summary>
    public void Begin(StringBuilder text, FunctionDefinition definition, CompiledFunction code)
    {
        Note(text, definition.Symbol.Name == definition.Symbol.Label ? "P" : "P " + definition.Symbol.Name);
        foreach (TrackedVariable variable in code.Function.Variables!)
        {
            Symbol symbol = variable.Symbol;
            string kind = symbol.Kind == SymbolKind.Parameter ? "p" : $"l {symbol.Line} {symbol.LastLine}";
            Note(text, $"V {(symbol.Name.Length > 0 ? symbol.Name : "-")} {TypeOf(symbol.Type)} {kind}");
        }
        foreach (Symbol symbol in definition.Statics)
        {
            Note(text, $"V {symbol.Name} {TypeOf(symbol.Type)} s {symbol.Line} {symbol.LastLine} {symbol.Label}");
        }
    }

    public static void Places(StringBuilder text, List<PlaceNote> places)
    {
        Note(text, "W " + string.Join(' ', places.Select(place => $"{place.Variable} {place.Place}")));
    }

    public static void End(StringBuilder text)
    {
        Note(text, "E");
    }

    /// <summary>The type of a global, where .type cannot say enough.</summary>
    public void Global(StringBuilder text, CType type)
    {
        CType inner = type.Kind == TypeKind.Array ? type.Element! : type;
        if (inner.Kind is TypeKind.Struct or TypeKind.Pointer or TypeKind.Array)
        {
            Note(text, "G " + TypeOf(type));
        }
    }

    /// <summary>All structs that were mentioned. The list can grow while it is written, since structs contain others.</summary>
    public void Structs(StringBuilder text)
    {
        for (int i = 0; i < _order.Count; i++)
        {
            StructInfo info = _order[i];
            if (info.Fields is null)
            {
                continue;
            }
            StringBuilder note = new();
            string name = info.Name.Length > 0 && info.Name.All(c => c == '_' || char.IsLetterOrDigit(c)) ? info.Name : "-";
            note.Append("Y ").Append(_structs[info]).Append(info.IsUnion ? " u " : " s ").Append(info.Size).Append(' ').Append(name);
            foreach (Field field in info.Fields)
            {
                note.Append(' ').Append(field.Name.Length > 0 ? field.Name : "-").Append(' ').Append(field.Offset).Append(' ').Append(TypeOf(field.Type));
            }
            Note(text, note.ToString());
        }
    }

    private string TypeOf(CType type)
    {
        StringBuilder text = new();
        while (type.Kind is TypeKind.Pointer or TypeKind.Array)
        {
            text.Append(type.Kind == TypeKind.Pointer ? "*" : $"[{Math.Max(0, type.Length)}]");
            type = type.Element!;
        }
        return text.Append(type.Kind switch
        {
            TypeKind.Void => "v",
            TypeKind.Char => "c",
            TypeKind.Trit => "t",
            TypeKind.Int => "i",
            TypeKind.Float => "f",
            TypeKind.Struct => NumberOf(type.Struct!),
            _ => "x",
        }).ToString();
    }

    private string NumberOf(StructInfo info)
    {
        if (!_structs.TryGetValue(info, out string? number))
        {
            _order.Add(info);
            number = "#" + prefix + _order.Count;
            _structs.Add(info, number);
        }
        return number;
    }
}
