using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>Every cycle has exactly one cause, and it is the one that somebody who watches the pipeline would name.</summary>
public sealed partial class TimingTests
{
    private static readonly CycleCause[] AllCauses = Enum.GetValues<CycleCause>();

    [Fact]
    public void Causes_MatchTheGateLevelControlRules()
    {
        Random random = new(2024);
        List<string> wrong = [];
        long[] seen = new long[AllCauses.Length];
        for (int round = 0; round < 400; round++)
        {
            int cfg = RandomSwitches(random);
            int waits = random.Next(0, 5);
            Computer computer = Asm.NewComputer(cfg, waits);
            FastEngine engine = new(computer);
            engine.Timing.AlwaysFully = round % 2 == 0;
            WriteProgram(new Random(random.Next()), computer);
            List<Executed> trace = [];
            long[] before = [];
            // At the end of a CFG write the engine has already gone on to the next fetch.
            while (trace.Count < 600 || trace[^1].Instruction.Op == Op.Mts)
            {
                before = engine.Statistics.CyclesByCause();
                trace.Add(Next(computer, engine));
            }
            long[] counted = engine.Statistics.CyclesByCause();
            Assert.Equal(computer.Cpu.Cycles, counted.Sum());
            if (T3.GetTrit(cfg, 0) <= 0)
            {
                // The oracle stops when the last instruction leaves Fetch.
                foreach (CycleCause cause in new[] { CycleCause.OneAtATime, CycleCause.MulDiv, CycleCause.Data })
                {
                    counted[(int)cause] = before[(int)cause];
                }
            }
            PipelineOracle oracle = new(cfg, waits, computer.Memory);
            oracle.Run(trace);
            long[] expected = AllCauses.Select((CycleCause cause) => oracle.Ledger[cause]).ToArray();
            for (int i = 0; i < seen.Length; i++)
            {
                seen[i] += expected[i];
            }
            if (!expected.SequenceEqual(counted))
            {
                wrong.Add($"round {round} cfg {T3.ToTernary(cfg, 5)} waits {waits} fully {round % 2 == 0}: "
                    + string.Join(", ", AllCauses.Where((CycleCause c) => expected[(int)c] != counted[(int)c]).Select((CycleCause c) => $"{c} {counted[(int)c]} instead of {expected[(int)c]}")));
            }
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} rounds differ\n{string.Join('\n', wrong.Take(12))}");
        foreach (CycleCause cause in AllCauses.Where((CycleCause c) => c is not (CycleCause.Asleep or CycleCause.Lent)))
        {
            Assert.True(seen[(int)cause] > 100, $"{cause} hardly ever happened: {seen[(int)cause]} cycles.");
        }
    }

