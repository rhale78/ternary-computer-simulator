using System.Text.RegularExpressions;
using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Basic;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Edit;

/// <summary>
/// EDIT together with the real BASIC.EXE: the colours of a .BAS file, F5 and F7 on it, and EDIT when the prompt of
/// BASIC has started it.
/// </summary>
public sealed class BasicInEditTests
{
    private const int End = 35;
    private const int Right = 39;
    private const string Source = @"C:\T\P.BAS";

    private static readonly Lazy<AssemblyOutput> BasicProgram = new(() => BasicSystem.BuildProgram(Path.Combine("bin", "basic")));

    private static int F(int number)
    {
        return KeyMap.F1 + number - 1;
    }

    private static EditSystem Start(string arguments, params (string Path, string Text)[] files)
    {
        return EditSystem.Start(arguments, volume => SystemBuilder.InstallProgram(volume, @"C:\BIN\BASIC.EXE", BasicProgram.Value), files);
    }

    /// <summary>The colour of a piece of a line on the screen. All of its characters must have the same one.</summary>
    private static int Colour(EditSystem edit, string line, string piece)
    {
        return Colour(edit, line, line.IndexOf(piece, StringComparison.Ordinal), piece.Length);
    }

    private static int Colour(EditSystem edit, string line, int start, int length)
    {
        int row = Array.FindIndex(edit.Rows, r => r.Contains(line, StringComparison.Ordinal));
        Assert.True(row >= 0, $"'{line}' is not on the screen:\n{edit.Screen}");
        int column = edit.Rows[row].IndexOf(line, StringComparison.Ordinal) + start;
        int[] colours = [.. Enumerable.Range(column, length)
            .Select(c => (int)edit.Session.Computer.Memory.ReadTryte(1594323 + HeadlessSession.TextPages + (2 * ((row * 80) + c)) + 1)).Distinct()];
        Assert.True(colours.Length == 1, $"'{line.Substring(start, length)}' in '{line}' has {colours.Length} colours");
        return colours[0];
    }

    [Fact]
    public void Colours_AreInTheSameClassesAsThoseOfC()
    {
        const string C = "for name 42 \"text\" int /* no */";
        const string Loop = "10 for i = 1.5E-3 to len(b$): print \"rem 'x\"; to%  ' for 1";
        const string Remark = "x = &5 : Rem print 5";
        const string Data = "again: data 0t+0-, 0x1F, &HAF&, &t+0-, .5, print: goto again";
        EditSystem edit = Start(@"C:\T\P.BAS C:\T\P.C", (Source, $"{Loop}\n{Remark}\n{Data}\n"), (@"C:\T\P.C", C + "\n#define X\n"));
        int keyword = Colour(edit, C, "for");
        int plain = Colour(edit, C, "name");
        int number = Colour(edit, C, "42");
        int text = Colour(edit, C, "\"text\"");
        int type = Colour(edit, C, "int");
        int comment = Colour(edit, C, "/* no */");
        Assert.Equal(6, new HashSet<int> { keyword, plain, number, text, type, comment }.Count);

        Assert.Equal(number, Colour(edit, Loop, "10"));
        Assert.Equal(keyword, Colour(edit, Loop, "for"));
        Assert.Equal(plain, Colour(edit, Loop, "i"));
        Assert.Equal(number, Colour(edit, Loop, "1.5E-3"));
        Assert.Equal(keyword, Colour(edit, Loop, "to"));
        Assert.Equal(type, Colour(edit, Loop, "len"));
        Assert.Equal(plain, Colour(edit, Loop, "b$"));
        Assert.Equal(keyword, Colour(edit, Loop, "print"));
        Assert.Equal(text, Colour(edit, Loop, "\"rem 'x\""));
        Assert.Equal(plain, Colour(edit, Loop, "to%"));             // the % makes it a variable, as in BASIC itself
        Assert.Equal(comment, Colour(edit, Loop, "' for 1"));
        Assert.Equal(comment, Colour(edit, Remark, "Rem print 5"));
        Assert.Equal(number, Colour(edit, Data, "0t+0-"));
        Assert.Equal(number, Colour(edit, Data, "0x1F"));
        Assert.Equal(number, Colour(edit, Data, "&HAF&"));
        Assert.Equal(number, Colour(edit, Data, "&t+0-"));
        Assert.Equal(number, Colour(edit, Data, ".5"));
        Assert.Equal(plain, Colour(edit, Data, "print"));           // behind DATA it is only a text
        Assert.Equal(keyword, Colour(edit, Data, "goto"));
        Assert.Equal(Colour(edit, "#define X", "#define"), Colour(edit, Data, "again:"));
    }

