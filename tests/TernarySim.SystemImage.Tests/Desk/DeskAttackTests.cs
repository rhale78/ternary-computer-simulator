namespace TernarySim.SystemImage.Tests.Desk;

/// <summary>DESK under impatient and hostile hands.</summary>
public sealed class DeskAttackTests
{
    private const int F1 = DeskSystem.F1;

    private const string Flood = """
        #include <stdio.h>
        int main(void) { for (int i = 0; ; i++) printf("line %d of a text that has no end and wraps in a narrow window\n", i); }
        """;

    /// <summary>Takes all memory in pieces down to 27 trytes.</summary>
    private const string Glutton = """
        #include <dos.h>
        int main(void)
        {
            for (int n = 200000; n > 27; n = n * 2 / 3) while (dos_alloc(n)) ;
            dos_write(1, "all eaten\n", 10);
            for (;;) dos_sleep(1000);
        }
        """;

    [Fact]
    public void NoMemoryLeft_MenuQuestionsAndLeavingStillWork()
    {
        DeskSystem desk = DeskSystem.Start("desk", (@"C:\T\EAT.EXE", Glutton));
        desk.Type("c:\\t\\eat\n");
        desk.Expect("all eaten");
        desk.Key(DeskSystem.F12);
        Assert.Contains("Leave DESK", desk.Screen);
        desk.Type("t");
        desk.Expect("not enough memory");
        desk.Key(DeskSystem.Escape);
        desk.AltF(12);
        desk.Expect("EAT is still running");
        desk.Type("k");
        desk.Menu('l');
        desk.Expect("still running");
        desk.Type("l");
        desk.Shell.Expect(@"C:\>");
        desk.Gone("F12 Menu");
        Assert.Equal("alive", desk.Shell.Run("echo alive"));
    }

    [Fact]
    public void F12_OpensTheMenuAlthoughTheProgramNeverReadsItsKeys()
    {
        DeskSystem desk = DeskSystem.Start("desk c:\\t\\deaf", (@"C:\T\DEAF.EXE", "int main(void) { for (;;) ; }"));
        for (int i = 0; i < 100; i++)
        {
            desk.Session.Type("k");
        }
        desk.Session.RunFor(10_000_000);
        desk.Key(DeskSystem.F12);
        Assert.Contains("Leave DESK", desk.Screen);
    }

    [Fact]
    public void Bar_IsThereAgainWhenAWindowLiesOverOneThatFillsTheScreen()
    {
        DeskSystem desk = DeskSystem.Start("desk");
        desk.Settle(500);
        desk.Session.Press(DeskSystem.Enter, '\r', alt: true);
        desk.Settle(500);
        Assert.DoesNotContain("Programs", desk.Rows[0]);
        desk.Menu('t');
        desk.Settle(1500);
        Assert.Contains("Programs   Window", desk.Rows[0]);
        Assert.Contains("2 Terminal", desk.Rows[0]);
        desk.AltF(6);
        Assert.DoesNotContain("Programs", desk.Rows[0]);
        desk.AltF(6);
        Assert.Contains("Programs   Window", desk.Rows[0]);
        desk.Click(desk.Rows[0].IndexOf("1 Terminal", StringComparison.Ordinal), 0);
        Assert.DoesNotContain("Programs", desk.Rows[0]);
    }

    [Fact]
    public void WidestWindow_HasItsWholeFrameWhereverItLies()
    {
        DeskSystem desk = DeskSystem.Start();
        desk.AltF(8);
        for (int i = 0; i < 4; i++)
        {
            desk.Key(DeskSystem.Right, ctrl: true);
        }
        desk.Key(DeskSystem.Enter);
        desk.AltF(7);
        for (int i = 0; i < 3; i++)
        {
            desk.Key(DeskSystem.Left, ctrl: true);
        }
        desk.Key(DeskSystem.Enter);
        int edge = desk.Rows[5].IndexOf('│');
        Assert.InRange(edge, 40, 79);
        Assert.Equal(edge, desk.Rows[2].IndexOf('×') + 1);
        int bottom = Array.FindIndex(desk.Rows, r => r.Contains('┘'));
        Assert.Equal(edge, desk.Rows[bottom].IndexOf('┘'));
        Assert.DoesNotContain("└", desk.Rows[2]);
        desk.Click(desk.Rows[2].IndexOf('×'), 2);
        Assert.DoesNotContain("Terminal", desk.Rows[0]);
    }

    /// <summary>
    /// DESK gets a new turn with every movement of the mouse. Before, about one step in twenty took up to 500,000 cycles,
    /// because DESK had just used up its turn; which one it was changed with every change of the kernel.
    /// </summary>
    [Fact]
    public void Drag_FollowsTheMouseWhileTheProgramPrintsWithoutEnd()
    {
        DeskSystem desk = DeskSystem.Start("desk c:\\t\\flood", (@"C:\T\FLOOD.EXE", Flood));
        desk.Settle(1000);
        desk.Mouse(35, 2);
        desk.Mouse(35, 2, 1);
        (int Col, int Row)[] steps = [(40, 5), (44, 9), (60, 20), (10, 3), (30, 12), (38, 7), (20, 4), (52, 15)];
        int slow = 0;
        foreach ((int col, int row) in Enumerable.Repeat(steps, 15).SelectMany(all => all))
        {
            long before = desk.Session.Computer.Cpu.Cycles;
            desk.Session.Computer.Mouse.Update(col, row, 0, 0, 1);
            while (!desk.Rows[row].Contains('×') && !desk.Rows[row].Contains("FLOOD", StringComparison.Ordinal))
            {
                desk.Session.Engine.Run(1000);
                Assert.True(desk.Session.Computer.Cpu.Cycles - before < 1_000_000, $"The window does not reach row {row} in 200 ms:\n{desk.Screen}");
            }
            slow += desk.Session.Computer.Cpu.Cycles - before < 250_000 ? 0 : 1;
            desk.Session.RunFor(100_000);
        }
        Assert.Equal(0, slow);
    }

