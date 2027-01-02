using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>An ordinary program reaches its own memory and nothing else. A program that says it is trusted may do everything, as in DOS.</summary>
public sealed class ProtectionTests
{
    private const string Calls = """
        #define alloc(n) __syscall(SYS_ALLOC, n, 0, 0, 0)
        #define release(a) __syscall(SYS_FREE, a, 0, 0, 0)
        #define sleep(ms) __syscall(SYS_SLEEP, ms, 0, 0, 0)
        int other(char wanted) {
            struct procinfo p;
            for (int i = 0; __syscall(SYS_PROCINFO, i, &p, 0, 0) > 0; i++) {
                if (p.name[0] == wanted && p.state != PROC_ENDED) return p.base;
            }
            return 0;
        }

        """;

    private const string Hello = "int main(void) { print(\"hello\\n\"); return 0; }";
    private const string Trust = "int main(void) { asm(\".equ __trusted, 1\"); return work(); }";

    /// <summary>Counts in its own memory and prints a line whenever somebody has changed it.</summary>
    private const string Victim = """
        int treasure[3000];
        int main(void) {
            for (;;) {
                __syscall(SYS_SLEEP, 20, 0, 0, 0);
                for (int i = 0; i < 3000; i++) if (treasure[i]) { print("robbed\n"); treasure[i] = 0; }
            }
        }
        """;

    private static TestSystem Boot(string body)
    {
        return TestSystem.Boot(("WILD", Calls + body), ("VICTIM", Victim), ("HELLO", Hello));
    }

    private static void AssertStopped(string body, string why)
    {
        TestSystem system = Boot($"int main(void) {{ {body} return 0; }}");
        system.Run("wild", -1);
        Assert.Contains("WILD was stopped: " + why, system.Screen);
        system.Run("hello");
        Assert.Contains("hello", system.Screen);
    }

    [Theory]
    [InlineData("*(int *)0 = 5;", "null pointer")]
    [InlineData("return *(int *)0;", "null pointer")]
    [InlineData("return *(char *)100;", "null pointer")]
    [InlineData("*(int *)-729000 = 5;", "store into memory of the system")]
    [InlineData("*(char *)-1000 = 5;", "store into memory of the system")]
    [InlineData("*(char *)5000 = 5;", "memory that is not its own")]
    [InlineData("return *(char *)5000;", "memory that is not its own")]
    [InlineData("*(int *)190000000 = 5;", "memory that is not its own")]
    [InlineData("char *p = (char *)alloc(700); for (int i = 0; i < 2000; i++) p[i] = 7;", "memory that is not its own")]
    [InlineData("char *p = (char *)alloc(100); release(p); p[0] = 7;", "memory that is not its own")]
    public void A_wild_pointer_ends_the_program(string body, string why)
    {
        AssertStopped(body, why);
    }

    [Theory]
    [InlineData("DI")]
    [InlineData("HLT")]
    [InlineData("MTS CFG, A")]
    [InlineData("MTS CAUSE, A")]
    [InlineData("MTS FLAGS, A")]
    [InlineData("RETI")]
    [InlineData("OUT 102, A")]
    [InlineData("MOV A, 54\\n OUT [A], A")]
    [InlineData("IN A, 27")]
    public void An_instruction_of_the_kernel_ends_the_program(string instruction)
    {
        AssertStopped($"asm(\" {instruction}\");", "forbidden instruction");
    }

    [Fact]
    public void The_message_about_a_forbidden_instruction_says_what_would_help()
    {
        TestSystem system = Boot("int main(void) { asm(\" DI\"); return 0; }");
        system.Run("wild", -1);
        Assert.Contains("asm(\".equ __trusted, 1\")", system.Screen);
    }

