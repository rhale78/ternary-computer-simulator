using TernarySim.Machine;
using TernarySim.SystemImage.Tests.Kernel;

namespace TernarySim.SystemImage.Tests.Desk;

/// <summary>The system calls 46 to 52, used by a window manager of a few lines, without the C library and without DESK.</summary>
public sealed class WindowCallTests
{
    /// <summary>Opens one window, starts a program in it and shows the page at column 10, row 5, for as long as the program runs.</summary>
    private const string Manager = """
        int window;
        struct wininfo info;
        int start(int w, char *path, char *argument) {
            char *args[3];
            args[0] = path; args[1] = argument; args[2] = NULL;
            return __syscall(SYS_SPAWN, path, args, SPAWN_ON(w), NULL);
        }
        void show(void) {
            __syscall(SYS_WININFO, window, &info, 100, 0);
            int *to = (int *)(1594323 + 75452 + 2 * (5 * 80 + 10));
            int *from = (int *)info.page;
            for (int row = 0; row < info.rows; row++) {
                for (int col = 0; col < info.cols; col++) to[row * 80 + col] = from[row * 80 + col];
            }
        }
        """;

    private const string Main = Manager + """
        int main(int argc, char **argv) {
            int keys[1];
            int flags;
            window = __syscall(SYS_WINOPEN, 30, 8, 0, 0);
            if (window < 0) return window;
            keys[0] = 'Q' + 243 * MOD_ALT;
            __syscall(SYS_WINKEYS, keys, 1, 0, 0);
            __syscall(SYS_WINFOCUS, window, 10, 5, 0);
            int pid = start(window, argv[1], argv[2]);
            if (pid < 0) return pid;
            for (;;) {
                flags = __syscall(SYS_WINWAIT, -1, 0, 0, 0);
                show();
                int key = __syscall(SYS_READKEY, 0, 0, 0, 0);
                if (KEY_CODE(key) == 'Q') return 77;
                if (KEY_CODE(key) == 'S') __syscall(SYS_WINSIZE, window, 20, 4, 0);
                if (info.front == 0) break;
            }
            return __syscall(SYS_WAIT, pid, 0, 0, 0);
        }
        """;

    private const string Talker = """
        int main(void) {
            struct coninfo c;
            char line[50];
            __syscall(SYS_CONINFO, &c, 0, 0, 0);
            say("cols", c.cols); say("rows", c.rows); say("console", c.console);
            print("name? ");
            int n = __syscall(SYS_READ, 0, line, 49, 0);
            line[n - 1] = 0;
            print("hello "); print(line);
            return 9;
        }
        """;

