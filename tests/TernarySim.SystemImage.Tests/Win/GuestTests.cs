using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Win;

/// <summary>Programs of their own with windows in WIN: what the user sees, and that a bad one does no harm.</summary>
public sealed class GuestTests
{
    private const string DemoPath = @"C:\T\DEMO.EXE";

    private static WinSystem Demo()
    {
        WinSystem win = WinSystem.Start(@"win c:\t\demo.exe", (DemoPath, GuestPrograms.Demo));
        win.Expect("in WIN");
        return win;
    }

    [Fact]
    public void All_controls_work_with_the_mouse()
    {
        WinSystem win = Demo();
        win.ExpectCells("drawn");
        win.Click("Press me");
        win.Expect("click 2");
        win.Click("Loud");
        win.Expect("change 3 1");
        win.Click("Loud");
        win.Expect("change 3 0");
        win.Click("Blue");
        win.Expect("change 5 1");
        win.Click("two");
        win.Expect("change 7 1");
        win.DoubleClick("three");
        win.Expect("taken 7 2");
        (int x, int y) = win.Screen.FindCells("drawn")[0];
        win.Mouse(x, y, 1);
        win.Settle();
        win.Expect("mouse 1 at 16 6");
        win.Mouse(x + 12, y, 1);
        win.Settle();
        win.Expect("mouse 1 at 18 6");
        win.Mouse(x + 12, y);
        win.Settle();
        win.Expect("mouse 0 at 18 6");
    }

    [Fact]
    public void All_controls_work_with_keys()
    {
        WinSystem win = Demo();
        win.Key(WinSystem.Enter, '\r');
        win.Expect("click 2");
        win.Key('L', 'l', alt: true);
        win.Expect("change 3 1");
        win.Key('B', 'b', alt: true);
        win.Expect("change 5 1");
        win.Key(WinSystem.Tab, '\t');
        win.Type("xy");
        win.Expect("change 6 0 xy");
        win.Key(WinSystem.Enter, '\r');
        win.Expect("key 13");
        win.Key('T', '\u0014', ctrl: true);
        win.Expect("menu 1");
        win.Click("File");
        win.Click("Leave");
        win.Gone("Demo");
        win.Leave();
    }

    [Fact]
    public void Closing_is_for_the_program_to_decide()
    {
        WinSystem win = Demo();
        win.AltF(12);
        win.Expect("Really stop?");
        win.Key(WinSystem.Escape, '\u001b');
        win.Expect("it stays");
        win.AltF(12);
        win.Expect("Really stop?");
        win.Type("y");
        win.Gone("Really stop?");
        win.Gone("it stays");
        win.Leave();
        Assert.DoesNotContain("DEMO", win.Shell.Run("ps"), StringComparison.Ordinal);
    }

    /// <summary>The windows below look the same after another one has lain over them, and the program is not asked.</summary>
    [Fact]
    public void Win_paints_the_windows_of_a_guest_again_by_itself()
    {
        WinSystem win = Demo();
        win.Mouse(645, 480);
        win.Settle(400);
        sbyte[] before = win.Screen.Picture();
        win.Key(WinSystem.F1 + 11);
        win.Gone("in WIN");
        win.AltF(9);
        win.Expect("in WIN");
        win.Key(WinSystem.F1 + 11);
        win.AltF(6);
        win.Expect("in WIN");
        win.Settle(400);
        Assert.Equal(before, win.Screen.Picture());
    }

    [Theory]
    [InlineData("files")]
    [InlineData("run")]
    [InlineData("terminal")]
    public void A_guest_starts_from_everywhere(string way)
    {
        WinSystem win = WinSystem.Start(way == "files" ? @"win c:\t" : "win", (DemoPath, GuestPrograms.Demo));
        switch (way)
        {
            case "files":
                win.DoubleClick("DEMO.EXE");
                break;
            case "run":
                win.Key('R', '\u0012', ctrl: true);
                win.Type("c:\\t\\demo\n");
                break;
            default:
                win.DoubleClick("Terminal");
                win.ExpectCells(@"C:\>");
                win.Type("c:\\t\\demo\n");
                break;
        }
        win.Expect("in WIN");
        win.Click("Press me");
        win.Expect("click 2");
        win.Click("File");
        win.Click("Leave");
        win.Gone("Demo");
        if (way == "terminal")
        {
            win.Type("echo and on\n");
            win.ExpectCells("and on");
        }
        win.Leave();
    }

