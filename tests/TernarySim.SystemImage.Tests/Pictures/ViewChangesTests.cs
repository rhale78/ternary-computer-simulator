using TernarySim.SystemImage.Tests.Win;

namespace TernarySim.SystemImage.Tests.Pictures;

/// <summary>VIEW with pictures from other computers, and what its menu "Change" does with them.</summary>
public sealed class ViewChangesTests
{
    /// <summary>Red on the left, blue on the right.</summary>
    private static readonly Sample Flag = new(60, 30, (int x, int _) => x < 30 ? (255, 0, 0, 255) : (0, 0, 255, 255));

    private const int Red = 5;
    private const int Blue = -11;
    private const int Cyan = -5;

    private static WinSystem Open(Sample sample, string name = "F.PNG", byte[]? bytes = null)
    {
        WinSystem win = WinSystem.Start(PictureFiles.Boot([(@"C:\T\" + name, bytes ?? PictureFiles.Png(sample))]), @"win c:\t");
        win.DoubleClick(name);
        win.Expect("View - " + name);
        return win;
    }

    private static int Count(WinSystem win, int color)
    {
        return win.Screen.Picture().Count((sbyte c) => c == color);
    }

    private static void Change(WinSystem win, char letter)
    {
        win.Key('C', 'c', alt: true);
        win.Settle(200);
        win.Type(letter.ToString());
        win.Settle(2500);
    }

    [Fact]
    public void Png_and_gif_open_with_a_double_click_and_can_be_changed()
    {
        WinSystem win = Open(Flag);
        win.Expect("60 x 30 pixels");
        win.Settle(1500);
        int red = Count(win, Red);
        Assert.InRange(red, 900, 1100);
        Change(win, 'I');
        Assert.InRange(Count(win, Cyan), 900, 1100);
        Assert.InRange(Count(win, Red), 0, red - 900);
        Change(win, 'R');                                         // a quarter turn: red, now cyan, is on top
        win.Expect("30 x 60 pixels");
        win.Key('Z', '\u001a', ctrl: true);
        win.Expect("60 x 30 pixels");
        win.Key('Z', '\u001a', ctrl: true);
        win.Settle(2500);
        Assert.Equal(red, Count(win, Red));
        Change(win, 'Z');
        win.Expect("Width and height");
        win.Type("20 x 10\n");
        win.Expect("20 x 10 pixels");
        win.Key('F', 'f', alt: true);
        win.Settle(200);
        win.Type("b");
        win.Expect("Save the picture");
        win.Type("C:\\T\\OUT.BMP\n");
        win.Expect("View - OUT.BMP");
        Assert.Equal(54 + (4 * 2) + (20 * 10), win.Shell.CheckedVolume().ReadFile(@"C:\T\OUT.BMP").Length);
    }

    [Fact]
    public void A_large_gif_is_made_to_fit_and_a_damaged_one_is_refused()
    {
        Sample numbers = new(600, 300, (int x, int _) => x < 300 ? (5, 0, 0, 255) : (180, 0, 0, 255));      // places in the table: red and blue
        WinSystem win = Open(numbers, "G.GIF", PictureFiles.Gif(numbers));
        win.Expect("432 x 216 pixels, made of 600 x 300");
        win.Settle(2000);
        Assert.InRange(Count(win, Red), 216 * 216, (216 * 216) + 100);
        win.Type("+");
        win.Expect("2 times as large");
        Change(win, 'C');
        win.Expect("216 x 147 pixels");
        win.AltF(12);
        win.Gone("View - ");
        win = WinSystem.Start(PictureFiles.Boot([(@"C:\T\BAD.PNG", PictureFiles.Png(Flag)[..50])]), @"win c:\bin\view.exe c:\t\bad.png");
        win.Expect("The picture is damaged.");
        win.Type("\n");
        win.Expect("File, Open shows a picture.");
    }
}
