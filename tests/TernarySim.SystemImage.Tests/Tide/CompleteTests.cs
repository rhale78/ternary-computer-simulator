using TernarySim.SystemImage.Tests.Edit;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Tide;

/// <summary>The list at the cursor.</summary>
public sealed class CompleteTests(ITestOutputHelper log)
{
    private const string Shop = """
        class Order
            let name: text
            var price: decimal
            var parts: list of text = []
            new(name, price)
            fun total(discount: int, reason: text) -> decimal = price - discount
            hidden var note_ = 1
        end class
        class Gift is Order
            var ribbon = "red"
        end class
        fun find_order(all: list of Order, wanted: text) -> Order?
            for one in all
                if one.name = wanted then return one
            end for
            return nothing
        end fun
        let orders = [Order("tea", 2.00d)]
        let title = "Shop"

        """;

    /// <summary>TIDE with the program, the cursor behind its last line, and these words typed there.</summary>
    private EditSystem Write(string program, string typed)
    {
        EditSystem tide = TideSystem.Open(program);
        tide.Press(TideSystem.End, ctrl: true);
        tide.Type(typed);
        tide.Settle();
        log.WriteLine(string.Join("\n", tide.Rows));
        return tide;
    }

    private static EditSystem Ask(EditSystem tide)
    {
        tide.Press(32, ' ', ctrl: true);
        tide.Settle();
        return tide;
    }

    private static string Last(EditSystem tide)
    {
        return tide.Saved().TrimEnd('\n').Split('\n')[^1];
    }

    [Fact]
    public void Behind_a_point_the_list_comes_by_itself_and_an_arrow_and_Enter_take_from_it()
    {
        EditSystem tide = Write(Shop, "say title.");
        Assert.Contains("t.code()", tide.Screen);
        Assert.Contains("the number of the first letter", tide.Screen);
        tide.Type("up");
        tide.Press(TideSystem.Down).Press(TideSystem.Enter, '\r');
        Assert.Equal("say title.upper()", Last(tide));
    }

    [Fact]
    public void Enter_stays_Enter_as_long_as_nothing_is_chosen_and_Escape_only_closes()
    {
        EditSystem tide = Write(Shop, "say title.");
        tide.Press(TideSystem.Enter, '\r');
        tide.Type("say 1");
        Assert.DoesNotContain("the number of the first letter", tide.Screen);
        Assert.EndsWith("say title.\nsay 1", tide.Saved());
        tide.Type("\nsay title.");
        tide.Settle();
        Assert.Contains("the number of the first letter", tide.Screen);
        tide.Press(TideSystem.Escape);
        tide.Type("length + 1");
        Assert.DoesNotContain("the number of the first letter", tide.Screen);
        Assert.Equal("say title.length + 1", Last(tide));
    }

    [Theory]
    [InlineData("say orders.", "l.add(x)", "sum(l)")]
    [InlineData("say orders[0].", "total(discount: int, reason: text)", "price: decimal")]
    [InlineData("say Gift(\"a\", 1.00d).", "ribbon", "a function of the class, line 6")]
    [InlineData("say orders[0].name.", "t.split(\",\")", "t.trim()")]
    [InlineData("for o in orders do say o.", "name: text", "parts: list of text")]
    [InlineData("say find_order(orders, \"x\").", "name: text", "a field, line 2")]
    [InlineData("say title.split(\",\").", "l.join(\", \")", "l.sort()")]
    [InlineData("say {\"a\": 1}.", "m.get(key)", "x.length")]
    [InlineData("say \"{title.", "t.upper()", "t.lower()")]
    [InlineData("say clock.", "clock.hour", "clock.weekday")]
    [InlineData("screen.", "screen.line(x, y, x2, y2, colour)", "screen.show()")]
    [InlineData("say file(\"A\").", "file(name).size", "file(name).exists")]
    public void The_list_fits_the_type(string typed, string one, string other)
    {
        EditSystem tide = Write(Shop, typed);
        string all = tide.Screen;
        for (int i = 0; i < 4; i++)        // a list has 30 lines since 2026-12-26
        {
            tide.Press(34);
            all += tide.Screen;
        }
        Assert.Contains(one, all);
        Assert.Contains(other, all);
        Assert.DoesNotContain("a field, line 7", all);
    }

