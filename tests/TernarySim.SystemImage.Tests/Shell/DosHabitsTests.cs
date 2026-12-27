using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>The shell in the hands of someone who grew up on DOS: odd spacing, old idioms, mistakes, Ctrl+C.</summary>
public sealed class DosHabitsTests
{
    private const StringComparison AnyCase = StringComparison.OrdinalIgnoreCase;

    private static ShellSystem BootInT(params (string Path, string Text)[] files)
    {
        ShellSystem system = ShellSystem.Boot(files);
        system.Run(@"cd \t");
        return system;
    }

    private static void CtrlC(ShellSystem system)
    {
        system.Session.Press('C', 'c', ctrl: true);
    }

    [Fact]
    public void Redirection_TakesQuotes_AndEachStreamItsOwnMode()
    {
        ShellSystem system = BootInT((@"C:\T\A.TXT", "alpha\n"), (@"C:\T\LOG.TXT", "old\n"));
        Assert.Equal("", system.Run("echo hi>\"q.txt\""));
        Assert.Equal("hi", system.Run("type \"q.txt\""));
        Assert.Equal("alpha", system.Run("sort <\"a.txt\""));
        // Only the errors are appended; the output replaces what was there.
        Assert.Equal("", system.Run("type a.txt >q.txt 2>>log.txt"));
        Assert.Equal("alpha", system.Run("type q.txt"));
        Assert.Equal("", system.Run("type nowhere >q.txt 2>> log.txt"));
        Assert.Equal("", system.Run("type q.txt"));
        Assert.Equal("old\nFile not found: nowhere", system.Run("type log.txt"));
        Assert.Equal("a > b | c & d", system.Run("echo a > nul & echo \"a > b | c & d\"").Replace("\"", "").Split('\n')[^1]);
        Assert.Contains("file name is missing", system.Run("dir >"));
    }

    [Fact]
    public void AndAnd_IsRefused_InsteadOfRunningInTheBackground()
    {
        ShellSystem system = BootInT((@"C:\T\A.TXT", "alpha\n"));
        string text = system.Run("del a.txt && echo gone");
        Assert.Contains("&&", text);
        Assert.Contains("ERRORLEVEL", text);
        Assert.Contains("ERRORLEVEL", system.Run("type a.txt || echo gone"));
        Assert.Equal("alpha", system.Run("type a.txt"));
    }

