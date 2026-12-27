using System.Text;

namespace TernarySim.Toolchain.Asm;

/// <summary>
/// A .macro body, cut once into plain text, argument places and local labels, so that each use only has to
/// join the pieces.
/// </summary>
internal sealed class Macro
{
    private enum PieceKind
    {
        Text,
        Argument,
        LocalLabel,
    }

    private readonly record struct Piece(PieceKind Kind, string Text, int Argument);

    private readonly List<Piece> _pieces = [];
    private readonly StringBuilder _pending = new();

    /// <param name="name">Name as written.</param>
    /// <param name="number">Index into the macro names of the unit.</param>
    /// <param name="parameters">Parameter names, in order.</param>
    /// <param name="body">The lines between .macro and .endm.</param>
    public Macro(string name, int number, List<string> parameters, List<string> body)
    {
        Name = name;
        Number = number;
        Parameters = parameters;
        Body = body;
        HashSet<string> labels = [];
        foreach (string line in body)
        {
            CollectLocalLabel(line, labels);
        }
        foreach (string line in body)
        {
            Cut(line, labels);
            _pending.Append('\n');
        }
        Flush();
    }

    public string Name { get; }

    public int Number { get; }

    public List<string> Parameters { get; }

    public List<string> Body { get; }

    public bool SameAs(Macro other)
    {
        return Parameters.SequenceEqual(other.Parameters) && Body.SequenceEqual(other.Body);
    }

    /// <param name="arguments">One text per parameter.</param>
    /// <param name="use">A number that is different for each use; it keeps the local labels apart.</param>
    /// <param name="limit">The text ends soon after this length; whoever reads it reports that.</param>
    public string Expand(List<string> arguments, int use, int limit)
    {
        StringBuilder text = new();
        foreach (Piece piece in _pieces)
        {
            if (text.Length > limit)
            {
                break;
            }
            switch (piece.Kind)
            {
                case PieceKind.Argument:
                    text.Append(arguments[piece.Argument]);
                    break;
                case PieceKind.LocalLabel:
                    text.Append(piece.Text).Append("..").Append(use);
                    break;
                default:
                    text.Append(piece.Text);
                    break;
            }
        }
        return text.ToString();
    }

    /// <summary>Splits "a, "x, y", [b]" at the commas outside quotes and brackets, up to a comment.</summary>
    public static List<string> SplitArguments(string text)
    {
        List<string> arguments = [];
        int start = 0;
        int depth = 0;
        int end = text.Length;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '"' or '\'')
            {
                i = EndOfQuote(text, i);
            }
            else if (c is '(' or '[')
            {
                depth++;
            }
            else if (c is ')' or ']')
            {
                depth--;
            }
            else if (c == ',' && depth <= 0)
            {
                arguments.Add(text[start..i].Trim());
                start = i + 1;
            }
            else if (c == ';')
            {
                end = i;
                break;
            }
        }
        string last = text[start..end].Trim();
        if (last.Length > 0 || arguments.Count > 0)
        {
            arguments.Add(last);
        }
        return arguments;
    }

    private static void CollectLocalLabel(string line, HashSet<string> labels)
    {
        ReadOnlySpan<char> rest = line.AsSpan().TrimStart();
        if (rest.IsEmpty || rest[0] != '.')
        {
            return;
        }
        int length = 1;
        while (length < rest.Length && Lexer.IsNamePart(rest[length]))
        {
            length++;
        }
        if (rest[length..].TrimStart().StartsWith(":"))
        {
            labels.Add(rest[..length].ToString());
        }
    }

    private void Cut(string line, HashSet<string> labels)
    {
        int i = 0;
        while (i < line.Length)
        {
            char c = line[i];
            if (c == ';')
            {
                return;
            }
            if (c is '"' or '\'')
            {
                int end = Math.Min(EndOfQuote(line, i) + 1, line.Length);
                _pending.Append(line, i, end - i);
                i = end;
            }
            else if (c == '\\')
            {
                // A dot ends the name of an argument, so that \op.L and \name.x work.
                int end = i + 1;
                while (end < line.Length && Lexer.IsNamePart(line[end]) && line[end] != '.')
                {
                    end++;
                }
                string name = line[(i + 1)..end];
                int argument = Parameters.IndexOf(name);
                if (argument < 0)
                {
                    string? near = Suggestions.Nearest(name, Parameters);
                    throw new AsmException($"Macro {Name} has no argument \\{name}.{(near is null ? "" : $" Did you mean \\{near}?")}");
                }
                Flush();
                _pieces.Add(new Piece(PieceKind.Argument, "", argument));
                i = end;
            }
            else if (Lexer.IsNamePart(c))
            {
                int end = i;
                while (end < line.Length && Lexer.IsNamePart(line[end]))
                {
                    end++;
                }
                string name = line[i..end];
                if (c == '.' && labels.Contains(name))
                {
                    Flush();
                    _pieces.Add(new Piece(PieceKind.LocalLabel, name, 0));
                }
                else
                {
                    _pending.Append(name);
                }
                i = end;
            }
            else
            {
                _pending.Append(c);
                i++;
            }
        }
    }

    /// <summary>Index of the closing quote, or the length of the text when it is missing.</summary>
    private static int EndOfQuote(string text, int open)
    {
        for (int i = open + 1; i < text.Length; i++)
        {
            if (text[i] == '\\')
            {
                i++;
            }
            else if (text[i] == text[open])
            {
                return i;
            }
        }
        return text.Length;
    }

    private void Flush()
    {
        if (_pending.Length > 0)
        {
            _pieces.Add(new Piece(PieceKind.Text, _pending.ToString(), 0));
            _pending.Clear();
        }
    }
}
