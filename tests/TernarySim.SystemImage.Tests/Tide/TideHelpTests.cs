using System.Text.RegularExpressions;
using TernarySim.SystemImage.Tests.Native;
using TernarySim.SystemImage.Tests.Tercet;

namespace TernarySim.SystemImage.Tests.Tide;

/// <summary>C:\HELP\TIDE.HLP against the lists of words in the source of the compiler, and its examples against the compiler.</summary>
public sealed class TideHelpTests
{
    private static readonly string OsFolder = Shell.LibraryHost.OsFolder;

    private static string Source(string folder, string file)
    {
        return File.ReadAllText(Path.Combine(OsFolder, "bin", folder, file)).ReplaceLineEndings("\n");
    }

    /// <summary>The texts between quotes in the table that begins behind this piece of the source, only the first one of each { } when asked.</summary>
    private static IEnumerable<string> Table(string source, string beginning, bool firstOnly)
    {
        int start = source.IndexOf(beginning, StringComparison.Ordinal);
        Assert.True(start >= 0, "The compiler does not have this list any more: " + beginning);
        int end = source.IndexOf("};", start + beginning.Length, StringComparison.Ordinal);
        string pattern = firstOnly ? "\\{ \"([a-z_]+)\"" : "\"([a-z_]+)\"";
        string[] words = [.. Regex.Matches(source[start..end], pattern).Select(m => m.Groups[1].Value)];
        Assert.NotEmpty(words);
        return words;
    }

    /// <summary>Every word that the compiler knows, from its own tables.</summary>
    private static string[] Words()
    {
        string parse = Source("tercet", "parse.c");
        string types = Regex.Match(Source("edit", "syntax.c"), "tct_types\\[\\] = \"([A-Z ]+)\"").Groups[1].Value.ToLowerInvariant();
        IEnumerable<string> words =
        [
            .. Table(Source("tercet", "token.c"), "const words[] = {", false),
            .. Table(Source("tercet", "call.c"), "known_names[] = {", true).Where(word => !word.StartsWith("gui_", StringComparison.Ordinal)),
            .. Table(Source("tercet", "system.c"), "} values[] = {", true),
            .. Table(parse, "const closers[] = {", false).Where(word => word != "asm"),
            .. Table(parse, "const names[] = { \"exit\"", false),
            .. Table(parse, "    { \"read\", KIND_READ }", true),
            .. Regex.Matches(parse, "word\\(\"([a-z_]+)\"\\)").Select(m => m.Groups[1].Value).Where(word => word != "asm"),
            .. types.Split(' '),
            "error", "event", "interruptible",
        ];
        return [.. words.Distinct().Order(StringComparer.Ordinal)];
    }

    private static Dictionary<string, string> Pages()
    {
        string help = File.ReadAllText(Path.Combine(OsFolder, "disk", "HELP", "TIDE.HLP")).ReplaceLineEndings("\n");
        return ("\n" + help).Split("\n= ", StringSplitOptions.RemoveEmptyEntries).ToDictionary(page => page[..page.IndexOf(' ')]);
    }

    [Fact]
    public void Every_word_of_the_compiler_is_in_the_index_and_every_link_leads_to_a_page()
    {
        Dictionary<string, string> pages = Pages();
        string[] words = Words();
        Assert.True(words.Length > 150, $"only {words.Length} words were found in the source of the compiler");
        string[] missing = [.. words.Where(word => !Regex.IsMatch(pages["index"], @"\{\w+\|" + word + @"\}"))];
        Assert.True(missing.Length == 0, "not in the index: " + string.Join(' ', missing));
        foreach (Match link in pages.Values.SelectMany(page => Regex.Matches(page, @"\{(\w+)\|")))
        {
            Assert.Contains(link.Groups[1].Value, pages.Keys);
        }
        foreach (Match link in Regex.Matches(pages["index"], @"\{(\w+)\|(\w+)\}"))
        {
            Assert.True(Regex.IsMatch(pages[link.Groups[1].Value], $@"\b{link.Groups[2].Value}\b"), $"The page {link.Groups[1].Value} does not mention {link.Groups[2].Value}");
        }
    }

    /// <summary>The entry of a word is the first line of its page that has it in front of a gap: "abs(x)      the number without its sign".
    /// TIDE takes the list at the cursor and the hints in the last row from these lines, so none may be missing.</summary>
    [Fact]
    public void Every_word_has_a_line_with_its_form_and_its_meaning()
    {
        Dictionary<string, string> pages = Pages();
        List<string> wrong = [];
        foreach (Match link in Regex.Matches(pages["index"], @"\{(\w+)\|(\w+)\}"))
        {
            string page = pages[link.Groups[1].Value];
            string word = link.Groups[2].Value;
            string head = page[..Math.Max(0, page.IndexOf("\n# Example\n", StringComparison.Ordinal))];
            Match entry = head.Split('\n').Skip(1).Select(line => Regex.Match(line, "^(\\S.*?) {3,}(\\S.*)$"))
                .FirstOrDefault(m => m.Success && Regex.IsMatch(m.Groups[1].Value, $@"\b{word}\b")) ?? Match.Empty;
            if (!entry.Success || entry.Groups[1].Length > 34 || entry.Groups[2].Length > 43)
            {
                wrong.Add($"{word}: {entry.Value}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
    }

    [Fact]
    public void Every_page_is_short_and_its_example_is_correct()
    {
        NativeMachine machine = TercetTools.Machine();
        List<string> wrong = [];
        foreach ((string name, string page) in Pages())
        {
            string[] lines = page.TrimEnd('\n').Split('\n');
            wrong.AddRange(lines.Skip(1).Where(line => line.Length > 77 && !line.Contains("{", StringComparison.Ordinal)).Select(line => $"{name}: too long: {line}"));
            if (name.StartsWith("e_", StringComparison.Ordinal) || name is "index" or "tide" or "keys" or "errors" or "lesson" or "debug" or "watches")
            {
                continue;
            }
            int example = page.IndexOf("\n# Example\n", StringComparison.Ordinal);
            if (example < 0)
            {
                wrong.Add($"{name}: no example");
                continue;
            }
            machine.Write(@"C:\T\A.TCT", page[(example + 11)..page.LastIndexOf("{index", StringComparison.Ordinal)]);
            NativeRun run = machine.Run(TercetTools.Tct, "/C", "A.TCT");
            if (run.ExitCode != 0 || run.Output.Contains("warning", StringComparison.Ordinal))
            {
                wrong.Add($"{name}: {run.Output}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
    }
}
