using TernarySim.Machine;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>System call 74: the block mover U19 for ordinary programs, which reach their own memory and the picture with it and nothing else.</summary>
public sealed class BlockMoveTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private const string Calls = """
        #define alloc(n) __syscall(SYS_ALLOC, n, 0, 0, 0)
        #define sleep(ms) __syscall(SYS_SLEEP, ms, 0, 0, 0)
        struct blockmove m;
        int go(void) { return __syscall(SYS_BLOCKMOVE, &m, 0, 0, 0); }
        int copy(int to, int from, int count, int rows, int to_step, int from_step) {
            m.to = to; m.from = from; m.count = count; m.rows = rows; m.to_step = to_step; m.from_step = from_step; m.fill = 0; m.value = 0;
            return go();
        }
        int fill(int to, int value, int count, int rows, int step) {
            m.to = to; m.from = 0; m.count = count; m.rows = rows; m.to_step = step; m.from_step = 0; m.fill = 1; m.value = value;
            return go();
        }

        """;

    private static TestSystem Boot(string body, params (string Name, string Source)[] others)
    {
        return TestSystem.Boot([("MOVE", Calls + body), .. others]);
    }

    /// <summary>Rectangles of all sizes against a model that moves one tryte at a time and puts every row aside first.</summary>
    [Fact]
    public void Random_rectangles_match_a_simple_model()
    {
        TestSystem system = Boot("""
            char real[4000];
            char model[4000];
            char aside[4000];
            int seed;
            int next(int range) { seed = seed * 1664525 + 101390422; int n = seed / 729 % range; return n < 0 ? -n : n; }
            int main(void) {
                int wrong = 0;
                int moved = 0;
                seed = 4711;
                for (int i = 0; i < 4000; i++) real[i] = model[i] = i;
                for (int round = 0; round < 300; round++) {
                    int count = 1 + next(round % 3 ? 40 : 300);
                    int rows = 1 + next(9);
                    int step = count + next(30);
                    int far = (rows - 1) * step + count;
                    if (far > 4000) continue;
                    int to = next(4001 - far);
                    int from = next(4001 - far);
                    int back = next(3) == 0 && rows > 1;
                    int result;
                    moved++;
                    if (next(3) == 0) {
                        int value = next(19000) - 9500;
                        for (int r = 0; r < rows; r++) for (int c = 0; c < count; c++) model[to + r * step + c] = value;
                        result = back ? fill((int)real + to + (rows - 1) * step, value, count, rows, -step) : fill((int)real + to, value, count, rows, step);
                    } else {
                        for (int r = 0; r < rows; r++) for (int c = 0; c < count; c++) aside[r * step + c] = model[from + r * step + c];
                        for (int r = 0; r < rows; r++) for (int c = 0; c < count; c++) model[to + r * step + c] = aside[r * step + c];
                        result = back ? copy((int)real + to + (rows - 1) * step, (int)real + from + (rows - 1) * step, count, rows, -step, -step)
                                      : copy((int)real + to, (int)real + from, count, rows, step, step);
                    }
                    if (result) wrong++;
                    for (int i = 0; i < 4000; i++) if (real[i] != model[i]) { wrong++; real[i] = model[i]; }
                }
                say("moved many", moved > 200);
                say("wrong", wrong);
                return 0;
            }
            """);
        system.Run("move", 0, 900_000_000);
        Assert.Contains("moved many=1", system.Screen);
        Assert.Contains("wrong=0", system.Screen);
    }

    [Fact]
    public void Steps_may_differ_and_the_picture_and_the_system_may_be_read()
    {
        TestSystem system = Boot("""
            char tight[60];
            char wide[300];
            int main(void) {
                for (int i = 0; i < 60; i++) tight[i] = i;
                say("spread", copy((int)wide, (int)tight, 10, 6, 50, 10));
                say("there", wide[0] == 0 && wide[59] == 19 && wide[259] == 59 && wide[10] == 0 && wide[49] == 0);
                say("to the picture", copy(VRAM_CENTRE, (int)tight, 10, 6, 243, 10));
                say("and back", copy((int)wide, VRAM_CENTRE + 243, 10, 1, 0, 0));
                say("same", wide[0] == 10 && wide[9] == 19);
                say("system", copy((int)wide, -729360, 27, 1, 0, 0));
                return 0;
            }
            """.Replace("VRAM_CENTRE", MemorySystem.VramCentre.ToString()));
        system.Run("move");
        Assert.Contains("spread=0\nthere=1\nto the picture=0\nand back=0\nsame=1\nsystem=0\n", system.Screen);
    }

    /// <summary>Each of these reaches one tryte that is not the program's. None of them may write a single one.</summary>
    [Fact]
    public void A_move_that_leaves_the_memory_of_the_program_is_refused_as_a_whole()
    {
        TestSystem system = Boot("""
            int main(void) {
                int own = alloc(7000);
                int size = 0;
                int tries = 0;
                int foreign = 0;
                struct procinfo p;
                char *mine = (char *)own;
                for (int i = 0; __syscall(SYS_PROCINFO, i, &p, 0, 0) > 0; i++) if (p.name[0] == 'V' && p.state != PROC_ENDED) foreign = p.base;
                for (int i = 0; i < 7000; i++) mine[i] = 5;
                int bad = 0;
                #define REFUSED(call) { tries++; if ((call) != E_INVALID) { bad++; say("let through", tries); } }
                REFUSED(fill(foreign, 7, 9, 1, 0))
                REFUSED(copy(foreign, own, 9, 1, 0, 0))
                REFUSED(copy(own, foreign, 9, 1, 0, 0))
                REFUSED(fill(-729000, 7, 9, 1, 0))
                REFUSED(fill(0, 7, 9, 1, 0))
                REFUSED(fill(own, 7, 9, 2, foreign - own))
                REFUSED(copy(own, own, 9, 2, 100, foreign - own))
                REFUSED(fill(own, 7, 9, 3, -729000 - own))
                REFUSED(fill(own, 7, 800000, 1, 0))
                REFUSED(fill(own, 7, 193710244, 1, 0))
                REFUSED(fill(own, 7, 9, 9841, 193710244))
                REFUSED(fill(own, 7, 9, 3, 193710244))
                REFUSED(fill(own, 7, 9, 3, -193710244))
                REFUSED(fill(own, 7, 9, 9841, 700))
                REFUSED(fill(own, 7, 9, 100000, 0))
                REFUSED(fill(own, 7, 0, 1, 0))
                REFUSED(fill(own, 7, -3, 1, 0))
                REFUSED(fill(own, 7, 9, 0, 0))
                REFUSED(fill(own, 7, 9, -4, 9))
                REFUSED(fill(VRAM_END, 7, 2, 1, 0))
                REFUSED(copy(own, VRAM_END, 2, 1, 0, 0))
                REFUSED(fill(193710244, 7, 9, 1, 0))
                REFUSED(__syscall(SYS_BLOCKMOVE, foreign, 0, 0, 0))
                REFUSED(__syscall(SYS_BLOCKMOVE, -729000, 0, 0, 0))
                REFUSED(__syscall(SYS_BLOCKMOVE, 193710244, 0, 0, 0))
                for (int i = 0; i < 7000; i++) if (mine[i] != 5) size++;
                say("bad", bad);
                say("changed", size);
                say("foreign found", foreign != 0);
                sleep(100);
                return 0;
            }
            """.Replace("VRAM_END", (MemorySystem.VramCentre + MemorySystem.VramMax).ToString()),
            ("VICTIM", """
            int treasure[3000];
            int main(void) {
                for (;;) {
                    __syscall(SYS_SLEEP, 20, 0, 0, 0);
                    for (int i = 0; i < 3000; i++) if (treasure[i]) { print("robbed\n"); treasure[i] = 0; }
                }
            }
            """));
        system.Session.Type("victim &\n");
        system.Session.RunFor(3_000_000);         // it is loaded behind the prompt
        system.Run("move", 0, 400_000_000);
        Assert.Contains("bad=0\nchanged=0\nforeign found=1\n", system.Screen);
        Assert.DoesNotContain("robbed", system.Screen);
    }

    /// <summary>Rows that jump over the memory of somebody else are fine as long as none of them lies in it.</summary>
    [Fact]
    public void Rows_may_jump_over_what_is_not_the_programs()
    {
        TestSystem system = Boot("""
            char low[10];
            int main(void) {
                int picture = VRAM_CENTRE;
                say("jump", fill((int)low, 9, 10, 2, picture - (int)low));
                say("both", low[0] == 9 && low[9] == 9 && *(char *)picture == 9 && *(char *)(picture + 9) == 9);
                return 0;
            }
            """.Replace("VRAM_CENTRE", MemorySystem.VramCentre.ToString()));
        system.Run("move");
        Assert.Contains("jump=0\nboth=1\n", system.Screen);
    }

    /// <summary>The kernel is not preempted. A long move goes in pieces, so the others get their turn.</summary>
    [Fact]
    public void A_long_move_lets_the_others_run()
    {
        TestSystem system = Boot("""
            int main(void) {
                int size = 300000;
                int a = alloc(size);
                int t = __syscall(SYS_MILLIS, 0, 0, 0, 0);
                for (int i = 0; i < 6; i++) fill(a, i, size, 1, 0);
                t = __syscall(SYS_MILLIS, 0, 0, 0, 0) - t;
                say("took long", t > 400);
                say("done", *(char *)a == 5 && *(char *)(a + size - 1) == 5);
                return 0;
            }
            """, ("TICK", """
            int main(void) {
                int most = 0;
                int last = __syscall(SYS_MILLIS, 0, 0, 0, 0);
                for (int i = 0; i < 60; i++) {
                    __syscall(SYS_SLEEP, 10, 0, 0, 0);
                    int now = __syscall(SYS_MILLIS, 0, 0, 0, 0);
                    if (now - last > most) most = now - last;
                    last = now;
                }
                say("longest pause is short", most < 130);
                return 0;
            }
            """));
        system.Session.Type("tick &\n");
        system.Session.RunFor(1_000_000);         // it is loaded behind the prompt
        system.Run("move", 0, 400_000_000);
        system.Expect("longest pause is short=1");
        Assert.Contains("took long=1\ndone=1\n", system.Screen);
    }

    /// <summary>
    /// The chip works alone and the processor runs on from its caches, so a program that only computes makes use of the time that the other one waits. Until
    /// 2026-12-31 the kernel asked the chip again and again whether it was ready, and both together took as long as one after the other.
    /// </summary>
    [Fact]
    public void A_program_that_computes_goes_on_while_another_one_copies()
    {
        // Both begin with the next full five seconds, so that the time for loading them does not count.
        const string Clock = """
            int millis(void) { return __syscall(SYS_MILLIS, 0, 0, 0, 0); }
            int together(void) {
                int start = (millis() / 5000 + 1) * 5000;
                while (millis() < start) __syscall(SYS_SLEEP, 1, 0, 0, 0);
                return start;
            }

            """;
        TestSystem system = Boot(Clock + """
            int main(void) {
                int size = 300000;
                int a = alloc(size);
                int b = alloc(size);
                int wrong = 0;
                for (int i = 0; i < size; i += 700) *(char *)(a + i) = i / 700;
                int t = together();
                for (int i = 0; i < 4; i++) copy(b, a, size, 1, 0, 0);
                t = millis() - t;
                for (int i = 0; i < size; i += 700) if (*(char *)(b + i) != i / 700) wrong++;
                say("wrong", wrong);
                say("copies", t);
                return 0;
            }
            """, ("COUNT", Clock + """
            int main(void) {
                int t = together();
                int n = 0;
                for (int i = 0; i < 700000; i++) n += i;
                t = millis() - t;
                say("counts", t);
                return 0;
            }
            """));
        int Time(string what)
        {
            return int.Parse(system.Screen.Split(what + "=")[^1].Split('\n')[0]);
        }
        system.Run("move", 0, 400_000_000);
        system.Run("count", 0, 400_000_000);
        int alone = Time("copies") + Time("counts");
        system.Session.Type("count &\n");
        system.Session.RunFor(1_000_000);
        system.Run("move", 0, 400_000_000);
        system.Session.RunUntil(s => System.Text.RegularExpressions.Regex.Count(s.Screen, @"counts=\d+\n") > 1, 40_000_000);
        int together = Math.Max(Time("copies"), Time("counts"));
        Assert.DoesNotContain("wrong=1", system.Screen);
        Assert.True(together < alone * 3 / 4, $"One after the other {alone} ms, together {together} ms: copies {Time("copies")}, counts {Time("counts")}.");
        output.WriteLine($"One after the other {alone} ms, together {together} ms: copies {Time("copies")}, counts {Time("counts")}.");
    }

    /// <summary>
    /// A trusted program such as DIAG may acknowledge the interrupt of the block mover before the kernel has seen it. Whoever sleeps until a copy has
    /// finished must notice it all the same. WIN slept forever here.
    /// </summary>
    [Fact]
    public void A_copy_ends_even_if_somebody_takes_its_interrupt_away()
    {
        TestSystem system = TestSystem.Boot(("COPIER", """
            char from[40000]; char to[40000];
            int main(void) {
                struct blockmove m;
                for (int i = 0; i < 60; i++) {
                    m.to = (int)to; m.from = (int)from; m.count = 40000; m.rows = 1; m.to_step = m.from_step = 0; m.fill = 0; m.value = 0;
                    if (__syscall(SYS_BLOCKMOVE, &m, 0, 0, 0) < 0) { print("refused "); return 1; }
                }
                print("copied ");
                return 0;
            }
            """), ("THIEF", "int main(void) { asm(\".equ __trusted, 1\"); for (;;) { asm(\" DI\"); __out(126, 3); asm(\" EI\"); } }"));
        system.Session.Type("thief &\n");
        system.Session.RunFor(2_000_000);
        system.Session.Type("copier &\n");
        system.Session.RunFor(40_000_000);
        Assert.True(system.Screen.Contains("copied", StringComparison.Ordinal), system.Screen);
    }

    /// <summary>It may go on for a minute, and somebody else uses the time meanwhile. Ctrl+C still ends it between two pieces.</summary>
    [Fact]
    public void A_long_move_beside_a_busy_program_can_be_stopped()
    {
        TestSystem system = Boot("""
            int main(void) {
                int a = alloc(20000);
                int b = alloc(20000);
                print("begins\n");
                copy(b, a, 19000, 9841, 0, 0);
                print("never\n");
                return 0;
            }
            """, ("BUSY", "int main(void) { for (int i = 0; ; i++) { } }"));
        system.Session.Type("busy &\n");
        system.Session.RunFor(1_000_000);
        system.Session.Type("move\n");
        system.Expect("begins");
        system.Session.RunFor(500_000);
        system.Session.Press(67, '\u0003', ctrl: true);
        long before = system.Session.Computer.Cpu.Cycles;
        system.Session.RunUntil(s => s.Screen.TrimEnd().EndsWith("ready0>", StringComparison.Ordinal), 100_000_000);
        Assert.DoesNotContain("never", system.Screen);
        Assert.InRange(system.Session.Computer.Cpu.Cycles - before, 0, 2_000_000);
    }

    /// <summary>
    /// The answer of a search stands in the ports of the chip until the next order. An interrupt may copy a block in between, a large datagram for
    /// example, so the kernel keeps away from the chip for that long.
    /// </summary>
    [Fact]
    public void Nobody_uses_the_chip_before_the_answer_of_a_search_is_read()
    {
        TestSystem system = Boot("""
            char big[2000];
            char back[2000];
            int main(void) {
                int ends[2];
                int wrong = 0;
                for (int i = 0; i < 2000; i++) big[i] = i;
                __syscall(SYS_PIPE, (int)ends, 0, 0, 0);
                __syscall(SYS_WRITE, ends[1], (int)big, 600, 0);
                __syscall(SYS_READ, ends[0], (int)back, 600, 0);
                for (int i = 0; i < 600; i++) wrong += back[i] != i;
                say("wrong", wrong);
                return 0;
            }
            """);
        Computer computer = system.Session.Computer;
        int kept = system.KernelAddress("answer_waits");
        foreach (bool waits in new[] { false, true })
        {
            computer.WritePort(-6, 77);
            computer.Memory.WriteTryte(kept, waits ? 1 : 0);
            system.Run("move");
            Assert.Contains("wrong=0", system.Screen);
            // COUNT stands as in the last order.
            Assert.Equal(waits ? 77 : 600, computer.ReadPort(-6));
        }
    }

    /// <summary>The chip keeps the value of a fill in the register that a copy uses as its buffer, and the kernel copies while others run.</summary>
    [Fact]
    public void A_long_fill_keeps_its_value_while_others_copy()
    {
        TestSystem system = Boot("""
            int main(void) {
                int size = 500000;
                char *a = (char *)alloc(size);
                int wrong = 0;
                for (int round = 1; round < 8; round++) {
                    fill((int)a, round * 1111, size, 1, 0);
                    for (int i = 0; i < size; i += 701) if (a[i] != round * 1111) wrong++;
                }
                say("wrong", wrong);
                return 0;
            }
            """, ("SCROLL", """
            int main(void) { for (;;) { __syscall(SYS_SCROLL, 0, 20, 1, 0); __syscall(SYS_YIELD, 0, 0, 0, 0); } }
            """));
        system.Session.Type("scroll &\n");
        system.Session.RunFor(3_000_000);
        system.Session.Type("move\n");
        system.Session.RunUntil(s => s.Screen.Contains("wrong=0\n"), 60_000_000);
        Assert.Contains("wrong=0", system.Screen);
    }

    /// <summary>Thousands of long rows, and only the last ones reach a page of the system: finding that out may not hold up the others.</summary>
    [Fact]
    public void Looking_at_a_nasty_rectangle_takes_no_time_worth_mentioning()
    {
        TestSystem system = Boot("""
            int cycles(void) { int now; asm(" MFS A, CYC\n ST [FP-2], A"); return now; }
            int main(void) {
                int size = 400000;
                int a = alloc(size);
                int t = cycles();
                int result = fill(a, 7, size - 3000, 9841, 1);
                t = cycles() - t;
                say("result", result);
                say("cycles", t);
                say("quick", t < 100000);
                return 0;
            }
            """);
        system.Run("move", 0, 900_000_000);
        Assert.Contains("quick=1", system.Screen);
        Assert.Contains($"result={-13}\n", system.Screen);
    }
}
