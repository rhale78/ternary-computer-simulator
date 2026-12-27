using System.Globalization;
using TernarySim.Core;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.SystemImage.Tests.Win;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Browse;

/// <summary>WEB, the browser with a window. What a page is and may do is tested with BROWSE: both have the same parts.</summary>
public sealed class WebTests(ITestOutputHelper output)
{
    private const int Backspace = 8;
    private const int PageDown = 34;

    private const string Page = "<title>A page</title><h1>Fruit</h1><p>Read about <a href=b.htm>pears</a> and <a href=#end>the end</a>."
        + "<form action=b.htm><p>Name <input name=n size=12> <input type=checkbox name=c>ripe "
        + "<select name=s><option>red<option>green<option>blue</select> <input type=submit value=Send></form>";

    private static string Long()
    {
        return Page + string.Concat(Enumerable.Range(1, 60).Select((int i) => $"<p>paragraph {i}")) + "<p id=end>the last line";
    }

    /// <summary>Looks every 20 ms of the machine: to search the picture takes long.</summary>
    private static bool Until(WinSystem win, Func<bool> condition, int milliseconds)
    {
        for (int i = 0; i < milliseconds; i += 20)
        {
            win.Session.RunFor(100_000);
            if (condition())
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>All at once. Until 2026-12-26 in parts of 15 letters, because WIN forgot what was typed for a busy program.</summary>
    private static void Write(WinSystem win, string text)
    {
        win.Type(text);
    }

    private static void Go(WinSystem win, string address)
    {
        win.Key('L', '\u000c', ctrl: true);
        win.Type(address + "\n");
    }

    [Fact]
    public void Links_with_keys_and_mouse()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\web.exe", (@"C:\T\A.HTM", Long()), (@"C:\T\B.HTM", "<title>Other</title><p>a page about pears"));
        win.ExpectCells("This page is a file of your own computer.");
        Go(win, @"C:\T\A.HTM");
        win.ExpectCells("Read about");
        win.Expect("A page - Web");
        win.Key(WinSystem.Tab, '\t');
        win.Expect(@"C:\T\b.htm");                                           // the last row says where it leads
        win.Key(WinSystem.Enter, '\r');
        win.ExpectCells("a page about pears");
        win.Expect("Other - Web");
        win.Key(Backspace, '\b');
        win.ExpectCells("Read about");
        win.ExpectCells("the end");
        (int x, int y) = win.Screen.FindCells("the end")[0];
        win.Click(x, y);
        win.ExpectCells("the last line");
        win.Mouse(x, y, wheel: -90);
        win.Settle();
        win.ExpectCells("Read about");
        win.ExpectCells("pears");
        (x, y) = win.Screen.FindCells("pears")[0];
        win.Click(x, y);
        win.ExpectCells("a page about pears");
        win.Key('X', alt: true);
        win.Gone("Other - Web");
    }

    [Fact]
    public void It_is_among_the_extras_and_opens_pages_in_Files()
    {
        WinSystem win = WinSystem.Start("win", (@"C:\T\A.HTM", Page));
        win.Click("Extras");
        win.DoubleClick("Web");
        win.ExpectCells("This page is a file of your own computer.");
        win.Key('X', alt: true);
        win.Gone("BROWSE - Web");
        win.Leave();
        win = WinSystem.Start(@"win c:\t", (@"C:\T\A.HTM", Page));
        win.DoubleClick("A.HTM");
        win.ExpectCells("Read about");
        win.Expect("A page - Web");
    }

    [Fact]
    public void Forms_and_finding()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\web.exe", (@"C:\T\A.HTM", Long()), (@"C:\T\B.HTM", "sent"));
        Go(win, @"C:\T\A.HTM");
        win.ExpectCells("Read about");
        for (int i = 0; i < 3; i++)
        {
            win.Key(WinSystem.Tab, '\t');
        }
        win.Type("Ann & Bob");
        win.ExpectCells("[Ann & Bob   ]");
        win.Key(WinSystem.Tab, '\t');
        win.Key(32, ' ');
        win.ExpectCells("[x]ripe");
        win.Key(WinSystem.Tab, '\t');
        win.Key(WinSystem.Enter, '\r');
        win.Expect("green");                                                 // the list of the choice
        win.DoubleClick("blue");
        win.ExpectCells("blue");
        win.Key('F', '\u0006', ctrl: true);
        win.Expect("Find on this page");
        win.Type("PARAGRAPH 44\n");
        win.ExpectCells("paragraph 44");
        win.Key('F', '\u0006', ctrl: true);
        win.Expect("Find on this page");
        win.Type("nowhere\n");
        win.Expect("This text is not on the page.");
        win.Key('S', '\u0013', ctrl: true);
        win.Expect("Save the page");
        win.Type("C:\\T\\SAVED.HTM\n");
        win.Expect(@"C:\T\SAVED.HTM is written");
        Assert.Equal(Long(), win.Shell.CheckedVolume().ReadText(@"C:\T\SAVED.HTM"));
    }

