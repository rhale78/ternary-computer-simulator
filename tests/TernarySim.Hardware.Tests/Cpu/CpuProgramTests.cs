using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Cpu;

/// <summary>Small programs, each aimed at one feature, under every combination of the five switches.</summary>
public sealed class CpuProgramTests
{
    private const int Data = 1000;
    private const int Stack = 5000;

    [Fact]
    public void Results_ReachTheNextInstructions_WhereverTheyAre()
    {
        RunEverywhere((ProgramWriter p) =>
        {
            p.Mov(Reg.A, 5).Mov(Reg.B, 7);
            p.R(Op.Add, Reg.A, Reg.B).R(Op.Add, Reg.A, Reg.A).R(Op.Sub, Reg.B, Reg.A).R(Op.Add, Reg.C, Reg.B);
            p.R(Op.Add, Reg.D, Reg.C).R(Op.Mov, Reg.E, Reg.D).R(Op.Nop).R(Op.Add, Reg.E, Reg.D).R(Op.Nop).R(Op.Nop).R(Op.Add, Reg.E, Reg.D);
            p.Mov(Reg.X, T3.WordMax).I(Op.Add, Reg.X, Reg.X, 1).R(Op.Adc, Reg.X, Reg.X).I(Op.Sbb, Reg.Y, Reg.X, 3).R(Op.Neg, Reg.X, Reg.Y).R(Op.Abs, Reg.FP, Reg.X);
            p.R(Op.Cmp, Reg.A, Reg.B).R(Op.Set, Reg.C, (Reg)(int)Cond.GT).R(Op.Set, Reg.D, (Reg)(int)Cond.LT).R(Op.Add, Reg.C, Reg.D);
        });
    }

    [Fact]
    public void Loads_AreUsedRightAway_AndAutoStepKeepsTheRules()
    {
        RunEverywhere((ProgramWriter p) =>
        {
            p.Mov(Reg.SP, Stack).Mov(Reg.X, Data).Mov(Reg.A, 123456789).I(Op.St, Reg.A, Reg.X, 4);
            p.I(Op.Ld, Reg.B, Reg.X, 4).R(Op.Add, Reg.B, Reg.B).I(Op.Ldt, Reg.C, Reg.X, 4).R(Op.Mov, Reg.D, Reg.C).I(Op.Ldt, Reg.C, Reg.X, 5).R(Op.Sub, Reg.D, Reg.C);
            p.R(Op.Stp, Reg.B, Reg.X).R(Op.Stp, Reg.D, Reg.X).R(Op.Ldm, Reg.E, Reg.X).R(Op.Ldm, Reg.Y, Reg.X).R(Op.Ldp, Reg.X, Reg.X);
            p.Mov(Reg.X, Data).R(Op.Stp, Reg.X, Reg.X).R(Op.Stm, Reg.X, Reg.X).R(Op.Ldm, Reg.X, Reg.X);
            p.R(Op.Stm, Reg.SP, Reg.SP).R(Op.Stm, Reg.A, Reg.SP).R(Op.Ldp, Reg.A, Reg.SP).R(Op.Ldp, Reg.SP, Reg.SP).R(Op.Stm, Reg.A, Reg.SP);
            p.Mov(Reg.Y, Data + 20).R(Op.Sttp, Reg.B, Reg.Y).R(Op.Sttp, Reg.B, Reg.Y).R(Op.Ldtm, Reg.C, Reg.Y).R(Op.Sttm, Reg.C, Reg.Y).R(Op.Ldtp, Reg.D, Reg.Y).R(Op.Add, Reg.D, Reg.Y);
            p.L(Op.Sta, Reg.B, Reg.A, Data + 31).L(Op.Lda, Reg.C, Reg.A, Data + 31).L(Op.Stta, Reg.B, Reg.A, Data + 33).L(Op.Ldta, Reg.E, Reg.A, Data + 33).R(Op.Add, Reg.E, Reg.C);
            p.R(Op.St, Reg.E, Reg.Y).R(Op.Ld, Reg.Y, Reg.Y).R(Op.Ld, Reg.Y, Reg.Y);
        });
    }

