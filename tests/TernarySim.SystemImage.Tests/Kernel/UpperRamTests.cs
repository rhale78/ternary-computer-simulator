namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>The 4,782,969 trytes from 2,391,485 on: who gets them, who does not, and what a machine without them does.</summary>
public sealed class UpperRamTests
{
    private const string Calls = """
        #define alloc(n) __syscall(SYS_ALLOC, n, 0, 0, 0)
        #define release(a) __syscall(SYS_FREE, a, 0, 0, 0)
        #define LOW 2391485
        #define HIGH 7174453
        #define CHECK(what, wanted) { int got = what; if (got != wanted) { say("line", __LINE__); say("got", got); return 1; } }

        """;

    private const string Hello = "int main(void) { print(\"hello\\n\"); return 0; }";

    private const string Free = """
        int main(void) {
            struct meminfo m;
            __syscall(SYS_MEMINFO, &m, sizeof(m), 0, 0);
            say("total", m.total); say("free", m.free); say("largest", m.largest); say("upper", m.upper); say("upper free", m.upper_free);
            return 0;
        }
        """;

    private static TestSystem Boot(string name, string body, params (string Name, string Source)[] more)
    {
        return TestSystem.Boot([(name, Calls + body), ("HELLO", Hello), ("FREE", Free), .. more]);
    }

    private static void AssertAlive(TestSystem system)
    {
        system.Run("hello");
        Assert.DoesNotContain("PANIC", system.Session.Log);
    }

    [Fact]
    public void Only_what_does_not_fit_into_the_RAM_goes_into_the_upper_RAM()
    {
        TestSystem system = Boot("FIRST", """
            int main(void) {
                int small = alloc(1000);
                int large = alloc(1000000);
                int all;
                if (small < 365 || small > 797161) return 2;
                if (large < LOW || large > HIGH) return 3;
                char *p = (char *)large;
                p[0] = 1; p[999999] = 2; p[500000] = 3;
                CHECK(p[0] + p[999999] * 10 + p[500000] * 100, 321);
                CHECK(alloc(4782969), 0);
                CHECK(release(large + 1), E_INVALID);
                CHECK(release(LOW), E_INVALID);
                CHECK(release(large), 0);
                CHECK(release(large), E_INVALID);
                all = alloc(4782969 - 8);
                CHECK(all, LOW + 8);
                ((char *)all)[4782969 - 9] = 7;
                CHECK(alloc(900000), 0);
                CHECK(release(small), 0);
                return 0;                       /* the end of the program gives the rest back */
            }
            """);
        system.Run("free");
        Assert.Contains("total=5579766\n", system.Screen);
        Assert.Contains("largest=4782961\nupper=4782969\nupper free=4782969\n", system.Screen);
        system.Run("first");
        system.Run("free");
        Assert.EndsWith("largest=4782961\nupper=4782969\nupper free=4782969\nexit=0\nready0>", system.Screen.TrimEnd());
        AssertAlive(system);
    }

    /// <summary>The whole program lies there: its code, its variables, its stack. The timer interrupts it, and the disk writes into it.</summary>
    [Fact]
    public void A_program_that_is_too_large_for_the_RAM_runs_in_the_upper_RAM()
    {
        TestSystem system = Boot("LARGE", """
            char bulk[4000] = { 5, 4, 3 };
            char room[900000];
            int depth(int n) { return n ? depth(n - 1) + 1 : 0; }
            int main(int argc, char **argv) {
                int here;
                if (bulk[1] != 4 || (int)main < LOW || (int)room < LOW || (int)&here < LOW) return 2;
                CHECK(depth(500), 500);
                for (int i = 0; i < 900000; i += 729) CHECK(room[i], 0);
                int from = __syscall(SYS_OPEN, "C:\\HELLO.EXE", O_READ, 0, 0);
                int n = __syscall(SYS_READ, from, room + 101, 100000, 0);
                if (n < 50) return 3;
                CHECK(room[101], 'T');
                int to = __syscall(SYS_OPEN, "C:\\COPY.EXE", O_CREATE, 0, 0);
                CHECK(__syscall(SYS_WRITE, to, room + 101, n, 0), n);
                __syscall(SYS_CLOSE, to, 0, 0, 0);
                /* Whole sectors go straight from the disk into the memory of the program. */
                char *near = (char *)alloc(3000);
                int shell = __syscall(SYS_OPEN, "C:\\LARGE.EXE", O_READ, 0, 0);
                CHECK((int)near < 797161, 1);
                CHECK(__syscall(SYS_READ, shell, near, 2187, 0), 2187);
                __syscall(SYS_SEEK, shell, 0, 0, 0);
                CHECK(__syscall(SYS_READ, shell, room + 200000, 2187, 0), 2187);
                for (int i = 0; i < 2187; i++) CHECK(room[200000 + i], near[i]);
                int start = __syscall(SYS_MILLIS, 0, 0, 0, 0);
                while (__syscall(SYS_MILLIS, 0, 0, 0, 0) - start < 60) { }
                say(argv[0], argc);
                return 0;
            }
            """);
        system.Run("large");
        system.Run("copy");
        Assert.Contains("hello", system.Screen);
        system.Run("free");
        Assert.Contains("upper free=4782969\n", system.Screen);
        system.CheckedVolume();
        AssertAlive(system);
    }

