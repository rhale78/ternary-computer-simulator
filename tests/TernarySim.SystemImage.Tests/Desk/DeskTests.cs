using System.Text.RegularExpressions;

namespace TernarySim.SystemImage.Tests.Desk;

/// <summary>DESK as its user sees it: keys and mouse in, the screen out.</summary>
public sealed class DeskTests
{
    [Fact]
    public void Start_ShowsBarTerminalAndKeys()
    {
        DeskSystem desk = DeskSystem.Start();
        Assert.Contains("Programs   Window", desk.Rows[0]);
        Assert.Matches(@"\d\d:\d\d$", desk.Rows[0]);
        Assert.Contains("1 Terminal", desk.Rows[2]);
        Assert.Contains(@"│C:\>", desk.Rows[3]);
        Assert.Contains("F12 Menu", desk.Rows[24]);
    }

    [Fact]
    public void TwoTerminals_OneListsWhileTheOtherWorks()
    {
        DeskSystem desk = DeskSystem.Start("desk", (@"C:\T\LOOP.BAT", "@for %%i in (1 2 3 4 5 6 7 8 9) do sort c:\\help\\edit.txt > c:\\t\\out.txt\n@echo all sorted\n"));
        desk.Type("c:\\t\\loop\n");
        desk.Menu('t');
        desk.Type("dir c:\\help\n");
        desk.Expect("trytes free");
        Assert.Contains("DESK.TXT", desk.Screen + Scrolled(desk));
        desk.Key('1', alt: true);
        desk.Expect("all sorted");
        Assert.Contains("1 Terminal", desk.Rows[2]);
    }

    private static string Scrolled(DeskSystem desk)
    {
        desk.Type("cls\ndir c:\\help\\d*.*\n");
        desk.Expect("DESK.TXT");
        return desk.Screen;
    }

    [Fact]
    public void Focus_FollowsKeysNumbersAndClicks()
    {
        DeskSystem desk = DeskSystem.Start();
        desk.Menu('t');
        desk.Type("echo second\n");
        desk.AltF(6);
        desk.Type("echo first\n");
        (int col, int row) = desk.Find("first");
        Assert.True(col < 12 && row < 6, desk.Screen);
        desk.Key(9, alt: true);
        desk.Type("cls\necho two\n");
        Assert.DoesNotContain("second", desk.Screen);
        desk.Click(4, 2);                              // the title of the first window, left of the second one
        desk.Type("echo click\n");
        Assert.True(desk.Find("click").Col < 12, desk.Screen);
    }

    [Fact]
    public void Move_WithKeysAndWithTheMouse()
    {
        DeskSystem desk = DeskSystem.Start();
        (int col, int row) = desk.Find(@"C:\>");
        desk.AltF(7);
        Assert.Contains("Arrows", desk.Rows[24]);
        desk.Key(DeskSystem.Right);
        desk.Key(DeskSystem.Right);
        desk.Key(DeskSystem.Down);
        desk.Key(DeskSystem.Enter);
        Assert.Equal((col + 2, row + 1), desk.Find(@"C:\>"));
        desk.AltF(7);
        desk.Key(DeskSystem.Left);
        desk.Key(DeskSystem.Escape);
        Assert.Equal((col + 2, row + 1), desk.Find(@"C:\>"));
        desk.Drag(col + 20, row, col + 25, row + 3);
        Assert.Equal((col + 7, row + 4), desk.Find(@"C:\>"));
        desk.Type("echo here\n");
        Assert.Contains("here", desk.Screen);
    }

    [Fact]
    public void Resize_TheShellWritesInTheNewWidth()
    {
        DeskSystem desk = DeskSystem.Start();
        desk.AltF(8);
        for (int i = 0; i < 8; i++)
        {
            desk.Key(DeskSystem.Left, ctrl: true);
        }
        desk.Key(DeskSystem.Enter);
        desk.Type("cls\necho 1234567890123456789012345678901234567890\n");
        Assert.Contains("│echo 123", desk.Screen.Replace(@"C:\>", "", StringComparison.Ordinal));
        string line = desk.Rows.First(r => r.Contains(@"C:\>echo", StringComparison.Ordinal));
        Assert.Equal(22, line.LastIndexOf('│') - line.IndexOf('│') - 1);
        desk.Drag(24, 19, 54, 12);
        desk.Type("cls\necho 1234567890123456789012345678901234567890\n");
        Assert.Contains("│1234567890123456789012345678901234567890 ", desk.Screen);
    }