    [Fact]
    public void Jumps_FollowEveryCondition()
    {
        RunEverywhere((ProgramWriter p) =>
        {
            p.Mov(Reg.SP, Stack).Mov(Reg.D, 0);
            int number = 0;
            foreach ((int a, int c) in new[] { (1, 2), (2, 2), (3, 2), (T3.WordMax, -5) })
            {
                p.Mov(Reg.A, a).Mov(Reg.B, c);
                for (int cc = -4; cc <= 4; cc++)
                {
                    string over = "over" + number++;
                    p.R(Op.Cmp, Reg.A, Reg.B).To(over, Op.Jmp, (Cond)cc, cc % 2 == 0 ? Form.I : Form.L).I(Op.Add, Reg.D, Reg.D, 1).Label(over).R(Op.Add, Reg.D, Reg.D);
                }
            }
            p.MovAddress(Reg.E, "there").R(Op.Jmp, Reg.E).Mov(Reg.D, 0).Label("there").R(Op.Neg, Reg.D, Reg.D);
        }, 1);
    }

    [Fact]
    public void Calls_PushAndReturn_AndSkippedOnesLeaveTheStackAlone()
    {
        RunEverywhere((ProgramWriter p) =>
        {
            p.Mov(Reg.SP, Stack).Mov(Reg.A, 1);
            p.To("double", Op.Call).To("double", Op.Call, Cond.AL, Form.L).I(Op.Cmp, Reg.A, Reg.A, 4);
            p.To("double", Op.Call, Cond.NE).To("double", Op.Call, Cond.EQ).MovAddress(Reg.C, "double").R(Op.Call, Reg.C).I(Op.Cmp, Reg.A, Reg.A, 0);
            p.To("maybe", Op.Call).R(Op.Mov, Reg.E, Reg.SP).To("end");
            p.Label("double").R(Op.Add, Reg.A, Reg.A).R(Op.Ret);
            p.Label("maybe").R(Op.Ret, Reg.A, (Reg)(int)Cond.LT).R(Op.Mov, Reg.D, Reg.SP).R(Op.Ret, Reg.A, (Reg)(int)Cond.GT).Mov(Reg.A, 0).R(Op.Ret);
            p.Label("end").R(Op.Mov, Reg.B, Reg.SP);
        });
    }

    [Fact]
    public void ACallThroughTheStackPointer_UsesItsValueFromBeforeThePush()
    {
        RunEverywhere((ProgramWriter p) =>
        {
            p.MovAddress(Reg.SP, "target").R(Op.Call, Reg.SP).Halt().Label("target").Mov(Reg.A, 77);
        });
    }

    [Fact]
    public void Loops_WithDjnzAndBr3()
    {
        RunEverywhere((ProgramWriter p) =>
        {
            p.Mov(Reg.A, 6).Mov(Reg.B, 0).Label("loop").R(Op.Add, Reg.B, Reg.A).I(Op.Cmp, Reg.A, Reg.A, 3).Br3("less", "greater").I(Op.Add, Reg.C, Reg.C, 100).To("join");
            p.Label("less").I(Op.Add, Reg.C, Reg.C, -1).To("join").Label("greater").I(Op.Add, Reg.C, Reg.C, 1).Label("join").To("loop", Op.Djnz, Cond.AL, Form.I, Reg.A);
            p.Mov(Reg.D, 4).Label("inner").To("inner", Op.Djnz, Cond.AL, Form.L, Reg.D).R(Op.Mov, Reg.E, Reg.D);
        });
    }

    [Fact]
    public void AnInstructionThatWaitsInExecute_TakesEffectOnce()
    {
        // Behind a store that waits for the bus, ADC sees its own operands for several cycles. The carry it leaves must not come back in.
        RunEverywhere((ProgramWriter p) =>
        {
            p.Mov(Reg.X, Data).Mov(Reg.A, T3.WordMax).I(Op.Add, Reg.A, Reg.A, 1).R(Op.St, Reg.A, Reg.X).R(Op.Adc, Reg.B, Reg.C).R(Op.Set, Reg.D, (Reg)(int)Cond.CS);
            p.Mov(Reg.E, T3.WordMax).R(Op.St, Reg.B, Reg.X).R(Op.Adc, Reg.E, Reg.B).R(Op.St, Reg.E, Reg.X).R(Op.Adc, Reg.C, Reg.C).R(Op.Set, Reg.D, (Reg)(int)Cond.CC);
        });
    }