    [Fact]
    public void Copy_FoldersNamesAndItself()
    {
        ShellSystem system = BootInT((@"C:\T\A.TXT", "alpha\n"), (@"C:\T\B.TXT", "beta\n"), (@"C:\T\S\X.TXT", "x\n"), (@"C:\T\S\Y.TXT", "y\n"));
        Assert.Contains("onto itself", system.Run(@"copy a.txt c:\t\a.txt"));
        Assert.Contains("onto itself", system.Run(@"copy a.txt s\..\A.TXT"));
        Assert.Contains("onto itself", system.Run("copy a.txt"));
        Assert.Equal("alpha", system.Run("type a.txt"));
        Assert.EndsWith("2 files copied", system.Run("copy s"));                // a folder means all files in it
        Assert.Contains("Directory not found", system.Run(@"copy a.txt nodir\"));
        Assert.Contains("Directory not found", system.Run(@"copy a.txt nodir\b.txt"));
        Assert.EndsWith("1 file copied", system.Run("copy /y a.txt c.txt"));
        Assert.StartsWith("alpha", system.Run("copy c.txt con"));
        TfsVolume disk = system.CheckedVolume();
        Assert.False(disk.Exists(@"C:\T\NODIR"));
        Assert.StartsWith("alpha\n", disk.ReadText(@"C:\T\C.TXT"));
        Assert.Equal("x\n", disk.ReadText(@"C:\T\X.TXT"));
    }

    [Fact]
    public void WildcardCommands_WorkOnTheFolderAsItWas()
    {
        ShellSystem system = BootInT([.. Enumerable.Range(10, 40).Select(i => ($@"C:\T\F{i}.TXT", $"{i}\n"))]);
        Assert.EndsWith("40 files copied", system.Run("copy *.* *.bak | find \"copied\""));
        Assert.Equal("", system.Run("del f1*.txt f3?.txt"));
        Assert.Equal("", system.Run("ren *.txt g*.old"));
        string[] expected = [.. Enumerable.Range(10, 40).Select(i => $"F{i}.bak"), .. Enumerable.Range(0, 10).SelectMany(i => new[] { $"g2{i}.old", $"g4{i}.old" })];
        Assert.Equal(expected.Order(), system.CheckedVolume().List(@"C:\T").Select(e => e.Name).Order());
    }

    [Fact]
    public void Dir_ListsEveryNameGiven_AndSaysWhatItDidNotFind()
    {
        ShellSystem system = BootInT((@"C:\T\A.TXT", "alpha\n"), (@"C:\T\B.C", "b\n"), (@"C:\T\D.H", "d\n"));
        string two = system.Run("dir *.c *.h");
        Assert.Matches(@"B\.C +2 ", two);
        Assert.Matches(@"D\.H +2 ", two);
        Assert.DoesNotContain("A.TXT", two);
        Assert.Contains("File not found: *.xyz", system.Run("dir *.xyz"));
        Assert.DoesNotContain("empty", system.Run("dir *.xyz"));
        Assert.Contains(@"Directory of C:\BIN", system.Run(@"dir\bin\c*.exe"), AnyCase);
        Assert.Equal("A.TXT\nB.C\nD.H", system.Run("dir/b"));
        Assert.Equal("A.TXT\nB.C\nD.H", system.Run("DIR   .   /B"));
    }

    [Fact]
    public void UnknownSwitches_AreNamed_BeforeAnythingHappens()
    {
        ShellSystem system = BootInT((@"C:\T\A.TXT", "alpha\n"), (@"C:\T\S\A.TXT", "alpha\n"));
        string text = system.Run("del a.txt /s");
        Assert.Contains("/S", text);
        Assert.Contains("HELP DEL", text);
        Assert.Contains("/X", system.Run("dir /x"));
        Assert.Contains("/Z", system.Run("rd s /z"));
        Assert.Contains("/K", system.Run("sort a.txt /k"));
        Assert.Contains("/K", system.Run("find \"a\" a.txt /k"));
        Assert.Equal("alpha", system.Run("type a.txt"));
    }

    [Fact]
    public void Switches_MayStandTogether()
    {
        ShellSystem system = BootInT((@"C:\T\A.TXT", "one\nTWO\none\n"));
        Assert.Contains("[2]TWO", system.Run("find /i/n \"two\" a.txt"));
        Assert.Equal("TWO\none", system.Run("sort/r/u a.txt"));
        Assert.Equal("TWO\none", system.Run("sort a.txt /R /U"));
    }

    [Fact]
    public void PipedAnswers_ReachTheQuestions()
    {
        ShellSystem system = BootInT((@"C:\T\A.TXT", "alpha\n"), (@"C:\T\B.TXT", "beta\n"), (@"C:\T\S\YES.TXT", "y\n"));
        system.Run("echo n | del *.*");
        Assert.Equal("S\nA.TXT\nB.TXT", system.Run("dir /b"));
        system.Run("echo y | del *.*");
        Assert.Equal("S", system.Run("dir /b"));
        Assert.Contains("Press any key", system.Run("pause < nul"));
        Assert.Contains("(Y/N)", system.Run("rd s /s < nul"));
    }

    [Fact]
    public void AShellReadsItsCommandsFromAPipeOrAFile()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\LIST.TXT", "echo one\necho two\n"));
        system.Session.Type("echo echo from a pipe | command\n");
        system.Expect("\nfrom a pipe");
        system.Session.RunFor(5_000_000);
        Assert.Equal("back", system.Run("echo back"));              // the end of the pipe ended the second shell
        system.Session.Type("command < \\t\\list.txt\n");
        system.Expect("\ntwo\n");
        Assert.Contains("\none\n", system.Screen);
        system.Session.RunFor(5_000_000);
        Assert.Equal("back", system.Run("echo back"));
    }

    [Fact]
    public void Nul_WorksWhereDosUsersPutIt()
    {
        ShellSystem system = BootInT((@"C:\T\A.TXT", "alpha\n"));
        Assert.EndsWith("1 file copied", system.Run("copy nul empty.txt"));
        Assert.Equal("", system.Run("type nul > empty2.txt"));
        Assert.EndsWith("1 file copied", system.Run("copy a.txt nul"));
        Assert.Equal("there", system.Run(@"if exist c:\bin\nul echo there"));
        Assert.Equal("", system.Run(@"if exist c:\nodir\nul echo there"));
        Assert.Equal(["A.TXT", "empty.txt", "empty2.txt"], system.CheckedVolume().List(@"C:\T").Select(e => e.Name).Order(StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void CommandC_KeepsQuotes_AndAddsNothing()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", "a b\nab\n"));
        Assert.Contains("\na b", system.Run("command /c find \"a b\" \\t\\a.txt"));
        Assert.Equal("ab\na b", system.Run("command /c \"type \\t\\a.txt | sort /r\""));
        system.Run("echo x| command /c more > \\t\\x.txt");
        system.Run("type \\t\\a.txt | more | find \"ab\" > \\t\\y.txt");
        Assert.Equal("ab\n", system.CheckedVolume().ReadText(@"C:\T\Y.TXT"));
        Assert.Equal("x\n", system.CheckedVolume().ReadText(@"C:\T\X.TXT"));
    }

    [Fact]
    public void Set_CalculatesInPlace_AndRefusesWhatItCannot()
    {
        ShellSystem system = ShellSystem.Boot();
        system.Run("set /a n=5");
        Assert.Equal("", system.Run("set /a n+=3"));
        Assert.Equal("8", system.Run("echo %n%"));
        Assert.Equal("", system.Run("set /a n *= 1 + 1"));
        Assert.Equal("16", system.Run("echo %n%"));
        Assert.Contains("does not fit", system.Run("set /a n=200000000"));
        Assert.Contains("SET /A", system.Run("set /a = 4"));
        Assert.Contains("SET /A", system.Run("set /a 5"));
        Assert.Equal("16", system.Run("echo %n%"));
    }

    [Fact]
    public void For_TakesCommas_AndStopsWhenTheBatchFileJumpsAway()
    {
        const string search = """
            @echo off
            for %%f in (a b c d) do if %%f==b goto found
            echo not reached
            :found
            echo found
            for %%f in (1,2;3) do call inner %%f
            for %%f in (x y) do exit /b 7
            echo not reached
            """;
        ShellSystem system = BootInT(
            (@"C:\T\SEARCH.BAT", search),
            (@"C:\T\INNER.BAT", "@echo off\ngoto on\n:on\necho inner %1\n"));
        Assert.Equal("found\ninner 1\ninner 2\ninner 3", system.Run("search"));
        Assert.Equal("7", system.Run("echo %errorlevel%"));
        Assert.Equal("a\nb\nc", system.Run("for %x in (a, b,c) do echo %x"));
        Assert.Contains("one line", system.Run("for %x in (a b) do ("));
    }

    [Fact]
    public void If_KnowsNestedParentheses_AndBlocksOfSeveralLines()
    {
        const string blocks = """
            @echo off
            if %1==a (echo one (two)) else echo no
            if %1==a (if %2==b (echo both) else echo first) else (echo none)
            if %1==a (
              echo in a
              if %2==b (
                echo in b
              ) else (
                echo not b
              )
              echo still a
            ) else (
              echo else
              if %2==b (
                echo b alone
              )
            )
            if %1==z (
              echo z
            ) else if %2==b (
              echo else if
            ) else (
              echo last
            )
            echo end
            """;
        ShellSystem system = BootInT((@"C:\T\X.BAT", blocks), (@"C:\T\OPEN.BAT", "@echo off\nif a==b (\necho inside\n"));
        Assert.Equal("one (two)\nboth\nin a\nin b\nstill a\nelse if\nend", system.Run("x a b"));
        Assert.Equal("one (two)\nfirst\nin a\nnot b\nstill a\nlast\nend", system.Run("x a c"));
        Assert.Equal("no\nnone\nelse\nb alone\nelse if\nend", system.Run("x c b"));
        Assert.Equal("no\nnone\nelse\nz\nend", system.Run("x z c"));
        Assert.Contains(") is missing", system.Run("open"));
        Assert.Contains(") is missing", system.Run("if a==a ("));
    }

    [Fact]
    public void Batch_MistakesAreExplained()
    {
        ShellSystem system = BootInT(
            (@"C:\T\C.BAT", "@echo off\ncall :sub\necho next\n"),
            (@"C:\T\G.BAT", "@echo off\ngoto\necho never\n"),
            (@"C:\T\SELF.BAT", "@echo off\ncall self\n"));
        string text = system.Run("c");
        Assert.Contains("CALL runs another batch file", text);
        Assert.EndsWith("\nnext", text);
        Assert.Contains("GOTO needs a label", system.Run("g"));
        Assert.Contains("more than 9 deep", system.Run("self"));
        Assert.Equal("ok", system.Run("echo ok"));
    }

    [Fact]
    public void ErrorLevel_SurvivesCommandsThatCannotFail()
    {
        ShellSystem system = BootInT(
            (@"C:\T\E.BAT", "@echo off\nfind \"zzz\" nul > nul\nset x=1\nver > nul\nif errorlevel 1 echo kept %errorlevel%\n"));
        Assert.Equal("kept 1", system.Run("e"));
    }

    [Fact]
    public void CtrlC_StopsAForLoopAtThePrompt()
    {
        ShellSystem system = ShellSystem.Boot();
        system.Session.Type("for /l %i in (1,1,9000) do echo %i\n");
        system.Session.RunFor(20_000_000);
        CtrlC(system);
        system.Session.RunFor(5_000_000);
        Assert.Equal("alive", system.Run("echo alive", 50_000_000));

        system.Session.Type("for %i in (1 2 3) do sort\n");             // SORT waits for the keyboard
        system.Session.RunFor(20_000_000);
        CtrlC(system);
        system.Session.RunFor(20_000_000);
        Assert.Equal("alive", system.Run("echo alive", 50_000_000));
    }

    [Fact]
    public void CtrlC_AtAPause_OffersToStop_AndNoGoesOnWithTheNextLine()
    {
        ShellSystem system = BootInT((@"C:\T\P.BAT", "@echo off\npause\necho second\nset /a k=0\n:a\nset /a k=k+1\necho %k%\nif not %k%==400 goto a\necho third\n"));
        system.Session.Type("p\n");
        system.Expect("Press any key");
        CtrlC(system);
        system.Expect("(Y/N)?");
        system.Session.Type("y");
        system.Session.RunFor(10_000_000);
        Assert.DoesNotContain("second", system.Screen);

        system.Run("cls & rem");
        system.Session.Type("p\n");
        system.Expect("Press any key");
        system.Session.Type(" ");
        system.Expect("\n50\n");
        CtrlC(system);
        system.Expect("(Y/N)?");
        system.Session.Type("n");
        system.Expect("third", 400_000_000);                         // no line of the loop was lost
    }

    [Fact]
    public void ABackgroundBatchFile_LeavesTheKeysAlone()
    {
        ShellSystem system = BootInT((@"C:\T\LOOP.BAT", "@echo off\n:a\nset /a k=k+1\ngoto a\n"));
        system.Run("loop &");
        for (int i = 0; i < 6; i++)
        {
            Assert.Equal("the quick brown fox jumps over the lazy dog", system.Run("echo the quick brown fox jumps over the lazy dog"));
        }
    }

    [Fact]
    public void AFolderOrAnEmptyPath_IsExplained()
    {
        ShellSystem system = ShellSystem.Boot();
        Assert.Contains("BIN is a directory. CD BIN goes there", system.Run("BIN"));
        Assert.Contains("There is no drive D", system.Run("d:"), AnyCase);
        Assert.Contains("There is no drive Z", system.Run(@"cd z:\x"), AnyCase);
        system.Run("path ;");
        Assert.Contains("PATH is empty", system.Run("sort"));
    }

    /// <summary>The system refuses to remove these folders, but only after everything in them would be gone.</summary>
    [Fact]
    public void RdWithSwitchS_DoesNotEmptyAFolderItCannotRemove()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", "alpha\n"), (@"C:\T\S\X\B.TXT", "beta\n"));
        system.Run(@"cd \t\s\x");
        Assert.Contains("whole disk", system.Run(@"rd \ /s /q"));
        Assert.Contains("whole disk", system.Run(@"rd ..\..\.. /s /q"));
        Assert.Contains("You are in", system.Run(@"rd \T /s /q"));
        Assert.Contains("You are in", system.Run("rd .. /s /q"));
        Assert.Contains("You are in", system.Run("rd ."));
        Assert.Equal("beta", system.Run(@"type b.txt"));
        Assert.Equal("alpha", system.Run(@"type \t\a.txt"));
        system.Run(@"cd \");
        Assert.Equal("", system.Run(@"rd t\s /s /q"));
        Assert.False(system.CheckedVolume().Exists(@"C:\T\S"));
    }

    [Fact]
    public void Echo_WritesExactlyTheText()
    {
        ShellSystem system = BootInT();
        system.Run("echo a>1.txt b");
        system.Run("echo two words > 2.txt");
        system.Run("echo x>>3.txt");
        system.Run("echo y 2>nul>>3.txt");
        TfsVolume disk = system.CheckedVolume();
        Assert.Equal("a b\n", disk.ReadText(@"C:\T\1.TXT"));
        Assert.Equal("two words \n", disk.ReadText(@"C:\T\2.TXT"));       // the blank before the > is text, as in DOS
        Assert.Equal("x\ny \n", disk.ReadText(@"C:\T\3.TXT"));
    }

    [Fact]
    public void Messages_TellWhatIsWrongWithANameOrADrive()
    {
        ShellSystem system = BootInT((@"C:\T\A.TXT", "alpha\n"));
        Assert.Contains("up to 16", system.Run("copy a.txt averyveryverylongname.txt"));
        Assert.Contains("up to 16", system.Run("md \"my dir\""));
        Assert.Contains("up to 16", system.Run("ren a.txt \"a b\""));
        Assert.Contains("shared folder", system.Run("h:"));
        Assert.Contains("shared folder", system.Run("dir h:"));
        Assert.Contains("DUMP does not know the switch /Q", system.Run("dump a.txt /q"));
        Assert.Contains("6 trytes", system.Run("dump a.txt 200"));
        Assert.Contains("not a number", system.Run("dump a.txt x"));
        Assert.Contains("FC does not know the switch /Q", system.Run("fc a.txt a.txt /q"));
        Assert.Contains("one file", system.Run("sort a.txt a.txt"));
    }

    [Fact]
    public void Calc_SaysWhenANumberIsTooLarge()
    {
        ShellSystem system = ShellSystem.Boot();
        Assert.Contains("does not fit into 18 trits", system.Run("calc 200000000"));
        Assert.Contains("too many levels", system.Run("calc " + new string('(', 200)));
        Assert.Contains("unknown name", system.Run("calc é+1"));
    }
}
