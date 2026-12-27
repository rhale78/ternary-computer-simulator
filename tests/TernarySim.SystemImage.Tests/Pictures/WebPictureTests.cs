using TernarySim.SystemImage.Tests.Network;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.SystemImage.Tests.Win;

namespace TernarySim.SystemImage.Tests.Pictures;

/// <summary>Pictures in pages: WEB shows them in their place, BROWSE on the whole screen. Nothing is fetched before the user asks.</summary>
public sealed class WebPictureTests
{
    private const int Red = 5;

    private static Sample Plain(int width, int height, byte red, byte green, byte blue)
    {
        return new Sample(width, height, (int _, int _) => (red, green, blue, 255));
    }

    private static readonly byte[] RedPng = PictureFiles.Png(Plain(60, 28, 255, 0, 0));
    private static readonly byte[] BluePng = PictureFiles.Png(Plain(90, 42, 0, 0, 255));
    private static readonly byte[] GreenGif = PictureFiles.Gif(new Sample(48, 42, (int _, int _) => (30, 0, 0, 255)));      // place 30: green
    private const int Blue = -11;
    private const int Green = -7;

    private static int Count(WinSystem win, int color)
    {
        return win.Screen.Picture().Count((sbyte c) => c == color);
    }

    /// <summary>WEB is built with checks. This way each of its blocks also ends where forbidden memory begins.</summary>
    private static ShellSystem Strict(ShellSystem system)
    {
        system.Run("SET HEAP=STRICT");
        return system;
    }

    private static WinSystem Web(string html, params (string Path, byte[] Bytes)[] pictures)
    {
        WinSystem win = WinSystem.Start(Strict(PictureFiles.Boot(pictures, (@"C:\T\A.HTM", html), (@"C:\T\B.HTM", "<p>the other page"))), @"win c:\t\a.htm");
        win.ExpectCells("the end");
        win.Settle(500);
        return win;
    }

    [Fact]
    public void Escape_ends_a_long_picture()
    {
        Sample noise = new(432, 288, (int x, int y) => ((byte)(x * 7), (byte)(y * 11), (byte)(x * y), 255));
        WinSystem win = Web("<p>the end<p><img src=a.png width=60 height=28>", (@"C:\T\A.PNG", PictureFiles.Png(noise)));
        win.Key('P', '\u0010', ctrl: true);
        win.Settle(1500);
        win.Expect("Reading a picture");
        win.Key(27, '\u001b');
        win.Settle(1000);                  // 2026-12-26: was 700. WEB has index checks now, and unpacking to the next look at Esc takes 0.93 s, not 0.76
        Assert.NotEmpty(win.Screen.Find("Stopped."));
        End(win);
    }

    private static void End(WinSystem win)
    {
        win.Key('X', alt: true);
        win.Settle(1000);
        win.Leave();
    }

    private static void Pictures(WinSystem win)
    {
        win.Key('P', '\u0010', ctrl: true);
        win.Settle(4000);
    }

    [Fact]
    public void A_picture_has_its_place_from_the_start_and_comes_with_a_click()
    {
        WinSystem win = Web("<p>above<p><img src=red.png width=60 height=28 alt=\"a flag\"><p>the end", (@"C:\T\RED.PNG", RedPng));
        win.ExpectCells("a flag");
        int before = Count(win, Red);
        (int X, int Y) end = win.Screen.FindCells("the end")[0];
        (int x, int y) = win.Screen.FindCells("a flag")[0];
        win.Click(x, y);
        win.Settle(3000);
        Assert.Equal(0, before);
        Assert.InRange(Count(win, Red), 1300, (60 * 28) - 172);       // a frame, because it is chosen, and the pointer cover some
        Assert.Empty(win.Screen.FindCells("a flag"));
        Assert.Equal(end, win.Screen.FindCells("the end")[0]);
        win.Key(9, '\t');
        win.Key(8, '\b');
        End(win);
    }

    [Fact]
    public void All_pictures_with_one_key_and_links_stay_links()
    {
        WinSystem win = Web("<p><a href=b.htm><img src=blue.png alt=sea></a><p><img src=\"green.gif\" width=24 height=21><table><tr><td>left<td><img src=red.png height=28><td>right</table>"
            + "<img src=dot.png width=1 height=1 alt=spy><p>the end", (@"C:\T\RED.PNG", RedPng), (@"C:\T\BLUE.PNG", BluePng), (@"C:\T\GREEN.GIF", GreenGif));
        win.ExpectCells("sea");
        Assert.Empty(win.Screen.FindCells("spy"));
        Assert.Equal((0, 0), (Count(win, Red), Count(win, Green)));
        Pictures(win);
        Assert.Equal(90 * 42, Count(win, Blue));
        Assert.Equal(24 * 21, Count(win, Green));
        Assert.Equal(60 * 28, Count(win, Red));
        win.ExpectCells("right");
        sbyte[] picture = win.Screen.Picture();
        int first = Array.IndexOf(picture, (sbyte)Blue, 60 * WinScreen.Width);
        while (picture[first + 40] != Blue || picture[first + (20 * WinScreen.Width)] != Blue)
        {
            first = Array.IndexOf(picture, (sbyte)Blue, first + 1);
        }
        win.Click((first % WinScreen.Width) + 30, (first / WinScreen.Width) + 15);
        win.ExpectCells("the other page");
        win.Key(8, '\b');
        win.ExpectCells("the end");
        win.Settle(2000);
        Assert.InRange(Count(win, Blue), 3100, 3300);        // still there, but it is the chosen one: a frame, and the pointer
    }