    [Fact]
    public void AnInterrupt_IsNeverTakenBehindMtsThatMasksIt()
    {
        foreach (int configuration in Configurations())
        {
            for (int moment = 0; moment < 40; moment++)
            {
                TestMemory memory = new TestMemory();
                ProgramWriter p = new ProgramWriter(memory);
                p.Mov(Reg.A, 9).Mov(Reg.B, 0).Special(Op.Mts, Reg.A, SpecialReg.Flags).Special(Op.Mts, Reg.B, SpecialReg.Flags).R(Op.Nop).R(Op.Nop).Halt();
                p.At(-90).Special(Op.Mts, Reg.B, SpecialReg.Efl).R(Op.Reti);
                p.Finish();
                CpuBench bench = new CpuBench(memory, configuration);
                bench.Run(moment);
                bench.OfferInterrupt(-10);
                bench.RunToHalt(); // the bench checks that I is + whenever an interrupt is taken
                Assert.InRange(bench.Interrupts, 0, 1);
            }
        }
    }

    [Fact]
    public void MultiplyAndDivide_HoldThePipeline()
    {
        RunEverywhere((ProgramWriter p) =>
        {
            p.Mov(Reg.X, Data).Mov(Reg.A, 12345).Mov(Reg.B, -678);
            p.R(Op.Mul, Reg.A, Reg.B).R(Op.Add, Reg.A, Reg.B).R(Op.St, Reg.A, Reg.X).R(Op.Ld, Reg.C, Reg.X).R(Op.Div, Reg.C, Reg.B).R(Op.Mod, Reg.A, Reg.C);
            p.L(Op.Mul, Reg.D, Reg.X, 1234567).I(Op.Mulh, Reg.E, Reg.D, 9000).R(Op.Set, Reg.Y, (Reg)(int)Cond.CS);
        }, 1);
    }

    [Fact]
    public void Traps_ReportWhereAndWhy_AndTheHandlerCanReturn()
    {
        RunEverywhere((ProgramWriter p) =>
        {
            // The handler skips the instruction that failed: it reads it and works out its length from the form trit.
            const int vectors = -1594323 + 7290;
            p.Mov(Reg.SP, Stack).Mov(Reg.A, vectors + 100).Special(Op.Mts, Reg.A, SpecialReg.Ivec).Special(Op.Mfs, Reg.B, SpecialReg.Ivec).R(Op.Sei, Reg.A, (Reg)1);
            p.I(Op.Int, Reg.A, Reg.A, 33).Mov(Reg.C, 9).Mov(Reg.D, 0).I(Op.Cmp, Reg.C, Reg.C, 10).R(Op.Div, Reg.C, Reg.D).L(Op.Mod, Reg.C, Reg.C, 0).R(Op.Mov, Reg.E, Reg.C);
            p.Put(new Instruction(Op.Ill, Form.I, 0, 0, 0)).Put(new Instruction((Op)37, Form.L, 1, 1, 7)).Put(new Instruction(Op.Lda, Form.R, 1, 1, 0));
            p.Special(Op.Mfs, Reg.E, SpecialReg.Flags).I(Op.Int, Reg.A, Reg.A, 40).I(Op.Int, Reg.A, Reg.A, 1).To("end");
            p.Label("skip").R(Op.Stm, Reg.A, Reg.SP).R(Op.Stm, Reg.B, Reg.SP).Special(Op.Mfs, Reg.A, SpecialReg.Epc).R(Op.Ldt, Reg.B, Reg.A).I(Op.Shr, Reg.B, Reg.B, 8);
            p.R(Op.Add, Reg.A, Reg.B).I(Op.Add, Reg.A, Reg.A, 2).Special(Op.Mts, Reg.A, SpecialReg.Epc).R(Op.Ldp, Reg.B, Reg.SP).R(Op.Ldp, Reg.A, Reg.SP).R(Op.Reti);
            p.Label("service").Special(Op.Mfs, Reg.Y, SpecialReg.Cause).Special(Op.Mfs, Reg.X, SpecialReg.Efl).R(Op.Reti);
            p.Label("end").Mov(Reg.A, 3);
            int here = p.Here;
            p.Halt();
            p.At(vectors - 18).To("skip", Op.Jmp, Cond.AL, Form.L).At(vectors - 9).To("skip", Op.Jmp, Cond.AL, Form.L);
            foreach (int vector in new[] { 1, 33, 40 })
            {
                p.At(vectors + (9 * vector)).To("service", Op.Jmp, Cond.AL, Form.L);
            }
            p.At(here);
        });
    }

