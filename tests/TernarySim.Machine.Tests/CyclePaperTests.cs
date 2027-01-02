using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>Loops whose cost was worked out on paper from docs/hardware/processor.md, cycle by cycle, before the engine was asked.</summary>
public sealed class CyclePaperTests
{
    private const int Pipe = 1;
    private const int Forward = 3;
    private const int Predict = 9;
    private const int Icache = 27;
    private const int Dcache = 81;
    private const int All = Computer.AllFeatures;
    private const int Waits = 2;

    public static TheoryData<string, int, string> Paper => new()
    {
        // Each ADD waits until the one before has reached Writeback. The first one is far enough behind the last of the round before.
        { "chain", Pipe + Predict + Icache, "Work 5, NoForwarding 6, Branch 1" },
        { "chain", All, "Work 5, Branch 1" },
        { "chain", Pipe + Forward + Icache + Dcache, "Work 5, Branch 2" },
        // One at a time: 5 stages each, and 2 more cycles for a fetch over the bus.
        { "chain", 0, "Work 5, OneAtATime 20, Instructions 10" },
        { "chain", Icache, "Work 5, OneAtATime 20" },
        // Without a cache the wrong fetch behind the jump cannot be called back: 3 cycles.
        { "chain", Pipe + Forward + Predict, "Work 5, Instructions 10, Branch 3" },
        { "load and use", All, "Work 4, LoadUse 1, Branch 1" },
        { "load, then use", All, "Work 4, Branch 1" },
        { "divide", All, "Work 2, MulDiv 19, Branch 1" },
        { "divide", 0, "Work 2, OneAtATime 8, Instructions 4, MulDiv 19" },
        { "nothing", Pipe + Forward + Icache, "Work 2, Branch 2" },
        // The store wants the bus while a fetch has it, then has it for 3 cycles, and in the last of them Fetch waits.
        { "store", Pipe + Forward + Predict, "Work 6, Instructions 12, Data 2, Bus 1, Branch 3" },
        { "store", All, "Work 6, Data 2, Branch 1" },
        // During the first cycle in which the store waits, the next LD still slips into Decode, which the jump has left empty.
        { "copy", Pipe + Forward + Predict + Icache, "Work 3, LoadUse 1, Data 3, Branch 1" },
        { "copy", All, "Work 3, LoadUse 1, Data 1, Branch 1" },
        // CALL 1 slot, RET 3, DJNZ 1; the return address goes to memory and comes back out of the cache.
        { "call", All, "Work 4, Data 2, Branch 5" },
        // Three trytes per instruction and exactly twice the size of the small cache, so everything is always thrown out before it is needed again.
        { "too large", All, "Work 487, Instructions 974, Branch 3" },
    };

    [Theory]
    [MemberData(nameof(Paper))]
    public void ALoop_CostsWhatPaperSays(string name, int cfg, string expected)
    {
        long[] few = Run(name, cfg, 40);
        long[] many = Run(name, cfg, 140);
        List<string> parts = [];
        foreach (CycleCause cause in Enum.GetValues<CycleCause>())
        {
            long more = many[(int)cause] - few[(int)cause];
            if (more != 0)
            {
                parts.Add($"{cause} {more / 100.0}");
            }
        }
        string[] wanted = expected.Split(", ");
        Assert.True(wanted.Order().SequenceEqual(parts.Order()), $"{name} with {cfg}: {string.Join(", ", parts)} instead of {expected}");
    }

    /// <summary>A forward branch that is taken every second time, beginning with the first, is always guessed wrong by a counter of one trit.</summary>
    [Fact]
    public void ABranchThatIsNeverGuessedRight()
    {
        long[] few = Run("never right", All, 40, out EngineStatistics one);
        long[] many = Run("never right", All, 140, out EngineStatistics two);
        // In two rounds: NEG, CMP and the branch twice, NOP once, DJNZ twice. Two wrong guesses of 2 cycles, two right ones of 1.
        Assert.Equal(9 * 50, many[(int)CycleCause.Work] - few[(int)CycleCause.Work]);
        Assert.Equal(6 * 50, many[(int)CycleCause.Branch] - few[(int)CycleCause.Branch]);
        Assert.Equal(15 * 50, many.Sum() - few.Sum());
        Assert.Equal(100, two.Mispredicted - one.Mispredicted);
        Assert.Equal(200, two.ConditionalBranches - one.ConditionalBranches);
        Assert.Equal(150, two.TakenBranches - one.TakenBranches);
    }

    private static long[] Run(string name, int cfg, int rounds)
    {
        return Run(name, cfg, rounds, out EngineStatistics _);
    }

    private static long[] Run(string name, int cfg, int rounds, out EngineStatistics statistics)
    {
        const int start = 1000;
        Computer computer = Asm.NewComputer(cfg, Waits);
        computer.LargeCache = name != "too large";
        computer.Cpu.Registers[Asm.E + 4] = rounds;
        computer.Cpu.Registers[Asm.X + 4] = 3000;
        computer.Cpu.Registers[Asm.Y + 4] = 6100;
        computer.Cpu.Registers[Asm.C + 4] = 3;
        computer.Cpu.Registers[Asm.A + 4] = -1;
        Asm asm = new(computer.Memory, start);
        int end = 0;
        switch (name)
        {
            case "chain":
                asm.R(Op.Add, Asm.A, Asm.A).R(Op.Add, Asm.A, Asm.A).R(Op.Add, Asm.A, Asm.A).R(Op.Add, Asm.A, Asm.A);
                break;
            case "load and use":
                asm.I(Op.Ld, Asm.B, Asm.X, 0).R(Op.Add, Asm.A, Asm.B).R(Op.Nop);
                break;
            case "load, then use":
                asm.I(Op.Ld, Asm.B, Asm.X, 0).R(Op.Nop).R(Op.Add, Asm.A, Asm.B);
                break;
            case "divide":
                asm.R(Op.Div, Asm.B, Asm.C);
                break;
            case "nothing":
                asm.R(Op.Nop);
                break;
            case "store":
                asm.I(Op.St, Asm.B, Asm.X, 0).R(Op.Nop).R(Op.Nop).R(Op.Nop).R(Op.Nop);
                break;
            case "copy":
                asm.I(Op.Ld, Asm.B, Asm.X, 0).I(Op.St, Asm.B, Asm.Y, 0);
                break;
            case "call":
                asm.Jump(Op.Call, Cond.AL, 1100);
                new Asm(computer.Memory, 1100).R(Op.Nop).R(Op.Ret);
                break;
            case "too large":
                for (int i = 0; i < 486; i++)
                {
                    asm.L(Op.Add, Asm.A, Asm.B, 100_000);
                }
                break;
            case "never right":
                asm.R(Op.Neg, Asm.A).I(Op.Cmp, 0, Asm.A, 0);
                end = asm.Here + 3;
                asm.Jump(Op.Jmp, Cond.GT, end).R(Op.Nop);
                break;
        }
        asm.Jump(Op.Djnz, Cond.AL, start, Asm.E).R(Op.Hlt);
        FastEngine engine = new(computer);
        Assert.Equal(StopReason.Halted, engine.Run(10_000_000));
        statistics = engine.Statistics;
        long[] causes = statistics.CyclesByCause();
        Assert.Equal(computer.Cpu.Cycles, causes.Sum());
        return causes;
    }
}
