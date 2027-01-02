using TernarySim.Core;
using TernarySim.Machine;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>flip(): a program draws in a second picture while the finished one is on the screen.</summary>
public sealed class FlipTests(ITestOutputHelper log)
{
    private const int First = 19_683;
    private const int Second = -88_573;
    private const int PictureTrytes = 243 * 162;

    /// <summary>The beam is below the picture from here to the end of the frame.</summary>
    private const int Pause = 77_158;

    /// <summary>Fills one picture after the other with a number, slowly, from the top to the bottom.</summary>
    private const string Counter = """
        int main(int argc, char **argv) {
            __syscall(SYS_SETMODE, 1, 0, 0, 0);
            for (int n = 1; n < 9000; n++) {
                int *to = (int *)__syscall(SYS_FLIP, 1, 0, 0, 0);
                if ((int)to < 0) { __syscall(SYS_SETMODE, 0, 0, 0, 0); say("flip", (int)to); return 1; }
                int word = n * 19684;
                for (int i = 0; i < 243 * 162 / 2; i += 9) {
                    to[i] = word; to[i + 1] = word; to[i + 2] = word; to[i + 3] = word; to[i + 4] = word;
                    to[i + 5] = word; to[i + 6] = word; to[i + 7] = word; to[i + 8] = word;
                }
            }
            return 0;
        }
        """;

    /// <summary>Asks once, says what it got, and waits for a key.</summary>
    private const string Asker = """
        int main(int argc, char **argv) {
            if (argc > 1) __syscall(SYS_SETMODE, argv[1][0] - '0', 0, 0, 0);
            int got = __syscall(SYS_FLIP, 1, 0, 0, 0);
            int back = __syscall(SYS_FLIP, 0, 0, 0, 0);
            __syscall(SYS_SETMODE, 0, 0, 0, 0);
            say("got", got); say("back", back);
            return 0;
        }
        """;

    /// <summary>Shows a picture of a mode, all of one number, until a key comes.</summary>
    private const string Painter = """
        int main(int argc, char **argv) {
            int mode = argv[1][0] - '0';
            int result = __syscall(SYS_SETMODE, mode, 0, 0, 0);
            if (result < 0) { say("mode", result); return 1; }
            int *to = (int *)(1594323 + (mode == 2 ? -88573 : 19683));
            for (int i = 0; i < (mode == 2 ? 104976 : 39366) / 2; i++) to[i] = 19684 * 7;
            __syscall(SYS_READKEY, 1, 0, 0, 0);
            return 0;
        }
        """;

    private static int Start(TestSystem system)
    {
        return system.Session.Computer.Video.Start;
    }

    private static void Switch(TestSystem system, int screen)
    {
        system.Session.Press(95 + screen, alt: true);
        system.Session.RunFor(1_000_000);
    }

    /// <summary>The number that the whole visible picture has, or a failure.</summary>
    private static int Number(TestSystem system)
    {
        short[] picture = new short[PictureTrytes];
        system.Session.Computer.Memory.ReadBlock(MemorySystem.VramCentre + Start(system), picture);
        int other = Array.FindIndex(picture, tryte => tryte != picture[0]);
        Assert.True(other < 0, $"The picture at {Start(system)} is {picture[0]} at the top and {(other < 0 ? 0 : picture[other])} from pixel {other} on.");
        return picture[0];
    }

    /// <summary>Looks at the picture at many moments. Returns how many different ones there were.</summary>
    private static int Watch(TestSystem system, long cycles)
    {
        Computer computer = system.Session.Computer;
        long end = computer.Cpu.Cycles + cycles;
        int start = Start(system);
        int last = Number(system);
        int pictures = 0;
        for (int look = 0; computer.Cpu.Cycles < end; look++)
        {
            system.Session.RunFor(400);
            bool hasChanged = Start(system) != start;
            if (hasChanged)
            {
                long beam = computer.Cpu.Cycles % VideoBeam.CyclesPerFrame;
                Assert.InRange(beam, Pause, VideoBeam.CyclesPerFrame - 1);
                start = Start(system);
                pictures++;
            }
            if (hasChanged || look % 23 == 0)
            {
                int number = Number(system);
                Assert.Equal(hasChanged ? last + 1 : last, number);
                last = number;
            }
        }
        return pictures;
    }

