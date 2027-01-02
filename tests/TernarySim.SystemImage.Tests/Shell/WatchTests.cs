using System.Text.RegularExpressions;
using TernarySim.Machine;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>The bus watcher U26 under TernDOS: a program finds out who touches its memory, and PERF shows where the time goes.</summary>
public sealed class WatchTests
{
    /// <summary>The second thread writes one element too many, and that is the variable behind the array.</summary>
    private const string Guarded = """
        #include <stdio.h>
        #include <thread.h>
        #include <stdlib.h>
        #include <dos.h>
        #include <watch.h>
        struct { int list[9]; int precious; } data;
        int spoil(void *unused) {
            for (int i = 0; i <= 9; i++) { data.list[i] = i * i; }
            return 0;
        }
        int main(int argc, char **argv) {
            struct touch t;
            data.precious = 1;
            printf("set %d\n", watch_place(0, &data.precious, sizeof(int), WATCH_WRITES));
            printf("nothing %d\n", watch_wait(&t, 50));
            thread_start(spoil, NULL);
            printf("hit %d\n", watch_wait(&t, 1000));
            printf("place %d write %d chip %d mine %d there %d value %d\n", t.place, t.direction, t.by_chip, t.pid == dos_getpid(), t.address == (int)&data.precious, data.precious);
            printf("code %d\n", t.code >= (int)spoil && t.code < (int)main);
            watch_place(0, NULL, 0, 0);
            data.precious = 5;
            printf("quiet %d\n", watch_wait(&t, 50));
            return 0;
        }
        """;

