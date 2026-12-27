using TernarySim.Hardware.Cpu;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Cpu;

/// <summary>A refused access takes its trap from the Memory stage. Whatever has reached Execute by then must leave no trace.</summary>
public sealed class PageFaultTests
{
    private const int Vectors = -299_619;           // a multiple of 729, as IVEC demands

    [Theory]
    [InlineData(0, 0)]
    [InlineData(CpuBench.AllFeatures, 0)]
    [InlineData(CpuBench.AllFeatures, 3)]
    [InlineData(1, 1)]
    public void APageFault_WinsOverWhateverIsInExecute(int configuration, int waitStates)
    {
        HashSet<string> seen = [];
        for (int moment = 0; moment < 260; moment++)
        {
            CpuBench bench = new CpuBench(Program(), configuration, waitStates);
            for (int cycle = 0; cycle < 6000 && !bench.Finished; cycle++)
            {
                PipelineSnapshot now = bench.Step();
                if (now.PageFault && now.Execute.Valid)
                {
                    seen.Add(now.Execute.Interrupt ? "interrupt" : now.Execute.Instruction.Op.ToString());
                }
                bench.OfferInterrupt(cycle >= moment && bench.Interrupts == 0 ? -13 : null);
            }
            Assert.True(bench.Finished, bench.Trace);
            Assert.Equal((21, 77, 1), (bench.Reference.Registers[(int)Reg.C + 4], bench.Reference.Registers[(int)Reg.D + 4], bench.Reference.Registers[(int)Reg.E + 4]));
        }
        if ((configuration & 1) != 0)
        {
            // With three wait states the next instruction is still being fetched when the access is refused, and only an interrupt before it gives it time.
            string[] expected = waitStates < 3 ? ["interrupt", "Mul", "Add", "Int"] : ["Add", "Int"];
            Assert.Superset(expected.ToHashSet(), seen);
        }
    }

    /// <summary>
    /// An ordinary program with an empty guard: a store in front of a multiplication, a load in front of an addition to E, and a store in front of the
    /// system call that ends it. Each of the three is refused once.
    /// </summary>
    private static TestMemory Program()
    {
        TestMemory memory = new TestMemory();
        memory[8000] = 77;
        ProgramWriter p = new ProgramWriter(memory);
        p.Mov(Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec).Mov(Reg.E, 0).Mov(Reg.C, 7).Mov(Reg.B, 3);
        p.Special(Op.Mfs, Reg.A, SpecialReg.Cfg).I(Op.Add, Reg.A, Reg.A, 243).Special(Op.Mts, Reg.A, SpecialReg.Cfg);
        p.Mov(Reg.A, 27 + 9).Special(Op.Mts, Reg.A, SpecialReg.Flags);
        p.Mov(Reg.X, 5000).R(Op.St, Reg.B, Reg.X).R(Op.Mul, Reg.C, Reg.B);
        p.Mov(Reg.X, 8000).R(Op.Ld, Reg.D, Reg.X).I(Op.Add, Reg.E, Reg.E, 1);
        p.Mov(Reg.X, 12_000).R(Op.St, Reg.C, Reg.X).I(Op.Int, Reg.A, Reg.A, 5);
        // -4: lets the page in for reading and writing, and has the access tried again.
        p.At(Vectors - 36).To("missing", Op.Jmp, Cond.AL, Form.L);
        p.At(Vectors - 117).R(Op.Reti);
        p.At(Vectors + 45).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        p.At(Vectors + 400).Label("missing").Special(Op.Mts, Reg.A, SpecialReg.Scr0).Special(Op.Mfs, Reg.A, SpecialReg.Cause).I(Op.Add, Reg.A, Reg.A, 5);
        p.Special(Op.Mts, Reg.A, SpecialReg.Cause).Special(Op.Mfs, Reg.A, SpecialReg.Scr0).R(Op.Reti);
        p.Finish();
        return memory;
    }
}
