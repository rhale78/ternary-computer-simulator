using TernarySim.Machine;

namespace TernarySim.SystemImage.Tests.Kernel;

public sealed class ProcessTests
{
    private const string Loop = "int main(void) { print(\"looping\\n\"); for (;;) { } }";
    private const string Hello = "int main(void) { print(\"hello\\n\"); return 0; }";

    [Fact]
    public void The_system_boots_to_a_banner_and_a_shell_on_each_console()
    {
        TestSystem system = TestSystem.Boot();
        Assert.Contains("TernDOS", system.Screen);
        Assert.Contains("first shell /P", system.Screen);
        Assert.True(system.Session.RunUntil(s => s.ConsoleText(1).Contains("ready1>") && s.ConsoleText(2).Contains("ready2>")));
        Assert.DoesNotContain("first shell", system.Session.ConsoleText(1));
        Assert.Contains("mounting", system.Session.Log);
    }

    [Fact]
    public void A_program_gets_its_arguments_and_returns_its_exit_code()
    {
        TestSystem system = TestSystem.Boot(("ARGS", """
            char *words[3] = { "one", "two", "three" };
            int zeroed[300];
            int main(int argc, char **argv) {
                for (int i = 0; i < argc; i++) { print("["); print(argv[i]); print("]"); }
                if (argv[argc] != NULL) return 1;
                for (int i = 0; i < 300; i++) if (zeroed[i]) return 2;
                print(words[2]);
                print("\n");
                return 42;
            }
            """));
        system.Run("args a bc def", 42);
        Assert.Contains("[args][a][bc][def]three", system.Screen);
    }

    [Fact]
    public void Starting_something_that_is_no_program_gives_an_error()
    {
        TestSystem system = TestSystem.Boot(("MAKE", """
            int main(void) {
                int h = __syscall(SYS_OPEN, "C:\\BAD.EXE", O_CREATE, 0, 0);
                __syscall(SYS_WRITE, h, "This is only text, no program at all.", 37, 0);
                __syscall(SYS_CLOSE, h, 0, 0, 0);
                return 0;
            }
            """));
        system.Session.Type("nothing\n");
        system.Expect("spawn failed=-2");
        system.Run("make");
        system.Session.Type("bad\n");
        system.Expect("spawn failed=-10");
    }

    [Theory]
    [InlineData("int main(void) { asm(\"ILL_TEST: .tryte 0\"); return 0; }", "illegal instruction")]
    [InlineData("int zero; int main(void) { return 5 / zero; }", "division by zero")]
    [InlineData("int deep(int n) { char room[50]; room[0] = n; return deep(n + 1) + room[0]; } int main(void) { return deep(1); }", "stack overflow")]
    public void A_program_that_does_the_impossible_is_stopped_with_a_message(string source, string message)
    {
        TestSystem system = TestSystem.Boot(("CRASH", source), ("HELLO", Hello));
        system.Run("crash", -1);
        Assert.Contains("CRASH was stopped: " + message, system.Screen);
        system.Run("hello");
    }

    [Fact]
    public void Ctrl_C_ends_a_busy_program_a_sleeping_one_and_one_that_reads()
    {
        TestSystem system = TestSystem.Boot(
            ("LOOP", Loop),
            ("SLEEP", "int main(void) { print(\"sleeping\\n\"); __syscall(SYS_SLEEP, 1000000, 0, 0, 0); return 0; }"),
            ("KEY", "int main(void) { print(\"waiting\\n\"); __syscall(SYS_READKEY, 1, 0, 0, 0); return 0; }"));
        foreach ((string command, string text) in new[] { ("loop", "looping"), ("sleep", "sleeping"), ("key", "waiting") })
        {
            system.Session.Type(command + "\n");
            system.Expect(text);
            system.Session.Press('C', ctrl: true);
            Assert.True(system.Session.RunUntil(s => s.Screen.TrimEnd().EndsWith("exit=-11\nready0>"), 5_000_000), system.Screen);
        }
    }

