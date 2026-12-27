using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>A step back takes the counters along: work that is done again must not count twice.</summary>
public sealed class StepBackStatisticsTests
{
    [Theory]
    [InlineData(121, true)]
    [InlineData(0, true)]
    [InlineData(13, true)]
    [InlineData(121, false)]
    public void Every_counter_goes_back_and_comes_again(int cfg, bool exact)
    {
        Computer computer = Asm.NewComputer(cfg);
        Write(computer);
        FastEngine engine = new(computer) { ExactTiming = exact };
        // Counters from before the recording must survive it.
        engine.Run(500);
        engine.Recording = true;
        List<string> seen = [];
        for (int i = 0; i < 400; i++)
        {
            seen.Add(Describe(engine));
            engine.Step();
        }
        string last = Describe(engine);
        for (int i = seen.Count - 1; i >= 0; i--)
        {
            Assert.True(engine.StepBack());
            Assert.Equal(seen[i], Describe(engine));
        }
        for (int i = 0; i < 400; i++)
        {
            engine.Step();
        }
        EngineStatistics statistics = engine.Statistics;
        Assert.Equal(statistics.Cycles, statistics.CyclesByCause().Sum());
        Assert.Equal(computer.Cpu.Cycles, statistics.Cycles);
        Assert.Equal(computer.Cpu.Instructions, statistics.Instructions);
        Assert.Contains(" DJNZ ", last.ToUpperInvariant());
    }

    /// <summary>Within one long run the counters must also be right before every single instruction.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Steps_go_back_into_the_middle_of_a_run(bool exact)
    {
        Computer computer = Asm.NewComputer(121);
        Write(computer);
        FastEngine engine = new(computer) { ExactTiming = exact, Recording = true };
        engine.Run(3000);
        for (int i = 0; i < 100; i++)
        {
            Assert.True(engine.StepBack());
            Assert.Equal(engine.Statistics.Cycles, engine.Statistics.CyclesByCause().Sum());
            Assert.Equal(computer.Cpu.Cycles, engine.Statistics.Cycles);
        }
    }

    [Fact]
    public void Steps_from_before_the_counters_were_cleared_leave_them_at_zero()
    {
        Computer computer = Asm.NewComputer(121);
        Write(computer);
        FastEngine engine = new(computer) { Recording = true };
        for (int i = 0; i < 50; i++)
        {
            engine.Step();
        }
        engine.ClearStatistics();
        string empty = Describe(engine);
        for (int i = 0; i < 10; i++)
        {
            engine.Step();
        }
        for (int i = 0; i < 30; i++)
        {
            Assert.True(engine.StepBack());
        }
        Assert.Equal(empty, Describe(engine));
    }

    private static void Write(Computer computer)
    {
        Asm asm = new(computer.Memory, 1000);
        asm.L(Op.Mov, Asm.SP, 0, 5000).L(Op.Mov, Asm.X, 0, 3000).I(Op.Mov, Asm.E, 0, 7);
        int loop = asm.Here;
        asm.I(Op.Ld, Asm.B, Asm.X, 0).R(Op.Add, Asm.A, Asm.B).I(Op.Mul, Asm.A, Asm.A, 5).I(Op.St, Asm.A, Asm.X, 0);
        asm.R(Op.Stm, Asm.A, Asm.SP).R(Op.Ldp, Asm.C, Asm.SP).I(Op.In, Asm.D, 0, 18).I(Op.Add, Asm.X, Asm.X, 81);
        asm.Jump(Op.Djnz, Cond.AL, loop, Asm.E);
        asm.Jump(Op.Jmp, Cond.AL, 1000);
    }

    private static string Describe(FastEngine engine)
    {
        EngineStatistics s = engine.Statistics;
        return $"{s.Instructions} {s.Cycles} branches {s.ConditionalBranches} {s.TakenBranches} {s.Jumps} {s.Mispredicted} stalls {s.LoadUseStalls} "
            + $"caches {s.InstructionCacheHits} {s.InstructionCacheMisses} {s.DataCacheHits} {s.DataCacheMisses} memory {s.MemoryReads} {s.MemoryWrites} "
            + $"interrupts {s.Interrupts} {s.Traps} causes {string.Join(' ', s.CyclesByCause())} "
            + string.Join(' ', s.InstructionMix().OrderBy((KeyValuePair<Op, long> p) => p.Key).Select((KeyValuePair<Op, long> p) => $"{p.Key} {p.Value}"));
    }
}
