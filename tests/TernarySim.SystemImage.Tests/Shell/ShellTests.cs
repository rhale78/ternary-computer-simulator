using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>COMMAND.EXE on the real kernel, used through the keyboard and the screen.</summary>
public sealed class ShellTests
{
    [Fact]
    public void FirstStart_WelcomesTheUser_AndCalcAnswers()
    {
        ShellSystem system = ShellSystem.BootAsShipped();
        Assert.Contains("TernDOS 1.0", system.Screen);
        Assert.Contains("Four things to try", system.Screen);
        string answer = system.Run("CALC 42 + 0t1T0");
        Assert.Contains("decimal  48", answer);
        Assert.Contains("0t1TT10", answer);
        Assert.Contains("CALC    calculator", system.Run("HELP"));
        Assert.StartsWith("DIR [path ...]", system.Run("dir /?"));
        Assert.StartsWith("FOR %X", system.Run("for /?"));
        Assert.StartsWith("RD path", system.Run("help rmdir"));
        Assert.StartsWith("SORT [name]", system.Run("sort /?"));
    }

    /// <summary>Somebody types on while DIR fills the screen. The shell looks for Ctrl+C meanwhile, and what it finds instead must not be lost.</summary>
    [Fact]
    public void What_is_typed_during_a_command_is_not_lost()
    {
        ShellSystem system = ShellSystem.Boot();
        string[] names = [.. Enumerable.Range(10, 30).Select(i => $"number{i}")];
        system.Session.Type("dir c:\\bin c:\\lib c:\\bin c:\\lib c:\\help\n" + string.Concat(names.Select(n => $"echo {n} >> all.txt\n")) + "echo the end\n");
        Assert.True(system.Session.RunUntil(s => s.Screen.Contains("\nthe end"), 2_000_000_000), system.Screen);
        Assert.Equal(names, system.CheckedVolume().ReadText(@"C:\ALL.TXT").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()));
    }

    [Fact]
    public void Echo_PrintsText()
    {
        ShellSystem system = ShellSystem.Boot();
        Assert.Equal("Hello,  world", system.Run("echo Hello,  world"));
        Assert.Equal("a%b%c  5%", system.Run("echo a%b%c  5%"));
        Assert.Equal("ECHO is on", system.Run("ECHO"));
    }

    [Fact]
    public void Files_AreMadeCopiedRenamedAndDeleted()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", "alpha\n"), (@"C:\T\B.TXT", "beta\n"));
        Assert.Equal("", system.Run(@"cd \t\..\help\..\t"));
        Assert.Equal(@"C:\T", system.Run("cd"));
        Assert.EndsWith("1 file copied", system.Run("copy a.txt c.dat"));
        Assert.EndsWith("2 files copied", system.Run("copy *.txt *.bak"));
        Assert.EndsWith("2 files joined", system.Run("copy a.txt+b.txt all.txt"));
        Assert.EndsWith("2 files joined", system.Run("copy a.txt + b.txt"));
        Assert.Equal("", system.Run("ren c.dat d.txt"));
        Assert.Equal("", system.Run("md x\\y\\z"));
        Assert.EndsWith("1 file copied", system.Run("copy b.txt x\\y"));
        Assert.Equal("", system.Run("del b.bak"));
        Assert.Contains("not empty", system.Run("rd x"));
        TfsVolume disk = system.CheckedVolume();
        Assert.Equal(["A.bak", "A.TXT", "all.txt", "B.TXT", "d.txt", "x"], disk.List(@"C:\T").Select(e => e.Name).Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal("alpha\nbeta\n", disk.ReadText(@"C:\T\ALL.TXT"));
        Assert.Equal("alpha\nbeta\n", disk.ReadText(@"C:\T\A.TXT"));
        Assert.Equal("beta\n", disk.ReadText(@"C:\T\X\Y\B.TXT"));
        Assert.Equal("", system.Run("rd x /s /q"));
        system.Session.Type("del *.*\n");
        system.Expect("(Y/N)?");
        system.Session.Type("n");
        Assert.Contains("d.txt", system.Run("dir"));
        system.Session.Type("del *.*\n");
        system.Expect("(Y/N)?");
        system.Session.Type("y");
        Assert.Contains("is empty", system.Run("dir"));
        Assert.Empty(system.CheckedVolume().List(@"C:\T"));
    }

    [Fact]
    public void Dir_ShowsNamesSizesAndTotals()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", new string('x', 1234)), (@"C:\T\B.C", "b"), (@"C:\T\SUB\C.C", "cc"));
        string all = system.Run(@"dir \t");
        Assert.Contains("Volume in drive C is TERNDOS", all);
        Assert.Contains(@"Directory of C:\T", all, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(@"SUB\s+<DIR>", all);
        Assert.Matches(@"A\.TXT\s+1,234\s+20\d\d-\d\d-\d\d  \d\d:\d\d", all);
        Assert.Matches(@"2 file\(s\)\s+1,235 trytes", all);
        Assert.Matches(@"1 dir\(s\)\s+[\d,]+ trytes free", all);
        Assert.Matches(@"\[SUB\]\s+A\.TXT\s+B\.C", system.Run(@"dir \t/w"));
        string below = system.Run(@"dir \t\*.c /s");
        Assert.Matches(@"C\.C\s+2 ", below);
        Assert.Matches(@"2 file\(s\)\s+3 trytes", below);
        Assert.DoesNotContain("A.TXT", below);
        Assert.Contains("File not found", system.Run(@"dir \t\nothing.x"));
    }

    [Fact]
    public void Redirection_WritesAppendsAndReads()
    {
        ShellSystem system = ShellSystem.Boot();
        system.Run(@"cd \t");
        Assert.Equal("", system.Run("echo pear>list.txt"));
        Assert.Equal("", system.Run("echo apple >> list.txt"));
        Assert.Equal("apple\npear", system.Run("sort < list.txt"));
        Assert.Equal("", system.Run("sort list.txt > sorted.txt"));
        Assert.Equal("apple\npear", system.Run("type sorted.txt"));
        Assert.Contains("File not found", system.Run("sort < missing.txt"), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("", system.Run("sort nowhere.txt > both.txt 2>&1"));
        Assert.Contains("nowhere.txt: File not found", system.Run("type both.txt"));
        Assert.Equal("", system.Run("type nowhere.txt 2> errors.txt"));
        Assert.Contains("File not found", system.Run("type errors.txt"));
        system.Session.Type("copy con keys.txt\none\ntwo\n");
        system.Session.Press('Z', 'z', ctrl: true);
        system.Session.Type("\n");
        system.Expect("1 file copied");
        Assert.Equal("one\ntwo", system.Run("type keys.txt"));
    }

    [Fact]
    public void Pipes_JoinBuiltinsAndPrograms()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\N.TXT", "delta\nalpha\ncharlie\nbravo\n"));
        system.Run(@"cd \t");
        Assert.Equal("bravo\ndelta", system.Run("type n.txt | find \"a\" | sort | find /v \"ch\" | find /v \"alpha\""));
        Assert.Equal("", system.Run("type n.txt | sort /r > r.txt"));
        Assert.Equal("delta\ncharlie\nbravo\nalpha", system.Run("type r.txt"));
        Assert.Contains("command is missing", system.Run("dir | | sort"));
    }

    [Fact]
    public void Background_ProgramsAreReportedWhenTheyEnd()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\N.TXT", "b\na\n"));
        system.Run(@"cd \t");
        Assert.Matches(@"\[\d+\] started", system.Run("sort n.txt > s.txt &"));
        system.Session.RunFor(30_000_000);
        system.Session.Type("\n");
        system.Expect("sort has ended");
        Assert.Equal("a\nb", system.Run("type s.txt"));
    }

    [Fact]
    public void Batch_ArgumentsLabelsLoopsAndConditions()
    {
        const string count = """
            @echo off
            set /a n=1
            :loop
            echo %n% of %1
            set /a n=n+1
            if not %n%==%1 goto loop
            shift
            echo next is %1, all are %*
            if "%2"=="" echo no third
            if exist count.bat echo here
            if not exist nothing.at.all echo not there
            find "zzz" inner.bat > nul
            if errorlevel 1 echo level %errorlevel%
            for %%f in (*.bat x) do echo [%%f]
            call inner.bat deep
            echo back
            """;
        ShellSystem system = ShellSystem.Boot(
            (@"C:\T\COUNT.BAT", count + "\n"),
            (@"C:\T\INNER.BAT", "@echo inner %1\n@exit /b 4\n"));
        system.Run(@"cd \t");
        Assert.Equal(
            "1 of 3\n2 of 3\nnext is two, all are two\nno third\nhere\nnot there\nlevel 1\n[COUNT.BAT]\n[INNER.BAT]\n[x]\ninner deep\nback",
            system.Run("count 3 two"));
        Assert.Equal("yes", system.Run("if exist inner.bat (echo yes) else (echo no)"));
        Assert.Equal("no", system.Run("if a==b (echo yes) else echo no"));
        Assert.Equal("1\n4\n7", system.Run("for /l %i in (1,3,9) do echo %i"));
    }

    [Fact]
    public void Batch_ShowsItsLinesUnlessToldNotTo()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\X.BAT", "echo one\n@echo two\n"));
        system.Run(@"cd \t");
        system.Session.Type("x\n");
        system.Expect("\ntwo\n");
        Assert.Contains("C:\\T>echo one\none\ntwo\n", system.Screen, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Variables_ReachProgramsAndChildren()
    {
        ShellSystem system = ShellSystem.Boot();
        Assert.Equal("", system.Run("set color=blue"));
        Assert.Equal("blue sky", system.Run("echo %COLOR% sky"));
        Assert.Contains("COLOR=blue", system.Run("command /c set color"));
        Assert.Equal("", system.Run("set color="));
        Assert.Contains("no variable", system.Run("set color"));
    }

    [Fact]
    public void Errors_AreFriendly()
    {
        ShellSystem system = ShellSystem.Boot();
        string unknown = system.Run("srot");
        Assert.Contains("Bad command or file name: srot", unknown);
        Assert.Contains("Did you mean SORT?", unknown);
        Assert.Contains("Directory not found", system.Run("cd nowhere"));
        Assert.Contains("File not found", system.Run("type nowhere.txt"));
        Assert.Contains("cannot be copied onto itself", system.Run("copy autoexec.bat autoexec.bat"));
    }

    [Fact]
    public void Editing_HistoryAndCompletion()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\LONGNAME.TXT", "found\n"));
        system.Run(@"cd \t");
        system.Run("echo first");
        system.Session.Press(38);                                   // Up: "echo first"
        for (int i = 0; i < 5; i++)
        {
            system.Session.Press(8);                                // rub out "first"
        }
        system.Session.Type("second\n");
        system.Expect("\nsecond");
        system.Run("echo clean");
        system.Session.Type("type lon");
        system.Session.Press(9, '\t');
        system.Session.Type("\n");
        system.Expect("found");
    }

    [Fact]
    public void CtrlC_StopsAProgram_NotTheShell()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\LOOP.BAT", "@echo off\n:a\necho.\ngoto a\n"));
        system.Session.Type("sort\n");
        system.Session.RunFor(20_000_000);
        system.Session.Press('C', 'c', ctrl: true);
        system.Expect("^C");
        Assert.Equal("alive", system.Run("echo alive"));
        system.Session.Type("\\t\\loop\n");
        system.Session.RunFor(20_000_000);
        system.Session.Press('C', 'c', ctrl: true);
        system.Expect("(Y/N)?");
        system.Session.Type("y");
        Assert.Equal("alive", system.Run("echo alive"));
    }

    [Fact]
    public void Help_ExistsForEveryCommand()
    {
        string help = Path.Combine(LibraryHost.OsFolder, "disk", "HELP");
        string run = File.ReadAllText(Path.Combine(LibraryHost.OsFolder, "command", "run.c"));
        string[] sameAs = ["CHDIR", "ERASE", "MKDIR", "RENAME", "RMDIR"];
        List<string> names = [.. System.Text.RegularExpressions.Regex.Matches(run, "\\{ \"([A-Z]+)\", do_").Select(m => m.Groups[1].Value)];
        names.AddRange(Directory.GetDirectories(Path.Combine(LibraryHost.OsFolder, "bin")).Select(d => Path.GetFileName(d).ToUpperInvariant()));
        Assert.All(names.Except(sameAs), name =>
        {
            string file = Path.Combine(help, name + ".TXT");
            Assert.True(File.Exists(file), name);
            string[] lines = File.ReadAllLines(file);
            Assert.True(lines.Length <= 24 && lines.All(l => l.Length < 80), name + " does not fit on a screen");
        });
    }

    /// <summary>Only the very first shell, which the kernel starts with /P, runs the file.</summary>
    [Fact]
    public void Exit_OnTheFirstScreen_DoesNotRunAutoexecAgain()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\AUTOEXEC.BAT", "@echo welcome\n@echo x>>C:\\T\\COUNT.TXT\n"));
        Assert.Contains("welcome", system.Screen);
        system.Session.Type("cls\nexit\n");
        system.Session.RunFor(20_000_000);
        Assert.DoesNotContain("welcome", system.Screen);
        // The new shell knows its way about nevertheless.
        Assert.Contains("14", system.Run("calc 7 * 2"));
        Assert.Equal("x\n", system.CheckedVolume().ReadText(@"C:\T\COUNT.TXT"));
    }

    /// <summary>The screen can scroll many lines at once, so the shell must not send them one by one.</summary>
    [Fact]
    public void Dir_OfALargeFolder_IsQuick()
    {
        ShellSystem system = ShellSystem.Boot([.. Enumerable.Range(100, 120).Select(i => ($@"C:\T\FILE{i}.TXT", "x"))]);
        long Cost(string command)
        {
            system.Run(command);
            long before = system.Session.Computer.Cpu.Cycles;
            system.Run(command);
            return system.Session.Computer.Cpu.Cycles - before;
        }
        long screen = Cost(@"dir c:\t");
        long file = Cost(@"dir c:\t > c:\out.txt");
        Assert.True(screen < file + 600_000, $"{screen} cycles on the screen, {file} into a file");
    }

    [Fact]
    public void Dir_StopsAtEveryScreenAndForCtrlC()
    {
        ShellSystem system = ShellSystem.Boot([.. Enumerable.Range(100, 200).Select(i => ($@"C:\T\FILE{i}.TXT", "x"))]);
        system.Session.Type("dir /b /p \\t\n");
        system.Expect("Press any key");
        Assert.Contains("FILE123.TXT", system.Screen);
        Assert.DoesNotContain("FILE124.TXT", system.Screen);
        system.Session.Type(" ");
        system.Expect("FILE147.TXT\nPress any key");
        system.Session.Press(67, '\u0003', ctrl: true);
        Assert.Equal("ok", system.Run("echo ok"));

        system.Session.Type("dir /b \\t\n");
        system.Expect("FILE130.TXT");
        system.Session.Press(67, '\u0003', ctrl: true);
        system.Expect("^C");
        Assert.DoesNotContain("FILE299.TXT", system.Screen);
        // The output of the next command goes line by line again.
        Assert.Equal("ok", system.Run("echo ok"));
    }
}