    /// <summary>The number of ticks, and the cycle at which the last one came: found while the timer runs undivided.</summary>
    private static (int Ticks, long Cycle) LastTick(TestSystem system)
    {
        Computer computer = system.Session.Computer;
        Assert.True(system.Session.RunUntil(s => s.Computer.Timer.Reload == 50_000 && s.Computer.Timer.Count is > 5000 and < 40_000, 1_000_000));
        return (system.Word(system.KernelAddress("ticks")), computer.Cpu.Cycles + computer.Timer.Count - 50_000);
    }

    private static TestSystem BootCounter()
    {
        TestSystem system = TestSystem.Boot(("COUNT", Counter), ("ASK", Asker), ("PAINT", Painter));
        system.Session.Type("count\n");
        // Its first number: before that the second picture is black, and so is the first one.
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Start == Second, 60_000_000), system.Describe());
        return system;
    }

    [Fact]
    public void Only_finished_pictures_are_seen_and_they_change_while_the_beam_is_below_them()
    {
        TestSystem system = BootCounter();
        (int ticks, long cycles) = LastTick(system);
        int pictures = Watch(system, 20_000_000);
        Assert.InRange(pictures, 40, 240);
        // The timer of the kernel also finds the pause of the beam. That may cost it next to nothing: the time to set it differs by some cycles
        // with where the code lies in the caches, and 40 in a frame of 83,349 are a second in 35 minutes of such pictures. (2027-01-01: it was 30.)
        (int ticksThen, long cyclesThen) = LastTick(system);
        double lost = (double)(cyclesThen - cycles - ((ticksThen - ticks) * 50_000L)) / pictures;
        log.WriteLine($"{pictures} pictures, the timer loses {lost:0.0} cycles with each");
        Assert.InRange(lost, -40, 40);
    }

    [Fact]
    public void The_clock_goes_on_evenly_and_the_program_sleeps_while_it_waits()
    {
        TestSystem system = TestSystem.Boot(("CLOCK", """
            int main(void) {
                __syscall(SYS_SETMODE, 1, 0, 0, 0);
                __syscall(SYS_FLIP, 1, 0, 0, 0);
                __syscall(SYS_FLIP, 1, 0, 0, 0);
                int first = __syscall(SYS_MILLIS, 0, 0, 0, 0);
                int last = first;
                int back = 0;
                int longest = 0;
                for (int n = 0; n < 120; n++) {
                    __syscall(SYS_FLIP, 1, 0, 0, 0);
                    int now = __syscall(SYS_MILLIS, 0, 0, 0, 0);
                    if (now < last) back++;
                    if (now - last > longest) longest = now - last;
                    last = now;
                }
                __syscall(SYS_SETMODE, 0, 0, 0, 0);
                say("back", back); say("longest", longest); say("all", last - first);
                return 0;
            }
            """));
        system.Session.Type("clock\n");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Start == Second, 60_000_000), system.Describe());
        long before = system.Session.Engine.Statistics.Instructions;
        long cycles = system.Session.Computer.Cpu.Cycles;
        system.Session.RunFor(5_000_000);
        long instructions = system.Session.Engine.Statistics.Instructions - before;
        Assert.InRange(instructions, 1, (system.Session.Computer.Cpu.Cycles - cycles) / 10);
        system.Expect("all=");
        system.Session.RunFor(500_000);
        Assert.Contains("back=0\n", system.Screen);
        int Value(string name) => int.Parse(System.Text.RegularExpressions.Regex.Match(system.Screen, name + @"=(-?\d+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(Value("longest"), 16, 18);
        Assert.InRange(Value("all"), 1998, 2003);
    }

    [Fact]
    public void Text_fine_graphics_strange_numbers_and_the_background_get_nothing()
    {
        TestSystem system = TestSystem.Boot(("ASK", Asker), ("STRANGE", """
            int main(void) {
                __syscall(SYS_SETMODE, 1, 0, 0, 0);
                int wrong = 0;
                int numbers[] = { -1, 2, 3, 1000, 193710244, -193710244 };
                for (int i = 0; i < 6; i++) wrong += __syscall(SYS_FLIP, numbers[i], -1, -1, -1) == E_INVALID;
                int one = __syscall(SYS_FLIP, 0, 0, 0, 0);
                int two = __syscall(SYS_FLIP, 1, 0, 0, 0);
                int black = 0;
                for (int i = 0; i < 39366; i++) black += ((char *)two)[i] == -9841;
                __syscall(SYS_SETMODE, 1, 0, 0, 0);
                int again = __syscall(SYS_FLIP, 0, 0, 0, 0);
                __syscall(SYS_SETMODE, 0, 0, 0, 0);
                int text = __syscall(SYS_FLIP, 0, 0, 0, 0);
                say("wrong", wrong); say("one", one - 1594323); say("two", two - 1594323); say("black", black);
                say("again", again - 1594323); say("text", text);
                return 0;
            }
            """));
        system.Run("ask", 0);
        Assert.Contains("got=-13\nback=-13\n", system.Screen);
        system.Run("ask 2", 0);
        Assert.DoesNotContain("got=1", system.Screen);
        system.Run("strange", 0);
        Assert.Contains($"wrong=6\none={First}\ntwo={Second}\nblack=39366\nagain={First}\ntext=-13\n", system.Screen);
        system.Session.Type("ask 1&\n");
        system.Expect("got=-5\nback=-5\n");
        Assert.Equal(0, system.Session.Computer.Video.Mode);
    }

    [Fact]
    public void A_program_in_the_background_cannot_turn_the_pictures_of_another_one()
    {
        TestSystem system = TestSystem.Boot(("COUNT", Counter), ("NOISE", """
            int main(void) {
                __syscall(SYS_SLEEP, 3000, 0, 0, 0);
                for (int i = 0; i < 3000; i++) { __syscall(SYS_FLIP, i % 2, 0, 0, 0); __syscall(SYS_SLEEP, 10, 0, 0, 0); }
                return 0;
            }
            """));
        system.Session.Type("noise&\ncount\n");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Start == Second, 60_000_000), system.Describe());
        system.Session.RunFor(15_000_000);
        Assert.True(Watch(system, 6_000_000) > 10);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("2")]
    public void Nobody_gets_a_second_picture_while_another_screen_shows_one(string mode)
    {
        TestSystem system = TestSystem.Boot(("ASK", Asker), ("PAINT", Painter));
        Switch(system, 2);
        system.Session.Type($"paint {mode}\n");
        system.Session.RunFor(20_000_000);
        Assert.Equal(mode == "1" ? 1 : 2, system.Session.Computer.Video.Mode);
        Switch(system, 1);
        system.Run("ask 1", 0);
        Assert.Contains("got=-5\n", system.Screen);
        Switch(system, 2);
        if (mode == "2")
        {
            // The part of the fine picture that would have been the second one is as it was.
            Assert.Equal(7, Number(system));
        }
        system.Session.Type("x");
        system.Expect("exit=0");
        Switch(system, 1);
        system.Run("ask 1", 0);
        Assert.Contains($"got={MemorySystem.VramCentre + Second}\nback={MemorySystem.VramCentre + First}\n", system.Screen);
    }

    [Fact]
    public void Nobody_opens_a_picture_while_another_screen_has_two()
    {
        TestSystem system = BootCounter();
        Switch(system, 2);
        Assert.Equal(0, system.Session.Computer.Video.Mode);
        foreach (string mode in new[] { "1", "2" })
        {
            system.Session.Type($"paint {mode}\n");
            system.Expect("mode=-5\nexit=1\n");
            system.Session.Type("\n");
        }
        // It goes on drawing unseen, and this screen stays text.
        Assert.Equal(75_452 + 4374, Start(system));
        Switch(system, 1);
        Assert.Equal(1, system.Session.Computer.Video.Mode);
        Assert.True(Watch(system, 4_000_000) > 5);
        system.Session.Press('C', ctrl: true);
        system.Expect("^C");
        Switch(system, 2);
        system.Session.Type("paint 2\n");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode == 2, 20_000_000), system.Describe());
    }

    [Fact]
    public void After_a_program_was_ended_the_next_one_has_one_picture_at_the_old_place()
    {
        TestSystem system = BootCounter();
        Assert.Equal(Second, Start(system));
        system.Session.Press('C', ctrl: true);
        system.Expect("^C");
        Assert.Equal(0, system.Session.Computer.Video.Mode);
        system.Session.Type("paint 1\n");
        system.Session.RunFor(15_000_000);
        Assert.Equal(1, system.Session.Computer.Video.Mode);
        Assert.Equal(First, Start(system));
        Assert.Equal(7, Number(system));
        system.Session.Type("x");
        system.Expect("exit=0");
    }

    [Fact]
    public void Back_to_one_picture_the_last_one_stays_on_the_screen()
    {
        TestSystem system = TestSystem.Boot(("BACK", """
            int main(int argc, char **argv) {
                char *to = (char *)(1594323 + 19683);
                __syscall(SYS_SETMODE, 1, 0, 0, 0);
                for (int n = 1; n < argv[1][0] - '0'; n++) {
                    to = (char *)__syscall(SYS_FLIP, 1, 0, 0, 0);
                    for (int i = 0; i < 39366; i++) to[i] = n;
                }
                __syscall(SYS_FLIP, 1, 0, 0, 0);
                to = (char *)__syscall(SYS_FLIP, 0, 0, 0, 0);
                if (to != (char *)(1594323 + 19683)) return 9;
                __syscall(SYS_READKEY, 1, 0, 0, 0);
                return 0;
            }
            """));
        for (int count = 3; count < 5; count++)
        {
            system.Session.Type($"back {count}\n");
            system.Session.RunFor(20_000_000);
            Assert.Equal(1, system.Session.Computer.Video.Mode);
            Assert.Equal(First, Start(system));
            Assert.Equal(count - 1, Number(system));
            system.Session.Type("x");
            system.Expect("exit=0");
            system.Session.Type("\n");
        }
    }

    [Fact]
    public void A_kill_at_any_moment_leaves_a_clean_screen()
    {
        TestSystem system = TestSystem.Boot(("COUNT", Counter), ("KILL", """
            int main(void) {
                struct procinfo p;
                for (int i = 0; i < 40; i++) {
                    if (__syscall(SYS_PROCINFO, i, &p, 0, 0) >= 0 && p.name[0] == 'C' && p.name[1] == 'O' && p.name[2] == 'U')
                        say("kill", __syscall(SYS_KILL, p.pid, 0, 0, 0));
                }
                return 0;
            }
            """));
        for (int i = 0; i < 4; i++)
        {
            Switch(system, 1);
            system.Session.Type("count\n");
            Assert.True(system.Session.RunUntil(s => s.Computer.Video.Start == Second, 60_000_000), system.Describe());
            system.Session.RunFor(1_000_000 + (31_000 * i));
            Switch(system, 2);
            system.Run("kill", 0);
            Assert.Contains("kill=0", system.Screen);
            Switch(system, 1);
            Assert.Equal(0, system.Session.Computer.Video.Mode);
            system.Expect("ready0>");
        }
    }

    [Fact]
    public void A_snapshot_keeps_both_pictures_and_the_time_of_the_change()
    {
        TestSystem system = BootCounter();
        system.Session.RunFor(777_777);
        byte[] saved = Snapshot.Save(system.Session.Computer);
        List<(long, int, int)> Follow()
        {
            List<(long, int, int)> seen = [];
            for (int i = 0; i < 2000; i++)
            {
                system.Session.RunFor(500);
                seen.Add((system.Session.Computer.Cpu.Cycles, Start(system), Number(system)));
            }
            return seen;
        }

        List<(long, int, int)> first = Follow();
        Snapshot.Restore(system.Session.Computer, saved);
        List<(long, int, int)> second = Follow();
        Assert.True(first.DistinctBy(moment => moment.Item3).Count() > 3);
        Assert.Equal(first.Select(moment => (moment.Item2, moment.Item3)).Distinct(), second.Select(moment => (moment.Item2, moment.Item3)).Distinct());
    }
}
