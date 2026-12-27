using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Win;

/// <summary>The file manager and the note editor of WIN. Above all: no file is ever lost.</summary>
public sealed class WinFilesTests
{
    private const int F2 = WinSystem.F1 + 1;
    private const int Delete = 46;

    private static WinSystem Files(params (string Path, string Text)[] files)
    {
        WinSystem win = WinSystem.Start("win C:\\T", files);
        win.Expect(@"Files: C:\T");
        return win;
    }

    private static WinSystem Notes(params (string Path, string Text)[] files)
    {
        WinSystem win = WinSystem.Start("win c:\\t\\a.txt", files);
        win.ExpectCells("first");
        return win;
    }

    private static void Ctrl(WinSystem win, char letter)
    {
        win.Key(letter, (char)(letter - 'A' + 1), ctrl: true);
    }

    private static void Enter(WinSystem win)
    {
        win.Key(WinSystem.Enter, '\r');
    }

    [Fact]
    public void Folders_open_with_a_double_click_and_backspace_goes_up()
    {
        WinSystem win = Files((@"C:\T\A.TXT", "one\n"));
        win.Expect("A.TXT");
        win.Key(8, '\b');
        win.Expect("SAMPLES");
        win.DoubleClick("HELP");
        win.Expect(@"Files: C:\HELP");
        win.Leave();
    }

    [Fact]
    public void A_file_is_copied_renamed_and_deleted_after_a_question()
    {
        WinSystem win = Files((@"C:\T\A.TXT", "one\n"), (@"C:\T\B.TXT", "two\n"));
        win.Click("A.TXT");
        Ctrl(win, 'C');
        Ctrl(win, 'V');
        win.Expect("A.TXT is here already. A name for the copy:");
        win.Type("COPY.TXT\n");
        win.Expect("COPY.TXT");
        win.Click("B.TXT");
        win.Key(F2);
        win.Type("NEW.TXT\n");
        win.Expect("NEW.TXT");
        win.Click("A.TXT");
        win.Key(Delete);
        win.Expect("Delete A.TXT?");
        win.Key(WinSystem.Escape, '\u001b');
        Assert.True(win.Sees("A.TXT"));
        win.Key(Delete);
        win.Expect("Delete A.TXT?");
        Enter(win);
        win.Gone("Delete A.TXT?");
        TfsVolume volume = win.Shell.CheckedVolume();
        Assert.False(volume.Exists(@"C:\T\A.TXT"));
        Assert.Equal("one\n", volume.ReadText(@"C:\T\COPY.TXT"));
        Assert.Equal("two\n", volume.ReadText(@"C:\T\NEW.TXT"));
        win.Leave();
    }

    [Fact]
    public void A_folder_is_cut_and_pasted_and_never_into_itself()
    {
        WinSystem win = Files((@"C:\T\SUB\IN.TXT", "deep\n"));
        win.Click("SUB");
        Ctrl(win, 'X');
        Enter(win);
        win.Expect(@"Files: C:\T\SUB");
        Ctrl(win, 'V');
        win.Expect("A folder cannot go into itself.");
        Enter(win);
        win.Click("C:");
        win.Expect("COMMAND.EXE");
        Ctrl(win, 'V');
        win.Expect("SUB");
        TfsVolume volume = win.Shell.CheckedVolume();
        Assert.Equal("deep\n", volume.ReadText(@"C:\SUB\IN.TXT"));
        Assert.False(volume.Exists(@"C:\T\SUB"));
        win.Leave();
    }

    [Fact]
    public void A_read_only_file_can_not_be_deleted_or_overwritten()
    {
        ShellSystem shell = ShellSystem.Boot(v =>
        {
            v.WriteText(@"C:\T\A.TXT", "first\n");
            v.SetAttributes(@"C:\T\A.TXT", 3);
        });
        WinSystem win = WinSystem.Start(shell, "win C:\\T c:\\t\\a.txt");
        win.ExpectCells("first");
        win.Type("x");
        Ctrl(win, 'S');
        win.Expect("That did not work");
        Enter(win);
        win.AltF(12);
        win.Expect("a.txt was changed. Save it?");
        win.Type("d");
        win.Gone("a.txt was changed. Save it?");
        win.Click("A.TXT");
        win.Key(Delete);
        Enter(win);
        win.Expect("That did not work");
        Enter(win);
        Assert.Equal("first\n", win.Shell.CheckedVolume().ReadText(@"C:\T\A.TXT"));
        win.Leave();
    }

    [Fact]
    public void Notes_write_select_copy_undo_and_save()
    {
        WinSystem win = Notes((@"C:\T\A.TXT", "first\nsecond\nthird\n"));
        win.Key(40);
        win.Key(35, shift: true);
        Ctrl(win, 'C');
        win.Key(35, ctrl: true);
        Ctrl(win, 'V');
        Ctrl(win, 'V');
        Ctrl(win, 'Z');
        Enter(win);
        win.Type("äöü \u20ac?\n");
        win.Expect("a.txt (changed)");
        Ctrl(win, 'S');
        win.Gone("a.txt (changed)");
        Assert.Equal("first\nsecond\nthird\nsecond\näöü \u20ac?\n", win.Shell.CheckedVolume().ReadText(@"C:\T\A.TXT"));
        win.Leave();
    }

