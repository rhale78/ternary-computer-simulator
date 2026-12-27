using TernarySim.SystemImage.Tests.Edit;
using TernarySim.SystemImage.Tests.Native;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.SystemImage.Tests.Tercet;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Tide;

/// <summary>Whole blocks from the menu, the first program, and F5 with the compiler.</summary>
public sealed class InsertTests(ITestOutputHelper log)
{
    private const string Before = "let condition = yes\nvar value = 1\nlet things = [1, 2]\n";

    private static string Compiled(string program)
    {
        NativeMachine machine = TercetTools.Machine();
        machine.Write(@"C:\T\A.TCT", program);
        return machine.Run(TercetTools.Tct, "/C", "A.TCT").Output.Trim();
    }

    [Theory]
    [InlineData('i', "if condition", "condition")]
    [InlineData('e', "else", "condition")]
    [InlineData('f', "for item in things", "item")]
    [InlineData('u', "for i in 1..10", "i")]
    [InlineData('w', "while condition", "condition")]
    [InlineData('m', "match value", "value")]
    [InlineData('n', "fun name(a: int) -> int", "name")]
    [InlineData('c', "class Name", "Name")]
    [InlineData('t', "test \"name\"", "name")]
    [InlineData('r', "catch e", "fail")]
    [InlineData('h', "on change(value) from old", "value")]
    [InlineData('o', "once condition", "condition")]
    [InlineData('y', "every 1 s", "1")]
    [InlineData('d', "window Main", "Main")]
    public void A_block_comes_complete_and_its_first_gap_is_selected(char key, string line, string selected)
    {
        EditSystem tide = TideSystem.Open(Before);
        tide.Press(TideSystem.End, ctrl: true);
        tide.Press('I', alt: true).Type(key.ToString());
        string program = tide.Saved();
        log.WriteLine(program);
        Assert.StartsWith(Before, program);
        Assert.Contains(line, program);
        Assert.Equal("", Compiled(program));
        tide.Type("zz");                                           // takes the place of what was selected
        Assert.Equal(program.Length - selected.Length + 2, tide.Saved().Length);
        Assert.Contains("zz", tide.Screen);
        tide.Press('Z', '\u001a', ctrl: true).Press('Z', '\u001a', ctrl: true).Press('Z', '\u001a', ctrl: true);
        Assert.Equal(Before, tide.Saved());
    }

    [Fact]
    public void A_block_inside_of_a_block_has_its_blanks()
    {
        EditSystem tide = TideSystem.Open("let condition = yes\nfun f()\n    say 1\nend fun\nf()\n");
        tide.Press(TideSystem.Down).Press(TideSystem.Down).Press('I', alt: true).Type("i");
        Assert.Contains("    say 1\n    if condition\n        \n    end if\nend fun\n", tide.Saved());
    }

    [Fact]
    public void The_first_program_is_a_text_that_can_be_worked_on()
    {
        EditSystem tide = TideSystem.Start("");
        tide.Press('H', alt: true).Type("f");
        Assert.Contains("Step 1. Press F5.", tide.Screen);
        string page = File.ReadAllText(TideSystem.HelpFile).ReplaceLineEndings("\n").Split("\n= lesson Your first program\n")[1];
        Assert.Equal("", Compiled(page));
        string done = page.Replace("# let name", "let name").Replace("{name}\"\n", "{name}\"\nsay \"Good morning, {name}\"\n")
            .Replace("# var cakes", "var cakes").Replace("# on change", "on change").Replace("# cakes -=", "cakes -=");
        Assert.Equal("", Compiled(done));
    }

    [Fact]
    public void F5_runs_the_program_and_F1_explains_what_the_compiler_says()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\P.TCT", "let count = 1\ncount = 2\n"));
        system.Session.Type("CD \\T\nTIDE P\n");
        system.Expect("count = 2");
        system.Session.Press(KeyMap.F1 + 4);
        system.Expect("was made with 'let'", 2_000_000_000);
        system.Session.Press(KeyMap.F1);
        system.Expect("let is for what stays, var for what changes.");
    }

    /// <summary>All blanks of the line are repeated in each line of the block, as long as there is room.</summary>
    [Theory]
    [InlineData('c', 20)]
    [InlineData('c', 60)]
    [InlineData('d', 40)]
    [InlineData('d', 57)]
    [InlineData('d', 72)]
    [InlineData('d', 80)]
    public void A_block_fits_into_a_very_deep_line(char key, int blanks)
    {
        string before = Before + new string(' ', blanks);
        EditSystem tide = TideSystem.Open(before);
        tide.Press(TideSystem.End, ctrl: true);
        tide.Press('I', alt: true).Type(key.ToString());
        string[] lines = tide.Saved()[Before.Length..].Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.All(lines, line => Assert.StartsWith(new string(' ', blanks), line));
        Assert.True(lines.Length > 5);
    }
}
