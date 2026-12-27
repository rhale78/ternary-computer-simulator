using TernarySim.Circuits.Transistors;
using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>What the engine promises beyond correct instructions: stepping, stopping, sleeping, resetting.</summary>
public sealed class GateEngineTests
{
    private const int Start = MemorySystem.RomCentre;

    private static (Computer Computer, GateEngine Engine, ProgramWriter Program) Make(Action<ProgramWriter> write, int cfg = Computer.AllFeatures, int waits = 2, CircuitLevel level = CircuitLevel.Gates)
    {
        TestMemory image = new TestMemory();
        ProgramWriter writer = new ProgramWriter(image);
        write(writer);
        writer.Finish();
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), WaitStates = waits, Switches = cfg, RandomSeed = 7 });
        Lockstep.Image(image)(computer.Memory);
        return (computer, new GateEngine(computer, new CpuOptions(), level), writer);
    }

    /// <summary>Counts A up in a loop of three instructions and stores it at 100.</summary>
    private static void CountingLoop(ProgramWriter w)
    {
        w.Mov(Reg.A, 0).Mov(Reg.FP, 20).Label("top").I(Op.Add, Reg.A, Reg.A, 1).L(Op.Sta, Reg.A, Reg.A, 100).To("top", Op.Djnz, Cond.AL, Form.I, Reg.FP);
        w.Label("end").R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
    }

    /// <summary>A timer interrupt every 500 cycles, and nothing to do in between.</summary>
    private static void SleepingClock(ProgramWriter w)
    {
        w.Mov(Reg.SP, 60_000).L(Op.Mov, Reg.A, Reg.A, 72_900).Special(Op.Mts, Reg.A, SpecialReg.Ivec);
        w.Mov(Reg.A, 500).I(Op.Out, Reg.A, Reg.A, 19).Mov(Reg.A, 1).I(Op.Out, Reg.A, Reg.A, 20).I(Op.Out, Reg.A, Reg.A, 10).R(Op.Sei, Reg.A, (Reg)1);
        w.Label("sleep").Halt().To("sleep");
        w.At(72_900 - 90).I(Op.Out, Reg.A, Reg.A, 9).I(Op.Add, Reg.C, Reg.C, 1).R(Op.Reti);
    }

    [Fact]
    public void The_reset_button_leads_to_the_same_state_as_loading_a_reset_computer()
    {
        (Computer computer, GateEngine engine, _) = Make(CountingLoop);
        engine.Run(100);
        engine.Reset();
        Assert.True(engine.IsLive);
        CpuState seen = new CpuState();
        engine.Observe(seen);
        Assert.Equal(Start, seen.Pc);
        Assert.Equal(new int[9], seen.Registers);
        Assert.Equal((0, 0, -1), (seen.S, seen.C, seen.I));
        Assert.Equal(Computer.AllFeatures, seen.Cfg);
        Assert.Equal(0, computer.Cpu.Cycles);

        Assert.Equal(StopReason.Halted, engine.Run(10_000));
        Assert.True(engine.Store());
        long cycles = computer.Cpu.Cycles;
        Assert.Equal(20, computer.Memory.ReadWord(100));

        computer.Reset();
        Assert.Equal(StopReason.Halted, engine.Run(10_000));
        Assert.True(engine.Store());
        Assert.Equal(20, computer.Memory.ReadWord(100));
        Assert.Equal(cycles, computer.Cpu.Cycles);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(Computer.AllFeatures)]
    public void A_code_breakpoint_stops_before_the_instruction_every_time(int cfg)
    {
        (Computer computer, GateEngine engine, ProgramWriter program) = Make(CountingLoop, cfg);
        int store = program.AddressOf("top") + 2;
        Breakpoint point = engine.Breakpoints.AddCode(store);
        for (int round = 1; round <= 20; round++)
        {
            Assert.Equal(StopReason.Breakpoint, engine.Run(10_000));
            Assert.Same(point, engine.Breakpoints.LastHit);
            Assert.Equal(store, computer.Cpu.Pc);
            Assert.Equal(round, computer.Cpu.Registers[4]);
            Assert.Equal(round - 1, computer.Memory.ReadWord(100));
        }
        Assert.Equal(StopReason.Halted, engine.Run(10_000));
        Assert.Equal(20, point.HitCount);
    }

    [Fact]
    public void A_breakpoint_that_only_the_prefetch_touches_does_not_stop()
    {
        // The instruction after the loop is fetched again and again, but executed once.
        (Computer computer, GateEngine engine, ProgramWriter program) = Make(CountingLoop, Computer.PipeSwitch);
        Breakpoint point = engine.Breakpoints.AddCode(program.AddressOf("end"));
        Assert.Equal(StopReason.Breakpoint, engine.Run(10_000));
        Assert.Equal(1, point.HitCount);
        Assert.Equal(20, computer.Cpu.Registers[4]);
        Assert.Equal(0, computer.Cpu.Registers[1]);
    }

    [Fact]
    public void Conditions_and_both_engines_share_the_breakpoints()
    {
        (Computer computer, GateEngine engine, ProgramWriter program) = Make(CountingLoop);
        FastEngine fast = new FastEngine(computer);
        engine.Breakpoints = fast.Breakpoints;
        int store = program.AddressOf("top") + 2;
        fast.Breakpoints.AddCode(store, "A == 7");
        Assert.Equal(StopReason.Breakpoint, engine.Run(10_000));
        Assert.Equal(7, computer.Cpu.Registers[4]);
        fast.Breakpoints.Clear();
        fast.Breakpoints.AddCode(store);
        Assert.True(engine.Store());
        Assert.Equal(StopReason.Breakpoint, fast.Run(10_000));
        Assert.Equal(8, computer.Cpu.Registers[4]);

        // Going on from a stop of the other engine must not stop at the same place again. Above, it went the other way round.
        Assert.Equal(StopReason.Breakpoint, engine.Run(10_000));
        Assert.Equal(9, computer.Cpu.Registers[4]);
    }

    [Fact]
    public void A_watchpoint_stops_after_the_access()
    {
        (Computer computer, GateEngine engine, _) = Make(CountingLoop);
        engine.Breakpoints.AddData(101, 1, DataAccess.Write);
        Assert.Equal(StopReason.Watchpoint, engine.Run(10_000));
        Assert.Equal(1, computer.Memory.ReadWord(100));
        Assert.Equal(1, computer.Cpu.Registers[4]);
        Assert.Equal(20, computer.Cpu.Registers[1]);
        engine.Breakpoints.Clear();
        engine.Breakpoints.AddData(100, 2, DataAccess.Change, "A > 11");
        Assert.Equal(StopReason.Watchpoint, engine.Run(10_000));
        Assert.Equal(12, computer.Memory.ReadWord(100));
        engine.Breakpoints.Clear();
        engine.Breakpoints.AddPort(100);
        Assert.Equal(StopReason.Halted, engine.Run(10_000));
    }

    [Theory]
    [InlineData(DataAccess.Read)]
    [InlineData(DataAccess.Write)]
    [InlineData(DataAccess.Change)]
    public void An_exchange_reads_and_writes(DataAccess access)
    {
        (Computer computer, GateEngine engine, _) = Make((ProgramWriter w) => w.Mov(Reg.X, 5000).Mov(Reg.A, 7).R(Op.Swp, Reg.A, Reg.X).R(Op.Swp, Reg.B, Reg.X).Finish());
        engine.Breakpoints.AddData(5000, 2, access);
        Assert.Equal(StopReason.Watchpoint, engine.Run(10_000));
        Assert.Equal(7, computer.Memory.ReadWord(5000));
        Assert.Equal(0, computer.Cpu.Registers[4]);
        Assert.Equal(StopReason.Watchpoint, engine.Run(10_000));
        Assert.Equal(7, computer.Cpu.Registers[5]);
    }

    [Fact]
    public void Sleeping_is_skipped_without_a_trace()
    {
        (Computer exact, GateEngine slow, _) = Make(SleepingClock);
        (Computer skipping, GateEngine quick, _) = Make(SleepingClock);
        slow.SkipIdleCycles = false;
        foreach (int cycles in new[] { 300, 1, 777, 5000, 499, 12_345 })
        {
            Assert.Equal(slow.Run(cycles), quick.Run(cycles));
            Assert.Equal(exact.Cpu.Cycles, skipping.Cpu.Cycles);
            CpuState a = new CpuState();
            CpuState b = new CpuState();
            slow.Observe(a);
            quick.Observe(b);
            Assert.Equal(a.Registers, b.Registers);
            Assert.Equal(a.Pc, b.Pc);
            Assert.Equal(a.Instructions, b.Instructions);
            Assert.Equal(slow.Simulator.ReadRegister("u10/count"), quick.Simulator.ReadRegister("u10/count"));
            Assert.Equal(slow.Simulator.ReadRegister("u1/core/special/cyc"), quick.Simulator.ReadRegister("u1/core/special/cyc"));
        }
        Assert.InRange(exact.Cpu.Cycles, 18_900, 19_000);
        Assert.True(quick.SimulatedCycles < slow.SimulatedCycles / 4, $"{quick.SimulatedCycles} of {slow.SimulatedCycles}");
        Assert.True(slow.Interrupts > 30);
    }

    [Fact]
    public void A_machine_that_nothing_can_wake_returns_at_once_and_a_key_wakes_it()
    {
        (Computer computer, GateEngine engine, _) = Make((ProgramWriter w) =>
        {
            w.Mov(Reg.SP, 60_000).L(Op.Mov, Reg.A, Reg.A, 72_900).Special(Op.Mts, Reg.A, SpecialReg.Ivec).Mov(Reg.A, 3).I(Op.Out, Reg.A, Reg.A, 10).R(Op.Sei, Reg.A, (Reg)1);
            w.Label("sleep").Halt().To("sleep");
            w.At(72_900 - 99).I(Op.In, Reg.B, Reg.A, 27).I(Op.Out, Reg.A, Reg.A, 9).R(Op.Reti);
        });
        Assert.Equal(StopReason.Halted, engine.Run(100_000));
        Assert.True(computer.Cpu.Cycles < 200);
        computer.Keyboard.Press(65, 97);
        Assert.Equal(StopReason.Halted, engine.Run(100_000));
        Assert.True(engine.Store());
        Assert.Equal(97 + (65 * T3.TryteMod), computer.Cpu.Registers[5]);
        Assert.Equal(0, computer.Keyboard.Count);
        Assert.True(computer.Cpu.Halted);
    }

    [Fact]
    public void One_step_finishes_one_instruction()
    {
        (Computer computer, GateEngine engine, _) = Make(CountingLoop);
        for (int i = 1; i <= 62; i++)
        {
            Assert.Equal(StopReason.Budget, engine.StepInstruction());
            Assert.Equal(i, computer.Cpu.Instructions);
        }
        Assert.True(engine.Store());
        Assert.Equal(20, computer.Memory.ReadWord(100));
    }

    [Fact]
    public void An_engine_that_was_only_made_leaves_the_computer_alone()
    {
        (Computer computer, _, _) = Make(CountingLoop);
        computer.Interrupts.Pulse(InterruptController.DiskLine);
        GateEngine engine = new GateEngine(computer, new CpuOptions());
        Assert.False(engine.IsLive);
        Assert.Equal(1 << InterruptController.DiskLine, computer.Interrupts.Pending);
        engine.StepCycle();
        Assert.True(engine.IsLive);
        Assert.True(engine.Store());
        Assert.Equal(1 << InterruptController.DiskLine, computer.Interrupts.Pending);
    }

    [Fact]
    public void Power_requests_end_the_run()
    {
        (Computer computer, GateEngine engine, _) = Make((ProgramWriter w) => w.Mov(Reg.A, 2).I(Op.Out, Reg.A, Reg.A, 102).Label("wait").To("wait"));
        Assert.Equal(StopReason.Reset, engine.Run(10_000));
        computer.Reset();
        Assert.Equal(StopReason.Budget, engine.Run(5));
        Assert.Equal(StopReason.Reset, engine.Run(10_000));
    }

    [Theory]
    [InlineData(CircuitLevel.Gates)]
    [InlineData(CircuitLevel.Transistors)]
    public void Four_phases_make_one_cycle(CircuitLevel level)
    {
        (Computer whole, GateEngine cycles, _) = Make(CountingLoop);
        (Computer quarters, GateEngine phases, _) = Make(CountingLoop, level: level);
        int[] levels = [0, 1, 0, -1];
        for (int i = 0; i < 300; i++)
        {
            cycles.StepCycle();
            for (int phase = 0; phase < 4; phase++)
            {
                phases.StepPhase();
                Assert.Equal((phase + 1) % 4, phases.Phase);
                Assert.Equal(levels[phase], phases.Simulator.Get("CLK"));
                Assert.Equal(phase == 0 ? i : i + 1, quarters.Cpu.Cycles);
            }
            CpuState a = new CpuState();
            CpuState b = new CpuState();
            cycles.Observe(a);
            phases.Observe(b);
            Assert.Equal(a.Registers, b.Registers);
            Assert.Equal(a.Pc, b.Pc);
        }

        // Breaking off in the middle of a cycle loses nothing.
        phases.StepPhase();
        cycles.StepCycle();
        Assert.True(phases.Store());
        Assert.True(cycles.Store());
        Assert.Equal(whole.Cpu.Cycles, quarters.Cpu.Cycles);
        Assert.Equal(whole.Cpu.Registers, quarters.Cpu.Registers);
        Assert.Equal(whole.Memory.ReadWord(100), quarters.Memory.ReadWord(100));
    }

    [Fact]
    public void The_board_runs_on_transistors_too()
    {
        Lockstep run = new Lockstep("transistors", Lockstep.Image(DeviceProgram.Create(3, 12)), Computer.AllFeatures, 1, level: CircuitLevel.Transistors);
        run.Run(4000);
        run.HandBack();
        Assert.Empty(string.Join(' ', ((TransistorSimulator)run.Engine.Simulator).Faults().Select((CellFault f) => f.Node.Path + ": " + f.Problem)));
        Assert.True(run.Interrupts > 2);
        Assert.True(run.Instructions > 300, $"Only {run.Instructions} instructions.");
    }

    [Fact]
    public void The_carry_select_board_computes_the_same()
    {
        Lockstep run = new Lockstep("fast adder", Lockstep.Image(DeviceProgram.Create(4, 25)), Computer.AllFeatures, 2, new CpuOptions(FastAdder: true));
        run.Run(20_000);
        run.HandBack();
        Assert.True(run.Interrupts > 5);
    }
}
