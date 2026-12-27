using System.Globalization;
using System.Text;
using TernarySim.Core;

namespace TernarySim.Toolchain.Asm;

internal enum TokenKind
{
    EndOfLine,
    Identifier,

    /// <summary>A number or character constant; see <see cref="Lexer.Number"/>.</summary>
    Number,

    /// <summary>A quoted string; see <see cref="Lexer.StringTrytes"/>.</summary>
    String,

    /// <summary>A single character; see <see cref="Lexer.Mark"/>.</summary>
    Mark,
}

/// <summary>
/// Splits one source text into tokens, line by line. It holds the current token and creates no objects for
/// ordinary code. The end of a line is only passed by <see cref="NextLine"/>, so recovering from an error
/// is simply going to the next line.
/// </summary>
internal sealed class Lexer(string text)
{
    private int _position;
    private int _start;

    /// <summary>Number of the current line, from 1. It is 0 before the first call of <see cref="NextLine"/>.</summary>
    public int Line { get; private set; }

    public TokenKind Kind { get; private set; }

    public ReadOnlySpan<char> Text => text.AsSpan(_start, _position - _start);

    public int Number { get; private set; }

    /// <summary>The current number was written with a point or an exponent, and <see cref="Number"/> is a <see cref="TernaryFloat"/>.</summary>
    public bool IsReal { get; private set; }

    public char Mark { get; private set; }

    public List<short> StringTrytes { get; } = [];

    /// <summary>The characters of the string, also those that do not fit in a tryte. Those are only read when <see cref="AllowsWide"/> is set.</summary>
    public List<int> StringPoints { get; } = [];

    /// <summary>Lets characters above U+2671 through until the end of the line.</summary>
    public bool AllowsWide { get; set; }

    /// <summary>Goes to the start of the next line. False at the end of the text.</summary>
    public bool NextLine()
    {
        AllowsWide = false;
        if (Line == 0)
        {
            _position = text.StartsWith('\uFEFF') ? 1 : 0;
        }
        else
        {
            int end = text.IndexOf('\n', _position);
            if (end < 0)
            {
                _position = text.Length;
                return false;
            }
            _position = end + 1;
        }
        Line++;
        return _position < text.Length;
    }

    public void Advance()
    {
        SkipBlanks();
        _start = _position;
        if (_position >= text.Length || text[_position] is '\n' or ';')
        {
            Kind = TokenKind.EndOfLine;
            return;
        }
        char c = text[_position];
        if (IsNameStart(c))
        {
            _position++;
            while (_position < text.Length && IsNamePart(text[_position]))
            {
                _position++;
            }
            Kind = TokenKind.Identifier;
        }
        else if (char.IsAsciiDigit(c))
        {
            ReadNumber();
        }
        else if (c == '"')
        {
            ReadString();
        }
        else if (c == '\'')
        {
            ReadCharacter();
        }
        else if ("+-*/%()[],:$@".Contains(c))
        {
            _position++;
            Kind = TokenKind.Mark;
            Mark = c;
        }
        else
        {
            throw new AsmException(Unexpected(c));
        }
    }

    public bool Is(char mark)
    {
        return Kind == TokenKind.Mark && Mark == mark;
    }

    /// <summary>Whether this character comes next, after blanks.</summary>
    public bool IsFollowedBy(char c)
    {
        SkipBlanksAhead(out int next);
        return next < text.Length && text[next] == c;
    }

    /// <summary>The untouched rest of the line after the current token, comment included.</summary>
    public string RestOfLine()
    {
        int end = text.IndexOf('\n', _position);
        end = end < 0 ? text.Length : end;
        string rest = text[_position..end];
        _position = end;
        Kind = TokenKind.EndOfLine;
        return rest.TrimEnd('\r');
    }

    /// <summary>The current token for use in a message.</summary>
    public string Describe()
    {
        return Kind == TokenKind.EndOfLine ? "the end of the line" : $"'{Text}'";
    }

    public static bool IsNameStart(char c)
    {
        return char.IsAsciiLetter(c) || c is '_' or '.';
    }

    public static bool IsNamePart(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '_' or '.';
    }

    private void SkipBlanks()
    {
        SkipBlanksAhead(out _position);
    }

    private void SkipBlanksAhead(out int next)
    {
        next = _position;
        while (next < text.Length && text[next] is ' ' or '\t' or '\r')
        {
            next++;
        }
    }

    private void ReadNumber()
    {
        Kind = TokenKind.Number;
        IsReal = false;
        if (TryReadReal())
        {
            return;
        }
        // 0t+-0 spells the digits as signs. Only a literal that starts that way does, so 0t1-1 is a subtraction, as in Tern C.
        bool signDigits = text[_position] == '0' && _position + 2 < text.Length && text[_position + 1] is 't' or 'T'
            && text[_position + 2] is '+' or '-';
        long value = 0;
        bool plain = true;
        while (_position < text.Length)
        {
            char c = text[_position];
            if (!IsNamePart(c) && !(signDigits && c is '+' or '-'))
            {
                break;
            }
            if (char.IsAsciiDigit(c))
            {
                value = Math.Min((value * 10) + (c - '0'), int.MaxValue);
            }
            else
            {
                plain = false;
            }
            _position++;
        }
        if (plain)
        {
            if (value > T3.WordMax)
            {
                throw new AsmException($"{Text} does not fit in a word; the largest number is {T3.WordMax}.");
            }
            Number = (int)value;
            return;
        }
        string literal = Text.ToString();
        if (!T3.TryParse(literal, out int parsed))
        {
            throw new AsmException(BadNumber(literal));
        }
        Number = parsed;
    }