    [Fact]
    public void SmallWindow_LongLinesMoreAndDirStopWhereItEnds()
    {
        DeskSystem desk = DeskSystem.Start();
        desk.Drag(70, 19, 34, 10);                     // the lower right corner
        desk.Type("cls\n");
        string line = desk.Rows.First(r => r.Contains(@"C:\>", StringComparison.Ordinal));
        int width = line.LastIndexOf('│') - line.IndexOf('│') - 1;
        int height = desk.Rows.Count(r => r.StartsWith(" │", StringComparison.Ordinal));
        Assert.InRange(width, 20, 40);
        string words = string.Concat(Enumerable.Repeat("abcdefghi ", 6));
        desk.Type("echo " + words);
        desk.Key(36);                                  // Home goes back over the ends of the rows
        Assert.Equal(desk.Find("echo abc").Col, desk.Session.Computer.Video.Cursor % 80);
        desk.Key(DeskSystem.Escape);
        desk.Type("cls\nmore c:\\readme.txt\n");
        desk.Expect("-- More");
        Assert.Contains("TernDOS - a small", desk.Screen);
        Assert.Contains("-- More", desk.Rows[2 + height]);
        desk.Type("q");
        desk.Type("cls\ndir /p c:\\bin\n");
        desk.Settle(500);
        Assert.Contains("ASM.EXE", desk.Screen);
        desk.Key(DeskSystem.Escape);
    }

    [Fact]
    public void Files_FollowsTheSizeOfItsWindow()
    {
        DeskSystem desk = DeskSystem.Start("desk files");
        desk.Expect("F9 Drive");
        desk.AltF(8);
        for (int i = 0; i < 6; i++)
        {
            desk.Key(DeskSystem.Left, ctrl: true);
        }
        desk.Key(DeskSystem.Enter);
        Assert.Contains("F1 Keys", desk.Screen);
        Assert.DoesNotContain("F9 Drive", desk.Screen);
        Assert.Matches(@"README\.TXT .*20\d\d-\d\d-\d\d", desk.Screen);
    }

    [Fact]
    public void Close_AsksOnlyWhenAProgramRuns()
    {
        DeskSystem desk = DeskSystem.Start();
        desk.Type("sort\n");
        desk.AltF(12);
        desk.Expect("SORT is still running in window 1");
        desk.Key(DeskSystem.Enter);                    // the safe answer is the first one
        Assert.Contains("1 Terminal", desk.Rows[2]);
        desk.AltF(12);
        desk.Type("c");
        desk.Gone("1 Terminal");
        desk.Menu('t');
        desk.AltF(12);
        Assert.DoesNotContain("still running", desk.Screen);
        Assert.DoesNotContain("Terminal", desk.Rows[0]);
    }

    [Fact]
    public void Buttons_HideEnlargeAndClose()
    {
        DeskSystem desk = DeskSystem.Start();
        desk.Click(desk.Rows[2].IndexOf('↓'), 2);
        Assert.DoesNotContain(@"C:\>", desk.Screen);
        desk.Click(desk.Rows[0].IndexOf("Terminal", StringComparison.Ordinal), 0);
        Assert.Contains(@"C:\>", desk.Screen);
        desk.Click(desk.Rows[2].IndexOf('↑'), 2);
        Assert.StartsWith(@"C:\>", desk.Rows[1]);
        desk.Click(desk.Rows[0].IndexOf('↕'), 0);
        Assert.Contains(@"│C:\>", desk.Rows[3]);
        desk.Click(desk.Rows[24].IndexOf("Hide", StringComparison.Ordinal), 24);       // the keys in the last row are buttons, too
        Assert.DoesNotContain(@"C:\>", desk.Screen);
        desk.Click(desk.Rows[0].IndexOf("Terminal", StringComparison.Ordinal), 0);
        desk.Click(desk.Rows[2].IndexOf('×'), 2);
        Assert.DoesNotContain("Terminal", desk.Rows[0]);
    }

    [Fact]
    public void Edit_WorksInALargeAndInASmallWindow()
    {
        DeskSystem desk = DeskSystem.Start();
        desk.Type("edit c:\\t\\new.txt\n");
        desk.Expect("new.txt");
        desk.Type("written in a window");
        desk.Expect("written in a window");       // typed while EDIT was still being loaded: nothing gets lost
        Assert.Contains("1 Terminal", desk.Rows[2]);
        desk.Key(DeskSystem.F1 + 1);                   // F2 saves
        desk.AltF(10);
        desk.Settle(600);
        Assert.StartsWith("│written in a window", desk.Rows[3]);
        Assert.Equal('┐', desk.Rows[2][79]);           // the frame has followed the size of the window
        desk.Key('X', alt: true);
        desk.Expect(@"C:\>");
        Assert.StartsWith("written in a window", desk.Shell.CheckedVolume().ReadText(@"C:\T\NEW.TXT"));
    }

