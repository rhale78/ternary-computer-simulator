using System.Text;
using System.Text.RegularExpressions;
using TernarySim.Toolchain;
using TernarySim.Toolchain.C;

namespace TernarySim.SystemImage;

public static partial class SystemBuilder
{
    /// <summary>The compiled C library that the native compiler adds to every program, or null when it has errors.</summary>
    public static SourceText? BuildLibrary(string libFolder, List<Diagnostic> problems)
    {
        CompilerOutput output = ProgramBuilder.CompileLibrary(libFolder);
        problems.AddRange(output.Diagnostics);
        return output.Success
            ? new SourceText("libc.asm", "; libc.asm - the C library, compiled. Made by the system build from the .C files beside it.\n"
                + Columns().Replace(output.Assembly.Replace("\r\n", "\n"), match => match.Groups[1].Value.Length > 0 ? $" {match.Groups[1].Value} " : " "))
            : null;
    }

    /// <summary>
    /// The text of LIBC.IDX: one line "name offset length" for every global label, sorted by name (ordinal), where offset
    /// and length are the characters of its .func block in LIBC.ASM. ASM.EXE reads single functions with it.
    /// </summary>
    public static string IndexLibrary(string assembly)
    {
        SortedDictionary<string, string> places = new(StringComparer.Ordinal);
        foreach (Match block in LibraryBlock().Matches(assembly))
        {
            foreach (Match label in GlobalLabel().Matches(block.Value))
            {
                places[label.Groups[1].Value] = $"{block.Index} {block.Length}";
            }
        }
        StringBuilder text = new();
        foreach (KeyValuePair<string, string> place in places)
        {
            text.Append(place.Key).Append(' ').Append(place.Value).Append('\n');
        }
        return text.ToString();
    }

    // The blanks that line up the columns are a third of the text, and ASM.EXE has to read them for every program.
    [GeneratedRegex(@"^[ \t]+(?:([^\s""';]+)[ \t]+(?=\S))?", RegexOptions.Multiline)]
    private static partial Regex Columns();

    [GeneratedRegex(@"^[ \t]*\.func\b.*?^[ \t]*\.endfunc[^\n]*\n", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex LibraryBlock();

    [GeneratedRegex(@"^[ \t]*([A-Za-z_][A-Za-z0-9_.]*):", RegexOptions.Multiline)]
    private static partial Regex GlobalLabel();
}
