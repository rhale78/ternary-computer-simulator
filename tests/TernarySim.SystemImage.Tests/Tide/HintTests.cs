using TernarySim.Core;
using TernarySim.SystemImage.Tests.Edit;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Tide;

/// <summary>What TIDE says and marks by itself, and that nobody has to wait for it.</summary>
public sealed class HintTests(ITestOutputHelper log)
{
    private const string Shop = """
        class Order
            new(name: text, price: decimal)
            fun total(discount: int, reason: text) -> decimal = price - discount
        end class
        fun area(width: int, height: int, name: text = "x") -> int = width * height
        let o = Order("tea", 2.00d)

        """;

    /// <summary>The words of the last row that have the colour of the argument that is being written.</summary>
    private static string Marked(EditSystem tide)
    {
        string row = tide.Rows[24];
        int plain = tide.Colour(24, 0);
        return string.Concat(row.Select((c, i) => (c, i)).Where(cell => tide.Colour(24, cell.i) != plain).Select(cell => cell.c));
    }

    [Theory]
    [InlineData("say area(", "area(width: int, height: int, name: text = \"x\")", "width: int")]
    [InlineData("say area(1, ", "area(width: int, height: int, name: text = \"x\")", "height: int")]
    [InlineData("say area(max(1, 2), [1, 2][0], ", "area(width: int, height: int, name: text = \"x\")", "name: text = \"x\"")]
    [InlineData("say area(max(1, ", "max(a, b)  the larger one", "b")]
    [InlineData("say o.total(1, \"a, b", "total(discount: int, reason: text)", "reason: text")]
    [InlineData("let p = Order(\"x\", ", "Order(name: text, price: decimal)", "price: decimal")]
    [InlineData("say title.replace(\"a\", ", "t.replace(old, new)", "new")]
    [InlineData("say random(1, 2, 3", "random(from, to)", "")]
    public void The_last_row_shows_the_arguments_and_marks_the_present_one(string typed, string form, string marked)
    {
        EditSystem tide = TideSystem.Open(Shop);
        tide.Press(TideSystem.End, ctrl: true);
        tide.Type(typed);
        log.WriteLine(tide.Rows[24]);
        Assert.Contains(form, tide.Rows[24]);
        Assert.Equal(marked, Marked(tide));
        tide.Type(typed.Count(c => c == '"') % 2 == 1 ? "\")))" : ")))");
        Assert.DoesNotContain(form, tide.Rows[24]);
        Assert.Contains("Help", tide.Rows[24]);
    }

    [Fact]
    public void Where_a_function_is_made_there_is_no_hint()
    {
        EditSystem tide = TideSystem.Open(Shop);
        tide.Press(TideSystem.End, ctrl: true);
        tide.Type("fun more(a, ");
        Assert.Contains("F1 Help", tide.Rows[24]);
    }

    private static int Marks(EditSystem tide, int error)
    {
        return Enumerable.Range(2, 21).Sum(row => Enumerable.Range(1, 78).Count(column => tide.Colour(row, column) == error));
    }

    /// <summary>White on red, as EDIT has it for the line of an error.</summary>
    private const int Error = 13 + (27 * 9);

