namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>
/// What the kernel may cost, in processor cycles; the machine makes 5,000 of them in a millisecond. Writing 60,000 trytes
/// takes 38,000 to 54,000 cycles for the same work: the cache is direct-mapped, and which functions of the kernel drive each
/// other out of it changes with every line of code before them (measured on 2026-12-24 with nothing but padding). The limits
/// leave about a quarter of room, so they catch a change that would be felt, not a few instructions.
/// </summary>
public sealed class SpeedTests(Xunit.Abstractions.ITestOutputHelper output)
{
    /// <summary>Prints the cycles that `work` takes, divided by `rounds`. The output goes to a file, so printing disturbs nothing.</summary>
    private const string Meter = """
        int log;
        int cycles(void) { int now; asm(" MFS A, CYC\n ST [FP-2], A"); return now; }
        void note(char *name, int n) {
            char text[12];
            int i = 12;
            text[--i] = '\n';
            do { text[--i] = '0' + n % 10; n /= 10; } while (n);
            __syscall(SYS_WRITE, log, name, length(name), 0);
            __syscall(SYS_WRITE, log, "=", 1, 0);
            __syscall(SYS_WRITE, log, &text[i], 12 - i, 0);
        }
        #define MEASURE(name, rounds, work) { int t0 = cycles(); for (int r = 0; r < rounds; r++) { work; } note(name, (cycles() - t0) / rounds); }

        """;

    private const string Body = """
        char buf[60000];
        char lines[8200];
        struct dirent e;
        int main(int argc, char **argv) {
            char *a[4];
            int h;
            a[0] = "LARGE"; a[1] = "x"; a[2] = NULL;
            log = __syscall(SYS_OPEN, "C:\\SPEED.LOG", O_CREATE, 0, 0);
            for (int i = 0; i < 8100; i++) lines[i] = i % 81 == 80 ? '\n' : 'a' + i % 26;
            for (int i = 0; i < 25; i++) print("\n");
            MEASURE("system call", 100, __syscall(SYS_GETPID, 0, 0, 0, 0))
            MEASURE("yield", 100, __syscall(SYS_YIELD, 0, 0, 0, 0))
            MEASURE("one character", 70, __syscall(SYS_WRITE, 1, "x", 1, 0))
            MEASURE("clear", 10, __syscall(SYS_CLEAR, 0, 0, 0, 0))
            MEASURE("scroll one line", 50, __syscall(SYS_SCROLL, 0, 24, 1, 0))
            for (int i = 0; i < 25; i++) print("\n");
            MEASURE("100 lines in one write", 1, __syscall(SYS_WRITE, 1, lines, 8100, 0))
            MEASURE("100 lines one by one", 1, for (int k = 0; k < 100; k++) __syscall(SYS_WRITE, 1, &lines[k * 81], 81, 0))
            MEASURE("alloc and free", 50, __syscall(SYS_FREE, __syscall(SYS_ALLOC, 1000, 0, 0, 0), 0, 0, 0))
            h = __syscall(SYS_OPEN, "C:\\BIG", O_CREATE, 0, 0);
            MEASURE("write 60 KT", 1, __syscall(SYS_WRITE, h, buf, 60000, 0))
            __syscall(SYS_CLOSE, h, 0, 0, 0);
            __syscall(SYS_SYNC, 0, 0, 0, 0);
            h = __syscall(SYS_OPEN, "C:\\BIG", O_READ, 0, 0);
            MEASURE("read 60 KT", 1, __syscall(SYS_READ, h, buf, 60000, 0))
            __syscall(SYS_CLOSE, h, 0, 0, 0);
            MEASURE("open and close", 10, __syscall(SYS_CLOSE, __syscall(SYS_OPEN, "C:\\BIG", O_READ, 0, 0), 0, 0, 0))
            MEASURE("next directory entry", 3, __syscall(SYS_READDIR, "C:\\", r, &e, 0))
            MEASURE("run a 60 KT program", 1, __syscall(SYS_WAIT, __syscall(SYS_SPAWN, "C:\\LARGE.EXE", a, 0, NULL), 0, 0, 0))
            return 0;
        }
        """;

    [Fact]
    public void Everyday_work_stays_below_its_limit()
    {
        string large = "int table[30000] = { " + string.Join(", ", Enumerable.Range(1, 30000)) + " }; " +
            "char *names[300] = { " + string.Join(", ", Enumerable.Range(1, 300).Select(i => $"\"n{i}\"")) + " }; " +
            "int main(void) { return names[299][1] - '3' + table[0] - 1; }";
        TestSystem system = TestSystem.Boot(("SPEED", Meter + Body), ("LARGE", large));
        system.Run("speed");
        string log = system.CheckedVolume().ReadText(@"C:\SPEED.LOG");
        output.WriteLine(log);
        Dictionary<string, int> cost = log.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('=')).ToDictionary(part => part[0], part => int.Parse(part[1]));
        (string What, int Limit)[] limits =
        [
            // 2026-12-25: one character was 1_800. It took 1,763 cycles before pins.c came into the kernel and takes 1,804 to 1,817 now, or less than
            // 1,800, depending only on how much code lies in front of it: the caches again.
            // 2026-12-25: scrolling was 16_000 and 100 lines one by one 1_950_000 before the block mover U19 did it.
            // 2026-12-25: one character was 1_890. With threads and blockfind in the kernel it takes 1,951. The same kernel with 3 to 35 useless
            // statements in console.c takes 1,802 to 1,962, so this is again only where the code lies.
            // 2026-12-26: was 2_000, and 1,999 were measured. con_write has a short way for one character now: 1,448.
            ("system call", 660), ("yield", 1_250), ("one character", 1_700), ("clear", 10_000), ("scroll one line", 13_000),
            ("100 lines in one write", 370_000), ("100 lines one by one", 1_600_000), ("alloc and free", 2_900),
            // 2026-12-26: was 60_000 and 21_000. The disk controller moves every sector over the bus now, 243 transactions of three cycles, and
            // until then a sector cost 27 cycles, which no wire could do. Measured: 133,018 and 95,055.
            // Later that day the chip pauses for 162 cycles after a burst and not 27, so that programs keep two thirds of their speed beside it.
            // Here the only program sleeps, and pays for it: 230,142 and 193,966.
            ("write 60 KT", 250_000), ("read 60 KT", 210_000), ("open and close", 9_500), ("next directory entry", 4_000),
            // 2026-12-24: was 65_000. The crash-safe disk had used up its room (64,590), and moving kernel code by a few trytes
            // changes this by 1 % through the caches.
            // 2026-12-26: was 80_000, before the disk controller used the bus. Measured: 156,962, and 258,143 with the longer pause.
            ("run a 60 KT program", 280_000),
        ];
        Assert.All(limits, limit => Assert.True(cost[limit.What] <= limit.Limit, $"{limit.What}: {cost[limit.What]} cycles, limit {limit.Limit}\n{log}"));
    }

    [Fact]
    public void The_machine_reaches_its_prompt_in_less_than_two_seconds()
    {
        Assert.InRange(TestSystem.Boot().Session.Computer.Cpu.Cycles, 1, 9_000_000);
    }
}