    [Fact]
    public void Find_goes_on_from_the_beginning()
    {
        WinSystem win = Notes((@"C:\T\A.TXT", "first line\nsecond line\n"));
        Ctrl(win, 'F');
        win.Type("LINE\n");
        win.Expect("Line 1 of 3, column 11");
        win.Key(WinSystem.F1 + 2);
        win.Expect("Line 2 of 3, column 12");
        win.Key(WinSystem.F1 + 2);
        win.Expect("Line 1 of 3, column 11");
        Ctrl(win, 'F');
        win.Type("nowhere\n");
        win.Expect("This text is not here.");
    }

    [Fact]
    public void Windows_line_ends_stay_as_they_are()
    {
        static short[] Raw(string text) => [.. text.Select(c => (short)c)];
        WinSystem win = WinSystem.Start(ShellSystem.Boot(v => v.WriteFile(@"C:\T\A.TXT", Raw("first\r\nsecond\r\n"))), "win c:\\t\\a.txt");
        win.ExpectCells("second");
        win.Type("x\n");
        Ctrl(win, 'S');
        win.Gone("a.txt (changed)");
        Assert.Equal(Raw("x\r\nfirst\r\nsecond\r\n"), win.Shell.CheckedVolume().ReadFile(@"C:\T\A.TXT"));
    }

    [Fact]
    public void A_new_text_gets_a_name_and_an_old_file_is_replaced_only_after_a_question()
    {
        WinSystem win = WinSystem.Start("win", (@"C:\T\OLD.TXT", "old\n"));
        win.DoubleClick("Notes");
        win.Type("new text");
        Ctrl(win, 'S');
        win.Expect("Save the text");
        win.Type("c:\\t\\old\n");
        win.Expect("is there already. Replace it?");
        win.Type("k");
        win.Gone("is there already. Replace it?");
        Assert.Equal("old\n", win.Shell.CheckedVolume().ReadText(@"C:\T\OLD.TXT"));
        win.Type("c:\\t\\fresh\n");
        win.Expect("fresh.TXT");
        Assert.Equal("new text", win.Shell.CheckedVolume().ReadText(@"C:\T\FRESH.TXT"));
        win.Leave();
    }

    [Fact]
    public void Leaving_asks_for_every_text_that_is_not_saved()
    {
        WinSystem win = Notes((@"C:\T\A.TXT", "first\n"));
        win.Type("more ");
        win.Key(WinSystem.F1 + 11);
        win.AltF(12);
        win.Expect("a.txt was changed. Save it?");
        win.Key(WinSystem.Escape, '\u001b');
        win.Gone("a.txt was changed. Save it?");
        Assert.True(win.Screen.IsGraphic);
        win.Key(WinSystem.F1 + 11);
        win.AltF(12);
        win.Expect("a.txt was changed. Save it?");
        win.Type("s");
        win.Shell.Expect(@"C:\>");
        Assert.Equal("more first\n", win.Shell.CheckedVolume().ReadText(@"C:\T\A.TXT"));
    }

    [Fact]
    public void On_a_full_disk_the_old_file_stays_and_the_text_is_kept()
    {
        ShellSystem shell = ShellSystem.Boot(v =>
        {
            v.WriteText(@"C:\T\A.TXT", "first\n");
            v.WriteFile(@"C:\T\BIG", new short[(v.FreeSectors - 9) * 729]);
        });
        WinSystem win = WinSystem.Start(shell, "win c:\\t\\a.txt");
        win.ExpectCells("first");
        Ctrl(win, 'A');
        Ctrl(win, 'C');
        for (int i = 0; i < 8; i++)
        {
            Ctrl(win, 'V');            // three times as much every time: 26,244 trytes at the end do not fit
            Ctrl(win, 'A');
            Ctrl(win, 'C');
            win.Key(35, ctrl: true);
            Ctrl(win, 'V');
        }
        Ctrl(win, 'S');
        win.Expect("The disk is full.");
        Enter(win);
        win.Expect("a.txt (changed)");
        Assert.Equal("first\n", win.Shell.CheckedVolume().ReadText(@"C:\T\A.TXT"));
        Assert.Equal(["A.TXT", "BIG"], win.Shell.CheckedVolume().List(@"C:\T").Select(e => e.Name).Order());
    }

    // --- long work ---

    private const int Big = 2_800 * 729;

