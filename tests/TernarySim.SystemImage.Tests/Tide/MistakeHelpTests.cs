using TernarySim.SystemImage.Tests.Edit;
using TernarySim.SystemImage.Tests.Native;
using TernarySim.SystemImage.Tests.Tercet;

namespace TernarySim.SystemImage.Tests.Tide;

/// <summary>The pages of TIDE.HLP about mistakes, "= e_...": the second line is the message of the compiler with ... for what differs.</summary>
public sealed class MistakeHelpTests
{
    private sealed record Page(string Name, string[] Pattern, string Wrong, string Right);

    private static List<Page> Pages()
    {
        List<Page> pages = [];
        foreach (string text in File.ReadAllText(TideSystem.HelpFile).ReplaceLineEndings("\n").Split("\n= ").Where(page => page.StartsWith("e_", StringComparison.Ordinal)))
        {
            string[] lines = text.Split('\n');
            Assert.StartsWith("Message: ", lines[1]);
            int wrong = text.IndexOf("\n# Wrong\n", StringComparison.Ordinal);
            int right = text.IndexOf("\n# Right\n", StringComparison.Ordinal);
            pages.Add(new Page(text.Split(' ')[0], lines[1][9..].Split("...", StringSplitOptions.RemoveEmptyEntries), text[(wrong + 9)..(right + 1)],
                text[(right + 9)..text.LastIndexOf("{errors", StringComparison.Ordinal)]));
        }
        return pages;
    }

    private static bool Fits(Page page, string message)
    {
        int at = 0;
        foreach (string part in page.Pattern)
        {
            int found = message.IndexOf(part, at, StringComparison.Ordinal);
            if (found < 0)
            {
                return false;
            }
            at = found + part.Length;
        }
        return true;
    }

    [Fact]
    public void The_compiler_says_what_the_page_is_about_and_takes_the_better_program()
    {
        List<Page> pages = Pages();
        Assert.True(pages.Count >= 20, $"{pages.Count} pages");
        NativeMachine machine = TercetTools.Machine();
        List<string> wrong = [];
        foreach (Page page in pages)
        {
            machine.Write(@"C:\T\A.TCT", page.Wrong);
            string first = machine.Run(TercetTools.Tct, "/C", "A.TCT").Output.Split('\n')[0];
            if (pages.FirstOrDefault(one => Fits(one, first)) != page)
            {
                wrong.Add($"{page.Name}: {first}");
            }
            machine.Write(@"C:\T\A.TCT", page.Right);
            NativeRun run = machine.Run(TercetTools.Tct, "/C", "A.TCT");
            if (run.ExitCode != 0 || run.Output.Contains("warning", StringComparison.Ordinal))
            {
                wrong.Add($"{page.Name}: {run.Output}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
    }

    [Fact]
    public void F1_on_a_marked_word_explains_the_mistake()
    {
        EditSystem tide = TideSystem.Open("let count = 1\n\nsay cuont\nif yes\n    say 1\n");
        tide.Session.RunFor(10_000_000);
        tide.Press(TideSystem.Down).Press(TideSystem.Down).Press(TideSystem.End).F(1);
        Assert.Contains("... is not known here", tide.Screen);
        tide.Press(TideSystem.Escape).Press(TideSystem.Down).F(1);
        Assert.Contains("has no 'end'", tide.Screen);
        tide.Press(TideSystem.Escape).Press(TideSystem.Home, ctrl: true).F(1);
        Assert.Contains("let name = value", tide.Screen);
    }
}
