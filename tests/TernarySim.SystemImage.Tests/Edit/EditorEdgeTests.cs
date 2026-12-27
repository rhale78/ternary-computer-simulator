using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Kernel;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Edit;

/// <summary>What people do to an editor by accident: odd names, full disks, second thoughts, half a selection.</summary>
public sealed class EditorEdgeTests
{
    private const int End = 35;
    private const int Home = 36;
    private const int Left = 37;
    private const int Right = 39;
    private const int Down = 40;
    private const int Delete = 46;
    private const int Minus = 108;
    private const int Plus = 109;
    private const string File = @"C:\T\A.TXT";
    private const string Second = @"C:\T\B.TXT";

    private static int F(int number)
    {
        return KeyMap.F1 + number - 1;
    }

    private static EditSystem With(string text)
    {
        return EditSystem.Start(File, (File, text));
    }

    private static string Saved(EditSystem edit, string path = File)
    {
        edit.Press(F(2));
        return edit.CheckedVolume().ReadText(path);
    }

    private static void Mouse(EditSystem edit, int col, int row, bool down)
    {
        edit.Session.Computer.Mouse.Update(col, row, 0, 0, down ? 1 : 0);
        edit.Session.RunFor(500_000);
    }

    // --- a selection of nothing ---

    [Fact]
    public void TypingAfterAClick_LosesNothing()
    {
        EditSystem edit = With("one two\n");
        Mouse(edit, 5, 2, true);
        Mouse(edit, 5, 2, false);
        edit.Type("abc");
        Assert.Equal("one abctwo\n", Saved(edit));
    }

    [Fact]
    public void TypingAfterASelectionThatShrankToNothing_LosesNothing()
    {
        EditSystem edit = With("one two\n");
        edit.Press(Right, shift: true).Press(Left, shift: true).Type("ab");
        edit.Press(Right, shift: true).Press(Left, shift: true).Press('V', ctrl: true).Type("c\nd");
        Assert.Equal("abc\ndone two\n", Saved(edit));
    }

    [Fact]
    public void SelectAllOfAnEmptyText_ThenTyping()
    {
        EditSystem edit = With("");
        edit.Press('A', ctrl: true).Type("hello");
        Assert.Equal("hello", Saved(edit));
    }

    // --- find and change ---

    [Fact]
    public void ACancelledFind_DoesNotChangeWhatF3LooksFor()
    {
        EditSystem edit = With("word foo bar foo\n");
        edit.Press('F', ctrl: true).Type("foo\n").Press(Home, ctrl: true);
        edit.Press('F', ctrl: true).Type("zzz").Press(KeyMap.Escape).Press(F(3));
        Assert.Contains("Ln 1 Col 9", edit.Screen);
        edit.Press(Home, ctrl: true).Press('S', alt: true).Type("c").Type("yyy").Press(KeyMap.Escape).Press(F(3));
        Assert.Contains("Ln 1 Col 9", edit.Screen);
    }

    [Fact]
    public void AllTheRest_LeavesAloneWhatWasDecidedAlready()
    {
        EditSystem edit = With("a1 a2 a3 a4\na5\n");
        edit.Press(Right, ctrl: true);                              // a2
        edit.Press('S', alt: true).Type("c").Type("a").Press(KeyMap.Tab).Type("aa").Press('A', alt: true);
        edit.Type("y").Type("n").Type("a");                         // a2 yes, a3 no, a4, a5 and a1 all
        Assert.Contains("4 changes were made.", edit.Screen);
        Assert.Equal("aa1 aa2 a3 aa4\naa5\n", Saved(edit));
        edit.Press('Z', ctrl: true);
        Assert.Equal("a1 a2 a3 a4\na5\n", Saved(edit));
    }