    [Fact]
    public void One_program_cannot_touch_another()
    {
        TestSystem system = Boot("int main(void) { char *p = (char *)other('V'); if (p == NULL) return 3; for (int i = 0; i < 9000; i++) p[i] = 7; return 0; }");
        system.Session.Type("victim &\n");
        system.Session.RunFor(5_000_000);
        system.Run("wild", -1);
        Assert.Contains("WILD was stopped: memory that is not its own", system.Screen);
        system.Session.RunFor(5_000_000);
        Assert.DoesNotContain("robbed", system.Screen);
        Assert.DoesNotContain("VICTIM was stopped", system.Screen);
    }

    /// <summary>The kernel does not look at the guard, so it must check by itself what a program wants filled.</summary>
    [Fact]
    public void The_kernel_does_not_write_there_for_it_either()
    {
        TestSystem system = Boot("""
            int main(void) {
                int victim = other('V');
                char *own = (char *)alloc(700);
                if (victim == 0) return 3;
                if (__syscall(SYS_MEMINFO, victim, 0, 0, 0) != E_INVALID) return 4;
                if (__syscall(SYS_GETCWD, victim + 1000, 0, 0, 0) != E_INVALID) return 5;
                if (__syscall(SYS_WRITE, 1, victim, 5, 0) != E_INVALID) return 6;
                int h = __syscall(SYS_OPEN, "C:\\HELLO.EXE", O_READ, 0, 0);
                if (__syscall(SYS_READ, h, own, 700, 0) <= 0) return 7;
                if (__syscall(SYS_READ, h, own, 5000, 0) != E_INVALID) return 8;
                if (__syscall(SYS_READ, h, victim, 700, 0) != E_INVALID) return 9;
                return 0;
            }
            """);
        system.Session.Type("victim &\n");
        system.Session.RunFor(5_000_000);
        system.Run("wild");
    }

    /// <summary>
    /// The name of a file is memory of the program, too. Otherwise a program could give a folder the name that another one
    /// has in its memory, and read it there.
    /// </summary>
    [Fact]
    public void A_name_in_the_memory_of_another_program_is_refused()
    {
        TestSystem system = TestSystem.Boot(("KEEPER", Calls + """
            int main(void) {
                char *loot = "C:\\LOOT";
                char *name = (char *)alloc(700);
                for (int i = 0; i < 8; i++) name[i] = loot[i];
                int h = __syscall(SYS_OPEN, "C:\\WHERE", O_CREATE, 0, 0);
                __syscall(SYS_WRITE, h, &name, 2, 0);
                __syscall(SYS_CLOSE, h, 0, 0, 0);
                for (;;) sleep(1000);
            }
            """), ("WILD", Calls + """
            int wrong;
            void refused(char *what, int result) { if (result != E_INVALID) { say(what, result); wrong = 1; } }
            #define REFUSED(call, b, c, d) refused(#call, __syscall(call, b, c, d, 0))
            int main(void) {
                struct dirent entry;
                char *name;
                char *own = "C:\\HELLO.EXE";
                int h = __syscall(SYS_OPEN, "C:\\WHERE", O_READ, 0, 0);
                if (__syscall(SYS_READ, h, &name, 2, 0) != 2) return 3;
                REFUSED(SYS_STAT, name, &entry, 0);
                REFUSED(SYS_OPEN, name, O_CREATE, 0);
                REFUSED(SYS_DELETE, name, 0, 0);
                REFUSED(SYS_MKDIR, name, 0, 0);
                REFUSED(SYS_READDIR, name, 0, &entry);
                REFUSED(SYS_SETATTR, name, 0, 0);
                REFUSED(SYS_CHDIR, name, 0, 0);
                REFUSED(SYS_RMDIR, name, 0, 0);
                REFUSED(SYS_RENAME, name, own, 0);
                REFUSED(SYS_RENAME, own, name, 0);
                REFUSED(SYS_REPLACE, name, own, 0);
                REFUSED(SYS_REPLACE, own, name, 0);
                REFUSED(SYS_TEMPORARY, name, 0, 0);
                REFUSED(SYS_DELETED, name, 0, &entry);
                REFUSED(SYS_UNDELETE, name, 0, 0);
                REFUSED(SYS_SPAWN, name, NULL, 0);
                REFUSED(SYS_NETNAME, name, 0, 0);
                if (__syscall(SYS_STAT, "C:\\LOOT", &entry, 0, 0) != E_NOTFOUND) return 5;
                return wrong;
            }
            """));
        system.Session.Type("keeper &\n");
        system.Session.RunFor(5_000_000);
        system.Run("wild");
    }

