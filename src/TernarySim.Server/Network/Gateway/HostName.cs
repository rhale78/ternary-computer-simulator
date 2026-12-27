namespace TernarySim.Server.Network.Gateway;

/// <summary>Which texts are host names. Whatever could be an address in some spelling is none.</summary>
internal static class HostName
{
    private const int MaxLength = 253;
    private const int MaxLabel = 63;

    /// <summary>
    /// At least two parts of letters, digits, dashes and underscores, the last one beginning with a letter: that leaves out 127.1, 0x7f.1 and
    /// 2130706433, which the resolver of the host would take for addresses. The name comes back in small letters and without the point at its end.
    /// </summary>
    public static bool TryClean(string text, out string name)
    {
        name = string.Empty;
        string plain = text.EndsWith('.') ? text[..^1] : text;
        string[] labels = plain.Split('.');
        if (plain.Length > MaxLength || labels.Length < 2 || !labels.All(IsLabel) || !char.IsAsciiLetter(labels[^1][0]))
        {
            return false;
        }
        name = plain.ToLowerInvariant();
        return true;
    }

    private static bool IsLabel(string label)
    {
        return label.Length is > 0 and <= MaxLabel && label[0] != '-' && label[^1] != '-' && label.All((char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    }
}
