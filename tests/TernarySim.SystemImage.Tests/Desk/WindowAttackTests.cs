using TernarySim.SystemImage.Tests.Kernel;

namespace TernarySim.SystemImage.Tests.Desk;

/// <summary>The kernel side of windows under abuse: bad timing, programs that take all they can get.</summary>
public sealed class WindowAttackTests
{
    /// <summary>
    /// A program that is woken again and again (DESK next to a program that prints) must not keep the turn from
    /// coming round to everybody. HOG stands behind TICK in the process table, THIRD behind HOG.
    /// </summary>
    [Fact]
    public void A_program_that_wakes_often_does_not_starve_those_behind_a_busy_one()
    {
        TestSystem system = TestSystem.Boot(
            ("TICK", "int main(void) { for (;;) __syscall(SYS_SLEEP, 20, 0, 0, 0); }"),
            ("HOG", "int main(void) { for (;;) ; }"),
            ("THIRD", "int main(void) { print(\"third ran\"); return 0; }"));
        system.Session.Type("tick &\n");
        system.Session.RunFor(3_000_000);
        system.Session.Type("hog &\n");
        system.Session.RunFor(3_000_000);
        system.Session.Type("third &\n");
        system.Expect("third ran", 20_000_000);
    }

    /// <summary>Somebody who is woken and works all the time shares the processor with a program that only works.</summary>
    [Fact]
    public void Two_programs_that_wake_each_other_leave_time_for_a_third()
    {
        TestSystem system = TestSystem.Boot(
            ("PING", """
                int main(int argc, char **argv) {
                    int a[2];
                    int b[2];
                    int handles[3];
                    char c = 1;
                    if (argc > 1) {
                        for (;;) { __syscall(SYS_READ, 0, &c, 1, 0); __syscall(SYS_WRITE, 1, &c, 1, 0); }
                    }
                    char *args[3];
                    args[0] = "PING"; args[1] = "x"; args[2] = NULL;
                    __syscall(SYS_PIPE, a, 0, 0, 0);
                    __syscall(SYS_PIPE, b, 0, 0, 0);
                    handles[0] = a[0]; handles[1] = b[1]; handles[2] = -1;
                    __syscall(SYS_SPAWN, "C:\\PING.EXE", args, 1, handles);
                    for (;;) { __syscall(SYS_WRITE, a[1], &c, 1, 0); __syscall(SYS_READ, b[0], &c, 1, 0); }
                }
                """),
            ("COUNT", "int main(void) { int n = 0; while (n < 300000) n++; print(\"counted\"); return 0; }"));
        system.Session.Type("ping &\n");
        system.Session.RunFor(5_000_000);
        system.Session.Type("count\n");
        system.Expect("counted", 40_000_000);
    }

    /// <summary>
    /// OPENER, itself in a window, opens a second one and starts a program there, as FILES does. The manager closes
    /// the new window while the program is still being read from the disk.
    /// </summary>
    [Theory]
    [InlineData("x")]
    [InlineData("xx")]
    [InlineData("xxx")]
    public void A_window_closed_while_its_program_is_loading_takes_the_program_with_it(string turns)
    {
        TestSystem system = TestSystem.Boot(
            ("WM", """
                int main(int argc, char **argv) {
                    struct wininfo info;
                    char *args[2];
                    args[0] = "OPENER"; args[1] = NULL;
                    int w = __syscall(SYS_WINOPEN, 40, 8, 0, 0);
                    int pid = __syscall(SYS_SPAWN, "C:\\OPENER.EXE", args, SPAWN_ON(w), NULL);
                    while (__syscall(SYS_WININFO, w + 1, &info, 0, 0) < 0) __syscall(SYS_WINWAIT, -1, 0, 0, 0);
                    for (int i = length(argv[1]); i > 0; i--) __syscall(SYS_YIELD, 0, 0, 0, 0);      /* until it waits for the disk */
                    __syscall(SYS_WINCLOSE, w + 1, 0, 0, 0);
                    return __syscall(SYS_WAIT, pid, 0, 0, 0);
                }
                """),
            ("OPENER", """
                int main(void) {
                    int w = __syscall(SYS_WINOPEN, 40, 8, 0, 0);
                    if (w < 0) return 1;
                    int pid = __syscall(SYS_SPAWN, "C:\\BIG.EXE", NULL, SPAWN_ON(w), NULL);
                    __syscall(SYS_SLEEP, 300, 0, 0, 0);
                    return pid > 0 ? 2 : pid;
                }
                """),
            ("BIG", "int ballast[20000] = { 1 }; int main(void) { for (int i = 0; ; i++) say(\"big\", ballast[i % 20000]); }"),
            ("STATE", """
                int main(void) {
                    struct meminfo m;
                    struct procinfo p;
                    int n = 0;
                    __syscall(SYS_MEMINFO, &m, 0, 0, 0);
                    while (__syscall(SYS_PROCINFO, n, &p, 0, 0) == 1) n++;
                    say("free", m.free); say("processes", n);
                    return 0;
                }
                """));
        system.Run("state");
        string before = State(system);
        system.Session.Type($"wm {turns}\n");
        system.Expect(turns == "x" ? "exit=-5" : "exit=");     // later it may have been started and ended already
        system.Session.RunFor(3_000_000);

        system.Run("state");
        Assert.Equal(before, State(system));
    }