    /// <summary>A manager that was busy takes clicks later than they came. Two slow ones must not look like a double click then.</summary>
    [Fact]
    public void A_click_that_waited_keeps_the_time_at_which_it_came()
    {
        TestSystem system = TestSystem.Boot(("WM", Manager + """
            int main(void) {
                struct mouse m;
                int at[5];
                window = __syscall(SYS_WINOPEN, 30, 8, 0, 0);
                __syscall(SYS_SETMODE, 2, 0, 0, 0);
                __syscall(SYS_SLEEP, 3000, 0, 0, 0);
                for (int i = 0; i < 5; i++) {
                    __syscall(SYS_MOUSE, &m, 0, 0, 0);
                    at[i] = __syscall(SYS_MOUSETIME, 0, 0, 0, 0) + 100000 * m.buttons;
                }
                int now = __syscall(SYS_MILLIS, 0, 0, 0, 0);
                __syscall(SYS_SETMODE, 0, 0, 0, 0);
                say("held", at[1] - at[0]); say("pause", at[2] - at[1]); say("again", at[3] - at[2]); say("last", now - at[4]); say("done", 1);
                __syscall(SYS_SLEEP, 1000, 0, 0, 0);       /* the screen is cleared when a manager ends */
                return 0;
            }
            """));
        MouseDevice mouse = system.Session.Computer.Mouse;
        system.Session.Type("wm\n");
        system.Session.RunFor(5_000_000);
        Assert.Equal(2, system.Session.Computer.Video.Mode);
        foreach (int buttons in new[] { 1, 0, 1, 0 })
        {
            mouse.Update(5, 5, 50, 50, buttons);
            system.Session.RunFor(buttons == 1 ? 500_000 : 5_000_000 / 2);
        }
        system.Expect("done=");
        string text = system.Screen;
        int Number(string name) => int.Parse(System.Text.RegularExpressions.Regex.Match(text, name + @"=(-?\d+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(Number("held") + 100_000, 95, 105);
        Assert.InRange(Number("pause") - 100_000, 495, 505);
        Assert.InRange(Number("again") + 100_000, 95, 105);
        Assert.InRange(Number("last"), 0, 10);      // nothing waits any more: the mouse is as it is now
    }

    [Fact]
    public void A_program_talks_through_a_window_of_its_own_size()
    {
        TestSystem system = TestSystem.Boot(("WM", Main), ("TALK", Talker));
        system.Session.Type("wm C:\\TALK.EXE\n");
        system.Expect("name?");
        string[] lines = system.Screen.Split('\n');
        Assert.Equal("cols=30", lines[5][10..]);
        Assert.Equal("rows=8", lines[6][10..]);
        Assert.Equal("console=3", lines[7][10..]);
        system.Session.Type("Ternary\n");
        system.Expect("hello Ternary");
        system.Expect("exit=9");
    }

    [Fact]
    public void Text_wraps_and_scrolls_at_the_edge_of_the_window()
    {
        TestSystem system = TestSystem.Boot(("WM", Main), ("LONG", """
            int main(void) {
                for (int i = 0; i < 20; i++) say("line", i);
                print("0123456789012345678901234567890123456789");
                __syscall(SYS_READKEY, 1, 0, 0, 0);
                return 0;
            }
            """));
        system.Session.Type("wm C:\\LONG.EXE\n");
        system.Expect("line=19");
        system.Session.RunFor(500_000);
        string[] lines = system.Screen.Split('\n');
        Assert.Equal("line=14", lines[5][10..]);
        Assert.Equal("line=19", lines[10][10..]);
        Assert.Equal("012345678901234567890123456789", lines[11][10..]);
        Assert.Equal("0123456789", lines[12][10..]);
    }

    [Fact]
    public void Direct_writes_into_the_page_are_noticed()
    {
        TestSystem system = TestSystem.Boot(("WM", Main), ("DIRECT", """
            int main(void) {
                struct coninfo c;
                __syscall(SYS_CONINFO, &c, 0, 0, 0);
                int *cell = (int *)c.page;
                for (int i = 0; ; i++) {
                    int key = __syscall(SYS_READKEY, 1, 0, 0, 0);
                    cell[2 * 80 + i] = KEY_CHAR(key);
                }
            }
            """));
        system.Session.Type("wm C:\\DIRECT.EXE\n");
        system.Session.RunFor(3_000_000);
        system.Session.Type("abc");
        system.Expect("          abc");
    }

    [Fact]
    public void Own_keys_go_to_the_manager_and_its_end_closes_everything()
    {
        TestSystem system = TestSystem.Boot(("WM", Main), ("TALK", Talker), ("MEMORY", """
            int main(void) {
                struct meminfo m;
                struct procinfo p;
                int n = 0;
                __syscall(SYS_MEMINFO, &m, 0, 0, 0);
                while (__syscall(SYS_PROCINFO, n, &p, 0, 0) == 1) n++;
                say("free", m.free); say("kernel", m.kernel); say("processes", n);
                return 0;
            }
            """));
        system.Session.Type("wm C:\\TALK.EXE\n");       // a place in the process table keeps its kernel stack
        system.Expect("name?");
        system.Session.Type("x\n");
        system.Expect("exit=9");
        string before = Memory(system);
        system.Session.Type("wm C:\\TALK.EXE\n");
        system.Expect("name?");
        system.Session.Press('Q', alt: true);
        system.Expect("exit=77");
        Assert.DoesNotContain("name?", system.Screen);
        Assert.Equal(before, Memory(system));
        system.Session.Type("wm C:\\TALK.EXE\n");
        system.Expect("console=3");
    }

    [Fact]
    public void A_killed_manager_takes_its_windows_with_it()
    {
        TestSystem system = TestSystem.Boot(("WM", Main), ("LOOP", """
            int main(void) {
                struct coninfo c;
                __syscall(SYS_CONINFO, &c, 0, 0, 0);
                for (int i = 0; ; i++) *(int *)c.page = 'x';
            }
            """), ("KILLWM", """
            int main(void) {
                struct procinfo p;
                for (int i = 0; __syscall(SYS_PROCINFO, i, &p, 0, 0) == 1; i++) {
                    if (p.name[0] == 'W' && p.name[1] == 'M') return __syscall(SYS_KILL, p.pid, 0, 0, 0);
                }
                return 1;
            }
            """), ("COUNT", """
            int main(void) {
                struct procinfo p;
                int n = 0;
                while (__syscall(SYS_PROCINFO, n, &p, 0, 0) == 1) n++;
                return n;
            }
            """));
        system.Run("count", 6);
        system.Session.Type("wm C:\\LOOP.EXE\n");
        system.Expect("    x");
        system.Session.Press(97, alt: true);
        system.Expect("ready1>");
        system.Session.Type("killwm\n");
        system.Expect("exit=0");
        system.Session.Press(96, alt: true);
        system.Expect("exit=-11");
        Assert.DoesNotContain("x\n", system.Screen.Split("exit")[0]);
        system.Session.RunFor(1_000_000);              // a program that was killed ends when its next turn comes
        system.Run("count", 6);
    }

    [Fact]
    public void Ctrl_c_ends_the_program_in_the_window_and_not_the_manager()
    {
        TestSystem system = TestSystem.Boot(("WM", Main), ("TALK", Talker));
        system.Session.Type("wm C:\\TALK.EXE\n");
        system.Expect("name?");
        system.Session.Press('C', ctrl: true);
        system.Expect("exit=-11");
    }

    [Fact]
    public void A_smaller_window_keeps_the_row_with_the_cursor()
    {
        TestSystem system = TestSystem.Boot(("WM", Main.Replace("keys[0] = 'Q'", "keys[0] = 'S'")), ("ASK", """
            int main(void) {
                struct coninfo c;
                for (int i = 0; i < 7; i++) say("line", i);
                for (;;) {
                    int key = __syscall(SYS_READKEY, KEY_OR_MOUSE, 0, 0, 0);
                    __syscall(SYS_CONINFO, &c, 0, 0, 0);
                    if (key == 0) { print("size "); number(c.cols); print("x"); number(c.rows); }
                }
            }
            """));
        system.Session.Type("wm C:\\ASK.EXE\n");
        system.Expect("line=6");
        system.Session.Press('S', alt: true);
        system.Expect("size 20x4");
        system.Session.RunFor(500_000);
        string[] lines = system.Screen.Split('\n');
        Assert.Equal("line=4", lines[5][10..]);
        Assert.Equal("size 20x4", lines[8][10..]);
    }

    [Fact]
    public void Graphics_take_the_whole_screen_and_give_it_back()
    {
        TestSystem system = TestSystem.Boot(("WM", Main), ("PICTURE", """
            int main(void) {
                print("before");
                __syscall(SYS_SETMODE, 1, 0, 0, 0);
                __syscall(SYS_READKEY, 1, 0, 0, 0);
                __syscall(SYS_SETMODE, 0, 0, 0, 0);
                print(" after");
                __syscall(SYS_READKEY, 1, 0, 0, 0);
                return 4;
            }
            """));
        system.Session.Type("wm C:\\PICTURE.EXE\n");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode == 1, 50_000_000), system.Describe());
        system.Session.RunFor(200_000);
        system.Session.Type("x");
        system.Expect("before after");
        Assert.Equal(0, system.Session.Computer.Video.Mode);
        system.Session.Type("x");
        system.Expect("exit=4");
    }

