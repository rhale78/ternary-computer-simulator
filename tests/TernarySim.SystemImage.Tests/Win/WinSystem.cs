using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Win;

/// <summary>The complete system with WIN on the screen, and the keys and the mouse of its user.</summary>
internal sealed class WinSystem
{
    public const int F1 = 96;
    public const int Tab = 9;
    public const int Enter = 13;
    public const int Escape = 27;

    private WinSystem(ShellSystem shell)
    {
        Shell = shell;
        Screen = new WinScreen(shell.Session, LibraryHost.OsFolder);
    }

    public ShellSystem Shell { get; }

    public HeadlessSession Session => Shell.Session;

    public WinScreen Screen { get; }

    public static WinSystem Start(string command = "win", params (string Path, string Text)[] files)
    {
        return Start(ShellSystem.Boot(files), command);
    }

    public static WinSystem Start(ShellSystem shell, string command = "win")
    {
        WinSystem win = new(shell);
        win.Session.Type(command + "\n");
        Assert.True(win.Session.RunUntil(_ => win.Screen.IsGraphic, 100_000_000), "WIN does not start:\n" + win.Session.Screen);
        win.Expect("Programs");
        win.Settle(400);
        return win;
    }

    /// <summary>Lets the machine take all keys and then work for a while.</summary>
    public void Settle(int milliseconds = 200)
    {
        Assert.True(Session.RunUntil(s => s.KeysWaiting == 0, 100_000_000), "Nobody takes the keys:\n" + Session.Screen);
        Session.RunFor(milliseconds * 5_000L);
    }

    public bool Sees(string text)
    {
        return Screen.Find(text).Count > 0;
    }

    public void Expect(string text)
    {
        Until(() => Sees(text), $"No '{text}' in the picture.");
    }

    public void Gone(string text)
    {
        Until(() => !Sees(text), $"'{text}' stays in the picture.");
    }

    /// <summary>In a terminal or in notes.</summary>
    public void ExpectCells(string text)
    {
        Until(() => Screen.FindCells(text).Count > 0, $"No '{text}' in the letters of terminals.");
    }

    private void Until(Func<bool> condition, string message)
    {
        for (int i = 0; i < 100; i++)
        {
            if (condition())
            {
                return;
            }
            Session.RunFor(500_000);
        }
        Assert.Fail($"{message} Mode {Session.Computer.Video.Mode}. Log: {Session.Log}\n{Session.Screen}");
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

    public void AltF(int number)
    {
        Key(F1 + number - 1, alt: true);
    }

    public void Mouse(int x, int y, int buttons = 0, int wheel = 0)
    {
        Session.Computer.Mouse.Update(x / 8, y * 25 / WinScreen.Height, x, y, buttons, wheel);
        Session.RunFor(150_000);
    }

    public void Click(int x, int y, int button = 1)
    {
        Mouse(x, y);
        Mouse(x, y, button);
        Mouse(x, y);
        Settle();
    }

    public void DoubleClick(int x, int y)
    {
        Mouse(x, y);
        Mouse(x, y, 1);
        Mouse(x, y);
        Mouse(x, y, 1);
        Mouse(x, y);
        Settle();
    }

    public void Click(string text)
    {
        (int x, int y) = Place(text);
        Click(x, y);
        Mouse(645, 480);
    }

    public void DoubleClick(string text)
    {
        (int x, int y) = Place(text);
        DoubleClick(x, y);
        Mouse(645, 480);
    }

    public void Drag(int x, int y, int toX, int toY)
    {
        Mouse(x, y);
        Mouse(x, y, 1);
        Mouse((x + toX) / 2, (y + toY) / 2, 1);
        Mouse(toX, toY, 1);
        Mouse(toX, toY);
        Settle();
    }

    /// <summary>Where a text stands: the lowest place when there are several.</summary>
    public (int X, int Y) Place(string text)
    {
        Mouse(645, 480);               // the pointer must not lie on it
        Expect(text);
        return Screen.Find(text).MaxBy(p => p.Y);
    }

    /// <summary>Leaves WIN with the menu of the program manager; nothing may be unsaved.</summary>
    public void Leave()
    {
        Key(F1 + 11);
        AltF(12);
        Shell.Expect(@"C:\>");
        Assert.False(Screen.IsGraphic, "The picture is still graphic.");
    }
}
