using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Cpu;

/// <summary>
/// HOLD asks for the bus and HLDA gives it. The program goes on from the caches meanwhile. Until 2026-12-31 the pipeline was emptied first, and the
/// processor stood still.
/// </summary>
public sealed class BusLendingTests
{
    private static int Count(CpuBench bench, int cycles, string pin)
    {
        int count = 0;
        for (int i = 0; i < cycles; i++)
        {
            bench.Step();
            count += bench.Simulator.Get(pin) > 0 ? 1 : 0;
        }
        return count;
    }

    private static CpuBench Loop(bool large, int waits, Action<ProgramWriter> body)
    {
        TestMemory memory = new TestMemory();
        memory[5000] = 7;
        ProgramWriter p = new ProgramWriter(memory);
        p.Mov(Reg.X, 5000).Mov(Reg.B, 0).Mov(Reg.C, 1).Label("again");
        body(p);
        p.To("again");
        p.Finish();
        CpuBench bench = new CpuBench(memory, CpuBench.AllFeatures, waits, largeCache: large);
        bench.Run(600);
        return bench;
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 2)]
    [InlineData(false, 0)]
    public void A_loop_in_the_caches_notices_nothing(bool large, int waits)
    {
        CpuBench bench = Loop(large, waits, p => p.R(Op.Ld, Reg.D, Reg.X).R(Op.Add, Reg.B, Reg.C).R(Op.Xor, Reg.D, Reg.B));
        int alone = Count(bench, 400, "RETIRE");
        bench.Simulator.Set("HOLD", 1);
        bench.Simulator.Settle();
        Assert.True(bench.Simulator.Get("HLDA") > 0, "Nothing is on the bus, so the answer comes at once.");
        int lent = Count(bench, 400, "RETIRE");
        Assert.InRange(lent, alone - 2, alone + 2);
        bench.Simulator.Set("HOLD", -1);
        bench.Simulator.Settle();
        Assert.True(bench.Simulator.Get("HLDA") < 0);
        Assert.InRange(Count(bench, 400, "RETIRE"), alone - 2, alone + 2);
    }

    [Fact]
    public void A_store_waits_until_the_bus_comes_back()
    {
        CpuBench bench = Loop(false, 2, p => p.R(Op.Add, Reg.B, Reg.C).R(Op.St, Reg.B, Reg.X));
        bench.Simulator.Set("HOLD", 1);
        for (int i = 0; i < 20; i++)
        {
            bench.Step();
        }
        Assert.True(bench.Simulator.Get("HLDA") > 0);
        int before = bench.Memory[5000];
        Assert.Equal(0, Count(bench, 60, "RETIRE"));
        Assert.Equal(before, bench.Memory[5000]);
        bench.Simulator.Set("HOLD", -1);
        Assert.True(Count(bench, 200, "RETIRE") > 30);
        Assert.NotEqual(before, bench.Memory[5000]);
    }

    /// <summary>SWP reads and writes. A chip that came in between could change the place, and a lock would be given twice.</summary>
    [Fact]
    public void Nobody_gets_the_bus_in_the_middle_of_SWP()
    {
        CpuBench bench = Loop(false, 1, p => p.R(Op.Swp, Reg.B, Reg.X));
        Random random = new Random(4);
        int granted = 0;
        int refused = 0;
        for (int i = 0; i < 4000; i++)
        {
            bench.Simulator.Set("HOLD", random.Next(3) == 0 ? 1 : -1);
            bench.Simulator.Settle();
            bool isBetween = bench.Simulator.ReadRegister("cpu/core/memory/half") > 0;
            bool lent = bench.Simulator.Get("HLDA") > 0;
            Assert.False(isBetween && lent, $"cycle {i}");
            granted += lent ? 1 : 0;
            refused += isBetween && bench.Simulator.Get("HOLD") > 0 ? 1 : 0;
            bench.Step();
        }
        Assert.True(granted > 100 && refused > 100, $"{granted} granted, {refused} refused.");
    }

    /// <summary>The debug connector wants everything to stand still. It waits for a chip that has the bus, and then nobody else gets it.</summary>
    [Fact]
    public void STOP_comes_after_a_loan_and_before_the_next_one()
    {
        CpuBench bench = Loop(false, 2, p => p.R(Op.Add, Reg.B, Reg.C));
        bench.Simulator.Set("HOLD", 1);
        bench.Run(10);
        bench.Simulator.Set("STOP", 1);
        Assert.Equal(0, Count(bench, 50, "STOPPED"));
        bench.Simulator.Set("HOLD", -1);
        bench.Step();
        bench.Simulator.Set("HOLD", 1);
        bench.Run(20);
        Assert.True(bench.Simulator.Get("STOPPED") > 0);
        Assert.Equal(0, Count(bench, 50, "HLDA"));
        bench.Simulator.Set("STOP", -1);
        bench.Run(3);
        Assert.True(bench.Simulator.Get("HLDA") > 0);
    }
}
