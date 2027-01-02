using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>Programs that do everything wrong. Whatever they try, the next command must work and the disk must stay sound.</summary>
public sealed class HostileTests
{
    private const string Calls = """
        #define open(p, m) __syscall(SYS_OPEN, p, m, 0, 0)
        #define close(h) __syscall(SYS_CLOSE, h, 0, 0, 0)
        #define read(h, b, n) __syscall(SYS_READ, h, b, n, 0)
        #define write(h, b, n) __syscall(SYS_WRITE, h, b, n, 0)
        #define seek(h, o, f) __syscall(SYS_SEEK, h, o, f, 0)
        #define alloc(n) __syscall(SYS_ALLOC, n, 0, 0, 0)
        #define release(a) __syscall(SYS_FREE, a, 0, 0, 0)
        #define sleep(ms) __syscall(SYS_SLEEP, ms, 0, 0, 0)
        #define spawn(p, a, f, h) __syscall(SYS_SPAWN, p, a, f, h)
        #define wait(p) __syscall(SYS_WAIT, p, 0, 0, 0)
        #define millis() __syscall(SYS_MILLIS, 0, 0, 0, 0)
        #define CHECK(what, wanted) { int got = what; if (got != wanted) { say("line", __LINE__); say("got", got); return 1; } }

        """;

    private const string Hello = "int main(void) { print(\"hello\\n\"); return 0; }";
    private const string Loop = "int main(void) { print(\"looping\\n\"); for (;;) { } }";

    private const string Free = """
        int main(void) {
            struct meminfo m;
            struct diskinfo d;
            __syscall(SYS_MEMINFO, &m, 0, 0, 0);
            __syscall(SYS_DISKINFO, 'C', &d, 0, 0);
            say("free", m.free); say("largest", m.largest); say("sectors", d.free);
            return 0;
        }
        """;

    private static TestSystem Boot(string name, string body, params (string Name, string Source)[] more)
    {
        return TestSystem.Boot([(name, Calls + body), ("HELLO", Hello), ("LOOP", Loop), ("FREE", Free), .. more]);
    }

    /// <summary>The system still works: a program runs and nothing was printed by a panic.</summary>
    private static void AssertAlive(TestSystem system)
    {
        system.Run("hello");
        Assert.DoesNotContain("PANIC", system.Session.Log);
    }

    private static int Value(string screen, string label)
    {
        int start = screen.LastIndexOf(label, StringComparison.Ordinal) + label.Length;
        int end = start;
        while (end < screen.Length && (char.IsAsciiDigit(screen[end]) || screen[end] == '-'))
        {
            end++;
        }
        return int.Parse(screen[start..end]);
    }

    private static (int Free, int Largest, int Sectors) Resources(TestSystem system)
    {
        system.Session.Type("free\n");
        system.Session.RunFor(3_000_000);
        return (Value(system.Screen, "free="), Value(system.Screen, "largest="), Value(system.Screen, "sectors="));
    }

    // ---------------------------------------------------------------- crashes

    [Theory]
    [InlineData("0")]
    [InlineData("-300000")]         // free kernel memory
    [InlineData("-1200000")]        // nothing at all
    [InlineData("1200000")]
    [InlineData("4782969")]
    [InlineData("-797161")]
    [InlineData("193710244")]
    public void A_jump_to_nowhere_ends_the_program_and_not_the_system(string address)
    {
        TestSystem system = Boot("JUMP", $$"""
            int main(void) { void (*f)(void) = (void (*)(void))({{address}}); f(); return 0; }
            """);
        system.Run("jump", -1);
        Assert.Contains("JUMP was stopped", system.Screen);
        AssertAlive(system);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("1000000")]
    [InlineData("0")]
    [InlineData("193710244")]
    public void A_wild_stack_pointer_ends_the_program_and_not_the_system(string address)
    {
        TestSystem system = Boot("STACK", $$"""
            int main(void) { asm(" MOV SP, {{address}}\nstack_loop: JMP stack_loop"); return 0; }
            """);
        system.Run("stack", -1);
        Assert.Contains("STACK was stopped: stack overflow", system.Screen);
        AssertAlive(system);
    }

    [Fact]
    public void An_interrupt_number_nobody_uses_ends_the_program()
    {
        TestSystem system = Boot("TRAP", "int main(void) { asm(\" INT 7\"); return 0; }");
        system.Run("trap", -1);
        Assert.Contains("TRAP was stopped", system.Screen);
        AssertAlive(system);
    }

    /// <summary>Until 2026-12-26 the table of the calls also had a gap in front of the last one; 103 and 104 have filled it, and 106 came behind.</summary>
    [Fact]
    public void A_call_that_does_not_exist_is_refused()
    {
        TestSystem system = Boot("GAP", """
            int main(void) {
                say("around", (__syscall(0, 1, 2, 3, 4) == E_INVALID) + (__syscall(-5, 1, 2, 3, 4) == E_INVALID)
                    + (__syscall(107, 1, 2, 3, 4) == E_INVALID) + (__syscall(193710244, 1, 2, 3, 4) == E_INVALID));
                say("the last one", __syscall(SYS_WAITUNTIL, NULL, 0, 0, 0));
                return 0;
            }
            """);
        system.Run("gap", 0);
        Assert.Contains("around=4\nthe last one=-13\n", system.Screen);
        AssertAlive(system);
    }

