using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Edit;

/// <summary>EDIT with a .TCT file on the finished system: colours, F5, and the messages of TCT.</summary>
public sealed class TercetInEditTests
{
    private const string Source = "let word = 0t+0-  # say\nsay \"let\", word\n";

    private static int F(int number)
    {
        return KeyMap.F1 + number - 1;
    }

    private static int Colour(ShellSystem system, string line, string piece)
    {
        string[] rows = system.Session.Screen.Split('\n');
        int row = Array.FindIndex(rows, r => r.Contains(line, StringComparison.Ordinal));
        Assert.True(row >= 0, $"'{line}' is not on the screen:\n{system.Session.Screen}");
        int column = rows[row].IndexOf(line, StringComparison.Ordinal) + line.IndexOf(piece, StringComparison.Ordinal);
        int[] colours = [.. Enumerable.Range(column, piece.Length)
            .Select(c => (int)system.Session.Computer.Memory.ReadTryte(1594323 + HeadlessSession.TextPages + (2 * ((row * 80) + c)) + 1)).Distinct()];
        Assert.Single(colours);
        return colours[0];
    }

    [Fact]
    public void F5_translates_and_runs_and_the_words_have_colours()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\A.TCT", Source));
        system.Session.Type("edit a.tct\n");
        system.Expect("say \"let\", word");        // 2026-12-26: the whole line, its colours are looked at right away
        const string Line = "let word = 0t+0-  # say";
        int[] colours = [.. new[] { "let", "word", "0t+0-", "# say" }.Select(piece => Colour(system, Line, piece))];
        Assert.Equal(4, colours.Distinct().Count());
        Assert.Equal(colours[0], Colour(system, "say \"let\", word", "say"));
        Assert.DoesNotContain(Colour(system, "say \"let\", word", "\"let\""), colours);
        system.Session.Press(F(5));
        system.Expect("let 8");
        system.Expect("has ended with code 0");
    }

    [Fact]
    public void A_mistake_is_listed_and_visited()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\A.TCT", "let a = 1\nsay b\n"));
        system.Session.Type("edit a.tct\n");
        system.Expect("say b");
        system.Session.Press(F(5));
        system.Expect("a.tct(2): error: ");
        system.Session.Press(KeyMap.Enter);
        system.Expect("Ln 2 Col 1");
    }
}
