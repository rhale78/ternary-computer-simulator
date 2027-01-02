using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Cpu;

/// <summary>STOP, STOPPED, taking the state out and putting it back, and the pins that change state from outside.</summary>
public sealed class CpuHandOverTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(CpuBench.AllFeatures, 0)]
    [InlineData(CpuBench.AllFeatures, 3)]
    [InlineData(1, 2)]
    [InlineData(1 + 3 + 9, 1)]
    public void TheStateCanMove_InEveryCycle_AlsoInTrapsAndInHalt(int configuration, int waitStates)
    {
        // A program with a trap, a division, a call, stores, HLT and an interrupt. Hand over in cycle 0, then in cycle 1 of a new run, ...
        for (int moment = 0; ; moment++)
        {
            CpuBench bench = new CpuBench(TrapAndHaltProgram(), configuration, waitStates);
            bool moved = false;
            for (int cycle = 0; cycle < 3000; cycle++)
            {
                if (cycle == moment)
                {
                    bench.HandOver();
                    moved = true;
                }
                PipelineSnapshot now = bench.Step();
                bench.OfferInterrupt(now.Halted && bench.Interrupts == 0 ? -13 : null);
                if (bench.Finished)
                {
                    break;
                }
            }
            Assert.True(bench.Finished, bench.Trace);
            Assert.Equal((1, 2), (bench.Interrupts, bench.Traps));
            Assert.Equal(1009, bench.Reference.Registers[(int)Reg.E + 4]);
            if (!moved)
            {
                Assert.True(moment > 40);
                return;
            }
        }
    }

    [Fact]
    public void WhileHeld_NothingMoves_AndNoInterruptIsTaken()
    {
        TestMemory memory = new TestMemory();
        ProgramWriter p = new ProgramWriter(memory);
        p.R(Op.Sei, Reg.A, (Reg)1).Halt().Mov(Reg.A, 5);
        p.Finish();
        CpuBench bench = new CpuBench(memory, CpuBench.AllFeatures, 2);
        while (!bench.Step().Halted)
        {
        }
        bench.Drain();
        bench.OfferInterrupt(-10);
        for (int i = 0; i < 30; i++)
        {
            PipelineSnapshot now = bench.Step();
            Assert.True(now.Held && now.Halted);
            Assert.Equal(BusUse.Idle, now.Bus);
        }
        Assert.Equal(0, bench.Interrupts);
        bench.Release();
        bench.Run(5);
        Assert.Equal(1, bench.Interrupts);
    }

    [Fact]
    public void AnInterruptIsNeverTaken_AfterTheInstructionThatSwitchedItOff()
    {
        // Port 10 enables the line, as in the interrupt controller. The request drops as soon as the write arrives.
        foreach (int configuration in CpuProgramTests.Configurations())
        {
            for (int waitStates = 0; waitStates < 3; waitStates++)
            {
                TestMemory memory = new TestMemory();
                ProgramWriter p = new ProgramWriter(memory);
                p.Mov(Reg.SP, 5000).Mov(Reg.B, 1).Mov(Reg.C, 0).R(Op.Sei, Reg.A, (Reg)1);
                for (int i = 0; i < 4; i++)
                {
                    p.I(Op.Out, Reg.B, Reg.A, 10);
                    for (int k = 0; k < i; k++)
                    {
                        p.I(Op.Add, Reg.D, Reg.D, 1);
                    }
                    p.I(Op.Out, Reg.C, Reg.A, 10).I(Op.Add, Reg.D, Reg.D, 1).I(Op.Add, Reg.D, Reg.D, 1).I(Op.Add, Reg.D, Reg.D, 1);
                }
                p.R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
                p.At(-90).I(Op.Out, Reg.C, Reg.A, 10).R(Op.Reti);
                p.Finish();
                CpuBench bench = new CpuBench(memory, configuration, waitStates);
                for (int cycle = 0; ; cycle++)
                {
                    Assert.True(cycle < 2000);
                    bool requested = memory.Writes.Count > 0 && memory.Writes[^1].Value == 1;
                    bench.OfferInterrupt(requested ? -10 : null);
                    int before = bench.Interrupts;
                    PipelineSnapshot now = bench.Step();
                    Assert.True(bench.Interrupts == before || requested, "An interrupt was taken although the program had switched it off.");
                    if (now.Halted)
                    {
                        break;
                    }
                }
                Assert.InRange(bench.Interrupts, 1, 4);
            }
        }
    }

    [Fact]
    public void TheFlushPin_MakesLoadsSeeWhatADeviceWroteToMemory()
    {
        TestMemory memory = new TestMemory();
        memory[1000] = 11;
        ProgramWriter p = new ProgramWriter(memory);
        p.Mov(Reg.X, 1000).R(Op.Sei, Reg.A, (Reg)1).R(Op.Ld, Reg.A, Reg.X).Halt().R(Op.Ld, Reg.B, Reg.X).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        p.At(-90).R(Op.Reti);
        p.Finish();
        CpuBench bench = new CpuBench(memory, CpuBench.AllFeatures, 2);
        while (!bench.Step().Halted)
        {
        }
        bench.Run(5);
        memory[1000] = 22;
        bench.ReferenceMemory[1000] = 22;
        bench.Simulator.Set("CFLUSH", 1);
        bench.Step();
        bench.Simulator.Set("CFLUSH", -1);
        bench.OfferInterrupt(-10);
        while (bench.Interrupts == 0)
        {
            bench.Step();
        }
        bench.OfferInterrupt(null);
        bench.RunToHalt();
        Assert.Equal(22, bench.Reference.Registers[(int)Reg.B + 4]);
    }

    [Fact]
    public void AReset_ForgetsWhatTheCachesHeld()
    {
        // RAM keeps its contents through a reset, but it may have been changed since the caches read it.
        TestMemory memory = new TestMemory();
        ProgramWriter p = new ProgramWriter(memory);
        p.Mov(Reg.X, 1000).R(Op.Ld, Reg.B, Reg.X).MovAddress(Reg.E, "main").R(Op.Jmp, Reg.E);
        p.At(300).Label("main").Mov(Reg.A, 111).Halt();
        p.Finish();
        CpuBench bench = new CpuBench(memory, CpuBench.AllFeatures, 1);
        bench.RunToHalt();
        memory[301] = 222;
        memory[1000] = 333;
        bench.PressReset(CpuBench.AllFeatures);
        bench.RunToHalt();
        Assert.Equal((222, 333), (bench.Reference.Registers[4], bench.Reference.Registers[5]));
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(CpuBench.AllFeatures, 0)]
    [InlineData(CpuBench.AllFeatures, 3)]
    public void AReset_WorksInEveryCycle(int configuration, int waitStates)
    {
        for (int moment = 0; moment < 160; moment++)
        {
            CpuBench bench = new CpuBench(TrapAndHaltProgram(), configuration, waitStates);
            for (int cycle = 0; cycle < moment; cycle++)
            {
                bench.OfferInterrupt(bench.Step().Halted ? -13 : null);
            }
            bench.PressReset(CpuBench.AllFeatures - configuration);
            bench.OfferInterrupt(null);
            int before = bench.Interrupts;
            for (int cycle = 0; cycle < 3000 && !bench.Finished; cycle++)
            {
                PipelineSnapshot now = bench.Step();
                bench.OfferInterrupt(now.Halted && bench.Interrupts == before ? -13 : null);
            }
            Assert.True(bench.Finished, bench.Trace);
            Assert.Equal(1009, bench.Reference.Registers[(int)Reg.E + 4]);
        }
    }

    private static TestMemory TrapAndHaltProgram()
    {
        const int vectors = -300_105; // a multiple of 729 as IVEC demands, away from everything else
        int vectorBase = vectors - (vectors % 729);
        TestMemory memory = new TestMemory();
        ProgramWriter p = new ProgramWriter(memory);
        p.Mov(Reg.SP, 5000).Mov(Reg.A, vectorBase).Special(Op.Mts, Reg.A, SpecialReg.Ivec).R(Op.Sei, Reg.A, (Reg)1).Mov(Reg.E, 0).Mov(Reg.X, 1000);
        p.I(Op.Int, Reg.A, Reg.A, 5).To("routine", Op.Call).L(Op.Div, Reg.A, Reg.X, 7).R(Op.Stp, Reg.A, Reg.X).R(Op.Ldm, Reg.B, Reg.X).I(Op.Int, Reg.A, Reg.A, 5);
        p.Halt().I(Op.Add, Reg.E, Reg.E, 1).R(Op.Add, Reg.E, Reg.X).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        p.Label("routine").I(Op.Add, Reg.E, Reg.E, 1).R(Op.Ret);
        p.Label("handler").I(Op.Add, Reg.E, Reg.E, 2).R(Op.Reti);
        p.Label("wake").I(Op.Add, Reg.E, Reg.E, 3).R(Op.Reti);
        p.At(vectorBase + 45).To("handler", Op.Jmp, Cond.AL, Form.L).At(vectorBase - 117).To("wake", Op.Jmp, Cond.AL, Form.L);
        p.Finish();
        return memory;
    }
}
