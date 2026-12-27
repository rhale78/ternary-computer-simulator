using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Win;

/// <summary>What must hold whatever happens: no file is lost, and the text screen comes back.</summary>
public sealed class WinSafetyTests
{
    [Fact]
    public void Ctrl_c_copies_and_does_not_end_win()
    {
        WinSystem win = WinSystem.Start();
        win.Key('C', '\u0003', ctrl: true);
        win.DoubleClick("Terminal");
        win.ExpectCells(@"C:\>");
        win.Key('C', '\u0003', ctrl: true);
        win.Settle(500);
        Assert.True(win.Screen.IsGraphic);
        win.Leave();
        Assert.Contains("still here", win.Shell.Run("echo still here"), StringComparison.Ordinal);
    }

    [Fact]
    public void Killed_while_a_dialog_is_open_it_leaves_a_working_text_screen()
    {
        WinSystem win = WinSystem.Start("win c:\\t\\a.txt", (@"C:\T\A.TXT", "first\n"));
        win.Type("x");
        win.AltF(12);
        win.Expect("a.txt was changed. Save it?");
        win.Key(WinSystem.F1 + 1, alt: true);
        win.Shell.Expect(@"C:\>");
        string line = win.Shell.Run("ps").Split('\n').First(l => l.TrimEnd().EndsWith("WIN", StringComparison.Ordinal));
        win.Shell.Run("kill " + line.Trim().Split(' ')[0]);
        win.Session.Press(WinSystem.F1, '\0', false, false, true);
        win.Session.RunFor(5_000_000);
        Assert.False(win.Screen.IsGraphic);
        Assert.Contains("first", win.Shell.Run("type c:\\t\\a.txt"), StringComparison.Ordinal);
        WinSystem.Start(win.Shell).Leave();
    }

    [Fact]
    public void All_memory_comes_back_after_leaving()
    {
        WinSystem win = WinSystem.Start();
        List<string> memory = [];
        for (int i = 0; i < 3; i++)
        {
            win.DoubleClick("Terminal");
            win.ExpectCells(@"C:\>");
            win.Key(WinSystem.F1 + 11);
            win.DoubleClick("Paint");
            win.Leave();
            memory.Add(win.Shell.Run("mem").Split("Pid")[0]);
            win = WinSystem.Start(win.Shell);
        }
        // What the kernel keeps for a window the first time is used again.
        Assert.Equal(memory[0], memory[1]);
        Assert.Equal(memory[1], memory[2]);
    }

    [Fact]
    public void Leaving_asks_while_a_program_runs_in_a_terminal()
    {
        WinSystem win = WinSystem.Start("win", (@"C:\T\LONG.EXE", "#include <dos.h>\nint main(void) { for (;;) { dos_sleep(100); } }"));
        win.DoubleClick("Terminal");
        win.ExpectCells(@"C:\>");
        win.Type("c:\\t\\long\n");
        win.Settle(500);
        win.Key(WinSystem.F1 + 11);
        win.AltF(12);
        win.Expect("Leave WIN");
        win.Key(WinSystem.Escape, '\u001b');
        win.Gone("Leave WIN");
        Assert.True(win.Screen.IsGraphic);
        win.Key(WinSystem.F1 + 11);
        win.AltF(12);
        win.Expect("Leave WIN");
        win.Key(WinSystem.Enter, '\r');
        win.Shell.Expect(@"C:\>");
        Assert.DoesNotContain("LONG", win.Shell.Run("ps"), StringComparison.Ordinal);
    }

