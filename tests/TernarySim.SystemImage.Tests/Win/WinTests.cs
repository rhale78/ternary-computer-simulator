using TernarySim.Machine;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Win;

/// <summary>The basics of WIN: windows, menus, the pointer, terminals, and leaving.</summary>
public sealed class WinTests
{
    [Fact]
    public void It_opens_with_the_program_manager_and_gives_the_text_screen_back()
    {
        ShellSystem shell = ShellSystem.Boot();
        string before = InUse(shell);
        WinSystem win = WinSystem.Start(shell);
        Assert.True(win.Sees("Terminal"));
        Assert.True(win.Sees("Samples"));
        win.Leave();
        Assert.Equal(before, InUse(shell));
    }

    private static string InUse(ShellSystem shell)
    {
        return shell.Run("mem").Split('\n').First(line => line.Contains("in use", StringComparison.Ordinal));
    }

    [Fact]
    public void A_terminal_runs_the_shell_and_text_programs()
    {
        WinSystem win = WinSystem.Start();
        win.DoubleClick("Terminal");
        win.ExpectCells(@"C:\>");
        win.Type("echo hello from here\n");
        win.ExpectCells("hello from here");
        win.Type("exit\n");
        win.Gone("Copy all text");
        Assert.Empty(win.Screen.FindCells(@"C:\>"));
        win.Leave();
    }

    [Fact]
    public void Windows_move_with_the_mouse_and_leave_no_traces()
    {
        WinSystem win = WinSystem.Start();
        win.Mouse(600, 400);
        win.Settle();
        sbyte[] before = win.Screen.Picture();
        (int x, int y) = win.Screen.Find("Programs")[0];
        win.Drag(x + 100, y, x + 250, y + 160);
        (int movedX, int movedY) = win.Screen.Find("Programs")[0];
        Assert.InRange(movedX - x, 147, 153);
        Assert.InRange(movedY - y, 158, 162);
        win.Drag(movedX + 100, movedY, x + 100, y);
        win.Mouse(600, 400);
        win.Settle();
        Assert.Equal((x, y), win.Screen.Find("Programs")[0]);
        Assert.Equal(before, win.Screen.Picture());
    }

    [Fact]
    public void A_window_becomes_an_icon_and_comes_back()
    {
        WinSystem win = WinSystem.Start();
        win.AltF(9);
        win.Gone("Samples");
        (int x, int y) = win.Place("Programs");
        Assert.True(y > 430, $"The icon is at {x}, {y}.");
        win.DoubleClick(x, y - 20);
        win.Expect("Samples");
        win.AltF(10);
        Assert.InRange(win.Screen.Find("Programs")[0].Y, 5, 20);
        win.AltF(10);
        Assert.InRange(win.Screen.Find("Programs")[0].Y, 30, 50);
    }

    [Fact]
    public void Menus_open_with_alt_and_with_the_mouse()
    {
        WinSystem win = WinSystem.Start();
        win.Key('H', 'h', alt: true);
        win.Expect("About WIN");
        win.Type("a");
        win.Expect("A graphical desktop for TernDOS on the TERN-1.");
        win.Key(WinSystem.Enter, '\r');
        win.Gone("A graphical desktop for TernDOS on the TERN-1.");
        win.Click("Windows");
        win.Expect("One behind the other");
        win.Key(WinSystem.Escape, '\u001b');
        win.Gone("One behind the other");
    }

    [Fact]
    public void A_dialog_holds_back_the_windows_below_and_cancel_changes_nothing()
    {
        WinSystem win = WinSystem.Start();
        int desk = win.Session.Computer.Video.Palette[13 + 2];
        win.DoubleClick("Colours");
        win.Expect("Carpet");
        win.Click("Night");
        Assert.NotEqual(desk, win.Session.Computer.Video.Palette[13 + 2]);
        win.Key(WinSystem.Escape, '\u001b');
        win.Gone("Carpet");
        Assert.Equal(desk, win.Session.Computer.Video.Palette[13 + 2]);
    }

    [Fact]
    public void Colours_are_kept_in_a_file()
    {
        WinSystem win = WinSystem.Start();
        win.DoubleClick("Colours");
        win.Click("Night");
        win.Click("OK");
        win.Gone("Carpet");
        int night = win.Session.Computer.Video.Palette[13 + 2];
        win.Leave();
        Assert.Contains("DESKTOP=3", win.Shell.CheckedVolume().ReadText(@"C:\WIN.INI"), StringComparison.Ordinal);
        WinSystem again = WinSystem.Start(win.Shell);
        Assert.Equal(night, again.Session.Computer.Video.Palette[13 + 2]);
    }

    [Fact]
    public void Killed_from_another_screen_it_leaves_a_working_text_screen()
    {
        WinSystem win = WinSystem.Start();
        win.DoubleClick("Terminal");
        win.ExpectCells(@"C:\>");
        win.Key(WinSystem.F1 + 1, alt: true);
        win.Shell.Expect(@"C:\>");
        Assert.False(win.Screen.IsGraphic);
        string line = win.Shell.Run("ps").Split('\n').First(l => l.TrimEnd().EndsWith("WIN", StringComparison.Ordinal));
        win.Shell.Run("kill " + line.Trim().Split(' ')[0]);
        Assert.DoesNotContain("WIN", win.Shell.Run("ps"), StringComparison.Ordinal);
        win.Session.Press(WinSystem.F1, '\0', false, false, true);
        win.Session.RunFor(5_000_000);
        Assert.False(win.Screen.IsGraphic);
        Assert.Contains("still here", win.Shell.Run("echo still here"), StringComparison.Ordinal);
    }