    [Fact]
    public void Damaged_pictures_and_strange_sizes_do_no_harm()
    {
        WinSystem win = Web("<p>the end<p><img src=bad.png width=99999999 height=77777777 alt=huge><p><img src=none.png width=-5 height=20% alt=gone><img src=\"\" width=50 height=50><img width=9 height=9>"
            + "<img src=\"data:image/png;base64,AAAA\" width=30 height=30 alt=data>", (@"C:\T\BAD.PNG", RedPng[..45]));
        Pictures(win);
        win.Expect("pictures cannot be shown. A click on one says why.");
        win.ExpectCells("huge");
        win.Key(35, '\0');                 // the end of the page
        win.ExpectCells("[gone]");
        End(win);
    }

    [Fact]
    public void From_one_machine_to_another_only_after_the_key()
    {
        ShellSystem server = PictureFiles.Boot([(@"C:\W\RED.PNG", RedPng), (@"C:\W\GREEN.GIF", GreenGif)],
            (@"C:\W\INDEX.HTM", "<title>Two</title><p><img src=red.png width=60 height=28> <img src=/green.gif><p>the end"));
        NetworkGroup group = new(server, ShellSystem.Boot());
        server.Session.Type("cls\nhttpd c:\\w\n");
        group.Expect(1, "Everybody on the network can read");
        ShellSystem client = group.Stations[1];
        client.Session.Type("win c:\\bin\\web.exe\n");
        WinScreen screen = new(client.Session, LibraryHost.OsFolder);
        void Wait(int slices)
        {
            int left = slices;
            group.RunUntil(() => left-- == 0, 2_000_000_000);
        }
        int Seen(int color) => screen.Picture().Count((sbyte c) => c == color);
        void Until(string text)
        {
            for (int i = 0; i < 200 && (!screen.IsGraphic || screen.FindCells(text).Count == 0); i++)
            {
                Wait(50);
            }
            Assert.NotEmpty(screen.FindCells(text));
        }
        Until("This page is a file of your own computer.");
        client.Session.Press('L', '\u000c', ctrl: true);
        client.Session.Type("10.18.0.1\n");
        Until("the end");
        Wait(200);
        Assert.DoesNotContain("red.png", server.Screen);
        Assert.DoesNotContain("green.gif", server.Screen);
        int red = Seen(Red);
        int green = Seen(Green);
        client.Session.Press('P', '\u0010', ctrl: true);
        group.Expect(1, "/green.gif", 2_000_000_000);
        Wait(1500);
        Assert.Matches(@"10\.18\.0\.2  200  .*/red\.png", server.Screen);
        Assert.Equal((0, 60 * 28), (red, Seen(Red)));
        Assert.Equal((0, 48 * 42), (green, Seen(Green)));
    }

    [Fact]
    public void At_once_is_a_setting_that_stays()
    {
        WinSystem win = Web("<p><img src=red.png alt=flag><p>the end", (@"C:\T\RED.PNG", RedPng));
        int before = Count(win, Red);
        win.Key('V', 'v', alt: true);
        win.Settle(300);
        win.Type("o");
        win.Settle(4000);
        win.Expect("Pictures of the same server come with the page now.");
        Assert.Equal((0, 60 * 28), (before, Count(win, Red)));
        Assert.Contains("PICTURES=1", win.Shell.CheckedVolume().ReadText(@"C:\BIN\WEB.INI"));
        End(win);
        WinSystem again = WinSystem.Start(win.Shell, @"win c:\t\a.htm");
        again.ExpectCells("the end");
        again.Settle(4000);
        Assert.Equal(60 * 28, Count(again, Red));
    }

    [Fact]
    public void Browse_shows_a_picture_on_the_whole_screen()
    {
        ShellSystem system = PictureFiles.Boot([(@"C:\T\RED.PNG", RedPng)], (@"C:\T\A.HTM", "<p><img src=red.png alt=\"a flag\"> and <a href=b.htm><img src=x.png alt=linked></a><p>the end"));
        system.Session.Type("browse c:\\t\\a.htm\n");
        system.Expect("[a flag] and [linked]");
        system.Session.Press(9, '\t');
        system.Session.Press(13, '\r');
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode == 1, 400_000_000), system.Screen);
        system.Session.RunFor(5_000_000);
        Assert.Equal(9477 - 351 - 13, system.Session.Computer.Memory.ReadTryte(1_594_323 + system.Session.Computer.Video.Start + (81 * 243) + 121));
        system.Session.Type(" ");
        system.Expect("[a flag] and [linked]");
        Assert.Equal(0, system.Session.Computer.Video.Mode);
    }
}