    [Fact]
    public void The_mouse_reaches_the_window_in_its_own_coordinates()
    {
        TestSystem system = TestSystem.Boot(("WM", Main), ("MOUSE", """
            int main(void) {
                struct mouse m;
                for (;;) {
                    __syscall(SYS_READKEY, KEY_OR_MOUSE, 0, 0, 0);
                    __syscall(SYS_MOUSE, &m, 0, 0, 0);
                    if (m.buttons) { number(m.col); print(","); number(m.row); print(" "); }
                }
            }
            """));
        system.Session.Type("wm C:\\MOUSE.EXE\n");
        system.Session.RunFor(5_000_000);
        MouseDevice mouse = system.Session.Computer.Mouse;
        mouse.Update(12, 6, 0, 0, 1);
        system.Expect("2,1");
        mouse.Update(5, 6, 0, 0, 1);        // still held, so it stays with the window, at the edge
        system.Expect("0,1");
        mouse.Update(5, 6, 0, 0, 0);
        mouse.Update(50, 20, 0, 0, 0);
        system.Session.RunFor(500_000);
        mouse.Update(50, 20, 0, 0, 1);      // outside
        system.Session.RunFor(500_000);
        Assert.DoesNotContain("29,", system.Screen);
    }

    [Fact]
    public void Wrong_arguments_are_refused()
    {
        TestSystem system = TestSystem.Boot(("WRONG", """
            int main(void) {
                struct wininfo info;
                say("a", __syscall(SYS_WINOPEN, 81, 5, 0, 0));
                say("b", __syscall(SYS_WINOPEN, 5, 0, 0, 0));
                say("c", __syscall(SYS_WINCLOSE, 3, 0, 0, 0));
                say("d", __syscall(SYS_WININFO, 0, &info, 0, 0));
                say("e", __syscall(SYS_WININFO, 100000, &info, 0, 0));
                say("f", __syscall(SYS_WINWAIT, 0, 0, 0, 0));
                say("g", __syscall(SYS_WINKEYS, &info, 28, 0, 0));
                say("h", __syscall(SYS_SPAWN, "C:\\COMMAND.EXE", NULL, SPAWN_ON(5), NULL));
                int n = 0;
                while (__syscall(SYS_WINOPEN, 10, 5, 0, 0) > 0) n++;
                say("opened", n);
                say("i", __syscall(SYS_WININFO, 3, 5, 0, 0));
                say("j", __syscall(SYS_WINFOCUS, 12, 0, 0, 0));
                __syscall(SYS_WRITE, 2, "", 0, 0);
                __syscall(SYS_READKEY, 1, 0, 0, 0);
                return 0;
            }
            """));
        system.Session.Type("wrong\n");
        system.Expect("j=-2\n");
        foreach (string line in (string[])["a=-13", "b=-13", "c=-2", "d=-2", "e=-2", "f=-5", "g=-13", "h=-5", "opened=9", "i=-13", "j=-2"])
        {
            Assert.Contains(line + "\n", system.Screen);
        }
    }

    private static string Memory(TestSystem system)
    {
        system.Session.Type("\n");
        system.Session.RunFor(20_000_000);
        system.Run("memory");
        string screen = system.Screen;
        return screen[screen.LastIndexOf("free=", StringComparison.Ordinal)..screen.LastIndexOf("exit=", StringComparison.Ordinal)];
    }
}
