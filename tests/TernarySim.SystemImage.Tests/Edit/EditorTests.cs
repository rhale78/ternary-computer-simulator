using TernarySim.Storage;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Edit;

/// <summary>EDIT as a user sees it: keys go in, the screen and the disk are looked at.</summary>
public sealed class EditorTests
{
    private const int PageDown = 34;
    private const int End = 35;
    private const int Home = 36;
    private const int Left = 37;
    private const int Up = 38;
    private const int Right = 39;
    private const int Down = 40;
    private const int Insert = 45;
    private const int Delete = 46;
    private const string File = @"C:\T\A.TXT";

    private static int F(int number)
    {
        return KeyMap.F1 + number - 1;
    }

    private static EditSystem With(string text)
    {
        return EditSystem.Start(File, (File, text));
    }

    /// <summary>Saves with F2 and returns what is on the disk.</summary>
    private static string Saved(EditSystem edit, string path = File)
    {
        edit.Press(F(2));
        return edit.CheckedVolume().ReadText(path);
    }

    [Fact]
    public void Compiles_WithoutWarnings()
    {
        Assert.Equal("", string.Join('\n', EditSystem.EditorProgram.Diagnostics));
    }

    [Fact]
    public void Start_ShowsMenusTextAndStatus()
    {
        EditSystem edit = EditSystem.Start(@"C:\T\HELLO.C", (@"C:\T\HELLO.C", "int main(void)\n{\n    return 0;\n}\n"));
        string[] rows = edit.Rows;
        Assert.Contains("File   Edit   Search   View   Run   Options   Help", rows[0]);
        Assert.Contains(" HELLO.C ", rows[1]);
        Assert.StartsWith("\u2502int main(void)", rows[2]);
        Assert.StartsWith("\u2502    return 0;", rows[4]);
        Assert.Contains("Ln 1 Col 1", rows[24]);
        Assert.Contains("F5 Run", rows[24]);
    }

    [Fact]
    public void CommandLine_TakesALineNumberAndASecondFile()
    {
        string text = string.Concat(Enumerable.Range(1, 200).Select(i => $"line {i}\n"));
        EditSystem edit = EditSystem.Start(@"C:\T\A.TXT +120 C:\T\B.TXT", (File, text), (@"C:\T\B.TXT", "second\n"));
        Assert.Contains("line 120", edit.Screen);
        Assert.Contains("Ln 120 Col 1", edit.Screen);
        Assert.Contains(" B.TXT ", edit.Screen);
        Assert.Contains("\u2502second", edit.Screen);
    }

    [Fact]
    public void TypingAndSaving_WritesTheFile_AndExitLeaves()
    {
        EditSystem edit = EditSystem.Start(@"C:\T\NEW.TXT");
        Assert.Contains("This is a new file.", edit.Screen);
        edit.Type("first\nsecond");
        Assert.Contains("* NEW.TXT", edit.Screen);
        Assert.Contains("Modified", edit.Screen);
        Assert.Equal("first\nsecond", Saved(edit, @"C:\T\NEW.TXT"));
        Assert.DoesNotContain("Modified", edit.Screen);
        Assert.DoesNotContain(edit.CheckedVolume().List(@"C:\T"), entry => entry.Name.EndsWith(".$$$"));
        edit.Press('X', alt: true);
        edit.Expect(@"C:\>");
    }

    [Fact]
    public void Editing_KeysDoWhatDosUsersExpect()
    {
        EditSystem edit = With("alpha beta gamma\nsecond line\nthird\n");
        edit.Press(Right, ctrl: true).Type("X");                    // before beta
        edit.Press(End).Press(KeyMap.Backspace);
        edit.Press(Down).Press('Y', ctrl: true);                    // deletes "second line"
        edit.Press(Home, ctrl: true).Press(Delete);
        edit.Press(Insert).Type("LP").Press(Insert);                // overwrites
        edit.Press(End, ctrl: true).Type("end");
        edit.Press(Left, ctrl: true).Press('T', ctrl: true).Type("fin");
        Assert.Equal("LPha Xbeta gamm\nthird\nfin", Saved(edit));
    }