    [Fact]
    public void Ctrl_C_works_even_when_the_key_queue_is_full()
    {
        TestSystem system = TestSystem.Boot(("LOOP", Loop));
        system.Session.Type("loop\n");
        system.Expect("looping");
        for (int i = 0; i < 100; i++)
        {
            system.Session.Computer.Keyboard.Press('X', 'x');
        }
        system.Session.RunFor(500_000);
        Assert.True(system.Session.Computer.Keyboard.Count > 0);        // the kernel has stopped taking keys
        system.Session.Computer.Keyboard.Press('C', ctrl: true);
        system.Expect("exit=-11");
    }

    [Fact]
    public void The_timer_follows_the_clock_the_user_chooses()
    {
        TestSystem system = TestSystem.Boot();
        system.Session.Computer.System.ClockKilohertz = 20_000;
        system.Session.RunFor(10_000_000);
        int ticks = system.KernelAddress("ticks");
        int before = system.Word(ticks);
        system.Session.RunFor(20_000_000);                              // one second at 20 MHz
        Assert.InRange(system.Word(ticks) - before, 99, 101);
    }

    /// <summary>The keys belong to the prompt. Who waits for one in the background waits until it is ended.</summary>
    [Theory]
    [InlineData("__syscall(SYS_READKEY, 1, 0, 0, 0)")]
    [InlineData("__syscall(SYS_READ, 0, (int)line, 80, 0)")]
    [InlineData("poll()")]
    public void A_program_in_the_background_hears_no_keys(string asks)
    {
        TestSystem system = TestSystem.Boot(("TAKER", $$"""
            static char line[81];
            static int poll(void) {
                int key;
                while ((key = __syscall(SYS_READKEY, 0, 0, 0, 0)) == 0) __syscall(SYS_SLEEP, 1, 0, 0, 0);
                return key;
            }
            int main(void) {
                print("asking\n");
                say("got", {{asks}});
                return 0;
            }
            """), ("HELLO", Hello), ("ENDIT", """
            int main(void) {
                struct procinfo p;
                for (int i = 0; __syscall(SYS_PROCINFO, i, (int)&p, 0, 0) > 0; i++) {
                    if (p.name[0] == 'T' && p.state != PROC_ENDED) say("killed", __syscall(SYS_KILL, p.pid, 0, 0, 0));
                }
                return 0;
            }
            """));
        system.Session.Type("taker &\n");
        system.Expect("asking");
        system.Session.RunFor(1_000_000);
        for (int i = 0; i < 5; i++)
        {
            system.Run("hello");
        }
        Assert.DoesNotContain("got=", system.Screen);
        system.Run("endit");
        Assert.Contains("killed=0", system.Screen);
        system.Run("hello");
    }

    [Fact]
    public void Breakmode_0_turns_Ctrl_C_into_a_key()
    {
        TestSystem system = TestSystem.Boot(("KEEP", """
            int main(void) {
                say("old", __syscall(SYS_BREAKMODE, 0, 0, 0, 0));
                int key = __syscall(SYS_READKEY, 1, 0, 0, 0);
                say("code", KEY_CODE(key));
                say("ctrl", HAS_CTRL(key));
                return 0;
            }
            """));
        system.Session.Type("keep\n");
        system.Expect("old=1");
        system.Session.Press('C', ctrl: true);
        system.Expect("exit=0");
        Assert.Contains("code=67\nctrl=1", system.Screen);
    }

    [Fact]
    public void Busy_programs_share_the_processor()
    {
        TestSystem system = TestSystem.Boot(("COUNT", """
            int main(int argc, char **argv) {
                int n = 0;
                int start = __syscall(SYS_MILLIS, 0, 0, 0, 0);
                while (__syscall(SYS_MILLIS, 0, 0, 0, 0) - start < 1000) n++;
                print(argv[1]); say(" counted", n / 100);
                return 0;
            }
            """));
        system.Session.Type("count a &\ncount b\n");
        system.Expect("exit=0");
        system.Expect("a counted=");
        int a = Value(system.Screen, "a counted=");
        int b = Value(system.Screen, "b counted=");
        Assert.InRange(a, b / 2, b * 2);
    }

