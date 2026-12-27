using TernarySim.SystemImage.Tests.Edit;
using TernarySim.SystemImage.Tests.Shell;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Tide;

/// <summary>F2, the parts of a program, and Shift+F7, its tests.</summary>
public sealed class OutlineTests(ITestOutputHelper log)
{
    private const string Program = """
        class Order
            let name: text
            new(name)
            fun total(a: int) -> int = a
            on change(name) do say "never"
        end class
        fun twice(a: int) -> int
            return a * 2
        end fun
        on key(k) do stop
        every 5 s as clockwork
            say "still here"
        end every
        test "twice is twice"
            assert twice(2) = 4
        end test
        test "wrong"
            assert twice(2) = 5
        end test
        """;

    [Fact]
    public void F2_lists_the_parts_and_Enter_goes_there()
    {
        EditSystem tide = TideSystem.Open(Program);
        tide.F(2);
        log.WriteLine(string.Join('\n', tide.Rows));
        string[] parts = ["class Order", "fun total(a: int) -> int = a", "on change(name)", "fun twice(a: int) -> int", "on key(k)", "every 5 s as clockwork", "test \"twice is twice\"", "test \"wrong\""];
        int[] rows = [.. parts.Select(part => Array.FindLastIndex(tide.Rows, row => row.Contains(part, StringComparison.Ordinal)))];
        Assert.Equal(rows.Order(), rows);
        Assert.Contains("Parts of the program", tide.Screen);
        for (int i = 0; i < 5; i++)
        {
            tide.Press(TideSystem.Down);
        }
        tide.Press(TideSystem.Enter, '\r');
        Assert.Contains("Ln 11 ", tide.Rows[24]);
    }

    [Fact]
    public void F2_begins_with_the_part_in_which_the_cursor_is()
    {
        EditSystem tide = TideSystem.Open(Program);
        for (int i = 0; i < 7; i++)
        {
            tide.Press(TideSystem.Down);
        }
        tide.F(2).Press(TideSystem.Enter, '\r');
        Assert.Contains("Ln 7 ", tide.Rows[24]);
    }

    [Fact]
    public void Shift_F7_runs_the_tests_and_leads_to_the_one_that_failed()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\P.TCT", Program.ReplaceLineEndings("\n")));
        system.Session.Type("CD \\T\nTIDE P\n");
        system.Expect("class Order");
        system.Session.Press(KeyMap.F1 + 6, shift: true);
        system.Expect("2 tests, 1 failed", 2_000_000_000);
        system.Expect("good: twice is twice");
        log.WriteLine(system.Screen);
        system.Session.Press(13, '\r');
        system.Expect("Ln 18 ");
    }
}
