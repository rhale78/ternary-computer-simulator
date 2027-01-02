using TernarySim.Machine;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>dos_wait_until and AT: programs that sleep until the clock U23 shows a time.</summary>
public sealed class WaitUntilTests
{
    private static readonly DateTime Start = new DateTime(2026, 12, 26, 13, 44, 0);

    private const string Head = """
        #include <stdio.h>
        #include <string.h>
        #include <dos.h>
        struct datetime t;
        struct datetime *at(int hour, int minute, int second) { dos_gettime(&t); t.hour = hour; t.minute = minute; t.second = second; return &t; }
        void now(const char *what) { struct datetime n; dos_gettime(&n); printf("%s %02d:%02d:%02d\n", what, n.hour, n.minute, n.second); }

        """;

    [Fact]
    public void A_program_sleeps_until_the_time_has_come_and_not_a_second_longer()
    {
        ShellSystem shell = ShellSystem.BootAt(Start, (@"C:\W.EXE", Head + """
            int main(void) {
                now("from");
                printf("%d\n", dos_wait_until(at(14, 0, 3)));
                now("to");
                printf("%d\n", dos_wait_until(at(14, 0, 1)));
                now("still");
                return 0;
            }
            """));
        shell.Run("time 14:00");
        string text = shell.Run("w");
        Assert.Matches("from 14:00:0[0-2]\n0\nto 14:00:0[34]\n0\nstill 14:00:0[34]", text);
    }

    /// <summary>The alarm interrupts. Until 2026-12-26 the kernel looked once a second, and a program could be a second late.</summary>
    [Fact]
    public void A_program_is_awake_at_the_beginning_of_the_second()
    {
        ShellSystem shell = ShellSystem.BootAt(Start, (@"C:\W.EXE", Head + """
            #include <time.h>
            int main(void) {
                int least = 1000;
                for (int i = 0; i < 3; i++) {
                    dos_gettime(&t);
                    int s = t.second;
                    dos_sleep(130);
                    dos_wait_until(at(t.hour, t.minute, t.second + 2));
                    clock_t begin = clock();
                    s = t.second;
                    do dos_gettime(&t); while (t.second == s);
                    int left = (int)((clock() - begin) * 1000 / CLOCKS_PER_SEC);
                    if (left < least) least = left;
                }
                printf("%d %s\n", least, least > 950 ? "early" : "late");
                return 0;
            }
            """));
        Assert.EndsWith("early", shell.Run("w"));
    }

    /// <summary>Two programs wait for different times. The parent sets the clock back and then forward, past one of them and past both.</summary>
    [Fact]
    public void The_clock_may_be_set_forward_and_back_meanwhile()
    {
        ShellSystem shell = ShellSystem.BootAt(Start, (@"C:\W.EXE", Head + """
            int main(int argc, char **argv) {
                if (argc > 1) {
                    int result = dos_wait_until(at(argv[1][0] == 'a' ? 12 : 15, 0, 0));
                    printf("%s %d\n", argv[1], result);
                    return 0;
                }
                dos_settime(at(10, 0, 0));
                int b = spawnl(P_NOWAIT, "C:\\W.EXE", "W", "b", NULL);
                dos_sleep(300);
                int a = spawnl(P_NOWAIT, "C:\\W.EXE", "W", "a", NULL);
                dos_sleep(1500);
                dos_settime(at(8, 0, 0));
                dos_sleep(1500);
                printf("back\n");
                dos_settime(at(12, 30, 0));
                dos_sleep(1500);
                printf("past a\n");
                dos_settime(at(9, 0, 0));
                dos_sleep(1500);
                printf("back again\n");
                dos_settime(at(16, 0, 0));
                dos_sleep(1500);
                printf("past b\n");
                return 0;
            }
            """));
        Assert.Equal("back\na 0\npast a\nback again\nb 0\npast b", shell.Run("w"));
    }