    [Fact]
    public void Selection_CutCopyPasteAndReplace()
    {
        EditSystem edit = With("one\ntwo\nthree\n");
        edit.Press(Down, shift: true).Press('X', ctrl: true);
        edit.Press(End, ctrl: true).Press('V', ctrl: true).Press('V', ctrl: true);
        edit.Press(Home, ctrl: true).Press(End, shift: true).Press(Insert, ctrl: true);
        edit.Press(Down).Press(Insert, shift: true);
        edit.Press(Home, ctrl: true).Press(End, shift: true).Type("2");
        Assert.Equal("2\nthrtwoee\none\none\n", Saved(edit));
    }

    [Fact]
    public void Undo_TakesBackOneWordAtATime_AndRedoBringsItBack()
    {
        EditSystem edit = With("");
        edit.Type("good morning world");
        edit.Press('Z', ctrl: true);
        Assert.StartsWith("\u2502good morning  ", edit.Rows[2]);
        edit.Press('Z', ctrl: true).Press('Z', ctrl: true);
        Assert.Equal("\u2502", edit.Rows[2].TrimEnd(' ', '\u2191'));
        Assert.DoesNotContain("Modified", edit.Screen);
        edit.Press('Z', shift: true, ctrl: true).Press('Z', shift: true, ctrl: true);
        Assert.StartsWith("\u2502good morning  ", edit.Rows[2]);
        edit.Press('Z', shift: true, ctrl: true).Press('Z', shift: true, ctrl: true);
        Assert.Equal("good morning world", Saved(edit));
        edit.Press('Z', ctrl: true);
        Assert.Contains("Modified", edit.Screen);
        edit.Press('Z', shift: true, ctrl: true);
        Assert.DoesNotContain("Modified", edit.Screen);
    }

    [Fact]
    public void AutoIndent_FollowsTheLineAboveAndTheBraces()
    {
        EditSystem edit = EditSystem.Start(@"C:\T\I.C");
        edit.Type("int main(void)\n{\nif (1) {\nputs(\"x\");\n}\nreturn 0;\n}\n");
        Assert.Equal("int main(void)\n{\n    if (1) {\n        puts(\"x\");\n    }\n    return 0;\n}\n", Saved(edit, @"C:\T\I.C"));
    }

    [Fact]
    public void Tab_IndentsAndUnindentsABlock()
    {
        EditSystem edit = With("a\nb\n\nc\n");
        for (int i = 0; i < 3; i++)
        {
            edit.Press(Down, shift: true);
        }
        edit.Press(KeyMap.Tab).Press(KeyMap.Tab).Press(KeyMap.Tab, shift: true);
        Assert.Equal("    a\n    b\n\nc\n", Saved(edit));
        edit.Press('Z', ctrl: true).Press('Z', ctrl: true).Press('Z', ctrl: true);
        Assert.Equal("a\nb\n\nc\n", Saved(edit));
    }

    [Fact]
    public void Find_WrapsAround_AndHonoursCaseAndWords()
    {
        EditSystem edit = With("Counter\ncount\ncounting COUNT\n");
        edit.Press('F', ctrl: true).Type("count\n");
        Assert.Contains("Ln 1 Col 6", edit.Screen);                 // the end of the selected text
        edit.Press(F(3));
        Assert.Contains("Ln 2 Col 6", edit.Screen);
        edit.Press('F', ctrl: true).Press('W', alt: true).Press('M', alt: true).Press(KeyMap.Enter);
        Assert.Contains("Ln 2 Col 6", edit.Screen);                 // the only whole word in lower case
        edit.Press(F(3));
        Assert.Contains("Ln 2 Col 6", edit.Screen);
        edit.Press('F', ctrl: true).Type("nothere\n");
        Assert.Contains("\"nothere\" was not found.", edit.Screen);
    }

    [Fact]
    public void ChangeAll_CountsAndIsOneStepToUndo()
    {
        EditSystem edit = With("cat dog cat\ncat\nconcat\n");
        edit.Press('S', alt: true).Type("c").Type("cat").Press(KeyMap.Tab).Type("mouse").Press('C', alt: true);
        Assert.Contains("4 changes were made.", edit.Screen);
        Assert.Equal("mouse dog mouse\nmouse\nconmouse\n", Saved(edit));
        edit.Press('Z', ctrl: true);
        Assert.Equal("cat dog cat\ncat\nconcat\n", Saved(edit));
    }

    [Fact]
    public void ChangeWithQuestions_AsksForEach()
    {
        EditSystem edit = With("aa bb aa bb aa\n");
        edit.Press('S', alt: true).Type("c").Type("aa").Press(KeyMap.Tab).Type("c").Press('A', alt: true);
        Assert.Contains("Change this one?", edit.Screen);
        edit.Type("y").Type("n").Type("y");
        Assert.Contains("2 changes were made.", edit.Screen);
        Assert.Equal("c bb aa bb c\n", Saved(edit));
    }

