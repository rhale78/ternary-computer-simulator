using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>A processor that sleeps in HLT must wake in the same clock cycle on both engines.</summary>
public sealed class WakeUpTests
{
    private const int Vectors = 72_900;
    private const int Log = 3000;
    private const int Times = 4;

    /// <summary>What the handler saw: the cycle counter, the timer, and where it goes back to.</summary>
    private sealed record Wake(int Cycle, int Count, int Return);

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    public void The_timer_wakes_both_engines_in_the_same_cycle(int waits)
    {
        Parallel.For(0, 32, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int features) =>
        {
            List<Wake> fast = Run(features, waits, 400 + features, 0, features, fast: true, out int start);
            List<Wake> gates = Run(features, waits, 400 + features, 0, features, fast: false, out int startOnGates);
            Assert.True(start == startOnGates, $"switches {features}: the timer was started at {start} and at {startOnGates}.");
            Assert.True(fast.SequenceEqual(gates), $"switches {features}: {string.Join(' ', fast)}, on gates {string.Join(' ', gates)}");
        });
    }

    /// <summary>
    /// The tick comes a little before HLT, while HLT is in the pipeline, or just after it.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void A_tick_while_HLT_is_on_its_way_wakes_both_in_the_same_cycle(int waits)
    {
        int[] settings = [0, 1, 3, 7, 9, 15, 23, 31];
        Parallel.For(0, settings.Length * 24, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int index) =>
        {
            int features = settings[index % settings.Length];
            int step = index / settings.Length;

            // Without a pipeline or a cache an instruction takes longer, so fewer of them fit into the period.
            int work = ((features & 9) == 9 ? 66 : (features & 1) != 0 ? 72 / (1 + waits) : 66 / (5 + waits)) + (step / 4) - 3;
            Wake fast = Run(features, waits, 90 + (step % 4), work, index, fast: true, out int _)[0];
            Wake gates = Run(features, waits, 90 + (step % 4), work, index, fast: false, out int _)[0];
            Assert.True(fast == gates, $"switches {features}, {work} instructions: {fast}, on gates {gates}");
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void The_disk_wakes_both_engines_in_the_same_cycle(int waits)
    {
        Parallel.ForEach(new[] { 0, 1, 7, 15, 31 }, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int features) =>
        {
            int[] cycles = new int[2];
            for (int engine = 0; engine < 2; engine++)
            {
                TestMemory image = new TestMemory();
                ProgramWriter w = Begin(image);
                Out(w, 10, 9);
                Out(w, 55, 3);
                Out(w, 56, 20_000);
                Out(w, 57, 1);
                w.R(Op.Sei, Reg.A, (Reg)1);
                Out(w, 54, 1);
                w.Halt().R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
                w.Label("ready").Special(Op.Mfs, Reg.B, SpecialReg.Cyc).R(Op.Stp, Reg.B, Reg.X).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
                w.At(Vectors - 108).To("ready", Op.Jmp, Cond.AL, Form.L);
                w.Finish();
                cycles[engine] = Finish(image, features, waits, fast: engine == 0, skips: true).Memory.ReadWord(Log);
            }
            Assert.True(cycles[0] > 0);
            Assert.True(cycles[0] == cycles[1], $"switches {features}: cycle {cycles[0]}, on gates {cycles[1]}");
        });
    }

    /// <summary>
    /// While a request is waiting, the instruction behind an OUT, SEI or MTS stays in Decode until that one can no longer change anything about it.
    /// That is so in every handler, up to the OUT that ends the request. Such code must take as long on the fast engine as on gates.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void A_handler_whose_request_still_waits_takes_the_same_time_on_both_engines(int waits)
    {
        Parallel.For(0, 128, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            int features = seed % 32;
            int[][] logs = new int[2][];
            long[][] causes = new long[2][];
            for (int engine = 0; engine < 2; engine++)
            {
                TestMemory image = new TestMemory();
                ProgramWriter w = Begin(image);
                Random random = new Random(seed);
                w.Mov(Reg.FP, Times);
                Out(w, 19, 6000);
                Out(w, 10, 1);
                Out(w, 20, 1);
                w.R(Op.Sei, Reg.A, (Reg)1).Label("sleep").Halt().To("sleep", Op.Djnz, Cond.AL, Form.I, Reg.FP).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
                w.Label("tick").Special(Op.Mfs, Reg.D, SpecialReg.Efl);
                for (int i = 0; i < 40; i++)
                {
                    if (i == 33)
                    {
                        Out(w, 9, 1);
                    }
                    switch (random.Next(10))
                    {
                        case 0 or 1:
                            w.I(Op.Out, Reg.A, Reg.A, 200);
                            break;
                        case 2:
                            w.R(Op.Sei, Reg.A, (Reg)(-1));
                            break;
                        case 3:
                            w.Special(Op.Mts, Reg.D, SpecialReg.Efl);
                            break;
                        case 4:
                            w.R(random.Next(2) == 0 ? Op.St : Op.Ld, Reg.C, Reg.SP);
                            break;
                        case 5:
                            w.I(Op.In, Reg.C, Reg.A, 91);
                            break;
                        case 6:
                            string next = "next" + i;
                            w.To(next, Op.Jmp, random.Next(2) == 0 ? Cond.AL : Cond.EQ, Form.L).R(Op.Nop).Label(next);
                            break;
                        case 7:
                            w.R(random.Next(4) == 0 ? Op.Mul : Op.Add, Reg.C, Reg.C);
                            break;
                        default:
                            w.Special(Op.Mfs, Reg.B, SpecialReg.Cyc).R(Op.Stp, Reg.B, Reg.X);
                            break;
                    }
                }
                w.Special(Op.Mts, Reg.D, SpecialReg.Efl).R(Op.Reti);
                w.At(Vectors - 90).To("tick", Op.Jmp, Cond.AL, Form.L);
                w.Finish();
                MemorySystem memory = Finish(image, features, waits, fast: engine == 0, skips: true, out causes[engine]).Memory;
                logs[engine] = Enumerable.Range(0, 100).Select((int i) => memory.ReadWord(Log + (2 * i))).TakeWhile((int cycle) => cycle > 0).ToArray();
            }
            Assert.NotEmpty(logs[0]);
            // The circuits run on for a moment after the last HLT.
            causes[1][(int)CycleCause.Asleep] -= causes[1].Sum() - causes[0].Sum();
            Assert.True(causes[0].SequenceEqual(causes[1]), $"seed {seed} features {features}: {string.Join(' ', causes[0])}, on gates {string.Join(' ', causes[1])}");
            Assert.True(logs[0].SequenceEqual(logs[1]), $"seed {seed}: {string.Join(' ', logs[0])}, on gates {string.Join(' ', logs[1])}");
        });
    }

    /// <summary>Starts the timer, does some work, sleeps, and does the same again after each tick.</summary>
    private static List<Wake> Run(int features, int waits, int period, int work, int seed, bool fast, out int start)
    {
        TestMemory image = new TestMemory();
        ProgramWriter w = Begin(image);
        w.Mov(Reg.FP, Times);
        Out(w, 19, period);
        Out(w, 10, 1);
        w.Special(Op.Mfs, Reg.B, SpecialReg.Cyc).R(Op.Stp, Reg.B, Reg.X);
        w.I(Op.Out, Reg.A, Reg.A, 20).R(Op.Sei, Reg.A, (Reg)1);
        w.Label("sleep");
        Random random = new Random(seed);
        for (int i = 0; i < work; i++)
        {
            // The last instructions differ, because a store in front of HLT keeps the bus.
            if (i < work - 3)
            {
                w.R(Op.Nop);
            }
            else if (random.Next(3) == 0)
            {
                w.R(Op.St, Reg.C, Reg.SP);
            }
            else
            {
                w.R(random.Next(2) == 0 ? Op.Add : Op.Ld, Reg.C, Reg.SP);
            }
        }
        w.Halt().To("sleep", Op.Djnz, Cond.AL, Form.I, Reg.FP).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        w.Label("tick").Special(Op.Mfs, Reg.B, SpecialReg.Cyc).R(Op.Stp, Reg.B, Reg.X).I(Op.In, Reg.B, Reg.A, 18).R(Op.Stp, Reg.B, Reg.X);
        w.Special(Op.Mfs, Reg.B, SpecialReg.Epc).R(Op.Stp, Reg.B, Reg.X);
        Out(w, 9, 1);
        w.R(Op.Reti);
        w.At(Vectors - 90).To("tick", Op.Jmp, Cond.AL, Form.L);
        w.Finish();
        MemorySystem memory = Finish(image, features, waits, fast, skips: seed % 2 == 0).Memory;
        start = memory.ReadWord(Log);
        return Enumerable.Range(0, Times).Select((int i) => Log + 2 + (6 * i))
            .Select((int at) => new Wake(memory.ReadWord(at), memory.ReadWord(at + 2), memory.ReadWord(at + 4))).ToList();
    }

    private static ProgramWriter Begin(TestMemory image)
    {
        ProgramWriter w = new ProgramWriter(image);
        return w.L(Op.Mov, Reg.SP, Reg.A, 60_000).L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec).Mov(Reg.X, Log).Mov(Reg.C, 1);
    }

    private static void Out(ProgramWriter w, int port, int value)
    {
        w.Mov(Reg.A, value).I(Op.Out, Reg.A, Reg.A, port);
    }

    private static Computer Finish(TestMemory image, int features, int waits, bool fast, bool skips)
    {
        return Finish(image, features, waits, fast, skips, out long[] _);
    }

    private static Computer Finish(TestMemory image, int features, int waits, bool fast, bool skips, out long[] causes)
    {
        Computer computer = new Computer(new ComputerOptions
        {
            Time = new FixedTime(),
            Disk = new TestDisk(10, 5),
            WaitStates = waits,
            Switches = T3.FromPlanes((uint)features, 0),
        });
        Lockstep.Image(image)(computer.Memory);
        if (fast)
        {
            FastEngine engine = new FastEngine(computer);
            Assert.Equal(StopReason.Halted, engine.Run(1_000_000));
            causes = engine.Statistics.CyclesByCause();
        }
        else
        {
            GateEngine engine = new GateEngine(computer, new CpuOptions()) { SkipIdleCycles = skips };
            Assert.Equal(StopReason.Halted, engine.Run(1_000_000));
            Assert.True(engine.Store());
            causes = Enum.GetValues<CycleCause>().Select((CycleCause cause) => engine.Causes[cause]).ToArray();
        }
        return computer;
    }
}
