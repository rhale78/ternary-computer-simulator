using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The engine is disturbed at every possible moment: by its host, by a reset, by a switch.</summary>
public sealed class GateEngineEdgeTests
{
    private static Computer Make(Action<ProgramWriter> write, int cfg = Computer.AllFeatures, int waits = 2)
    {
        TestMemory image = new TestMemory();
        ProgramWriter writer = new ProgramWriter(image);
        write(writer);
        writer.Finish();
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), WaitStates = waits, Switches = cfg, RandomSeed = 7 });
        Lockstep.Image(image)(computer.Memory);
        return computer;
    }

    /// <summary>The timer runs, but its line is not enabled, so it will never wake the processor.</summary>
    [Fact]
    public async Task A_step_ends_when_the_only_timer_is_masked()
    {
        Computer computer = Make((ProgramWriter w) => w.Mov(Reg.A, 500).I(Op.Out, Reg.A, Reg.A, 19).Mov(Reg.A, 1).I(Op.Out, Reg.A, Reg.A, 20).R(Op.Sei, Reg.A, (Reg)1).Halt());
        GateEngine engine = new GateEngine(computer, new CpuOptions());
        Task<StopReason> steps = Task.Run(() =>
        {
            StopReason reason = StopReason.Budget;
            for (int i = 0; i < 10 && reason == StopReason.Budget; i++)
            {
                reason = engine.StepInstruction();
            }
            return reason;
        });
        Assert.Same(steps, await Task.WhenAny(steps, Task.Delay(TimeSpan.FromSeconds(20))));
        Assert.Equal(StopReason.Halted, await steps);
        Assert.Equal(6, computer.Cpu.Instructions);

        // Run lets the time pass all the same, like the fast engine.
        long cycles = computer.Cpu.Cycles;
        Assert.Equal(StopReason.Halted, engine.Run(5000));
        Assert.Equal(cycles + 5000, computer.Cpu.Cycles);
    }

    /// <summary>A snapshot is loaded while the clock stands in the middle of a cycle. The old program must not touch the new machine any more.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void A_replaced_computer_gets_nothing_from_the_interrupted_cycle(int phases)
    {
        static void Program(ProgramWriter w)
        {
            w.Mov(Reg.A, 7).L(Op.Sta, Reg.A, Reg.A, 100).I(Op.Out, Reg.A, Reg.A, 100).L(Op.Sta, Reg.A, Reg.A, 102).Halt();
        }

        byte[] fresh = Snapshot.Save(Make(Program));
        for (int cycles = 0; cycles < 40; cycles++)
        {
            foreach (int way in new[] { 0, 1, 2 })
            {
                Computer computer = Make(Program);
                GateEngine engine = new GateEngine(computer, new CpuOptions());
                for (int i = 0; i < cycles; i++)
                {
                    engine.StepCycle();
                }
                for (int i = 0; i < phases; i++)
                {
                    engine.StepPhase();
                }
                Snapshot.Restore(computer, fresh);
                long expected = 0;
                if (way == 1)
                {
                    engine.StepCycle();
                    expected = 1;
                }
                else if (way == 2)
                {
                    engine.StepPhase();
                    Assert.Equal(1, engine.Phase);
                    engine.StepPhase();
                    expected = 1;
                }
                CpuState seen = new CpuState();
                engine.Observe(seen);
                string where = $"cycle {cycles}, way {way}";
                Assert.True(expected == seen.Cycles, $"{where}: {seen.Cycles} cycles");
                Assert.True(seen.Pc == MemorySystem.RomCentre, $"{where}: PC {seen.Pc}");
                Assert.True(computer.Memory.ReadWord(100) == 0 && computer.Memory.ReadWord(102) == 0, where + ": a store came through");
                Assert.Equal(0, computer.System.PostCode);
                Assert.Equal(StopReason.Halted, engine.Run(1000));
                Assert.Equal(7, computer.Memory.ReadWord(102));
            }
        }
    }

    /// <summary>Each IN takes one key, also when somebody moves the wait-state switches while the key is on its way.</summary>
    [Fact]
    public void A_computer_with_other_caches_is_refused()
    {
        // The processor would keep what lies in the upper RAM and nobody would tell it when a device changes that, or the engines would disagree about time.
        foreach (bool large in new[] { false, true })
        {
            Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), LargeCache = !large });
            GateEngine engine = new GateEngine(computer, new CpuOptions(LargeCache: large));
            Assert.Throws<InvalidOperationException>(engine.Load);
            Assert.Throws<InvalidOperationException>(engine.Reset);
            computer.LargeCache = large;
            engine.Load();
        }
    }

    [Fact]
    public void A_computer_with_another_page_guard_is_refused()
    {
        foreach (bool large in new[] { false, true })
        {
            Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), LargeGuard = !large });
            GateEngine engine = new GateEngine(computer, new CpuOptions(LargeGuard: large));
            Assert.Throws<InvalidOperationException>(engine.Load);
            computer.LargeGuard = large;
            engine.Load();
        }
    }

    [Fact]
    public void Moving_the_wait_switches_does_not_read_a_port_twice()
    {
        foreach ((int before, int after) in new[] { (0, 2), (2, 0), (2, 5), (8, 1), (1, 8) })
        {
            for (int moment = 0; moment < 50; moment++)
            {
                Computer computer = Make((ProgramWriter w) =>
                {
                    foreach (Reg register in new[] { Reg.A, Reg.B, Reg.C, Reg.D, Reg.E })
                    {
                        w.I(Op.In, register, Reg.A, 27);
                    }
                    w.R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
                }, waits: before);
                for (int key = 1; key <= 9; key++)
                {
                    computer.Keyboard.Press(key);
                }
                GateEngine engine = new GateEngine(computer, new CpuOptions());
                engine.Run(moment);
                computer.WaitStates = after;
                engine.Run(3);
                computer.WaitStates = before;
                Assert.Equal(StopReason.Halted, engine.Run(1000));
                Assert.True(engine.Store());
                int[] keys = computer.Cpu.Registers[4..9].Select((int word) => word / T3.TryteMod).ToArray();
                Assert.True(keys.SequenceEqual([1, 2, 3, 4, 5]) && computer.Keyboard.Count == 4,
                    $"from {before} to {after} after {moment} cycles: keys {string.Join(' ', keys)}, {computer.Keyboard.Count} left");
            }
        }
    }

    /// <summary>The registers of the disk are locked as long as STATUS says busy, up to and including the last cycle of the transfer.</summary>
    [Fact]
    public void A_write_in_any_cycle_of_a_transfer_agrees_with_the_status_of_that_cycle()
    {
        // 2026-12-26: later writes, because the processor had 162 cycles after every burst and the transfer took 1,630. 2027-01-01: 81 cycles, and it takes 982.
        bool[] seen = new bool[2];
        for (int wait = 0; wait < 60; wait++)
        {
            TestMemory image = new TestMemory();
            ProgramWriter w = new ProgramWriter(image);
            w.Mov(Reg.A, 1).I(Op.Out, Reg.A, Reg.A, 57).I(Op.Out, Reg.A, Reg.A, 56).Mov(Reg.B, 9).I(Op.Out, Reg.A, Reg.A, 54).L(Op.Mov, Reg.FP, Reg.A, 250 + (5 * wait)).Label("wait").To("wait", Op.Djnz, Cond.AL, Form.I, Reg.FP);
            for (int i = 0; i < wait % 4; i++)
            {
                w.R(Op.Nop);
            }
            w.I(Op.Out, Reg.B, Reg.A, 55).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
            w.Finish();
            Computer computer = new Computer(new ComputerOptions { Disk = new TestDisk(40, 5), Time = new FixedTime(), WaitStates = 0, Switches = Computer.AllFeatures });
            Lockstep.Image(image)(computer.Memory);
            GateEngine engine = new GateEngine(computer, new CpuOptions());
            int[] port = engine.Design.Find("u1").PortNets("A").ToArray();
            int[] direction = engine.Design.Find("u1").PortNets("RW").ToArray();
            int[] space = engine.Design.Find("u1").PortNets("SPACE").ToArray();
            for (int i = 0; i < 5000 && engine.Simulator.Get("HALTED") < 0; i++)
            {
                bool writes = engine.Simulator.Read(port) == 55 && engine.Simulator.Read(direction) < 0 && engine.Simulator.Read(space) < 0;
                bool busy = engine.ReadDevices().Disk.Status == DiskController.Busy;
                Assert.Equal(StopReason.Budget, engine.StepCycle());
                if (writes)
                {
                    seen[busy ? 1 : 0] = true;
                    int sector = engine.ReadDevices().Disk.Sector;
                    Assert.True(busy != (sector == 9), $"after {wait} rounds: busy {busy}, sector {sector}");
                }
            }
        }
        Assert.Equal([true, true], seen);
    }

    /// <summary>
    /// The first move of a transfer takes the place that the program stores to. A store before that move is covered by a sector from the disk and goes
    /// to the disk with a sector that is written. A store after it stays in memory and does not come to the disk.
    /// 2026-12-26: until then a sector moved in one moment, and a store could meet its last cycle. Now nobody but the chip has the bus then.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_store_comes_before_or_after_the_move_of_its_row(int command)
    {
        bool[] seen = new bool[2];
        for (int wait = 0; wait < 60; wait++)
        {
            TestMemory image = new TestMemory();
            ProgramWriter w = new ProgramWriter(image);
            w.L(Op.Mov, Reg.X, Reg.A, 40_000).L(Op.Mov, Reg.A, Reg.A, 39_999).I(Op.Out, Reg.A, Reg.A, 56).Mov(Reg.A, 1).I(Op.Out, Reg.A, Reg.A, 57).Mov(Reg.B, 77);
            w.Mov(Reg.A, command).I(Op.Out, Reg.A, Reg.A, 54).Mov(Reg.FP, 25).Label("wait").To("wait", Op.Djnz, Cond.AL, Form.I, Reg.FP);
            for (int i = 0; i < wait; i++)
            {
                w.R(Op.Nop);
            }
            w.R(Op.Stt, Reg.B, Reg.X).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
            w.Finish();
            TestDisk disk = new TestDisk(40, 5);
            short old = disk.Content[1];
            Computer computer = new Computer(new ComputerOptions { Disk = disk, Time = new FixedTime(), WaitStates = 0, Switches = Computer.AllFeatures });
            Lockstep.Image(image)(computer.Memory);
            GateEngine engine = new GateEngine(computer, new CpuOptions());
            int[] port = engine.Design.Find("u1").PortNets("A").ToArray();
            int[] direction = engine.Design.Find("u1").PortNets("RW").ToArray();
            int before = computer.Memory.ReadTryte(40_000);
            int[] lent = engine.Design.Find("u1").PortNets("LENT").ToArray();
            bool isEarly = false;
            for (int i = 0; i < 2000 && (engine.Simulator.Get("HALTED") < 0 || engine.ReadDevices().Disk.Status == DiskController.Busy); i++)
            {
                if (engine.Simulator.Read(lent) < 0 && engine.Simulator.Read(port) == 40_000 && engine.Simulator.Read(direction) < 0)
                {
                    DiskState transfer = engine.ReadDevices().Disk;
                    isEarly = transfer.Address == 39_999;
                    seen[isEarly ? 1 : 0] = true;
                }
                Assert.Equal(StopReason.Budget, engine.StepCycle());
            }
            Assert.True(engine.Store());
            if (command == 1)
            {
                Assert.Equal(isEarly ? old : 77, computer.Memory.ReadTryte(40_000));
            }
            else
            {
                Assert.Equal(isEarly ? 77 : before, disk.Content[1]);
            }
        }
        Assert.Equal([true, true], seen);
    }

    private static void Loop(ProgramWriter w)
    {
        w.Mov(Reg.A, 0).Label("top").I(Op.Add, Reg.A, Reg.A, 1).R(Op.Nop).To("top");
    }

    /// <summary>The host switches engines many times while the program runs. A stop in the past says nothing about the present.</summary>
    [Fact]
    public void An_old_stop_does_not_hide_a_breakpoint_after_a_change_of_engine()
    {
        Computer computer = Make(Loop);
        FastEngine fast = new FastEngine(computer);
        GateEngine gates = new GateEngine(computer, new CpuOptions()) { Breakpoints = fast.Breakpoints };
        int top = MemorySystem.RomCentre + 2;
        Breakpoint point = fast.Breakpoints.AddCode(top);
        Assert.Equal(StopReason.Breakpoint, fast.Run(1000));
        for (int round = 1; round < 20; round++)
        {
            // The program is brought to the breakpoint again, but not by running into it.
            point.Enabled = false;
            fast.Step();
            while (computer.Cpu.Pc != top)
            {
                fast.Step();
            }
            point.Enabled = true;
            Assert.Equal(round, computer.Cpu.Registers[4]);
            Assert.Equal(StopReason.Breakpoint, gates.Run(1000));
            Assert.Equal(round, computer.Cpu.Registers[4]);
            Assert.True(gates.Store());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Going_on_with_the_other_engine_does_not_stop_at_the_same_visit_twice(bool gatesFirst)
    {
        Computer computer = Make(Loop);
        FastEngine fast = new FastEngine(computer);
        GateEngine gates = new GateEngine(computer, new CpuOptions()) { Breakpoints = fast.Breakpoints };
        fast.Breakpoints.AddCode(MemorySystem.RomCentre + 2);
        bool onGates = gatesFirst;
        for (int round = 0; round < 30; round++)
        {
            Assert.Equal(StopReason.Breakpoint, onGates ? gates.Run(1000) : fast.Run(1000));
            Assert.Equal(round, computer.Cpu.Registers[4]);
            Assert.True(gates.Store());
            onGates = !onGates;
        }
    }

    /// <summary>The button on the board, not the engine's shortcut: whatever the processor is doing, it starts again and nothing half done reaches memory.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(Computer.AllFeatures, 2)]
    [InlineData(Computer.PipeSwitch, 8)]
    public void The_reset_line_works_at_any_moment(int cfg, int waits)
    {
        TestMemory image = DeviceProgram.Create(11, 6);
        Design design = Board.Elaborate(new CpuOptions());
        InstanceNode[] flops = Leaves(design.Root).Where((InstanceNode n) => n.Cell is FlopDef && !n.Path.StartsWith("u2/reset", StringComparison.Ordinal)).ToArray();
        Assert.Equal(design.FlopCount - 2, flops.Length);
        Random random = new Random(cfg + waits);
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), Disk = new TestDisk(40, 5), HostFiles = new TestFiles(), WaitStates = waits, Switches = cfg, RandomSeed = 7 });
        Lockstep.Image(image)(computer.Memory);
        GateEngine engine = new GateEngine(computer, new CpuOptions());
        ICircuitSimulator simulator = engine.Simulator;
        for (int round = 0; round < 60; round++)
        {
            engine.Run(random.Next(1, 1500));
            simulator.Set("RST", 1);
            int length = random.Next(1, 4);
            for (int i = 0; i < length; i++)
            {
                simulator.Step();
                Assert.False(simulator.HasConflict);
                Assert.True(i == 0 || simulator.Read(design.Find("u1").PortNets("RW")) == 0, "The bus is not idle.");
            }
            simulator.Set("RST", -1);
            simulator.Settle();
            for (int i = 0; simulator.Read(design.Find("u2").PortNets("RESET")) > 0; i++)
            {
                Assert.True(i < 5);
                simulator.Step();
            }
            foreach (InstanceNode flop in flops)
            {
                if (((FlopDef)flop.Cell).ResetTo is int level)
                {
                    Assert.True(level == simulator.Read(flop.PortNets("Q")), $"{flop.Path} is not reset in round {round}.");
                }
            }
            Assert.All(engine.InstructionCache.Concat(engine.DataCache), (TernarySim.Hardware.Cpu.CacheSram bank) => Assert.DoesNotContain(bank.Tags.ToArray(), (short tag) => tag > 3280));
            CpuState seen = new CpuState();
            engine.Observe(seen);
            Assert.Equal(MemorySystem.RomCentre, seen.Pc);
            Assert.Equal(new int[9], seen.Registers);
            Assert.Equal((0, 0, -1, cfg), (seen.S, seen.C, seen.I, seen.Cfg));
        }
    }

    /// <summary>The engine's reset at every cycle and phase, also during transfers and with a key on its way: the program then runs as if nothing had been before.</summary>
    [Fact]
    public void After_a_reset_at_any_moment_the_program_takes_the_same_time()
    {
        TestMemory image = BorderProgram.Create(5, 12, false);
        long expected = 0;
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), Disk = new TestDisk(40, 5), HostFiles = new TestFiles(), WaitStates = 2, RandomSeed = 7 });
        GateEngine engine = new GateEngine(computer, new CpuOptions());
        for (int round = 0; round < 80; round++)
        {
            for (int i = 0; i < (round * 7) % 143; i++)
            {
                engine.StepCycle();
            }
            for (int i = 0; i < round % 4; i++)
            {
                engine.StepPhase();
            }
            engine.Reset();
            Assert.Equal(0, engine.Phase);
            Lockstep.Image(image)(computer.Memory);
            Assert.Equal(StopReason.Halted, engine.Run(1_000_000));
            Assert.True(engine.Store());
            expected = round == 0 ? computer.Cpu.Cycles : expected;
            Assert.True(expected == computer.Cpu.Cycles, $"round {round}: {computer.Cpu.Cycles} cycles, not {expected}");
        }
    }

    [Theory]
    [InlineData(1, StopReason.PowerOff)]
    [InlineData(2, StopReason.Reset)]
    public void Nothing_happens_after_the_power_switch(int command, StopReason expected)
    {
        foreach (int cfg in new[] { 0, Computer.PipeSwitch, Computer.AllFeatures })
        {
            Computer computer = Make((ProgramWriter w) =>
            {
                w.Mov(Reg.A, command).Label("again").I(Op.Out, Reg.A, Reg.A, 102).L(Op.Sta, Reg.A, Reg.A, 100).I(Op.Out, Reg.A, Reg.A, 100).To("again");
            }, cfg);
            GateEngine engine = new GateEngine(computer, new CpuOptions());
            Assert.Equal(expected, engine.Run(1000));
            long cycles = computer.Cpu.Cycles;
            Assert.Equal(expected, engine.Run(1000));
            Assert.Equal(expected, engine.StepCycle());
            Assert.Equal(expected, engine.StepPhase());
            Assert.Equal(expected, engine.StepInstruction());
            Assert.Equal((cycles, 0, 0), (computer.Cpu.Cycles, computer.Memory.ReadWord(100), computer.System.PostCode));
            computer.Reset();
            Assert.Equal(StopReason.Budget, engine.Run(3));
            Assert.Equal(expected, engine.Run(1000));
            Assert.Equal(cycles, computer.Cpu.Cycles);
        }
    }

    /// <summary>Keys and mouse movements that arrive in any phase of the clock, on either engine and between them, are each seen once and in order.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(Computer.AllFeatures, 2)]
    [InlineData(Computer.PipeSwitch + Computer.ForwardSwitch, 5)]
    public void No_key_is_lost_or_seen_twice(int cfg, int waits)
    {
        const int Keys = 60_000;
        Computer computer = Make((ProgramWriter w) =>
        {
            w.Mov(Reg.SP, 50_000).L(Op.Mov, Reg.A, Reg.A, 72_900).Special(Op.Mts, Reg.A, SpecialReg.Ivec).L(Op.Mov, Reg.X, Reg.A, Keys).Mov(Reg.D, 0);
            w.Mov(Reg.A, 3 + 27).I(Op.Out, Reg.A, Reg.A, 10).R(Op.Sei, Reg.A, (Reg)1);
            w.Label("work").I(Op.Mul, Reg.C, Reg.C, 41).R(Op.Stm, Reg.C, Reg.SP).R(Op.Ldp, Reg.C, Reg.SP).I(Op.Add, Reg.C, Reg.C, 7).To("work");
            w.At(72_900 - 99).To("key", Op.Jmp, Cond.AL, Form.L).At(72_900 - 117).To("mouse", Op.Jmp, Cond.AL, Form.L).At(73_000);
            w.Label("key").I(Op.In, Reg.B, Reg.A, 27).R(Op.Stp, Reg.B, Reg.X).Mov(Reg.A, 3).I(Op.Out, Reg.A, Reg.A, 9).R(Op.Reti);
            w.Label("mouse").I(Op.In, Reg.B, Reg.A, 40).R(Op.Add, Reg.D, Reg.B).Mov(Reg.A, 27).I(Op.Out, Reg.A, Reg.A, 9).R(Op.Reti);
        }, cfg, waits);
        GateEngine gates = new GateEngine(computer, new CpuOptions());
        FastEngine fast = new FastEngine(computer);
        Random random = new Random(waits);
        List<int> pressed = new List<int>();
        int moves = 0;
        for (int i = 0; i < 6000; i++)
        {
            if (random.Next(12) == 0)
            {
                pressed.Add(random.Next(1, 122));
                Assert.True(computer.Keyboard.Press(pressed[^1]));
            }
            if (random.Next(25) == 0)
            {
                computer.Mouse.Update(++moves % 80, 0, 0, 0, 0);
            }
            switch (random.Next(5))
            {
                case 0 or 1:
                    gates.StepPhase();
                    break;
                case 2:
                    gates.Run(random.Next(1, 40));
                    break;
                case 3:
                    gates.StepInstruction();
                    break;
                default:
                    if (random.Next(5) == 0)
                    {
                        Assert.True(gates.Store());
                        fast.Run(random.Next(1, 60));
                    }
                    break;
            }
        }
        gates.Run(20_000);
        Assert.True(gates.Store());
        int[] seen = Enumerable.Range(0, pressed.Count + 1).Select((int i) => computer.Memory.ReadWord(Keys + (2 * i)) / T3.TryteMod).ToArray();
        // One more request may be answered with 0 after the queue is empty: the line was latched again before the last key was taken.
        Assert.Equal([.. pressed, 0], seen);
        Assert.Equal(moves, computer.Cpu.Registers[7]);
        Assert.Equal(0, computer.Keyboard.Count);
    }

    private static IEnumerable<InstanceNode> Leaves(InstanceNode node)
    {
        return node.Children.Count == 0 ? [node] : node.Children.SelectMany(Leaves);
    }
}
