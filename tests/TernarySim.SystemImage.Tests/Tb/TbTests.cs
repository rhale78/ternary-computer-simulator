using TernarySim.SystemImage.Tests.Edit;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Tb;

/// <summary>The programming environment TB: editing, running, looking for mistakes, and help.</summary>
public sealed class TbTests
{
    private const string Loop = """
        total = 0
        FOR i = 1 TO 5
          total = total + i
        NEXT
        PRINT "total"; total
        """;

    private const string WithSubs = """
        ' the main program
        DECLARE SUB Greet (who$)
        Greet "Ann"
        PRINT Twice(21)
        END

        SUB Greet (who$)
          PRINT "Hello, "; who$
        END SUB

        ' doubles a number
        FUNCTION Twice (n)
          Twice = 2 * n
        END FUNCTION

        """;

    [Fact]
    public void A_program_runs_and_the_text_comes_back()
    {
        EditSystem tb = TbSystem.Open(Loop);
        Assert.Contains("P.BAS", tb.Screen);
        string output = tb.RunToEnd();
        Assert.Contains("total 15", output);
        Assert.DoesNotContain("FOR i", output);
        Assert.Contains("FOR i = 1 TO 5", tb.Screen);
        tb.F(4);
        Assert.Contains("total 15", tb.Screen);
        Assert.DoesNotContain("FOR i", tb.Screen);
        tb.Press(' ', ' ');
        Assert.Contains("FOR i = 1 TO 5", tb.Screen);
    }