    [Fact]
    public void Two_guests_at_once_and_all_memory_comes_back()
    {
        WinSystem win = WinSystem.Start("win", (DemoPath, GuestPrograms.Demo), (@"C:\T\LEAVES.EXE", GuestPrograms.Leaves));
        win.Leave();
        List<string> memory = [];
        for (int i = 0; i < 3; i++)
        {
            win = WinSystem.Start(win.Shell, @"win c:\t\demo.exe c:\t\leaves.exe");
            win.Click("Off");
            win.Gone("Leaves");
            win.Expect("in WIN");
            win.Click("Press me");
            win.Expect("click 2");
            win.Click("File");
            win.Click("Leave");
            win.Gone("Demo");
            win.Leave();
            memory.Add(win.Shell.Run("mem").Split("Pid")[0]);
        }
        Assert.Equal(memory[0], memory[1]);
        Assert.Equal(memory[1], memory[2]);
    }

    private static WinSystem Asks()
    {
        WinSystem win = WinSystem.Start(@"win c:\t\asks.exe", (@"C:\T\ASKS.EXE", GuestPrograms.Asks));
        win.Expect("ready");
        return win;
    }

    [Fact]
    public void Time_goes_on_and_the_size_can_change()
    {
        WinSystem win = Asks();
        win.Expect("tick 9");
        win.Expect("first line");
        win.Expect("second line");
        win.AltF(8);
        win.Key(39);
        win.Key(39);
        win.Key(WinSystem.Enter, '\r');
        win.Expect("size 42 8");
        win.AltF(10);
        win.Expect("size 105 32");
    }

    [Fact]
    public void It_asks_for_a_line_of_text_and_shares_the_clipboard()
    {
        WinSystem win = Asks();
        win.Click("Name");
        win.Expect("Who are you?");
        win.Type("Grace\n");
        win.Expect("asked 1 Grace");
        win.Click("Copy");
        win.Expect("copied 0");
        win.Click("Name");
        win.Expect("Who are you?");
        win.Key('V', '\u0016', ctrl: true);
        win.Click("OK");
        win.Expect("asked 1 from a guest");
        win.Click("Name");
        win.Key(WinSystem.Escape, '\u001b');
        win.Expect("asked 0 from a guest");
    }

    [Fact]
    public void It_asks_for_a_file()
    {
        WinSystem win = Asks();
        win.Click("Open");
        win.Expect("Open a text");
        win.Click("Drive C:");
        win.DoubleClick("\\HELP");
        win.Key('N', 'n', alt: true);
        win.Type("CALC\n");
        win.Gone("Open a text");
        win.Expect("file 1 C:\\HELP\\CALC.TXT");
        win.Click("Save");
        win.Expect("Save a text");
        win.Type("copy\n");
        win.Expect("is there already. Replace it?");
        win.Type("k");
        win.Gone("is there already. Replace it?");
        win.Type("NEW\n");
        win.Expect("file 1 C:\\HELP\\NEW.TXT");
    }

    private static string Alphabet(int length)
    {
        return new string(Enumerable.Range(0, length).Select((int i) => (char)('a' + (i % 26))).ToArray());
    }

    /// <summary>Waits for the end of the count of BUSY. It looks seldom, because to search the picture takes long.</summary>
    private static void ExpectRight(WinSystem win, int letters)
    {
        // 2026-12-26: was 12 rounds. 600 letters took 29.5 million cycles, and 31.3 since WIN has a checked heap and library.
        for (int i = 0; i < 14 && !win.Sees($"{letters} right, 0 wrong"); i++)
        {
            win.Session.RunFor(2_500_000);
        }
        Assert.True(win.Sees($"{letters} right, 0 wrong"), $"Not all {letters} letters have arrived.");
    }