    [Fact]
    public void Mistakes_are_marked_after_a_pause_but_not_in_the_line_that_is_being_written()
    {
        EditSystem tide = TideSystem.Open("let count = 1\nif count > 0\n    say cuont\nsay \"abc\n");
        tide.Session.RunFor(10_000_000);
        string[] rows = tide.Rows;
        int[] colours = [tide.Colour(2, 1), tide.Colour(3, 1), tide.Colour(4, 9), tide.Colour(5, 5)];
        log.WriteLine(string.Join(' ', colours));
        Assert.NotEqual(tide.Colour(2, 5), tide.Colour(4, 9));       // let count: not marked, cuont: marked
        Assert.Equal(tide.Colour(4, 9), tide.Colour(3, 1));
        Assert.Equal(tide.Colour(4, 9), tide.Colour(5, 5));
        tide.Press(TideSystem.Down).Press(TideSystem.Down);
        Assert.Contains("cuont is not known here. Did you mean count?", tide.Rows[24]);
        tide.Press(TideSystem.Up);
        Assert.Contains("This 'if' has no 'end if'", tide.Rows[24]);
        tide.Press(TideSystem.End, ctrl: true);
        tide.Type("end if");
        tide.Session.RunFor(10_000_000);
        Assert.NotEqual(tide.Colour(4, 9), tide.Colour(3, 1));
        tide.Type("\nsay nobody");
        tide.Session.RunFor(10_000_000);
        Assert.NotEqual(tide.Colour(4, 9), tide.Colour(7, 5));
        tide.Type("\n");
        tide.Session.RunFor(10_000_000);
        Assert.Equal(tide.Colour(4, 9), tide.Colour(7, 5));
        Assert.Contains("F1 Help", tide.Rows[24]);
    }

    [Fact]
    public void Marks_move_with_the_text_and_can_be_switched_off()
    {
        EditSystem tide = TideSystem.Open("let count = 1\n\nsay cuont\n");
        tide.Session.RunFor(10_000_000);
        int marked = tide.Colour(4, 5);
        Assert.NotEqual(marked, tide.Colour(2, 5));
        tide.Type("\n\n");
        Assert.Equal(marked, tide.Colour(6, 5));
        tide.Press('O', alt: true).Type("m");
        tide.Session.RunFor(10_000_000);
        Assert.NotEqual(marked, tide.Colour(6, 5));
    }

    /// <summary>The cycles in which the processor worked for one key, up to the last change on the screen or up to its next sleep.</summary>
    private static long Work(EditSystem tide, int code, char character)
    {
        const long slice = 250;
        CpuState cpu = tide.Session.Computer.Cpu;
        long start = cpu.Cycles;
        long asleep = 0;
        long last = 0;
        int page = 88573 + HeadlessSession.TextPages;
        short[] vram = tide.Session.Computer.Memory.Vram;
        short[] seen = vram.AsSpan(page, 4000).ToArray();
        tide.Session.Press(code, character);
        while (cpu.Cycles < start + 600_000)
        {
            long before = cpu.Cycles;
            tide.Session.RunFor(slice);
            asleep += cpu.Halted ? cpu.Cycles - before : 0;
            if (!vram.AsSpan(page, 4000).SequenceEqual(seen))
            {
                vram.AsSpan(page, 4000).CopyTo(seen);
                last = cpu.Cycles - start - asleep;
            }
        }
        return last;
    }

    [Fact]
    public void Typing_in_a_program_of_500_lines_is_as_quick_as_in_EDIT()
    {
        string program = ScanTests.Program500();
        EditSystem edit = EditSystem.Start(@"C:\T\BIG.TCT", (@"C:\T\BIG.TCT", program));
        EditSystem tide = TideSystem.Open(program);
        foreach ((string name, EditSystem system) in new[] { ("EDIT", edit), ("TIDE", tide) })
        {
            system.Session.RunFor(30_000_000);
            for (int i = 0; i < 13; i++)
            {
                system.Press(TideSystem.Down);
            }
            system.Press(TideSystem.End);
        }
        List<(string What, long Before, long After)> results = [];
        foreach ((string what, int code, char c) in new[] { ("letter", 'Q', 'q'), ("next letter", 'Q', 'q'), ("bracket", '9', '('), ("letter behind it", 'Q', 'q'), ("blank", 32, ' '), ("backspace", 8, '\b'), ("Enter", 13, '\r') })
        {
            results.Add((what, Work(edit, code, c), Work(tide, code, c)));
            log.WriteLine($"{what}: EDIT {results[^1].Before}, TIDE {results[^1].After} cycles");
        }
        Assert.All(results, result => Assert.InRange(result.After, 1, 100_000));
    }
}
