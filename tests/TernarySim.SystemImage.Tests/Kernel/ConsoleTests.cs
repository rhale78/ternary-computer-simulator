using TernarySim.Machine;

namespace TernarySim.SystemImage.Tests.Kernel;

public sealed class ConsoleTests
{
    private const string Echo = """
        int main(void) {
            char line[100];
            for (;;) {
                print("? ");
                int n = __syscall(SYS_READ, 0, line, 99, 0);
                if (n <= 0) return n;
                line[n - 1] = 0;
                print("<"); print(line); print(">\n");
            }
        }
        """;

    private const int Left = 37;
    private const int Up = 38;
    private const int Home = 36;
    private const int Delete = 46;

    [Fact]
    public void Line_editing_and_history()
    {
        TestSystem system = TestSystem.Boot(("ECHO", Echo));
        system.Session.Type("echo\nhelo");
        system.Session.Press(Left);
        system.Session.Type("l\n");
        system.Expect("<hello>");
        system.Session.Type("Xworld");
        system.Session.Press(Home);
        system.Session.Press(Delete);
        system.Session.Type("\n");
        system.Expect("<world>");
        system.Session.Press(Up);
        system.Session.Press(Up);
        system.Session.Type("!!\b\n");
        system.Expect("<hello!>");
        system.Session.Press('Z', ctrl: true);
        system.Expect("exit=0");
    }

    [Fact]
    public void A_long_line_wraps_and_scrolls_at_the_bottom()
    {
        TestSystem system = TestSystem.Boot(("ECHO", Echo));
        string text = string.Concat(Enumerable.Range(0, 95).Select(i => (char)('a' + (i % 26))));
        system.Session.Type("echo\n" + string.Concat(Enumerable.Repeat("\n", 0)));
        for (int i = 0; i < 12; i++)
        {
            system.Session.Type("x\n");
        }
        system.Session.Type(text);
        Assert.True(system.Session.RunUntil(s => s.Screen.Replace("\n", string.Empty).Contains("? " + text), 50_000_000), system.Screen);
    }

    [Fact]
    public void Escape_sequences_move_colour_and_clear()
    {
        TestSystem system = TestSystem.Boot(("ANSI", """
            int main(void) {
                struct coninfo c;
                print("\e[2J\e[5;10Hhere\e[31;44mred\e[0m");
                print("\e[10;1Habcdef\e[3D\e[K");
                print("\e[1;4;97mbold\e[0m\e[7mswap\e[0m");
                print("\e[12;1H\e[3;9mlean\e[23;29mup");
                print("\e[20;1Htab\tstop\e[?25l");
                __syscall(SYS_CONINFO, &c, 0, 0, 0);
                print("\e[22;1H");
                say("row", c.row);
                say("col", c.col);
                __syscall(SYS_READKEY, 1, 0, 0, 0);
                return 0;
            }
            """));
        system.Session.Type("ansi\n");
        system.Expect("col=12");
        string[] lines = system.Screen.Split('\n');
        Assert.Equal("         herered", lines[4]);
        Assert.Equal("abcboldswap", lines[9]);
        Assert.Equal("tab     stop", lines[19]);
        Assert.Contains("row=19", system.Screen);
        Assert.Equal(-4 + (27 * -12), Attribute(system, 4, 13));                        // dark red on dark blue
        Assert.Equal(13 - 351 + (729 * (9 + 1)), Attribute(system, 9, 3));              // white, bold, underlined
        Assert.Equal(0 - 351 + (729 * (-3 - 1)), Attribute(system, 11, 0));             // leaning, struck through
        Assert.Equal(0 - 351, Attribute(system, 11, 4));
        Assert.Equal(-13, Attribute(system, 9, 7));                                     // black on grey
        Assert.Equal(-1, system.Session.Computer.Video.Shape);
    }

    [Fact]
    public void Output_scrolls_and_the_cursor_follows()
    {
        TestSystem system = TestSystem.Boot(("LINES", "int main(void) { for (int i = 1; i <= 60; i++) say(\"line\", i); return 0; }"));
        system.Run("lines");
        system.Expect("exit=0\nready0>");
        string[] lines = system.Screen.Split('\n');
        Assert.Equal("ready0>", lines[24]);
        Assert.Equal("exit=0", lines[23]);
        Assert.Equal("line=60", lines[22]);
        Assert.Equal("line=38", lines[0]);
        Assert.Equal((24 * 80) + 7, system.Session.Computer.Video.Cursor);
    }