    /// <summary>An option without a value has its text as value, however long that is.</summary>
    [Fact]
    public void Options_with_long_texts()
    {
        string options = string.Concat(Enumerable.Range(1, 30).Select((int i) => $"<option>number {i} {new string('x', 300)}"));
        WinSystem win = WinSystem.Start(@"win c:\bin\web.exe", (@"C:\T\A.HTM", $"<title>Options</title><p>choose <select name=s>{options}</select> behind"));
        Go(win, @"C:\T\A.HTM");
        win.ExpectCells("choose");
        win.Key(WinSystem.Tab, '\t');
        win.Key(WinSystem.Enter, '\r');
        win.Expect("number 2 xxx");
        win.Settle(500);
        win.Key(40);
        win.Key(40);
        win.Key(WinSystem.Enter, '\r');
        win.ExpectCells("number 3 xxx");
        win.Key('X', alt: true);
        win.Gone("Options - Web");
        Assert.DoesNotContain("WEB", win.Session.Log, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A window without anything to choose would take all keys and never go away.</summary>
    [Fact]
    public void A_list_without_options_opens_no_window()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\web.exe", (@"C:\T\A.HTM", "<title>Empty</title><p>none <select name=s></select> <a href=B.HTM>next</a>"), (@"C:\T\B.HTM", "arrived"));
        Go(win, @"C:\T\A.HTM");
        win.ExpectCells("none");
        win.Key(WinSystem.Tab, '\t');
        win.Key(WinSystem.Enter, '\r');
        win.Settle(1000);
        win.Key(WinSystem.Tab, '\t');
        win.Key(WinSystem.Enter, '\r');
        win.ExpectCells("arrived");
        Assert.False(win.Sees("Choose"));
    }

    /// <summary>The cursor of a long address that leads nowhere does not stay for the field that has the keys again.</summary>
    [Fact]
    public void After_an_address_the_field_has_its_own_cursor()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\web.exe", (@"C:\T\A.HTM", "<title>Field</title><p>Name <input name=n size=12 value=abc>"));
        Go(win, @"C:\T\A.HTM");
        win.ExpectCells("[abc ");
        win.Key(WinSystem.Tab, '\t');
        win.Expect("Write. Enter sends the form");
        win.Key('L', '\u000c', ctrl: true);
        Write(win, "gopher:" + new string('a', 600) + "\n");
        win.Expect("cannot go to");
        win.Key(WinSystem.Escape, '\u001b');
        win.Type("Z");
        win.ExpectCells("[abcZ ");
        win.Key('L', '\u000c', ctrl: true);
        Write(win, new string('b', 600));
        win.Key(WinSystem.Escape, '\u001b');
        win.Type("Y");
        win.ExpectCells("[abcZY ");
        win.Key('X', alt: true);
        win.Gone("Field - Web");
        Assert.DoesNotContain("WEB", win.Session.Log, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void At_the_prompt_and_from_a_server()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\W\INDEX.HTM", "<title>Start</title><p>over the wire <a href=none.htm>none</a> <a href=\"C:\\T\\X.HTM\">mine</a>"));
        system.Session.Type("httpd c:\\w &\n");
        system.Session.RunFor(20_000_000);
        system.Session.Type("web 127.0.0.1\n");
        system.Expect("over the wire none mine");
        system.Expect("http://127.0.0.1/");
        system.Session.Press(WinSystem.Tab, '\t');
        system.Session.Press(WinSystem.Enter, '\r');
        system.Expect("The server says: 404 Not Found");
        system.Session.Press(Backspace, '\b');
        system.Expect("over the wire none mine");
        system.Session.Press(WinSystem.Tab, '\t');
        system.Session.Press(WinSystem.Enter, '\r');
        system.Expect("This leads to a file of this computer.");
        system.Session.Press(WinSystem.Enter, '\r');
        system.Session.Press('X', alt: true);
        system.Expect(@"C:\>");
    }

    [Fact]
    public void The_window_grows_and_a_page_scrolls_quickly()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\web.exe", (@"C:\T\A.HTM", BrowseSpeedTests.OrdinaryPage()));
        win.ExpectCells("This page is a file of your own computer.");
        win.Key('L', '\u000c', ctrl: true);
        win.Type(@"C:\T\A.HTM");
        win.Settle(1000);
        long before = win.Session.Computer.Cpu.Cycles;
        long Milliseconds()
        {
            return (win.Session.Computer.Cpu.Cycles - before) / 5000;
        }
        win.Session.Press(WinSystem.Enter, '\r');
        Assert.True(Until(win, () => win.Screen.FindCells("The quick brown fox").Count > 0, 2_000), "Nothing is shown.");
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"the first lines after {Milliseconds()} ms"));
        Assert.InRange(Milliseconds(), 1, 1000);
        Assert.True(Until(win, () => win.Sees("Line 1 to 20 of"), 6_000), "The page does not come to an end.");
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"ready after {Milliseconds()} ms"));
        win.Settle(2000);
        for (int i = 0; i < 6; i++)                                          // at different moments of WIN's own work
        {
            win.Key(36);
            win.Session.RunFor(5_000_000 + (i * 137_000));
            before = win.Session.Computer.Cpu.Cycles;
            win.Session.Press(PageDown);
            Assert.True(Until(win, () => win.Screen.FindCells("Pear").Count > 0, 1_000), "It scrolls too slowly.");
            long took = Milliseconds();
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"a screen further: {took} ms"));
            Assert.InRange(took, 1, 340);                                    // 360 until 2026-12-26: two busy pages shared one entry of the page guard
        }
        int[] known = win.Session.Computer.Cpu.Guard.Where((int entry) => entry != CpuState.NoPage).Select((int entry) => T3.Shr(entry, 6)).ToArray();
        Assert.Equal(known.Distinct(), known);                               // the kernel enters no page twice
        win.Key(WinSystem.F1 + 9, alt: true);                                // as large as the screen
        win.Settle(3000);
        win.Key(36);
        win.ExpectCells("The quick brown fox");
        win.Key(35);                                                         // the last link has the keys while the lines become shorter
        win.Key(WinSystem.Tab, '\t', shift: true);
        win.Key(WinSystem.F1 + 9, alt: true);
        win.Settle(3000);
        win.ExpectCells("Pear");
        win.Key(36);
        win.ExpectCells("The quick brown fox");
    }
}