    [Fact]
    public void A_crash_in_the_middle_of_an_escape_sequence_leaves_a_readable_message_and_a_usable_screen()
    {
        TestSystem system = Boot("MESSY", "int zero; int main(void) { print(\"\\e[?25l\\e[97;44m\\e[2J\\e[\"); return 1 / zero; }");
        system.Run("messy", -1);
        Assert.Contains("MESSY was stopped: division by zero", system.Screen);
        AssertAlive(system);
        Assert.Equal(0, system.Session.Computer.Video.Shape);
        int consoles = system.KernelAddress("consoles");
        Assert.Equal(-351, system.Word(consoles + 8));      // attr: grey on black
    }

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    [InlineData(500)]
    public void Writing_past_the_end_of_a_block_does_not_hurt_the_allocator(int excess)
    {
        TestSystem system = Boot("SMASH", $$"""
            int main(int argc, char **argv) {
                char *a = (char *)alloc(100);
                char *b = (char *)alloc(100);
                char *c = (char *)alloc(100);
                int fill = argc > 1 ? 0 : 7;
                for (int i = 0; i < 100 + {{excess}}; i++) a[i] = fill;
                for (int i = -8; i < 0; i++) c[i] = fill;
                release(b);
                if (alloc(1000) == 0) return 1;
                if (alloc(50) == 0) return 2;
                return 0;
            }
            """);
        (int free, int largest, _) = Resources(system);
        system.Run("smash");
        system.Run("smash zero");
        (int freeNow, int largestNow, _) = Resources(system);
        Assert.Equal(free, freeNow);
        Assert.Equal(largest, largestNow);
        AssertAlive(system);
    }

    /// <summary>
    /// A word on the last tryte of a block would reach one tryte of the next page, which may be somebody else's. Until 2026-12-31 the page guard
    /// looked only at the first tryte and let it through; what it reached was always the label of a block, which the kernel never believes.
    /// </summary>
    [Fact]
    public void A_word_across_the_end_of_a_block_is_stopped()
    {
        TestSystem system = Boot("ACROSS", """
            int main(int argc, char **argv) {
                char *mine = (char *)__syscall(SYS_ALLOC, 721, 0, 0, 0);
                int *across = (int *)(mine + 720);
                mine[720] = 5;
                say("the last tryte", mine[720]);
                if (argc > 1) say("seen", *across);
                else *across = 12345678;
                print("not stopped\n");
                return 0;
            }
            """);
        (int Free, int Largest, int Sectors) before = Resources(system);
        foreach (string command in new[] { "across", "across read" })
        {
            system.Run(command, -1);
            Assert.Contains("the last tryte=5", system.Screen);
            Assert.Contains("ACROSS was stopped", system.Screen);
            Assert.DoesNotContain("not stopped", system.Screen);
            Assert.Equal(before, Resources(system));
        }
        AssertAlive(system);
    }

    [Fact]
    public void A_deep_recursion_costs_only_the_program_that_does_it()
    {
        TestSystem system = Boot("DEEP", """
            int deep(int n) { char room[400]; room[0] = n; return deep(n + 1) + room[0]; }
            int main(void) { return deep(1); }
            """);
        (int free, int largest, _) = Resources(system);
        for (int i = 0; i < 5; i++)
        {
            system.Session.Type("deep\n");
        }
        system.Session.RunFor(20_000_000);
        Assert.Contains("DEEP was stopped", system.Screen);
        (int freeNow, int largestNow, _) = Resources(system);
        Assert.Equal((free, largest), (freeNow, largestNow));
        AssertAlive(system);
    }

    // ---------------------------------------------------------------- absurd arguments

    [Fact]
    public void Absurd_sizes_are_refused()
    {
        TestSystem system = Boot("HUGE", """
            int main(void) {
                char small[10];
                CHECK(alloc(193710244), 0);
                CHECK(alloc(193710238), 0);
                CHECK(alloc(4782969), 0);
                CHECK(alloc(0), 0);
                CHECK(alloc(-5), 0);
                int a = alloc(1000);
                if (a == 0) return 2;
                CHECK(release(a + 1), E_INVALID);
                CHECK(release(-500000), E_INVALID);
                CHECK(release(193710244), E_INVALID);
                CHECK(release(a), 0);
                CHECK(release(a), E_INVALID);
                CHECK(read(0, small, -1), E_INVALID);
                CHECK(write(1, small, -193710244), E_INVALID);
                CHECK(read(27, small, 1), E_BADHANDLE);
                CHECK(read(-1, small, 1), E_BADHANDLE);
                CHECK(__syscall(0, 0, 0, 0, 0), E_INVALID);
                CHECK(__syscall(46, 0, 0, 0, 0), E_INVALID);
                CHECK(__syscall(-33, 0, 0, 0, 0), E_INVALID);
                return 0;
            }
            """);
        system.Run("huge");
        AssertAlive(system);
    }