    /// <summary>A long text in one write scrolls many lines at once; the result must not differ from single steps.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(3000)]
    public void One_large_write_gives_the_same_screen_as_many_small_ones(int step)
    {
        TestSystem system = TestSystem.Boot(("BLOCK", """
            char text[3000];
            int n;
            void add(char *s) { while (*s) text[n++] = *s++; }
            int main(int argc, char **argv) {
                int step = argv[1][0] == '1' ? 1 : 3000;
                for (int i = 0; i < 60; i++) {
                    text[n++] = 'a' + i % 26;
                    if (i % 7 == 0) for (int j = 0; j < 100; j++) text[n++] = '0' + j % 10;
                    if (i % 5 == 0) add("\e[33mcolour\e[0m");
                    if (i == 40) add("\e[3;5Hjump\e[25;1H");
                    text[n++] = '\n';
                }
                for (int at = 0; at < n; at += step) __syscall(SYS_WRITE, 1, text + at, n - at < step ? n - at : step, 0);
                return 0;
            }
            """));
        system.Session.Type($"block {step}\n");
        system.Expect("exit=0\nready0>");
        List<string> expected = [];
        for (int i = 0; i < 60; i++)
        {
            string line = (char)('a' + (i % 26))
                + (i % 7 == 0 ? string.Concat(Enumerable.Range(0, 100).Select(j => (char)('0' + (j % 10)))) : string.Empty)
                + (i % 5 == 0 ? "colour" : string.Empty);
            expected.AddRange(line.Length > 80 ? [line[..80], line[80..]] : [line]);
        }
        string[] lines = system.Screen.Split('\n');
        Assert.Equal(expected[^19..], lines[4..23]);
    }

    [Fact]
    public void A_full_width_line_leaves_no_empty_line_behind()
    {
        TestSystem system = TestSystem.Boot(("WIDE", """
            int main(void) {
                char line[81];
                for (int i = 0; i < 80; i++) line[i] = '=';
                line[80] = '\n';
                __syscall(SYS_WRITE, 1, line, 81, 0);
                print("next\n");
                return 0;
            }
            """));
        system.Run("wide");
        Assert.Contains(new string('=', 80) + "\nnext\n", system.Screen);
    }

    [Fact]
    public void Graphics_mode_belongs_to_its_console_and_ends_with_the_program()
    {
        TestSystem system = TestSystem.Boot(("DRAW", """
            int main(void) {
                __syscall(SYS_SETMODE, 1, 0, 0, 0);
                __syscall(SYS_READKEY, 1, 0, 0, 0);
                return 0;
            }
            """));
        VideoDevice video = system.Session.Computer.Video;
        system.Session.Type("draw\n");
        Assert.True(system.Session.RunUntil(_ => video.Mode == 1 && video.Start == 19683, 10_000_000));
        system.Session.RunFor(1_000_000);
        system.Session.Press(98, alt: true);
        Assert.True(system.Session.RunUntil(_ => video.Mode == 0 && video.Start == HeadlessSession.TextPages + 8748, 10_000_000));
        system.Session.Press(96, alt: true);
        Assert.True(system.Session.RunUntil(_ => video.Mode == 1 && video.Start == 19683, 10_000_000));
        system.Session.Type(" ");
        Assert.True(system.Session.RunUntil(_ => video.Mode == 0 && video.Start == HeadlessSession.TextPages, 10_000_000));
        system.Expect("exit=0");
    }

    [Fact]
    public void Nothing_typed_ahead_is_lost_when_the_queue_is_full()
    {
        TestSystem system = TestSystem.Boot(("SLOW", """
            int main(void) {
                int n = 0;
                int sum = 0;
                __syscall(SYS_SLEEP, 500, 0, 0, 0);
                while (n < 300) { int key = __syscall(SYS_READKEY, 1, 0, 0, 0); sum += KEY_CHAR(key) * (n % 7); n++; }
                say("sum", sum);
                return 0;
            }
            """));
        string text = string.Concat(Enumerable.Range(0, 300).Select(i => (char)('a' + (i % 26))));
        int sum = text.Select((c, i) => c * (i % 7)).Sum();
        system.Session.Type("slow\n" + text);
        system.Expect($"sum={sum}\n");
    }