    [Fact]
    public void A_new_program_is_typed_and_run_without_a_file()
    {
        EditSystem tb = TbSystem.Start("");
        tb.Type("for i=1 to 3\n?i*i\nnext\n");
        Assert.Contains("FOR i = 1 TO 3", tb.Screen);
        Assert.Contains("PRINT i * i", tb.Screen);
        Assert.Contains(" 1\n 4\n 9\n", tb.RunToEnd(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_mistake_in_the_translation_shows_its_place()
    {
        EditSystem tb = TbSystem.Open("PRINT 1\nPRINT 2\n  x = 3 +\nPRINT 4\n");
        tb.F(5, shift: true);
        Assert.Contains("I expected a value here", tb.Screen);
        tb.Press(TbSystem.Escape);
        Assert.Contains("Ln 3", tb.Screen);
        Assert.NotEqual(tb.Colour(tb.Row("PRINT 2")), tb.Colour(tb.Row("x = 3 +")));
    }

    [Fact]
    public void An_error_while_running_shows_its_place_in_the_sub()
    {
        EditSystem tb = TbSystem.Open("PRINT \"a\"\nBad\nSUB Bad\n  z = 0\n  PRINT 1 / z\nEND SUB\n");
        tb.F(5, shift: true);
        tb.Expect("I cannot divide by zero");
        tb.Press(TbSystem.Escape);
        Assert.Contains("SUB Bad", tb.Screen);
        Assert.Contains("Ln 3", tb.Screen);
        Assert.DoesNotContain("PRINT \"a\"", tb.Screen);
    }

    [Fact]
    public void Subs_are_shown_on_their_own_and_saved_together()
    {
        EditSystem tb = TbSystem.Open(WithSubs);
        Assert.Contains("PRINT Twice(21)", tb.Screen);
        Assert.DoesNotContain("Hello, ", tb.Screen);
        tb.F(2);
        Assert.Contains("Greet", tb.Screen);
        Assert.Contains("Twice", tb.Screen);
        tb.Press(TbSystem.Down).Press(TbSystem.Down).Press(TbSystem.Enter);
        Assert.Contains("' doubles a number", tb.Screen);
        Assert.DoesNotContain("the main program", tb.Screen);
        string output = tb.RunToEnd();
        Assert.Contains("Hello, Ann", output);
        Assert.Contains(" 42", output);
        tb.Type("' new\n");
        tb.Press('S', '\u0013', ctrl: true);
        Assert.Equal(WithSubs.Replace("\r\n", "\n").Replace("' doubles", "' new\n' doubles"), tb.CheckedVolume().ReadText(@"C:\T\P.BAS"));
    }

    [Fact]
    public void A_typed_sub_gets_a_window_of_its_own()
    {
        EditSystem tb = TbSystem.Open("Hi\n");
        tb.Press('E', '\0', ctrl: true);
        tb.Type("sub Hi\n");
        Assert.Contains("SUB Hi", tb.Screen);
        Assert.Contains("END SUB", tb.Screen);
        tb.Type("print \"hi there\"");
        Assert.Contains("hi there", tb.RunToEnd());
    }

    [Fact]
    public void The_immediate_window_answers_in_place()
    {
        EditSystem tb = TbSystem.Open(WithSubs);
        tb.F(6);
        tb.Type("print 2 + 3\n");
        Assert.True(tb.Row(" 5") > tb.Row("Immediate"), tb.Screen);
        tb.Type("x = 7\nprint x * 2, Twice(50)\n");
        Assert.Contains(" 14            100", tb.Screen);
        tb.Type("print 1 / 0\n");
        Assert.Contains("I cannot divide by zero", tb.Screen);
    }

    [Fact]
    public void Lines_are_checked_and_tidied_when_the_cursor_leaves_them()
    {
        EditSystem tb = TbSystem.Start("");
        tb.Type("if a=1 then print left$(b$,2):goto 10 'keep this\n");
        Assert.Contains("IF a = 1 THEN PRINT LEFT$(b$, 2): GOTO 10 'keep this", tb.Screen);
        tb.Type("y = -1:z=(3-1)*-2\n");
        Assert.Contains("y = -1: z = (3 - 1) * -2", tb.Screen);
        tb.Type("next\nloop while a$ = \"for  x\"\nend if\ncase is>3\n");
        Assert.Contains("CASE IS > 3", tb.Screen);
        Assert.Contains("LOOP WHILE a$ = \"for  x\"", tb.Screen);
        tb.Type("for = 3\n");
        Assert.Contains("I expected the name of a number variable here", tb.Rows[24]);
    }

    [Fact]
    public void A_breakpoint_stops_and_the_program_goes_on_step_by_step()
    {
        EditSystem tb = TbSystem.Open(Loop);
        tb.Press(TbSystem.Down).Press(TbSystem.Down);
        tb.F(9);
        int plain = tb.Colour(tb.Row("PRINT \"total\""));
        int stop = tb.Colour(tb.Row("total + i"));
        Assert.NotEqual(plain, stop);
        tb.F(5);
        tb.Expect("Immediate");
        int running = tb.Colour(tb.Row("total + i"));
        Assert.True(running != stop && running != plain, tb.Screen);
        tb.F(6);
        tb.Type("print i; total\n");
        Assert.Contains(" 1  0", tb.Screen);
        tb.F(8);
        Assert.Equal(running, tb.Colour(tb.Row("NEXT")));
        tb.F(8);
        Assert.Equal(running, tb.Colour(tb.Row("total + i")));
        tb.F(6);
        tb.F(9);
        tb.F(5);
        tb.Expect("Press any key");
        Assert.Contains("total 15", tb.Screen);
    }

    [Fact]
    public void F8_goes_into_a_sub_and_F10_over_it()
    {
        EditSystem tb = TbSystem.Open(WithSubs);
        tb.F(8);
        Assert.Equal(2, tb.Row("DECLARE SUB Greet") - tb.Row("P.BAS"));
        tb.F(8);
        tb.F(8);
        Assert.Contains("PRINT \"Hello, \"; who$", tb.Screen);
        tb.F(6);
        tb.Type("print who$\n");
        Assert.Contains("\n│Ann", tb.Screen);
        tb.F(5, shift: false);
        tb.Expect("Press any key");
        tb.Press(' ', ' ');
        tb.F(10);
        tb.F(10);
        tb.F(10);
        Assert.Contains("the main program", tb.Screen);
        tb.F(4);
        Assert.Contains("Hello, Ann", tb.Screen);
        tb.Press(' ', ' ');
    }

    [Fact]
    public void A_watch_shows_a_value_at_each_stop()
    {
        EditSystem tb = TbSystem.Open(Loop);
        tb.Press('D', '\0', alt: true);
        tb.Type("w");
        tb.Type("total * 2\n");
        Assert.Contains("total * 2", tb.Rows[23]);
        for (int i = 0; i < 5; i++)
        {
            tb.F(8);
        }
        Assert.Contains("total * 2 = 2", tb.Rows[23]);
    }

    [Fact]
    public void The_next_statement_can_be_chosen()
    {
        EditSystem tb = TbSystem.Open("a = 1\na = 2\na = 3\nPRINT \"a is\"; a\n");
        tb.F(8);
        tb.Press(TbSystem.Down).Press(TbSystem.Down).Press(TbSystem.Down);
        tb.Press('D', '\0', alt: true);
        tb.Type("n");
        tb.F(5);
        tb.Expect("Press any key");
        Assert.Contains("a is 0", tb.Screen);
    }

    [Fact]
    public void Help_knows_the_word_under_the_cursor()
    {
        EditSystem tb = TbSystem.Open("PRINT LEFT$(\"abc\", 2)\n");
        tb.F(1);
        Assert.Contains("Three times three", tb.Screen);
        Assert.Contains("Example", tb.Screen);
        tb.Press(TbSystem.Escape);
        for (int i = 0; i < 7; i++)
        {
            tb.Press(39);
        }
        tb.F(1);
        Assert.Contains("LEFT$", tb.Screen);
        tb.Press(TbSystem.Escape);
        tb.F(1, shift: true);
        Assert.Contains("All statements and functions", tb.Screen);
        if (Environment.GetEnvironmentVariable("TB_HELP") is string file)
        {
            File.WriteAllText(file, tb.Screen);
        }
    }

    [Fact]
    public void Help_has_a_page_with_a_correct_example_for_every_word()
    {
        string help = File.ReadAllText(TbSystem.HelpFile).Replace("\r\n", "\n");
        string syntax = File.ReadAllText(Path.Combine(LibraryHost.OsFolder, "bin", "edit", "syntax.c"));
        Dictionary<string, string> pages = [];
        foreach (string page in ("\n" + help).Split("\n= ", StringSplitOptions.RemoveEmptyEntries))
        {
            pages.Add(page[..page.IndexOf(' ')], page);
        }
        foreach (System.Text.RegularExpressions.Match link in System.Text.RegularExpressions.Regex.Matches(help, @"\{(\w+)\|"))
        {
            Assert.Contains(link.Groups[1].Value, pages.Keys);
        }
        List<(string, string)> examples = [];
        foreach (string list in new[] { "bas_words", "bas_functions" })
        {
            int start = syntax.IndexOf($"char {list}[]", StringComparison.Ordinal);
            string text = syntax[(syntax.IndexOf('=', start) + 1)..syntax.IndexOf(';', start)];
            foreach (string word in text.Replace("\"", " ").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                System.Text.RegularExpressions.Match link = System.Text.RegularExpressions.Regex.Match(pages["index"], @"\{(\w+)\|" + System.Text.RegularExpressions.Regex.Escape(word) + @"\}");
                Assert.True(link.Success, $"{word} is not in the index");
                Assert.Contains("\n# Example\n", pages[link.Groups[1].Value]);
            }
        }
        foreach ((string name, string page) in pages)
        {
            int example = page.IndexOf("\n# Example\n", StringComparison.Ordinal);
            if (example >= 0)
            {
                examples.Add((name, page[(example + 11)..page.LastIndexOf("{index", StringComparison.Ordinal)]));
            }
        }
        Dictionary<string, string> results = Basic.BasicSystem.RunAll([.. examples.Select((e, i) => ($"E{i}", e.Item2))], options: "/C ");
        Assert.All(examples.Select((e, i) => (e.Item1, results[$"E{i}"].Trim())), r => Assert.Equal((r.Item1, "exit 0"), r));
    }

    [Fact]
    public void Music_behind_a_program_ends_with_it()
    {
        EditSystem tb = TbSystem.Open("PLAY \"MB ML T60 L1 A A A A\"\nDO: LOOP\n");
        tb.F(5, shift: true);
        Assert.True(tb.Session.RunUntil(s => s.Computer.Sound.Voices[1].Frequency == 440, 50_000_000), tb.Screen);
        tb.Press('C', '\u0003', ctrl: true);
        tb.Expect("Immediate");
        tb.Settle();
        tb.Session.RunFor(5_000_000);
        Assert.Equal(0, tb.Session.Computer.Sound.Voices[1].Frequency);
    }

    [Fact]
    public void An_event_comes_between_two_statements_and_can_be_stepped_through()
    {
        EditSystem tb = TbSystem.Open("ON TIMER(.05) GOSUB t\nTIMER ON\nDO: LOOP UNTIL n = 3\nTIMER OFF\nPRINT \"ticks\"; n\nEND\nt:\nn = n + 1\nRETURN\n");
        Assert.Contains("ticks 3", tb.RunToEnd());
        tb.F(8);
        tb.F(8);
        tb.F(8);
        Assert.Contains("Ln ", tb.Screen);
        tb.Session.RunFor(1_000_000);
        tb.F(8);
        tb.F(8);
        tb.F(8);
        Assert.Contains("Ln ", tb.Screen);
        tb.Press(TbSystem.F1 + 4);
        tb.Expect("ticks 3");
    }

    [Fact]
    public void Ctrl_C_and_STOP_come_back_to_the_text_and_F5_goes_on()
    {
        EditSystem tb = TbSystem.Open("n = 1\nSTOP\nPRINT \"after\"; n\nDO\n  n = n + 1\nLOOP UNTIL n < 0\n");
        tb.F(5, shift: true);
        tb.Expect("Immediate");
        tb.Settle();
        tb.F(6);
        tb.Type("n = 5\n");
        tb.Session.Press(TbSystem.F1 + 4);
        tb.Expect("after 5");
        tb.Session.RunFor(5_000_000);
        tb.Press('C', '\u0003', ctrl: true);
        tb.Expect("Immediate");
        tb.Settle();
        tb.Type("n = -9\n");
        tb.Session.Press(TbSystem.F1 + 4);
        tb.Expect("Press any key");
    }

    [Fact]
    public void A_picture_is_there_again_after_a_stop()
    {
        EditSystem tb = TbSystem.Open("SCREEN 1\nPSET (5, 5), 77\nSTOP\nPSET (6, 5), 78\nSLEEP\n");
        tb.F(5, shift: true);
        tb.Expect("Immediate");
        tb.Settle();
        tb.Session.Press(TbSystem.F1 + 4);
        tb.Session.RunFor(20_000_000);
        const int Picture = 1_594_323 + 19_683;
        Assert.Equal(77, tb.Session.Computer.Memory.ReadTryte(Picture + (5 * 243) + 5));
        Assert.Equal(78, tb.Session.Computer.Memory.ReadTryte(Picture + (5 * 243) + 6));
        tb.Press(' ', ' ');
        tb.Press(' ', ' ');
        tb.Expect("Immediate");
    }

    /// <summary>After FLIP the program draws unseen. What is kept is what was seen.</summary>
    [Fact]
    public void The_picture_after_a_stop_is_the_one_that_was_on_the_screen()
    {
        EditSystem tb = TbSystem.Open("SCREEN 1\nFLIP\nPSET (5, 5), 77\nFLIP\nPSET (6, 5), 78\nSTOP\nPSET (7, 5), 79\nSLEEP\n");
        tb.F(5, shift: true);
        tb.Expect("Immediate");
        tb.Settle();
        Assert.Equal(0, tb.Session.Computer.Video.Mode);
        tb.Session.Press(TbSystem.F1 + 4);
        tb.Session.RunFor(20_000_000);
        const int Row = 1_594_323 + 19_683 + (5 * 243);
        Assert.Equal(19_683, tb.Session.Computer.Video.Start);
        Assert.Equal(77, tb.Session.Computer.Memory.ReadTryte(Row + 5));
        Assert.Equal(-9841, tb.Session.Computer.Memory.ReadTryte(Row + 6));
        Assert.Equal(79, tb.Session.Computer.Memory.ReadTryte(Row + 7));
        tb.Press(' ', ' ');
        tb.Press(' ', ' ');
        tb.Expect("Immediate");
    }

    [Fact]
    public void Leaving_asks_for_changes()
    {
        EditSystem tb = TbSystem.Open("PRINT 1\n");
        tb.Type("PRINT 0\n");
        tb.Press('X', '\0', alt: true);
        Assert.Contains("Save them now?", tb.Screen);
        tb.Type("y");
        tb.Expect(@"C:\T>");
        Assert.Equal("PRINT 0\nPRINT 1\n", tb.CheckedVolume().ReadText(@"C:\T\P.BAS"));
    }

    [Fact]
    public void Records_are_typed_without_complaints()
    {
        EditSystem tb = TbSystem.Start("");
        tb.Type("type Person\nname as string * 8\nage as integer\nend type\n").Type("dim p(3) as Person\n");
        Assert.Contains("TYPE Person", tb.Screen);
        Assert.Contains("name AS STRING * 8", tb.Screen);
        Assert.Contains("END TYPE", tb.Screen);
        Assert.Contains("DIM p(3) AS Person", tb.Screen);
        Assert.DoesNotContain("I expected", tb.Screen);
        tb.Type("p(1).name=\"Ann\":p(1).age=30\n").Type("open \"x\" for random as #1 len=9\n").Type("close\nprint p(1).name;p(1).age\n");
        Assert.Contains("p(1).name = \"Ann\": p(1).age = 30", tb.Screen);
        Assert.Contains("FOR RANDOM AS #1 LEN = 9", tb.Screen);
        Assert.DoesNotContain("I expected", tb.Screen);
        Assert.Contains("Ann      30", tb.RunToEnd());
    }

    [Fact]
    public void Chain_brings_the_other_program_into_the_window()
    {
        EditSystem tb = TbSystem.Start("P", (@"C:\T\P.BAS", "COMMON a\na = 42\nCHAIN \"SECOND\"\n"), (@"C:\T\SECOND.BAS", "COMMON b\nPRINT \"got\"; b\n"));
        Assert.Contains("got 42", tb.RunToEnd());
        Assert.Contains("SECOND.BAS", tb.Screen);
        Assert.Contains("COMMON b", tb.Screen);
    }

    /// <summary>The text for this list was once too short for long names, and the end of it was written behind the buffer.</summary>
    [Fact]
    public void A_long_list_of_calls_with_long_names_is_shown_whole()
    {
        string[] names = [.. Enumerable.Range(1, 13).Select(number => $"Level{number:00}".PadRight(30, 'x'))];
        string program = names[0] + "\nEND\n" + string.Concat(names.Select((name, i) => $"SUB {name}\n{string.Concat(Enumerable.Repeat("'\n", 100))}{(i < 12 ? names[i + 1] : "STOP")}\nEND SUB\n"));
        EditSystem tb = TbSystem.Open(program);
        tb.Expect("P.BAS ─");
        tb.F(5);
        tb.Expect("P.BAS : " + names[12]);
        tb.Settle();
        tb.Press('D', '\0', alt: true);
        tb.Press('A', 'a');
        for (int i = 12; i >= 1; i--)
        {
            Assert.True(tb.Screen.Contains($"{(i == 12 ? "" : "called by ")}{names[i]}, line 102 ", StringComparison.OrdinalIgnoreCase), tb.Screen);
        }
        Assert.DoesNotContain(names[0] + ", line", tb.Screen, StringComparison.OrdinalIgnoreCase);
        int last = tb.Row(names[1]) is int row and >= 0 ? row : tb.Row(names[1].ToUpperInvariant());
        Assert.Contains("...", tb.Rows[last + 1]);
    }

    [Fact]
    public void A_fine_picture_and_its_colours_come_back()
    {
        EditSystem tb = TbSystem.Open("SCREEN 2\nPALETTE -13, 100\nLINE (0, 0)-(647, 485), 5, BF\nVIEW (10, 10)-(20, 20)\nSTOP\nLINE (0, 0)-(600, 400), 7, BF\nSLEEP\n");
        tb.F(5, shift: true);
        tb.Expect("Immediate");
        Assert.Equal(0, tb.Session.Computer.Video.Mode);
        Assert.NotEqual(100, tb.Session.Computer.Video.Palette[0]);
        tb.F(5);
        tb.Session.RunFor(40_000_000);
        Assert.Equal(2, tb.Session.Computer.Video.Mode);
        Assert.Equal(100, tb.Session.Computer.Video.Palette[0]);
        Assert.Equal((5 * 757, 7 * 757, 5 * 757), (Fine(tb, 0, 0), Fine(tb, 15, 15), Fine(tb, 600, 300)));
    }

    /// <summary>The three points around this one, which share a tryte.</summary>
    private static int Fine(EditSystem tb, int x, int y)
    {
        return tb.Session.Computer.Memory.ReadTryte(1_505_750 + (y * 216) + (x / 3));
    }
}