    /// <summary>The first page of a process is the one that the kernel gave it; the pages around it belong to nobody.</summary>
    [Theory]
    [InlineData("2391485")]
    [InlineData("7174453")]
    [InlineData("4782969")]
    [InlineData("7174454")]
    [InlineData("2391484")]
    [InlineData("1700000")]
    public void Memory_that_was_not_given_to_a_program_is_closed(string address)
    {
        TestSystem system = Boot("TOUCH", $$"""
            int main(void) { char *p = (char *){{address}}; print("before\n"); *p = 5; print("after\n"); return 0; }
            """, ("PEEK", $$"""int main(void) { say("seen", *(char *){{address}}); return 0; }"""));
        system.Run("touch", -1);
        Assert.Contains("before\n", system.Screen);
        Assert.DoesNotContain("after", system.Screen);
        system.Run("peek", -1);
        Assert.DoesNotContain("seen", system.Screen);
        AssertAlive(system);
    }

    [Fact]
    public void The_memory_of_another_program_is_closed()
    {
        TestSystem system = Boot("OWNER", """
            int main(void) {
                char *p = (char *)alloc(900000);
                CHECK((int)p, LOW + 8);
                p[0] = 77;
                char *args[2];
                args[0] = "THIEF"; args[1] = NULL;
                int pid = __syscall(SYS_SPAWN, "C:\\THIEF.EXE", args, 0, NULL);
                CHECK(__syscall(SYS_WAIT, pid, 0, 0, 0), -1);
                CHECK(p[0], 77);
                return 0;
            }
            """, ("THIEF", Calls + """
            int main(void) {
                CHECK(__syscall(SYS_WRITE, 1, LOW + 8, 5, 0), E_INVALID);
                CHECK(__syscall(SYS_GETCWD, LOW + 8, 5, 0, 0), E_INVALID);
                CHECK(release(LOW + 8), E_INVALID);
                print("thief\n");
                *(char *)(LOW + 8) = 1;
                print("stolen\n");
                return 0;
            }
            """));
        system.Run("owner");
        Assert.Contains("thief\n", system.Screen);
        Assert.DoesNotContain("stolen", system.Screen);
        AssertAlive(system);
    }

    /// <summary>What a program may not touch itself, no call may touch for it.</summary>
    [Fact]
    public void Calls_refuse_buffers_across_the_edges()
    {
        TestSystem system = Boot("EDGES", """
            #define BAD(address, n) { \
                CHECK(__syscall(SYS_READ, from, address, n, 0), E_INVALID); \
                CHECK(__syscall(SYS_WRITE, to, address, n, 0), E_INVALID); }
            int main(void) {
                int from = __syscall(SYS_OPEN, "C:\\HELLO.EXE", O_READ, 0, 0);
                int to = __syscall(SYS_OPEN, "C:\\OUT", O_CREATE, 0, 0);
                BAD(LOW, 10)
                BAD(LOW - 5, 3)
                BAD(LOW - 5, 10)
                BAD(HIGH, 1)
                BAD(HIGH, 2)
                BAD(HIGH + 1, 1)
                BAD(1594323 + 88570, 10)                /* from the video memory into nothing */
                BAD(1594323, 1000000)                   /* and through the nothing into the upper RAM */
                BAD(797161, 1700000)
                BAD(193710244, 1)
                BAD(LOW, 193710244)
                int all = alloc(4782969 - 8);
                CHECK(all, LOW + 8);
                BAD(HIGH, 2)
                BAD(HIGH + 1, 1)
                BAD(LOW - 1, 2)
                BAD(1594323, 1000000)
                BAD(LOW + 8, 193710244)
                CHECK(__syscall(SYS_READ, from, HIGH, 1, 0), 1);
                CHECK(*(char *)HIGH, 'T');
                CHECK(__syscall(SYS_WRITE, to, HIGH, 1, 0), 1);
                CHECK(__syscall(SYS_READ, from, HIGH - 49, 50, 0), 50);
                print("done\n");
                return 0;
            }
            """);
        system.Run("edges");
        Assert.Contains("done\n", system.Screen);
        system.CheckedVolume();
        AssertAlive(system);
    }

