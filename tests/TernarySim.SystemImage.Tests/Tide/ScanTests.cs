using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using TernarySim.SystemImage.Tests.Native;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.SystemImage.Tests.Tercet;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Tide;

/// <summary>os/bin/tide/scan.c without a screen: what it says about programs that the compiler takes, and about mistakes.</summary>
public sealed class ScanTests(ITestOutputHelper log)
{
    private static readonly Lazy<AssemblyOutput> Program = new(() => Build());

    private static AssemblyOutput Build([CallerFilePath] string here = "")
    {
        string tide = Path.Combine(LibraryHost.OsFolder, "bin", "tide");
        string edit = Path.Combine(LibraryHost.OsFolder, "bin", "edit");
        AssemblyOutput output = SystemBuilder.BuildProgram(
            [Path.Combine(Path.GetDirectoryName(here)!, "scan_test.c"), Path.Combine(tide, "scan.c"), Path.Combine(tide, "words.c"), Path.Combine(edit, "text.c")],
            NativeTools.LibFolder);
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        return output;
    }

    private NativeRun Look(IEnumerable<(string Name, string Text)> programs, params string[] more)
    {
        NativeMachine machine = NativeTools.Machine();
        machine.Write(@"C:\BIN\SCAN.EXE", Program.Value.Program!.ToTrytes());
        machine.Write(@"C:\HELP\TIDE.HLP", File.ReadAllText(TideSystem.HelpFile).ReplaceLineEndings("\n"));
        machine.Profiling = true;
        machine.Write(@"C:\BIN\SCAN.SYM", Program.Value.Symbols!.ToText());
        List<string> names = [];
        foreach ((string name, string text) in programs)
        {
            machine.Write(@"C:\T\" + name, text.ReplaceLineEndings("\n"));
            names.Add(name);
        }
        NativeRun run = machine.Run(@"C:\BIN\SCAN.EXE", [.. names, .. more]);
        log.WriteLine(run.Output + run.Profile);
        Assert.Equal(0, run.ExitCode);
        return run;
    }

    private string Mistakes(string program)
    {
        return Look([("P", program)]).Output;
    }

    [Theory]
    [InlineData("core")]
    [InlineData("data")]
    [InlineData("more")]
    [InlineData("classes")]
    [InlineData("watches")]
    [InlineData("events")]
    [InlineData("kinds")]
    [InlineData("system")]
    [InlineData("windows")]
    [InlineData("series")]
    [InlineData("graphics")]
    [InlineData("library")]
    public void A_program_that_the_compiler_takes_gets_no_mark(string file)
    {
        List<TercetCase> cases = [.. TercetTools.Cases("../Tercet/" + file).Where(one => !one.Expected.Contains(": error: ", StringComparison.Ordinal)
            && !one.Expected.Contains(": warning: ", StringComparison.Ordinal))];
        NativeRun run = Look(cases.Select((one, i) => ($"{i}", one.Source.Split("\n~~~~")[0] + "\n")));
        log.WriteLine($"{cases.Count} programs");
        Assert.Equal("", string.Join('\n', run.Output.Split('\n').Select(line => line.Split('(') is [string n, _] && int.TryParse(n, out int i) ? cases[i].Name + " " + line : line)));
    }

    [Fact]
    public void The_samples_and_the_examples_of_the_help_get_no_mark()
    {
        List<(string, string)> programs = [];
        foreach (string file in Directory.GetFiles(Path.Combine(LibraryHost.OsFolder, "samples"), "*.TCT"))
        {
            programs.Add((Path.GetFileName(file), File.ReadAllText(file)));
        }
        foreach (string page in File.ReadAllText(TideSystem.HelpFile).ReplaceLineEndings("\n").Split("\n= "))
        {
            int example = page.IndexOf("\n# Example\n", StringComparison.Ordinal);
            if (example >= 0)
            {
                programs.Add((page.Split(' ')[0], page[(example + 11)..page.LastIndexOf("{index", StringComparison.Ordinal)]));
            }
        }
        Assert.Equal("", Look(programs).Output);
    }

    [Fact]
    public void The_examples_of_the_book_get_no_mark()
    {
        string docs = Path.Combine(LibraryHost.OsFolder, "..", "docs");
        List<(string, string)> programs = [];
        foreach (string file in Directory.GetFiles(Path.Combine(docs, "book", "3-programming", "tercet"), "*.md").Append(Path.Combine(docs, "toolchain", "tercet.md")))
        {
            string text = File.ReadAllText(file).ReplaceLineEndings("\n");
            foreach (Match example in Regex.Matches(text, "```tercet\n(.*?)```\n(?:\n```(?:text|c)\n(.*?)```)?", RegexOptions.Singleline))
            {
                if (!Regex.IsMatch(example.Groups[2].Value, "error: |warning: "))
                {
                    programs.Add(($"{Path.GetFileNameWithoutExtension(file)}:{text[..example.Index].Count(c => c == '\n') + 1}:", example.Groups[1].Value));
                }
            }
        }
        log.WriteLine($"{programs.Count} programs");
        Assert.Equal("", string.Concat(programs.Chunk(60).Select(some => Look(some).Output)));
    }

    /// <summary>A program of so many lines with classes, functions, loops and watches.</summary>
    public static string Program500(int lines = 500)
    {
        string[] pattern =
        [
            "class Order%", "    let name: text", "    var price: decimal", "    var count = 0", "    new(name, price)", "",
            "    fun total(discount: int) -> decimal", "        if count > 10 then return price * count", "        return price * count - discount   # not much", "    end fun", "end class", "",
            "fun find_%(orders: list of Order%, wanted: text) -> int", "    var place = -1", "    for i in 0..orders.length - 1", "        if orders[i].name.upper() = wanted.upper()", "            place = i",
            "            say \"found {orders[i].name} at {i:3}, that is {orders[i].total(5)}\"", "        end if", "    end for", "    return place", "end fun", "",
        ];
        return string.Concat(Enumerable.Range(0, lines).Select(i => pattern[i % pattern.Length].Replace("%", $"{i / pattern.Length}") + "\n"));
    }

    [Fact]
    public void A_long_program_is_read_quickly()
    {
        long one = Look([("A", Program500(1).Replace("class", "say "))]).Cycles;
        NativeRun run = Look([("B", Program500(23 * 22))]);
        Assert.Equal("", run.Output);
        log.WriteLine($"{(run.Cycles - one) / 506} cycles for a line, with loading it");
        Assert.True((run.Cycles - one) / 506 < 8000);
    }

    [Theory]
    [InlineData("say \"a\nsay 1\n", "P(1): 0")]
    [InlineData("if yes\n    say 1\n", "P(1): 1 if")]
    [InlineData("fun f()\n    if yes\n        say 1\nend fun\nsay 2\n", "P(2): 1 if")]
    [InlineData("say 1\nend\n", "P(2): 3")]
    [InlineData("while yes\n    pass\nend for\n", "P(3): 2")]
    [InlineData("graphics fine\n    screen.show()\n", "P(1): 1 graphics")]
    [InlineData("let count2 = 1\nsay coutn2\n", "P(2,4): unknown coutn2 like count2")]
    [InlineData("say lenght(\"a\")\n", "P(1,4): unknown lenght like length")]
    [InlineData("say \"{abc}\"\nsay zzz\n", "P(2,4): unknown zzz")]
    public void A_mistake_is_found_where_it_is(string program, string expected)
    {
        Assert.Equal(expected, Mistakes(program).Trim());
    }
}