    /// <summary>The one who opened a window for a program that then could not be started takes it back.</summary>
    [Fact]
    public void Who_opened_an_empty_window_may_close_it_but_no_other()
    {
        TestSystem system = TestSystem.Boot(
            ("WM", """
                int main(void) {
                    struct wininfo info;
                    char *args[2];
                    args[0] = "OPENER"; args[1] = NULL;
                    int w = __syscall(SYS_WINOPEN, 40, 8, 0, 0);
                    int pid = __syscall(SYS_SPAWN, "C:\\OPENER.EXE", args, SPAWN_ON(w), NULL);
                    int code = __syscall(SYS_WAIT, pid, 0, 0, 0);
                    int gone = __syscall(SYS_WININFO, w + 1, &info, 0, 0);
                    return code == 0 && gone == -2 ? 55 : 56;
                }
                """),
            ("OPENER", """
                int main(void) {
                    int w = __syscall(SYS_WINOPEN, 40, 8, 0, 0);
                    if (__syscall(SYS_WINCLOSE, w - 1, 0, 0, 0) == 0) return 1;     /* our own window: only the manager may */
                    if (__syscall(SYS_SPAWN, "C:\\NONE.EXE", NULL, SPAWN_ON(w), NULL) >= 0) return 2;
                    return __syscall(SYS_WINCLOSE, w, 0, 0, 0);
                }
                """));
        system.Session.Type("wm\n");
        system.Expect("exit=55");
    }

    /// <summary>A program in the background would share the keys of its screen with the shell.</summary>
    [Fact]
    public void A_background_program_cannot_become_the_window_manager()
    {
        TestSystem system = TestSystem.Boot(("BACK", "int main(void) { say(\"open\", __syscall(SYS_WINOPEN, 40, 8, 0, 0)); return 0; }"));
        system.Session.Type("back &\n");
        system.Expect("open=-5");
    }

    /// <summary>A program that never reads its keys must not lock the window manager out.</summary>
    [Fact]
    public void Keys_of_the_manager_pass_a_window_whose_queue_is_full()
    {
        TestSystem system = TestSystem.Boot(
            ("WM", """
                int main(void) {
                    int keys[1];
                    char *args[2];
                    args[0] = "DEAF"; args[1] = NULL;
                    keys[0] = 107;
                    int w = __syscall(SYS_WINOPEN, 40, 8, 0, 0);
                    __syscall(SYS_WINKEYS, keys, 1, 0, 0);
                    __syscall(SYS_WINFOCUS, w, 0, 0, 0);
                    __syscall(SYS_SPAWN, "C:\\DEAF.EXE", args, SPAWN_ON(w), NULL);
                    return KEY_CODE(__syscall(SYS_READKEY, 1, 0, 0, 0));
                }
                """),
            ("DEAF", "int main(void) { for (;;) ; }"));
        system.Session.Type("wm\n");
        system.Session.RunFor(5_000_000);
        for (int i = 0; i < 120; i++)
        {
            system.Session.Type("x");
        }
        system.Session.RunFor(10_000_000);
        system.Session.Press(107);
        system.Expect("exit=107");
    }

    private static string State(TestSystem system)
    {
        string screen = system.Screen;
        return screen[screen.LastIndexOf("free=", StringComparison.Ordinal)..screen.LastIndexOf("exit=", StringComparison.Ordinal)];
    }
}