    /// <summary>There are more pages now than the table of the kernel has entries. The kernel keeps what it needs itself.</summary>
    [Fact]
    public void A_program_that_takes_page_after_page_leaves_the_kernel_enough()
    {
        TestSystem system = Boot("PAGES", """
            int main(void) {
                int blocks = 0;
                while (alloc(1)) blocks++;
                say("blocks", blocks);
                int ends[2];
                int pipes = 0;
                while (pipes < 9 && __syscall(SYS_PIPE, ends, 0, 0, 0) == 0) pipes++;       /* the kernel wants a block for each */
                say("pipes", pipes);
                return 0;
            }
            """);
        system.Run("pages");
        Assert.Contains("pipes=9\n", system.Screen);
        Assert.InRange(int.Parse(system.Screen.Split("blocks=")[1].Split('\n')[0]), 1000, 2000);
        system.Run("free");
        Assert.Contains("upper free=4782969\n", system.Screen);
        AssertAlive(system);
    }

    /// <summary>A stack in the upper RAM ends at a page that belongs to nobody, like any other.</summary>
    [Fact]
    public void A_stack_that_overflows_there_costs_only_its_program()
    {
        TestSystem system = Boot("DEEP", """
            char room[900000];
            int deep(int n) { char space[400]; space[0] = n; return deep(n + 1) + space[0]; }
            int main(void) { return deep(1) + room[5]; }
            """);
        system.Run("deep", -1);
        Assert.Contains("DEEP was stopped", system.Screen);
        system.Run("free");
        Assert.Contains("upper free=4782969\n", system.Screen);
        AssertAlive(system);
    }

    [Fact]
    public void A_machine_without_the_upper_RAM_works_as_before()
    {
        TestSystem system = TestSystem.BootSmall(("SMALL", Calls + """
            int main(void) {
                CHECK(alloc(797161), 0);
                CHECK(alloc(1000000), 0);
                CHECK(release(LOW + 8), E_INVALID);
                CHECK(release(HIGH), E_INVALID);
                CHECK(__syscall(SYS_WRITE, 1, LOW, 5, 0), E_INVALID);
                if (alloc(700000) == 0) return 2;
                *(char *)LOW = 5;
                print("not stopped\n");
                return 0;
            }
            """), ("FREE", Free), ("HELLO", Hello), ("LARGE", "char room[900000]; int main(void) { return room[1]; }"));
        system.Run("free");
        Assert.Contains("total=796797\n", system.Screen);
        Assert.Contains("upper=0\nupper free=0\n", system.Screen);
        system.Run("small", -1);
        Assert.DoesNotContain("line=", system.Screen);
        Assert.DoesNotContain("not stopped", system.Screen);
        system.Session.Type("large\n");
        system.Expect("spawn failed=");
        AssertAlive(system);
    }

    /// <summary>A program from before the upper RAM has room for four numbers only.</summary>
    [Fact]
    public void An_old_program_gets_the_four_numbers_that_it_knows()
    {
        TestSystem system = Boot("OLD", """
            int main(void) {
                int m[6];
                m[4] = 12345; m[5] = 54321;
                CHECK(__syscall(SYS_MEMINFO, m, 0, 0, 0), 0);
                CHECK(m[0], 5579766);
                CHECK(m[4], 12345);
                CHECK(m[5], 54321);
                return 0;
            }
            """);
        system.Run("old");
        AssertAlive(system);
    }
}
