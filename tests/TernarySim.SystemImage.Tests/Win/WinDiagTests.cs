using TernarySim.SystemImage.Tests.Diag;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Win;

/// <summary>The window "Diagnostics": rounds, counts, and that a test that goes wrong harms nobody.</summary>
public sealed class WinDiagTests
{
    /// <summary>Answers like DIAG.EXE, but the second of its three tests ends with a division by zero.</summary>
    private const string Crashing = """
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        #include <dos.h>
        int main(int argc, char **argv)
        {
            int n = argc > 2 ? atoi(argv[2]) : 0;
            if (strcmp(argv[1], "/L") == 0) { puts("P*First part\nP Second part\nP*Third part"); return 0; }
            printf("=50 ");
            if (n == 2) { dos_sleep(400); }
            printf("\n+fine\n%d", n == 1 ? 5 / (n - 1) : 0);
            return 0;
        }
        """;

    [Fact]
    public void A_round_tests_everything_and_a_second_one_follows()
    {
        WinSystem win = Open(ShellSystem.Boot());
        win.Expect("Tests every part of the machine");
        win.Expect("Video memory");
        win.Click("Start");
        Wait(win, "Round 2:", 2_000_000_000);
        win.Expect("0 errors in");
        win.Expect("1594323 trytes");  // the list is painted after the head
        win.Click("Stop");
        win.Expect("Round 2: stopped");
        win.Leave();
    }

    [Fact]
    public void It_lists_every_test_with_what_it_does()
    {
        WinSystem win = Open(ShellSystem.Boot());
        win.Expect("Page map");
        win.Expect("a page elsewhere");
        win.Click("Page map");
        for (int i = 0; i < 40; i++)
        {
            win.Key(40);   // more tests than lines, so the list has to scroll
        }
        win.Expect("the sender takes its time");
        win.Leave();
    }

    [Fact]
    public void A_quick_round_leaves_the_long_tests_out()
    {
        WinSystem win = Open(ShellSystem.Boot((@"C:\BIN\DIAG.EXE", Crashing)));
        win.Expect("Third part");
        win.Click("Quick tests only");
        win.Click("Round after round");
        win.Click("Start");
        win.Expect("Round 1: everything is in order");
        win.Expect("2 of 2");
        win.Leave();
    }

    [Fact]
    public void Without_round_after_round_it_ends_and_says_what_was_wrong()
    {
        WinSystem win = Open(ShellSystem.BootWithProgram(@"C:\BIN\DIAG.EXE", DiagTests.BuildWithWrongResult("DAA")));
        win.Expect("Arithmetic");
        win.Click("Round after round");
        win.Click("Start");
        Wait(win, "Round 1: there were errors", 2_000_000_000);
        win.Expect("1 error in");
        win.Expect("DAA:");
        win.Leave();
    }

    [Fact]
    public void A_test_that_crashes_is_an_error_and_the_others_go_on()
    {
        WinSystem win = Open(ShellSystem.Boot((@"C:\BIN\DIAG.EXE", Crashing)));
        win.Expect("Third part");
        win.Click("Round after round");
        win.Click("Start");
        win.Expect("Round 1: there were errors");
        win.Expect("The test ended without a result");
        win.Expect("3 of 3");
        win.Leave();
    }

    [Fact]
    public void A_test_can_be_switched_off()
    {
        WinSystem win = Open(ShellSystem.Boot((@"C:\BIN\DIAG.EXE", Crashing)));
        win.Expect("Second part");
        win.DoubleClick("Second part");
        win.Click("Round after round");
        win.Click("Start");
        win.Expect("Round 1: everything is in order");
        win.Expect("2 of 2");
        win.Leave();
    }

    [Fact]
    public void Other_windows_work_meanwhile_and_the_test_does_not_look_like_a_terminal()
    {
        WinSystem win = Open(ShellSystem.Boot((@"C:\BIN\DIAG.EXE", Crashing)));
        win.Expect("Third part");
        win.Click("Start");
        win.Expect("Round 2:");
        win.Key(WinSystem.F1 + 11);
        win.DoubleClick("Terminal");
        win.ExpectCells(@"C:\>");
        win.Type("ver\n");
        win.ExpectCells("TernDOS");
        win.Session.RunFor(20_000_000);
        Assert.Empty(win.Screen.FindCells("=50"));
        win.Type("exit\n");
        win.Leave();                   // WIN ends the test that runs, without a question
        Assert.DoesNotContain("DIAG", win.Shell.Run("ps"));
    }

    private static WinSystem Open(ShellSystem shell)
    {
        WinSystem win = WinSystem.Start(shell);
        win.DoubleClick("Diagnostics");
        return win;
    }

    private static void Wait(WinSystem win, string text, long cycles)
    {
        for (long gone = 0; gone < cycles; gone += 5_000_000)
        {
            win.Session.RunFor(5_000_000);
            if (win.Screen.IsGraphic && win.Sees(text))
            {
                return;
            }
        }
        win.Expect(text);
    }
}
