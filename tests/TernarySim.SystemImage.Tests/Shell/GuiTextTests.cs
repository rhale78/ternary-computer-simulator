using TernarySim.SystemImage.Tests.Desk;
using TernarySim.SystemImage.Tests.Win;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>Programs with windows on a text screen, where the library draws them itself.</summary>
public sealed class GuiTextTests
{
    private const int Enter = 13;
    private const int Escape = 27;
    private const int Tab = 9;
    private const int F1 = 96;

    private readonly ShellSystem _shell = ShellSystem.Boot((@"C:\DEMO.EXE", GuestPrograms.Demo));

    private void Start()
    {
        _shell.Session.Type("demo\n");
        _shell.Expect("nothing yet");
        _shell.Session.RunFor(1_500_000);
    }

    private void Key(int code, char character = '\0', bool ctrl = false, bool alt = false)
    {
        _shell.Session.Press(code, character, false, ctrl, alt);
        _shell.Session.RunFor(1_000_000);          // Ctrl+C throws away what is still in the queue of the kernel
    }

    private (int Col, int Row) Place(string text)
    {
        string[] rows = _shell.Screen.Split('\n');
        int row = Array.FindIndex(rows, r => r.Contains(text, StringComparison.Ordinal));
        Assert.True(row >= 0, $"No '{text}':\n{_shell.Screen}");
        return (rows[row].IndexOf(text, StringComparison.Ordinal), row);
    }

    private void Mouse(int col, int row, int buttons = 0, int wheel = 0)
    {
        _shell.Session.Computer.Mouse.Update(col, row, col * 3, row * 6, buttons, wheel);
        _shell.Session.RunFor(400_000);
    }

    private void Click(string text, int times = 1)
    {
        (int col, int row) = Place(text);
        Mouse(col, row);
        for (int i = 0; i < times; i++)
        {
            Mouse(col, row, 1);
            Mouse(col, row);
        }
    }

    /// <summary>Every key draws the whole picture anew. In VIEW that took 396,000 cycles until 2027-01-01, now 253,000.</summary>
    [Fact]
    public void AKeyIsAnsweredSoon()
    {
        _shell.Session.Type("view\n");
        _shell.Expect("File, Open shows a picture");
        _shell.Session.RunFor(3_000_000);
        long busy = 0;
        for (int i = 0; i < 10; i++)
        {
            _shell.Session.Press(40);
            for (long slept = 0; slept < 60_000;)
            {
                long before = _shell.Session.Computer.Cpu.Cycles;
                _shell.Session.RunFor(100);
                long passed = _shell.Session.Computer.Cpu.Cycles - before;
                slept += _shell.Session.Computer.Cpu.Halted ? passed : 0;
                busy += _shell.Session.Computer.Cpu.Halted ? 0 : passed;
            }
        }
        Assert.InRange(busy / 10, 10_000, 300_000);
    }

    [Fact]
    public void All_controls_work_with_the_mouse()
    {
        Start();
        Click("Press me");
        _shell.Expect("click 2");
        Click("Loud");
        _shell.Expect("change 3 1");
        _shell.Expect("[x] Loud");
        Click("Blue");
        _shell.Expect("change 5 1");
        Click("two");
        _shell.Expect("change 7 1");
        Click("three", 2);
        _shell.Expect("taken 7 2");
        (int col, int row) = Place("drawn");
        Mouse(col, row);
        _shell.Expect("mouse 0 at 14 6");
        Mouse(col, row, 1);
        _shell.Expect("mouse 1 at 14 6");
        Mouse(col + 2, row, 1);
        _shell.Expect("mouse 1 at 16 6");
        Mouse(col + 2, row);
        _shell.Expect("mouse 0 at 16 6");
        Click("File");
        _shell.Expect("Count");
        Click("Count");
        _shell.Expect("menu 1");
        Click("File");
        _shell.Expect("Leave");
        Click("Leave");
        _shell.Expect(@"C:\>");
        Assert.Equal("fine", _shell.Run("echo fine"));
    }