    [Fact]
    public void Times_that_do_not_exist_are_refused()
    {
        ShellSystem shell = ShellSystem.BootAt(Start, (@"C:\W.EXE", Head + """
            int main(void) {
                int a = dos_wait_until(NULL);
                int b = dos_wait_until(at(24, 0, 0));
                at(1, 0, 0); t.year = 2027; t.month = 2; t.day = 29;
                printf("%d %d %d %d\n", a, b, dos_wait_until(&t), dos_wait_until((struct datetime *)-1000000));
                return 0;
            }
            """));
        Assert.Equal("-13 -13 -13 -13", shell.Run("w"));
    }

    [Fact]
    public void At_runs_a_command_once_when_the_host_reaches_the_time()
    {
        ShellSystem shell = ShellSystem.BootAt(Start);
        shell.Session.Type("cls\nat 13:45 echo ding \"a b\"\n");
        shell.Expect("Waiting until 2026-12-26 13:45:00");
        shell.Session.RunFor(20_000_000);
        Assert.DoesNotContain("\nding", shell.Screen, StringComparison.Ordinal);
        shell.Host!.Start += TimeSpan.FromMinutes(1);
        shell.Expect("\nding \"a b\"");
        shell.Session.RunFor(20_000_000);
        Assert.Single(shell.Screen.Split('\n'), (string l) => l.StartsWith("ding", StringComparison.Ordinal));
    }

    [Fact]
    public void At_takes_a_date_and_works_in_the_background()
    {
        ShellSystem shell = ShellSystem.BootAt(Start);
        shell.Run("at 12-31-2026 23:59:59 echo old year >c:\\t\\a.txt &");
        // It writes whenever it gets its turn. Right after the next cls would look like a screen that was not cleared.
        shell.Expect("Waiting until 2026-12-31 23:59:59");
        shell.Run("date 12-31-2026");
        Assert.DoesNotContain("old", shell.Run("type c:\\t\\a.txt"), StringComparison.Ordinal);
        shell.Run("time 23:59:58");
        shell.Session.RunFor(20_000_000);
        shell.Session.Type("\n");
        shell.Expect("at has ended");
        Assert.Contains("old year", shell.Run("type c:\\t\\a.txt"), StringComparison.Ordinal);
        Assert.Contains("2027-01-01", shell.Run("date"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("at 13:00 echo x", "Waiting until 2026-12-27 13:00:00")]
    [InlineData("at 13 echo x", "Waiting until 2026-12-27 13:00:00")]
    public void At_means_tomorrow_when_the_time_has_passed_today_and_ctrl_c_ends_it(string command, string expected)
    {
        ShellSystem shell = ShellSystem.BootAt(Start);
        shell.Session.Type("cls\n" + command + "\n");
        shell.Expect(expected);
        shell.Session.Press('C', '\u0003', ctrl: true);
        Assert.True(shell.Session.RunUntil((HeadlessSession s) => s.Screen.TrimEnd().EndsWith(@"C:\>", StringComparison.Ordinal), 50_000_000), shell.Screen);
        Assert.DoesNotContain("\nx", shell.Screen, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("at", "Write it like")]
    [InlineData("at 13:45", "Write it like")]
    [InlineData("at noon echo x", "Write it like")]
    [InlineData("at 25:00 echo x", "Write it like")]
    [InlineData("at 2-29-2027 13:45 echo x", "Write it like")]
    [InlineData("at 12-25-2026 13:45 echo x", "has passed")]
    public void At_refuses_nonsense(string command, string expected)
    {
        ShellSystem shell = ShellSystem.BootAt(Start);
        string text = shell.Run(command);
        Assert.Contains(expected, text, StringComparison.Ordinal);
        Assert.DoesNotContain("\nx", text, StringComparison.Ordinal);
    }

    /// <summary>The chip counts by itself: the same calls, no host.</summary>
    [Fact]
    public void It_works_while_the_chip_counts_the_seconds_itself()
    {
        ShellSystem shell = ShellSystem.BootAt(Start);
        shell.Session.Computer.Clock.Sync = ClockSync.Never;
        shell.Run("time 23:59:57");
        shell.Session.Type("cls\nat 0:00:01 date\n");
        shell.Expect("Today is Sun 2026-12-27", 40_000_000);
    }
}