    [Fact]
    public void SpecialRegisters_KeepExactlyTheTritsTheyHave()
    {
        RunEverywhere((ProgramWriter p) =>
        {
            p.Mov(Reg.A, 123456789);
            foreach (SpecialReg special in new[] { SpecialReg.Epc, SpecialReg.Efl, SpecialReg.Ivec, SpecialReg.Scr0, SpecialReg.Scr1, SpecialReg.Cyc, SpecialReg.Cause, SpecialReg.Flags })
            {
                p.Special(Op.Mts, Reg.A, special).Special(Op.Mfs, Reg.B, special).R(Op.Add, Reg.C, Reg.B).L(Op.Add, Reg.A, Reg.A, 987654);
            }
            p.R(Op.Sei, Reg.A, (Reg)0).Special(Op.Mfs, Reg.D, SpecialReg.Flags).Mov(Reg.E, 1 + 3 + 27).Special(Op.Mts, Reg.E, SpecialReg.Cfg).Special(Op.Mfs, Reg.E, SpecialReg.Cfg);
            p.Mov(Reg.E, 81 + 9 + 6561).Special(Op.Mts, Reg.E, SpecialReg.Cfg).Special(Op.Mfs, Reg.E, SpecialReg.Cfg).R(Op.Mov, Reg.X, Reg.E);
        });
    }

    [Fact]
    public void Ports_AreReadAndWrittenExactlyOnce()
    {
        RunEverywhere((ProgramWriter p) =>
        {
            p.Mov(Reg.X, 27).I(Op.In, Reg.A, Reg.A, 27).R(Op.In, Reg.B, Reg.X).R(Op.Add, Reg.A, Reg.B).I(Op.Out, Reg.A, Reg.A, 9).R(Op.Out, Reg.B, Reg.X);
            p.Mov(Reg.Y, Data).R(Op.St, Reg.A, Reg.Y).I(Op.Out, Reg.B, Reg.A, Data).R(Op.Ld, Reg.C, Reg.Y).I(Op.In, Reg.D, Reg.A, Data).R(Op.Ld, Reg.E, Reg.Y);
        });
    }

