using TernarySim.SystemImage;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Win;

/// <summary>The programs of C:\BIN that are made with gui.h, as guests of WIN and at the prompt.</summary>
public sealed class WindowProgramTests
{
    private static string Saved(WinSystem win, string path)
    {
        return win.Shell.CheckedVolume().ReadText(path);
    }

    private static void Alt(WinSystem win, char letter)
    {
        win.Key(char.ToUpperInvariant(letter), letter, alt: true);
        win.Settle();
    }

    // --- tasks ---

    [Fact]
    public void Tasks_have_three_states_and_are_saved()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\tasks.exe", (@"C:\TASKS.TXT", "- Paint the fence\n0 Take the train\nno sign\n"));
        win.Expect("2 to do, 1 unsure, 0 done");
        win.Type("Learn to count\n");
        win.Expect("3 to do, 1 unsure, 0 done");
        Alt(win, 'd');
        win.Expect("2 to do, 1 unsure, 1 done");
        win.DoubleClick("Take the train");
        win.Expect("2 to do, 0 unsure, 2 done");
        win.Click("no sign");
        win.Click("Up");
        win.Settle(400);
        Assert.Equal("- Paint the fence\n- no sign\n+ Take the train\n+ Learn to count\n", Saved(win, @"C:\TASKS.TXT"));
        win.Key(WinSystem.F1 + 1);
        win.Expect("The task:");
        win.Type("A sign\n");
        win.Expect("A sign");
        win.Click("Tasks");
        win.Click("Remove all that are done");
        win.Expect("Remove the 2 tasks that are done?");
        win.Key(WinSystem.Enter, '\r');
        win.Expect("2 to do, 0 unsure, 0 done");
        Assert.Equal("- Paint the fence\n- A sign\n", Saved(win, @"C:\TASKS.TXT"));
        win.Key(WinSystem.F1);
        win.Expect("TASKS");
        win.Key(WinSystem.Escape, '\u001b');
    }

    [Fact]
    public void Tasks_at_the_prompt()
    {
        ShellSystem shell = ShellSystem.Boot((@"C:\T\MY.TXT", "- one\n+ two\n"));
        shell.Session.Type("tasks t\\my.txt\n");
        shell.Expect("1 to do, 0 unsure, 1 done");
        shell.Session.Type("three\n");
        shell.Expect("2 to do, 0 unsure, 1 done");
        shell.Session.Press('T', 't', alt: true);
        shell.Session.RunFor(1_000_000);
        shell.Session.Press('U', 'u', alt: true);
        shell.Expect("1 to do, 1 unsure, 1 done");
        Assert.Equal("- one\n+ two\n0 three\n", shell.CheckedVolume().ReadText(@"C:\T\MY.TXT"));
    }

    [Fact]
    public void Tasks_keep_long_lines_and_leave_a_file_with_too_many_alone()
    {
        string longOne = "- " + new string('x', 200) + "\n";
        WinSystem win = WinSystem.Start(@"win c:\bin\tasks.exe", (@"C:\TASKS.TXT", longOne));
        win.Expect("1 to do, 0 unsure, 0 done");
        win.Type("short\n");
        win.Expect("2 to do, 0 unsure, 0 done");
        win.Settle(400);
        Assert.Equal(longOne + "- short\n", Saved(win, @"C:\TASKS.TXT"));

        string many = string.Concat(Enumerable.Range(1, 501).Select((int i) => $"- {i}\n"));
        win = WinSystem.Start(@"win c:\bin\tasks.exe", (@"C:\TASKS.TXT", many));
        win.Expect("There is no room for more tasks.");
        win.Key(WinSystem.Enter, '\r');
        win.Gone("Tasks");
        Assert.Equal(many, Saved(win, @"C:\TASKS.TXT"));
    }

    // --- calendar ---

    private const string Notes = "week Monday\n2024-02-29 Leap day\n2026-12-31 Fireworks\n2027-01-04 First week\n";

    [Fact]
    public void Calendar_keeps_notes_for_each_day()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\calendar.exe", (@"C:\CALENDAR.TXT", Notes));
        win.Key('G', '\u0007', ctrl: true);
        win.Expect("The date, as year-month-day:");
        win.Type("2026-12-31\n");
        win.Gone("The date, as year-month-day:");                // on this very day its name is there before
        win.Expect("Thursday, 31 December 2026");
        win.Expect("Fireworks");
        win.ExpectCells("53");                                   // the week of the year
        Alt(win, 'n');
        win.Type("Sleep long\n");
        win.Settle(400);
        Assert.Equal(Notes.Replace("Fireworks\n", "Fireworks\n2026-12-31 Sleep long\n", StringComparison.Ordinal), Saved(win, @"C:\CALENDAR.TXT"));
        win.DoubleClick("4 Jan");
        win.Expect("Monday, 4 January 2027");
        win.Key('F', '\u0006', ctrl: true);
        win.Expect("Find in the notes");
        win.Type("LEAP\n");
        win.Expect("Thursday, 29 February 2024");
        win.Key(34, ctrl: true);                                  // a year later there is no 29 February
        win.Expect("Friday, 28 February 2025");
        win.Key(33);
        win.Expect("Tuesday, 28 January 2025");
    }

    [Fact]
    public void Calendar_does_not_touch_a_file_it_cannot_read()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\calendar.exe", (@"C:\CALENDAR.TXT", "2026-02-30 never\n"));
        win.Expect("Line 1 is not a date and a note:");
        win.Key(WinSystem.Enter, '\r');
        win.Gone("Calendar");
        Assert.Equal("2026-02-30 never\n", Saved(win, @"C:\CALENDAR.TXT"));
    }

    [Fact]
    public void Calendar_at_the_prompt()
    {
        ShellSystem shell = ShellSystem.Boot((@"C:\CALENDAR.TXT", Notes));
        shell.Session.Type("calendar\n");
        shell.Expect("Later notes:");
        shell.Session.Press('G', '\u0007', ctrl: true);
        shell.Expect("The date, as year-month-day:");
        shell.Session.Type("29.2.2024\n");
        shell.Expect("Thursday, 29 February 2024");
        shell.Expect("Leap day");
        shell.Session.Press(39);                                  // the picture of the month has the keys
        shell.Expect("Friday, 1 March 2024");
    }

    // --- cards ---

    private const string Box = "Name,City,Year\nZoe,Rome,1999\n\"Lee, Ann\",Oslo,205\nBob,Rome,1000\n";

    [Fact]
    public void Cards_can_be_found_sorted_changed_and_saved()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\cards.exe", (@"C:\CARDS.CSV", Box));
        win.Expect("3 cards");
        win.Click("Sort");
        win.Click("by Year");
        win.Settle(400);
        Alt(win, 'i');
        win.Type("rome");
        win.Expect("2 of 3 cards");
        win.Click("Zoe");
        win.Key('N', '\u000e', ctrl: true);
        win.Expect("4 cards");
        win.Type("Kim \"K\"");
        win.Expect("Kim \"K\"");
        win.Key('S', '\u0013', ctrl: true);
        win.Settle(400);
        string saved = Saved(win, @"C:\CARDS.CSV");
        Assert.Equal("Name,City,Year\n\"Lee, Ann\",Oslo,205\nBob,Rome,1000\nZoe,Rome,1999\n\"Kim \"\"K\"\"\",,\n", saved);
        win.Click("Bob");
        win.Click("Delete");
        win.Expect("Delete the card 'Bob'?");
        win.Key(WinSystem.Enter, '\r');
        win.Expect("3 cards");
        win.AltF(12);
        win.Expect("The cards were changed. Save them?");
        win.Key('D', 'd', alt: true);
        win.Gone("Cards - CARDS.CSV *");
        Assert.Equal(saved, Saved(win, @"C:\CARDS.CSV"));
    }

    [Fact]
    public void Cards_refuse_a_file_that_would_lose_something()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\cards.exe", (@"C:\CARDS.CSV", "a,b\n1,2,3\n"));
        win.Expect("Line 2 has more columns than the first line.");
        win.Key(WinSystem.Enter, '\r');
        win.Expect("Cards - new");
    }

    /// <summary>The 601st card was once written behind the array.</summary>
    [Fact]
    public void Cards_take_the_first_600_of_a_larger_file_and_leave_the_file_alone()
    {
        string large = "Name,Number\n" + string.Concat(Enumerable.Range(1, 601).Select((int i) => $"card{i},{i}\n"));
        WinSystem win = WinSystem.Start(@"win c:\bin\cards.exe", (@"C:\CARDS.CSV", large));
        win.Expect("Line 602 is one card too many.");
        win.Expect("The first 600 are shown. Saving asks for a new name.");
        win.Key(WinSystem.Enter, '\r');
        win.Expect("Cards - new");
        win.Expect("600 cards");
        win.Expect("card1");
        Alt(win, 'i');
        win.Type("card600");
        win.Expect("1 of 600 cards");
        win.Key('N', '\u000e', ctrl: true);
        win.Expect("There is no room for more cards.");
        win.Key(WinSystem.Enter, '\r');
        win.Key('S', '\u0013', ctrl: true);
        win.Expect("Save the cards");
        win.Type("C:\\T\\FIRST.CSV\n");
        win.Expect("Cards - FIRST.CSV");
        Assert.Equal(large, Saved(win, @"C:\CARDS.CSV"));
        Assert.Equal(large[..large.IndexOf("card601", StringComparison.Ordinal)], Saved(win, @"C:\T\FIRST.CSV"));
    }

    [Fact]
    public void Cards_at_the_prompt()
    {
        ShellSystem shell = ShellSystem.Boot((@"C:\T\BOX.CSV", Box));
        shell.Session.Type("cards t\\box.csv\n");
        shell.Expect("3 cards");
        shell.Session.Type("oslo");
        shell.Expect("1 of 3 cards");
        shell.Expect("205");
    }

    // --- chart ---

    [Fact]
    public void Chart_draws_lines_bars_and_a_pie()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\chart.exe", (@"C:\T\A.CSV", "Month,Sun,Place,Rain\nMay,-20,Oslo,10\nJune,40,Rome,30\n\nJuly,,Bonn,60\n"));
        win.ExpectCells("File, Open reads a table");
        win.Key('O', '\u000f', ctrl: true);
        win.Expect("Open a table");
        Alt(win, 'n');
        win.Type("C:\\T\\A.CSV\n");
        win.Expect("Chart - A.CSV");
        win.ExpectCells("June");
        win.ExpectCells("-20");
        win.Expect("Rain");
        Assert.False(win.Sees("Place"));                          // a column of words
        (int x, int y) = win.Screen.FindCells("June")[0];
        win.Mouse(x, y - 60);
        win.Expect("Rain 30");
        win.Expect("Sun 40");
        Alt(win, 'b');
        win.Settle(600);
        sbyte[] picture = win.Screen.Picture();
        Assert.Equal(-11, picture[((y - 80) * WinScreen.Width) + x - 8]);           // a blue bar above June, left of its middle
        Alt(win, 'p');
        win.ExpectCells("A pie cannot show numbers below zero.");
        win.Click("Sun");
        win.ExpectCells("60.0%  July");
        win.ExpectCells("10.0%  May");
    }

    [Fact]
    public void Chart_says_when_a_table_has_too_many_rows()
    {
        string large = "Row,Number\n" + string.Concat(Enumerable.Range(1, 300).Select((int i) => $"{i},{i}\n"));
        ShellSystem shell = ShellSystem.Boot((@"C:\T\L.CSV", large));
        shell.Session.Type("chart c:\\t\\l.csv\n");
        shell.Expect("Only the first 243 rows are drawn.");
        shell.Session.Press(WinSystem.Enter, '\r');
        shell.Expect("250");
    }

    [Fact]
    public void Chart_at_the_prompt()
    {
        ShellSystem shell = ShellSystem.Boot();
        shell.Session.Type("chart c:\\samples\\planets.csv\n");
        shell.Expect("Diameter in");
        shell.Session.Press('P', '\u0010', ctrl: true);
        shell.Expect("35.7%  Jupiter");
    }

    // --- logic ---

    [Fact]
    public void Logic_builds_and_saves_a_circuit()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\logic.exe");
        win.Expect("G1 = SUM( A, B ): the sum without the carry");
        win.ExpectCells("A 0");
        (int x, int y) = win.Screen.FindCells("A 0")[0];
        win.Click(x, y);
        win.Mouse(400, 450);                                      // away, the pointer lies over the letters
        win.ExpectCells("A +");
        (x, y) = win.Screen.FindCells("B 0")[0];
        win.Click(x, y);
        win.Mouse(400, 450);
        win.ExpectCells("B +");                                   // + and + is 3 - 1: the sum - and the carry +
        (x, y) = win.Screen.FindCells("G2")[0];
        win.Click(x, y);
        win.Expect("G2 = CONS( A, B ): the carry: + or - when both agree");
        win.Click("1: A");
        win.Expect("G2 = CONS( B, B )");
        win.Click("MIN");
        win.Expect("G2 = MIN( B, B ): the smaller one");
        win.Key('S', '\u0013', ctrl: true);
        win.Expect("Save the circuit");
        win.Type("C:\\T\\ONE.LGC\n");
        win.Gone("Save the circuit");
        win.Settle(300);
        Assert.Equal("LOGIC\nSUM A B\nMIN B B\nnone A B\nnone A B\n", Saved(win, @"C:\T\ONE.LGC"));
    }

    [Fact]
    public void Logic_refuses_a_loop_in_a_file_and_works_at_the_prompt()
    {
        ShellSystem shell = ShellSystem.Boot((@"C:\T\BAD.LGC", "LOGIC\nSUM G2 B\nMIN A B\nnone A B\nnone A B\n"));
        shell.Session.Type("logic c:\\t\\bad.lgc\n");
        shell.Expect("This is not a circuit of LOGIC.");
        shell.Session.Press(WinSystem.Enter, '\r');
        shell.Expect("G1 = SUM( A, B )");
        shell.Session.Type("aab");                                // the picture has the keys: A to + and on to -, B to +
        shell.Expect("A -");
        shell.Expect("B +");
    }

    // --- music ---

    private static int[] Hertz(HeadlessSession session)
    {
        return [.. session.Computer.Sound.Voices.Select(v => v.Frequency)];
    }

    [Fact]
    public void Music_plays_three_voices_and_is_silent_afterwards()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\music.exe");
        win.Expect("Page 1 of 1");
        win.Key('O', '\u000f', ctrl: true);
        win.Expect("ODE.MUS");
        win.Click("ODE.MUS");
        win.Click("Open");
        win.Expect("Page 1 of 4");
        win.Expect("Music - ODE.MUS");
        win.Key(WinSystem.F1 + 5);
        Assert.True(win.Session.RunUntil(s => Hertz(s).SequenceEqual([330, 131, 196]), 20_000_000), string.Join(' ', Hertz(win.Session)));
        Assert.True(win.Session.RunUntil(s => Hertz(s)[0] == 392, 20_000_000), "The melody does not go on.");
        win.Expect("Stop");
        win.AltF(12);
        win.Gone("Music - ODE.MUS");
        Assert.Equal([0, 0, 0], Hertz(win.Session));
    }

    /// <summary>A note is struck once and dies away, also when it is held over several steps.</summary>
    [Fact]
    public void Music_notes_die_away()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\music.exe \samples\ode.mus");
        win.Expect("Page 1 of 4");
        win.Key(WinSystem.F1 + 5);
        Assert.True(win.Session.RunUntil(s => Hertz(s).SequenceEqual([330, 131, 196]), 20_000_000), string.Join(' ', Hertz(win.Session)));
        int struck = win.Session.Computer.Sound.Voices[1].Volume;
        Assert.True(win.Session.RunUntil(s => s.Computer.Sound.Voices[1] is TernarySim.Machine.VoiceState voice && voice.Frequency == 131 && voice.Volume <= struck - 3, 5_000_000), win.Session.Computer.Sound.Voices[1].ToString());
    }

    [Fact]
    public void Music_that_is_killed_leaves_no_note_behind()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\music.exe \samples\ode.mus");
        win.Expect("Page 1 of 4");
        win.Key(WinSystem.F1 + 5);
        Assert.True(win.Session.RunUntil(s => Hertz(s).SequenceEqual([330, 131, 196]), 20_000_000), string.Join(' ', Hertz(win.Session)));
        win.Session.Press(WinSystem.F1 + 1, alt: true);
        win.Shell.Expect(@"C:\>");
        win.Session.Type("kill music\n");
        Assert.True(win.Session.RunUntil(s => Hertz(s).All(hertz => hertz == 0), 20_000_000), string.Join(' ', Hertz(win.Session)));
        win.Session.RunFor(10_000_000);
        Assert.Equal([0, 0, 0], Hertz(win.Session));
    }

    [Fact]
    public void Music_is_written_with_the_mouse_and_saved()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\music.exe");
        win.Expect("Page 1 of 1");
        win.ExpectCells("C4");
        (int x, int y) = win.Screen.FindCells("C4")[0];
        win.Click(x + 14, y);                                     // the first step
        win.Click(x + 14 + (3 * 12), y - 7);
        win.Click("Voice 3");
        win.Click(x + 14, y + 7);
        win.Click(x + 14 + 12, y + 7);
        win.Click(x + 14 + 12, y + 7);                            // and away again
        win.Click("noise");
        win.Key('S', '\u0013', ctrl: true);
        win.Expect("Save the music");
        win.Type("C:\\T\\A.MUS\n");
        win.Expect("Music - A.MUS");
        string rest = string.Concat(Enumerable.Repeat(". ", 15)) + ".\n";
        Assert.Equal("MUSIC 120\nvoice soft\nC4 . . C#4 " + rest[8..] + rest + "voice soft\n" + rest + rest + "voice noise\nB3 " + rest[2..] + rest, Saved(win, @"C:\T\A.MUS"));
    }

    [Fact]
    public void Music_refuses_wrong_files_and_too_many_notes()
    {
        string many = "MUSIC 120\nvoice soft\n" + string.Concat(Enumerable.Repeat("C4 ", 257)) + "\nvoice soft\nvoice soft\n";
        foreach (string text in new[] { many, "MUSIC 120\nvoice soft\nX3\nvoice soft\nvoice soft\n" })
        {
            ShellSystem shell = ShellSystem.Boot((@"C:\T\A.MUS", text));
            shell.Session.Type("music c:\\t\\a.mus\n");
            shell.Expect("This is not a piece of MUSIC.");
            shell.Session.Press(WinSystem.Enter, '\r');
            shell.Expect("Music - new");
            shell.Expect("Page 1 of 1");
        }
    }

    // --- view ---

    /// <summary>A .BMP with 24 bits: the left half red, the right half in a grey of one quarter.</summary>
    private static string Bmp(int width, int height)
    {
        int row = ((width * 3) + 3) / 4 * 4;
        System.Text.StringBuilder s = new();
        void Number(int value, int bytes)
        {
            for (int i = 0; i < bytes; i++)
            {
                s.Append((char)((value >> (8 * i)) & 255));
            }
        }
        s.Append("BM");
        foreach (int value in new[] { 54 + (row * height), 0, 54, 40, width, height })
        {
            Number(value, 4);
        }
        Number(1, 2);
        Number(24, 2);
        for (int i = 0; i < 6; i++)
        {
            Number(0, 4);
        }
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                s.Append(x < width / 2 ? "\0\0\u00ff" : "@@@");
            }
            s.Append('\0', row - (width * 3));
        }
        return s.ToString();
    }

    private static int Count(WinSystem win, int color)
    {
        return win.Screen.Picture().Count((sbyte c) => c == color);
    }

    [Fact]
    public void View_shows_pictures_of_paint_and_of_other_computers()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\view.exe", (@"C:\T\B.BMP", Bmp(64, 32)), (@"C:\T\C.BMP", "BM, but not a picture"),
            (@"C:\T\A.TXT", "x"));
        win.Expect("File, Open shows a picture.");
        win.Key('O', '\u000f', ctrl: true);
        win.Expect("Open a picture");
        Alt(win, 'N');
        win.Type("C:\\T\n");
        win.Expect("B.BMP");
        win.Gone("A.TXT");
        Alt(win, 'N');
        win.Type("C:\\T\\B.BMP\n");
        win.Expect("64 x 32 pixels");
        win.Expect("View - B.BMP");
        win.Settle(1500);
        Assert.Equal(32 * 32, Count(win, 5));                     // the red half
        Assert.InRange(Count(win, -13), 1, 100_000);              // a quarter of light: half of the dots black, half grey
        win.Key(34);
        win.Expect("This kind of BMP is not known here.");        // 2026-12-26: was "This is not a .BMP picture."
        win.Type("\n");
        win.Expect("View - B.BMP");
        win.Type("+");
        win.Expect("64 x 32 pixels, 2 times as large");
        win.Settle(1500);
        Assert.Equal(64 * 64, Count(win, 5));
        win.Key('S', '\u0013', ctrl: true);
        win.Expect("Save the picture");
        win.Type("C:\\T\\P.PIC\n");
        win.Expect("View - P.PIC");
        short[] file = win.Shell.CheckedVolume().ReadFile(@"C:\T\P.PIC");
        Assert.Equal(6 + (22 * 32), file.Length);
        Assert.Equal(new short[] { 80, 73, 67, 1, 64, 32, 5 + (27 * 5) + (729 * 5) }, file[..7]);
    }

    [Fact]
    public void View_leaves_the_colours_of_the_frames_to_win()
    {
        string head = Bmp(9, 3)[..54];
        int[] light = [0, 128, 255];
        string rows = string.Concat(Enumerable.Range(0, 27).Select((int i) =>
            string.Concat((char)light[i % 3], (char)light[i / 3 % 3], (char)light[i / 9]) + (i % 9 == 8 ? "\0" : "")));
        WinSystem win = WinSystem.Start(@"win c:\bin\view.exe", (@"C:\T\ALL.BMP", head + rows));
        win.Expect("File, Open shows a picture.");
        win.Key('O', '\u000f', ctrl: true);
        win.Expect("Open a picture");
        Alt(win, 'N');
        win.Type("C:\\T\\ALL.BMP\n");
        win.Expect("9 x 3 pixels");
        win.Key('S', '\u0013', ctrl: true);
        win.Expect("Save the picture");
        win.Type("C:\\T\\P.PIC\n");
        win.Expect("View - P.PIC");
        short[] file = win.Shell.CheckedVolume().ReadFile(@"C:\T\P.PIC");
        SortedSet<int> used = [];
        foreach (short three in file[6..])
        {
            int rest = three;
            for (int i = 0; i < 3; i++)
            {
                int color = (int)Math.Round(rest / 27.0) * -27 + rest;
                used.Add(color);
                rest = (rest - color) / 27;
            }
        }
        Assert.Equal([-13, -12, -11, -10, -9, -7, -5, -4, -3, -1, 0, 1, 3, 4, 5, 7, 8, 9, 11, 12, 13], used);
    }

    [Fact]
    public void View_shows_the_carpet_at_the_prompt()
    {
        ShellSystem shell = ShellSystem.BootAsShipped();
        shell.Session.Type("cd samples\ncarpet\n");
        shell.Expect("CARPET.PIC is written.");
        shell.Session.Type("view carpet.pic\n");
        shell.Expect("243 x 243 pixels");
    }

    /// <summary>VIEW with C:\...\name open at the prompt; `letters` is the length of that path. B.PIC lies in the same folder.</summary>
    private static ShellSystem ViewDeepDown(int letters, string name)
    {
        string folder = @"C:\";
        while (folder.Length + name.Length < letters)
        {
            int rest = letters - name.Length - folder.Length;
            folder += new string('D', Math.Min(8, rest == 10 ? 7 : rest - 1)) + "\\";
        }
        Assert.Equal(letters, folder.Length + name.Length);
        short[] picture = [80, 73, 67, 1, 3, 1, 0];
        ShellSystem shell = ShellSystem.Boot(volume =>
        {
            for (int i = folder.IndexOf('\\', 3); i > 0; i = folder.IndexOf('\\', i + 1))
            {
                volume.MakeDirectory(folder[..i]);
            }
            volume.WriteFile(folder + name, picture);
            if (folder.Length + 5 < 162)
            {
                volume.WriteFile(folder + "B.PIC", picture);
            }
        });
        int half = folder.IndexOf('\\', 80);
        shell.Session.Type("prompt ok$g\n");
        shell.Expect("ok>");
        shell.Session.Type("cd " + folder[..half] + "\n");
        shell.Session.RunFor(3_000_000);
        shell.Session.Type("cd " + folder[(half + 1)..^1] + "\n");
        shell.Session.RunFor(3_000_000);
        shell.Session.Type("view " + name + "\n");
        shell.Expect("3 x 1 pixels");
        return shell;
    }

    [Fact]
    public void View_leaves_a_path_alone_that_has_no_room_for_more()
    {
        ShellSystem shell = ViewDeepDown(161, "A");               // PATH_MAX - 1
        shell.Session.Press(34);                                  // PgDn: "*.*" does not fit behind the folder
        shell.Session.RunFor(5_000_000);
        shell.Expect("View - A");
        shell.Session.Press('S', '\u0013', ctrl: true);
        shell.Expect("There is no room for .PIC behind this path.");
        shell.Session.Press(WinSystem.Enter, '\r');
        shell.Session.RunFor(2_000_000);
        shell.Session.Type("+");
        shell.Expect("3 x 1 pixels, 2 times as large");
    }

    [Fact]
    public void View_uses_a_path_that_just_fits()
    {
        ShellSystem shell = ViewDeepDown(157, "ABC");             // with .PIC it has PATH_MAX - 1
        shell.Session.Press('S', '\u0013', ctrl: true);
        shell.Expect("Save the picture");
        shell.Expect("ABC.PIC");
        shell.Session.Press(WinSystem.Escape, '\u001b');
        shell.Session.RunFor(2_000_000);
        shell.Session.Press(34);
        shell.Expect("View - B.PIC");
    }

    [Fact]
    public void A_long_extension_in_the_file_box_does_not_make_the_path_too_long()
    {
        ShellSystem shell = ViewDeepDown(141, "ABC");             // the folder has 138 letters
        shell.Session.Press('S', '\u0013', ctrl: true);
        shell.Expect("ABC.PIC");
        shell.Session.Type("*." + new string('X', 31) + "\n");
        shell.Session.RunFor(3_000_000);
        shell.Session.Type("A2345\n");                            // 143 letters, and 32 more would be 175
        shell.Expect("This path is too long.");
    }

    // --- charmap ---

    [Fact]
    public void Charmap_copies_signs_into_another_program()
    {
        WinSystem win = WinSystem.Start(@"win c:\bin\charmap.exe");
        win.Expect("Number 33, hexadecimal 21, in a C text: !");
        win.Click("Latin");
        win.Expect("Number 167, hexadecimal A7");
        (int x, int y) = (197, 135);                              // the first one of the second row
        win.Click(x, y);
        win.Expect("Number 228, hexadecimal E4, in a C text: \\u00E4");
        win.Click(x, y);                                          // the second click takes it
        win.Click("Add");
        win.Click("Copy");
        win.Expect("The text is in the clipboard.");
        win.AltF(12);
        win.Gone("Number 228");
        win.DoubleClick("Notes");
        win.Expect("Line 1 of 1");
        win.Key('V', '\u0016', ctrl: true);
        win.Settle(500);
        win.Key('S', '\u0013', ctrl: true);
        win.Settle(500);
        win.Type("C:\\T\\N.TXT\n");
        win.Settle(800);
        Assert.Equal("\u00e4\u00e4", Saved(win, @"C:\T\N.TXT").TrimEnd());
    }

    [Fact]
    public void Charmap_has_greek_letters_at_the_prompt()
    {
        ShellSystem shell = ShellSystem.Boot();
        shell.Session.Type("charmap\n");
        shell.Expect("Number 33, hexadecimal 21");
        for (int i = 0; i < 3; i++)
        {
            shell.Session.Press(40);
            shell.Session.RunFor(400_000);
        }
        shell.Expect("\u03b1  \u03b2  \u03b3");
        shell.Expect("Number 902");
    }

    // --- in the program manager and in Files ---

    [Fact]
    public void Programs_with_windows_have_a_group_of_their_own()
    {
        WinSystem win = WinSystem.Start("win", (@"C:\BIN\MINE.EXE", GuestPrograms.Helpers));
        win.Key(WinSystem.Tab, '\t');                             // from "Desktop" to the next group
        foreach (string name in new[] { "Calendar", "Cards", "Characters", "Chart", "Logic", "MINE", "Music", "Tasks" })
        {
            win.Expect(name);
        }
        win.Type("v");
        win.Expect("Shows and changes pictures");                // 2026-12-26: was "Shows .PIC and .BMP pictures"
        win.Type("c");
        win.Expect("Notes for every day");
        win.DoubleClick("Logic");
        win.Expect("G1 = SUM( A, B )");
        win.AltF(12);
        win.Key(WinSystem.Tab, '\t');
        win.Expect("BENCH");
        Assert.False(win.Sees("CARDS"));                          // not among the tools as well
        Assert.False(win.Sees("CALENDAR"));
    }

    [Fact]
    public void Files_opens_pictures_music_and_circuits_with_their_programs()
    {
        WinSystem win = WinSystem.Start(@"win c:\t", (@"C:\T\AB.BMP", Bmp(64, 32)), (@"C:\T\C.LGC", "LOGIC\nMAX A C\nnone A B\nnone A B\nnone A B\n"));
        win.DoubleClick("AB.BMP");
        win.Expect("View - AB.BMP");
        win.AltF(12);
        win.Gone("View - ");
        win.DoubleClick("C.LGC");
        win.Expect("G1 = MAX( A, C )");
    }

    // --- the example of writing-programs.md ---

    [Fact]
    public void The_egg_timer_rings_in_win()
    {
        WinSystem win = WinSystem.Start(@"win c:\samples\egg.exe");
        win.Expect("3:00");
        Alt(win, 'C');
        win.Type("2");
        win.Expect("0:02");
        win.Click("Start");
        win.Expect("Stop");
        win.Expect("The egg is ready.");
        win.Type("\n");
        win.Gone("The egg is ready.");
        win.Expect("Start");
    }

    [Fact]
    public void The_egg_timer_can_be_compiled_on_the_machine()
    {
        ShellSystem shell = ShellSystem.Boot();
        shell.Session.Type("copy c:\\samples\\egg.c c:\\t\ncc c:\\t\\egg.c\nc:\\t\\egg\n");
        shell.Expect("Egg timer", 1_500_000_000);
        shell.Expect("3:00");
    }
}