    /// <summary>While the question is open, other programs may come and go, and the list moves.</summary>
    [Fact]
    public void End_program_ends_the_one_that_it_asked_about()
    {
        const string Loop = "#include <dos.h>\nint main(void) { for (;;) { dos_sleep(100); } }";
        WinSystem win = WinSystem.Start(
            @"win c:\t\first.exe c:\t\second.exe c:\t\third.exe",
            (@"C:\T\FIRST.EXE", Loop),
            (@"C:\T\SECOND.EXE", Loop),
            (@"C:\T\THIRD.EXE", Loop));
        win.Settle(1000);
        win.Key(WinSystem.F1 + 11);
        win.DoubleClick("System");
        win.Click("SECOND");
        win.Click("End program");
        win.Expect("End SECOND?");
        win.Key(WinSystem.F1 + 1, alt: true);
        win.Shell.Expect(@"C:\>");
        string line = win.Shell.Run("ps").Split('\n').First(l => l.TrimEnd().EndsWith("FIRST", StringComparison.Ordinal));
        win.Shell.Run("kill " + line.Trim().Split(' ')[0]);
        win.Key(WinSystem.F1, alt: true);
        win.Settle(2500);
        win.Key(WinSystem.Enter, '\r');
        win.Gone("End SECOND?");
        win.Key(WinSystem.F1 + 1, alt: true);
        string left = win.Shell.Run("ps");
        Assert.DoesNotContain("SECOND", left, StringComparison.Ordinal);
        Assert.Contains("THIRD", left, StringComparison.Ordinal);
    }

    /// <summary>A path that is too long must not be cut into the path of another file.</summary>
    [Fact]
    public void In_a_very_deep_folder_no_other_file_is_deleted()
    {
        string deep = @"C:\" + string.Join('\\', Enumerable.Range(1, 9).Select(i => $"FOLDER.NUMBER.{i:00}"));
        ShellSystem shell = ShellSystem.Boot(v =>
        {
            v.WriteText(deep + @"\ABCDE", "keep");
            v.WriteText(deep + @"\ABCDEFGH", "go");
        });
        WinSystem win = WinSystem.Start(shell, "win " + deep);
        win.Click("ABCDEFGH");
        win.Key(46);
        win.Settle(300);
        win.Key(WinSystem.Enter, '\r');
        win.Settle(300);
        Assert.Contains("ABCDE", win.Shell.CheckedVolume().List(deep).Select(e => e.Name));
    }

    [Fact]
    public void A_batch_file_with_a_sign_of_the_shell_in_its_name_runs()
    {
        string folder = Directory.CreateTempSubdirectory("win").FullName;
        try
        {
            using WatchedFolder host = new(folder, "a&b.bat", "@echo it runs\r\n@pause\r\n");
            WinSystem win = WinSystem.Start(ShellSystem.Boot(host), @"win H:\");
            win.DoubleClick("a&b.bat");
            win.ExpectCells("it runs");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void A_picture_that_does_not_fit_on_the_disk_stays_in_the_window()
    {
        ShellSystem shell = ShellSystem.Boot(v => v.WriteFile(@"C:\T\BIG", new short[(v.FreeSectors - 9) * 729]));
        WinSystem win = WinSystem.Start(shell);
        win.DoubleClick("Paint");
        win.Drag(200, 150, 300, 250);
        win.Key('S', '\u0013', ctrl: true);
        win.Type("c:\\t\\one\n");
        win.Expect("The disk is full.");
        win.Key(WinSystem.Enter, '\r');
        win.Expect("Paint (changed)");
        Assert.Equal(["BIG"], win.Shell.CheckedVolume().List(@"C:\T").Select(e => e.Name));
    }

    [Fact]
    public void Texts_are_opened_and_saved_on_the_host_folder()
    {
        string folder = Directory.CreateTempSubdirectory("win").FullName;
        try
        {
            using WatchedFolder host = new(folder, "note.txt", "from the host\r\n");
            WinSystem win = WinSystem.Start(ShellSystem.Boot(host));
            win.DoubleClick("Files");
            win.Click("H:");
            win.DoubleClick("note.txt");
            win.ExpectCells("from the host");
            win.Type("x");
            win.Key('S', '\u0013', ctrl: true);
            win.Settle(1000);
            Assert.False(win.Sees("(changed)"));
            // 2026-12-25: was "\n". A text on drive H keeps the line ends of Windows.
            Assert.Equal("xfrom the host\r\n", File.ReadAllText(Path.Combine(folder, "note.txt")));
            Assert.DoesNotContain(host.Seen, text => text.Length == 0);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
