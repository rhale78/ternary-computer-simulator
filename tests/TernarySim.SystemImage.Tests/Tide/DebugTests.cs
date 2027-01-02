using TernarySim.Machine;
using TernarySim.SystemImage.Tests.Desk;
using TernarySim.SystemImage.Tests.Shell;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Tide;

/// <summary>F9, F8, F10, Ctrl+F10, F5 and Shift+F9 with the real compiler: breakpoints, steps, variables, watches.</summary>
public sealed class DebugTests(ITestOutputHelper log)
{
    private const int F4 = KeyMap.F1 + 3;
    private const int F5 = KeyMap.F1 + 4;
    private const int F8 = KeyMap.F1 + 7;
    private const int F9 = KeyMap.F1 + 8;
    private const int F10 = KeyMap.F1 + 9;
    private const int Down = 40;
    private const int Up = 38;
    private const int Right = 39;

    private const string Program = """
        class Order
            let name: text
            var price: int
            new(name, price)
        end class
        fun twice(a: int, note: text) -> int
            let b = a * 2
            let words = [note, "x"]
            return b
        end fun
        var count = 1
        let tea = Order("tea", 3)
        var none: text? = nothing
        let ages = {"Ann": 41}
        on change(count) from old
            say "count is", count
        end on
        let sum = twice(21, "hello")
        count = 5
        for i in 1..3
            let square = i * i
            say square
        end for
        say "ready"
        """;