    [Fact]
    public void Causes_AddUpToTheCycles_InEveryConfigurationAndLoop()
    {
        Random random = new(7);
        for (int round = 0; round < 200; round++)
        {
            int cfg = RandomSwitches(random);
            int waits = round % 8 == 7 ? random.Next(5, 130) : random.Next(0, 9);
            Computer quick = Asm.NewComputer(cfg, waits);
            Computer full = Asm.NewComputer(cfg, waits);
            FastEngine quickEngine = new(quick) { ExactTiming = round % 10 != 9 };
            FastEngine fullEngine = new(full);
            fullEngine.Timing.AlwaysFully = true;
            int seed = random.Next();
            foreach (Computer computer in new[] { quick, full })
            {
                WriteProgram(new Random(seed), computer);
            }
            for (int i = 0; i < 40; i++)
            {
                quickEngine.Run(random.Next(3) == 0 ? 1 : random.Next(1, 2000));
                EngineStatistics statistics = quickEngine.Statistics;
                long[] causes = statistics.CyclesByCause();
                string where = $"round {round} cfg {cfg} waits {waits} slice {i}: {string.Join(' ', causes)}";
                Assert.True(statistics.Cycles == causes.Sum(), $"{where} is not {statistics.Cycles}");
                Assert.True(statistics.Instructions == causes[(int)CycleCause.Work], $"{where}: {statistics.Instructions} instructions");
                Assert.True(causes.All((long c) => c >= 0), where);
                if (quickEngine.ExactTiming)
                {
                    fullEngine.Run(quick.Cpu.Cycles - full.Cpu.Cycles);
                    Assert.True(causes.SequenceEqual(fullEngine.Statistics.CyclesByCause()), $"{where} but fully {string.Join(' ', fullEngine.Statistics.CyclesByCause())}");
                }
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(121)]
    public void Sleep_AndInterrupts_HaveTheirOwnCauses(int cfg)
    {
        Computer computer = Asm.NewComputer(cfg, 2);
        FastEngine engine = new(computer);
        computer.Cpu.Ivec = Vectors;
        new Asm(computer.Memory, Vectors - 90).R(Op.Mov, Asm.A, Asm.B).I(Op.Mov, Asm.B, 0, 1).I(Op.Out, Asm.B, 0, InterruptController.Base).R(Op.Reti);
        Asm asm = new(computer.Memory, 1000);
        asm.R(Op.Sei, 0, 1).R(Op.Hlt).Jump(Op.Jmp, Cond.AL, 1001);
        computer.WritePort(InterruptController.Base + 1, 1);
        computer.WritePort(19, 500);
        computer.WritePort(20, 1);
        engine.Run(50_000);
        long[] causes = engine.Statistics.CyclesByCause();
        Assert.Equal(engine.Statistics.Cycles, causes.Sum());
        Assert.Equal(engine.Statistics.Instructions, causes[(int)CycleCause.Work]);
        Assert.True(engine.Statistics.Interrupts > 90);
        Assert.True(causes[(int)CycleCause.Asleep] > 40_000);
        Assert.True(causes[(int)CycleCause.Trap] >= engine.Statistics.Interrupts);
        engine.ClearStatistics();
        Assert.Equal(0, engine.Statistics.CyclesByCause().Sum());
    }

    /// <summary>Whatever is done to the machine from outside between two runs, no cycle is lost or counted twice.</summary>
    [Fact]
    public void Causes_AddUp_WhenSomebodyInterferes()
    {
        Random random = new(99);
        int interrupts = 0;
        for (int round = 0; round < 60; round++)
        {
            Computer computer = Asm.NewComputer(RandomSwitches(random), random.Next(0, 6));
            FastEngine engine = new(computer);
            WriteProgram(new Random(random.Next()), computer);
            byte[] saved = Snapshot.Save(computer);
            List<string> done = [];
            for (int i = 0; i < 120; i++)
            {
                int what = random.Next(13);
                done.Add(what.ToString());
                switch (what)
                {
                    case 0 when random.Next(3) == 0:
                        computer.LargeCache = !computer.LargeCache;
                        break;
                    case 0:
                        computer.WaitStates = random.Next(0, 9);
                        break;
                    case 1:
                        computer.Cpu.Cfg = RandomSwitches(random);
                        break;
                    case 2:
                        engine.ExactTiming = !engine.ExactTiming;
                        break;
                    case 3:
                        engine.Recording = !engine.Recording;
                        break;
                    case 4:
                        for (int back = random.Next(1, 30); back > 0 && engine.StepBack(); back--)
                        {
                        }
                        break;
                    case 5:
                        engine.CountAddresses = !engine.CountAddresses;
                        break;
                    case 6:
                        Snapshot.Restore(computer, saved);
                        break;
                    case 7:
                        saved = Snapshot.Save(computer);
                        break;
                    case 8:
                        // Somebody else, the circuits perhaps, has run the machine meanwhile.
                        computer.Cpu.Cycles += random.Next(1, 100);
                        break;
                    case 9:
                        engine.ClearStatistics();
                        break;
                    case 10:
                        computer.Cpu.Ivec = Vectors;
                        computer.Cpu.I = 1;
                        computer.WritePort(InterruptController.Base + 1, 3);
                        computer.Keyboard.Press(65, 'a');
                        break;
                }
                engine.Run(random.Next(3) == 0 ? 1 : random.Next(1, 3000));
                EngineStatistics statistics = engine.Statistics;
                long[] causes = statistics.CyclesByCause();
                string where = $"round {round} after {string.Join(' ', done)}: {string.Join(' ', causes)}";
                Assert.True(statistics.Cycles == causes.Sum(), $"{where} is not {statistics.Cycles}");
                Assert.True(statistics.Instructions == causes[(int)CycleCause.Work], $"{where}: {statistics.Instructions} instructions");
                Assert.True(causes.All((long c) => c >= 0), where);
                Assert.True(statistics.TakenBranches <= statistics.ConditionalBranches, where);
                interrupts += (int)Math.Min(statistics.Interrupts, 1);
            }
        }
        Assert.True(interrupts > 100);
    }

    private static int RandomSwitches(Random random)
    {
        int cfg = 0;
        for (int i = 0; i < 5; i++)
        {
            cfg += random.Next(4) > 0 ? T3.Pow3(i) : 0;
        }
        return cfg;
    }
}
