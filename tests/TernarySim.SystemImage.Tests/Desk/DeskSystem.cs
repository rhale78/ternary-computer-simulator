using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Desk;

/// <summary>The complete system with DESK on the screen, and the keys and the mouse of its user.</summary>
internal sealed class DeskSystem
{
    public const int F1 = 96;
    public const int F12 = F1 + 11;
    public const int Enter = 13;
    public const int Escape = 27;
    public const int End = 35;
    public const int Left = 37;
    public const int Up = 38;
    public const int Right = 39;
    public const int Down = 40;

    private DeskSystem(ShellSystem shell)
    {
        Shell = shell;
    }

    public ShellSystem Shell { get; }

    public HeadlessSession Session => Shell.Session;

    public string Screen => Session.Screen;

    public string[] Rows => Session.Screen.Split('\n');

    /// <summary>Starts DESK, which opens with one terminal, or with a command.</summary>
    public static DeskSystem Start(string command = "desk", params (string Path, string Text)[] files)
    {
        return Start(ShellSystem.Boot(files), command);
    }

    public static DeskSystem Start(ShellSystem shell, string command)
    {
        DeskSystem desk = new(shell);
        desk.Session.Type(command + "\n");
        desk.Shell.Expect("F12 Menu");
        desk.Settle();
        return desk;
    }

    /// <summary>Lets the machine take all keys and then work for a while.</summary>
    public void Settle(int milliseconds = 300)
    {
        Assert.True(Session.RunUntil(s => s.KeysWaiting == 0, 100_000_000), "Nobody takes the keys:\n" + Screen);
        Session.RunFor(milliseconds * 5_000L);
    }

    public void Expect(string text)
    {
        Shell.Expect(text, 200_000_000);
    }

    public void Gone(string text)
    {
        Assert.True(Session.RunUntil(s => !s.Screen.Contains(text, StringComparison.Ordinal), 200_000_000), $"'{text}' stays:\n{Screen}");
    }

    public void Type(string text)
    {
        Session.Type(text);
        Settle();
    }

    public void Key(int code, char character = '\0', bool shift = false, bool ctrl = false, bool alt = false)
    {
        Session.Press(code, character, shift, ctrl, alt);
        Settle();
    }

    /// <summary>Alt with a function key.</summary>
    public void AltF(int number)
    {
        Key(F1 + number - 1, alt: true);
    }

    /// <summary>Opens the menu and chooses with one letter.</summary>
    public void Menu(char letter)
    {
        Key(F12);
        Type(letter.ToString());
    }

    public void Mouse(int col, int row, int buttons = 0, int wheel = 0)
    {
        Session.Computer.Mouse.Update(col, row, col * 3, row * 6, buttons, wheel);
        Session.RunFor(250_000);
    }

    public void Click(int col, int row)
    {
        Mouse(col, row);
        Mouse(col, row, 1);
        Mouse(col, row);
        Settle();
    }

    public void Drag(int col, int row, int toCol, int toRow)
    {
        Mouse(col, row);
        Mouse(col, row, 1);
        Mouse((col + toCol) / 2, (row + toRow) / 2, 1);
        Mouse(toCol, toRow, 1);
        Mouse(toCol, toRow);
        Settle();
    }

    /// <summary>Where a text stands on the screen.</summary>
    public (int Col, int Row) Find(string text)
    {
        string[] rows = Rows;
        for (int row = 0; row < rows.Length; row++)
        {
            int col = rows[row].IndexOf(text, StringComparison.Ordinal);
            if (col >= 0)
            {
                return (col, row);
            }
        }
        Assert.Fail($"No '{text}' on the screen:\n{Screen}");
        return default;
    }

    /// <summary>Leaves DESK through its menu; no program may be busy.</summary>
    public void Leave()
    {
        Menu('l');
        Shell.Expect(@"C:\>");
        Gone("F12 Menu");
    }

    /// <summary>How much of the time the processor works, in percent.</summary>
    public double Load(int milliseconds)
    {
        long busy = 0;
        long total = 0;
        long end = Session.Computer.Cpu.Cycles + milliseconds * 5_000L;
        while (Session.Computer.Cpu.Cycles < end)
        {
            long before = Session.Computer.Cpu.Cycles;
            bool asleep = Session.Computer.Cpu.Halted;
            Session.Engine.Run(50);
            long spent = Session.Computer.Cpu.Cycles - before;
            total += spent;
            busy += asleep && Session.Computer.Cpu.Halted ? 0 : spent;
        }
        return 100.0 * busy / total;
    }
}