    private static ShellSystem Open(string program)
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\P.TCT", program.ReplaceLineEndings("\n")));
        system.Session.Type("CD \\T\nTIDE P\n");
        system.Expect(program.Split('\n')[0].Trim());
        return system;
    }

    private static void Lines(ShellSystem system, int count)
    {
        for (int i = 0; i < count; i++)
        {
            system.Session.Press(Down);
        }
    }

    /// <summary>A pointer is shown with its address and with what stands there.</summary>
    [Fact]
    public void A_pointer_is_shown_with_what_it_shows_to()
    {
        ShellSystem system = Open("var x = 7\nlet p = @x\nlet a = [\"q\"]\nlet w = @a[0]\nsay p.value, w.value\n");
        Lines(system, 4);
        system.Session.Press(F10, ctrl: true);
        system.Expect("In the program", 3_000_000_000);
        system.Expect(" -> 7", 3_000_000_000);
        system.Expect(" -> \"q\"", 3_000_000_000);
    }

    [Fact]
    public void Steps_go_into_a_function_and_show_its_variables()
    {
        ShellSystem system = Open(Program);
        system.Session.Press(F8);
        system.Expect("In the program", 3_000_000_000);
        log.WriteLine(system.Screen);
        system.Expect("Ln 11 ");
        Lines(system, 6);                              // line 17, the end of the watch: the next line with something to do
        system.Session.Press(F10, ctrl: true);
        system.Expect("Ln 18 ");
        system.Expect("tea = Order(name: \"tea\", price: 3)");
        system.Expect("none = nothing");
        system.Expect("ages = {\"Ann\": 41}");
        system.Session.Press(F8);
        system.Expect("In twice, called from line 18");
        system.Session.Press(F10);
        system.Session.Press(F10);
        system.Expect("Ln 9 ");
        log.WriteLine(system.Screen);
        system.Expect("a = 21");
        system.Expect("note = \"hello\"");
        system.Expect("b = 42");
        system.Expect("words = [\"hello\", \"x\"]");
        system.Session.Press(F5);
        system.Expect("P.TCT has ended with code 0. Press any key to return to TIDE.", 1_000_000_000);
        Assert.Contains("count is 5\n1\n4\n9\nready", system.Screen);
        system.Session.Press(27);
        system.Expect("var count = 1");
        Assert.DoesNotContain("Variables", system.Screen);
    }

    private const string Changing = """
        class Box
            var weight: int
            new(weight)
        end class
        fun work(n: int) -> int
            var part = n
            for i in 1..3
                part = part + i
            end for
            return part
        end fun
        fun heavier(b: Box)
            b.weight = b.weight + 10
        end fun
        var count = 1
        var words = ["a"]
        let box = Box(5)
        let first = "x"
        for i in 1..3
            count = 1
        end for
        words.add("b")
        count = 7
        heavier(box)
        let sum = work(1)
        say "done", sum
        """;

    /// <summary>The cursor stands on a variable, and Ctrl+F9 lets the program run until it is another one.</summary>
    [Theory]
    [InlineData(14, "Ln 24 ", "count changed in line 23, was 1")]
    [InlineData(15, "Ln 23 ", "words changed in line 22, was [\"a\"]")]
    [InlineData(16, "Ln 25 ", "box changed in line 13, was Box(weight: 5)")]
    public void It_stops_when_a_variable_changes(int line, string where, string says)
    {
        ShellSystem system = Open(Changing);
        Lines(system, 17);
        system.Session.Press(F10, ctrl: true);
        system.Expect("In the program", 3_000_000_000);
        system.Expect("Ln 18 ");
        for (int i = 17; i > line; i--)
        {
            system.Session.Press(Up);
        }
        for (int i = 0; i < 4; i++)
        {
            system.Session.Press(Right);
        }
        system.Session.Press(F9, ctrl: true);
        system.Expect("The program stops when ");
        system.Session.Press(F5);
        system.Expect(says, 1_000_000_000);
        system.Expect(where);
        system.Session.Press(F5);
        system.Expect("P.TCT has ended with code 0", 1_000_000_000);
        Assert.Contains("done 7", system.Screen);
    }

    /// <summary>A variable of a function is over when the function is.</summary>
    [Fact]
    public void It_says_when_the_variable_is_over()
    {
        ShellSystem system = Open(Changing);
        Lines(system, 9);
        system.Session.Press(F9);
        system.Session.Press(F5);
        system.Expect("In work, called from line 25", 3_000_000_000);
        system.Session.Press(Up);
        system.Session.Press(Up);
        for (int i = 0; i < 9; i++)
        {
            system.Session.Press(Right);
        }
        system.Session.Press(F9, ctrl: true);
        system.Expect("The program stops when part changes");
        system.Session.Press(F5);
        system.Expect("part is over", 1_000_000_000);
        system.Expect("Ln 26 ");
        system.Session.Press(F9, ctrl: true);
        system.Expect("There is no variable");
    }

    [Fact]
    public void A_breakpoint_in_the_head_of_a_watch_stops_when_it_runs()
    {
        ShellSystem system = Open(Program);
        Lines(system, 14);
        system.Session.Press(F9);
        system.Session.Press(F5);
        system.Expect("In the watch of line 15, called from line 19", 3_000_000_000);
        system.Expect("old = 1");
        system.Expect("Ln 16 ");
        system.Session.Press(F9, shift: true);
        system.Expect("Stop when it runs");
        log.WriteLine(system.Screen);
        system.Expect("runs now");
        system.Session.Press(27);
        system.Session.Press(F5, shift: true);
        system.Expect("The program was ended");
        system.Session.Type("x");
        system.Expect("* P.TCT");
    }

    /// <summary>In a window of DESK the program gets a window of its own, and TIDE hears of the stop without a key.</summary>
    [Fact]
    public void In_a_window_the_program_has_one_of_its_own()
    {
        DeskSystem desk = DeskSystem.Start("desk", (@"C:\T\P.TCT", "say \"first\"\nvar n = 0\nwhile n < 3\n    n += 1\nend while\n"));
        desk.Type("tide c:\\t\\p +5\n");
        desk.Expect("Ln 5 ");
        desk.Key(TideSystem.Up);
        desk.Key(F9);
        desk.Key(F5);
        desk.Shell.Expect("DEBUG$$$", 3_000_000_000);
        desk.Expect("first");
        log.WriteLine(desk.Screen);
        desk.AltF(6);
        desk.Expect("In the program");
        desk.Key(F5);
        desk.Expect("n = 1");
        log.WriteLine(desk.Screen);
        desk.Key(F5, shift: true);
        desk.Expect("The program was ended");
        log.WriteLine(desk.Screen);
    }

    /// <summary>The samples with windows are the largest programs of the disk for the compiler. Beside TIDE they need the upper RAM.</summary>
    [Theory]
    [InlineData("SUMS", 9, "Sum          12.75")]
    [InlineData("SUNSET", 11, "8 trees")]
    [InlineData("MOTHS", 52, "Light 1   Arrow keys")]
    public void The_samples_with_windows_are_debugged_beside_TIDE(string sample, int line, string shows)
    {
        ShellSystem system = ShellSystem.Boot();
        system.Session.Type($"TIDE C:\\SAMPLES\\{sample}.TCT +{line}\n");
        system.Expect($"Ln {line} ");
        system.Session.Press(F9);
        long start = system.Session.Computer.Cpu.Cycles;
        system.Session.Press(F5);
        system.Expect("called from line", 3_000_000_000);
        log.WriteLine($"{sample}: {(system.Session.Computer.Cpu.Cycles - start) / 5_000_000.0:F1} s until it stops");
        log.WriteLine(system.Screen);
        system.Expect($"Ln {line} ");
        system.Session.Press(F9);
        system.Session.Press(F5);
        system.Expect(shows, 400_000_000);                          // its window, on the text screen
        log.WriteLine(system.Screen);
        system.Session.Press(F4);
        system.Expect("The program runs. F4 shows it");
        system.Session.Press(F5, shift: true);
        system.Expect("The program was ended", 400_000_000);
        log.WriteLine(system.Screen);
    }

    [Fact]
    public void Without_memory_TIDE_says_what_to_do()
    {
        DeskSystem desk = DeskSystem.Start(ShellSystem.BootSmall((@"C:\T\P.TCT", "say \"first\"\nvar n = 0\nevery 1 s\n    n += 1\n    say \"tick\", n\nend every\n")), "desk");
        desk.Type("tide c:\\t\\p\n");
        desk.Expect("Ln 1 ");
        desk.Key(F8);
        desk.Shell.Expect("There is not enough memory for this beside TIDE", 3_000_000_000);
        log.WriteLine(desk.Screen);
    }

    /// <summary>Without the debugger and with it: the message of a program that failed leads to its line.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_program_that_fails_leads_to_the_line(bool debugging)
    {
        ShellSystem system = Open("var parts = 0\nlet d = [1, 2]\nsay \"begin\"\nsay 10 // parts\nsay \"never\"\n");
        if (debugging)
        {
            system.Session.Press(F9);
        }
        system.Session.Press(F5);
        if (debugging)
        {
            system.Expect("In the program", 3_000_000_000);
            system.Session.Press(F10);
            system.Session.Press(F10);
            system.Expect("Ln 3 ");
            system.Session.Press(F5);
        }
        system.Expect("P.TCT has ended with code 1", 3_000_000_000);
        system.Session.Press(27);
        system.Expect("The program has failed here");
        log.WriteLine(system.Screen);
        Assert.Contains("divi", system.Screen);
        system.Session.Press(27);
        system.Expect("Ln 4 ");
    }

    [Fact]
    public void Who_changes_the_program_ends_it()
    {
        ShellSystem system = Open("var n = 1\nn += 1\nsay n\n");
        system.Session.Press(F8);
        system.Expect("In the program", 3_000_000_000);
        system.Session.Press(F10);
        system.Expect("Ln 2 ");
        system.Session.Type("\n");
        system.Expect("The program was changed");
        system.Session.Press('X', alt: true);
        system.Expect("Save");
        system.Session.Type("n");
        system.Expect("C:\\T>");
        system.Session.Type("DIR /B\n");
        system.Expect("P.TCT");
        Assert.DoesNotContain("DEBUG$$$", system.Screen);
    }

    [Fact]
    public void A_program_that_waits_can_be_stopped_from_the_editor()
    {
        ShellSystem system = Open("var n = 0\nevery 1 s as clockwork\n    n += 1\n    say \"tick\", n\nend every\nsay \"begun\"\n");
        Lines(system, 5);
        system.Session.Press(F9);
        system.Session.Press(F5);
        system.Expect("In the program", 3_000_000_000);
        system.Session.Press(F5);
        system.Expect("tick 2");
        system.Session.Press(F4);
        system.Expect("The program runs");
        Assert.Contains("every 1 s as clockwork", system.Screen);
        for (int i = 0; i < 2; i++)
        {
            system.Session.Press(38);
        }
        system.Expect("Ln 4 ");
        system.Session.Press(F9);
        system.Expect("In the watch of line 2");
        log.WriteLine(system.Screen);
        system.Session.Press(F4);
        system.Expect("tick 2");
        system.Session.Press(F4);
        system.Expect("In the watch of line 2");
        system.Session.Press(F5, shift: true);
        system.Expect("The program was ended");
    }

    /// <summary>A program with a mistake can write anywhere, also over what it tells TIDE. TIDE must not write where that leads.</summary>
    [Fact]
    public void Nonsense_from_the_program_does_no_harm()
    {
        ShellSystem system = Open(Program);
        system.Session.Press(F8);
        system.Expect("Ln 11 ", 3_000_000_000);
        MemorySystem memory = system.Session.Computer.Memory;
        int count = Program.ReplaceLineEndings("\n").Split('\n').Length;
        // struct t_debug: state, limit, lines, count, line, frame, values, watches
        int block = Enumerable.Range(1, 797_000).Single(a => memory.ReadWord(a) == 1 && memory.ReadWord(a + 8) == 11
            && Math.Abs(memory.ReadWord(a + 6) - count) <= 1 && memory.ReadWord(a + 4) > 0 && memory.ReadWord(a + 12) > 0);
        const int Target = -700_000;                                // code of the system: 2026-12-26, not -600,000, which the kernel uses itself
        int[] before = [.. Enumerable.Range(Target, 60).Select(memory.ReadTryte)];
        memory.WriteWord(block + 4, Target);
        memory.WriteWord(block + 6, 100_000_000);
        system.Session.Press(F9);
        system.Session.RunFor(2_000_000);
        Assert.Equal(before, Enumerable.Range(Target, 60).Select(memory.ReadTryte));
        memory.WriteWord(block + 12, 0);
        memory.WriteWord(block + 14, -190_000_000);
        system.Session.Press(F9, shift: true);
        system.Session.RunFor(5_000_000);
        system.Session.Press(27);
        system.Session.Press(F5, shift: true);
        system.Expect("The program was ended");
        system.Session.Type("x");
        system.Expect("* P.TCT");
    }

    [Fact]
    public void A_very_long_path_is_no_trouble()
    {
        string folder = @"C:\" + string.Join('\\', Enumerable.Repeat("ABCDEFGHIJKL", 11)) + @"\ABCDEFGH";
        ShellSystem system = ShellSystem.Boot((folder + @"\P.TCT", "say 1\nsay 2\n"));
        system.Session.Type("CD " + folder + "\nTIDE P\n");
        system.Expect("say 2");
        system.Session.Press(F8);
        system.Expect("too long", 3_000_000_000);
        system.Session.Press(27);
        system.Session.Type("x");
        system.Expect("* P.TCT");
    }
}
