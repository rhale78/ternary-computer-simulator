using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using TernarySim.Hardware.Chips;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>
/// The texts say how large the board is and how fast. docs/numbers.json has all these numbers, each with a name, and in a text the name stands behind the
/// number in a comment: <c>17,349&lt;!--=board.gates--&gt;</c>. After a change of a chip, two commands put everything right:
/// <c>tern bench --sizes --texts docs/numbers.json</c> and <c>node tools/numbers.mjs</c>.
/// </summary>
public sealed partial class CountsInTextsTests
{
    private const string Repair = "Run: tern bench --sizes --texts docs/numbers.json, then node tools/numbers.mjs";

    [Fact]
    public void The_file_of_numbers_knows_the_circuits_of_today()
    {
        Dictionary<string, string> written = Read("counted");
        SortedDictionary<string, string> counted = NumbersForTexts.Count();
        List<string> wrong = [.. counted.Keys.Union(written.Keys)
            .Where(name => counted.GetValueOrDefault(name) != written.GetValueOrDefault(name))
            .Select(name => $"{name}: {written.GetValueOrDefault(name) ?? "missing"} in the file, {counted.GetValueOrDefault(name) ?? "gone"} now")];
        Assert.True(wrong.Count == 0, Repair + "\n" + string.Join('\n', wrong.Take(20)));
    }

    [Fact]
    public void The_texts_have_the_numbers_of_the_file()
    {
        Dictionary<string, string> numbers = Read("counted");
        foreach ((string name, string number) in Read("measured"))
        {
            numbers.Add(name, number);
        }
        string root = Root();
        List<string> files = [Path.Combine(root, "README.md"), .. Directory.GetFiles(Path.Combine(root, "docs"), "*.md", SearchOption.AllDirectories)];
        List<string> wrong = [];
        int named = 0;
        foreach (string file in files)
        {
            foreach (Match match in Named().Matches(File.ReadAllText(file)))
            {
                named++;
                string name = match.Groups["name"].Value;
                if (numbers.GetValueOrDefault(name) != match.Groups["number"].Value)
                {
                    wrong.Add($"{Path.GetRelativePath(root, file)}: {match.Value}, and the file has {numbers.GetValueOrDefault(name) ?? "no such name"}");
                }
            }
        }
        Assert.True(wrong.Count == 0, Repair + "\n" + string.Join('\n', wrong.Take(20)));
        Assert.True(named > 150, $"Only {named} numbers have a name.");
        // The front page is what everybody reads.
        foreach (string name in (string[])["board.gates", "board.flops", "board.transistors", "board.ns", "fast.gates", "fast.ns"])
        {
            Assert.Contains($"{numbers[name]}<!--={name}-->", File.ReadAllText(files[0]), StringComparison.Ordinal);
        }
    }

    private static Dictionary<string, string> Read(string part)
    {
        using JsonDocument file = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "docs", "numbers.json")));
        return file.RootElement.GetProperty(part).EnumerateObject().ToDictionary(
            number => number.Name,
            number => (number.Value.ValueKind == JsonValueKind.Object ? number.Value.GetProperty("value") : number.Value).GetString()!);
    }

    [GeneratedRegex(@"(?<number>\d[\d,.]*\d|\d)?<!--=(?<name>[^>]*?)-->")]
    private static partial Regex Named();

    private static string Root([CallerFilePath] string here = "")
    {
        return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));
    }
}