    /// <summary>Until 2026-12-26 WIN kept 114 keys for a busy program and forgot the rest.</summary>
    [Theory]
    [InlineData(300)]
    [InlineData(600)]
    public void What_is_typed_while_a_program_computes_waits_for_it(int letters)
    {
        WinSystem win = WinSystem.Start(@"win c:\t\busy.exe", (@"C:\T\BUSY.EXE", GuestPrograms.Busy));
        win.Expect("ready");
        win.Session.Type("S" + Alphabet(letters));
        ExpectRight(win, letters);
        win.AltF(4);
        win.Gone("Busy");
    }

    /// <summary>The same program at the prompt, with windows made of characters.</summary>
    [Fact]
    public void What_is_typed_while_a_program_computes_waits_for_it_at_the_prompt()
    {
        ShellSystem shell = ShellSystem.Boot((@"C:\T\BUSY.EXE", GuestPrograms.Busy));
        shell.Session.Type("c:\\t\\busy\n");
        shell.Expect("ready");
        shell.Session.Type("S" + Alphabet(300));
        shell.Expect("300 right, 0 wrong");
    }

    /// <summary>The program needs a moment to close its question; what is typed in this moment is meant for what comes next.</summary>
    [Fact]
    public void What_is_typed_right_after_an_answer_is_not_lost()
    {
        WinSystem win = WinSystem.Start(@"win c:\t\busy.exe", (@"C:\T\BUSY.EXE", GuestPrograms.Busy));
        win.Expect("ready");
        win.Type("Q");
        win.Expect("Go on?");
        win.Session.Type("\n" + Alphabet(20));
        ExpectRight(win, 20);
        win.AltF(4);
        win.Gone("Busy");
    }

    // --- guests that behave badly ---

    [Fact]
    public void One_that_wants_all_memory_is_ended()
    {
        WinSystem win = WinSystem.Start(@"win c:\t\greedy.exe", (@"C:\T\GREEDY.EXE", GuestPrograms.Greedy));
        win.Expect("GREEDY was ended: there is not enough memory");
        win.Click("OK");
        win.Gone("GREEDY");
        win.Leave();
        Assert.DoesNotContain("GREEDY", win.Shell.Run("ps"), StringComparison.Ordinal);
    }

    /// <summary>Menus and the mouse on a title go on while windows of a guest want to come and go.</summary>
    [Fact]
    public void Windows_that_come_and_go_do_not_disturb_what_the_user_holds()
    {
        WinSystem win = WinSystem.Start(@"win c:\t\blink.exe", (@"C:\T\BLINK.EXE", GuestPrograms.Blink));
        for (int i = 0; i < 12; i++)
        {
            win.Session.RunFor(170_000 * i);
            win.Key(WinSystem.F1 + 9);
            win.Key(40);
            win.Key(WinSystem.Escape, '\u001b');
            win.Mouse(330, 90);
            win.Mouse(330, 90, 1);
            win.Mouse(350, 120, 1);
            win.Type("a");
            win.Mouse(350, 120);
        }
        win.Key(WinSystem.F1 + 1, alt: true);
        win.Shell.Expect(@"C:\>");
        string line = win.Shell.Run("ps").Split('\n').First(l => l.TrimEnd().EndsWith("BLINK", StringComparison.Ordinal));
        win.Shell.Run("kill " + line.Trim().Split(' ')[0]);
        win.Key(WinSystem.F1, alt: true);
        win.Gone("Blink");
        win.Leave();
    }

    [Fact]
    public void One_that_does_not_answer_can_be_ended()
    {
        WinSystem win = WinSystem.Start(@"win c:\t\loop.exe", (@"C:\T\LOOP.EXE", GuestPrograms.Loop));
        win.Expect("Stubborn");
        win.Settle(500);
        for (int i = 0; i < 40; i++)
        {
            win.Click("Press");
        }
        win.AltF(12);
        win.Expect("Stubborn (no answer)");
        win.AltF(12);
        win.Expect("does not answer. End it?");
        win.Key(WinSystem.Enter, '\r');
        win.Gone("Stubborn");
        win.Leave();
        Assert.DoesNotContain("LOOP", win.Shell.Run("ps"), StringComparison.Ordinal);
    }