    [Fact]
    public void Results_are_never_written_into_the_system()
    {
        TestSystem system = Boot("POKE", """
            int main(void) {
                int h = open("C:\\HELLO.EXE", O_READ);
                int kernel = -729000;
                CHECK(read(h, kernel, 1458), E_INVALID);
                CHECK(read(h, 0, 5000), E_INVALID);
                CHECK(read(h, 1600000, 193000000), E_INVALID);
                CHECK(__syscall(SYS_MEMINFO, kernel, 0, 0, 0), E_INVALID);
                CHECK(__syscall(SYS_PROCINFO, 0, kernel, 0, 0), E_INVALID);
                CHECK(__syscall(SYS_GETCWD, kernel, 0, 0, 0), E_INVALID);
                CHECK(__syscall(SYS_STAT, "C:\\", kernel, 0, 0), E_INVALID);
                CHECK(__syscall(SYS_READDIR, "C:\\", 0, kernel, 0), E_INVALID);
                CHECK(__syscall(SYS_PIPE, kernel, 0, 0, 0), E_INVALID);
                CHECK(__syscall(SYS_DISKINFO, 'C', kernel, 0, 0), E_INVALID);
                CHECK(__syscall(SYS_CONINFO, kernel, 0, 0, 0), E_INVALID);
                CHECK(__syscall(SYS_MOUSE, kernel, 0, 0, 0), E_INVALID);
                CHECK(__syscall(SYS_GETTIME, kernel, 0, 0, 0), E_INVALID);
                CHECK(__syscall(SYS_VERSION, kernel, 0, 0, 0), E_INVALID);
                return 0;
            }
            """);
        system.Run("poke");
        AssertAlive(system);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Random_system_calls_do_no_harm(int seed)
    {
        TestSystem system = Boot("FUZZ", """
            int good[3000];
            int seed;
            int next(int n) { seed = (seed * 419 + 6173) % 100003; return seed % n; }
            int value(void) {
                switch (next(17)) {
                    case 0: return 0;
                    case 1: return -1;
                    case 2: return 1;
                    case 3: return 193710244;
                    case 4: return -193710244;
                    case 5: return -729360;
                    case 6: return -1000000 + next(900) * 1000;
                    case 7: return 797161;
                    case 8: return 1594323 + 75452 + 4374 * 2;
                    case 9: return next(30);
                    case 10: return (int)"C:\\JUNK";
                    case 11: return (int)"..\\.\\x/y";
                    case 12: return (int)"NEWNAME";
                    case 13: return next(2000) - 1000;
                    case 14: return 797161 * 2;
                    case 15: return (next(2) ? 2391485 : 7174453) + next(9) - 4;     /* the edges of the upper RAM */
                }
                return (int)good;
            }
            int main(int argc, char **argv) {
                seed = (argv[1][0] * 83 + argv[1][1]) * 7;
                for (int i = 0; i < 4000; i++) {
                    int call = 2 + next(43);
                    int b = value();
                    int c = value();
                    int d = value();
                    if (call == SYS_BREAKMODE) continue;            /* it must stay possible to end this */
                    if (call == SYS_READ || call == SYS_WRITE) {
                        if (c >= 729 && c <= 797161) c = good;      /* our own mistakes are not what is tested */
                        if (d > 5000 && d < 100000000) d = 5000;
                    }
                    else if (c >= 729 && c <= 797161 && call != SYS_RENAME) c = good;
                    if (b >= 729 && b <= 797161 && (call < SYS_DELETE || call > SYS_SETATTR) && call != SYS_OPEN && call != SYS_SPAWN) b = good;
                    if (call == SYS_GETCWD) b = good;
                    if (call == SYS_READDIR && d >= 729 && d <= 797161) d = good;
                    if (call == SYS_WAIT || call == SYS_SLEEP || call == SYS_BEEP || call == SYS_REBOOT) continue;
                    if (call == SYS_KILL || call == SYS_READKEY && b) continue;
                    if (call == SYS_READ && b <= 2) continue;
                    if (call == SYS_CLOSE && b <= 2) continue;
                    __syscall(call, b, c, d, value());
                    for (int k = 3; k < 27 && i % 50 == 0; k++) close(k);
                }
                __syscall(SYS_SETMODE, 0, 0, 0, 0);
                print("\e[0m\e[2J\e[Hfuzzed\n");
                return 0;
            }
            """);
        system.Session.Type($"fuzz {seed}\n");
        system.Expect("fuzzed", 2_000_000_000);
        system.Session.Type("\n");
        AssertAlive(system);
        system.CheckedVolume();
        AssertStacksHaveRoom(system);
    }

    /// <summary>Kernel stacks start as zeros, so the lowest tryte that is not zero shows how deep each one has been.</summary>
    private static void AssertStacksHaveRoom(TestSystem system)
    {
        int table = system.KernelAddress("proctab");
        for (int line = table + TestSystem.ProcessSize; line < table + (27 * TestSystem.ProcessSize); line += TestSystem.ProcessSize)
        {
            int stack = system.Word(line + 32);
            if (stack == 0)
            {
                continue;
            }
            int unused = 2;                 // the first word is the mark that an overflow would destroy
            while (unused < 2187 && system.Session.Computer.Memory.ReadTryte(stack + unused) == 0)
            {
                unused++;
            }
            Assert.True(unused > 500, $"Only {unused} trytes of a kernel stack were never used.");
        }
    }

    [Fact]
    public void A_power_cut_while_writing_costs_at_most_what_was_being_written()
    {
        for (int i = 0; i < 12; i++)
        {
            TestSystem system = Boot("SAVE", """
                char data[2500];
                char name[4];
                int main(void) {
                    print("saving\n");
                    for (int i = 0; ; i++) {
                        name[0] = 'S'; name[1] = '0' + i % 10; name[2] = 0;
                        int h = open(name, i % 3 ? O_APPEND : O_CREATE);
                        write(h, data, 100 + i * 37 % 2400);
                        close(h);
                        if (i % 7 == 6) __syscall(SYS_DELETE, name, 0, 0, 0);
                        sleep(30);
                    }
                }
                """);
            system.Session.Type("save\n");
            system.Session.RunFor(28_000_000 + (i * 1_234_567));        // and now somebody pulls the plug
            TfsVolume volume = TfsVolume.Open(system.Disk);
            Assert.True(volume.Check().All(p => !p.Contains("free cluster")), string.Join('\n', volume.Check()));
        }
    }

    [Fact]
    public void Broken_program_files_are_refused()
    {
        TestSystem system = Boot("BADEXE", """
            char image[600];
            int try(int version, int entry, int size, int bss, int stack, int relocations, int first, int length) {
                int *w = (int *)image;
                image[0] = 'T'; image[1] = 'X';
                w[1] = version; w[2] = entry; w[3] = size; w[4] = bss; w[5] = stack; w[6] = relocations; w[7] = 0;
                *(int *)(image + 27 + 50) = first;
                __syscall(SYS_DELETE, "C:\\BAD.EXE", 0, 0, 0);
                int h = open("C:\\BAD.EXE", O_CREATE);
                write(h, image, length);
                close(h);
                return spawn("C:\\BAD.EXE", NULL, 0, NULL);
            }
            int main(void) {
                CHECK(try(1, 0, 50, 0, 100, 0, 0, 0), E_FORMAT);
                CHECK(try(1, 0, 50, 0, 100, 0, 0, 26), E_FORMAT);
                CHECK(try(1, 0, 50, 0, 100, 0, 0, 40), E_FORMAT);
                CHECK(try(2, 0, 50, 0, 100, 0, 0, 77), E_FORMAT);
                CHECK(try(1, 50, 50, 0, 100, 0, 0, 77), E_FORMAT);
                CHECK(try(1, -1, 50, 0, 100, 0, 0, 77), E_FORMAT);
                CHECK(try(1, 0, 0, 0, 100, 0, 0, 77), E_FORMAT);
                CHECK(try(1, 0, 50, 0, 100, 1, 50, 79), E_FORMAT);
                CHECK(try(1, 0, 50, 0, 100, 1, 49, 79), E_FORMAT);
                CHECK(try(1, 0, 50, 0, 100, 1, -1, 79), E_FORMAT);
                CHECK(try(1, 0, 50, 0, 100, 5, 0, 79), E_FORMAT);
                CHECK(try(1, 0, 50, 2400000, 2400000, 0, 0, 77), E_NOMEM);
                int code = try(1, 0, 50, 193710000, 193710000, 0, 0, 77);
                if (code != E_NOMEM && code != E_FORMAT) return 3;
                code = try(1, 0, 193710244, 193710244, 0, 0, 0, 77);
                if (code != E_NOMEM && code != E_FORMAT) return 4;
                CHECK(spawn("C:\\", NULL, 0, NULL), E_ISDIR);
                CHECK(spawn("", NULL, 0, NULL), E_INVALID);
                CHECK(spawn(NULL, NULL, 0, NULL), E_INVALID);
                int wrong[3];
                wrong[0] = 20; wrong[1] = -1; wrong[2] = -1;
                CHECK(spawn("C:\\HELLO.EXE", NULL, 0, wrong), E_BADHANDLE);
                return 0;
            }
            """);
        (int free, int largest, _) = Resources(system);
        system.Run("badexe");
        Assert.Equal((free, largest), (Resources(system).Free, Resources(system).Largest));
        AssertAlive(system);
    }

    /// <summary>The keyboard is a file too. Reading a program from it waited for ever and kept everybody else from starting one.</summary>
    [Theory]
    [InlineData("CON")]
    [InlineData("NUL")]
    public void A_device_is_no_program(string name)
    {
        TestSystem system = Boot("DEVICE", $$"""
            int main(void) {
                CHECK(spawn("{{name}}", NULL, 0, NULL), E_FORMAT);
                CHECK(wait(spawn("C:\\HELLO.EXE", NULL, 0, NULL)), 0);
                return 0;
            }
            """);
        system.Run("device", 0, 30_000_000);
        AssertAlive(system);
    }

    /// <summary>Asking only whether something is there needs no buffer. For H:\ the answer was written to address 0.</summary>
    [Fact]
    public void Stat_works_without_a_buffer()
    {
        string folder = Directory.CreateTempSubdirectory("ternarysim").FullName;
        try
        {
            TestSystem system = TestSystem.Boot(19683, new HostFolder(folder), ("HELLO", Hello), ("THERE", Calls + """
                #define stat(p) __syscall(SYS_STAT, p, NULL, 0, 0)
                int main(void) {
                    CHECK(stat("C:\\HELLO.EXE"), 0);
                    CHECK(stat("C:\\"), 0);
                    CHECK(stat("C:\\NOTHERE"), E_NOTFOUND);
                    CHECK(stat("H:\\"), 0);
                    CHECK(stat("H:\\NOTHERE"), E_NOTFOUND);
                    return 0;
                }
                """));
            // Programs cannot look at address 0 themselves: there the page guard stops them.
            short[] before = new short[81];
            short[] after = new short[81];
            system.Session.Computer.Memory.ReadBlock(-40, before);
            system.Run("there");
            system.Session.Computer.Memory.ReadBlock(-40, after);
            Assert.Equal(before, after);
            AssertAlive(system);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void An_argument_list_without_an_end_is_refused_quickly()
    {
        TestSystem system = Boot("ENDLESS", """
            int main(void) {
                int size = 400000;
                int *block = (int *)alloc(size);
                for (int i = 0; i < size / 2; i++) block[i] = 137788;
                int start = millis();
                CHECK(spawn("C:\\HELLO.EXE", block, 0, NULL), E_INVALID);
                return millis() - start < 1000 ? 0 : 3;
            }
            """);
        system.Run("endless", 0, 600_000_000);
        AssertAlive(system);
    }

    [Fact]
    public void A_very_long_sleep_is_long()
    {
        TestSystem system = Boot("LONG", "int main(void) { print(\"sleeping\\n\"); sleep(193710244); print(\"awake\\n\"); return 0; }");
        system.Session.Type("long\n");
        system.Expect("sleeping");
        system.Session.RunFor(10_000_000);
        Assert.DoesNotContain("awake", system.Screen);
        system.Session.Press('C', ctrl: true);
        system.Expect("exit=-11");
    }

    // ---------------------------------------------------------------- too much of everything

    [Fact]
    public void Leaked_handles_pipes_and_memory_come_back()
    {
        TestSystem system = Boot("LEAK", """
            int main(void) {
                int n = 0;
                int h;
                int ends[2];
                while (__syscall(SYS_PIPE, ends, 0, 0, 0) == 0) n++;
                CHECK(n, 9);
                while ((h = open("C:\\HELLO.EXE", O_READ)) >= 0) n++;
                CHECK(h, E_MANYOPEN);
                CHECK(n, 15);
                CHECK(__syscall(SYS_DUP, 1, 0, 0, 0), E_MANYOPEN);
                CHECK(open("CON", O_RDWR), E_MANYOPEN);
                while (alloc(3000)) { }
                while (alloc(100)) { }
                return 0;
            }
            """);
        (int free, int largest, int sectors) = Resources(system);
        for (int i = 0; i < 6; i++)
        {
            system.Session.Type("leak\n");
            system.Session.RunFor(5_000_000);
            Assert.EndsWith("exit=0\nready0>", system.Screen.TrimEnd());
            Assert.DoesNotContain("got=", system.Screen);
        }
        Assert.Equal((free, largest, sectors), Resources(system));
        AssertAlive(system);
    }

    [Fact]
    public void Thirty_files_give_a_clear_error_and_spare_the_contents()
    {
        TestSystem system = Boot("THIRTY", """
            char name[4];
            char text[20];
            int main(void) {
                int h = open("C:\\PRECIOUS", O_CREATE);
                write(h, "do not lose me", 14);
                close(h);
                name[0] = 'F'; name[3] = 0;
                int n = 0;
                for (int i = 0; i < 30; i++) {
                    name[1] = '0' + i / 10; name[2] = '0' + i % 10;
                    h = open(name, O_CREATE);
                    if (h < 0) { CHECK(h, E_MANYOPEN); }
                    else { n++; CHECK(write(h, name, 3), 3); }
                }
                CHECK(n, 24);
                CHECK(open("C:\\PRECIOUS", O_CREATE), E_MANYOPEN);
                close(3);
                h = open("C:\\PRECIOUS", O_READ);
                CHECK(read(h, text, 20), 14);
                return 0;
            }
            """);
        system.Run("thirty");
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal("do not lose me", volume.ReadText(@"C:\PRECIOUS"));
        Assert.Equal("F23", volume.ReadText(@"C:\F23"));
        Assert.False(volume.Exists(@"C:\F24"));     // a file that could not be opened is not left behind
    }

    [Fact]
    public void A_program_that_starts_itself_forever_can_be_stopped_by_the_user()
    {
        TestSystem system = Boot("BOMB", """
            int main(void) {
                char *args[2];
                args[0] = "BOMB"; args[1] = NULL;
                for (;;) { if (spawn("C:\\BOMB.EXE", args, 1, NULL) < 0) sleep(20); }
            }
            """,
            ("ENDALL", """
            int main(void) {
                struct procinfo p;
                int found = 1;
                while (found) {
                    found = 0;
                    for (int i = 0; __syscall(SYS_PROCINFO, i, &p, 0, 0) == 1; i++) {
                        if (p.name[0] == 'B' && p.state != PROC_ENDED) { found = 1; __syscall(SYS_KILL, p.pid, 0, 0, 0); }
                    }
                }
                return 0;
            }
            """));
        system.Session.Type("bomb &\n");
        system.Session.RunFor(20_000_000);
        system.Run("endall", 0, 60_000_000);
        AssertAlive(system);
    }

    [Fact]
    public void Leaking_all_memory_in_small_pieces_takes_no_eternity()
    {
        TestSystem system = Boot("DRIP", """
            int main(void) {
                int start = millis();
                int n = 0;
                while (alloc(200)) n++;
                say("pieces", n);
                say("ms", millis() - start);
                return 0;
            }
            """);
        system.Run("drip", 0, 2_000_000_000);
        Assert.InRange(Value(system.Screen, "pieces="), 1000, 10000);
        Assert.InRange(Value(system.Screen, "ms="), 0, 2000);
        AssertAlive(system);
    }

    // ---------------------------------------------------------------- the disk

    [Fact]
    public void A_write_far_behind_the_end_does_not_eat_the_disk()
    {
        TestSystem system = Boot("FAR", """
            int main(void) {
                int h = open("C:\\FAR.TXT", O_CREATE);
                CHECK(write(h, "start", 5), 5);
                CHECK(seek(h, 193710244, SEEK_SET), 193710244);
                CHECK(write(h, "x", 1), E_DISKFULL);
                CHECK(seek(h, 0, SEEK_END), 5);
                CHECK(write(h, "ok", 2), 2);
                return 0;
            }
            """);
        (_, _, int sectors) = Resources(system);
        system.Run("far");
        Assert.InRange(Resources(system).Sectors, sectors - 2, sectors);
        Assert.Equal("startok", system.CheckedVolume().ReadText(@"C:\FAR.TXT"));
    }

    [Fact]
    public void Files_can_be_read_into_and_written_from_video_memory()
    {
        TestSystem system = Boot("SHOW", """
            int cells[2000];
            int main(void) {
                struct coninfo c;
                __syscall(SYS_CONINFO, &c, 0, 0, 0);
                for (int i = 0; i < 2000; i++) cells[i] = 'a' + i % 26 + 19683 * -351;
                int h = open("C:\\PIC.BIN", O_CREATE);
                CHECK(write(h, cells, 4000), 4000);
                close(h);
                __syscall(SYS_SYNC, 0, 0, 0, 0);
                h = open("C:\\PIC.BIN", O_READ);
                CHECK(read(h, c.page, 4000), 4000);
                close(h);
                CHECK(((int *)c.page)[1999], cells[1999]);
                h = open("C:\\COPY.BIN", O_CREATE);
                CHECK(write(h, c.page, 4000), 4000);
                close(h);
                sleep(200);
                print("\e[2J\e[H");
                return 0;
            }
            """);
        system.Session.Type("show\n");
        Assert.True(system.Session.RunUntil(s => s.Screen.StartsWith("abcdefghijklmnopqrstuvwxyzabc", StringComparison.Ordinal), 20_000_000), system.Screen);
        system.Expect("exit=0");
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal(volume.ReadFile(@"C:\PIC.BIN"), volume.ReadFile(@"C:\COPY.BIN"));
    }

    [Fact]
    public void Open_files_and_directories_in_use_are_protected()
    {
        TestSystem system = Boot("BUSY", """
            char name[17];
            int main(void) {
                int h = open("C:\\A.TXT", O_CREATE);
                write(h, "aaa", 3);
                CHECK(__syscall(SYS_DELETE, "C:\\A.TXT", 0, 0, 0), E_DENIED);
                CHECK(__syscall(SYS_RENAME, "C:\\A.TXT", "C:\\B.TXT", 0, 0), E_DENIED);
                #define replace(a, b) __syscall(59, a, b, 0, 0)
                CHECK(__syscall(SYS_MKDIR, "C:\\DIR", 0, 0, 0), 0);
                close(open("C:\\C.TXT", O_CREATE));
                CHECK(replace("C:\\A.TXT", "C:\\C.TXT"), E_DENIED);
                CHECK(replace("C:\\C.TXT", "C:\\A.TXT"), E_DENIED);
                CHECK(replace("C:\\C.TXT", "C:\\DIR"), E_ISDIR);
                CHECK(replace("C:\\DIR", "C:\\C.TXT"), E_ISDIR);
                CHECK(replace("C:\\", "C:\\C.TXT"), E_DENIED);
                CHECK(replace("C:\\C.TXT", "C:\\"), E_ISDIR);
                CHECK(replace("C:\\NONE", "C:\\C.TXT"), E_NOTFOUND);
                CHECK(replace("C:\\C.TXT", "H:\\C.TXT"), E_INVALID);
                CHECK(replace("C:\\C.TXT", "C:\\a b"), E_INVALID);
                CHECK(replace("C:\\C.TXT", "C:\\c.txt"), 0);
                CHECK(replace("C:\\C.TXT", "C:\\DIR\\D.TXT"), 0);
                close(open("C:\\C.TXT", O_CREATE));
                CHECK(__syscall(SYS_SETATTR, "C:\\C.TXT", ATTR_READONLY, 0, 0), 0);
                CHECK(replace("C:\\DIR\\D.TXT", "C:\\C.TXT"), E_DENIED);
                CHECK(replace("C:\\C.TXT", "C:\\DIR\\D.TXT"), 0);
                CHECK(replace(NULL, "C:\\C.TXT"), E_INVALID);
                int h2 = open("C:\\B.TXT", O_CREATE);
                close(h2);
                close(h);
                CHECK(__syscall(SYS_RENAME, "C:\\A.TXT", "C:\\B.TXT", 0, 0), E_EXISTS);
                CHECK(__syscall(SYS_RENAME, "C:\\A.TXT", "C:\\a.txt", 0, 0), 0);
                CHECK(__syscall(SYS_RENAME, "C:\\A.TXT", "C:\\HELLO.EXE\\x", 0, 0), E_NOTDIR);
                CHECK(__syscall(SYS_RENAME, "C:\\", "C:\\ROOT", 0, 0), E_DENIED);
                CHECK(__syscall(SYS_RMDIR, "C:\\", 0, 0, 0), E_DENIED);
                CHECK(__syscall(SYS_MKDIR, "C:\\HERE", 0, 0, 0), 0);
                CHECK(__syscall(SYS_MKDIR, "C:\\HERE\\BELOW", 0, 0, 0), 0);
                CHECK(__syscall(SYS_CHDIR, "C:\\HERE\\BELOW", 0, 0, 0), 0);
                CHECK(__syscall(SYS_RENAME, "C:\\HERE", "C:\\THERE", 0, 0), E_DENIED);
                CHECK(__syscall(SYS_RENAME, "C:\\HERE\\BELOW", "C:\\THERE", 0, 0), E_DENIED);
                CHECK(__syscall(SYS_CHDIR, "C:\\", 0, 0, 0), 0);
                CHECK(__syscall(SYS_RENAME, "C:\\HERE", "C:\\THERE", 0, 0), 0);
                CHECK(open("C:\\1234567890123456", O_CREATE) >= 0, 1);
                CHECK(__syscall(SYS_MKDIR, "C:\\abcdefghij.klmno", 0, 0, 0), 0);
                CHECK(__syscall(SYS_SETATTR, "C:\\B.TXT", -12, 0, 0), 0);
                CHECK(__syscall(SYS_DELETE, "C:\\B.TXT", 0, 0, 0), 0);
                return 0;
            }
            """);
        system.Run("busy");
        TfsVolume volume = system.CheckedVolume();
        Assert.Contains(volume.List(@"C:\"), entry => entry.Name == "1234567890123456");
        Assert.Contains(volume.List(@"C:\"), entry => entry.Name == "abcdefghij.klmno" && entry.IsDirectory);
    }

    [Fact]
    public void Directories_as_deep_as_a_path_allows()
    {
        TestSystem system = Boot("DEEPDIR", """
            char cwd[200];
            int main(void) {
                int depth = 0;
                int result;
                while ((result = __syscall(SYS_MKDIR, "LEVEL", 0, 0, 0)) == 0) {
                    CHECK(__syscall(SYS_CHDIR, "LEVEL", 0, 0, 0), 0);
                    depth++;
                }
                CHECK(result, E_INVALID);
                say("depth", depth);
                int h = open("F", O_CREATE);
                CHECK(h >= 0, 1);
                close(h);
                CHECK(__syscall(SYS_DELETE, "F", 0, 0, 0), 0);
                for (int i = 0; i < depth; i++) {
                    CHECK(__syscall(SYS_CHDIR, "..", 0, 0, 0), 0);
                    CHECK(__syscall(SYS_RMDIR, "LEVEL", 0, 0, 0), 0);
                }
                CHECK(__syscall(SYS_GETCWD, cwd, 0, 0, 0), 3);
                return 0;
            }
            """);
        (_, _, int sectors) = Resources(system);
        system.Run("deepdir");
        Assert.InRange(Value(system.Screen, "depth="), 20, 30);
        Assert.Equal(sectors, Resources(system).Sectors);
        system.CheckedVolume();
    }

    [Fact]
    public void Ctrl_C_at_any_moment_of_heavy_writing_leaves_a_sound_disk()
    {
        TestSystem system = Boot("SCRIBE", """
            char data[2500];
            char name[4];
            int main(void) {
                print("writing\n");
                for (int i = 0; ; i++) {
                    name[0] = 'W'; name[1] = '0' + i % 10; name[2] = 0;
                    int h = open(name, i % 3 ? O_APPEND : O_CREATE);
                    write(h, data, 100 + i * 37 % 2400);
                    close(h);
                    if (i % 7 == 6) __syscall(SYS_DELETE, name, 0, 0, 0);
                    if (i % 5 == 4) { __syscall(SYS_MKDIR, "WD", 0, 0, 0); __syscall(SYS_RENAME, name, "WD\\X", 0, 0); }
                    if (i % 5 == 2) { __syscall(SYS_DELETE, "WD\\X", 0, 0, 0); __syscall(SYS_RMDIR, "WD", 0, 0, 0); }
                }
            }
            """);
        for (int i = 0; i < 25; i++)
        {
            int before = system.Session.Log.Length;
            system.Session.Type("scribe\n");
            system.Session.RunFor(1_500_000 + (i * 7_919));
            system.Session.Press('C', ctrl: true);
            Assert.True(system.Session.RunUntil(s => s.Screen.TrimEnd().EndsWith("^C\nexit=-11\nready0>", StringComparison.Ordinal), 5_000_000), system.Screen);
            Assert.Equal(before, system.Session.Log.Length);
        }
        system.CheckedVolume();
        AssertAlive(system);
    }

    [Fact]
    public void Two_writers_on_a_disk_that_fills_up()
    {
        const string Filler = """
            char block[1000];
            char name[20];
            int main(int argc, char **argv) {
                name[0] = 'C'; name[1] = ':'; name[2] = '\\'; name[3] = argv[1][0]; name[6] = 0;
                int n = 0;
                for (int i = 0; i < 60; i++) {
                    name[4] = '0' + i / 10; name[5] = '0' + i % 10;
                    int h = open(name, O_CREATE);
                    if (h < 0) { CHECK(h, E_DISKFULL); break; }
                    n = write(h, block, 1000);
                    if (n < 0) { CHECK(n, E_DISKFULL); }
                    close(h);
                }
                return 0;
            }
            """;
        TestSystem system = TestSystem.Boot(420, null, ("FILL", Calls + Filler), ("HELLO", Hello));
        system.Session.Type("fill a &\n");
        system.Expect("fill a &\nready0>");          // otherwise Run could take the first program for the second one
        system.Run("fill b");
        system.Session.RunFor(10_000_000);
        system.CheckedVolume();
        system.Run("fill c");
        system.CheckedVolume();
        AssertAlive(system);
    }

    // ---------------------------------------------------------------- the keyboard and the screen

    [Fact]
    public void The_rest_of_a_line_does_not_become_a_command_when_the_program_ends()
    {
        TestSystem system = Boot("PART", "int main(void) { char c[3]; print(\"?\\n\"); read(0, c, 3); return 0; }");
        system.Session.Type("part\n");
        system.Expect("?");
        system.Session.Type("yes hello\n");
        system.Expect("exit=0");
        system.Session.RunFor(3_000_000);
        Assert.DoesNotContain("spawn failed", system.Screen);
        AssertAlive(system);
    }

    [Fact]
    public void Ctrl_C_while_a_program_reads_a_line_shows_one_mark()
    {
        TestSystem system = Boot("ASK", "int main(void) { char c[9]; print(\"name?\\n\"); read(0, c, 9); return 0; }");
        system.Session.Type("ask\n");
        system.Expect("name?");
        system.Session.Type("ab");
        system.Session.Press('C', ctrl: true);
        system.Expect("exit=-11");
        Assert.Contains("name?\nab^C\nexit=-11", system.Screen);
    }

    [Fact]
    public void Ctrl_C_leaves_a_visible_cursor_and_plain_colours()
    {
        TestSystem system = Boot("PAINT", "int main(void) { print(\"\\e[?25l\\e[97;44mpainting\"); for (;;) { } }");
        system.Session.Type("paint\n");
        system.Expect("painting");
        system.Session.RunFor(20_000);      // the cursor is set after the text
        Assert.Equal(-1, system.Session.Computer.Video.Shape);
        system.Session.Press('C', ctrl: true);
        system.Expect("exit=-11");
        Assert.Equal(0, system.Session.Computer.Video.Shape);
        Assert.Equal(-351, system.Word(system.KernelAddress("consoles") + 8));
    }

    [Fact]
    public void Screens_can_be_switched_while_a_program_ignores_the_keyboard()
    {
        TestSystem system = Boot("DEAF", Loop);
        system.Session.Type("deaf\n");
        system.Expect("looping");
        for (int i = 0; i < 120; i++)
        {
            system.Session.Computer.Keyboard.Press('X', 'x');
        }
        system.Session.RunFor(500_000);
        system.Session.Computer.Keyboard.Press(97, alt: true);
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Start == HeadlessSession.TextPages + 4374, 1_000_000));
        system.Session.Computer.Keyboard.Release(97);
        system.Session.RunFor(100_000);
        Assert.Contains("ready1>", system.Screen);
        Assert.DoesNotContain("xx", system.Screen);
    }

    [Fact]
    public void One_enormous_write_can_be_interrupted_and_stops_nobody_else()
    {
        TestSystem system = Boot("FLOOD", """
            int main(void) {
                char *text = (char *)alloc(600000);
                for (int i = 0; i < 600000; i++) text[i] = i % 81 == 80 ? '\n' : 'z';
                print("ready to flood\n");
                sleep(100);
                write(1, text, 600000);
                return 0;
            }
            """,
            ("CLOCK", "int ticks[1]; int main(void) { int worst = 0; int last = __syscall(SYS_MILLIS, 0, 0, 0, 0); for (int i = 0; i < 40; i++) { __syscall(SYS_SLEEP, 50, 0, 0, 0); int now = __syscall(SYS_MILLIS, 0, 0, 0, 0); if (now - last > worst) worst = now - last; last = now; } say(\"worst\", worst); return 0; }"));
        system.Session.Press(97, alt: true);
        system.Expect("ready1>");
        system.Session.Type("flood\n");
        system.Expect("ready to flood", 200_000_000);
        system.Session.Press(98, alt: true);
        system.Expect("ready2>");
        system.Session.Type("clock\n");
        system.Expect("exit=0");
        Assert.InRange(Value(system.Screen, "worst="), 50, 300);
        system.Session.Press(97, alt: true);
        Assert.True(system.Session.RunUntil(s => s.Screen.Contains("zzz"), 2_000_000));
        Assert.DoesNotContain("exit", system.Screen);
        system.Session.Press('C', ctrl: true);
        system.Expect("exit=-11", 3_000_000);
    }

    [Fact]
    public void Ctrl_C_spares_what_a_background_program_has_started()
    {
        TestSystem system = Boot("NEST", """
            int main(int argc, char **argv) {
                char *args[3];
                args[0] = "NEST"; args[1] = "child"; args[2] = NULL;
                if (argc > 1) { sleep(3000); print("child done\n"); return 5; }
                say("child ended with", wait(spawn("C:\\NEST.EXE", args, 0, NULL)));
                return 0;
            }
            """);
        system.Session.Type("nest &\n");
        system.Session.RunFor(5_000_000);
        system.Session.Press('C', ctrl: true);
        system.Expect("child ended with=5");
    }

    [Fact]
    public void A_shell_comes_back_at_once()
    {
        TestSystem system = Boot("X", Hello);
        system.Session.Type("q\n");
        Assert.True(system.Session.RunUntil(s => s.Screen.Split("ready0>").Length == 3, 400_000), system.Screen);
    }

    [Fact]
    public void Reading_an_empty_pipe_can_be_interrupted_and_a_closed_one_ends()
    {
        TestSystem system = Boot("EMPTY", """
            int main(int argc, char **argv) {
                int h[2];
                char c;
                CHECK(__syscall(SYS_PIPE, h, 0, 0, 0), 0);
                CHECK(write(h[0], "x", 1), E_DENIED);
                CHECK(read(h[1], &c, 1), E_DENIED);
                CHECK(seek(h[0], 0, SEEK_SET), E_INVALID);
                if (argc > 1) { close(h[1]); CHECK(read(h[0], &c, 1), 0); return 0; }
                print("waiting\n");
                read(h[0], &c, 1);
                return 0;
            }
            """);
        system.Run("empty closed");
        system.Session.Type("empty\n");
        system.Expect("waiting");
        system.Session.Press('C', ctrl: true);
        system.Expect("exit=-11");
        AssertAlive(system);
    }
}
