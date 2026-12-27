using TernarySim.SystemImage.Tests.Win;

namespace TernarySim.SystemImage.Tests.Pictures;

/// <summary>The menu "Picture" of Paint: the same functions as in VIEW, on the 432 x 288 pixels of the painting.</summary>
public sealed class PaintPictureTests
{
    private const int Black = -13;

    /// <summary>A painting that is white, with a black block of 90 x 60 in its upper left corner.</summary>
    private static WinSystem Open()
    {
        short[] file = [80, 73, 67, 1, 432, 288, .. Enumerable.Range(0, 144 * 288).Select((int i) => (short)(i % 144 < 30 && i / 144 < 60 ? -13 * 757 : 13 * 757))];
        ShellSystemWith shell = new(file);
        WinSystem win = WinSystem.Start(shell.System, @"win c:\t");
        win.DoubleClick("A.PIC");
        win.Expect("Brush");
        win.Settle(1500);
        return win;
    }

    private sealed class ShellSystemWith(short[] file)
    {
        public Shell.ShellSystem System { get; } = Shell.ShellSystem.Boot(volume => volume.WriteFile(@"C:\T\A.PIC", file));
    }

    private static int Dark(WinSystem win)
    {
        return win.Screen.Picture().Count((sbyte c) => c == Black);
    }

    /// <summary>The upper left corner of a black block of this size on the screen.</summary>
    private static (int X, int Y) Block(WinSystem win, int width, int height)
    {
        sbyte[] picture = win.Screen.Picture();
        int at = Enumerable.Range(0, picture.Length - (height * WinScreen.Width)).First((int i) =>
            Enumerable.Range(0, width).All((int x) => picture[i + x] == Black) && Enumerable.Range(0, height).All((int y) => picture[i + (y * WinScreen.Width)] == Black)
            && Enumerable.Range(0, width).All((int x) => picture[i + x + ((height - 1) * WinScreen.Width)] == Black));
        return (at % WinScreen.Width, at / WinScreen.Width);
    }

    private static void Change(WinSystem win, char letter, int milliseconds = 4000)
    {
        win.Key('P', 'p', alt: true);
        win.Settle(300);
        win.Type(letter.ToString());
        win.Settle(milliseconds);
    }

    [Fact]
    public void Turning_inverting_cutting_and_undo()
    {
        WinSystem win = Open();
        int before = Dark(win);
        Change(win, 'I');
        Assert.InRange(Dark(win) - before, (432 * 288) - (2 * 90 * 60) - 300, (432 * 288) - (2 * 90 * 60) + 300);
        win.Expect("A.PIC (changed)");
        win.Key('Z', '\u001a', ctrl: true);
        win.Settle(2500);
        Assert.InRange(Dark(win) - before, -300, 300);
        Change(win, 'M');                                         // the block is now in the upper right corner
        win.Key('S', '\u0013', ctrl: true);
        win.Gone("(changed)");
        short[] file = win.Shell.CheckedVolume().ReadFile(@"C:\T\A.PIC");
        Assert.Equal((13 * 757, -13 * 757, -13 * 757, 13 * 757), (file[6], file[6 + 143], file[6 + 114], file[6 + 113]));
        Change(win, 'S');
        win.Expect("percent");
        win.Type("50\n");
        win.Settle(4000);
        Assert.InRange(Dark(win) - before, (-90 * 60 * 3 / 4) - 300, (-90 * 60 * 3 / 4) + 300);
        Change(win, 'C');
        win.Expect("Pull a frame");
        win.Type("\n");
        win.Settle(500);
        (int x, int y) = Block(win, 45, 30);
        win.Drag(x + 10, y + 10, x + 30, y + 20);
        win.Settle(4000);
        win.Key('S', '\u0013', ctrl: true);
        win.Gone("(changed)");
        file = win.Shell.CheckedVolume().ReadFile(@"C:\T\A.PIC");
        Assert.All(Enumerable.Range(0, 288 * 144), (int i) => Assert.Equal(i % 144 < 7 && i / 144 < 11 ? -13 * 757 : 13 * 757, file[6 + i]));
    }
}