    [Fact]
    public void ANoToEveryPlace_IsNotReportedAsNothingFound()
    {
        EditSystem edit = With("cat\ncat\n");
        edit.Press('S', alt: true).Type("c").Type("cat").Press(KeyMap.Tab).Type("dog").Press('A', alt: true).Type("nn");
        Assert.DoesNotContain("was not found", edit.Screen);
        Assert.Contains("0 changes were made.", edit.Screen);
    }

    [Fact]
    public void ChangeAll_SaysWhenALineWouldGetTooLong()
    {
        EditSystem edit = With("ab\n" + new string('x', 998) + "ab\nab\n");
        edit.Press('S', alt: true).Type("c").Type("ab").Press(KeyMap.Tab).Type("abc").Press('C', alt: true);
        Assert.Contains("2 changes were made, 1 was not: a line can hold 1,000 characters.", edit.Screen);
        Assert.Equal("abc\n" + new string('x', 998) + "ab\nabc\n", Saved(edit));
    }

    // --- marks ---

    [Fact]
    public void Marks_StayWithTheirText()
    {
        EditSystem edit = With("one\ntwo\nthree\n");
        edit.Press(Down).Press(Right).Press('K', ctrl: true).Type("1");
        edit.Press('K', ctrl: true).Type("b");
        edit.Press(Home, ctrl: true).Type("zero\n");
        edit.Press('Q', ctrl: true).Type("1");
        Assert.Contains("Ln 3 Col 2", edit.Screen);
        edit.Press(End).Press('K', ctrl: true).Type("k").Press(Delete);
        Assert.Equal("zero\none\nt\nthree\n", Saved(edit));
    }

    // --- undo ---

    [Fact]
    public void ARunOfBackspaces_IsOneStep()
    {
        EditSystem edit = With("hello world\n");
        edit.Press(End);
        for (int i = 0; i < 5; i++)
        {
            edit.Press(KeyMap.Backspace);
        }
        edit.Press(Home).Press(Delete).Press(Delete);
        edit.Press('Z', ctrl: true);
        Assert.StartsWith("\u2502hello  ", edit.Rows[2]);
        edit.Press('Z', ctrl: true);
        Assert.StartsWith("\u2502hello world ", edit.Rows[2]);
        Assert.DoesNotContain("Modified", edit.Screen);
    }

    [Fact]
    public void Undo_PutsTheCursorBackWhereItWas()
    {
        EditSystem edit = With("hello world\nsecond\n");
        edit.Press(End).Press(KeyMap.Backspace).Press('Z', ctrl: true).Type("!");
        edit.Press(Left).Press(Left).Press('Y', ctrl: true).Press('Z', ctrl: true).Type("?");
        Assert.Equal("hello worl?d!\nsecond\n", Saved(edit));
    }

    /// <summary>Whatever is done to a text, undoing all of it gives the old text, and redoing all of it the new one.</summary>
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void UndoAndRedo_LeadAllTheWayBackAndForth(int seed)
    {
        string original = string.Concat(Enumerable.Range(1, 60).Select(i => $"    line {i} {{ of (the) text\n"));
        EditSystem edit = EditSystem.Start(@"C:\T\R.C", (@"C:\T\R.C", original));
        Random random = new(seed);
        int[] moves = [Left, Right, 38, Down, Home, End, 33, 34];
        for (int step = 0; step < 250; step++)
        {
            bool shift = random.Next(3) == 0;
            switch (random.Next(9))
            {
                case 0 or 1 or 2:
                    edit.Session.Press(moves[random.Next(moves.Length)], shift: shift, ctrl: random.Next(4) == 0);
                    break;
                case 3 or 4:
                    edit.Session.Type("ab }\n{ "[random.Next(7)].ToString());
                    break;
                case 5:
                    edit.Session.Press(random.Next(2) == 0 ? KeyMap.Backspace : Delete, ctrl: random.Next(3) == 0);
                    break;
                case 6:
                    edit.Session.Press("XCVYT"[random.Next(5)], ctrl: true);
                    break;
                case 7:
                    edit.Session.Press(KeyMap.Tab, shift: shift);
                    break;
                default:
                    edit.Session.Press(random.Next(3) == 0 ? 45 : 'Z', ctrl: random.Next(3) != 0, shift: random.Next(3) == 0);
                    break;
            }
        }
        string changed = Saved(edit, @"C:\T\R.C");
        for (int i = 0; i < 250; i++)
        {
            edit.Session.Press('Z', ctrl: true);
        }
        edit.Settle();
        Assert.Equal(original, Saved(edit, @"C:\T\R.C"));
        for (int i = 0; i < 250; i++)
        {
            edit.Session.Press('Z', ctrl: true, shift: true);
        }
        edit.Settle();
        Assert.Equal(changed, Saved(edit, @"C:\T\R.C"));
    }