    /// <summary>
    /// A fine picture leaves the text pages alone, brings its own colours along, and gives the text its colours back. A program that nobody
    /// sees changes only its own colours. The mouse is told in the pixels of the picture although it did not move.
    /// </summary>
    [Fact]
    public void Fine_graphics_and_text_screens_do_not_disturb_each_other()
    {
        TestSystem system = TestSystem.Boot(("FINE", """
            int main(void) {
                struct mouse m;
                int *picture = (int *)1505750;
                __syscall(SYS_SETMODE, 2, 0, 0, 0);
                int black = picture[0] == -193710244 && picture[52487] == -193710244;
                for (int i = 0; i < 52488; i++) picture[i] = i;
                __syscall(SYS_MOUSE, &m, 0, 0, 0);
                __out(44, -8); __out(43, 1000);
                __syscall(SYS_READKEY, 1, 0, 0, 0);
                __out(44, 7);
                __syscall(SYS_SLEEP, 500, 0, 0, 0);
                __out(43, 2000);
                __syscall(SYS_READKEY, 1, 0, 0, 0);
                __syscall(SYS_SETMODE, 0, 0, 0, 0);
                say("black", black); say("x", m.px); say("y", m.py);
                return 0;
            }
            """));
        Computer computer = system.Session.Computer;
        VideoDevice video = computer.Video;
        bool Shows(int mode, int start) => system.Session.RunUntil(_ => video.Mode == mode && video.Start == start, 10_000_000);
        short[] colours = [.. video.Palette];
        Assert.True(system.Session.RunUntil(s => s.ConsoleText(2).Contains("ready2>")));
        string before = system.Session.ConsoleText(2);
        computer.Mouse.Update(12, 7, 100, 50, 0);
        system.Session.Type("fine\n");
        Assert.True(Shows(2, -MemorySystem.VramMax));
        Assert.True(system.Session.RunUntil(_ => video.Palette[5] == 1000, 20_000_000));
        Assert.Equal(before, system.Session.ConsoleText(2));

        // Alt+F3: text in its own colours. Meanwhile the program behind it changes another one of its colours.
        system.Session.Type(" ");
        system.Session.RunFor(500_000);
        system.Session.Press(98, alt: true);
        Assert.True(Shows(0, HeadlessSession.TextPages + 8748));
        system.Session.RunFor(5_000_000);
        Assert.Equal(colours, video.Palette);
        system.Session.Press(96, alt: true);
        Assert.True(Shows(2, -MemorySystem.VramMax));
        system.Session.RunFor(100_000);
        Assert.Equal((1000, 2000), (video.Palette[5], video.Palette[20]));
        Assert.Equal(52_487, computer.Memory.ReadWord(MemorySystem.VramCentre - MemorySystem.VramMax + 104_974));

        system.Session.Type(" ");
        Assert.True(Shows(0, HeadlessSession.TextPages));
        system.Expect("exit=0");
        Assert.Equal(colours, video.Palette);
        Assert.Contains("black=1\nx=268\ny=151", system.Screen);
    }

    [Fact]
    public void The_mouse_is_read_through_its_console()
    {
        TestSystem system = TestSystem.Boot(("MOUSE", """
            int main(void) {
                struct mouse m;
                print("move\n");
                do { __syscall(SYS_SLEEP, 10, 0, 0, 0); __syscall(SYS_MOUSE, &m, 0, 0, 0); } while (m.buttons == 0);
                say("col", m.col); say("row", m.row); say("buttons", m.buttons); say("wheel", m.wheel);
                __syscall(SYS_MOUSE, &m, 0, 0, 0);
                return m.wheel;
            }
            """));
        system.Session.Type("mouse\n");
        system.Expect("move");
        system.Session.Computer.Mouse.Update(12, 7, 40, 50, 3, 2);
        system.Expect("exit=0");
        Assert.Contains("col=12\nrow=7\nbuttons=3\nwheel=2", system.Screen);
    }

    private static int Attribute(TestSystem system, int row, int column)
    {
        return system.Session.Computer.Memory.ReadTryte(MemorySystem.VramCentre + HeadlessSession.TextPages + (2 * ((row * 80) + column)) + 1);
    }
}