    /// <summary>Digits with a point, an exponent or both: 2.5, 1e-3, 6.02E23.</summary>
    private bool TryReadReal()
    {
        int at = SkipDigits(_position);
        bool isReal = false;
        if (at < text.Length && text[at] == '.')
        {
            int after = SkipDigits(at + 1);
            isReal = after > at + 1;
            at = isReal ? after : at;
        }
        if (at < text.Length && text[at] is 'e' or 'E')
        {
            int digits = at + 1 < text.Length && text[at + 1] is '+' or '-' ? at + 2 : at + 1;
            int after = SkipDigits(digits);
            isReal = isReal || after > digits;
            at = after > digits ? after : at;
        }
        if (!isReal || (at < text.Length && IsNamePart(text[at])))
        {
            return false;
        }
        _position = at;
        IsReal = true;
        if (!TernaryFloat.TryParse(Text.ToString(), out int word))
        {
            throw new AsmException($"{Text} is too large for a number with a point; the largest is about 1.8e19.");
        }
        Number = word;
        return true;
    }

    private int SkipDigits(int at)
    {
        while (at < text.Length && char.IsAsciiDigit(text[at]))
        {
            at++;
        }
        return at;
    }

    private static string BadNumber(string literal)
    {
        string rule = literal.Length > 1 && literal[0] == '0'
            ? char.ToLowerInvariant(literal[1]) switch
            {
                't' => "0t is followed by the digits T, 0 and 1 (or -, 0 and +). Put a space before an operator",
                'z' => "0z is followed by base-27 digits: M to Z for -13 to -1 (without O), 0 to 9, A to D",
                'x' => "0x is followed by the digits 0 to 9 and A to F",
                _ => "a name cannot start with a digit",
            }
            : "a name cannot start with a digit";
        return $"'{literal}' is not a number that fits in a word: {rule}.";
    }

    private void ReadCharacter()
    {
        _position++;
        if (_position >= text.Length || text[_position] is '\n' or '\r' or '\'')
        {
            throw new AsmException("An empty character constant. Write a character between single quotes, such as 'A', or '\\'' for the quote itself.");
        }
        IsReal = false;
        Number = ReadOneCharacter();
        if (_position >= text.Length || text[_position] != '\'')
        {
            throw new AsmException("A character constant holds one character and ends with a single quote. Use double quotes for text.");
        }
        _position++;
        Kind = TokenKind.Number;
    }

    private void ReadString()
    {
        StringTrytes.Clear();
        StringPoints.Clear();
        _position++;
        while (true)
        {
            if (_position >= text.Length || text[_position] is '\n' or '\r')
            {
                throw new AsmException("The text is not closed. Add a double quote at its end.");
            }
            if (text[_position] == '"')
            {
                _position++;
                Kind = TokenKind.String;
                return;
            }
            int point = ReadOneCharacter();
            StringPoints.Add(point);
            StringTrytes.Add((short)point);
        }
    }

    private int ReadOneCharacter()
    {
        char c = text[_position];
        if (c == '\\')
        {
            return ReadEscape();
        }
        if (Rune.TryGetRuneAt(text, _position, out Rune rune))
        {
            _position += rune.Utf16SequenceLength;
            return CheckCodePoint(rune.Value);
        }
        throw new AsmException("The text holds a broken Unicode character. Save the file as UTF-8.");
    }

    private int ReadEscape()
    {
        char c = _position + 1 < text.Length ? text[_position + 1] : '\n';
        _position += 2;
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
            case '0':
                return 0;
            case '\\':
            case '"':
            case '\'':
                return c;
            case 'u':
            {
                int close = _position < text.Length && text[_position] == '{' ? text.IndexOf('}', _position) : -1;
                if (close < 0 || !int.TryParse(text.AsSpan(_position + 1, close - _position - 1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int code) || code < 0)
                {
                    throw new AsmException("Write a code point as \\u{2550}, in hexadecimal.");
                }
                _position = close + 1;
                return CheckCodePoint(code);
            }
            default:
                // Stay on this line, so that the next one is still read.
                _position = c == '\n' ? _position - 1 : _position;
                throw new AsmException($"Unknown escape \\{(c is '\n' or '\r' ? "" : c)}. Known are \\n \\r \\t \\b \\a \\e \\0 \\\\ \\\" \\' and \\u{{2550}}.");
        }
    }

    private int CheckCodePoint(int code)
    {
        if (code > T3.TryteMax && !(AllowsWide && code <= 0x10FFFF))
        {
            throw new AsmException($"Character U+{code:X4} does not fit in a tryte; the highest is U+{T3.TryteMax:X4}.");
        }
        return code;
    }

    private static string Unexpected(char c)
    {
        string hint = c switch
        {
            '\u201C' or '\u201D' or '\u2018' or '\u2019' => " Use straight quotes.",
            '#' => " Constants need no # here.",
            '\\' => " A macro argument only works inside the macro.",
            '=' => " Define a constant with .equ name, value.",
            _ => "",
        };
        return $"Unexpected character '{c}'.{hint}";
    }
}