    [Fact]
    public void Another_screen_with_graphics_does_not_spoil_the_picture()
    {
        WinSystem win = WinSystem.Start();
        win.Session.RunFor(2_000_000);
        sbyte[] before = win.Screen.Picture();
        win.Key(WinSystem.F1 + 1, alt: true);
        win.Shell.Run("dir c:\\bin");
        win.Key(WinSystem.F1, alt: true);
        win.Expect("Samples");
        win.Settle(500);
        Assert.Equal(before, win.Screen.Picture());
    }

    /// <summary>WIN must not draw a single point into the picture of a program that it has just started.</summary>
    [Fact]
    public void A_program_that_draws_graphics_has_the_screen_for_itself()
    {
        const string Source = """
            #include <dos.h>
            #include <graph.h>
            int main(void)
            {
                gr_openfine();
                gr_fill(0, 0, GR_FINE_WIDTH, GR_FINE_HEIGHT, 5);
                dos_readkey(KEY_WAIT);
                gr_close();
                return 0;
            }
            """;
        WinSystem win = WinSystem.Start("win", (@"C:\T\RED.EXE", Source));
        sbyte[] before = win.Screen.Picture();
        win.Key('R', '\u0012', ctrl: true);
        win.Type("c:\\t\\red\n");
        win.Session.RunFor(5_000_000);
        Assert.All(win.Screen.Picture(), point => Assert.Equal(5, point));
        win.Type(" ");
        win.Expect("Samples");
        win.Settle(500);
        Assert.Equal(before, win.Screen.Picture());
        win.Leave();
    }

    /// <summary>The second picture lies where that of WIN is. WIN leaves it alone and paints its own again afterwards, even when the program is
    /// killed, or when it asked while another screen was on show. On that other screen nobody gets a second one.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_program_with_two_pictures_has_the_screen_for_itself(bool isUnseen)
    {
        const string Source = """
            #include <dos.h>
            #include <graph.h>
            #include <stdio.h>
            int main(int argc, char **argv)
            {
                dos_sleep(argc > 1 ? 1000 : 0);
                gr_open();
                printf("two %d\n", gr_double(1));
                for (int n = 1; argc > 1; n++) {
                    for (int y = 0; y < 162; y += 9) gr_fill(0, y, 243, 9, n);
                    gr_show();
                }
                gr_close();
                return 0;
            }
            """;
        WinSystem win = WinSystem.Start("win", (@"C:\T\TWO.EXE", Source));
        VideoDevice video = win.Session.Computer.Video;
        sbyte[] before = win.Screen.Picture();
        win.Key(WinSystem.F1 + 1, alt: true);
        Assert.Contains("two 0", win.Shell.Run("\\t\\two"), StringComparison.Ordinal);
        win.Key(WinSystem.F1, alt: true);
        win.Settle(500);
        Assert.Equal(before, win.Screen.Picture());

        win.Key('R', '\u0012', ctrl: true);
        win.Type("c:\\t\\two x\n");
        if (isUnseen)
        {
            win.Key(WinSystem.F1 + 1, alt: true);
            win.Session.RunFor(20_000_000);
            Assert.Equal(0, video.Mode);
            win.Key(WinSystem.F1, alt: true);
        }
        Assert.True(win.Session.RunUntil(_ => video.Mode == 1 && video.Start < 0, 40_000_000));
        HashSet<int> seen = [];
        for (int i = 0; i < 300; i++)
        {
            win.Session.RunFor(33_333);
            short[] picture = new short[243 * 162];
            win.Session.Computer.Memory.ReadBlock(MemorySystem.VramCentre + video.Start, picture);
            Assert.All(picture, pixel => Assert.Equal(picture[0], pixel));
            seen.Add(picture[0]);
        }
        Assert.True(seen.Count > 20, $"only {seen.Count} pictures");
        win.Key('C', '\u0003', ctrl: true);
        win.Expect("ended, Enter closes");
        win.Key(WinSystem.Enter, '\r');
        win.Expect("Samples");
        win.Settle(500);
        Assert.Equal(before, win.Screen.Picture());
        win.Leave();
    }

    [Fact]
    public void Without_memory_windows_do_not_open_and_nothing_breaks()
    {
        WinSystem win = WinSystem.Start(ShellSystem.BootSmall());
        for (int i = 0; i < 9 && !win.Sees("There is not enough memory."); i++)
        {
            win.Key(WinSystem.F1 + 11);
            win.Type("p\n");
        }
        win.Expect("There is not enough memory.");
        win.Key(WinSystem.Enter, '\r');
        win.Gone("There is not enough memory.");
        win.Leave();
    }

    [Fact]
    public void Keys_pass_over_menu_entries_that_are_not_possible()
    {
        WinSystem win = WinSystem.Start();
        win.AltF(5);                   // "Normal size" is not possible now, so "Move" is chosen first, then "Size", then "Icon"
        win.Expect("Normal size");
        win.Key(40);
        win.Key(40);
        win.Key(WinSystem.Enter, '\r');
        win.Gone("Samples");
        win.Expect("Programs");
    }

    /// <summary>As at the prompt, the name of a program is enough, and what follows is for the program.</summary>
    [Theory]
    [InlineData(@"win chart c:\samples\planets.csv", "Chart - planets.csv")]
    [InlineData("win logic", "Examples")]
    public void The_name_of_a_program_is_enough_to_start_it(string command, string shows)
    {
        WinSystem win = WinSystem.Start(command);
        win.Expect(shows);
        Assert.False(win.Sees("That did not work"));
    }

    [Fact]
    public void A_text_program_started_by_its_name_gets_a_terminal_and_its_arguments()
    {
        WinSystem win = WinSystem.Start(@"win edit c:\samples\planets.csv");
        win.ExpectCells("Jupiter,142984");
    }
}