    [Fact]
    public void LongLines_ScrollSideways_AndStopAtAThousand()
    {
        EditSystem edit = With(new string('x', 998) + "\nshort\n");
        edit.Press(End);
        Assert.Contains("Col 999", edit.Screen);
        Assert.DoesNotContain("short", edit.Screen);
        edit.Type("abcd");
        Assert.Contains("A line can hold 1,000 characters.", edit.Screen);
        edit.Press(Home);
        Assert.Contains("\u2502short", edit.Screen);
        Assert.Equal(new string('x', 998) + "ab\nshort\n", Saved(edit));
    }

    [Fact]
    public void LinesThatAreTooLong_AreCut_AndThatIsSaid()
    {
        EditSystem edit = With("a\n" + new string('y', 2500) + "\nb\n");
        Assert.Contains("longer than 1,000", edit.Screen);
        edit.Press(KeyMap.Enter);
        Assert.Contains("Modified", edit.Screen);
        Assert.Equal($"a\n{new string('y', 1000)}\n{new string('y', 1000)}\n{new string('y', 500)}\nb\n", Saved(edit));
    }

    [Fact]
    public void ALargeFileWithCrLf_LosesNothing()
    {
        string text = string.Concat(Enumerable.Range(1, 400).Select(i => $"line {i} of a file from another system\r\n"));
        EditSystem edit = With(text);
        edit.Press(End, ctrl: true);
        Assert.Contains("Ln 401 Col 1", edit.Screen);
        edit.Type("x").Press(KeyMap.Backspace).Type("\n");
        Assert.Equal(text + "\r\n", Saved(edit));
    }

    [Fact]
    public void TabCharacters_AreShownAsColumnsAndKept()
    {
        EditSystem edit = With("a\tb\n\tc\n");
        Assert.StartsWith("\u2502a   b", edit.Rows[2]);
        Assert.StartsWith("\u2502    c", edit.Rows[3]);
        edit.Press(End);
        Assert.Contains("Col 6", edit.Screen);
        edit.Type("!");
        Assert.Equal("a\tb!\n\tc\n", Saved(edit));
    }

    [Fact]
    public void CrLf_IsHiddenAndWrittenBack()
    {
        EditSystem edit = With("one\r\ntwo\r\n");
        Assert.Contains("CR LF", edit.Screen);
        Assert.Contains("\u2502one  ", edit.Screen);
        edit.Press(End).Type("\nmore");
        Assert.Equal("one\r\nmore\r\ntwo\r\n", Saved(edit));
    }

    [Fact]
    public void ReadOnlyFiles_WarnAndAskBeforeWriting()
    {
        EditSystem edit = EditSystem.Start(File, volume => volume.SetAttributes(File, 3), (File, "keep\n"));
        Assert.Contains("write-protected", edit.Screen);
        edit.Press(KeyMap.Enter);
        Assert.Contains("(read-only)", edit.Screen);
        edit.Type("x").Press(F(2));
        Assert.Contains("Write to it all the same?", edit.Screen);
        edit.Press(KeyMap.Enter);                                   // No is the first button
        Assert.Equal("keep\n", edit.CheckedVolume().ReadText(File));
        edit.Press(F(2)).Type("y");
        Assert.Equal("xkeep\n", edit.CheckedVolume().ReadText(File));
        Assert.Equal(3, edit.CheckedVolume().List(@"C:\T").Single(entry => entry.Name == "A.TXT").Attributes);
    }

    [Fact]
    public void Exit_AsksAboutChanges()
    {
        EditSystem edit = With("old\n");
        edit.Type("x").Press('X', alt: true);
        Assert.Contains("Save them now?", edit.Screen);
        edit.Press(KeyMap.Escape);
        Assert.StartsWith("\u2502xold", edit.Rows[2]);
        edit.Press('X', alt: true).Type("n");
        edit.Expect(@"C:\>");
        Assert.Equal("old\n", edit.CheckedVolume().ReadText(File));
    }

