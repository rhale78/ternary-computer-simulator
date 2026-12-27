namespace TernarySim.SystemImage;

/// <summary>Which key of a US keyboard types a character. Codes follow the keyboard table of docs/spec/02-machine.md.</summary>
public static class KeyMap
{
    public const int Backspace = 8;
    public const int Tab = 9;
    public const int Enter = 13;
    public const int Escape = 27;
    public const int F1 = 96;

    private const string Plain = "-=[]\\;'`,./";
    private const string Shifted = "_+{}|:\"~<>?";
    private const string ShiftedDigits = ")!@#$%^&*(";

    /// <summary>Characters without a key of their own get code 0; programs then see only the character.</summary>
    public static (int Code, int Character, bool Shift) For(char c)
    {
        switch (c)
        {
            case '\n':
            case '\r':
                return (Enter, 13, false);
            case '\t':
                return (Tab, 9, false);
            case '\b':
                return (Backspace, 8, false);
            case '\u001b':
                return (Escape, 27, false);
            case ' ':
                return (32, ' ', false);
        }
        if (char.IsAsciiLetter(c))
        {
            return (char.ToUpperInvariant(c), c, char.IsAsciiLetterUpper(c));
        }
        if (char.IsAsciiDigit(c))
        {
            return (c, c, false);
        }
        int digit = ShiftedDigits.IndexOf(c);
        if (digit >= 0)
        {
            return ('0' + digit, c, true);
        }
        int plain = Plain.IndexOf(c);
        if (plain >= 0)
        {
            return (108 + plain, c, false);
        }
        int shifted = Shifted.IndexOf(c);
        return shifted >= 0 ? (108 + shifted, c, true) : (0, c, false);
    }
}
