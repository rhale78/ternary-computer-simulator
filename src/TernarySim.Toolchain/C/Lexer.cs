using System.Text;
using TernarySim.Core;

namespace TernarySim.Toolchain.C;

/// <summary>Phase 1: characters to tokens. Comments vanish; line starts are remembered for the preprocessor.</summary>
internal sealed class Lexer
{
    private static readonly string[] LongPunctuators =
    [
        "<=>", "<<=", ">>=", "...",
        "??", "->", "++", "--", "<<", ">>", "<=", ">=", "==", "!=", "&&", "||",
        "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "@=", "##",
    ];

    private const string ShortPunctuators = "+-*/%&|^~!<>=?:;,.()[]{}#@";

    private static readonly string[] OneCharacter = BuildOneCharacter();

    private readonly string _file;
    private readonly string _text;
    private readonly DiagnosticBag _bag;
    private readonly Dictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> _names;
    private int _at;
    private int _line = 1;

    private Lexer(SourceText source, DiagnosticBag bag)
    {
        _file = source.Path;
        _text = source.Text;
        _bag = bag;
        _names = new Dictionary<string, string>().GetAlternateLookup<ReadOnlySpan<char>>();
    }

    public static List<Token> Tokenize(SourceText source, DiagnosticBag bag)
    {
        return new Lexer(source, bag).Run();
    }

    private List<Token> Run()
    {
        List<Token> tokens = new(_text.Length / 4);
        bool startsLine = true;
        bool space = false;
        if (_text.Length > 0 && _text[0] == '\uFEFF')
        {
            _at = 1;
        }
        while (_at < _text.Length)
        {
            char c = _text[_at];
            if (c == '\n')
            {
                _line++;
                _at++;
                startsLine = true;
                space = false;
                continue;
            }
            if (c is ' ' or '\t' or '\r' or '\f' or '\v')
            {
                _at++;
                space = true;
                continue;
            }
            if (c == '\\' && IsLineSplice())
            {
                space = true;
                continue;
            }
            if (c == '/' && Peek(1) == '/')
            {
                SkipLineComment();
                space = true;
                continue;
            }
            if (c == '/' && Peek(1) == '*')
            {
                SkipBlockComment();
                space = true;
                continue;
            }
            tokens.Add(Next(c, startsLine, space));
            startsLine = false;
            space = false;
        }
        tokens.Add(Make(TokenKind.End, "", _line, true, false));
        return tokens;
    }

    private char Peek(int ahead)
    {
        return _at + ahead < _text.Length ? _text[_at + ahead] : '\0';
    }

    /// <summary>A backslash at the end of a line joins it with the next one.</summary>
    private bool IsLineSplice()
    {
        int skip = Peek(1) == '\r' ? 2 : 1;
        if (Peek(skip) != '\n')
        {
            return false;
        }
        _at += skip + 1;
        _line++;
        return true;
    }

    private void SkipLineComment()
    {
        while (_at < _text.Length && _text[_at] != '\n')
        {
            _at++;
        }
    }

    private void SkipBlockComment()
    {
        int startLine = _line;
        _at += 2;
        while (_at < _text.Length)
        {
            if (_text[_at] == '*' && Peek(1) == '/')
            {
                _at += 2;
                return;
            }
            if (_text[_at] == '\n')
            {
                _line++;
            }
            _at++;
        }
        _bag.Error(_file, startLine, "this /* comment never ends; add */");
    }

    private Token Make(TokenKind kind, string text, int line, bool startsLine, bool space, int value = 0, int[]? characters = null)
    {
        return new Token
        {
            Kind = kind,
            Text = text,
            File = _file,
            Line = line,
            StartsLine = startsLine,
            SpaceBefore = space,
            Value = value,
            Characters = characters,
        };
    }

