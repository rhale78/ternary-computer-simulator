using TernarySim.Machine;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>The system calls 66 to 73: the pins and counters at the header J10, for ordinary programs.</summary>
public sealed class PinTests
{
    private const string Calls = """
        #define mode(which) __syscall(SYS_PINMODE, which, 0, 0, 0)
        #define put(which, levels) __syscall(SYS_PINWRITE, which, levels, 0, 0)
        #define get() __syscall(SYS_PINREAD, 0, 0, 0, 0)
        #define await(which, ms) __syscall(SYS_PINWAIT, which, ms, 0, 0)
        #define start(n, period, compare, how) __syscall(SYS_COUNTSTART, n, period, compare, how)
        #define stop(n) __syscall(SYS_COUNTSTOP, n, 0, 0, 0)
        #define count(n) __syscall(SYS_COUNTREAD, n, 0, 0, 0)
        #define ending(n, ms) __syscall(SYS_COUNTWAIT, n, ms, 0, 0)
        #define sleep(ms) __syscall(SYS_SLEEP, ms, 0, 0, 0)
        #define now() __syscall(SYS_MILLIS, 0, 0, 0, 0)

        """;

    private static TestSystem Boot(params (string Name, string Body)[] programs)
    {
        return TestSystem.Boot(programs.Select(((string Name, string Body) p) => (p.Name, Calls + "int main(void) { " + p.Body + " return 0; }")).ToArray());
    }

    [Fact]
    public void A_program_sets_outputs_and_reads_inputs_in_both_banks()
    {
        TestSystem system = Boot(("PINS", """
            say("mode", mode((1 << 0) + (1 << 17) - (1 << 2)));
            say("put", put((1 << 0) + (1 << 17), (1 << 17) - (1 << 0)));
            say("get", get() - (1 << 17));
            mode(1 << 1);
            say("others stay", get() - (1 << 17));
            put(1 << 1, 1 << 1);
            say("one more", get() - (1 << 17));
            sleep(100);
            """));
        PinHeader header = system.Session.Computer.Header;
        header[2] = 1;
        header[10] = -1;
        system.Session.Type("pins\n");
        system.Expect($"mode=0\nput=0\nget={-1 + 9 - 59049}\nothers stay={-1 + 9 - 59049}\none more={-1 + 3 + 9 - 59049}\n");
        PinsState state = system.Session.Computer.Pins.State;
        Assert.Equal((-1 + 3 + (1 << 0) * 129140163, 1 + 3 + 129140163), (state.Latch, state.Direction));

        // The end of the program gives the pins back.
        system.Expect("exit=0");
        state = system.Session.Computer.Pins.State;
        Assert.Equal((0, 0, 0), (state.Latch, state.Direction, state.Enable));
    }

    [Fact]
    public void Waiting_ends_with_a_change_or_with_the_time()
    {
        TestSystem system = Boot(("WAIT", """
            mode(-(1 << 3) - (1 << 12));
            int t = now();
            say("nothing", await((1 << 3) + (1 << 12), 50));
            t = now() - t;
            say("in time", t >= 50 && t <= 70);
            print("go\n");
            say("which", await((1 << 3) + (1 << 12), -1));
            say("again", await((1 << 3) + (1 << 12), 0));
            sleep(100);
            say("kept", await(1 << 3, 0));
            """));
        PinHeader header = system.Session.Computer.Header;
        header[3] = 1;
        system.Session.Type("wait\n");
        system.Expect("nothing=0\nin time=1\ngo");
        system.Session.RunFor(2_000_000);
        Assert.DoesNotContain("which", system.Screen);
        header[12] = -1;
        system.Expect("again=0");
        Assert.Contains("which=531441\n", system.Screen);
        header[3] = 0;
        system.Expect("kept=27\n");
        system.Expect("exit=0");
    }

    /// <summary>The processor has other things to do than to look at a pin: it sleeps until line 8 wakes it.</summary>
    [Fact]
    public void Who_waits_uses_no_processor_time()
    {
        TestSystem system = Boot(("WAIT", "print(\"go\\n\"); await(1, -1); struct procinfo p; for (int i = 0; __syscall(SYS_PROCINFO, i, &p, 0, 0) > 0; i++) if (p.name[0] == 'W') say(\"ticks\", p.ticks < 3);"));
        system.Session.Type("wait\n");
        system.Expect("go");
        system.Session.RunFor(20_000_000);
        system.Session.Computer.Header[0] = 1;
        system.Expect("ticks=1");
    }

