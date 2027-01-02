namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>CHECK runs what a student has written and says what is not right yet.</summary>
public sealed class CheckTests
{
    private static ShellSystem Boot(params (string Path, string Text)[] files)
    {
        ShellSystem system = ShellSystem.Boot([.. Directory.GetFiles(Path.Combine(LibraryHost.OsFolder, "disk", "EXERCISE")).Select((string f) => ($@"C:\EXERCISE\{Path.GetFileName(f)}", File.ReadAllText(f).ReplaceLineEndings("\n"))), (@"C:\T\NOTE.TXT", "x"), .. files]);
        system.Run(@"cd \t");
        return system;
    }

    [Fact]
    public void It_lists_the_exercises_and_shows_one()
    {
        ShellSystem system = Boot();
        string list = system.Run("check");
        Assert.Contains("  DIGITS     The sum of the digits\n", list);
        Assert.Equal(12, list.Split('\n').Count((string l) => l.StartsWith("  ", StringComparison.Ordinal)));
        string one = system.Run("check digits");
        Assert.StartsWith("The sum of the digits\n\n  Read a whole number and write", one);
        Assert.Contains("CHECK DIGITS DIGITS.BAS", one);
        Assert.DoesNotContain("1000001", one);
    }

    [Fact]
    public void It_shows_the_first_test_that_is_not_right()
    {
        // Forgets that a number can be below zero.
        ShellSystem system = Boot((@"C:\T\D.BAS", "INPUT N%\nWHILE N% > 0\n S% = S% + N% MOD 10: N% = N% \\ 10\nWEND\nPRINT S%\n"));
        string output = system.Run("check digits d.bas", 2_000_000_000);
        Assert.Equal("The sum of the digits: 5 tests\n  1  ok\n  2  ok\n  3  ok\n  4  ok\n  5  not yet\n     typed     -38\n     expected  11\n     came      ? 0\n     The sign is not a digit: 3 + 8.\n4 of 5 so far. Change the program and try again.", System.Text.RegularExpressions.Regex.Replace(output, " +\n", "\n").Replace("?  0", "? 0"));
        Assert.Contains("exit 1", system.Run("echo exit %errorlevel%"));
    }

    [Fact]
    public void A_question_before_the_answer_does_no_harm()
    {
        ShellSystem system = Boot((@"C:\T\A.C", "#include <stdio.h>\n#include <stdlib.h>\nstatic int number(void) { char line[40]; return atoi(fgets(line, 40, stdin)); }\nint main(void) { int a, b; printf(\"First?\"); a = number(); printf(\"Second?\"); b = number(); printf(\"%d\", a + b); return 0; }"));
        string output = system.Run("check add a.c", 4_000_000_000);
        Assert.True(output.Contains("All 4 are right.", StringComparison.Ordinal), output);
        Assert.Contains("exit 0", system.Run("echo exit %errorlevel%"));
        Assert.DoesNotContain("$$$", system.Run(@"dir c:\"));
    }

    [Theory]
    [InlineData("WHILE 1 = 1: WEND", "It did not come to an end in 20 seconds.")]
    [InlineData("WHILE 1 = 1: PRINT \"more and more\": WEND", "It wrote more than 9,841 characters.")]
    [InlineData("PRNT 1", "s.BAS cannot be translated yet:\n\ns.BAS(1): error:")]
    [InlineData("REM", "     came      nothing")]
    public void Whatever_the_program_does_it_gets_an_answer(string program, string expected)
    {
        ShellSystem system = Boot((@"C:\T\S.BAS", program + "\n"));
        Assert.Contains(expected, system.Run("check hello s", 2_000_000_000));
        Assert.DoesNotContain("BASIC", system.Run("ps"));
    }

    [Theory]
    [InlineData("check nothing", "There is no exercise nothing.")]
    [InlineData(@"check ..\readme x.bas", "is no name of an exercise")]
    [InlineData("check digits none.bas", "There is no program none.bas.")]
    [InlineData("check digits none", "There is no program none.")]
    [InlineData("check a b c", "CHECK [exercise [program]]")]
    public void Wrong_names_are_said(string command, string expected)
    {
        Assert.Contains(expected, Boot().Run(command));
    }
}