    [Fact]
    public void SaveAs_AsksBeforeReplacing()
    {
        EditSystem edit = EditSystem.Start(File, (File, "text\n"), (@"C:\T\B.TXT", "other\n"));
        edit.Press('F', alt: true).Type("a").Type("B.TXT\n");
        Assert.Contains("exists already. Replace it?", edit.Screen);
        edit.Type("n");
        Assert.Equal("other\n", edit.CheckedVolume().ReadText(@"C:\T\B.TXT"));
        edit.Press('F', alt: true).Type("a").Type("SUB.TXT\n");
        Assert.Contains(" SUB.TXT ", edit.Screen);
        Assert.Equal("text\n", edit.CheckedVolume().ReadText(@"C:\T\SUB.TXT"));
    }

    [Fact]
    public void FileDialog_FiltersAndChangesFolders()
    {
        EditSystem edit = EditSystem.Start("", (@"C:\T\ONE.C", "1\n"), (@"C:\T\TWO.H", "2\n"), (@"C:\T\DEEP\X.C", "x\n"));
        edit.Press('O', ctrl: true).Type("C:\\T\\*.C\n");
        Assert.Contains(@"In C:\T\ ", edit.Screen);
        Assert.Contains("ONE.C", edit.Screen);
        Assert.DoesNotContain("TWO.H", edit.Screen);
        edit.Press('D', alt: true).Type("D").Press(KeyMap.Enter);
        Assert.Contains(@"In C:\T\DEEP\ ", edit.Screen);
        edit.Press('F', alt: true).Press(Down).Press(KeyMap.Enter);
        Assert.Contains(" X.C ", edit.Rows[1]);
        Assert.StartsWith("\u2502x", edit.Rows[2]);
    }

    [Fact]
    public void SplitView_ShowsChangesInBothWindows()
    {
        EditSystem edit = With("one\ntwo\nthree\n");
        edit.Press('V', alt: true).Type("s").Type("new ");
        Assert.Equal(2, edit.Rows.Count(row => row.StartsWith("\u2502new one")));
        edit.Press(F(6)).Press(Down).Type("\n");
        Assert.Equal(2, edit.Rows.Count(row => row.StartsWith("\u2502three")));
        Assert.Contains("Ln 3 Col 1", edit.Screen);
        edit.Press('V', alt: true).Type("s");
        Assert.Single(edit.Rows, row => row.StartsWith("\u2502three"));
        Assert.Equal("new one\n\ntwo\nthree\n", Saved(edit));
    }

    [Fact]
    public void Menus_OpenWithF10AndAlt_AndAreFollowedByHints()
    {
        EditSystem edit = With("x\n");
        edit.Press(F(10)).Press(Right).Press(Down);
        Assert.Contains("\u2502 Undo ", edit.Screen);
        Assert.Contains("Takes the last change back", edit.Screen);
        edit.Press(Right);
        Assert.Contains("Go to line...", edit.Screen);
        edit.Type("g").Type("1\n");
        Assert.Contains("Ln 1 Col 1", edit.Screen);
        Assert.StartsWith("\u2502x  ", edit.Rows[2]);
        edit.Session.Computer.Keyboard.Press(18, alt: true);        // tapping Alt alone
        edit.Session.RunFor(1_000_000);
        edit.Session.Computer.Keyboard.Release(18);
        edit.Session.RunFor(1_000_000);
        Assert.Contains("Choose a menu", edit.Screen);
        edit.Press(KeyMap.Escape);
        Assert.DoesNotContain("Choose a menu", edit.Screen);
    }

    [Fact]
    public void Colours_FollowTheLanguage_AndCommentsOverManyLines()
    {
        string text = "/* one\n   two */ int x = 42; // no\nchar *s = \"text\";\n";
        EditSystem edit = EditSystem.Start(@"C:\T\C.C", (@"C:\T\C.C", text));
        int Attribute(int column, int row)
        {
            return edit.Session.Computer.Memory.ReadTryte(1594323 + HeadlessSession.TextPages + (2 * ((row * 80) + column)) + 1);
        }
        int comment = Attribute(1, 2);
        Assert.Equal(comment, Attribute(4, 3));
        int type = Attribute(11, 3);
        int number = Attribute(19, 3);
        Assert.Equal(5, new HashSet<int> { comment, type, number, Attribute(15, 3), Attribute(12, 4) }.Count);
        Assert.Equal(comment, Attribute(24, 3));
        edit.Press(Delete);                                         // the comment is no comment any more
        Assert.NotEqual(comment, Attribute(4, 3));
        edit.Press('Z', ctrl: true);
        Assert.Equal(comment, Attribute(4, 3));
    }