    /// <summary>The end of the name counts as well: the last tryte of a page is still the program's own, the next one is not.</summary>
    [Fact]
    public void A_name_may_end_with_the_memory_of_the_program_but_not_behind_it()
    {
        TestSystem system = Boot("""
            int main(void) {
                struct dirent entry;
                char *own = "C:\\HELLO.EXE";
                char *end = (char *)((alloc(700) + 364) / 729 * 729 + 365);
                for (int i = 0; i < 13; i++) end[i - 13] = own[i];
                if (__syscall(SYS_STAT, end - 13, &entry, 0, 0) != 0) return 3;
                for (int i = 0; i < 13; i++) end[i - 13] = i < 3 ? own[i] : '\\';
                int result = __syscall(SYS_STAT, end - 13, &entry, 0, 0);
                say("behind", result);
                return result == E_INVALID ? 0 : 4;
            }
            """);
        system.Run("wild");
    }

    [Fact]
    public void Reading_the_system_and_writing_the_screen_is_allowed()
    {
        TestSystem system = Boot("""
            int main(void) {
                struct coninfo c;
                __syscall(SYS_CONINFO, &c, 0, 0, 0);
                *(int *)(c.page + 2 * (80 * 20 + 7)) = '#' + 19683 * 13;
                return *(int *)-729000 == 5;
            }
            """);
        system.Run("wild");
        Assert.Contains("#", system.Screen);
    }

    /// <summary>Old programs wait for the picture and set colours by themselves. The kernel does that for them.</summary>
    [Fact]
    public void Ports_that_harm_nobody_still_answer()
    {
        TestSystem system = Boot("""
            int main(void) {
                int port = 103;
                if (__in(103) != 5000 || __in(port) != 5000) return 3;
                int frame = __in(49);
                while (__in(49) == frame) { }
                __out(44, 5);
                __out(43, 1234);
                port = 43;
                __out(port, 4321);
                return 0;
            }
            """);
        system.Run("wild");
        Assert.Equal(4321, system.Session.Computer.Video.Palette[5 + 13]);
    }

    [Fact]
    public void A_trusted_program_may_do_everything()
    {
        TestSystem system = Boot("int work(void) {"
            + " asm(\" DI\\n EI\"); __out(9, 0); char *p = (char *)other('V'); if (p == NULL) return 3; for (int i = 0; i < 9000; i++) p[i] = p[i];"
            + " int *k = (int *)-729000; *k = *k; return *(int *)0 == 5; }" + Trust);
        system.Session.Type("victim &\n");
        system.Session.RunFor(5_000_000);
        system.Run("wild");
    }

    /// <summary>Twenty programs take turns, and each has to find its own memory again every time.</summary>
    [Fact]
    public void The_guard_changes_with_the_program()
    {
        TestSystem system = Boot("""
            int data[4000];
            int main(int argc, char **argv) {
                for (int round = 0; round < 9; round++) {
                    for (int i = 0; i < 4000; i += 100) data[i] = argc + i;
                    __syscall(SYS_YIELD, 0, 0, 0, 0);
                    for (int i = 0; i < 4000; i += 100) if (data[i] != argc + i) { print("mixed up\n"); return 1; }
                }
                print("fine ");
                return 0;
            }
            """);
        system.Session.Type("wild &\nwild a &\nwild a b &\nwild a b c &\n");
        system.Session.RunFor(40_000_000);
        Assert.True(system.Screen.Split("fine").Length == 5, system.Screen);
        Assert.DoesNotContain("mixed up", system.Screen);
        Assert.DoesNotContain("was stopped", system.Screen);
    }