    private Token Next(char c, bool startsLine, bool space)
    {
        if (char.IsAsciiLetter(c) || c == '_')
        {
            int start = _at;
            while (_at < _text.Length && (char.IsAsciiLetterOrDigit(_text[_at]) || _text[_at] == '_'))
            {
                _at++;
            }
            ReadOnlySpan<char> span = _text.AsSpan(start, _at - start);
            if (!_names.TryGetValue(span, out string? name))
            {
                name = span.ToString();
                _names[span] = name;
            }
            return Make(TokenKind.Identifier, name, _line, startsLine, space);
        }
        if (char.IsAsciiDigit(c) || (c == '.' && char.IsAsciiDigit(Peek(1))))
        {
            return FloatEnd() is int end and > 0 ? Float(end, startsLine, space) : Number(startsLine, space);
        }
        if (c is '"' or '\'')
        {
            return Quoted(c, startsLine, space);
        }
        foreach (string punctuator in LongPunctuators)
        {
            if (punctuator[0] == c && string.CompareOrdinal(_text, _at, punctuator, 0, punctuator.Length) == 0)
            {
                _at += punctuator.Length;
                return Make(TokenKind.Punctuator, punctuator, _line, startsLine, space);
            }
        }
        _at++;
        if (ShortPunctuators.Contains(c))
        {
            return Make(TokenKind.Punctuator, OneCharacter[c], _line, startsLine, space);
        }
        return Make(TokenKind.Bad, c.ToString(), _line, startsLine, space);
    }

    /// <summary>Where the float ends that starts here, or 0 when it is a whole number: a float has a point or an exponent.</summary>
    private int FloatEnd()
    {
        bool prefixed = _text[_at] == '0' && char.IsAsciiLetter(Peek(1)) && Peek(1) is not ('e' or 'E');
        if (prefixed)
        {
            return 0;
        }
        int at = _at;
        while (at < _text.Length && char.IsAsciiDigit(_text[at]))
        {
            at++;
        }
        bool isFloat = at < _text.Length && _text[at] == '.';
        if (isFloat)
        {
            at++;
            while (at < _text.Length && char.IsAsciiDigit(_text[at]))
            {
                at++;
            }
        }
        if (at < _text.Length && _text[at] is 'e' or 'E')
        {
            int digit = at + 1 < _text.Length && _text[at + 1] is '+' or '-' ? at + 2 : at + 1;
            if (digit < _text.Length && char.IsAsciiDigit(_text[digit]))
            {
                isFloat = true;
                at = digit;
            }
        }
        while (at < _text.Length && (char.IsAsciiLetterOrDigit(_text[at]) || _text[at] == '_'))
        {
            at++;
        }
        return isFloat ? at : 0;
    }

    private Token Float(int end, bool startsLine, bool space)
    {
        string text = _text[_at..end];
        _at = end;
        string digits = text[^1] is 'f' or 'F' or 'l' or 'L' ? text[..^1] : text;
        if (!TernaryFloat.TryParse(digits, out int value))
        {
            _bag.Error(_file, _line, value == 0 ? $"'{text}' is not a number" : $"'{text}' is too large for a float (at most 1.8e19)");
        }
        return new Token
        {
            Kind = TokenKind.Number,
            Text = text,
            File = _file,
            Line = _line,
            StartsLine = startsLine,
            SpaceBefore = space,
            Value = value,
            IsFloat = true,
        };
    }