    [Fact]
    public void All_controls_work_with_keys()
    {
        Start();
        Key(Enter, '\r');
        _shell.Expect("click 2");
        Key('L', 'l', alt: true);
        _shell.Expect("change 3 1");
        Key('B', 'b');
        _shell.Expect("change 5 1");
        Key(Tab, '\t');
        _shell.Session.Type("xy");
        _shell.Expect("change 6 0 xy");
        Key('A', '\u0001', ctrl: true);
        Key('C', '\u0003', ctrl: true);
        Key(35);
        Key('V', '\u0016', ctrl: true);
        _shell.Expect("change 6 0 xyxy");
        Key(Enter, '\r');
        _shell.Expect("key 13");
        Key(Tab, '\t');
        Key(40);
        Key(40);
        _shell.Expect("change 7 1");
        Key(35);
        _shell.Expect("change 7 4");
        _shell.Expect("five");
        Key(Enter, '\r');
        _shell.Expect("taken 7 4");
        Key('T', '\u0014', ctrl: true);
        _shell.Expect("menu 1");
        Key(F1 + 9);
        _shell.Expect("Leave");
        _shell.Session.Type("l");
        _shell.Expect(@"C:\>");
    }

    [Fact]
    public void A_question_waits_for_its_answer()
    {
        Start();
        Key(F1 + 3, alt: true);
        _shell.Expect("Really stop?");
        Click("Loud");                 // the window below has to wait
        Click("No");
        _shell.Expect("it stays");
        Assert.Contains("[ ] Loud", _shell.Screen, StringComparison.Ordinal);
        Click("[x] ┐");
        _shell.Expect("Really stop?");
        _shell.Session.Type("y");
        _shell.Expect(@"C:\>");
    }

    /// <summary>The same windows also in a window of DESK, which knows nothing about them.</summary>
    [Fact]
    public void In_desk_it_is_a_program_with_a_screen_of_its_own()
    {
        DeskSystem desk = DeskSystem.Start(_shell, @"desk c:\demo.exe");
        desk.Expect("nothing yet");
        (int col, int row) = desk.Find("Press me");
        desk.Click(col, row);
        desk.Expect("click 2");
        desk.Key(DeskSystem.F1 + 9);
        desk.Type("l");
        desk.Gone("Press me");
    }

    /// <summary>A click may be over before the program looks: the kernel keeps it.</summary>
    [Theory]
    [InlineData(true, 20_000)]
    [InlineData(true, 250_000)]
    [InlineData(false, 20_000)]
    [InlineData(false, 250_000)]
    public void A_quick_click_is_never_lost(bool inDesk, int cycles)
    {
        if (inDesk)
        {
            DeskSystem.Start(_shell, @"desk c:\demo.exe");
        }
        else
        {
            _shell.Session.Type("demo\n");
        }
        _shell.Expect("nothing yet");
        _shell.Session.RunFor(3_000_000);
        (int col, int row) = Place("Press me");
        foreach (int buttons in (int[])[0, 1, 0, 1, 0])
        {
            _shell.Session.Computer.Mouse.Update(col, row, col * 3, row * 6, buttons, 0);
            _shell.Session.RunFor(cycles);
        }
        _shell.Expect("click 2");
        (col, row) = Place("Loud");
        foreach (int buttons in (int[])[0, 1, 0, 1, 0, 1, 0])
        {
            _shell.Session.Computer.Mouse.Update(col, row, col * 3, row * 6, buttons, 0);
            _shell.Session.RunFor(cycles);
        }
        _shell.Expect("[x] Loud");         // on, off, on
        _shell.Session.RunFor(3_000_000);
        Assert.Contains("[x] Loud", _shell.Screen);
    }

    /// <summary>Drawing costs nothing while nothing happens.</summary>
    [Fact]
    public void It_sleeps_while_it_waits()
    {
        Start();
        _shell.Session.RunFor(5_000_000);
        int busy = 0;
        for (int i = 0; i < 20_000; i++)
        {
            _shell.Session.Engine.Run(50);
            busy += _shell.Session.Computer.Cpu.Halted ? 0 : 1;
        }
        Assert.True(busy < 1000, $"It works {busy / 200}% of the time.");
    }
}