    /// <summary>The words come from the tables of BASIC itself, so a new one there must be added to EDIT, too.</summary>
    [Fact]
    public void EveryWordOfBasic_HasItsColour_AndNoOther()
    {
        string bin = Path.Combine(LibraryHost.OsFolder, "bin");
        string table = Regex.Match(File.ReadAllText(Path.Combine(bin, "basic", "token.c")), @"keys\[\] = \{(.*?)\};", RegexOptions.Singleline).Groups[1].Value;
        string[] words = [.. Regex.Matches(table, "\"([A-Z]+)\"").Select(m => m.Groups[1].Value)];
        string[] functions = [.. new[] { "function.c", "math.c" }.SelectMany(file =>
            Regex.Matches(File.ReadAllText(Path.Combine(bin, "basic", file)), "\\{ \"([A-Z0-9]+\\$?)\", \"").Select(m => m.Groups[1].Value))];
        Assert.True(words.Length > 70 && functions.Length > 40, $"{words.Length} words and {functions.Length} functions");

        List<string> lines = [];
        foreach (string[] list in new[] { words.Where(w => w != "REM").ToArray(), functions })
        {
            // Statements, or DATA would swallow the next word. As many in a line as fit into the window, so that all lines are to be seen.
            string line = list[0];
            foreach (string word in list[1..])
            {
                if (line.Length + word.Length > 74)
                {
                    lines.Add(line);
                    line = word;
                }
                else
                {
                    line += ": " + word;
                }
            }
            lines.Add(line);
        }
        EditSystem edit = Start(Source, (Source, string.Join('\n', lines) + "\n"));
        int keyword = Colour(edit, lines[0], "AND");
        int function = Colour(edit, lines[^1], "TIMER");
        Assert.NotEqual(keyword, function);
        foreach (string line in lines)
        {
            int start = 0;
            foreach (string word in line.Split(": "))
            {
                Assert.True(Colour(edit, line, start, word.Length) == (words.Contains(word) ? keyword : function), word);
                start += word.Length + 2;
            }
        }

        string syntax = File.ReadAllText(Path.Combine(bin, "edit", "syntax.c"));
        string[] known = [.. new[] { "bas_words", "bas_functions" }.SelectMany(name =>
            Regex.Matches(Regex.Match(syntax, name + @"\[\] =(.*?);", RegexOptions.Singleline).Groups[1].Value, @"[A-Z0-9]+\$?").Select(m => m.Value))];
        Assert.Equal(words.Concat(functions).Order(StringComparer.Ordinal), known.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void F5_GoesToTheMistake_AndRunsTheRepairedProgram()
    {
        EditSystem edit = Start(Source);
        edit.Type("PRINT \"one\"\n  PRNT \"two\"\nPRINT \"three\"").Press(F(5));
        edit.Expect("1 message");
        edit.Settle();
        Assert.Contains("P.BAS(2): error: I do not know the statement PRNT", edit.Screen);
        edit.Press(F(4));
        Assert.Contains("Ln 2 Col 3", edit.Screen);
        Assert.Contains("I do not know the statement PRNT", edit.Rows[24]);

        edit.Press('T', ctrl: true).Type("PRINT ").Press(F(5));
        edit.Expect("P.BAS has ended with code 0. Press any key to return to EDIT.");
        Assert.StartsWith("one\ntwo\nthree\n", edit.Screen);
        edit.Press(32);
        Assert.StartsWith("\u2502PRINT \"one\" ", edit.Rows[2]);
        Assert.DoesNotContain("1 message", edit.Screen);
        edit.Press(F(4));                                           // no mistakes: the output screen
        Assert.StartsWith("one\ntwo\nthree\n", edit.Screen);
        edit.Press(32).Press('C', ctrl: true).Type("!");            // Ctrl+C is a key of EDIT, as before
        Assert.Contains("PRINT !\"two\"", edit.Screen);
        TfsVolume volume = edit.CheckedVolume();
        Assert.Equal("PRINT \"one\"\n  PRINT \"two\"\n  PRINT \"three\"", volume.ReadText(Source));
        Assert.Equal(["P.BAS"], volume.List(@"C:\T").Select(entry => entry.Name));
    }

    /// <summary>BASIC sorts the lines by their numbers, but EDIT needs the place in the text.</summary>
    [Fact]
    public void AMistakeInALineOutOfOrder_IsFoundWhereItStands()
    {
        EditSystem edit = Start(Source, (Source, "10 PRINT 1\n30 PRINT 3\n20 PRNT 2\n"));
        edit.Press(F(7));
        edit.Expect("1 message");
        edit.Press(F(4));
        Assert.Contains("Ln 3 Col 1", edit.Screen);
        Assert.Contains("P.BAS(3): error: I do not know the statement PRNT", edit.Screen);
    }

    [Fact]
    public void F7_OnlyLooksForMistakes()
    {
        EditSystem edit = Start(Source, (Source, "OPEN \"C:\\T\\MADE.TXT\" FOR OUTPUT AS #1\nPRINT \"never\"\nIF 1 THEN\n"));
        edit.Press(F(7));
        edit.Expect("1 message");
        edit.Press(KeyMap.Enter);
        Assert.Contains("Ln 3 Col 1", edit.Screen);
        edit.Press(End).Type(" PRINT 2").Press(F(7));
        edit.Expect("BASIC has found no mistakes.");
        Assert.DoesNotContain("1 message", edit.Screen);
        edit.Press(F(4));
        Assert.Contains("No program has run yet", edit.Screen);
        TfsVolume volume = edit.CheckedVolume();
        Assert.EndsWith("IF 1 THEN PRINT 2\n", volume.ReadText(Source));
        Assert.False(volume.Exists(@"C:\T\MADE.TXT"));
    }

    [Fact]
    public void CtrlF5_RunsAtOnce_AndAMistakeWhileRunningIsOnTheScreen()
    {
        EditSystem edit = Start(Source, (Source, "a = 0\nPRINT \"before\"\nPRINT 1 / a\n"));
        edit.Press(F(5), ctrl: true);
        edit.Expect("P.BAS has ended with code 1.");
        Assert.StartsWith("before\nLine 3: I cannot divide by zero\n", edit.Screen);
        edit.Press(32);
        Assert.StartsWith("\u2502a = 0 ", edit.Rows[2]);
    }

    /// <summary>BASIC has no argv and takes one file, so arguments that were set for a C program must not reach it.</summary>
    [Fact]
    public void AProgram_ReadsTheKeyboard_KnowsNoArguments_AndStopsWithCtrlC()
    {
        EditSystem edit = Start(Source, (Source, "INPUT \"Name\"; n$\nPRINT \"Hello, \"; n$\nDO: LOOP\n"));
        edit.Press('R', alt: true).Type("a").Type("one two\n").Press(F(5));
        edit.Expect("Name?");
        edit.Session.Type("Ann\n");
        edit.Expect("Hello, Ann");
        edit.Session.Press('C', '\u0003', ctrl: true);
        edit.Expect("Press any key to return to EDIT.");
        Assert.Contains("Stopped in line 3", edit.Screen);
        edit.Press(32);
        Assert.StartsWith("\u2502INPUT", edit.Rows[2]);
    }

    [Fact]
    public void WithoutBasic_EditSaysSo()
    {
        EditSystem edit = EditSystem.Start(Source, (Source, "PRINT 1\n"));
        edit.Press(F(5));
        Assert.Contains("BASIC.EXE, is not on this disk yet", edit.Screen);
    }

    [Fact]
    public void AnotherKindOfFile_IsToldAboutBasic()
    {
        EditSystem edit = Start(@"C:\T\A.TXT", (@"C:\T\A.TXT", "text\n"));
        edit.Press(F(5));
        Assert.Contains("BASIC (.BAS)", edit.Screen);
    }

    /// <summary>A link to a page that is not there would simply close the help.</summary>
    [Fact]
    public void TheHelpPages_TellAboutBasic_AndAllLinksLeadSomewhere()
    {
        string folder = Path.Combine(LibraryHost.OsFolder, "disk", "HELP");
        string[] lines = File.ReadAllLines(Path.Combine(folder, "EDIT.HLP"));
        HashSet<string> pages = [.. lines.Where(l => l.StartsWith("= ", StringComparison.Ordinal)).Select(l => l.Split(' ')[1])];
        Assert.Contains("basic", pages);
        Assert.All(lines, line =>
        {
            Assert.All(Regex.Matches(line, @"\{(\w+)\|"), link => Assert.Contains(link.Groups[1].Value, pages));
            Assert.True(Regex.Replace(line, @"\{\w+\|([^}]*)\}", "$1").Length <= 77, line);
        });
        Assert.Contains(".BAS", File.ReadAllText(Path.Combine(folder, "EDIT.TXT")));

        EditSystem edit = Start(Source, (Source, "PRINT 1\n"));
        edit.Press(F(1));
        EditorTests.Click(edit, " BASIC ", 1);
        Assert.Contains(" BASIC \u2500", edit.Screen);
        Assert.Contains("HELP BASIC", edit.Screen);
    }

    /// <summary>What MEM and PS show, without the times and process numbers that always change.</summary>
    private static string Look(EditSystem system)
    {
        system.Session.Type("CLS\nMEM\nPS\nECHO looked\n");
        system.Expect("\nlooked");
        system.Session.RunFor(3_000_000);
        string screen = Regex.Replace(system.Screen, @" *\d+\.\d+ *s?", " time ");
        screen = Regex.Replace(screen, @"(?m)^ *\d+(?=.*\b(MEM|PS)\b)", "pid");
        return Regex.Replace(screen, @"(?<=[·.]{20}\d*)\d", "#");   // the map of MEM
    }

    private static EditSystem PromptOfBasic(params (string Path, string Text)[] files)
    {
        EditSystem system = EditSystem.Boot(volume =>
        {
            SystemBuilder.InstallProgram(volume, @"C:\BIN\EDIT.EXE", EditSystem.EditorProgram);
            SystemBuilder.InstallProgram(volume, @"C:\BIN\BASIC.EXE", BasicProgram.Value);
            SystemBuilder.InstallProgram(volume, @"C:\BIN\MEM.EXE", BasicSystem.BuildProgram(Path.Combine("bin", "mem")));
            SystemBuilder.InstallProgram(volume, @"C:\BIN\PS.EXE", BasicSystem.BuildProgram(Path.Combine("bin", "ps")));
            foreach ((string path, string text) in files)
            {
                volume.WriteText(path, text);
            }
        });
        system.Session.Type("CD \\T\n");
        return system;
    }

    private static void AtThePrompt(EditSystem system, string text, string expected)
    {
        system.Session.Type(text);
        system.Expect(expected);
        system.Settle();
    }

    private static void Leave(EditSystem system)
    {
        system.Session.Press('X', 'x', alt: true);
        system.Expect("Ok");
        system.Settle();
    }

    [Fact]
    public void FromThePromptOfBasic_TheProgramIsRepairedRunAndTakenBack()
    {
        EditSystem system = PromptOfBasic();

        // An empty program, as a first visit. The first pipe also takes a piece of the kernel's memory for good.
        AtThePrompt(system, "BASIC\nEDIT\n", "NONAME.BAS");
        system.Press(F(7));
        system.Expect("BASIC has found no mistakes.\nOk");
        system.Settle();
        AtThePrompt(system, "SYSTEM\n", @"C:\T>");
        string before = Look(system);

        AtThePrompt(system, "BASIC\n", "Ok");
        AtThePrompt(system, "10 PRINT \"old\"\nEDIT\n", "NONAME.BAS");
        Assert.Equal(Colour(system, "10 PRINT", "10"), Colour(system, "10 PRINT", "1"));
        Assert.NotEqual(Colour(system, "10 PRINT \"old\"", "PRINT"), Colour(system, "10 PRINT \"old\"", "\"old\""));

        // The waiting BASIC leaves no room for a second one. So EDIT saves, ends, and lets the waiting one do it.
        system.Press(End, ctrl: true).Type("20 PRNT \"new\"\n").Press(F(5));
        system.Expect("Line 20: I do not know the statement PRNT\n20 PRNT \"new\"");
        system.Expect("Ok");
        system.Settle();
        AtThePrompt(system, "EDIT 20\n", "Ln 2 Col 1");
        system.Press(Right, ctrl: true).Press('T', ctrl: true).Type("PRINT ").Press(F(5));
        system.Expect("old\nnew\nOk");
        system.Settle();
        AtThePrompt(system, "LIST\n", "LIST\n10 PRINT \"old\"\n20 PRINT \"new\"\nOk");
        AtThePrompt(system, "RUN\n", "RUN\nold\nnew\nOk");
        AtThePrompt(system, "SYSTEM\n", @"C:\T>");
        Assert.Equal(before, Look(system));
        Assert.Empty(system.CheckedVolume().List(@"C:\T"));
    }

    /// <summary>F5 on another text than the program of the prompt, and with a text that is not saved yet.</summary>
    [Fact]
    public void FromThePromptOfBasic_OnlyItsOwnProgramGoesBackToIt()
    {
        EditSystem system = PromptOfBasic((@"C:\T\THERE.BAS", "PRINT \"there\"\n"), (@"C:\T\B.BAT", "@echo from a batch file\n"));
        AtThePrompt(system, "BASIC THERE.BAS\n", "there");
        AtThePrompt(system, "BASIC\nEDIT THERE.BAS\n", " THERE.BAS ");
        system.Press('V', alt: true).Type("f").Type("b.bat\n").Press(F(5));
        system.Expect("from a batch file");
        system.Expect("Press any key to return to EDIT");
        system.Press(KeyMap.Enter);
        Assert.Contains(" b.bat ", system.Screen);

        system.Press('F', alt: true).Type("n").Type("PRINT 1").Press(F(6)).Press(F(5));
        Assert.Contains("Save changes", system.Screen);
        system.Press(KeyMap.Escape);
        Assert.Contains("PRINT 1", system.Screen);
        system.Press(F(5)).Type("n");
        system.Expect("there\nOk");
        system.Settle();
        AtThePrompt(system, "SYSTEM\n", @"C:\T>");
    }

    /// <summary>EDIT NAME.BAS works at the prompt of BASIC as it does in the shell: with a file that is there or a new one.</summary>
    [Fact]
    public void FromThePromptOfBasic_EditTakesAFileName()
    {
        EditSystem system = PromptOfBasic((@"C:\T\THERE.BAS", "PRINT \"there\"\n"));
        AtThePrompt(system, "BASIC\n", "Ok");
        AtThePrompt(system, "10 PRINT \"old\"\nEDIT NEW.BAS\n", " NEW.BAS ");
        Assert.Contains("This is a new file.", system.Screen);
        Assert.StartsWith("\u2502   ", system.Rows[2]);
        system.Type("PRINT \"new\"\n");
        Assert.NotEqual(Colour(system, "PRINT \"new\"", "PRINT"), Colour(system, "PRINT \"new\"", "\"new\""));
        system.Press(F(2));
        Leave(system);
        AtThePrompt(system, "RUN\n", "RUN\nnew\nOk");
        AtThePrompt(system, "EDIT \"THERE\"\n", " THERE.BAS ");
        system.Press(F(5), ctrl: true);
        system.Expect("there\nOk");
        system.Settle();
        AtThePrompt(system, "RUN\n", "RUN\nthere\nOk");
        AtThePrompt(system, "EDIT NOTHING.BAS\n", " NOTHING.BAS ");  // left again without saving: an empty program
        Leave(system);
        AtThePrompt(system, "CLS\nLIST\n", "LIST\nOk");
        AtThePrompt(system, "SYSTEM\n", @"C:\T>");
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal(["NEW.BAS", "THERE.BAS"], volume.List(@"C:\T").Select(entry => entry.Name).Order(StringComparer.Ordinal));
        Assert.Equal("PRINT \"new\"\n", volume.ReadText(@"C:\T\NEW.BAS"));
    }
}
