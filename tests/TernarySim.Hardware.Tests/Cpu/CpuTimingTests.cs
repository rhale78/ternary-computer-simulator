using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Cpu;

/// <summary>The costs promised in the timing table of docs/spec/05-circuits.md, measured as cycles per loop iteration.</summary>
public sealed class CpuTimingTests
{
    private const int Pipe = 1;
    private const int Forward = 3;
    private const int Predict = 9;
    private const int InstructionCache = 27;
    private const int DataCache = 81;
    private const int All = CpuBench.AllFeatures;

    [Theory]
    [InlineData(All, 5)] // four instructions and one empty slot behind the predicted jump
    [InlineData(All - Predict, 6)] // two empty slots without prediction
    [InlineData(All - Pipe, 20)] // five cycles each, one after the other
    [InlineData(All - InstructionCache, 15)] // every fetch is a bus transaction of 1 + 2 cycles, one of them for nothing
    public void ALoopOfNops(int configuration, int expected)
    {
        Assert.Equal(expected, CyclesPerIteration(configuration, (ProgramWriter p) => p.R(Op.Nop).R(Op.Nop).R(Op.Nop)));
    }

    [Theory]
    [InlineData(All, 1)]
    [InlineData(All - Forward, 5)] // each of the two dependent additions waits two cycles
    public void DependentAdditions_CostNothingExtraWithForwarding(int configuration, int expected)
    {
        int plain = CyclesPerIteration(configuration, (ProgramWriter p) => p.R(Op.Add, Reg.A, Reg.B).R(Op.Add, Reg.C, Reg.B));
        int dependent = CyclesPerIteration(configuration, (ProgramWriter p) => p.R(Op.Add, Reg.A, Reg.B).R(Op.Add, Reg.C, Reg.A).R(Op.Add, Reg.C, Reg.C));
        Assert.Equal(expected, dependent - plain);
    }

    [Fact]
    public void ALoadFollowedByItsUse_CostsOneSlot()
    {
        int apart = CyclesPerIteration(All, (ProgramWriter p) => p.R(Op.Ld, Reg.A, Reg.X).R(Op.Nop).R(Op.Add, Reg.C, Reg.A));
        int together = CyclesPerIteration(All, (ProgramWriter p) => p.R(Op.Ld, Reg.A, Reg.X).R(Op.Add, Reg.C, Reg.A).R(Op.Nop));
        Assert.Equal(1, together - apart);
    }

    [Fact]
    public void ALoad_WaitsForTheBusOnlyWithoutTheCache()
    {
        int cached = CyclesPerIteration(All, (ProgramWriter p) => p.R(Op.Ld, Reg.A, Reg.X).R(Op.Nop));
        int uncached = CyclesPerIteration(All - DataCache, (ProgramWriter p) => p.R(Op.Ld, Reg.A, Reg.X).R(Op.Nop));
        Assert.Equal((4, 6), (cached, uncached));
    }

    [Fact]
    public void ACallAndItsReturn_CostOneAndThreeSlots()
    {
        Assert.Equal(4 + 1 + 3 + 1, CyclesPerIteration(All, (ProgramWriter p) => p.To("routine", Op.Call).R(Op.Nop)) - StoreCost);
    }

    [Fact]
    public void AMultiplication_StaysInExecuteForTwentyCycles()
    {
        int nop = CyclesPerIteration(All, (ProgramWriter p) => p.R(Op.Nop));
        int product = CyclesPerIteration(All, (ProgramWriter p) => p.R(Op.Mul, Reg.A, Reg.B));
        Assert.Equal(19, product - nop);
    }

    [Fact]
    public void AMultiplicationBehindAStore_StartsWhenTheStoreIsDone()
    {
        int nop = CyclesPerIteration(All, (ProgramWriter p) => p.R(Op.Nop).R(Op.Nop));
        int both = CyclesPerIteration(All, (ProgramWriter p) => p.R(Op.St, Reg.A, Reg.X).R(Op.Mul, Reg.A, Reg.B));
        Assert.Equal(StoreCost + 19, both - nop);
    }

    /// <summary>A store goes through to the bus, which takes two cycles longer than an ordinary instruction. CALL stores its return address.</summary>
    private const int StoreCost = 2;

    private static int CyclesPerIteration(int configuration, Action<ProgramWriter> body)
    {
        return (Measure(configuration, body, 30) - Measure(configuration, body, 20)) / 10;
    }

    private static int Measure(int configuration, Action<ProgramWriter> body, int iterations)
    {
        TestMemory memory = new TestMemory();
        ProgramWriter p = new ProgramWriter(memory);
        p.Mov(Reg.SP, 5000).Mov(Reg.X, 1000).Mov(Reg.D, iterations).Label("loop");
        body(p);
        p.To("loop", Op.Djnz, Cond.AL, Form.I, Reg.D).Halt().Label("routine").R(Op.Ret);
        p.Finish();
        CpuBench bench = new CpuBench(memory, configuration, 2);
        bench.RunToHalt();
        return (int)bench.Counters.Cycles;
    }
}