    /// <summary>
    /// Doing a big deletion again needs memory for taking it back. Without that memory the older steps, which
    /// belong to a text that cannot come back, must not be applied to what is left.
    /// </summary>
    [Fact]
    public void RedoWithoutMemory_DoesNotLeaveStepsThatFitAnotherText()
    {
        AssemblyOutput hog = EditSystem.BuildWith("""
            #include <dos.h>
            int main(void) {
                struct meminfo info;
                dos_sleep(20000);
                for (;;) {
                    dos_meminfo(&info);
                    if (info.free < 30000 || info.largest < 6000) break;
                    dos_alloc(info.largest - 5000);
                }
                for (;;) dos_sleep(1000);
            }
            """);
        string text = string.Concat(Enumerable.Range(1, 4000).Select(i => $"line number {i}\n"));
        EditSystem edit = EditSystem.Start("", volume => SystemBuilder.InstallProgram(volume, @"C:\BIN\HOG.EXE", hog), (@"C:\T\M.TXT", text));
        edit.Press('X', alt: true);
        edit.Session.Type("HOG &\nEDIT C:\\T\\M.TXT\n");
        edit.Expect("line number 1 ");
        edit.Press(End, ctrl: true).Type("tail");
        edit.Press('A', ctrl: true).Press(Delete).Type("new");
        edit.Press('Z', ctrl: true).Press('Z', ctrl: true);
        edit.Expect("line number 4000");
        edit.Session.RunFor(150_000_000);                           // the memory goes
        edit.Press('Z', ctrl: true, shift: true);
        Assert.Contains("Ln 1 Col 1", edit.Screen);
        edit.Press('Z', ctrl: true);
        Assert.Contains("There is nothing to take back.", edit.Screen);
        edit.Press('Z', ctrl: true, shift: true);
        Assert.Equal("new", Saved(edit, @"C:\T\M.TXT"));
    }

    // --- names and disks ---

    [Theory]
    [InlineData(@"C:\T\A_VERY_LONG_NAME.TXT")]
    [InlineData(@"C:\T\WHAT,EVER.TXT")]
    [InlineData(@"C:\T\NUL")]
    [InlineData(@"C:\T\com1")]
    public void ANameThatCannotBe_IsRefusedBeforeAnythingIsWritten(string name)
    {
        EditSystem edit = With("text\n");
        edit.Press('F', alt: true).Type("a").Type(name + "\n");
        Assert.Contains("is not a name for a file", edit.Screen);
        edit.Press(KeyMap.Escape);
        Assert.Contains("Save as", edit.Screen);                    // another try, without typing all of it again
        edit.Press(End).Press(KeyMap.Escape);
        Assert.Contains(" A.TXT ", edit.Rows[1]);
        Assert.Equal(["A.TXT"], edit.CheckedVolume().List(@"C:\T").Select(entry => entry.Name));
    }

    [Theory]
    [InlineData(@"C:\T\*.TXT")]
    [InlineData(@"C:\T\A_VERY_LONG_NAME.TXT")]
    public void TheCommandLine_RefusesNamesThatCannotBe(string name)
    {
        EditSystem edit = EditSystem.Start(name);
        Assert.Contains("is not a name for a file", edit.Screen);
        edit.Press(KeyMap.Enter);
        Assert.Contains(" Untitled ", edit.Rows[1]);
    }

