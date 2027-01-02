using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>
/// Somebody goes through a program instruction by instruction and looks at the circuits. Every level must then show the same instruction: the one that the
/// registers are waiting for stands in Execute, alone, with its own operands in the ALU.
/// </summary>
public sealed class GateEngineMomentTests
{
    private static Computer Make(TestMemory image, int waits = 2, int cfg = Computer.AllFeatures)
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

    /// <summary>From here on the program depends on the number of cycles, which is not the same for one instruction at a time.</summary>
    private static bool ReadsClock(Computer computer)
    {
        int at = computer.Cpu.Pc;
        Instruction next = Instruction.Decode((short)computer.Memory.ReadTryte(at), (short)computer.Memory.ReadTryte(at + 1), (short)computer.Memory.ReadTryte(at + 2));
        return next.Op == Op.Mfs && next.Rs == (int)SpecialReg.Cyc;
    }

    private static string Text(CpuState state)
    {
        return $"PC {state.Pc} registers {string.Join(' ', state.Registers)} S {state.S} C {state.C} I {state.I} asleep {state.Halted} "
            + $"EPC {state.Epc} EFL {state.Efl} IVEC {state.Ivec} CFG {state.Cfg} cause {state.Cause} scratch {state.Scratch0} {state.Scratch1} guard {state.GuardNext} {string.Join(',', state.Guard)}";
    }