    [Fact]
    public void Menu_StartsAToolASampleAndACommand()
    {
        DeskSystem desk = DeskSystem.Start();
        desk.Menu('s');
        desk.Expect("ADDER");
        desk.Key(DeskSystem.End);                      // 2026-12-24: the list has more programs than lines
        desk.Expect("TUNE");
        desk.Type("hh");                               // HELLO, then HI
        desk.Type("h");
        desk.Key(DeskSystem.Escape);
        desk.Key(DeskSystem.Escape);
        desk.Menu('r');
        desk.Type("ver");
        desk.Key(DeskSystem.Enter);
        desk.Expect("TernDOS 1.0");
        desk.Expect("Enter closes");
        desk.Key(DeskSystem.Enter);
        desk.Gone("Enter closes");
        desk.Menu('a');
        desk.Expect("Pascal's triangle");
    }

    [Fact]
    public void GraphicsProgram_GetsTheScreenAndGivesItBack()
    {
        DeskSystem desk = DeskSystem.Start("desk c:\\samples\\mandel");
        Assert.Equal(1, desk.Session.Computer.Video.Mode);
        desk.Settle(1000);
        desk.Key(DeskSystem.Escape);
        Assert.True(desk.Session.RunUntil(s => s.Computer.Video.Mode == 0, 400_000_000));
        desk.Expect("F12 Menu");
        Assert.Contains("Programs   Window", desk.Rows[0]);
    }

    [Fact]
    public void Leave_BringsBackPromptMemoryAndProcesses()
    {
        DeskSystem desk = DeskSystem.Start();
        desk.Menu('t');
        desk.Type("dir\n");
        desk.Leave();                                  // the first time the kernel keeps memory for its process slots
        string memory = Free(desk.Shell.Run("mem"));
        string processes = Processes(desk.Shell.Run("ps"));
        desk.Session.Type("desk\n");
        desk.Expect("F12 Menu");
        desk.Settle();
        desk.Menu('t');
        desk.Type("dir\n");
        desk.Leave();
        Assert.Equal(memory, Free(desk.Shell.Run("mem")));
        Assert.Equal(processes, Processes(desk.Shell.Run("ps")));
    }

    /// <summary>The lines with free memory and with what the kernel uses.</summary>
    private static string Free(string mem)
    {
        return string.Join('\n', mem.Split('\n').Where(l => l.Contains("free", StringComparison.Ordinal) || l.Contains("uses", StringComparison.Ordinal)));
    }

    private static string Processes(string ps)
    {
        return Regex.Replace(ps, @"^ *\d+|\d+\.\d+", "", RegexOptions.Multiline);
    }

    [Fact]
    public void Leave_AsksWhenAProgramRuns()
    {
        DeskSystem desk = DeskSystem.Start();
        desk.Type("sort\n");
        desk.Menu('l');
        desk.Expect("still running");
        desk.Type("s");
        Assert.Contains("F12 Menu", desk.Screen);
        desk.Menu('l');
        desk.Type("l");
        desk.Shell.Expect(@"C:\>");
        desk.Gone("F12 Menu");
        Assert.Equal("alive", desk.Shell.Run("echo alive"));
    }

    [Fact]
    public void Killed_FromAnotherScreen_LeavesAPromptAndNoPrograms()
    {
        DeskSystem desk = DeskSystem.Start();
        desk.Type("sort\n");
        desk.AltF(2);
        desk.Type("c:\\bin\\ps\n");
        desk.Expect("DESK");
        string line = desk.Rows.First(r => r.Contains("DESK", StringComparison.Ordinal));
        desk.Type($"kill {line.Trim().Split(' ')[0]}\n");
        desk.AltF(1);
        desk.Shell.Expect(@"C:\>");
        Assert.DoesNotContain("F12 Menu", desk.Screen);
        string processes = desk.Shell.Run("ps");
        Assert.DoesNotContain("DESK", processes);
        Assert.DoesNotContain("SORT", processes);
    }

    [Fact]
    public void Idle_TheProcessorSleeps()
    {
        DeskSystem desk = DeskSystem.Start();
        desk.Menu('t');
        desk.Settle(1500);
        double load = desk.Load(2000);
        Assert.True(load < 5, $"The idle desktop keeps the processor busy for {load:F2} % of the time.");
    }

    [Fact]
    public void Drag_AStepTakesLessThan50Milliseconds()
    {
        DeskSystem desk = DeskSystem.Start();
        desk.Menu('t');
        desk.Settle(1500);
        const int col = 30;
        const int row = 3;                             // the title of the second window
        desk.Mouse(col, row);
        desk.Mouse(col, row, 1);
        long before = desk.Session.Computer.Cpu.Cycles;
        string old = desk.Rows[row];
        desk.Session.Computer.Mouse.Update(col + 3, row + 2, 0, 0, 1);
        while (desk.Rows[row] == old || !desk.Session.Computer.Cpu.Halted)
        {
            desk.Session.Engine.Run(500);
            Assert.True(desk.Session.Computer.Cpu.Cycles - before < 250_000, "The window follows too slowly.");
        }
    }
}