    [Fact]
    public void ADevice_IsNotAText()
    {
        EditSystem edit = EditSystem.Start("CON");
        Assert.Contains("CON", edit.Screen);
        Assert.Contains("Problem", edit.Screen);
        edit.Press(KeyMap.Enter).Type("alive");
        Assert.StartsWith("\u2502alive", edit.Rows[2]);
    }

    [Fact]
    public void AFolderChosenInTheList_OpensWithTheOkButtonToo()
    {
        EditSystem edit = EditSystem.Start("", (@"C:\T\DEEP\X.C", "x\n"), (@"C:\T\Y.C", "y\n"));
        edit.Press('O', ctrl: true).Type("C:\\T\\*.*\n");
        EditorTests.Click(edit, "DEEP\\");
        EditorTests.Click(edit, "< OK >");
        Assert.Contains(@"In C:\T\DEEP\ ", edit.Screen);
        EditorTests.Click(edit, "..");
        edit.Press('N', alt: true).Type("Y.C\n");                    // the name counts again
        Assert.Contains("There is no such file.", edit.Screen);
    }

    [Fact]
    public void ALineNumber_MayComeBeforeTheName()
    {
        EditSystem edit = EditSystem.Start($"+3 {File}", (File, "a\nb\nc\nd\n"));
        Assert.Contains("Ln 3 Col 1", edit.Screen);
    }

    [Fact]
    public void SavingOverTheFileInTheOtherWindow_IsRefused()
    {
        EditSystem edit = EditSystem.Start($"{File} {Second}", (File, "alpha\n"), (Second, "beta\n"));
        edit.Type("X").Press('F', alt: true).Type("a").Type(Second + "\n");
        Assert.Contains("open in the other window", edit.Screen);
        edit.Press(KeyMap.Enter);
        Assert.Contains("* A.TXT", edit.Rows[1]);
        Assert.Equal("beta\n", edit.CheckedVolume().ReadText(Second));
    }

    [Fact]
    public void AFullDisk_KeepsTheOldFile_AndLeavesNoPieces()
    {
        EditSystem edit = EditSystem.Start(File, volume => volume.WriteFile(@"C:\FILL.DAT", new short[(volume.FreeSectors - 4) * 729]),
            (File, "old text\n"));
        edit.Type(string.Concat(Enumerable.Repeat("new words in a new line\n", 9)));
        for (int i = 0; i < 6; i++)
        {
            edit.Press('A', ctrl: true).Press('C', ctrl: true).Press('V', ctrl: true).Press('V', ctrl: true);
        }
        edit.Press(F(2));
        Assert.Contains("The disk is full.", edit.Screen);
        edit.Press(KeyMap.Enter);
        Assert.Contains("* A.TXT", edit.Rows[1]);
        Assert.Equal("old text\n", edit.CheckedVolume().ReadText(File));
        edit.Press('F', alt: true).Type("p").Press(KeyMap.Enter);
        edit.Expect("The disk is full.");
        edit.Press(KeyMap.Enter);
        Assert.Equal(["A.TXT"], edit.CheckedVolume().List(@"C:\T").Select(entry => entry.Name));
    }

    /// <summary>The name of the file and that of the new text can be in different sectors of the folder.</summary>
    [Fact]
    public void Saving_SurvivesAPowerCutAtAnyMoment()
    {
        RecordingDisk? recorder = null;
        EditSystem edit = EditSystem.Start(File, volume =>
        {
            for (int i = 0; i < 26; i++)
            {
                volume.WriteText($@"C:\T\{i}", "");
            }
        }, disk => recorder = new RecordingDisk(disk), (File, "old text\n"));
        edit.Type("new ").Press(F(2));
        Assert.Equal("new old text\n", edit.CheckedVolume().ReadText(File));
        recorder!.AfterEachWrite((volume, story) =>
        {
            Assert.True(volume.Exists(File), $"{story}: the file is gone");
            Assert.Contains(volume.ReadText(File), (string[])["old text\n", "new old text\n"]);
        });
    }

