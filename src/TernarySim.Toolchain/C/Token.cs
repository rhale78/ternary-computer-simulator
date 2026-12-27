namespace TernarySim.Toolchain.C;

internal enum TokenKind : byte
{
    End,
    Identifier,
    Number,
    Character,
    String,
    Punctuator,

    /// <summary>A stray character. Harmless in code that #if removes, an error anywhere else.</summary>
    Bad,
}

/// <summary>Names a macro that must not be expanded again in this token, so that recursive macros stop.</summary>
internal sealed record HideSet(string Name, HideSet? Next)
{
    /// <summary>Length of the list from here on.</summary>
    public int Count { get; } = 1 + (Next?.Count ?? 0);

    public static bool Contains(HideSet? set, string name)
    {
        for (HideSet? item = set; item is not null; item = item.Next)
        {
            if (item.Name == name)
            {
                return true;
            }
        }
        return false;
    }

    public static HideSet? Union(HideSet? first, HideSet? second)
    {
        HideSet? result = second;
        for (HideSet? item = first; item is not null; item = item.Next)
        {
            if (!Contains(second, item.Name))
            {
                result = new HideSet(item.Name, result);
            }
        }
        return result;
    }
}

internal sealed class Token
{
    public required TokenKind Kind { get; init; }

    /// <summary>The source spelling; for a string the text between the quotes, still escaped.</summary>
    public required string Text { get; init; }

    public required string File { get; init; }

    public required int Line { get; init; }

    public bool StartsLine { get; init; }

    public bool SpaceBefore { get; init; }

    /// <summary>Value of a number or character constant; for a float the word it is stored in.</summary>
    public int Value { get; init; }

    public bool IsFloat { get; init; }

    /// <summary>Decoded characters of a string literal, without the final 0.</summary>
    public int[]? Characters { get; init; }

    public HideSet? Hidden { get; init; }

    public bool Is(string text)
    {
        return Kind is TokenKind.Punctuator or TokenKind.Identifier && Text == text;
    }

    public Token With(string file, int line, bool startsLine, bool spaceBefore, HideSet? hidden)
    {
        return new Token
        {
            Kind = Kind,
            Text = Text,
            File = file,
            Line = line,
            StartsLine = startsLine,
            SpaceBefore = spaceBefore,
            Value = Value,
            IsFloat = IsFloat,
            Characters = Characters,
            Hidden = hidden,
        };
    }

    /// <summary>The token as it would be written in the source.</summary>
    public string Spelling
    {
        get
        {
            return Kind == TokenKind.String ? "\"" + Text + "\"" : Text;
        }
    }
}

/// <summary>Collects messages. Compilation stops by <see cref="TooManyErrors"/> when there are more than anyone will read.</summary>
internal sealed class DiagnosticBag
{
    private const int MaxErrors = 20;

    private readonly HashSet<(string, int, string)> _seen = [];

    public List<Diagnostic> Items { get; } = [];

    public int ErrorCount { get; private set; }

    public void Error(string file, int line, string message)
    {
        if (!_seen.Add((file, line, message)))
        {
            return;
        }
        Items.Add(new Diagnostic(file, line, message, true));
        ErrorCount++;
        if (ErrorCount >= MaxErrors)
        {
            throw new TooManyErrors();
        }
    }

    public void Error(Token at, string message)
    {
        Error(at.File, at.Line, message);
    }

    public void Warn(string file, int line, string message)
    {
        if (_seen.Add((file, line, message)))
        {
            Items.Add(new Diagnostic(file, line, message, false));
        }
    }

    public void Warn(Token at, string message)
    {
        Warn(at.File, at.Line, message);
    }
}

internal sealed class TooManyErrors : Exception;