    [Fact]
    public void Typing_WorksWhileAHiddenProgramKeepsTheProcessorBusy()
    {
        DeskSystem desk = DeskSystem.Start("desk c:\\t\\flood", (@"C:\T\FLOOD.EXE", Flood));
        desk.AltF(9);
        desk.Menu('t');
        desk.Settle(1500);
        desk.Type("echo quick\n");
        desk.Settle(500);
        Assert.Contains("quick\n", desk.Screen.Replace(" ", "", StringComparison.Ordinal).Replace("│", "", StringComparison.Ordinal));
    }

    [Fact]
    public void Cursor_ComesBackAfterAnotherProgramHasWrittenOverTheScreen()
    {
        DeskSystem desk = DeskSystem.Start("c:\\t\\later &\ndesk", (@"C:\T\LATER.EXE", """
            #include <dos.h>
            #include <stdio.h>
            int main(void) { dos_sleep(5000); puts("over your screen"); return 0; }
            """));
        desk.Settle(6000);
        Assert.DoesNotContain("over your screen", desk.Screen);
        (int col, int row) = desk.Find(@"C:\>");
        Assert.Equal((row * 80) + col + 4, desk.Session.Computer.Video.Cursor);
    }

    [Fact]
    public void Start_InTheBackgroundIsRefused()
    {
        Shell.ShellSystem shell = Shell.ShellSystem.Boot();
        shell.Session.Type("desk &\n");
        shell.Expect("background");
        shell.Session.RunFor(5_000_000);
        Assert.DoesNotContain("F12 Menu", shell.Screen);
    }

    [Fact]
    public void DeskInsideDesk_SaysThatItIsRunning()
    {
        DeskSystem desk = DeskSystem.Start();
        desk.Type("desk\n");
        desk.Expect("running already");
        desk.Leave();
    }

    [Fact]
    public void NineWindows_ClosedInAnyOrder_LeaveNothingBehind()
    {
        DeskSystem desk = DeskSystem.Start();
        for (int i = 0; i < 8; i++)
        {
            desk.Menu('t');
        }
        desk.Menu('t');
        desk.Expect("nine windows already");
        desk.Key(DeskSystem.Escape);
        foreach (char number in "519374286")
        {
            desk.Key(number, alt: true);
            desk.AltF(12);
        }
        Assert.DoesNotContain("Terminal", desk.Screen[..240]);
        desk.Menu('t');
        desk.Type("echo again\n");
        Assert.Contains("again", desk.Screen);
        desk.Leave();
        Assert.DoesNotContain("DESK", desk.Shell.Run("ps"));
    }

    [Fact]
    public void DoubleClickOnTheCross_ClosesOneWindowOnly()
    {
        DeskSystem desk = DeskSystem.Start();
        desk.AltF(10);
        desk.Menu('t');
        desk.AltF(10);
        int col = desk.Rows[0].IndexOf('×');
        desk.Mouse(col, 0, 1);
        desk.Mouse(col, 0);
        desk.Mouse(col, 0, 1);
        desk.Mouse(col, 0);
        desk.Settle();
        Assert.Contains("1 Terminal", desk.Rows[0]);
        Assert.DoesNotContain("2 Terminal", desk.Rows[0]);
    }

    [Fact]
    public void SmallestWindow_SaysHowToCloseIt()
    {
        DeskSystem desk = DeskSystem.Start("desk ver");
        desk.Expect("Enter closes");
        desk.AltF(8);
        for (int i = 0; i < 12; i++)
        {
            desk.Key(DeskSystem.Left, ctrl: true);
            desk.Key(DeskSystem.Up, ctrl: true);
        }
        desk.Key(DeskSystem.Enter);
        Assert.Contains("Enter closes", desk.Screen);
    }

    [Fact]
    public void Killed_WithCtrlCAndFromAnotherScreen_TheShellGoesOn()
    {
        DeskSystem desk = DeskSystem.Start("desk c:\\t\\flood", (@"C:\T\FLOOD.EXE", Flood));
        desk.Key('C', ctrl: true);
        desk.Expect("Ended with code -11");
        desk.Key(DeskSystem.F12);
        desk.Key('C', ctrl: true);                     // with an open menu the keys belong to DESK, which has no use for this one
        Assert.Contains("F12 Menu", desk.Screen);
        desk.Key(DeskSystem.Escape);
        desk.Menu('s');
        desk.Settle();
        desk.AltF(2);
        desk.Type("c:\\bin\\ps\n");
        desk.Expect("DESK");
        string line = desk.Rows.First(r => r.Contains("DESK", StringComparison.Ordinal));
        desk.Type($"kill {line.Trim().Split(' ')[0]}\n");
        desk.AltF(1);
        desk.Shell.Expect(@"C:\>");
        Assert.Equal("alive", desk.Shell.Run("echo alive"));
        desk.Shell.CheckedVolume();
    }
}