    [Fact]
    public void CodeWrittenByTheProgram_RunsAfterTheCachesAreEmptied()
    {
        foreach (int configuration in Configurations())
        {
            // Runs from RAM, calls a routine, patches its constant, empties the caches and calls it again.
            TestMemory memory = new TestMemory();
            ProgramWriter p = new ProgramWriter(memory);
            p.Mov(Reg.SP, Stack).MovAddress(Reg.E, "main").R(Op.Jmp, Reg.E);
            p.At(300).Label("main").To("routine", Op.Call).MovAddress(Reg.X, "patch").Mov(Reg.B, 222).I(Op.Stt, Reg.B, Reg.X, 1);
            p.Special(Op.Mfs, Reg.C, SpecialReg.Cfg).I(Op.Add, Reg.C, Reg.C, 6561).Special(Op.Mts, Reg.C, SpecialReg.Cfg).To("routine", Op.Call);
            p.Mov(Reg.B, 333).I(Op.Stt, Reg.B, Reg.X, 1).Special(Op.Mts, Reg.C, SpecialReg.Cfg).Label("patch").Mov(Reg.D, 111).I(Op.Cmp, Reg.D, Reg.D, 222).To("end", Op.Jmp, Cond.GT);
            p.Label("routine").To("patch2").Label("patch2").Mov(Reg.A, 5).R(Op.Ret).Label("end").Halt();
            p.Finish();
            CpuBench bench = new CpuBench(memory, configuration, 1);
            bench.RunToHalt();
            Assert.Equal(333, bench.Reference.Registers[(int)Reg.D + 4]);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddressesThatShareACacheRow_AreToldApart_InEveryTritAboveIt(bool largeCache)
    {
        // The row is trits 1 to 5. Trits 6 to 13 are the tag, and from 14 on the cache must stay out of it. In the large cache each begins one trit higher.
        RunEverywhere((ProgramWriter p) =>
        {
            p.Mov(Reg.A, 1).Mov(Reg.X, Data).R(Op.St, Reg.A, Reg.X);
            for (int trit = 6; trit < 14; trit++)
            {
                int other = Data - T3.Pow3(trit);
                p.Mov(Reg.Y, other).R(Op.Ld, Reg.B, Reg.X).R(Op.Ld, Reg.C, Reg.Y).R(Op.Ld, Reg.B, Reg.X);
                p.I(Op.Add, Reg.A, Reg.A, 1).R(Op.St, Reg.A, Reg.Y).R(Op.Ld, Reg.D, Reg.X).R(Op.Ld, Reg.E, Reg.Y);
            }
            for (int trit = 14; trit < 18; trit++)
            {
                p.Mov(Reg.Y, Data - T3.Pow3(trit)).R(Op.Ld, Reg.B, Reg.X).R(Op.Ld, Reg.C, Reg.Y).R(Op.Ld, Reg.C, Reg.Y).R(Op.Ld, Reg.B, Reg.X);
            }
            foreach (int other in new[] { Data + T3.Pow3(14), Data + (2 * T3.Pow3(13)), Data + T3.Pow3(14) + T3.Pow3(13) })
            {
                p.I(Op.Add, Reg.A, Reg.A, 1).Mov(Reg.Y, other).R(Op.Ld, Reg.B, Reg.X).R(Op.Ld, Reg.C, Reg.Y).R(Op.Ld, Reg.C, Reg.Y);
                p.R(Op.St, Reg.A, Reg.Y).R(Op.Ld, Reg.D, Reg.X).R(Op.Ld, Reg.E, Reg.Y).R(Op.Ld, Reg.B, Reg.X);
            }
        }, 1, largeCache);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStoreWithTheDataCacheOff_StillReachesTheCachedCopy(bool largeCache)
    {
        const int dataCache = 81;
        RunEverywhere((ProgramWriter p) =>
        {
            p.Mov(Reg.X, Data).Mov(Reg.A, 11).Mov(Reg.D, dataCache).Mov(Reg.E, 0);
            p.Special(Op.Mts, Reg.D, SpecialReg.Cfg).R(Op.St, Reg.A, Reg.X).R(Op.Ld, Reg.B, Reg.X).R(Op.Ld, Reg.B, Reg.X);
            p.Special(Op.Mts, Reg.E, SpecialReg.Cfg).I(Op.Add, Reg.A, Reg.A, 11).R(Op.St, Reg.A, Reg.X).I(Op.Stt, Reg.A, Reg.X, 1);
            p.Special(Op.Mts, Reg.D, SpecialReg.Cfg).R(Op.Ld, Reg.C, Reg.X);
        }, largeCache: largeCache);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStoreThatMemoryIgnores_LeavesTheCachedCopyAlone(bool largeCache)
    {
        // ROM, the edges of RAM and video memory, and addresses with nothing behind them.
        int[] addresses =
        [
            ProgramWriter.Rom + 3, -797163, -797161, 797160, 797162, 1594323 - 88575, 1594323 - 88573, 1594323 + 88572, 1594323 + 88574, -900_000,
            2_391_482, 2_391_484, 2_391_485, 4_782_969, 7_174_450, 7_174_452, 7_174_453,
        ];
        RunEverywhere((ProgramWriter p) =>
        {
            p.Mov(Reg.A, 1234567);
            foreach (int address in addresses)
            {
                p.Mov(Reg.X, address).R(Op.Ld, Reg.B, Reg.X).I(Op.Add, Reg.A, Reg.A, 1111).R(Op.St, Reg.A, Reg.X).R(Op.Ld, Reg.C, Reg.X).I(Op.Ldt, Reg.D, Reg.X, 1);
            }
        }, 1, largeCache);
    }

    [Fact]
    public void Halt_SleepsUntilAnInterrupt_ThenGoesOn()
    {
        foreach (int configuration in Configurations())
        {
            TestMemory memory = new TestMemory();
            ProgramWriter p = new ProgramWriter(memory);
            p.R(Op.Sei, Reg.A, (Reg)1).Mov(Reg.A, 1).Halt().I(Op.Add, Reg.A, Reg.A, 10).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
            p.At(-90 - 9).Mov(Reg.B, 55).R(Op.Reti);
            p.Finish();
            CpuBench bench = new CpuBench(memory, configuration);
            bench.RunToHalt();
            Assert.Equal(1, bench.Reference.Registers[4]);
            bench.Run(20);
            Assert.True(bench.View.Read().Halted);
            bench.OfferInterrupt(-11);
            while (bench.Interrupts == 0)
            {
                bench.Step();
            }
            bench.OfferInterrupt(null);
            bench.RunToHalt();
            Assert.Equal((11, 55), (bench.Reference.Registers[4], bench.Reference.Registers[5]));

            // Interrupts are off now, so another request must not wake it.
            bench.OfferInterrupt(-11);
            bench.Run(20);
            Assert.True(bench.View.Read().Halted);
            Assert.Equal(1, bench.Interrupts);
        }
    }

    [Fact]
    public void AnInterruptThatIsAlreadyWaiting_IsTheOneHaltWaitsFor()
    {
        // If it slipped in between EI and HLT, the handler would return to HLT, which would then sleep for ever.
        foreach (int configuration in Configurations())
        {
            for (int waitStates = 0; waitStates < 3; waitStates++)
            {
                TestMemory memory = new TestMemory();
                ProgramWriter p = new ProgramWriter(memory);
                p.Mov(Reg.A, 1).R(Op.Sei, Reg.A, (Reg)1).Halt().I(Op.Add, Reg.A, Reg.A, 10).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
                p.At(-90 - 9).Mov(Reg.B, 55).R(Op.Reti);
                p.Finish();
                CpuBench bench = new CpuBench(memory, configuration, waitStates);
                bench.OfferInterrupt(-11);
                for (int i = 0; i < 200 && bench.Interrupts == 0; i++)
                {
                    bench.Step();
                }
                bench.OfferInterrupt(null);
                bench.RunToHalt();
                Assert.Equal((11, 55), (bench.Reference.Registers[4], bench.Reference.Registers[5]));
            }
        }
    }

    [Fact]
    public void AWaitingInterrupt_FitsBetweenEiAndDi()
    {
        // The window is one instruction wide. Programs that poll with EI, DI rely on it.
        foreach (int configuration in Configurations())
        {
            for (int moment = 0; moment < 24; moment++)
            {
                TestMemory memory = new TestMemory();
                ProgramWriter p = new ProgramWriter(memory);
                p.Mov(Reg.C, 30).Label("again").R(Op.Sei, Reg.A, (Reg)1);
                int window = p.Here;
                p.R(Op.Sei, Reg.A, (Reg)(-1)).To("again", Op.Djnz, rd: Reg.C).Halt();
                p.At(-90 - 9).Special(Op.Mfs, Reg.B, SpecialReg.Epc).R(Op.Reti);
                p.Finish();
                CpuBench bench = new CpuBench(memory, configuration, moment % 3);
                bench.Run(moment);
                bench.OfferInterrupt(-11);
                for (int i = 0; i < 200 && bench.Interrupts == 0; i++)
                {
                    bench.Step();
                }
                bench.OfferInterrupt(null);
                bench.RunToHalt();
                Assert.Equal((1, window), (bench.Interrupts, bench.Reference.Registers[5]));
            }
        }
    }

    internal static IEnumerable<int> Configurations()
    {
        // Every combination of the five switches. Off is written as 0 or as -, in turn.
        for (int i = 0; i < 32; i++)
        {
            int value = 0;
            for (int k = 0; k < 5; k++)
            {
                int off = (i + k) % 2 == 0 ? 0 : -1;
                value += T3.Pow3(k) * (((i >> k) & 1) != 0 ? 1 : off);
            }
            yield return value;
        }
    }

    private static void RunEverywhere(Action<ProgramWriter> write, int waitStates = 2, bool largeCache = false)
    {
        TestMemory memory = new TestMemory();
        ProgramWriter program = new ProgramWriter(memory);
        write(program);
        program.Halt();
        program.Finish();
        foreach (int configuration in Configurations())
        {
            foreach (int waits in new[] { 0, waitStates })
            {
                // The second time the instructions come out of the cache, one per cycle. Only then do they crowd each other.
                CpuBench bench = new CpuBench(memory.Clone(), configuration, waits, largeCache: largeCache);
                bench.RunToHalt();
                bench.MoveTo(new CpuState { Pc = ProgramWriter.Rom, Cfg = configuration });
                bench.RunToHalt();
            }
        }
    }
}