    [Fact]
    public void Brackets_AreMatched()
    {
        EditSystem edit = EditSystem.Start(@"C:\T\B.C", (@"C:\T\B.C", "f(a[1], (b))\n{\n  x();\n}\n"));
        edit.Press(Right).Press(111, ctrl: true);
        Assert.Contains("Ln 1 Col 12", edit.Screen);
        edit.Press(Down).Press(Home).Press(111, ctrl: true);
        Assert.Contains("Ln 4 Col 1", edit.Screen);
    }

    [Fact]
    public void Mouse_PlacesTheCursorSelectsAndUsesMenus()
    {
        EditSystem edit = With("hello wide world\nsecond\n");
        void Mouse(int col, int row, bool down, int wheel = 0)
        {
            edit.Session.Computer.Mouse.Update(col, row, 0, 0, down ? 1 : 0, wheel);
            edit.Session.RunFor(400_000);
        }
        Mouse(4, 3, true);
        Mouse(4, 3, false);
        Assert.Contains("Ln 2 Col 4", edit.Screen);
        Mouse(1, 2, true);
        Mouse(7, 2, true);                                          // "hello " is selected
        Mouse(7, 2, false);
        edit.Press('X', ctrl: true);
        Assert.StartsWith("\u2502wide world", edit.Rows[2]);
        Mouse(8, 2, true);
        Mouse(8, 2, false);
        Mouse(8, 2, true);
        Mouse(8, 2, false);
        edit.Type("sea");
        Assert.StartsWith("\u2502wide sea", edit.Rows[2]);
        Mouse(3, 0, true);                                          // File
        Mouse(3, 0, false);
        Assert.Contains("Save As...", edit.Screen);
        Mouse(5, 4, true);                                          // Save
        Mouse(5, 4, false);
        Assert.Equal("wide sea\nsecond\n", edit.CheckedVolume().ReadText(File));
    }

    [Fact]
    public void Mouse_WorksInDialogs()
    {
        EditSystem edit = EditSystem.Start("", (@"C:\T\ONE.C", "1\n"), (@"C:\T\TWO.C", "two\n"));
        edit.Press('O', ctrl: true).Type("C:\\T\\*.C\n");
        Click(edit, "TWO.C");
        Click(edit, "< OK >");
        Assert.Contains(" TWO.C ", edit.Rows[1]);
        edit.Press('F', ctrl: true).Type("TWO");
        Click(edit, "Match upper");
        Assert.Contains("[X] Match upper", edit.Screen);
        Click(edit, "< Cancel >");
        Assert.StartsWith("\u2502two ", edit.Rows[2]);
    }

    [Fact]
    public void FileDialog_ChangesDrives()
    {
        EditSystem edit = EditSystem.Start("", (@"C:\T\ONE.C", "1\n"));
        edit.Press('O', ctrl: true).Type("C:\\T\\*.*\n");
        Assert.Contains("[C:]", edit.Screen);
        edit.Press('D', alt: true).Type("[").Press(KeyMap.Enter);
        Assert.Contains("In C:", edit.Screen);
        edit.Press(KeyMap.Escape);
        Assert.DoesNotContain("In C:", edit.Screen);
    }

    [Fact]
    public void Clipboard_IsSharedByTwoFiles()
    {
        EditSystem edit = EditSystem.Start(@"C:\T\A.TXT C:\T\B.TXT", (File, "from a\n"), (@"C:\T\B.TXT", "in b\n"));
        bool second = edit.Rows[24].Contains("Ln 1") && edit.Rows[1].Contains("A.TXT");
        Assert.True(second, edit.Screen);
        edit.Press(Down, shift: true).Press('C', ctrl: true).Press(F(6)).Press('V', ctrl: true).Press(F(2));
        Assert.Equal("from a\nin b\n", edit.CheckedVolume().ReadText(@"C:\T\B.TXT"));
        Assert.Equal("from a\n", edit.CheckedVolume().ReadText(File));
    }

    internal static void Click(EditSystem edit, string text, int times = 1)
    {
        string[] rows = edit.Rows;
        int row = Array.FindIndex(rows, r => r.Contains(text));
        Assert.True(row >= 0, $"no \"{text}\" on\n{edit.Screen}");
        int col = rows[row].IndexOf(text) + 1;
        for (int i = 0; i < times; i++)
        {
            edit.Session.Computer.Mouse.Update(col, row, 0, 0, 1);
            edit.Session.RunFor(400_000);
            edit.Session.Computer.Mouse.Update(col, row, 0, 0, 0);
            edit.Session.RunFor(400_000);
        }
        edit.Settle();
    }

