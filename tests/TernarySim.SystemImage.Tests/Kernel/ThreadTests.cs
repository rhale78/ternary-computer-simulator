using System.Globalization;
using System.Text.RegularExpressions;
using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>Several threads in one program, with the library &lt;thread.h&gt; and the real shell.</summary>
public sealed class ThreadTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private const string Header = """
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        #include <errno.h>
        #include <dos.h>
        #include <thread.h>

        """;

    private const string Hello = Header + "int main(void) { printf(\"hello\\n\"); return 0; }";

    private static ShellSystem Boot(string source)
    {
        return ShellSystem.Boot((@"C:\T\T.EXE", Header + source), (@"C:\T\HELLO.EXE", Hello));
    }

    /// <summary>
    /// One thread sleeps while the block mover fills a block for it. Another one may not give that block back meanwhile, because whoever got the memory
    /// next would find something from the chip in it.
    /// </summary>
    [Fact]
    public void Memory_that_the_block_mover_works_on_cannot_be_given_back()
    {
        ShellSystem system = Boot("""
            #define SIZE 19000
            char *block;
            int fill(void *nothing) {
                struct blockmove m;
                m.to = (int)block; m.from = 0; m.count = SIZE; m.rows = 1; m.to_step = m.from_step = 0; m.fill = 1; m.value = 7;
                return dos_blockmove(&m);
            }
            int main(void) {
                int wrong = 0, early = 0, refused = 0, freed = 0;
                for (int round = 0; round < 9; round++) {
                    block = (char *)__syscall(SYS_ALLOC, SIZE, 0, 0, 0);
                    block[0] = block[SIZE - 1] = 0;
                    int t = thread_start(fill, 0);
                    while (block[0] != 7) thread_yield();           /* it has given its order and sleeps */
                    early += block[SIZE - 1] != 7;
                    refused += __syscall(SYS_FREE, (int)block, 0, 0, 0) == E_DENIED;
                    wrong += thread_join(t) != 0;
                    for (int i = 0; i < SIZE; i++) wrong += block[i] != 7;
                    freed += __syscall(SYS_FREE, (int)block, 0, 0, 0) == 0;
                }
                printf("early %d refused %d wrong %d freed %d\n", early, refused, wrong, freed);
                return 0;
            }
            """);
        string screen = Run(system);
        output.WriteLine(screen);
        Assert.Contains("early 9 refused 9 wrong 0 freed 9\n", screen);
    }

    /// <summary>What the program prints, with its exit code behind it.</summary>
    private static string Run(ShellSystem system, string command = @"\t\t")
    {
        return system.Run(command) + "\n" + system.Run("echo code %errorlevel%");
    }

    private static int FreeMemory(ShellSystem system)
    {
        return int.Parse(Regex.Match(system.Run("mem"), @"free +(\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>Starts it with an &amp; and returns the screen a second later.</summary>
    private static string InBackground(ShellSystem system)
    {
        system.Run(@"\t\t &");
        system.Session.RunFor(5_000_000);
        return system.Screen;
    }

    /// <summary>The shell tells at the next prompt that a program in the background has ended.</summary>
    private static void AwaitTheEnd(ShellSystem system)
    {
        system.Session.RunFor(5_000_000);
        system.Session.Type("\n");
        system.Expect("has ended with code -11");
        system.Session.RunFor(1_000_000);
    }

    /// <summary>After the program nothing of it is left: no thread, no memory, and other programs run.</summary>
    private static void AssertGone(ShellSystem system, int freeBefore)
    {
        Assert.DoesNotMatch(@"\bT$", system.Run("ps").Replace("\r", ""));
        Assert.Equal(freeBefore, FreeMemory(system));
        Assert.Contains("hello", system.Run(@"\t\hello"));
    }

    [Fact]
    public void Threads_share_memory_and_hand_their_result_to_join()
    {
        ShellSystem system = Boot("""
            int shared[3];
            int add(void *place) { int *p = place; *p += 100; return *p + thread_self() * 0; }
            int main(void) {
                int t[3];
                for (int i = 0; i < 3; i++) { shared[i] = i; t[i] = thread_start(add, &shared[i]); }
                for (int i = 0; i < 3; i++) printf("%d ", thread_join(t[i]));
                printf("%d %d %d\n", shared[0], shared[1], shared[2]);
                printf("%d %d %d\n", t[0] != t[1], thread_self() == dos_getpid(), thread_join(t[0]) == E_NOTFOUND);
                return 7;
            }
            """);
        int free = FreeMemory(system);
        string text = Run(system);
        Assert.Contains("100 101 102 100 101 102\n1 1 1\n", text);
        Assert.Contains("code 7", text);
        AssertGone(system, free);
    }

    [Fact]
    public void A_thread_ends_with_thread_exit_and_the_others_go_on()
    {
        ShellSystem system = Boot("""
            void deep(int n) { if (n == 0) thread_exit(42); deep(n - 1); }
            int early(void *nothing) { deep(5); return 1; }
            int late(void *nothing) { dos_sleep(300); printf("late\n"); return 3; }
            int main(void) {
                printf("early %d\n", thread_join(thread_start(early, NULL)));
                thread_start(late, NULL);
                printf("main ends\n");
                thread_exit(5);
            }
            """);
        string text = Run(system);
        Assert.Contains("early 42\nmain ends\nlate\n", text);
        Assert.Contains("code 5", text);
    }

    [Theory]
    [InlineData("exit(9);", "", 9)]
    [InlineData("printf(\"last words\"); exit(9);", "last words", 9)]
    [InlineData("int *p = NULL; *p = 5;", "T was stopped: null pointer in thread", -1)]
    [InlineData("return 5 / (int)nothing;", "T was stopped: division by zero in thread", -1)]
    [InlineData("dos_kill(thread_self());", "", -11)]
    [InlineData("dos_kill(dos_getpid());", "", -11)]
    public void The_end_of_the_program_in_any_thread_ends_all_of_it(string end, string message, int code)
    {
        ShellSystem system = Boot($$"""
            mutex_t held;
            int pipe[2];
            int last(void *nothing) { dos_sleep(200); {{end}} return 0; }
            int runs(void *nothing) { for (;;) { } }
            int sleeps(void *nothing) { dos_sleep(1000000); return 0; }
            int waits(void *nothing) { mutex_lock(&held); return 0; }
            int reads(void *nothing) { char c; dos_read(pipe[0], &c, 1); return 0; }
            int main(void) {
                mutex_lock(&held);
                dos_pipe(pipe);
                thread_start(runs, NULL);
                thread_start(sleeps, NULL);
                thread_start(waits, NULL);
                thread_start(reads, NULL);
                thread_join(thread_start(last, NULL));
                printf("main went on\n");
                return 1;
            }
            """);
        int free = FreeMemory(system);
        string text = Run(system);
        Assert.Contains(message, text);
        Assert.Contains($"code {code}", text);
        Assert.DoesNotContain("main went on", text);
        AssertGone(system, free);
    }

    [Fact]
    public void The_end_of_main_ends_the_other_threads()
    {
        ShellSystem system = Boot("""
            int runs(void *nothing) { for (;;) { } }
            int prints(void *number) { char name[] = "C:\\T\\0.TXT"; name[5] += (int)number; for (;;) { FILE *f = fopen(name, "w"); fprintf(f, "%s", "abc"); fclose(f); } }
            int main(void) {
                for (int i = 0; i < 3; i++) { thread_start(runs, NULL); thread_start(prints, (void *)i); }
                dos_sleep(500);
                return 3;
            }
            """);
        int free = FreeMemory(system);
        Assert.Contains("code 3", Run(system));
        AssertGone(system, free);
    }

    [Fact]
    public void Ctrl_C_ends_all_threads_and_is_shown_once()
    {
        ShellSystem system = Boot("""
            int runs(void *nothing) { for (;;) { } }
            int main(void) {
                for (int i = 0; i < 4; i++) thread_start(runs, NULL);
                printf("started\n");
                thread_join(thread_start(runs, NULL));
                return 3;
            }
            """);
        int free = FreeMemory(system);
        system.Session.Type("cls\n\\t\\t\n");
        system.Expect("started");
        system.Session.RunFor(3_000_000);
        system.Session.Press('C', ctrl: true);
        Assert.True(system.Session.RunUntil(s => s.Screen.TrimEnd().EndsWith(@"C:\>", StringComparison.Ordinal), 10_000_000), system.Screen);
        Assert.Equal(2, system.Screen.Split("^C").Length);
        AssertGone(system, free);
    }

    [Fact]
    public void Kill_takes_the_name_or_the_number_of_any_thread()
    {
        ShellSystem system = Boot("""
            int runs(void *nothing) { for (;;) { } }
            int main(void) { printf("thread %d\n", thread_start(runs, NULL)); fflush(stdout); thread_exit(0); }
            """);
        int free = FreeMemory(system);
        string number = Regex.Match(InBackground(system), @"thread (\d+)").Groups[1].Value;
        Assert.NotEqual("", number);
        system.Run("kill " + number);
        AwaitTheEnd(system);
        AssertGone(system, free);
    }

    /// <summary>The page below the stack of a thread belongs to nobody, so the memory beside it stays whole.</summary>
    [Theory]
    [InlineData("char room[5]; room[0] = n; return deep(n + 1) + room[0];")]
    [InlineData("char room[600]; room[0] = n; return deep(n + 1) + room[0];")]
    public void A_stack_that_is_too_small_ends_the_program_and_hits_no_other(string body)
    {
        ShellSystem system = Boot($$"""
            int watched[9];
            int deep(int n) { {{body}} }
            int dives(void *nothing) { dos_sleep(100); return deep(1); }
            int idles(void *place) { int mine[700]; memset(mine, 0, sizeof(mine)); *(int **)place = mine; dos_sleep(1000000); return mine[0]; }
            int main(void) {
                int t = thread_start_with(idles, &watched[0], 2000);
                int d = thread_start(dives, NULL);
                thread_start_with(idles, &watched[1], 2000);
                thread_join(d);
                return 0;
            }
            """);
        int free = FreeMemory(system);
        string text = Run(system);
        Assert.Contains("T was stopped: stack overflow in thread", text);
        Assert.DoesNotContain("wrote outside", text);
        Assert.Contains("code -1", text);
        AssertGone(system, free);
    }

    [Fact]
    public void A_full_table_is_an_error_and_the_user_can_still_type_a_command()
    {
        ShellSystem system = Boot("""
            mutex_t held;
            int waits(void *nothing) { mutex_lock(&held); return 0; }
            int main(void) {
                int count = 0;
                int result;
                mutex_lock(&held);
                while ((result = thread_start(waits, NULL)) > 0) count++;
                printf("%d threads, then %d\n", count, result);
                fflush(stdout);
                dos_sleep(1000000);
                return 0;
            }
            """);
        int free = FreeMemory(system);
        string text = InBackground(system);
        Match counts = Regex.Match(text, @"(\d+) threads, then -17");
        Assert.True(counts.Success, text);
        Assert.InRange(int.Parse(counts.Groups[1].Value, CultureInfo.InvariantCulture), 18, 24);
        system.Run("ps");
        Assert.Contains("waits for mutex", system.Screen);
        system.Run("kill t");
        AwaitTheEnd(system);
        AssertGone(system, free);
    }

    private const string Count = """
        #define THREADS 4
        #define ROUNDS 60000
        volatile int counter;
        mutex_t lock;
        /* Not all rounds are equally long. Otherwise the timer may strike at the same instruction every time, which may be a harmless one. */
        int plain(void *nothing) { for (int i = 0; i < ROUNDS; i++) { counter++; if (i % 7 == 0) asm("NOP"); } return 0; }
        int safe(void *nothing) { for (int i = 0; i < ROUNDS; i++) { mutex_lock(&lock); counter++; mutex_unlock(&lock); } return 0; }
        int run(int (*work)(void *)) {
            int t[THREADS];
            counter = 0;
            for (int i = 0; i < THREADS; i++) t[i] = thread_start(work, NULL);
            for (int i = 0; i < THREADS; i++) thread_join(t[i]);
            return THREADS * ROUNDS - counter;
        }
        """;

    [Fact]
    public void Without_a_mutex_additions_are_lost_and_with_one_never()
    {
        ShellSystem system = Boot(Count + """
            int main(void) {
                int lost = 0;
                for (int i = 0; i < 9 && lost == 0; i++) lost = run(plain);
                printf("plain %s\n", lost > 0 ? "loses" : "is lucky");
                printf("mutex loses %d, and is %d\n", run(safe), lock.holder);
                return 0;
            }
            """);
        string text = Run(system);
        Assert.Contains("plain loses", text);
        Assert.Contains("mutex loses 0, and is 0", text);
    }

    /// <summary>
    /// The exchange in swap.asm, stopped again and again at each of its instructions, with the other thread running in between.
    /// Without the help of the kernel (it is told that there is no exchange) both are inside at once, or both wait for ever.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_exchange_is_indivisible_wherever_the_timer_strikes(bool kernelHelps)
    {
        AssemblyOutput program = ProgramBuilder.Build([new SourceText("test.c", Header + """
            mutex_t door;
            volatile int inside, crowded, counter;
            void within(void) { asm("NOP"); }
            int work(void *nothing) {
                for (int i = 0; i < 400; i++) {
                    mutex_lock(&door);
                    if (++inside != 1) crowded++;
                    counter++;
                    within();
                    inside--;
                    mutex_unlock(&door);
                }
                return 0;
            }
            int main(void) {
                int a = thread_start(work, NULL), b = thread_start(work, NULL);
                thread_join(a); thread_join(b);
                printf("%d, crowded %s\n", counter, crowded ? "yes" : "no");
                return 0;
            }
            """)], Path.Combine(LibraryHost.OsFolder, "lib"));
        Assert.True(program.Success, string.Join('\n', program.Diagnostics));
        ShellSystem system = ShellSystem.BootWithProgram(@"C:\T\T.EXE", program);
        HeadlessSession session = system.Session;
        int at = 0;
        // 2026-12-26: only T.EXE counts. The disk takes longer now, and a shell of another screen is loaded after the first prompt.
        session.Computer.System.ProgramEvent += notice => at = notice.Kind == ProgramEventKind.Loaded && notice.Path.EndsWith("T.EXE", StringComparison.OrdinalIgnoreCase) ? notice.LoadBase : at;
        session.Type("cls\n\\t\\t\n");
        Assert.True(session.RunUntil(_ => at != 0));
        int first = at + program.Symbols!.Find("__swap_first")!.Value;
        int done = at + program.Symbols.Find("__swap_done")!.Value;
        for (int address = first; address < done; address++)
        {
            session.Engine.Breakpoints.AddCode(address);        // the ones in the middle of an instruction are never reached
        }
        session.Engine.Breakpoints.AddCode(at + program.Symbols.Find("within")!.Value);
        int current = SystemBuilder.KernelBase + TestSystem.KernelSymbols.Find("current")!.Value;
        MemorySystem memory = session.Computer.Memory;
        Random random = new(5);
        SortedDictionary<int, int> struck = [];
        long end = session.Computer.Cpu.Cycles + 60_000_000;
        int crowded = at + program.Symbols.Find("crowded")!.Value;
        while (!system.Screen.Contains("crowded") && memory.ReadWord(crowded) == 0 && session.Computer.Cpu.Cycles < end)
        {
            if (session.Engine.Run(100_000) != StopReason.Breakpoint)
            {
                session.RunUntil(s => s.KeysWaiting == 0);
                continue;
            }
            int line = memory.ReadWord(current);
            if (!kernelHelps)
            {
                memory.WriteWord(memory.ReadWord(line + 278) + 294, 0);     // leader->swap and leader->swapped
                memory.WriteWord(memory.ReadWord(line + 278) + 296, 0);
            }
            if (random.Next(2) > 0)
            {
                memory.WriteWord(line + 36, 1);                             // the last tick of its slice ...
                session.Computer.Interrupts.Pulse(InterruptController.TimerLine);       // ... is now
                int offset = session.Computer.Cpu.Pc - first;
                if (offset >= 0 && offset < done - first)
                {
                    struck[offset] = struck.GetValueOrDefault(offset) + 1;
                }
            }
        }
        output.WriteLine(string.Join(", ", struck.Select(place => $"{place.Value} times at +{place.Key}")));
        if (kernelHelps)
        {
            Assert.Equal(4, struck.Count);
            Assert.All(struck.Values, times => Assert.True(times > 20));
        }
        Assert.Equal(kernelHelps, system.Screen.Contains("800, crowded no"));
    }

    [Fact]
    public void Trylock_never_waits() // 2026-12-25: the last thread has ended with the mutex, so main has to lock it before it can unlock it
    {
        ShellSystem system = Boot("""
            mutex_t m;
            int tries(void *nothing) { return mutex_trylock(&m); }
            int main(void) {
                printf("%d ", mutex_trylock(&m));
                printf("%d ", thread_join(thread_start(tries, NULL)));
                mutex_unlock(&m);
                printf("%d ", thread_join(thread_start(tries, NULL)));
                printf("%d\n", mutex_unlock(&m) == E_DENIED && mutex_lock(&m) == 1 && mutex_unlock(&m) == 0 && mutex_unlock(&m) == E_INVALID);
                return 0;
            }
            """);
        Assert.Contains("1 0 1 1\n", Run(system));
    }

    /// <summary>
    /// A thread ends and forgets a mutex. The next one gets it and is told: 1. That works whether somebody waits already or comes later,
    /// also when a new thread has got the stack of the old one meanwhile.
    /// </summary>
    [Fact]
    public void A_mutex_of_a_thread_that_has_ended_opens_again()
    {
        ShellSystem system = Boot("""
            mutex_t m;
            cond_t c;
            volatile int stay;
            int forgets(void *ticks) { mutex_lock(&m); dos_sleep((int)ticks); return 0; }
            int stays(void *nothing) { while (stay) dos_sleep(5); return 0; }
            int waits(void *nothing) { mutex_lock(&m); int got = cond_wait(&c, &m); mutex_unlock(&m); return got; }
            int main(void) {
                thread_join(thread_start(forgets, NULL));
                printf("later %d", mutex_lock(&m));
                printf(" %d", mutex_unlock(&m));
                printf(" %d", mutex_lock(&m));
                printf(" %d\n", mutex_unlock(&m));

                int t = thread_start(forgets, (void *)50);
                dos_sleep(20);
                printf("waiting %d", mutex_lock(&m));
                printf(" %d\n", mutex_unlock(&m));
                thread_join(t);

                thread_join(thread_start(forgets, NULL));
                stay = 1;
                t = thread_start(stays, NULL);
                printf("same stack %d", mutex_lock(&m));
                printf(" %d\n", mutex_unlock(&m));
                stay = 0;
                thread_join(t);

                thread_join(thread_start(forgets, NULL));
                printf("try %d", mutex_trylock(&m));
                printf(" %d\n", mutex_unlock(&m));

                t = thread_start(waits, NULL);
                dos_sleep(20);
                thread_join(thread_start(forgets, NULL));
                cond_signal(&c);
                printf("condition %d\n", thread_join(t));
                return 0;
            }
            """);
        string text = Run(system);
        output.WriteLine(text);
        Assert.Contains("later 1 0 0 0\n", text);
        Assert.Contains("waiting 1 0\n", text);
        Assert.Contains("same stack 1 0\n", text);
        Assert.Contains("try 2 0\n", text);
        Assert.Contains("condition 1\n", text);
        Assert.Contains("code 0", text);
    }

    /// <summary>The kernel learns the names of the threads with the first one that is started. What main has locked before is still its own.</summary>
    [Fact]
    public void Main_has_what_it_locked_before_the_first_thread()
    {
        ShellSystem system = Boot("""
            mutex_t m;
            int tries(void *nothing) { return mutex_trylock(&m); }
            int main(void) {
                printf("%d", mutex_lock(&m));
                printf(" %d", mutex_trylock(&m));
                printf(" %d", thread_join(thread_start(tries, NULL)));
                printf(" %d", mutex_unlock(&m));
                printf(" %d\n", thread_join(thread_start(tries, NULL)));
                return 0;
            }
            """);
        Assert.Contains("0 0 0 0 1\n", Run(system));
    }

    [Fact]
    public void Every_waiting_thread_gets_its_turn_after_the_owner_has_ended()
    {
        ShellSystem system = Boot("""
            mutex_t m, other;
            int results[4];
            int forgets(void *nothing) { mutex_lock(&m); mutex_lock(&other); dos_sleep(50); return 0; }
            int waits(void *n) { results[(int)n] = 10 + mutex_lock((int)n < 3 ? &m : &other); mutex_unlock((int)n < 3 ? &m : &other); return 0; }
            int main(void) {
                int t[4];
                thread_start(forgets, NULL);
                dos_sleep(10);
                for (int i = 0; i < 4; i++) { t[i] = thread_start(waits, (void *)i); dos_sleep(5); }
                for (int i = 0; i < 4; i++) thread_join(t[i]);
                printf("%d %d %d %d\n", results[0], results[1], results[2], results[3]);
                return 0;
            }
            """);
        Assert.Contains("11 10 10 11\n", Run(system));
    }

    /// <summary>The main thread stays in the table until the others are gone, but it never comes back to unlock anything.</summary>
    [Fact]
    public void Main_can_leave_a_mutex_behind_too()
    {
        ShellSystem system = Boot("""
            mutex_t m, other;
            int early(void *nothing) { printf("early %d\n", mutex_lock(&m)); return 0; }
            int late(void *nothing) { dos_sleep(50); printf("late %d\n", mutex_lock(&other)); return 0; }
            int main(void) {
                mutex_lock(&m);
                mutex_lock(&other);
                thread_start(early, NULL);
                thread_start(late, NULL);
                dos_sleep(20);
                thread_exit(4);
            }
            """);
        string text = Run(system);
        Assert.Contains("early 1\n", text);
        Assert.Contains("late 1\n", text);
        Assert.Contains("code 4", text);
    }

    [Fact]
    public void Only_the_thread_that_has_a_mutex_can_unlock_it()
    {
        ShellSystem system = Boot("""
            mutex_t m;
            cond_t c;
            volatile int inside;
            int opens(void *nothing) { return mutex_unlock(&m); }
            int waits(void *nothing) { return cond_wait(&c, &m); }
            int wants(void *nothing) { mutex_lock(&m); inside = 1; mutex_unlock(&m); return 0; }
            int main(void) {
                mutex_lock(&m);
                printf("%d %d", thread_join(thread_start(opens, NULL)), thread_join(thread_start(waits, NULL)));
                int t = thread_start(wants, NULL);
                dos_sleep(20);
                printf(" %d %d", thread_join(thread_start(opens, NULL)), inside);
                printf(" %d", mutex_unlock(&m));
                thread_join(t);
                printf(" %d\n", inside);
                return 0;
            }
            """);
        Assert.Contains("-5 -5 -5 0 0 1\n", Run(system));
    }

    /// <summary>A function jumps over the page below the stack with one step, does its harm and is back before the next tick.</summary>
    [Theory]
    [InlineData(1500)]
    [InlineData(5000)]
    public void Large_local_variables_cannot_jump_over_the_end_of_the_stack(int size)
    {
        ShellSystem system = Boot($$"""
            int large(int n) { volatile char room[{{size}}]; room[0] = n; return room[0]; }
            int calls(void *ticks) { dos_sleep((int)ticks); return large(7); }
            int below(void *nothing) { char mine[6000]; memset(mine, 0, 6000); dos_sleep(100); return mine[0]; }
            int main(void) {
                printf("fits %d\n", thread_join(thread_start_with(calls, NULL, {{size}} + 700)));
                int t = thread_start_with(calls, (void *)20, 700);
                thread_start_with(below, NULL, 6700);
                printf("came back with %d\n", thread_join(t));
                return 0;
            }
            """);
        string text = Run(system);
        output.WriteLine(text);
        Assert.Contains("fits 7", text);
        Assert.Contains("T was stopped: stack overflow", text);
        Assert.DoesNotContain("came back", text);
    }

    /// <summary>With semaphores and conditions nobody knows who should come. But when all threads of a program wait, nobody is left who could.</summary>
    [Fact]
    public void Ps_says_when_all_threads_of_a_program_wait_for_ever()
    {
        ShellSystem system = Boot("""
            sem_t s;
            mutex_t m;
            cond_t c;
            int one(void *nothing) { return sem_wait(&s); }
            int two(void *late) { if (late) dos_sleep(1500); mutex_lock(&m); return cond_wait(&c, &m); }
            int main(int argc, char **argv) {
                thread_start(one, NULL);
                thread_start(two, argc > 1 ? "late" : NULL);
                thread_exit(0);
            }
            """);
        InBackground(system);
        string list = system.Run("ps");
        output.WriteLine(list);
        Assert.Contains("Deadlock: all threads wait, and nobody is left to wake them.", list);
        system.Run("kill t");
        AwaitTheEnd(system);
        system.Run(@"\t\t late &");
        system.Session.RunFor(5_000_000);
        list = system.Run("ps");
        Assert.Contains("waits for semaphore", list);
        Assert.DoesNotContain("Deadlock", list);
    }

    [Fact]
    public void Whoever_waits_longest_gets_the_mutex_next()
    {
        ShellSystem system = Boot("""
            mutex_t m;
            char order[10];
            int count;
            int waits(void *name) { mutex_lock(&m); order[count++] = (int)name; mutex_unlock(&m); return 0; }
            int main(void) {
                int t[5];
                mutex_lock(&m);
                for (int i = 4; i >= 0; i--) { t[i] = thread_start(waits, (void *)('a' + i)); dos_sleep(20); }
                mutex_unlock(&m);
                for (int i = 0; i < 5; i++) thread_join(t[i]);
                printf("%s\n", order);
                return 0;
            }
            """);
        Assert.Contains("edcba", Run(system));
    }

    [Fact]
    public void Semaphores_and_conditions_pass_every_piece_on_exactly_once()
    {
        ShellSystem system = Boot("""
            #define ROOM 5
            #define ITEMS 3000
            sem_t empty = { ROOM };
            sem_t full;
            mutex_t m;
            cond_t changed;
            int ring[ROOM];
            int in, out, sum, queue, done;
            int produce(void *from) {
                for (int i = 0; i < ITEMS; i++) {
                    sem_wait(&empty);
                    mutex_lock(&m); ring[in] = (int)from + i; in = (in + 1) % ROOM; mutex_unlock(&m);
                    sem_post(&full);
                }
                return 0;
            }
            int consume(void *nothing) {
                int mine = 0;
                for (int i = 0; i < ITEMS; i++) {
                    sem_wait(&full);
                    mutex_lock(&m); mine += ring[out]; out = (out + 1) % ROOM; mutex_unlock(&m);
                    sem_post(&empty);
                }
                return mine;
            }
            int give(void *nothing) {
                for (int i = 0; i < ITEMS; i++) { mutex_lock(&m); queue++; cond_signal(&changed); mutex_unlock(&m); if (i % 100 == 0) thread_yield(); }
                mutex_lock(&m); done = 1; cond_broadcast(&changed); mutex_unlock(&m);
                return 0;
            }
            int take(void *nothing) {
                int got = 0;
                mutex_lock(&m);
                for (;;) {
                    while (queue == 0 && !done) cond_wait(&changed, &m);
                    if (queue == 0) break;
                    queue--; got++;
                }
                mutex_unlock(&m);
                return got;
            }
            int main(void) {
                int p1 = thread_start(produce, (void *)0), p2 = thread_start(produce, (void *)ITEMS);
                int c1 = thread_start(consume, NULL), c2 = thread_start(consume, NULL);
                int all = thread_join(c1) + thread_join(c2);
                thread_join(p1); thread_join(p2);
                printf("semaphores %s %d %d\n", all == (2 * ITEMS - 1) * ITEMS ? "right" : "wrong", empty.count, full.count);
                int t1 = thread_start(take, NULL), t2 = thread_start(take, NULL), t3 = thread_start(take, NULL);
                dos_sleep(50);
                thread_start(give, NULL);
                all = thread_join(t1) + thread_join(t2) + thread_join(t3);
                printf("conditions %d %d %d\n", all, changed.waiting, m.holder);
                return 0;
            }
            """);
        string text = Run(system);
        Assert.Contains("semaphores right 5 0\n", text);
        Assert.Contains("conditions 3000 0 0\n", text);
    }

    [Fact]
    public void Malloc_and_free_work_in_all_threads_at_once()
    {
        ShellSystem system = Boot("""
            int work(void *seed) {
                int *kept[20];
                int next = (int)seed;
                memset(kept, 0, sizeof(kept));
                for (int i = 0; i < 6000; i++) {
                    int k = i * 7 % 20;
                    int size;
                    next = (next * 61 + 17) % 9973;
                    size = next % 150 == 0 ? 2000 : 2 + next % 90;
                    if (kept[k]) {
                        if (kept[k][0] != (int)seed * 100 + k) return 1;
                        free(kept[k]);
                    }
                    kept[k] = malloc(2 * size);
                    if (kept[k] == NULL) return 2;
                    for (int j = 0; j < size; j += 9) kept[k][j] = (int)seed * 100 + k;
                    kept[k][0] = (int)seed * 100 + k;
                }
                return 0;
            }
            int main(void) {
                int t[5];
                int bad = 0;
                for (int i = 0; i < 5; i++) t[i] = thread_start(work, (void *)(i + 1));
                for (int i = 0; i < 5; i++) bad += thread_join(t[i]);
                printf("bad %d\n", bad);
                return 0;
            }
            """);
        Assert.Contains("bad 0", Run(system));
    }

    [Fact]
    public void Lines_from_several_threads_stay_whole_and_none_is_lost()
    {
        ShellSystem system = Boot("""
            FILE *f;
            int work(void *name) {
                for (int i = 0; i < 400; i++) fprintf(f, "%c%03d%c\n", (int)name, i, (int)name);
                return 0;
            }
            int main(void) {
                int t[4];
                char line[40];
                int next[4];
                int lines = 0;
                f = fopen("C:\\T\\OUT.TXT", "w");
                for (int i = 0; i < 4; i++) { next[i] = 0; t[i] = thread_start(work, (void *)('a' + i)); }
                for (int i = 0; i < 4; i++) thread_join(t[i]);
                fclose(f);
                f = fopen("C:\\T\\OUT.TXT", "r");
                while (fgets(line, 40, f)) {
                    int who = line[0] - 'a';
                    if (who < 0 || who > 3 || line[4] != line[0] || line[5] != '\n' || atoi(line + 1) != next[who]++) { printf("broken: %s", line); return 1; }
                    lines++;
                }
                printf("lines %d\n", lines);
                return 0;
            }
            """);
        Assert.Contains("lines 1600", Run(system));
    }

    /// <summary>One thread waits for a key. The others must still be able to print and to end the program.</summary>
    [Fact]
    public void A_thread_that_reads_the_keyboard_does_not_hold_up_the_others()
    {
        ShellSystem system = Boot("""
            int reads(void *nothing) { return getchar(); }
            int main(void) {
                thread_start(reads, NULL);
                dos_sleep(100);
                for (int i = 0; i < 3; i++) printf("still here\n");
                return 6;
            }
            """);
        string text = Run(system);
        Assert.Equal(4, text.Split("still here").Length);
        Assert.Contains("code 6", text);
    }

    [Fact]
    public void Every_thread_has_an_errno_of_its_own()
    {
        ShellSystem system = Boot("""
            int fails(void *nothing) {
                if (errno != 0) return 1;
                for (int i = 0; i < 30; i++) {
                    fopen("C:\\NOWHERE\\X", "r");
                    int first = errno;
                    thread_yield();
                    if (errno != first || first >= 0) return 2;
                }
                return 0;
            }
            int main(void) {
                errno = 77;
                int a = thread_start(fails, NULL), b = thread_start(fails, NULL);
                int result = 0;
                for (int i = 0; i < 300; i++) { if (errno != 77) result = 5; thread_yield(); }
                result += thread_join(a) + thread_join(b);
                printf("errno %d, result %d\n", errno, result);
                return 0;
            }
            """);
        Assert.Contains("errno 77, result 0", Run(system));
    }

    /// <summary>Raw calls with addresses that are not the program's, and threads that would begin or lie somewhere else.</summary>
    [Fact]
    public void The_kernel_refuses_nonsense()
    {
        ShellSystem system = Boot("""
            int word;
            int calls[] = { SYS_THREAD, SYS_MUTEXLOCK, SYS_MUTEXFREE, SYS_SEMWAIT, SYS_SEMPOST, SYS_CONDWAIT, SYS_CONDWAKE };
            int wrong[] = { 0, 1, -5000, 400000, 193000000 };
            int main(void) {
                int refused = 0;
                for (int i = 0; i < 7; i++) {
                    for (int k = 0; k < 5; k++) refused += __syscall(calls[i], wrong[k], wrong[k], 0, 0) == E_INVALID;
                }
                for (int k = 0; k < 5; k++) refused += __syscall(SYS_THREADINFO, 0, wrong[k], 0, 0) == E_INVALID;
                struct newthread t = { main, main, NULL, 2000, NULL, NULL, &errno };
                t.start = (void *)-5000;      refused += __syscall(SYS_THREAD, (int)&t, 0, 0, 0) == E_INVALID;
                t.start = (void *)400000;     refused += __syscall(SYS_THREAD, (int)&t, 0, 0, 0) == E_INVALID;
                t.start = main; t.stack = -1; refused += __syscall(SYS_THREAD, (int)&t, 0, 0, 0) == E_INVALID;
                t.stack = 3000000;            refused += __syscall(SYS_THREAD, (int)&t, 0, 0, 0) == E_INVALID;
                t.stack = 2000; t.own = (int *)400000; refused += __syscall(SYS_THREAD, (int)&t, 0, 0, 0) == E_INVALID;
                printf("%d refused, 75: %d, join: %d %d, free lock: %d\n", refused, __syscall(75, 0, 0, 0, 0),
                       thread_join(1), thread_join(thread_self()), __syscall(SYS_MUTEXFREE, (int)&word, 0, 0, 0));
                return 0;
            }
            """);
        string text = Run(system);
        output.WriteLine(text);
        Assert.Contains("45 refused, 75: -13, join: -2 ", text);
        Assert.Contains("free lock: -13", text);
        Assert.Contains("code 0", text);
    }

    /// <summary>
    /// Freed memory may go to another program at once. So nothing that a sleeping call still reads or writes can be freed,
    /// also when it only begins in one block and reaches into the next.
    /// </summary>
    [Fact]
    public void Memory_that_a_sleeping_call_works_with_cannot_be_freed()
    {
        ShellSystem system = Boot("""
            int ends[2];
            int full[2];
            char *out;
            char *first;
            char *second;
            int writes(void *nothing) { return dos_write(full[1], out, 20000); }
            int reads(void *nothing) { return dos_read(ends[0], first + 1900, second - first); }
            int main(void) {
                char *all = malloc(20000);
                int got = 0;
                out = dos_alloc(20000);
                first = dos_alloc(2000);
                second = dos_alloc(2000);
                if (second < first) { char *other = first; first = second; second = other; }
                dos_pipe(ends);
                dos_pipe(full);
                int w = thread_start(writes, NULL);
                int r = thread_start(reads, NULL);
                dos_sleep(50);
                printf("busy %d %d %d, ", dos_free(out), dos_free(first), dos_free(second));
                fflush(stdout);
                dos_write(ends[1], "hello", 5);
                while (got < 20000) got += dos_read(full[0], all, 20000);
                printf("%d %d, ", thread_join(w), thread_join(r));
                printf("free %d %d %d\n", dos_free(out), dos_free(first), dos_free(second));
                return 0;
            }
            """);
        string text = Run(system);
        output.WriteLine(text);
        Assert.Contains("busy -5 -5 -5, 20000 5, free 0 0 0", text);
        Assert.Contains("code 0", text);
    }

    /// <summary>
    /// A program may read the kernel's memory, which ends at page 0. Without a shell the first page behind that is free, so the
    /// program can get it, and one call reaches from the kernel into the program.
    /// </summary>
    [Fact]
    public void Memory_that_a_call_reads_from_below_zero_on_cannot_be_freed()
    {
        TestSystem system = TestSystem.Boot(("LOW", """
            int full[2], word, block, size;
            int begin(void *function, void *argument) {
                __syscall(SYS_WRITE, full[1], -5000, size, 0);
                return __syscall(SYS_EXIT, 0, 0, 0, 0);
            }
            int main(void) {
                struct newthread t = { begin, NULL, NULL, 2000, begin, begin, &word };
                block = __syscall(SYS_ALLOC, 3000, 0, 0, 0);
                if (block > 1000) return 1;
                size = block + 5000 + 2000;
                __syscall(SYS_PIPE, (int)full, 0, 0, 0);
                if (__syscall(SYS_THREAD, (int)&t, 0, 0, 0) < 0) return 2;
                __syscall(SYS_SLEEP, 50, 0, 0, 0);
                return 100 - __syscall(SYS_FREE, block, 0, 0, 0);
            }
            """));
        system.Run("low", 105);
    }

    /// <summary>The kernel writes into the image of a program at every change of threads, so it stays as long as the program.</summary>
    [Fact]
    public void A_program_cannot_free_itself()
    {
        ShellSystem system = Boot("""
            int main(void) {
                struct procinfo info;
                for (int i = 0; dos_procinfo(i, &info) > 0; i++) {
                    if (info.pid == dos_getpid()) printf("itself %d\n", dos_free((void *)info.base));
                }
                return 0;
            }
            """);
        string text = Run(system);
        output.WriteLine(text);
        Assert.Contains("itself -5", text);
        Assert.Contains("code 0", text);
    }

    /// <summary>Otherwise a child could be given the memory of another program as its arguments, and print it.</summary>
    [Fact]
    public void Arguments_for_a_child_come_from_memory_of_the_program()
    {
        ShellSystem system = Boot("""
            int main(void) {
                struct procinfo info;
                char *arguments[] = { "HELLO", NULL, NULL };
                int none[3] = { -1, -1, -1 };
                for (int i = 0; dos_procinfo(i, &info) > 0; i++) {
                    if (info.base > 0 && info.pid != dos_getpid()) break;
                }
                arguments[1] = (char *)info.base;
                printf("string %d, ", dos_spawn("C:\\T\\HELLO.EXE", arguments, 0, none));
                printf("list %d, ", dos_spawn("C:\\T\\HELLO.EXE", (char **)info.base, 0, none));
                arguments[1] = NULL;
                printf("handles %d\n", dos_spawn("C:\\T\\HELLO.EXE", arguments, 0, (int *)info.base));
                return 0;
            }
            """);
        string text = Run(system);
        output.WriteLine(text);
        Assert.Contains("string -13, list -13, handles -13", text);
    }

    /// <summary>The kernel holds on to what a sleeping call works with, even when another thread gives it away.</summary>
    [Fact]
    public void Handles_and_the_current_directory_are_shared()
    {
        ShellSystem system = Boot("""
            int ends[2];
            char *buffer;
            int reads(void *nothing) { return dos_read(ends[0], buffer, 50); }
            int moves(void *nothing) { return dos_chdir("C:\\T"); }
            int main(void) {
                char here[PATH_MAX];
                int other[2];
                buffer = dos_alloc(2000);
                dos_pipe(ends);
                int t = thread_start(reads, NULL);
                dos_sleep(50);
                int busy = dos_free(buffer);
                dos_close(ends[0]);
                dos_pipe(other);
                dos_write(ends[1], "hello", 5);
                printf("%d %d %.5s ", busy, thread_join(t), buffer);
                printf("%d ", dos_free(buffer));
                thread_join(thread_start(moves, NULL));
                dos_getcwd(here);
                printf("%s\n", here);
                return 0;
            }
            """);
        Assert.Contains(@"-5 5 hello 0 C:\T", Run(system));
    }

    [Fact]
    public void Ps_shows_the_threads_below_their_program_and_names_a_deadlock()
    {
        ShellSystem system = Boot("""
            mutex_t fork, knife;
            int left(void *nothing) { mutex_lock(&fork); dos_sleep(50); mutex_lock(&knife); return 0; }
            int right(void *nothing) { mutex_lock(&knife); dos_sleep(50); mutex_lock(&fork); return 0; }
            int main(void) {
                int a = thread_start(left, NULL);
                int b = thread_start(right, NULL);
                printf("threads %d and %d\n", a, b);
                fflush(stdout);
                thread_join(a);
                return 0;
            }
            """);
        string started = InBackground(system);
        Match numbers = Regex.Match(started, @"threads (\d+) and (\d+)");
        Assert.True(numbers.Success, started);
        string a = numbers.Groups[1].Value;
        string b = numbers.Groups[2].Value;
        string list = system.Run("ps");
        output.WriteLine(list);
        Assert.Matches($@"(?m)^ *{a} .*waits for mutex of {b} ", list);
        Assert.Matches($@"(?m)^ *{b} .*waits for mutex of {a} ", list);
        Assert.Contains("Deadlock", list);
        system.Run("kill t");
        AwaitTheEnd(system);
        Assert.DoesNotContain("Deadlock", system.Run("ps"));
    }

    [Fact]
    public void Other_programs_are_not_taken_for_threads()
    {
        ShellSystem system = Boot("""
            int waits(void *pid) { return dos_wait((int)pid) == E_NOTFOUND ? 3 : 4; }
            int main(void) {
                int t = thread_start(waits, (void *)thread_self());
                printf("%d %d %d\n", dos_wait(t) == E_NOTFOUND, thread_join(1), thread_join(t));
                return 0;
            }
            """);
        Assert.Contains("1 -2 3", Run(system));
    }

    /// <summary>What a program without threads pays for them, and what threads cost.</summary>
    [Fact]
    public void The_price_stays_small()
    {
        ShellSystem system = Boot("""
            mutex_t m;
            int cycles(void) { int now; asm(" MFS A, CYC\n ST [FP-2], A"); return now; }
            int ends(void *nothing) { return 0; }
            #define MEASURE(name, rounds, work) { int t0 = cycles(); for (int r = 0; r < rounds; r++) { work; } printf("%s=%d\n", name, (cycles() - t0) / rounds); }
            int main(void) {
                FILE *nul = fopen("NUL", "w");
                putc('x', nul);
                free(malloc(20));
                for (int pass = 0; pass < 2; pass++) {
                    printf(pass ? "with threads\n" : "alone\n");
                    MEASURE("malloc and free", 700, free(malloc(20)))
                    MEASURE("putc", 700, putc('x', nul))
                    MEASURE("mutex", 700, mutex_lock(&m); mutex_unlock(&m))
                    MEASURE("start and join", 9, thread_join(thread_start(ends, NULL)))
                }
                return 0;
            }
            """);
        string text = Run(system);
        output.WriteLine(text);
        Dictionary<string, int> alone = Costs(text[..text.IndexOf("with threads", StringComparison.Ordinal)]);
        Dictionary<string, int> together = Costs(text[text.IndexOf("with threads", StringComparison.Ordinal)..]);
        Assert.InRange(alone["malloc and free"], 1, 130);
        Assert.InRange(alone["putc"], 1, 100);
        Assert.InRange(together["mutex"], 1, 200);
        Assert.InRange(together["start and join"], 1, 25_000);
    }

    private static Dictionary<string, int> Costs(string text)
    {
        return Regex.Matches(text, @"(?m)^([a-z ]+)=(\d+)$").ToDictionary(m => m.Groups[1].Value, m => int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
    }
}