    [Fact]
    public void A_program_learns_who_has_written_to_its_variable()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\BIN\GUARDED.EXE", Guarded));
        string screen = system.Run("guarded", 2_000_000_000);
        Assert.Contains("set 0", screen);
        Assert.Contains("nothing 0", screen);
        Assert.Contains("hit 1", screen);
        Assert.Contains("place 0 write -1 chip 0 mine 1 there 1 value 81", screen);
        Assert.Contains("code 1", screen);
        Assert.Contains("quiet 0", screen);
    }

    private const string Reader = """
        #include <stdio.h>
        #include <stdlib.h>
        #include <dos.h>
        #include <watch.h>
        char buffer[2187];
        int main(int argc, char **argv) {
            struct touch t;
            FILE *f = fopen("C:\\BIG.TXT", "w");
            for (int i = 0; i < 400; i++) { fprintf(f, "line %d of a long file\n", i); }
            fclose(f);
            if (argc > 1) {
                printf("second %d\n", watch_place(0, buffer, 9, 0));
                return 0;
            }
            printf("low %d\n", watch_place(0, (void *)-2000, 9, 0));
            printf("which %d\n", watch_place(2, buffer, 9, 0));
            watch_place(1, buffer + 1000, 9, WATCH_WRITES);
            printf("denied: "); fflush(stdout);
            system("reader x");
            bus_start();
            int h = dos_open("C:\\BIG.TXT", O_READ);
            dos_read(h, buffer, 2187);
            dos_close(h);
            printf("touched %d", watch_wait(&t, 0));
            printf(" chip %d system %d write %d\n", t.by_chip, t.code == 0, t.direction);
            bus_stop();
            int writes = bus_count(BUS_WRITES);
            printf("counted %d %d\n", writes > 200, writes == bus_count(BUS_WRITES));
            return 0;
        }
        """;

    /// <summary>The disk controller fills the buffer by itself, while the program sleeps. The chip has one owner at a time.</summary>
    [Fact]
    public void The_disk_controller_is_noticed_too_and_a_second_program_has_to_wait()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\BIN\READER.EXE", Reader));
        string screen = system.Run("reader", 4_000_000_000);
        Assert.Matches(@"low -\d+", screen);
        Assert.Matches(@"which -\d+", screen);
        Assert.Matches(@"denied: second -\d+", screen);
        Assert.Contains("touched 1 chip 1 system 1 write -1", screen);
        Assert.Contains("counted 1 1", screen);
        // The program is over, so the next one may have the chip.
        Assert.Contains("second 0", system.Run("cls\nreader x", 4_000_000_000));
        Assert.False(system.Session.Computer.Watcher.State.Runs);
    }

    private const string Rules = """
        #include <stdio.h>
        #include <stdlib.h>
        #include <dos.h>
        #include <watch.h>
        static int one[9];
        static int two[9];
        static void rest(void) { for (volatile int i = 0; i < 500; i++) { } }
        int main(int argc, char **argv) {
            struct touch t;
            int how = argc > 1 ? argv[1][0] : 0;
            if (how == 'x') {
                printf("other: start %d stop %d count %d\n", bus_start(), bus_stop(), bus_count(BUS_INSTRUCTIONS));
                return 0;
            }
            if (how == 'm') {
                char *mine = (char *)__syscall(SYS_ALLOC, 60000, 0, 0, 0);
                for (int i = 0; i < 60000; i++) { mine[i] = 1; }
                return 0;
            }
            if (how == 'd') {
                watch_place(0, one, 2, 0);
                system("rules x");
                system("perf which which");
            }
            if (how == 'f') {
                char *p = (char *)__syscall(SYS_ALLOC, 60000, 0, 0, 0);
                watch_place(0, p, 60000, 0);
                watch_place(1, one, 2, WATCH_WRITES);
                __syscall(SYS_FREE, (int)p, 0, 0, 0);
                system("rules m");
                printf("freed: wait %d\n", watch_wait(&t, 0));
                one[0] = 1;
                printf("kept: wait %d\n", watch_wait(&t, 50));
            }
            if (how == 'l') {
                watch_place(-1, &one[0], 2, WATCH_WRITES);
                watch_place(1, &one[5], 2, WATCH_WRITES);
                one[0] = 1;
                rest();
                one[5] = 1;
                bus_start();
                watch_place(0, two, 2, WATCH_WRITES);
                printf("first: wait %d place %d more %d\n", watch_wait(&t, 0), 0, 0);
                printf("place %d more %d\n", t.place, t.more);
            }
            if (how == 's') {
                watch_place(0, one, 27, WATCH_WRITES);
                bus_stop();
                int a = bus_count(BUS_INSTRUCTIONS);
                printf("STOPPED\n");
                dos_sleep(200);
                printf("ran on %d\n", bus_count(BUS_INSTRUCTIONS) != a);
                watch_place(0, NULL, 0, 0);
                a = bus_count(BUS_INSTRUCTIONS);
                rest();
                printf("rests %d\n", bus_count(BUS_INSTRUCTIONS) == a);
            }
            return 0;
        }
        """;

    [Fact]
    public void Another_program_is_told_that_the_chip_is_taken()
    {
        string screen = ShellSystem.Boot((@"C:\BIN\RULES.EXE", Rules)).Run("rules d", 4_000_000_000);
        Assert.Contains("other: start -5 stop -5 count 0", screen);
        Assert.Contains("PERF: another program uses the bus watcher", screen);
    }

    /// <summary>The block may belong to somebody else a moment later.</summary>
    [Fact]
    public void Memory_that_was_given_back_is_not_watched_any_more()
    {
        string screen = ShellSystem.Boot((@"C:\BIN\RULES.EXE", Rules)).Run("rules f", 4_000_000_000);
        Assert.Contains("freed: wait 0", screen);
        Assert.Contains("kept: wait 1", screen);
    }

    /// <summary>Neither the counters nor another place make it forget what it has seen.</summary>
    [Fact]
    public void The_first_touch_is_told()
    {
        string screen = ShellSystem.Boot((@"C:\BIN\RULES.EXE", Rules)).Run("rules l", 4_000_000_000);
        Assert.Contains("first: wait 1", screen);
        Assert.Contains("place -1", screen);
    }

    /// <summary>An interrupt that was on its way when the program stopped the chip must not start it again.</summary>
    [Fact]
    public void A_late_interrupt_changes_nothing()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\BIN\RULES.EXE", Rules));
        system.Session.Type("rules s\n");
        Assert.True(system.Session.RunUntil(s => s.Screen.Contains("STOPPED"), 1_000_000_000), system.Screen);
        system.Session.Computer.MoreInterrupts.Pulse(InterruptController.WatchLine);
        Assert.True(system.Session.RunUntil(s => s.Screen.Contains("rests "), 1_000_000_000), system.Screen);
        Assert.Contains("ran on 0", system.Screen);
        Assert.Contains("rests 1", system.Screen);
    }

    [Fact]
    public void The_sample_names_the_culprit()
    {
        string screen = ShellSystem.Boot().Run(@"\samples\culprit", 2_000_000_000);
        Assert.Matches(@"It was Carla, \d+ trytes behind the start of fill\(\)", screen);
        Assert.Matches(@"Filling 27 places took \d+ writes", screen);
    }

    [Fact]
    public void Perf_shows_where_the_time_goes()
    {
        ShellSystem system = ShellSystem.Boot();
        string screen = system.Run("perf which which", 4_000_000_000);
        Assert.Contains(@"C:\BIN\WHICH.EXE", screen);
        int Number(string name)
        {
            Match match = Regex.Match(screen, Regex.Escape(name) + @" +([\d,]+)");
            Assert.True(match.Success, $"{name} is missing:\n{screen}");
            return int.Parse(match.Groups[1].Value.Replace(",", ""));
        }
        int cycles = Number("Cycles");
        int instructions = Number("Instructions");
        Assert.InRange(instructions, 10_000, cycles);
        Assert.InRange(Number("Asleep"), 0, cycles);
        Assert.InRange(Number("Waiting for memory"), 1, cycles);
        Assert.True(Number("Stores") > 100 && Number("Loads over the bus") > 100 && Number("Fetches over the bus") > 100);
        Assert.Contains("Usage", system.Run("cls\nperf"));
        Assert.Contains("nosuch", system.Run("cls\nperf nosuch"), StringComparison.OrdinalIgnoreCase);
    }
}