    /// <summary>A woken program comes first, but not when it gives its turn away.</summary>
    [Fact]
    public void A_woken_program_that_yields_lets_the_busy_one_go_on()
    {
        TestSystem system = TestSystem.Boot(("BUSY", "int main(void) { for (;;) { } }"), ("POLITE", """
            int main(void) {
                int given = 0;
                for (int i = 0; i < 20; i++) {
                    __syscall(SYS_SLEEP, 20, 0, 0, 0);
                    int start = __syscall(SYS_MILLIS, 0, 0, 0, 0);
                    __syscall(SYS_YIELD, 0, 0, 0, 0);
                    given += __syscall(SYS_MILLIS, 0, 0, 0, 0) - start;
                }
                say("given", given);
                return 0;
            }
            """));
        system.Session.Type("busy &\npolite\n");
        system.Expect("exit=0", 20_000_000);
        Assert.InRange(Value(system.Screen, "given="), 200, 20 * 100);
    }

    [Fact]
    public void Two_consoles_run_programs_at_the_same_time()
    {
        const string Ticker = """
            int main(int argc, char **argv) {
                for (int i = 0; i < 20; i++) { print(argv[1]); __syscall(SYS_SLEEP, 50, 0, 0, 0); }
                print("\n");
                return 0;
            }
            """;
        TestSystem system = TestSystem.Boot(("TICK", Ticker));
        system.Session.Type("tick x\n");
        system.Expect("xxx");
        system.Session.Press(97, alt: true);            // Alt+F2
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Start == HeadlessSession.TextPages + 4374, 1_000_000));
        system.Session.Type("tick y\n");
        system.Expect("yyy");
        Assert.DoesNotContain("exit", system.Session.ConsoleText(0));
        Assert.DoesNotContain("y", system.Session.ConsoleText(0).Split("tick x")[1]);
        system.Expect("exit=0");
        Assert.Contains(new string('y', 20), system.Screen);
        system.Session.Press(96, alt: true);
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Start == HeadlessSession.TextPages, 1_000_000));
        system.Expect("exit=0");
        Assert.Contains(new string('x', 20), system.Screen);
    }

    /// <summary>Started in the middle of a tick, a sleep used to end up to 10 ms early. A loop must still keep its pace.</summary>
    [Fact]
    public void Sleep_is_never_too_short_and_a_loop_of_sleeps_keeps_its_pace()
    {
        TestSystem system = TestSystem.Boot(("NAPS", """
            #define millis() __syscall(SYS_MILLIS, 0, 0, 0, 0)
            int main(void) {
                int shortest = 1000;
                for (int i = 0; i < 20; i++) {
                    int start = millis();
                    while (millis() < start + i % 9 + 1) { }
                    start = millis();
                    __syscall(SYS_SLEEP, 20, 0, 0, 0);
                    int took = millis() - start;
                    if (took < shortest) shortest = took;
                }
                say("shortest", shortest);
                int start = millis();
                for (int i = 0; i < 20; i++) __syscall(SYS_SLEEP, 20, 0, 0, 0);
                say("loop", millis() - start);
                return 0;
            }
            """));
        system.Session.Type("naps\n");
        system.Expect("exit=0", 20_000_000);
        Assert.InRange(Value(system.Screen, "shortest="), 19, 30);
        Assert.InRange(Value(system.Screen, "loop="), 395, 425);
    }

    [Theory]
    [InlineData(50)]
    [InlineData(500)]
    public void Sleep_takes_as_long_as_it_says(int milliseconds)
    {
        TestSystem system = TestSystem.Boot(("NAP", $$"""
            int main(void) {
                int start = __syscall(SYS_MILLIS, 0, 0, 0, 0);
                print("start\n");
                __syscall(SYS_SLEEP, {{milliseconds}}, 0, 0, 0);
                print("awake\n");
                say("slept", __syscall(SYS_MILLIS, 0, 0, 0, 0) - start);
                return 0;
            }
            """));
        system.Session.Type("nap\n");
        system.Expect("start");
        long before = system.Session.Computer.Cpu.Cycles;
        system.Expect("awake");
        long took = (system.Session.Computer.Cpu.Cycles - before) / 5000;
        Assert.InRange(took, milliseconds - 12, milliseconds + 12);
        system.Expect("exit=0");
        Assert.InRange(Value(system.Screen, "slept="), milliseconds - 12, milliseconds + 12);
    }

    [Fact]
    public void Memory_comes_back_when_a_program_ends_in_any_way()
    {
        TestSystem system = TestSystem.Boot(
            ("FREE", "int main(void) { struct meminfo m; __syscall(SYS_MEMINFO, &m, 0, 0, 0); say(\"free\", m.free); say(\"largest\", m.largest); return 0; }"),
            ("HOG", """
            int main(int argc, char **argv) {
                int first = __syscall(SYS_ALLOC, 1000, 0, 0, 0);
                for (int i = 0; i < 40; i++) if (__syscall(SYS_ALLOC, 5000, 0, 0, 0) == 0) return 1;
                if (__syscall(SYS_ALLOC, 5000000, 0, 0, 0) != 0) return 2;
                if (__syscall(SYS_FREE, first, 0, 0, 0) != 0) return 3;
                if (__syscall(SYS_FREE, first, 0, 0, 0) != E_INVALID) return 4;
                if (argc > 1) { int zero = 0; return 1 / zero; }
                return 0;
            }
            """));
        system.Run("free");
        (int free, int largest) = (Value(system.Screen, "free="), Value(system.Screen, "largest="));
        system.Run("hog");
        system.Run("hog crash", -1);
        for (int i = 0; i < 4; i++)
        {
            system.Session.Type("hog\n");
        }
        system.Session.Type("free\n");
        system.Session.RunFor(40_000_000);
        Assert.Equal(free, LastValue(system.Screen, "free="));
        Assert.Equal(largest, LastValue(system.Screen, "largest="));
    }

    [Fact]
    public void A_pipe_carries_more_than_its_buffer_holds()
    {
        TestSystem system = TestSystem.Boot(("PIPE", """
            char block[1000];
            int consume(void) {
                int total = 0;
                int sum = 0;
                int n;
                while ((n = __syscall(SYS_READ, 0, block, 1000, 0)) > 0) {
                    for (int i = 0; i < n; i++) sum = (sum * 3 + block[i]) % 1000003;
                    total += n;
                }
                say("total", total);
                say("sum", sum);
                return n;
            }
            int main(int argc, char **argv) {
                if (argc > 1) return consume();
                int h[2];
                int child[3];
                if (__syscall(SYS_PIPE, h, 0, 0, 0) < 0) return 1;
                child[0] = h[0]; child[1] = 1; child[2] = 2;
                char *args[3];
                args[0] = "PIPE"; args[1] = "read"; args[2] = NULL;
                int pid = __syscall(SYS_SPAWN, "C:\\PIPE.EXE", args, 0, child);
                if (pid < 0) return pid;
                __syscall(SYS_CLOSE, h[0], 0, 0, 0);
                int sum = 0;
                for (int k = 0; k < 10; k++) {
                    for (int i = 0; i < 777; i++) { block[i] = i * k % 5000; sum = (sum * 3 + block[i]) % 1000003; }
                    if (__syscall(SYS_WRITE, h[1], block, 777, 0) != 777) return 2;
                }
                __syscall(SYS_CLOSE, h[1], 0, 0, 0);
                int code = __syscall(SYS_WAIT, pid, 0, 0, 0);
                say("sent", sum);
                return code;
            }
            """));
        system.Run("pipe");
        Assert.Contains("total=7770", system.Screen);
        Assert.Equal(Value(system.Screen, "sent="), Value(system.Screen, "sum="));
    }

    [Fact]
    public void Writing_to_a_pipe_nobody_reads_fails()
    {
        TestSystem system = TestSystem.Boot(("ALONE", """
            int main(void) {
                int h[2];
                __syscall(SYS_PIPE, h, 0, 0, 0);
                __syscall(SYS_CLOSE, h[0], 0, 0, 0);
                return __syscall(SYS_WRITE, h[1], "x", 1, 0);
            }
            """));
        system.Run("alone", -1);
    }

    [Fact]
    public void Twenty_seven_processes_and_no_more()
    {
        TestSystem system = TestSystem.Boot(("MANY", """
            int main(int argc, char **argv) {
                if (argc > 1) { __syscall(SYS_SLEEP, 800, 0, 0, 0); return 0; }
                char *args[3];
                args[0] = "MANY"; args[1] = "child"; args[2] = NULL;
                int pids[40];
                int n = 0;
                while (n < 40 && (pids[n] = __syscall(SYS_SPAWN, "C:\\MANY.EXE", args, 1, NULL)) > 0) n++;
                say("started", n);
                say("error", pids[n]);
                for (int i = 0; i < n; i++) if (__syscall(SYS_WAIT, pids[i], 0, 0, 0) != 0) return 1;
                return 0;
            }
            """));
        system.Run("many");
        Assert.Contains("started=20", system.Screen);       // 27 without idle, SYSTEM, three shells, MANY itself and the one kept for the user
        Assert.Contains("error=-17", system.Screen);        // 2026-12-31: was -9, "Not enough memory", although memory was free
        system.Run("many");
    }

    [Fact]
    public void A_shell_that_ends_is_started_again()
    {
        TestSystem system = TestSystem.Boot(("HELLO", Hello));
        system.Session.Type("q\n");
        Assert.True(system.Session.RunUntil(s => s.Screen.Split("ready0>").Length == 3, 20_000_000), system.Screen);
        system.Run("hello");
    }

    [Fact]
    public void The_tables_for_the_debugger_match_their_description()
    {
        TestSystem system = TestSystem.Boot(("LOOP", Loop));
        List<ProgramNotice> notices = [];
        system.Session.Computer.System.ProgramEvent += notices.Add;
        system.Session.Type("loop\n");
        system.Expect("looping");
        ProgramNotice loaded = Assert.Single(notices, n => n.Kind == ProgramEventKind.Loaded);
        Assert.Equal(@"C:\LOOP.EXE", loaded.Path, ignoreCase: true);

        int table = system.KernelAddress("proctab");
        int line = Enumerable.Range(0, 27).Select(i => table + (TestSystem.ProcessSize * i)).Single(a => system.Word(a) == loaded.Pid && system.Word(a + 4) != 0);
        Assert.Equal(loaded.LoadBase, system.Word(line + 8));
        Assert.InRange(system.Word(line + 4), 1, 2);
        Assert.Equal("LOOP", system.Session.Computer.Memory.ReadText(system.Word(line + 14)));

        int locks = system.KernelAddress("locktab");
        Assert.Equal("filesystem", system.Session.Computer.Memory.ReadText(locks));
        Assert.True(system.Word(locks + 20) > 0);
        Assert.Equal("screen1", system.Session.Computer.Memory.ReadText(locks + (27 * 5)));
    }

    [Fact]
    public void Kill_and_the_process_list()
    {
        TestSystem system = TestSystem.Boot(("LOOP", Loop), ("KILLER", """
            int main(void) {
                struct procinfo p;
                int victim = 0;
                for (int i = 0; __syscall(SYS_PROCINFO, i, &p, 0, 0) == 1; i++) {
                    print(p.name); print(" ");
                    if (p.name[0] == 'L') victim = p.pid;
                }
                if (__syscall(SYS_KILL, 1, 0, 0, 0) != E_DENIED) return 1;
                if (__syscall(SYS_KILL, 9000, 0, 0, 0) != E_NOTFOUND) return 2;
                if (__syscall(SYS_KILL, victim, 0, 0, 0) != 0) return 3;
                return __syscall(SYS_WAIT, victim, 0, 0, 0) == E_INTR ? 0 : 4;
            }
            """));
        system.Session.Type("loop &\n");
        system.Expect("looping");
        system.Run("killer");
        Assert.True(system.Screen.Contains("IDLE SYSTEM COMMAND", StringComparison.Ordinal), system.Screen);
    }

    private static int Value(string screen, string label)
    {
        return Number(screen, screen.IndexOf(label, StringComparison.Ordinal) + label.Length);
    }

    private static int LastValue(string screen, string label)
    {
        return Number(screen, screen.LastIndexOf(label, StringComparison.Ordinal) + label.Length);
    }

    private static int Number(string text, int start)
    {
        int end = start;
        while (end < text.Length && (char.IsAsciiDigit(text[end]) || text[end] == '-'))
        {
            end++;
        }
        return int.Parse(text[start..end]);
    }
}