    /// <summary>
    /// A file whose copy takes a while. 2026-12-26: the disk copies by itself now, 2,800 sectors in half a second when they lie side by side. That is over
    /// before anybody has pressed the next key. So the file lies in pieces of one sector, and the disk needs an order for each of them.
    /// </summary>
    private static WinSystem BigFile(out ShellSystem shell, int size = Big, bool inPieces = true)
    {
        short[] content = Enumerable.Range(0, size).Select((int i) => (short)(i % 9_000)).ToArray();
        shell = ShellSystem.Boot(v =>
        {
            int holes = inPieces ? (size / 729) + 1 : 0;
            for (int i = 0; i < 2 * holes; i++)
            {
                v.WriteFile($@"C:\P\{i}", new short[1]);
            }
            if (inPieces)
            {
                v.WriteFile(@"C:\FILL", new short[(v.FreeSectors - 20) * 729]);
            }
            for (int i = 0; i < 2 * holes; i += 2)
            {
                v.Delete($@"C:\P\{i}");
            }
            v.WriteFile(@"C:\T\BIG", content);
            if (inPieces)
            {
                v.Delete(@"C:\FILL");
            }
        });
        WinSystem win = WinSystem.Start(shell, "win C:\\T");
        win.Expect(@"Files: C:\T");
        return win;
    }

    private static void Copy(WinSystem win)
    {
        win.Click("BIG");
        Ctrl(win, 'C');
        Ctrl(win, 'V');
        win.Expect("A name for the copy:");
        win.Session.Type("COPY\n");
        win.Expect("Copying COPY");
    }

    private static WinSystem CopyingBig(out ShellSystem shell, int size = Big)
    {
        WinSystem win = BigFile(out shell, size);
        Copy(win);
        return win;
    }

    /// <summary>Until 2026-12-26 all windows stood still until the file was copied.</summary>
    [Fact]
    public void While_a_big_file_is_copied_the_other_windows_go_on()
    {
        WinSystem win = BigFile(out ShellSystem shell);
        win.Key(WinSystem.F1 + 11);
        win.DoubleClick("Calculator");
        win.Key(WinSystem.F1 + 11);
        win.AltF(9);                                                         // the program manager becomes an icon
        (int x, int y) = win.Screen.Find("Calculator").MinBy(p => p.Y);
        win.Drag(x, y + 4, 500, 230);
        Copy(win);
        win.Session.Press(WinSystem.F1 + 5, '\0', alt: true);                // Alt+F6: the calculator
        win.Session.Type("12+30=");
        for (int i = 0; i < 20 && !win.Sees("42"); i++)
        {
            win.Session.RunFor(250_000);
        }
        Assert.True(win.Sees("42") && win.Sees("Copying COPY"), $"42: {win.Sees("42")}, still copying: {win.Sees("Copying COPY")}");
        win.Gone("Copying COPY");
        win.Expect("COPY");
        TfsVolume volume = shell.CheckedVolume();
        Assert.Equal(volume.ReadFile(@"C:\T\BIG"), volume.ReadFile(@"C:\T\COPY"));
        win.Leave();
    }

    [Fact]
    public void Esc_stops_copying_and_leaves_no_half_file()
    {
        WinSystem win = CopyingBig(out ShellSystem shell);
        win.Key(WinSystem.Escape, '\u001b');
        win.Gone("Copying COPY");
        TfsVolume volume = shell.CheckedVolume();
        Assert.Equal(["BIG"], volume.List(@"C:\T").Select(e => e.Name));
        win.Leave();
    }

    [Fact]
    public void Leaving_asks_while_a_file_is_copied()
    {
        WinSystem win = CopyingBig(out ShellSystem shell);
        win.Key(WinSystem.F1 + 11);
        win.AltF(12);
        win.Expect("Files is still at work");
        Enter(win);
        shell.Expect(@"C:\>");
        Assert.Equal(["BIG"], shell.CheckedVolume().List(@"C:\T").Select(e => e.Name));
    }

    /// <summary>What waits in the queue counts as there: a second file of the same name must not take its place unasked.</summary>
    [Fact]
    public void Work_waits_in_a_queue_and_its_names_are_taken()
    {
        WinSystem win = CopyingBig(out ShellSystem shell, 1_800 * 729);      // three of them fit on the disk
        win.Click("BIG");
        Ctrl(win, 'C');
        Ctrl(win, 'V');
        win.Expect("A name for the copy:");
        win.Type("COPY\n");
        win.Expect("COPY is here already.");
        win.Type("n");
        win.Expect("A name for the copy:");
        win.Type("THIRD\n");
        win.Expect("Copying THIRD");
        win.Gone("Copying THIRD");
        TfsVolume volume = shell.CheckedVolume();
        Assert.Equal(["BIG", "COPY", "THIRD"], volume.List(@"C:\T").Select(e => e.Name).Order());
        Assert.Equal(volume.ReadFile(@"C:\T\BIG"), volume.ReadFile(@"C:\T\THIRD"));
        win.Leave();
    }
}