    private Token Number(bool startsLine, bool space)
    {
        int start = _at;
        bool signDigits = _text[_at] == '0' && (Peek(1) is 't' or 'T') && (Peek(2) is '+' or '-');
        if (signDigits)
        {
            // 0t+-0 spells the digits as signs. Only a literal that starts that way does, so 0t11-1 is still a subtraction.
            _at += 2;
            while (Peek(0) is '+' or '-' or '0' or '1' or 'T' or 't')
            {
                _at++;
            }
        }
        else
        {
            while (_at < _text.Length && (char.IsAsciiLetterOrDigit(_text[_at]) || _text[_at] == '_'))
            {
                _at++;
            }
        }
        string text = _text[start.._at];
        string digits = text;
        bool prefixed = text.Length > 1 && text[0] == '0' && char.IsAsciiLetter(text[1]);
        if (!prefixed)
        {
            digits = text.TrimEnd('l', 'L');
            if (digits.Length > 0 && digits[^1] is 'u' or 'U')
            {
                _bag.Error(_file, _line, "the suffix U is not available: balanced ternary has no unsigned numbers, every number already has its sign inside");
                digits = digits.TrimEnd('u', 'U', 'l', 'L');
            }
        }
        if (!T3.TryParse(digits, out int value))
        {
            bool onlyDigits = digits.All(char.IsAsciiDigit) || prefixed;
            _bag.Error(_file, _line, onlyDigits
                ? $"'{text}' is not a number that fits a word (at most 193710244), or it has a wrong digit"
                : $"'{text}' is not a number");
        }
        return Make(TokenKind.Number, text, _line, startsLine, space, value);
    }

    private Token Quoted(char quote, bool startsLine, bool space)
    {
        int line = _line;
        _at++;
        int start = _at;
        List<int> characters = [];
        while (true)
        {
            if (_at >= _text.Length || _text[_at] == '\n')
            {
                // An apostrophe in a comment-like line removed by #if must not stop the compilation, so this is a Bad token.
                return Make(TokenKind.Bad, quote.ToString(), line, startsLine, space);
            }
            if (_text[_at] == quote)
            {
                break;
            }
            if (_text[_at] == '\\')
            {
                if (IsLineSplice())
                {
                    continue;
                }
                characters.Add(Escape());
                continue;
            }
            if (Rune.TryGetRuneAt(_text, _at, out Rune rune))
            {
                characters.Add(rune.Value);
                _at += rune.Utf16SequenceLength;
            }
            else
            {
                characters.Add(_text[_at]);
                _at++;
            }
        }
        string text = _text[start.._at];
        _at++;
        for (int i = 0; i < characters.Count; i++)
        {
            if (characters[i] > T3.TryteMax)
            {
                _bag.Warn(_file, line, $"character U+{characters[i]:X4} does not fit a tryte (at most 9841)");
                characters[i] = T3.Wrap9(characters[i]);
            }
        }
        if (quote == '"')
        {
            return Make(TokenKind.String, text, line, startsLine, space, 0, characters.ToArray());
        }
        if (characters.Count != 1)
        {
            _bag.Error(_file, line, "a character constant holds exactly one character; use \"...\" for text");
        }
        return Make(TokenKind.Character, "'" + text + "'", line, startsLine, space, characters.Count > 0 ? characters[0] : 0);
    }

    private int Escape()
    {
        _at++;
        char c = Peek(0);
        _at++;
        switch (c)
        {
            case 'n':
                return 10;
            case 'r':
                return 13;
            case 't':
                return 9;
            case 'b':
                return 8;
            case 'a':
                return 7;
            case 'e':
                return 27;
            case 'f':
                return 12;
            case 'v':
                return 11;
            case '0':
                return 0;
            case '\\':
            case '"':
            case '\'':
            case '?':
                return c;
            case 'u' when Peek(0) == '{':
            {
                int end = _text.IndexOf('}', _at);
                if (end > 0 && int.TryParse(_text.AsSpan(_at + 1, end - _at - 1), System.Globalization.NumberStyles.HexNumber, null, out int code))
                {
                    _at = end + 1;
                    return code;
                }
                break;
            }
        }
        _bag.Error(_file, _line, $"unknown escape \\{c}; use \\n \\r \\t \\b \\a \\e \\0 \\\\ \\\" \\' or \\u{{2550}}");
        return 0;
    }

    private static string[] BuildOneCharacter()
    {
        string[] result = new string[128];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = ((char)i).ToString();
        }
        return result;
    }
}
