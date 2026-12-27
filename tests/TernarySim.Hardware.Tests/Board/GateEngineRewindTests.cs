using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>
/// A debugger that takes the state out of the circuit in the middle of a program wants the state before the instruction it shows,
/// not the one after everything that was already in the pipeline.
/// </summary>
public sealed class GateEngineRewindTests
{
    private const int Vectors = 72_900;

    private static Computer Make(TestMemory image, int cfg, int waits)
    {
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), WaitStates = waits, Switches = cfg, RandomSeed = 7 });
        Lockstep.Image(image)(computer.Memory);
        return computer;
    }

    private static TestMemory Write(Action<ProgramWriter> write)
    {
        TestMemory image = new TestMemory();
        ProgramWriter writer = new ProgramWriter(image);
        write(writer);
        writer.Finish();
        return image;
    }

    /// <summary>Flags that depend on flags, pointers that move, stores, calls, long calculations and jumps.</summary>
    private static void Mixture(ProgramWriter w)
    {
        w.Mov(Reg.SP, 60_000).Mov(Reg.FP, 9).L(Op.Mov, Reg.X, Reg.A, 5_000).L(Op.Mov, Reg.A, Reg.A, 193_000_000);
        w.Label("top").R(Op.Add, Reg.B, Reg.A).R(Op.Adc, Reg.C, Reg.B).I(Op.Adc, Reg.D, Reg.C, 1).R(Op.Stp, Reg.C, Reg.X).R(Op.Stm, Reg.D, Reg.SP);
        w.I(Op.Mul, Reg.E, Reg.FP, 7).I(Op.Cmp, Reg.A, Reg.E, 30).To("skip", Op.Jmp, Cond.GT).I(Op.Sbb, Reg.B, Reg.B, 4);
        w.Label("skip").R(Op.Ldp, Reg.E, Reg.SP).L(Op.Sta, Reg.E, Reg.A, 100).L(Op.Lda, Reg.Y, Reg.A, 100).To("sub", Op.Call).R(Op.Adc, Reg.C, Reg.Y);
        w.To("top", Op.Djnz, Cond.AL, Form.I, Reg.FP).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        w.Label("sub").R(Op.Neg, Reg.C, Reg.C).R(Op.Ret);
    }

    private static TestMemory Program(string kind)
    {
        return Write((ProgramWriter w) =>
        {
            w.Mov(Reg.SP, 60_000).L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec).Mov(Reg.X, 5_000).Mov(Reg.A, 41).Mov(Reg.B, -7);
            switch (kind)
            {
                case "calculate":
                    w.I(Op.Mul, Reg.C, Reg.A, 77).R(Op.Mul, Reg.B, Reg.C).I(Op.Div, Reg.D, Reg.B, 11).R(Op.Mod, Reg.B, Reg.A).R(Op.Adc, Reg.D, Reg.B);
                    break;
                case "auto-step":
                    w.R(Op.Stp, Reg.A, Reg.X).R(Op.Sttp, Reg.B, Reg.X).R(Op.Ldtm, Reg.C, Reg.X).R(Op.Ldm, Reg.D, Reg.X).R(Op.Ldp, Reg.X, Reg.X).R(Op.Stm, Reg.D, Reg.X);
                    break;
                case "stack":
                    // PUSH and POP, also of SP itself, then calls that happen and calls that do not.
                    w.R(Op.Stm, Reg.A, Reg.SP).R(Op.Stm, Reg.B, Reg.SP).R(Op.Ldp, Reg.C, Reg.SP).R(Op.Ldp, Reg.D, Reg.SP).To("sub", Op.Call).I(Op.Cmp, Reg.A, Reg.A, 41);
                    w.To("sub", Op.Call, Cond.NE).To("sub", Op.Call, Cond.EQ).R(Op.Add, Reg.C, Reg.D).To("end");
                    w.Label("sub").I(Op.Add, Reg.E, Reg.E, 1).I(Op.Cmp, Reg.A, Reg.E, 1).R(Op.Ret, Reg.A, (Reg)(int)Cond.EQ).I(Op.Add, Reg.E, Reg.E, 10).R(Op.Ret);
                    w.Label("end").I(Op.Add, Reg.E, Reg.E, 100);
                    break;
                case "traps":
                    // INT 5, division by zero and an illegal code, right behind instructions that still have to write registers.
                    w.I(Op.Mov, Reg.C, Reg.A, 0).R(Op.Add, Reg.A, Reg.B).I(Op.Int, Reg.A, Reg.A, 5).R(Op.Adc, Reg.D, Reg.A).R(Op.Div, Reg.A, Reg.C).R(Op.Sub, Reg.A, Reg.B).R(Op.Ill);
                    w.R(Op.Stp, Reg.A, Reg.X).I(Op.Int, Reg.A, Reg.A, 5).R(Op.Adc, Reg.D, Reg.A);
                    break;
                case "interrupt switch":
                    w.R(Op.Sei, Reg.A, (Reg)1).R(Op.Add, Reg.A, Reg.B).R(Op.Sei, Reg.A, (Reg)(-1)).R(Op.Sei, Reg.A, (Reg)1).Special(Op.Mfs, Reg.C, SpecialReg.Flags);
                    break;
                case "special registers":
                    w.Special(Op.Mts, Reg.A, SpecialReg.Scr0).Special(Op.Mfs, Reg.C, SpecialReg.Scr0).Special(Op.Mts, Reg.B, SpecialReg.Scr1).Special(Op.Mts, Reg.B, SpecialReg.Flags);
                    w.Special(Op.Mts, Reg.C, SpecialReg.Epc).Special(Op.Mts, Reg.C, SpecialReg.Efl).Special(Op.Mfs, Reg.D, SpecialReg.Efl).R(Op.Set, Reg.E, (Reg)(int)Cond.LT);
                    break;
                case "configuration":
                    // Off, on with an order to empty the caches, and something else.
                    foreach (int cfg in new[] { 0, 6561 + 121, 1, Computer.AllFeatures })
                    {
                        w.Mov(Reg.A, cfg).R(Op.Stp, Reg.A, Reg.X).Special(Op.Mts, Reg.A, SpecialReg.Cfg).R(Op.Adc, Reg.B, Reg.A).L(Op.Lda, Reg.C, Reg.A, 5_000).R(Op.Add, Reg.B, Reg.C);
                    }
                    break;
                case "ports":
                    // Keys go away when they are read. The timer is made of gates.
                    w.I(Op.In, Reg.C, Reg.A, 27).I(Op.In, Reg.D, Reg.A, 27).I(Op.Out, Reg.A, Reg.A, 100).R(Op.Add, Reg.A, Reg.B).I(Op.Out, Reg.A, Reg.A, 19).I(Op.In, Reg.E, Reg.A, 19);
                    w.Mov(Reg.B, 27).R(Op.In, Reg.B, Reg.B).I(Op.In, Reg.A, Reg.A, 27);
                    break;
            }
            w.R(Op.Add, Reg.A, Reg.B).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
            w.At(Vectors + 45).I(Op.Add, Reg.E, Reg.E, 1).R(Op.Reti);
            w.At(Vectors - 9).To("fault");
            w.At(Vectors - 18).To("fault");
            // Faults come back to the same instruction, so the handler moves the return address on.
            w.At(Vectors + 400).Label("fault").Special(Op.Mfs, Reg.FP, SpecialReg.Epc).I(Op.Add, Reg.FP, Reg.FP, 2).Special(Op.Mts, Reg.FP, SpecialReg.Epc).R(Op.Reti);
        });
    }

    private static void PressKeys(Computer computer)
    {
        for (int key = 1; key <= 9; key++)
        {
            Assert.True(computer.Keyboard.Press(key));
        }
    }

    private static string Describe(Computer computer)
    {
        CpuState s = computer.Cpu;
        return $"PC {s.Pc} count {s.Instructions} [{string.Join(' ', s.Registers)}] S {s.S} C {s.C} I {s.I} EPC {s.Epc} EFL {s.Efl} IVEC {s.Ivec} CFG {s.Cfg} CAUSE {s.Cause} guard {s.GuardNext} {string.Join(',', s.Guard)} "
            + $"SCR {s.Scratch0} {s.Scratch1} halted {s.Halted} keys {computer.Keyboard.Count} post {computer.System.PostCode} timer {computer.Timer.Reload}";
    }

    /// <summary>Something that memory or a device has seen, so it must not be done again.</summary>
    private static bool ActsOutside(Op op)
    {
        return op is Op.In or Op.Out or Op.Call or Op.Swp || InstructionSet.Get(op).Shape is Shape.Store or Shape.StoreAbsolute or Shape.StorePostInc or Shape.StorePreDec;
    }

    /// <summary>Rewinds and checks everything against a machine that has run the same number of instructions on the fast engine.</summary>
    /// <returns>True when there was something to undo.</returns>
    private static bool Check(GateEngine engine, Computer computer, FastEngine exact, Computer reference, string where)
    {
        CpuState shown = new CpuState();
        if (!engine.IsLive)
        {
            return false;
        }
        engine.ObserveOldest(shown);
        PipelineSnapshot pipeline = engine.Pipeline.Read();
        long cycles = computer.Cpu.Cycles;
        engine.Rewind();
        Assert.False(engine.IsLive);
        Assert.Equal(0, engine.Phase);
        Assert.True(cycles == computer.Cpu.Cycles, $"{where}: rewinding ran {computer.Cpu.Cycles - cycles} clock cycles.");
        // A processor that sleeps for ever does not count any further.
        while (reference.Cpu.Instructions < computer.Cpu.Instructions && !reference.Cpu.Halted)
        {
            exact.Step();
        }
        Assert.True(Describe(reference) == Describe(computer), $"{where}:\nexpected {Describe(reference)}\nactual   {Describe(computer)}");
        Assert.True(reference.Memory.Ram.AsSpan().SequenceEqual(computer.Memory.Ram), where + ": RAM differs.");

        StageView[] tail = [pipeline.Writeback, pipeline.Memory];
        StageView[] old = tail.Where((StageView s) => s.Valid).ToArray();
        long finished = computer.Cpu.Instructions - shown.Instructions;
        if (finished == 0)
        {
            Assert.True(shown.Registers.AsSpan().SequenceEqual(computer.Cpu.Registers) && shown.Pc == computer.Cpu.Pc && shown.Flags == computer.Cpu.Flags,
                where + ": the state is not the one that was shown.");
        }
        else
        {
            Assert.True(ActsOutside(old[finished - 1].Instruction.Op), $"{where}: {old[finished - 1].Instruction} did not have to finish.");
        }
        return pipeline.Stages.Skip(1).Count((StageView s) => s.Valid) > 1;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(Computer.PipeSwitch)]
    [InlineData(Computer.AllFeatures)]
    public void Rewinding_gives_the_state_before_the_oldest_unfinished_instruction(int cfg)
    {
        TestMemory image = Write(Mixture);
        Computer reference = Make(image, cfg, 2);
        FastEngine exact = new FastEngine(reference);
        Computer computer = Make(image, cfg, 2);
        GateEngine engine = new GateEngine(computer, new CpuOptions());
        FastEngine fast = new FastEngine(computer);
        Random random = new Random(3);
        int rewound = 0;
        for (int round = 0; round < 250 && !computer.Cpu.Halted; round++)
        {
            for (int i = random.Next(1, 12); i > 0; i--)
            {
                engine.StepCycle();
            }
            rewound += Check(engine, computer, exact, reference, $"round {round}") ? 1 : 0;
            if (round % 3 == 0)
            {
                // The other engine can go on from here at once.
                fast.Step();
            }
        }
        Assert.True(cfg == 0 || rewound > 50, $"only {rewound} rewinds had something to undo");
        fast.Run(100_000);
        exact.Run(100_000);
        Assert.Equal(Describe(reference), Describe(computer));
    }

    /// <summary>Every kind of instruction, left at every cycle in every phase of the clock, and then run to the end.</summary>
    [Theory]
    [InlineData("calculate")]
    [InlineData("auto-step")]
    [InlineData("stack")]
    [InlineData("traps")]
    [InlineData("interrupt switch")]
    [InlineData("special registers")]
    [InlineData("configuration")]
    [InlineData("ports")]
    public void Every_kind_of_instruction_can_be_left_at_any_moment(string kind)
    {
        TestMemory image = Program(kind);
        foreach ((int cfg, int waits) in new[] { (Computer.AllFeatures, 2), (Computer.AllFeatures, 0), (Computer.PipeSwitch, 1) })
        {
            // One engine for all moments: what it learned and what it was doing must not get into the next run.
            Computer computer = Make(image, cfg, waits);
            GateEngine engine = new GateEngine(computer, new CpuOptions());
            FastEngine fast = new FastEngine(computer);
            Computer reference = Make(image, cfg, waits);
            FastEngine exact = new FastEngine(reference);
            byte[] fresh = Snapshot.Save(computer);
            bool ended = false;
            for (int moment = 1; !ended; moment++)
            {
                Assert.True(moment < 1000, "The program does not end.");
                Snapshot.Restore(computer, fresh);
                Snapshot.Restore(reference, fresh);
                PressKeys(computer);
                PressKeys(reference);
                for (int i = 0; i < moment; i++)
                {
                    engine.StepCycle();
                }
                for (int i = 0; i < moment % 4; i++)
                {
                    engine.StepPhase();
                }
                ended = computer.Cpu.Cycles > 0 && engine.IsLive && engine.Pipeline.Read().Halted && engine.Pipeline.Read().Stages.Skip(1).All((StageView s) => !s.Valid);
                string where = $"{kind}, CFG {cfg}, {waits} waits, cycle {moment}, phase {moment % 4}";
                Check(engine, computer, exact, reference, where);
                if (moment % 5 == 0)
                {
                    Assert.Equal(StopReason.Halted, engine.Run(5_000));
                    engine.Rewind();
                }
                else
                {
                    Assert.Equal(StopReason.Halted, fast.Run(5_000));
                }
                Assert.Equal(StopReason.Halted, exact.Run(5_000));
                Assert.True(Describe(reference) == Describe(computer), $"{where}, at the end:\nexpected {Describe(reference)}\nactual   {Describe(computer)}");
                Assert.True(reference.Memory.Ram.AsSpan().SequenceEqual(computer.Memory.Ram), where + ": RAM differs at the end.");
            }
        }
    }

    [Fact]
    public void Leaving_the_transistors_in_the_middle_of_a_cycle_writes_nothing()
    {
        TestMemory image = Write((ProgramWriter w) => w.Mov(Reg.A, 7).L(Op.Sta, Reg.A, Reg.A, 100).I(Op.Out, Reg.A, Reg.A, 100).R(Op.Sei, Reg.A, (Reg)(-1)).Halt());
        Computer computer = Make(image, Computer.AllFeatures, 0);
        GateEngine engine = new GateEngine(computer, new CpuOptions(), CircuitLevel.Transistors);
        byte[] fresh = Snapshot.Save(computer);
        for (int moment = 1; moment < 60; moment++)
        {
            Snapshot.Restore(computer, fresh);
            for (int i = 0; i < moment; i++)
            {
                engine.StepPhase();
            }
            Computer reference = Make(image, Computer.AllFeatures, 0);
            FastEngine exact = new FastEngine(reference);
            Check(engine, computer, exact, reference, $"phase {moment}");
            engine.Load();
            Assert.True(reference.Memory.Ram.AsSpan().SequenceEqual(computer.Memory.Ram), $"phase {moment}: loading wrote into RAM.");
            Assert.Equal(StopReason.Halted, engine.Run(1000));
            Assert.Equal((7, 7), (computer.Memory.ReadWord(100), computer.System.PostCode));
        }
    }

    /// <summary>With HLT, a pending interrupt wakes the CPU at once, so its entry may be undone together with HLT.</summary>
    [Fact]
    public void An_interrupt_that_is_undone_comes_again()
    {
        TestMemory image = Write((ProgramWriter w) =>
        {
            w.Mov(Reg.SP, 60_000).L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec).Mov(Reg.A, 3).I(Op.Out, Reg.A, Reg.A, 10).R(Op.Sei, Reg.A, (Reg)1);
            w.Mov(Reg.C, 1).R(Op.Add, Reg.C, Reg.C).Halt().I(Op.Add, Reg.C, Reg.C, 5).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
            w.At(Vectors - 99).I(Op.In, Reg.B, Reg.A, 27).I(Op.Add, Reg.D, Reg.D, 1).I(Op.Out, Reg.A, Reg.A, 9).R(Op.Reti);
        });
        Computer computer = Make(image, Computer.AllFeatures, 1);
        GateEngine engine = new GateEngine(computer, new CpuOptions());
        byte[] fresh = Snapshot.Save(computer);
        int woken = 0;
        FastEngine fast = new FastEngine(computer);
        for (int press = 0; press < 60; press += 5)
        {
            for (int moment = 1; moment < 45; moment++)
            {
                Snapshot.Restore(computer, fresh);
                long interrupts = engine.Interrupts;
                engine.Run(press + 1);
                Assert.True(computer.Keyboard.Press(65));
                engine.Run(moment);
                engine.Rewind();
                StopReason reason = moment % 2 == 0 ? engine.Run(2_000) : fast.Run(2_000);
                engine.Rewind();
                string where = $"key at {press}, left after {moment}";
                Assert.True(reason == StopReason.Halted && computer.Cpu.Halted, where);
                // A key that is dealt with before HLT does not wake it any more.
                int sum = computer.Cpu.I > 0 ? 2 : 7;
                woken += sum == 7 ? 1 : 0;
                Assert.True((65 * T3.TryteMod, sum, 1, 0) == (computer.Cpu.Registers[5], computer.Cpu.Registers[6], computer.Cpu.Registers[7], computer.Keyboard.Count),
                    $"{where}: {Describe(computer)}");
                Assert.True(moment % 2 != 0 || engine.Interrupts == interrupts + 1, $"{where}: {engine.Interrupts - interrupts} interrupts");
            }
        }
        Assert.InRange(woken, 50, 500);
    }

    [Theory]
    [InlineData(1, 0, 2)]
    [InlineData(2, Computer.PipeSwitch, 0)]
    [InlineData(3, Computer.PipeSwitch + Computer.ForwardSwitch, 3)]
    [InlineData(4, Computer.AllFeatures, 0)]
    [InlineData(5, Computer.AllFeatures, 2)]
    [InlineData(6, Computer.AllFeatures - Computer.ForwardSwitch, 5)]
    [InlineData(7, Computer.AllFeatures - Computer.PipeSwitch, 1)]
    public void Random_programs_do_not_notice_that_the_circuits_are_left_and_entered(int seed, int cfg, int waits)
    {
        foreach (TestMemory image in new[] { BorderProgram.Create(seed, 40, false), RandomProgram.Create(seed, 60, seed % 2 == 0) })
        {
            Computer reference = Make(image, cfg, waits);
            FastEngine exact = new FastEngine(reference);
            Computer computer = Make(image, cfg, waits);
            GateEngine engine = new GateEngine(computer, new CpuOptions());
            FastEngine fast = new FastEngine(computer);
            Random random = new Random(seed);
            int rewound = 0;
            StopReason reason = StopReason.Budget;
            for (int round = 0; round < 700 && reason != StopReason.Halted; round++)
            {
                reason = engine.Run(random.Next(1, 30));
                for (int i = random.Next(4); i > 0; i--)
                {
                    engine.StepPhase();
                }
                rewound += Check(engine, computer, exact, reference, $"seed {seed}, round {round}") ? 1 : 0;
                if (random.Next(4) == 0)
                {
                    fast.Run(random.Next(1, 40));
                }
            }
            Assert.True(cfg != Computer.AllFeatures || rewound > 3, $"only {rewound} rewinds had something to undo");
            fast.Run(1_000_000);
            exact.Run(1_000_000);
            Assert.True(computer.Cpu.Halted);
            Assert.Equal(reference.Cpu.Registers, computer.Cpu.Registers);
            Assert.True(reference.Memory.Ram.AsSpan().SequenceEqual(computer.Memory.Ram), "RAM differs at the end.");
            Assert.Equal(reference.Cpu.Instructions, computer.Cpu.Instructions);
        }
    }

    /// <summary>The next instruction works with what the user has typed in, because it has not run yet.</summary>
    [Fact]
    public void An_edit_counts_for_the_instruction_that_was_shown()
    {
        TestMemory image = Write((ProgramWriter w) => w.Mov(Reg.A, 1).Label("top").I(Op.Add, Reg.B, Reg.A, 10).R(Op.Mov, Reg.C, Reg.B).I(Op.Add, Reg.D, Reg.C, 1).To("top"));
        int top = ProgramWriter.Rom + 2;
        for (int moment = 40; moment < 70; moment++)
        {
            Computer computer = Make(image, Computer.AllFeatures, 0);
            GateEngine engine = new GateEngine(computer, new CpuOptions());
            engine.Run(moment);
            CpuState shown = new CpuState();
            engine.ObserveOldest(shown);
            engine.Rewind();
            Assert.Equal((shown.Pc, shown.Instructions), (computer.Cpu.Pc, computer.Cpu.Instructions));
            Assert.Equal(shown.Registers, computer.Cpu.Registers);
            if (shown.Pc != top)
            {
                continue;
            }
            computer.Cpu.Registers[4] = 500;
            Assert.Equal(StopReason.Budget, engine.StepInstruction());
            engine.Rewind();
            Assert.Equal((510, shown.Instructions + 1), (computer.Cpu.Registers[5], computer.Cpu.Instructions));
            return;
        }
        Assert.Fail("The loop was never left at its first instruction.");
    }
}