    [Fact]
    public void WheelAndScrollBar_MoveTheText()
    {
        EditSystem edit = With(string.Concat(Enumerable.Range(1, 300).Select(i => $"line {i}\n")));
        edit.Session.Computer.Mouse.Update(20, 10, 0, 0, 0, 2);
        edit.Settle();
        Assert.StartsWith("\u2502line 7 ", edit.Rows[2]);
        edit.Session.Computer.Mouse.Update(79, 21, 0, 0, 1);        // below the slider: one page
        edit.Session.RunFor(400_000);
        edit.Session.Computer.Mouse.Update(79, 21, 0, 0, 0);
        edit.Settle();
        Assert.StartsWith("\u2502line 27 ", edit.Rows[2]);
    }

    [Fact]
    public void Options_AreRemembered()
    {
        EditSystem edit = With("a\n");
        edit.Press('O', alt: true).Type("t").Type("2\n");
        edit.Press(KeyMap.Tab);
        Assert.StartsWith("\u2502  a", edit.Rows[2]);
        edit.Press('O', alt: true).Type("c").Type("b\n");
        Assert.Contains("tab=2\nindent=1\ncolours=1\nscheme=1\n", edit.CheckedVolume().ReadText(@"C:\BIN\EDIT.INI"));
    }

    [Fact]
    public void ViewOptions_ShowsAllOfThemInOneDialog()
    {
        EditSystem edit = With("a\n");
        edit.Press('V', alt: true).Type("p");
        Assert.Contains("Tab width, 1 to 16:", edit.Screen);
        Assert.Contains("[x] Auto indent", edit.Screen, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Night blue", edit.Screen);
        edit.Type("8").Press('U', alt: true).Press('P', alt: true).Press(KeyMap.Enter);
        Assert.Contains("tab=8\nindent=0\ncolours=1\nscheme=2\n", edit.CheckedVolume().ReadText(@"C:\BIN\EDIT.INI"));
        edit.Press('V', alt: true).Type("p").Type("3").Press(KeyMap.Escape);
        edit.Press(KeyMap.Tab);
        Assert.StartsWith("\u2502        a", edit.Rows[2]);
    }

    [Fact]
    public void Help_FollowsLinksAndReturns()
    {
        EditSystem edit = With("x\n");
        edit.Press(F(1));
        Assert.Contains("Keys for editing", edit.Screen);
        edit.Press(KeyMap.Tab).Press(KeyMap.Enter);
        Assert.Contains("Ctrl+Left, Right", edit.Screen);
        edit.Press(PageDown).Press(PageDown);
        Assert.Contains("See also", edit.Screen);
        edit.Press(KeyMap.Backspace);
        Assert.Contains("WordStar keys", edit.Screen);
        edit.Press(KeyMap.Escape);
        Assert.StartsWith("\u2502x  ", edit.Rows[2]);
    }

    [Fact]
    public void HelpForAWord_LooksIntoTheHeaders()
    {
        EditSystem edit = EditSystem.Start(@"C:\T\W.C", (@"C:\T\W.C", "puts(1);\n"), (@"C:\LIB\STDIO.H", "int   puts(const char *s);\nint   fputs(const char *s);\n"));
        edit.Press(F(1), ctrl: true);
        Assert.Contains("STDIO.H   int   puts(const char *s);", edit.Screen);
        Assert.DoesNotContain("fputs", edit.Screen);
    }

    [Fact]
    public void WordStarKeys_Work()
    {
        EditSystem edit = With("one two three\nfour\n");
        edit.Press('K', ctrl: true).Type("b").Press(Right, ctrl: true).Press('K', ctrl: true).Type("k");
        edit.Press('K', ctrl: true).Type("y");
        Assert.StartsWith("\u2502two three", edit.Rows[2]);
        edit.Press(Right, ctrl: true).Press('Q', ctrl: true).Type("y");
        Assert.Equal("two \nfour\n", Saved(edit));
    }

    [Fact]
    public void PrintToFile_WritesPages()
    {
        EditSystem edit = With(string.Concat(Enumerable.Range(1, 70).Select(i => $"line {i}\n")));
        edit.Press('F', alt: true).Type("p").Press(KeyMap.Enter);
        string text = edit.CheckedVolume().ReadText(@"C:\T\A.PRN");
        Assert.StartsWith("A.TXT", text);
        Assert.Contains("   60  line 60\n\fA.TXT", text);
        Assert.Contains("Page 2", text);
    }

    [Fact]
    public void DriveH_WorksLikeDriveC()
    {
        string folder = Directory.CreateTempSubdirectory("ternary-edit").FullName;
        try
        {
            System.IO.File.WriteAllText(Path.Combine(folder, "NOTE.TXT"), "gr\u00FC\u00DFe \u03A9\n");
            using HostFolder host = new(folder);
            EditSystem edit = EditSystem.Boot(volume => SystemBuilder.InstallProgram(volume, @"C:\BIN\EDIT.EXE", EditSystem.EditorProgram), host);
            edit.Session.Type("EDIT H:\\NOTE.TXT\n");
            edit.Expect("gr\u00FC\u00DFe \u03A9");
            edit.Press(End).Type("!").Press(F(2));
            Assert.Contains("Saved.", edit.Screen);
            Assert.Equal("gr\u00FC\u00DFe \u03A9!\n", System.IO.File.ReadAllText(Path.Combine(folder, "NOTE.TXT")));
            Assert.Single(Directory.GetFiles(folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// The editor paints only what it believes has changed. After any keys the screen must be the same as after
    /// painting everything again, which switching an option twice does.
    /// </summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(5, true)]
    public void PartialPainting_IsAsGoodAsPaintingEverything(int seed, bool split)
    {
        string source = System.IO.File.ReadAllText(EditSystem.EditSources().First(path => path.EndsWith("document.c"))).Replace("\r\n", "\n");
        EditSystem edit = EditSystem.Start(@"C:\T\R.C", (@"C:\T\R.C", source[..9000]));
        if (split)
        {
            edit.Press('V', alt: true).Type("s");
        }
        Random random = new(seed);
        int[] moves = [Left, Right, Up, Down, Home, End, 33, PageDown];
        string typed = "ab {}()/* */\"'\n\n\n ;";
        List<string> history = [];
        for (int step = 1; step <= 400; step++)
        {
            bool shift = random.Next(3) == 0;
            bool ctrl = random.Next(4) == 0;
            int what = random.Next(20);
            if (what < 9)
            {
                int code = moves[random.Next(moves.Length)];
                edit.Session.Press(code, shift: shift, ctrl: ctrl);
                history.Add($"{code}{(shift ? "s" : "")}{(ctrl ? "c" : "")}");
            }
            else if (what < 14)
            {
                char c = typed[random.Next(typed.Length)];
                edit.Session.Type($"{c}");
                history.Add($"'{c}'");
            }
            else
            {
                (int Code, bool Shift, bool Ctrl) key = random.Next(14) switch
                {
                    0 => (KeyMap.Backspace, false, false),
                    1 => (Delete, false, false),
                    2 => ('Y', false, true),
                    3 or 4 => ('Z', false, true),
                    5 => ('Z', true, true),
                    6 => ('X', false, true),
                    7 => ('C', false, true),
                    8 => ('V', false, true),
                    9 => (KeyMap.Tab, false, false),
                    10 => (KeyMap.Tab, true, false),
                    11 => (F(6), false, false),
                    12 => (108, false, false),                      // the border goes up and down
                    _ => (109, false, false),
                };
                edit.Session.Press(key.Code, '\0', key.Shift, key.Ctrl, alt: key.Code is 108 or 109);
                history.Add($"{key}");
            }
            if (step % 8 != 0)
            {
                continue;
            }
            edit.Settle();
            edit.Session.RunFor(2_000_000);                         // 2026-12-26: a whole page takes up to 975,000 cycles, and Settle waits 1,000,000
            short[] partly = Page();
            edit.Press('O', alt: true).Type("a").Press('O', alt: true).Type("a");
            short[] complete = Page();
            for (int i = 0; i < 24 * 160; i++)                      // the last row may lose its message
            {
                Assert.True(partly[i] == complete[i], $"step {step}, row {i / 160} column {i % 160 / 2}: {string.Join(' ', history.TakeLast(8))}\n{edit.Screen}");
            }
        }

        short[] Page()
        {
            return edit.Session.Computer.Memory.Vram.AsSpan(88573 + HeadlessSession.TextPages, 4000).ToArray();
        }
    }
}