    [Theory]
    [InlineData("fi", "find_order(all: list of Order", "file(name)")]
    [InlineData("on ", "on change(x)", "on key(k)")]
    [InlineData("on ref ", "on change(x)", "on key(k)")]
    [InlineData("let a: ", "Order", "list(count, x)")]
    [InlineData("or", "orders", "a or b")]
    public void The_key_lists_what_may_stand_there(string typed, string one, string other)
    {
        EditSystem tide = Write(Shop, typed);
        Ask(tide);
        string all = tide.Screen;
        for (int i = 0; i < 6; i++)
        {
            tide.Press(34);
            all += tide.Screen;
        }
        Assert.Contains(one, all);
        Assert.Contains(other, all);
    }

    /// <summary>Sets, classes for any type, dates and the new functions of texts and lists.</summary>
    [Theory]
    [InlineData("let s = {1, 2}\n", "say s.", "to_list", "keys")]
    [InlineData("let s = [1, 2].to_set()\n", "say s.", "to_list", "sort_by")]
    [InlineData("var s: set of text = {}\n", "say s.to_list()[0].", "pad_left", "to_set")]
    [InlineData("class Stack of T\n    var depth = 0\nend class\nlet s = Stack of int()\n", "say s.", "depth", "pad")]
    [InlineData("class Stack of T\n    var depth = 0\nend class\nvar s: Stack of int = Stack()\n", "say s.", "depth", "pad")]
    [InlineData("var x = 1\nlet p = @x\n", "say p.", "address", "sort_by")]
    [InlineData("var w = \"a\"\nlet p = @w\n", "say p.value.", "pad_left", "to_text")]
    [InlineData("fun f(p: pointer to int)\n    pass\nend fun\nlet b = buffer(9)\n", "say b.", "to_text", "pad_left")]
    [InlineData("", "let b: ", "pointer to int", "banana")]
    [InlineData("", "say \"a,b\".from_csv()[0].", "numbered", "pad")]
    [InlineData("", "let b: ", "big(x)", "banana")]
    [InlineData("", "let b: ", "set of int", "banana")]
    public void New_types_have_their_own_list(string program, string typed, string there, string other)
    {
        EditSystem tide = Write(program, typed);
        Ask(tide);
        string all = tide.Screen;
        for (int i = 0; i < 4; i++)
        {
            tide.Press(34);
            all += tide.Screen;
        }
        Assert.Contains(there, program.Length == 0 ? all : all.Replace(program, "", StringComparison.Ordinal));
        Assert.DoesNotContain(other + "(", all[all.IndexOf(typed, StringComparison.Ordinal)..].Replace(typed, "", StringComparison.Ordinal));
    }

    [Fact]
    public void A_single_offer_is_written_at_once_and_letters_make_the_list_shorter()
    {
        EditSystem tide = Write(Shop, "say tit");
        tide.Press(TideSystem.Enter, ctrl: true);
        tide.Settle();
        Assert.Equal("say title", Last(tide));
        tide.Type(" + ti");
        Ask(tide);
        Assert.Contains("times", tide.Screen);
        tide.Type("t");
        tide.Settle();
        Assert.DoesNotContain("times", tide.Screen);
        tide.Press(TideSystem.Tab, '\t');
        Assert.Equal("say title + title", Last(tide));
    }

    [Fact]
    public void Names_of_other_functions_are_not_offered()
    {
        EditSystem tide = Write(Shop, "say wan");
        Ask(tide);
        Assert.Contains("There is nothing to offer here.", tide.Screen);
    }

    [Fact]
    public void In_a_text_or_a_remark_nothing_is_offered()
    {
        EditSystem tide = Write(Shop, "say \"title.");
        Assert.DoesNotContain("the number of the first letter", tide.Screen);
        tide.Type("\" # title.");
        tide.Settle();
        Assert.DoesNotContain("the number of the first letter", tide.Screen);
    }

    [Fact]
    public void The_list_behind_a_point_can_be_switched_off()
    {
        EditSystem tide = Write(Shop, "");
        tide.Press('O', alt: true).Type("l");
        tide.Type("say title.");
        tide.Settle();
        Assert.DoesNotContain("the number of the first letter", tide.Screen);
        Ask(tide);
        Assert.Contains("the number of the first letter", tide.Screen);
    }

    /// <summary>A name may be longer than all that TIDE keeps of a type. (The stack was overwritten, 2026-12-26.)</summary>
    [Theory]
    [InlineData("on data(thing) as {0}\n", "say thing.")]
    [InlineData("match 1\n    is {0} thing then say 1\n", "say thing.")]
    public void A_type_with_a_very_long_name_does_no_harm(string program, string typed)
    {
        EditSystem tide = Write(string.Format(program, new string('A', 190)), typed);
        tide.Type("length");
        Assert.Contains("Help", tide.Rows[24]);
        Assert.Contains(tide.Rows, row => row.Contains(typed + "length", StringComparison.Ordinal));
    }
}
