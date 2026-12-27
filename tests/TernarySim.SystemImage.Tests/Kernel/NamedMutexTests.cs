using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>Mutexes with a name, which several programs share: mutex_open() of &lt;thread.h&gt;. One program is called T, the other one U.</summary>
public sealed class NamedMutexTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private const string Header = """
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        #include <dos.h>
        #include <thread.h>

        """;

    /// <summary>Takes the mutex DOOR, says so, and then does what its first letter says: sleeps, ends without giving it back, crashes, closes.</summary>
    private const string Holder = Header + """
        int main(int argc, char **argv) {
            int how = argc > 2 ? MUTEX_STAYS : 0;
            int door = mutex_open("door", how);
            printf("T has %d\n", mutex_take(door, -1));
            switch (argv[1][0]) {
            case 's': dos_sleep(3000); printf("T gives %d\n", mutex_give(door)); break;
            case 'l': dos_sleep(100000); break;
            case 'c': *(volatile int *)0 = 1; break;
            case 'e': return 0;
            case 'x': dos_close(door); dos_sleep(100000); break;
            }
            return 0;
        }
        """;

    /// <summary>Opens the same mutex and does with it what the letters of its argument say, one after the other.</summary>
    private const string User = Header + """
        int main(int argc, char **argv) {
            int door = mutex_open("DOOR", 0);
            printf("U");
            for (char *p = argv[1]; *p; p++) {
                if (*p == 't') printf(" t%d", mutex_take(door, 0));
                if (*p == 'w') printf(" w%d", mutex_take(door, 500));
                if (*p == 'f') printf(" f%d", mutex_take(door, -1));
                if (*p == 'g') printf(" g%d", mutex_give(door));
                if (*p == 's') dos_sleep(20000);
            }
            printf("\n");
            return 0;
        }
        """;

    private static ShellSystem Boot(params (string, string)[] more)
    {
        return ShellSystem.Boot([(@"C:\T\T.EXE", Holder), (@"C:\T\U.EXE", User), .. more]);
    }

    private static void Background(ShellSystem system, string command)
    {
        system.Run(command + " &");
        system.Session.RunFor(5_000_000);
    }

    [Fact]
    public void Two_programs_share_a_mutex_by_its_name()
    {
        ShellSystem system = Boot();
        Background(system, @"\t\t s");
        // Not now, not within half a second, not theirs to give; then it waits until T gives it.
        Assert.Contains("U t0 w0 g-5 f1 g0 t1", system.Run(@"\t\u twgfgt"));
    }

    [Fact]
    public void Whoever_has_it_cannot_take_it_again_and_a_free_one_cannot_be_given()
    {
        ShellSystem system = Boot();
        Assert.Contains("U g-13 t1 t-5 f-5 g0 g-13", system.Run(@"\t\u gttfgg"));
    }

    [Theory]
    [InlineData("e")]
    [InlineData("c")]
    public void It_ends_with_its_program(string how)
    {
        ShellSystem system = Boot();
        Assert.Contains("T has 1", system.Run(@"\t\t " + how));
        Assert.Contains("U t1", system.Run(@"\t\u t"));     // a new one: nothing is known of the old one
    }

    [Fact]
    public void Who_waits_for_a_program_that_is_killed_gets_it_and_is_told()
    {
        ShellSystem system = Boot((@"C:\T\K.EXE", Header + """
            int main(int argc, char **argv) {
                int door = mutex_open("door", 0);
                dos_kill(atoi(argv[1]));
                printf("K %d\n", mutex_take(door, -1));
                return 0;
            }
            """));
        Background(system, @"\t\t l");
        string line = system.Run("ps").Split('\n').First((string l) => l.TrimEnd().EndsWith(" T", StringComparison.Ordinal));
        Assert.Contains("K 2", system.Run(@"\t\k " + line.Trim().Split(' ')[0]));
    }

    [Fact]
    public void Closing_it_gives_it_back()
    {
        ShellSystem system = Boot();
        Background(system, @"\t\u s");                      // has it open, so it is not a new one afterwards
        Background(system, @"\t\t x");
        Assert.Contains("U t2 g0 t1", system.Run(@"\t\u tgt"));
    }

    [Theory]
    [InlineData("e")]
    [InlineData("c")]
    [InlineData("x")]
    public void One_that_stays_is_still_locked_after_its_program_until_somebody_gives_it(string how)
    {
        ShellSystem system = Boot();
        if (how == "x")
        {
            Background(system, @"\t\t x stays");
        }
        else
        {
            Assert.Contains("T has 1", system.Run($@"\t\t {how} stays"));
        }
        Assert.Contains("U t0 w0", system.Run(@"\t\u tw"));
        Assert.Contains("U t0 g0 t1 g0", system.Run(@"\t\u tgtg"));
        Assert.Contains("U t1", system.Run(@"\t\u t"));
        Assert.Contains("U t1", system.Run(@"\t\u t"));     // nobody had it open any more: it is an ordinary new one again
    }

    [Fact]
    public void Only_its_owner_gives_one_that_stays_while_that_one_lives()
    {
        ShellSystem system = Boot();
        Background(system, @"\t\t l stays");
        Assert.Contains("U g-5", system.Run(@"\t\u g"));
    }

    [Fact]
    public void Threads_use_it_too_and_one_that_ends_leaves_it_to_the_next()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\T.EXE", Header + """
            int h;
            int leaves(void *nothing) { int got = mutex_take(h, -1); dos_sleep(300); return got; }
            int waits(void *nothing) { dos_sleep(100); int got = mutex_take(h, -1); mutex_give(h); return got; }
            int main(void) {
                h = mutex_open("x", 0);
                int a = thread_start(leaves, NULL);
                int b = thread_start(waits, NULL);
                printf("%d", thread_join(a));
                printf(" %d", thread_join(b));
                printf(" %d\n", mutex_take(h, 0));
                return 0;
            }
            """));
        Assert.Contains("1 2 1", system.Run(@"\t\t"));
    }

    [Fact]
    public void Whoever_waits_longest_is_next_and_one_that_gave_up_is_not()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\T.EXE", Header + """
            int h;
            char order[10];
            int count;
            int waits(void *name) {
                int got = mutex_take(h, name == (void *)'b' ? 200 : -1);
                if (got) { order[count++] = (int)name; mutex_give(h); }
                return got;
            }
            int main(void) {
                int t[4];
                h = mutex_open("x", 0);
                mutex_take(h, -1);
                for (int i = 0; i < 4; i++) { t[i] = thread_start(waits, (void *)('d' - i)); dos_sleep(50); }
                dos_sleep(1000);
                mutex_give(h);
                for (int i = 0; i < 4; i++) thread_join(t[i]);
                printf("order %s\n", order);
                return 0;
            }
            """));
        Assert.Contains("order dca", system.Run(@"\t\t"));
    }

    [Fact]
    public void Names_and_handles_are_checked()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\T.EXE", Header + """
            int main(void) {
                int many = 0;
                int code;
                char name[8];
                printf("%d", mutex_open("", 0));
                printf(" %d", mutex_open("sixteen-letters-", 0));
                printf(" %d", mutex_open("a b", 0));
                printf(" %d", mutex_open((char *)-300000, 0));
                printf(" %d", mutex_open("x", 2));
                printf(" %d", mutex_open("fifteen-letters", 0) > 0);
                printf(" %d", mutex_take(1, 0));
                printf(" %d", mutex_give(99));
                printf(" %d", (int)dos_read(3, name, 1) < 0);
                for (;;) { sprintf(name, "m%d", many); code = mutex_open(name, 0); if (code < 0) break; many++; }
                printf(" %d %d\n", many > 9, code);
                return 0;
            }
            """));
        string text = system.Run(@"\t\t");
        output.WriteLine(text);
        Assert.Contains("-13 -13 -13 -13 -13 1 -4 -4 1 1 -12", text);
        Assert.Contains("-13 -13 -13 -13 -13 1 -4 -4 1 1 -12", system.Run(@"\t\t"));      // the first run has left none behind
    }

    [Fact]
    public void Ps_finds_two_programs_that_wait_for_each_other()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\T.EXE", Header + """
            int main(int argc, char **argv) {
                int first = mutex_open(argc > 1 ? "left" : "right", 0);
                int second = mutex_open(argc > 1 ? "right" : "left", 0);
                mutex_take(first, -1);
                dos_sleep(2000);
                mutex_take(second, -1);
                return 0;
            }
            """));
        system.Run(@"\t\t &");
        system.Run(@"\t\t other &");
        Assert.DoesNotContain("Deadlock", system.Run("ps"));
        system.Session.RunFor(15_000_000);
        string list = system.Run("ps");
        output.WriteLine(list);
        Assert.Matches(@"mutex left of \d+", list);
        Assert.Matches(@"mutex right of \d+", list);
        Assert.Matches(@"Deadlock: \d+ waits for \d+\.", list);
    }

    [Fact]
    public void A_wait_with_an_end_is_no_deadlock_and_neither_is_one_for_another_program()
    {
        ShellSystem system = Boot();
        Background(system, @"\t\t l");
        Background(system, @"\t\u f");
        string list = system.Run("ps");
        output.WriteLine(list);
        Assert.Matches(@"mutex door of \d+", list);
        Assert.DoesNotContain("Deadlock", list);
    }

    [Fact]
    public void The_command_mutex_lists_them_and_unlocks_one_that_was_left()
    {
        ShellSystem system = Boot();
        Assert.Contains("No program has a mutex with a name", system.Run("mutex"));
        system.Run(@"\t\t e stays");
        string list = system.Run("mutex");
        output.WriteLine(list);
        Assert.Matches(@"(?m)^door +locked, its program has ended", list);
        Assert.Contains("door is unlocked", system.Run("mutex /u DOOR"));
        Assert.Contains("No program has a mutex with a name", system.Run("mutex"));
        Assert.Contains("There is no mutex", system.Run("mutex /u door"));
        Background(system, @"\t\t l");
        list = system.Run("mutex");
        output.WriteLine(list);
        Assert.Matches(@"(?m)^door +locked by \d+", list);
        Assert.Contains("still runs", system.Run("mutex /u door"));
        Assert.StartsWith("MUTEX", system.Run("mutex /?"));
    }
}