    [Fact]
    public void PrintingOverAFile_ThatTheDiskHasNoRoomFor_KeepsIt()
    {
        EditSystem edit = EditSystem.Start(File, volume => volume.WriteFile(@"C:\FILL.DAT", new short[(volume.FreeSectors - 1) * 729]),
            (File, string.Concat(Enumerable.Repeat("some words in a line\n", 90))), (@"C:\T\A.PRN", "old pages\n"));
        edit.Press('F', alt: true).Type("p").Press(KeyMap.Enter);
        edit.Expect("already");
        edit.Press('Y', alt: true);
        edit.Expect("The disk is full.");
        edit.Press(KeyMap.Enter);
        Assert.Equal("old pages\n", edit.CheckedVolume().ReadText(@"C:\T\A.PRN"));
    }

    [Fact]
    public void Printing_EndsWithTheLastLine()
    {
        EditSystem edit = With("one\ntwo\n");
        edit.Press('F', alt: true).Type("p").Press('P', alt: true).Press(KeyMap.Enter);
        Assert.Equal("    1  one\n    2  two\n", edit.CheckedVolume().ReadText(@"C:\T\A.PRN"));
    }

    // --- windows ---

    [Fact]
    public void TheBorderBetweenTwoWindows_CanBeMoved()
    {
        EditSystem edit = EditSystem.Start($"{File} {Second}", (File, "alpha\n"), (Second, "beta\n"));
        int Border()
        {
            return Array.FindIndex(edit.Rows, row => row.Contains(" B.TXT "));
        }
        int before = Border();
        edit.Press(Plus, '=', alt: true).Press(Plus, '=', alt: true);
        Assert.Equal(before + 2, Border());
        Assert.StartsWith("\u2502beta", edit.Rows[before + 3]);
        edit.Press(F(6)).Press(Minus, '-', alt: true);              // the lower window gets smaller
        Assert.Equal(before + 3, Border());
        Mouse(edit, 30, before + 3, true);
        Mouse(edit, 30, 7, true);
        Mouse(edit, 30, 7, false);
        Assert.Equal(7, Border());
        Assert.StartsWith("\u2502beta", edit.Rows[8]);
        Mouse(edit, 30, 7, true);
        Mouse(edit, 30, 0, true);
        Mouse(edit, 30, 0, false);
        Assert.Contains(" A.TXT ", edit.Rows[1]);                   // no window ever disappears
        Assert.StartsWith("\u2502alpha", edit.Rows[2]);
        edit.Press(End, ctrl: true).Type("end");
        Assert.Equal("beta\nend", Saved(edit, Second));
    }

    [Fact]
    public void Help_LeavesTheHintsBelowItReadable()
    {
        EditSystem edit = With("x\n");
        int Attribute(int column)
        {
            return edit.Session.Computer.Memory.ReadTryte(1594323 + HeadlessSession.TextPages + (2 * ((24 * 80) + column)) + 1);
        }
        int bar = Attribute(79);
        edit.Press(F(1));
        Assert.Contains("Esc close", edit.Rows[24]);
        Assert.All(Enumerable.Range(0, 80), column => Assert.Equal(bar, Attribute(column)));
    }

    [Fact]
    public void AMenuLineThatCannotBeUsed_LooksItWhenChosen()
    {
        EditSystem edit = With("x\n");
        int Attribute()
        {
            return edit.Session.Computer.Memory.ReadTryte(1594323 + HeadlessSession.TextPages + (2 * ((2 * 80) + 16)) + 1);
        }
        edit.Press('E', alt: true);
        int off = Attribute();
        edit.Press(KeyMap.Escape).Type("y").Press('E', alt: true);
        Assert.NotEqual(off, Attribute());
    }
}
