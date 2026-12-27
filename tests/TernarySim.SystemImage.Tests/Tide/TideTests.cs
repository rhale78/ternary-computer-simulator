using TernarySim.SystemImage.Tests.Edit;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Tide;

/// <summary>TIDE as somebody uses it: keys, and what the screen shows.</summary>
public sealed class TideTests(ITestOutputHelper log)
{
    [Fact]
    public void F1_explains_the_word_at_the_cursor_and_the_index_leads_everywhere()
    {
        EditSystem tide = TideSystem.Open("var n = 1\non change(n) do say n\nlet x = n.name\n");
        Assert.Contains("P.TCT", tide.Rows[1]);
        tide.F(1);
        Assert.Contains("let and var", tide.Screen);
        Assert.Contains("a value that may change", tide.Screen);
        Assert.Contains("count += 1", tide.Screen);
        tide.Press(TideSystem.Escape).Press(TideSystem.Down).F(1);
        Assert.Contains("on change", tide.Screen);
        tide.Press(TideSystem.Escape).F(1, shift: true);
        Assert.Contains("All words of Tercet", tide.Screen);
        tide.Press(TideSystem.Tab).Press(TideSystem.Enter);
        Assert.Contains("All keys", tide.Screen);
        tide.Press(TideSystem.Escape);
        tide.Type("# ");
        Assert.Contains("# on change(n) do say n", tide.Screen);
        log.WriteLine($"TIDE.EXE: {TideSystem.Size} trytes, EDIT.EXE: {EditSystem.EditorProgram.Program!.ToTrytes().Length}");
    }

    [Fact]
    public void A_new_text_is_a_program_and_the_ending_may_be_left_out()
    {
        EditSystem tide = TideSystem.Start("");
        tide.Type("let n = 1 # x");
        int row = tide.Row("let n = 1");
        Assert.NotEqual(tide.Colour(row, tide.Rows[row].IndexOf('l')), tide.Colour(row, tide.Rows[row].IndexOf('n')));
        tide = TideSystem.Start("NEWONE");
        Assert.Contains("NEWONE.TCT", tide.Rows[1]);
    }
}