    [Fact]
    public void A_pin_belongs_to_the_first_who_uses_it_until_that_one_ends()
    {
        TestSystem system = Boot(
            ("ONE", "mode(1 + (1 << 9)); start(0, 1000, 500, 0); print(\"one has it\\n\"); sleep(1000);"),
            ("TWO", """
                say("mode", mode(3 + 1)); say("free pin", mode(3)); say("write", put(1, 0)); say("wait", await(1 << 9, 0));
                say("start", start(0, 5, 0, 0)); say("stop", stop(0)); say("ends", ending(0, 0));
                say("reads", get() % 3 == 0 && count(0) > 0);
                sleep(1500);
                say("later", mode(1)); say("counter", start(0, 5, 0, 0));
                """));
        system.Session.Type("one&\n");
        system.Expect("one has it");
        system.Run("two");
        Assert.Contains("mode=-5\nfree pin=0\nwrite=-5\nwait=-5\nstart=-5\nstop=-5\nends=-5\nreads=1\nlater=0\ncounter=0\n", system.Screen);
    }

    [Theory]
    [InlineData(500)]
    [InlineData(200000)]
    public void A_counter_runs_reads_and_tells_its_end(int period)
    {
        TestSystem system = Boot(("COUNT", $$"""
            say("start", start(1, {{period}}, 100, 0));
            int c = count(1);
            say("inside", c > 0 && c <= {{period}});
            for (int i = 0; i < 3; i++) say("end", ending(1, -1));
            sleep(20);
            say("kept", ending(1, 0));
            say("stopped", stop(1) > 0);
            """));
        system.Run("count");
        Assert.Contains($"start=0\ninside=1\nend=1\nend=1\nend=1\nkept={(period == 500 ? 1 : 0)}\nstopped=1\n", system.Screen);
        Assert.Equal(0, system.Session.Computer.Counters.State[2].Mode);
        Assert.False(system.Session.Computer.Counters.Interrupt);
    }

    /// <summary>A short period would otherwise interrupt the machine thousands of times in a second.</summary>
    [Fact]
    public void Only_a_wait_costs_interrupts_and_it_does_not_dent_the_pulses()
    {
        TestSystem system = Boot(("COUNT", "start(-1, 243, 81, 0); print(\"runs\\n\"); for (int i = 0; i < 30; i++) ending(-1, -1); print(\"slept\\n\"); sleep(200);"));
        system.Session.Type("count\n");
        system.Expect("runs");
        Computer computer = system.Session.Computer;
        CounterDevice counters = computer.Counters;
        long since = -1;
        int before = counters.Out(0);
        int pulses = 0;
        system.Session.RunUntil((HeadlessSession _) => false, 1);
        while (pulses < 200)
        {
            system.Session.Engine.Run(1);
            int level = counters.Out(0);
            if (level > 0 && before < 0)
            {
                if (since >= 0)
                {
                    // An instruction takes several cycles, so the edge is seen a little late, but never by a whole pulse.
                    Assert.InRange((computer.Cpu.Cycles - since) % 243 is long rest && rest > 121 ? 243 - rest : rest, 0, 60);
                }
                since = computer.Cpu.Cycles;
                pulses++;
            }
            before = level;
        }
        system.Expect("slept");
        Assert.False(counters.State.Minus.Asks);
    }

    [Fact]
    public void Once_and_edges_and_a_change_of_the_pulse_while_it_runs()
    {
        TestSystem system = Boot(("COUNT", """
            say("once", start(0, 300000, 0, 3));
            say("ends", ending(0, -1));
            say("no more", ending(0, -1));
            say("edges", start(0, 3, 0, 9));
            print("go\n");
            say("three", ending(0, -1));
            say("back", count(0));
            start(1, 100000, 50000, 0);
            int c = count(1);
            start(1, 100000, 20000, 0);
            say("goes on", count(1) < c);
            say("bad", start(2, 5, 0, 0) + start(0, 0, 0, 0) + start(0, 5, 0, 1) + ending(3, 0) + stop(-2) + count(2));
            """));
        system.Session.Type("count\n");
        system.Expect("go\n");
        for (int i = 0; i < 6; i++)
        {
            system.Session.Computer.Header[PinHeader.Pins + 1] = i % 2 == 0 ? 1 : -1;
            system.Session.RunFor(1000);
        }
        system.Expect($"bad={-13 * 6}\n");
        Assert.Contains("once=0\nends=1\nno more=-1\nedges=0\ngo\nthree=1\nback=3\ngoes on=1\n", system.Screen);
    }

    [Fact]
    public void A_killed_program_gives_everything_back()
    {
        TestSystem system = Boot(
            ("HOLD", "mode(1); put(1, 1); start(0, 1000, 500, 0); print(\"holds\\n\"); await(1 << 5, -1); print(\"never\\n\");"),
            ("KILL", "struct procinfo p; for (int i = 0; __syscall(SYS_PROCINFO, i, &p, 0, 0) > 0; i++) if (p.name[0] == 'H') __syscall(SYS_KILL, p.pid, 0, 0, 0); sleep(50);"));
        system.Session.Type("hold&\n");
        system.Expect("holds");
        Assert.Equal(1, system.Session.Computer.Pins.State.Direction);
        system.Run("kill");
        PinsState pins = system.Session.Computer.Pins.State;
        Assert.Equal((0, 0, 0, 0), (pins.Direction, pins.Latch, pins.Enable, system.Session.Computer.Counters.State.Zero.Mode));
    }
}