    [Theory]
    [InlineData(CircuitLevel.Gates, 5000, 12)]
    [InlineData(CircuitLevel.Transistors, 5100, 2)]
    public void One_step_is_one_instruction_and_the_next_one_stands_alone_in_Execute(CircuitLevel level, int first, int programs)
    {
        Parallel.For(first, first + programs, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            TestMemory image = RandomProgram.Create(seed, 40, true);
            Computer other = Make(image, seed % 5);
            FastEngine reference = new FastEngine(other);
            GateEngine engine = new GateEngine(Make(image, seed % 5), new CpuOptions(seed % 3 == 0), level);
            CpuState shown = new CpuState();
            CpuState works = new CpuState();
            for (int step = 0; step < 400; step++)
            {
                engine.Approach();
                engine.ObserveOldest(shown);
                string at = $"seed {seed}, step {step}";
                Assert.Equal(at + Text(other.Cpu), at + Text(shown));
                Assert.Equal(step, shown.Instructions);
                if (shown.Halted)
                {
                    break;
                }
                PipelineSnapshot now = engine.Pipeline.Read();
                Assert.True(now.Execute.Valid && now.Execute.Address == shown.Pc, $"{at}: Execute holds {now.Execute}, the next instruction is at {shown.Pc}");
                Assert.False(now.Decode.Valid || now.Memory.Valid || now.Writeback.Valid, at + ": not alone");
                Assert.True(engine.ObserveExecute(works));
                Assert.Equal(at + Text(shown), at + Text(works));
                if (ReadsClock(other))
                {
                    break;
                }
                engine.StepAlone();
                reference.Step();
            }
        });
    }

    /// <summary>In full flight the instruction in Execute works with values that the registers do not have yet.</summary>
    [Fact]
    public void The_state_in_Execute_is_the_one_before_that_instruction()
    {
        int compared = 0;
        int ahead = 0;
        Parallel.For(6000, 6016, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            TestMemory image = RandomProgram.Create(seed, 40, false);
            GateEngine engine = new GateEngine(Make(image, seed % 5), new CpuOptions());
            Computer other = Make(image, seed % 5);
            FastEngine reference = new FastEngine(other);
            CpuState works = new CpuState();
            CpuState oldest = new CpuState();
            for (int cycle = 0; cycle < 1500; cycle++)
            {
                engine.StepCycle();
                PipelineSnapshot now = engine.Pipeline.Read();
                engine.ObserveOldest(oldest);
                if (oldest.Halted)
                {
                    break;
                }
                bool valid = engine.ObserveExecute(works);
                Assert.Equal(now.Execute.Valid, valid);
                if (!valid || now.MemoryWaits || now.PageFault)
                {
                    // After a page fault the instruction in Execute never happens.
                    continue;
                }
                long before = oldest.Instructions + (now.Memory.Valid ? 1 : 0) + (now.Writeback.Valid ? 1 : 0);
                while (other.Cpu.Instructions < before)
                {
                    if (ReadsClock(other))
                    {
                        return;
                    }
                    reference.Step();
                }
                if (other.Cpu.Instructions == before)
                {
                    string at = $"seed {seed}, cycle {cycle}, {string.Join(", ", now.Stages.Select((StageView s) => s.Valid ? s.Instruction.Op.ToString() : "-"))} ";
                    Assert.True(Text(other.Cpu) == Text(works), at + "\n" + Text(other.Cpu) + "\n" + Text(works));
                    Interlocked.Increment(ref compared);
                    Interlocked.Add(ref ahead, works.Registers.SequenceEqual(oldest.Registers) ? 0 : 1);
                }
            }
        });
        Assert.True(compared > 1000 && ahead > 200, $"{compared} compared, {ahead} of them ahead of the registers");
    }

    /// <summary>Somebody stops the machine, looks at the circuits and lets it run on. The program must not be able to tell, not even by the clock.</summary>
    [Fact]
    public void Looking_costs_no_time()
    {
        TestMemory image = Write((ProgramWriter w) =>
        {
            w.Mov(Reg.A, 3_000).I(Op.Out, Reg.A, Reg.A, TimerDevice.Base + 1).Mov(Reg.A, 1).I(Op.Out, Reg.A, Reg.A, TimerDevice.Base + 2);
            w.Label("top").I(Op.Add, Reg.B, Reg.B, 1).L(Op.Sta, Reg.B, Reg.A, 500).L(Op.Lda, Reg.C, Reg.A, 500).To("top");
        });
        Computer computer = Make(image);
        FastEngine fast = new FastEngine(computer);
        GateEngine engine = new GateEngine(computer, new CpuOptions());
        engine.Store();
        for (int i = 0; i < 40; i++)
        {
            fast.Step();
            byte[] before = Snapshot.Save(computer);
            engine.Load();
            engine.Approach();
            Assert.True(engine.Pipeline.Read().Execute.Valid);
            engine.Rewind(takeBackTime: true);
            Assert.True(before.AsSpan().SequenceEqual(Snapshot.Save(computer)), $"step {i}: cycle {computer.Cpu.Cycles}, timer {computer.Timer.Count}");
        }
        Assert.InRange(computer.Timer.Count, 1, 2_999);
    }

    /// <summary>The same while a note dies away: its envelope is a clock, too.</summary>
    [Fact]
    public void Looking_costs_no_time_while_an_envelope_runs()
    {
        Computer computer = Make(Write((ProgramWriter w) =>
        {
            w.Mov(Reg.A, 440).I(Op.Out, Reg.A, Reg.A, 82).Mov(Reg.A, -172_187_005).I(Op.Out, Reg.A, Reg.A, 80);
            w.Label("top").I(Op.Add, Reg.B, Reg.B, 1).To("top");
        }));
        FastEngine fast = new FastEngine(computer);
        GateEngine engine = new GateEngine(computer, new CpuOptions());
        engine.Store();
        for (int i = 0; i < 40; i++)
        {
            fast.Step();
            byte[] before = Snapshot.Save(computer);
            engine.Load();
            engine.Approach();
            engine.Rewind(takeBackTime: true);
            Assert.True(before.AsSpan().SequenceEqual(Snapshot.Save(computer)), $"step {i}: cycle {computer.Cpu.Cycles}");
        }
        Assert.True(computer.Sound.IsBusy);
    }

    /// <summary>A write in the middle of an envelope: on the gates it is heard with the volume of that moment, as on the fast engine, and a look at the devices sees it.</summary>
    [Theory]
    [InlineData(83, 13)]
    [InlineData(85, -1)]
    [InlineData(82, 500)]
    [InlineData(80, 4)]
    public void A_voice_is_heard_as_it_is_when_a_program_writes(int port, int value)
    {
        TestMemory image = Write((ProgramWriter w) =>
        {
            w.Mov(Reg.A, 440).I(Op.Out, Reg.A, Reg.A, 82).Mov(Reg.A, -172_187_005).I(Op.Out, Reg.A, Reg.A, 80).Mov(Reg.B, 900);
            w.Label("wait").I(Op.Sub, Reg.B, Reg.B, 1).I(Op.Cmp, Reg.B, Reg.B, 0).To("wait", Op.Jmp, Cond.NE);
            w.Mov(Reg.A, value).I(Op.Out, Reg.A, Reg.A, port);
            w.Label("top").I(Op.Add, Reg.B, Reg.B, 1).To("top");
        });
        Computer quick = Make(image);
        Computer slow = Make(image);
        FastEngine fast = new FastEngine(quick);
        GateEngine engine = new GateEngine(slow, new CpuOptions());
        int last = quick.Sound.Played[1].Number + 3;
        while (quick.Sound.Played[1].Number < last && quick.Cpu.Instructions < 5_000)
        {
            fast.Step();
        }
        int volume = 13;
        while (slow.Sound.Played[1].Number < last && slow.Cpu.Cycles < 60_000)
        {
            volume = engine.ReadDevices().Sound.Zero.Volume;
            engine.StepCycle();
        }
        Assert.InRange(volume, 8, 12);
        Assert.Equal(last, quick.Sound.Played[1].Number);
        Assert.Equal(quick.Sound.Played[1], slow.Sound.Played[1]);
    }

    /// <summary>What steps have done stays done. Only the way of the next instruction to Execute is taken back.</summary>
    [Fact]
    public void Time_that_an_instruction_needed_is_kept()
    {
        Computer computer = Make(Write((ProgramWriter w) => w.Label("top").I(Op.Add, Reg.B, Reg.B, 1).To("top")));
        GateEngine engine = new GateEngine(computer, new CpuOptions());
        engine.Approach();
        engine.StepAlone();
        long done = computer.Cpu.Cycles;
        engine.Approach();
        Assert.True(computer.Cpu.Cycles > done);
        engine.Rewind(takeBackTime: true);
        Assert.Equal(done, computer.Cpu.Cycles);
        Assert.Equal(1, computer.Cpu.Instructions);
        Assert.Equal(1, computer.Cpu.Registers[(int)Reg.B + 4]);
    }

    /// <summary>An interrupt takes the place of the next instruction, and that is what the circuits then show.</summary>
    [Fact]
    public void An_interrupt_is_seen_before_it_is_entered()
    {
        const int Vectors = 72_900;
        TestMemory image = Write((ProgramWriter w) =>
        {
            w.L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec).Mov(Reg.A, 1 + 3 + 9).I(Op.Out, Reg.A, Reg.A, InterruptController.Base + 1).R(Op.Sei, Reg.A, (Reg)1);
            w.Label("top").I(Op.Add, Reg.B, Reg.B, 1).To("top");
            // Interrupts have the negative vectors.
            for (int i = 1; i < 20; i++)
            {
                w.At(Vectors - (9 * i)).R(Op.Reti);
            }
        });
        Computer computer = Make(image);
        GateEngine engine = new GateEngine(computer, new CpuOptions());
        CpuState shown = new CpuState();
        for (int i = 0; i < 9; i++)
        {
            engine.StepAlone();
        }
        // 2026-12-26: the chip in gates takes the key with the next clock edge, so it needs an instruction to get to the processor.
        computer.Keyboard.Press(65, 97);
        engine.StepAlone();
        engine.ObserveOldest(shown);
        int interrupted = shown.Pc;
        engine.Approach();
        engine.ObserveOldest(shown);
        PipelineSnapshot now = engine.Pipeline.Read();
        Assert.True(now.Execute.Interrupt, now.Execute.ToString());
        Assert.Equal(interrupted, shown.Pc);
        Assert.False(engine.ObserveExecute(shown));
        long instructions = computer.Cpu.Instructions;
        engine.StepAlone();
        engine.Approach();
        engine.ObserveOldest(shown);
        Assert.Equal(instructions, shown.Instructions);
        Assert.InRange(shown.Pc, Vectors - 180, Vectors - 9);
        Assert.Equal(interrupted, shown.Epc);
        Assert.Equal(shown.Pc, engine.Pipeline.Read().Execute.Address);
    }

    /// <summary>After clock steps several instructions are under way. The next instruction step ends the oldest one and nothing else.</summary>
    [Fact]
    public void A_step_out_of_full_flight_ends_the_instruction_that_is_shown()
    {
        for (int cycles = 1; cycles < 40; cycles++)
        {
            Computer computer = Make(Write((ProgramWriter w) => w.Label("top").I(Op.Add, Reg.B, Reg.B, 1).L(Op.Sta, Reg.B, Reg.A, 500).I(Op.Add, Reg.C, Reg.C, 1).L(Op.Sta, Reg.C, Reg.A, 600).To("top")));
            GateEngine engine = new GateEngine(computer, new CpuOptions());
            CpuState shown = new CpuState();
            for (int i = 0; i < cycles; i++)
            {
                engine.StepCycle();
            }
            engine.ObserveOldest(shown);
            long before = shown.Instructions;
            engine.StepAlone();
            engine.ObserveOldest(shown);
            Assert.Equal(before + 1, shown.Instructions);
            Assert.Equal(shown.Registers[(int)Reg.B + 4], computer.Memory.ReadWord(500) + (shown.Pc == ProgramWriter.Rom + 2 ? 1 : 0));
        }
    }

    [Fact]
    public void Breakpoints_neither_stop_the_look_nor_get_lost()
    {
        Computer computer = Make(Write((ProgramWriter w) => w.Label("top").I(Op.Add, Reg.B, Reg.B, 1).I(Op.Add, Reg.C, Reg.C, 1).I(Op.Add, Reg.D, Reg.D, 1).To("top")));
        GateEngine engine = new GateEngine(computer, new CpuOptions());
        engine.Breakpoints.AddCode(ProgramWriter.Rom + 2);
        for (int round = 1; round < 5; round++)
        {
            Assert.Equal(StopReason.Breakpoint, engine.Run(1000));
            engine.Approach();
            PipelineSnapshot now = engine.Pipeline.Read();
            Assert.Equal(ProgramWriter.Rom + 2, now.Execute.Address);
            Assert.Equal(round, computer.Cpu.Registers[(int)Reg.B + 4]);
            Assert.Equal(round - 1, computer.Cpu.Registers[(int)Reg.C + 4]);
        }
    }

    [Fact]
    public void A_sleeping_processor_is_left_alone()
    {
        Computer computer = Make(Write((ProgramWriter w) => w.R(Op.Sei, Reg.A, (Reg)(-1)).Halt()));
        GateEngine engine = new GateEngine(computer, new CpuOptions());
        engine.Run(100);
        long cycles = computer.Cpu.Cycles;
        engine.Approach();
        Assert.Equal(cycles, computer.Cpu.Cycles);
        Assert.Equal(StopReason.Halted, engine.StepAlone());
    }
}