    /// <summary>
    /// A trusted program has the pages of another one in the page guard and goes to sleep. The guard keeps them for it, but the next program must not
    /// find them there.
    /// </summary>
    [Fact]
    public void Nobody_uses_the_pages_that_a_trusted_program_has_left_in_the_guard()
    {
        string look = "int work(void) { char *p = (char *)other('V'); if (p == NULL) return 3; for (int i = 0; i < ROUNDS; i++) { int sum = 0; for (int k = 800; k < 4000; k += 700) sum += p[k]; WAIT; } return 0; }";
        TestSystem system = TestSystem.Boot(("TRUSTY", Calls + look.Replace("ROUNDS", "500").Replace("WAIT", "sleep(1)") + Trust),
            ("WILD", Calls + look.Replace("ROUNDS", "50").Replace("WAIT", "sleep(1)") + "int main(void) { sleep(30); return work(); }"), ("VICTIM", Victim));
        system.Session.Type("victim &\n");
        system.Session.RunFor(5_000_000);
        system.Session.Type("trusty &\n");
        system.Session.RunFor(5_000_000);
        system.Run("wild", -1);
        Assert.Contains("WILD was stopped: memory that is not its own", system.Screen);
        Assert.DoesNotContain("TRUSTY was stopped", system.Screen);
    }

    /// <summary>
    /// While a program is loaded, its memory must not be open to others. WILD knows from the first time where VAULT will lie. With a system call that only
    /// looks it finds the moment in which the memory there can be used, and then it writes into the program that is just being read from the disk.
    /// </summary>
    [Fact]
    public void Nobody_writes_into_a_program_that_is_being_loaded()
    {
        // So large that it does not fit into the disk cache: the loader has to sleep.
        string vault = "int treasure[30000] = { " + string.Join(", ", Enumerable.Range(1, 30000)) + " }; int main(void) { for (;;) {"
            + " for (int i = 0; i < 30000; i++) if (treasure[i] != i + 1) { print(\"robbed\\n\"); return 1; } __syscall(SYS_SLEEP, 100, 0, 0, 0); } }";
        TestSystem system = TestSystem.Boot(("VAULT", vault), ("WILD", Calls + """
            int main(void) {
                char *p;
                int nothing = __syscall(SYS_OPEN, "NUL", O_CREATE, 0, 0);
                while ((p = (char *)other('V')) == NULL) sleep(10);
                struct procinfo info;
                for (int i = 0; __syscall(SYS_PROCINFO, i, &info, 0, 0) > 0; i++) if (info.name[0] == 'V') __syscall(SYS_KILL, info.pid, 0, 0, 0);
                while (other('V')) sleep(10);
                print("gone ");
                for (int i = 0; i < 20000; i++) {
                    if (__syscall(SYS_WRITE, nothing, p + 30000, 1, 0) == 1) {
                        print("open ");
                        for (int k = 0; k < 300; k++) p[30000 + k] = 7;
                        return 0;
                    }
                    __syscall(SYS_YIELD, 0, 0, 0, 0);
                }
                print("closed ");
                return 0;
            }
            """));
        system.Session.Type("wild &\n");
        system.Session.RunFor(3_000_000);
        system.Session.Type("vault &\n");
        system.Session.RunFor(5_000_000);
        Assert.Contains("gone", system.Screen);
        system.Session.Type("vault &\n");
        system.Session.RunFor(40_000_000);
        Assert.True(system.Screen.Contains("closed", StringComparison.Ordinal), system.Screen);
        Assert.DoesNotContain("robbed", system.Screen);
        Assert.DoesNotContain("VAULT was stopped", system.Screen);
    }

    [Fact]
    public void The_kernel_switches_the_guard_on()
    {
        TestSystem system = Boot("int main(void) { return 0; }");
        Assert.Equal(1, T3.GetTrit(system.Session.Computer.Cpu.Cfg, 5));
    }
}
