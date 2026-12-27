using TernarySim.Machine;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>System call 75: the block mover U19 looks for a tryte, or for the first difference between two blocks, in memory that the program may read.</summary>
public sealed class BlockFindTests
{
    private const string Calls = """
        #define alloc(n) __syscall(SYS_ALLOC, n, 0, 0, 0)
        int find(int at, int count, int what, int how) { return __syscall(SYS_BLOCKFIND, at, count, what, how); }

        """;

    private static TestSystem Boot(string body, params (string Name, string Source)[] others)
    {
        return TestSystem.Boot([("FIND", Calls + body), .. others]);
    }

    /// <summary>All three questions, for blocks of all sizes, against loops that look at one tryte after the other.</summary>
    [Fact]
    public void Random_blocks_match_a_simple_model()
    {
        TestSystem system = Boot("""
            char a[2000];
            char b[2000];
            int seed;
            int next(int range) { seed = seed * 1664525 + 101390422; int n = seed / 729 % range; return n < 0 ? -n : n; }
            int main(void) {
                int wrong = 0;
                int hits = 0;
                seed = 4712;
                for (int round = 0; round < 400; round++) {
                    int count = 1 + next(round % 4 ? 40 : 1500);
                    int at = next(2001 - count);
                    int other = next(2001 - count);
                    int place = next(count + count / 4 + 1);
                    int how = round % 3 - 1;
                    int value = next(3) - 1;
                    int i;
                    for (i = 0; i < 2000; i++) { a[i] = how > 0 ? value + 1 : value; b[i] = value; }
                    if (at + place < 2000) a[at + place] = how > 0 ? value : 77;
                    for (i = 0; i < count; i++) if (how > 0 ? a[at + i] == value : how < 0 ? a[at + i] != value : a[at + i] != b[other + i]) break;
                    if (i < count) hits++;
                    if (find((int)a + at, count, how ? value : (int)b + other, how) != i) wrong++;
                }
                say("hits", hits > 200 && hits < 390);
                say("wrong", wrong);
                return 0;
            }
            """);
        system.Run("find", 0, 900_000_000);
        Assert.Contains("hits=1\nwrong=0\n", system.Screen);
    }

    /// <summary>A block that is longer than one order, with the place in the first, a later and the last piece.</summary>
    [Fact]
    public void Long_blocks_are_looked_at_in_pieces()
    {
        TestSystem system = Boot("""
            int main(void) {
                int size = 70000;
                char *a = (char *)alloc(size);
                char *b = (char *)alloc(size);
                for (int i = 0; i < size; i++) a[i] = b[i] = 0;
                say("none", find((int)a, size, 5, 1));
                say("alike", find((int)a, size, (int)b, 0));
                b[69999] = 5;
                say("last", find((int)b, size, 5, 1));
                say("differs", find((int)a, size, (int)b, 0));
                a[19683] = 5;
                say("second piece", find((int)a, size, 0, -1));
                a[19682] = 5;
                say("first piece", find((int)a, size, 5, 1));
                return 0;
            }
            """);
        system.Run("find", 0, 900_000_000);
        Assert.Contains("none=70000\nalike=70000\nlast=69999\ndiffers=69999\nsecond piece=19683\nfirst piece=19682\n", system.Screen);
    }

    [Fact]
    public void Only_memory_that_the_program_may_read_is_looked_at()
    {
        TestSystem system = Boot("""
            int main(void) {
                int own = alloc(7000);
                int foreign = 0;
                int tries = 0;
                int bad = 0;
                struct procinfo p;
                for (int i = 0; __syscall(SYS_PROCINFO, i, &p, 0, 0) > 0; i++) if (p.name[0] == 'V' && p.state != PROC_ENDED) foreign = p.base;
                #define REFUSED(call) { tries++; if ((call) != E_INVALID) { bad++; say("let through", tries); } }
                for (int how = -1; how < 2; how++) {
                    REFUSED(find(foreign, 9, own, how))
                    REFUSED(find(own, foreign - own + 1, own, how))
                    REFUSED(find(VRAM_END, 2, own, how))
                    REFUSED(find(193710244, 9, own, how))
                    REFUSED(find(-193710244, 9, own, how))
                    REFUSED(find(own, 193710244, own, how))
                    REFUSED(find(own, 0, own, how))
                    REFUSED(find(own, -3, own, how))
                }
                REFUSED(find(own, 9, foreign, 0))
                REFUSED(find(own, 9, foreign - 8, 0))
                REFUSED(find(own, 2, VRAM_END, 0))
                REFUSED(find(own, 9, 193710244, 0))
                say("bad", bad);
                say("foreign found", foreign > own || foreign < own && foreign != 0);
                say("a value is no address", find(own, 9, foreign, 1) >= 0);
                say("system", find(-729360, 27, -729360, 0));
                say("picture", find(VRAM_END, 1, VRAM_END, 0));
                return 0;
            }
            """.Replace("VRAM_END", (MemorySystem.VramCentre + MemorySystem.VramMax).ToString()),
            ("VICTIM", "int main(void) { for (;;) __syscall(SYS_SLEEP, 20, 0, 0, 0); }"));
        system.Session.Type("victim &\n");
        system.Session.RunFor(3_000_000);         // it is loaded behind the prompt
        system.Run("find", 0, 400_000_000);
        Assert.Contains("bad=0\nforeign found=1\na value is no address=1\nsystem=27\npicture=1\n", system.Screen);
    }

    /// <summary>Others copy with the same chip all the time, and the answers stay right.</summary>
    [Fact]
    public void Others_may_use_the_chip_in_between()
    {
        TestSystem system = Boot("""
            int main(void) {
                int size = 200000;
                char *a = (char *)alloc(size);
                int wrong = 0;
                __syscall(SYS_CLEAR, 0, 0, 0, 0);
                for (int i = 0; i < size; i++) a[i] = 3;
                for (int round = 0; round < 40; round++) {
                    int place = size - 1 - 4999 * round;
                    a[place] = 4;
                    if (find((int)a, size, 4, 1) != place) wrong++;
                    if (find((int)a, size, 3, -1) != place) wrong++;
                }
                say("wrong", wrong);
                return 0;
            }
            """, ("SCROLL", """
            int main(void) { for (;;) { __syscall(SYS_SCROLL, 0, 20, 1, 0); __syscall(SYS_YIELD, 0, 0, 0, 0); } }
            """));
        system.Session.Type("scroll &\n");
        system.Session.RunFor(3_000_000);
        system.Session.Type("find\n");
        system.Session.RunUntil(s => s.Screen.Contains("wrong=0\n"), 60_000_000);
        Assert.Contains("wrong=0", system.Screen);
    }
}