    [Fact]
    public void One_that_floods_leaves_time_for_the_user()
    {
        WinSystem win = WinSystem.Start(@"win c:\t\flood.exe", (@"C:\T\FLOOD.EXE", GuestPrograms.Flood));
        win.Expect("Flood");
        win.Key(WinSystem.F1 + 11);
        win.DoubleClick("Calculator");
        win.Type("12+30=");
        win.Expect("42");
        win.AltF(12);
        win.Key(WinSystem.F1 + 11);
        win.AltF(12);
        win.Expect("Leave WIN");
        win.Key(WinSystem.Enter, '\r');
        win.Shell.Expect(@"C:\>");
        Assert.DoesNotContain("FLOOD", win.Shell.Run("ps"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1000")]
    [InlineData("-7")]
    [InlineData("193000000")]
    [InlineData("GUI_REQUESTS")]
    public void Nonsense_ends_the_connection_and_not_win(string sent)
    {
        WinSystem win = WinSystem.Start(@"win c:\t\liar.exe", (@"C:\T\LIAR.EXE", GuestPrograms.Liar.Replace("WHAT", sent, StringComparison.Ordinal)));
        win.Expect("makes no sense");
        win.Key(WinSystem.Enter, '\r');
        win.Gone("makes no sense");
        win.DoubleClick("Terminal");
        win.ExpectCells(@"C:\>");
        win.Leave();
        Assert.DoesNotContain("LIAR", win.Shell.Run("ps"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_crash_is_told_in_a_window()
    {
        WinSystem win = WinSystem.Start(@"win c:\t\crash.exe", (@"C:\T\CRASH.EXE", GuestPrograms.Crash));
        win.Click("Fall");
        win.Expect("CRASH was stopped: division by zero");
        win.Key(WinSystem.Enter, '\r');
        win.Gone("CRASH was stopped: division by zero");
        win.Gone("Fall");
        win.Leave();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Killed_from_another_screen_its_windows_go(bool fromTerminal)
    {
        WinSystem win = WinSystem.Start(fromTerminal ? "win" : @"win c:\t\demo.exe", (DemoPath, GuestPrograms.Demo));
        if (fromTerminal)
        {
            win.DoubleClick("Terminal");
            win.ExpectCells(@"C:\>");
            win.Type("c:\\t\\demo\n");
        }
        win.Expect("in WIN");
        win.Click("File");             // also with an open menu
        win.Key(WinSystem.F1 + 1, alt: true);
        win.Shell.Expect(@"C:\>");
        string line = win.Shell.Run("ps").Split('\n').First(l => l.TrimEnd().EndsWith("DEMO", StringComparison.Ordinal));
        win.Shell.Run("kill " + line.Trim().Split(' ')[0]);
        win.Key(WinSystem.F1, alt: true);
        win.Key(WinSystem.Escape, '\u001b');
        win.Gone("Demo");
        win.Leave();
    }

    [Fact]
    public void Win_killed_takes_its_guests_with_it()
    {
        WinSystem win = Demo();
        win.Key(WinSystem.F1 + 1, alt: true);
        win.Shell.Expect(@"C:\>");
        string line = win.Shell.Run("ps").Split('\n').First(l => l.TrimEnd().EndsWith("WIN", StringComparison.Ordinal));
        win.Shell.Run("kill " + line.Trim().Split(' ')[0]);
        win.Session.RunFor(2_000_000); // the kernel tells the guest to end; that takes its next turn
        Assert.DoesNotContain("DEMO", win.Shell.Run("ps"), StringComparison.Ordinal);
    }

    [Fact]
    public void Leaving_asks_while_a_guest_runs()
    {
        WinSystem win = Demo();
        win.Key(WinSystem.F1 + 11);
        win.AltF(12);
        win.Expect("Leave WIN");
        win.Key(WinSystem.Escape, '\u001b');
        win.Gone("Leave WIN");
        win.Key(WinSystem.F1 + 11);
        win.AltF(12);
        win.Key(WinSystem.Enter, '\r');
        win.Shell.Expect(@"C:\>");
        Assert.DoesNotContain("DEMO", win.Shell.Run("ps"), StringComparison.Ordinal);
    }

    [Fact]
    public void Pictures_files_and_help_need_one_call_each()
    {
        WinSystem win = WinSystem.Start(@"win c:\t\helpers.exe", (@"C:\T\HELPERS.EXE", GuestPrograms.Helpers), (@"C:\T\A.CSV", "x,\"y, \"\"z\"\"\"\r\n1,,3\n"));
        win.Expect("ready");
        win.Settle(600);
        sbyte[] picture = win.Screen.Picture();
        (int x, int y) = win.Screen.Find("ready")[0];
        List<int> red = [.. Enumerable.Range(0, picture.Length).Where((int i) => picture[i] == 5 && i % WinScreen.Width >= x - 14 && i % WinScreen.Width < x + 50 && i / WinScreen.Width > y + 30)];
        int top = red[0] / WinScreen.Width;
        int Count(int row) => red.Count((int i) => i / WinScreen.Width >= top + row && i / WinScreen.Width < top + row + 14);
        Assert.Equal((14 * 30, 14 * 8, 14 * 5), (Count(0), Count(14), Count(28)));
        // three places in a tryte, eight widths, two rows
        Assert.Equal(3 * 36 * 2, Enumerable.Range(0, picture.Length).Count((int i) => picture[i] == 7 && i % WinScreen.Width >= x + 80 && i % WinScreen.Width < x + 220 && i / WinScreen.Width > y + 30));
        win.Click("Load");
        win.Expect("x+y, \"z\"/1++3/");
        win.Click("Save");
        win.Expect("saved");
        Assert.Equal("\"a \"\"b\"\", c\"", win.Shell.CheckedVolume().ReadText(@"C:\T\B.CSV"));
        win.Click("Bad");
        win.Expect("C:\\NO\\B.CSV");
        win.Key(WinSystem.Enter, '\r');
        win.Expect("not saved");
        win.Click("Help");
        win.ExpectCells("CALC [expression]");
        win.Key(WinSystem.Escape, '\u001b');
        win.Gone("CALC");
        win.Click("not saved");
    }

    /// <summary>Bold letters are the plain ones and once more a pixel to the right.</summary>
    [Fact]
    public void Letters_on_a_canvas_can_be_bold()
    {
        WinSystem win = WinSystem.Start(@"win c:\t\demo.exe", (DemoPath, """
            #include <gui.h>
            int main(void)
            {
                struct gui_event e;
                int w;
                gui_start();
                w = gui_window("Bold", 30, 8);
                gui_control(w, 1, GUI_CANVAS, 0, 0, 30, 8, "");
                gui_draw(w, 1, 12, 14, "Ring", BLUE);
                gui_draw(w, 1, 12, 42, "Ring", BLUE + STYLE_BOLD);
                while (gui_wait(&e, -1) > 0 && e.kind != GUI_CLOSE) { }
                gui_end();
                return 0;
            }
            """));
        win.ExpectCells("Ring");
        win.Mouse(645, 480);
        win.Settle(400);
        (int x, int y) = Assert.Single(win.Screen.FindCells("Ring"));
        sbyte[] picture = win.Screen.Picture();
        sbyte blue = -11;
        bool Is(int column, int row)
        {
            return picture[(row * WinScreen.Width) + column] == blue;
        }
        int ink = 0;
        for (int row = y - 8; row < y + 8; row++)
        {
            for (int column = x - 14; column < x + 14; column++)
            {
                Assert.Equal(Is(column, row) || Is(column - 1, row), Is(column, row + 28));
                ink += Is(column, row) ? 1 : 0;
            }
        }
        Assert.True(ink > 20);
    }
}
