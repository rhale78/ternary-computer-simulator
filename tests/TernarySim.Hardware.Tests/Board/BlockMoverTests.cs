using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>U19 in gates against the device of the fast engine: the same memory, the same registers and the same clock cycles.</summary>
public sealed class BlockMoverTests
{
    private const int Vectors = 72_900;
    private const int Log = 3000;
    private const int Area = 4800;
    private const int AreaSize = 2400;
    private const int DiskArea = 9000;

    /// <summary>
    /// What the processor itself reads and writes at any time. 2026-12-31: that was in the middle of the area. Now the program goes on while another chip has the bus,
    /// and what it sees of memory that is moving at that moment is not defined. It looks at the area only when everybody is done.
    /// </summary>
    private const int Private = 13_000;
    private const int Upper = RandomProgram.Upper;

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(8)]
    public void Both_engines_need_the_same_cycles(int waits)
    {
        Compare(waits, 1000 * waits, 40);
    }

    /// <summary>Two chips that come first one after the other, and a loan that begins while HLT still waits behind a multiplication.</summary>
    [Fact]
    public void Programs_that_once_differed_need_the_same_cycles()
    {
        int[] programs = [383, 269, 395, 41, 105];
        Compare(0, 200_000, programs.Length, only: programs);
    }

    /// <summary>Everything that is moved, looked for and drawn lies in the upper RAM, whose bytes the large caches keep and the small ones never do.</summary>
    [Theory]
    [InlineData(0, true, Upper)]
    [InlineData(2, true, Upper)]
    [InlineData(5, true, 0)]
    [InlineData(2, false, Upper)]
    public void Both_engines_need_the_same_cycles_with_both_caches(int waits, bool large, int block)
    {
        Compare(waits, 30_000 + (1000 * waits), 28, large, block);
    }

    [Theory]
    [Trait("Kind", "Long")]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    public void Hundreds_of_programs_need_the_same_cycles(int waits)
    {
        Compare(waits, 200_000 + (1000 * waits), 480);
    }

    /// <summary>The machine changes from one engine to the other again and again, also in the middle of a burst.</summary>
    [Theory]
    [InlineData(0, false, 0)]
    [InlineData(2, false, 0)]
    [InlineData(2, true, 0)]
    [InlineData(2, true, Upper)]
    public void The_engines_can_take_over_from_each_other_during_a_transfer(int waits, bool large, int block)
    {
        int busy = 0;
        int bursts = 0;
        Parallel.For(0, 40, new ParallelOptions { MaxDegreeOfParallelism = 6 }, (int index) =>
        {
            int seed = 50_000 + (100 * waits) + index;
            TestMemory image = Program(seed, interrupts: false, watchesClock: false, block);
            Computer one = Create(image, index % 32, waits, seed, large, block);
            Assert.Equal(StopReason.Halted, new FastEngine(one).Run(1_000_000));
            Computer two = Create(image, index % 32, waits, seed, large, block);
            FastEngine fast = new FastEngine(two);
            GateEngine gates = new GateEngine(two, new CpuOptions(LargeCache: large));
            Random random = new Random(seed);
            bool onGates = false;
            for (int turn = 0; turn < 5000; turn++)
            {
                StopReason reason = onGates ? gates.Run(random.Next(1, 300)) : fast.Run(random.Next(1, 300));
                Assert.False(gates.Simulator.HasConflict, $"seed {seed}: two drivers fight on a wire.");
                if (reason == StopReason.Halted)
                {
                    break;
                }
                if (onGates)
                {
                    Interlocked.Add(ref bursts, gates.ReadDevices().Mover.Owns ? 1 : 0);
                    if (random.Next(3) == 0)
                    {
                        gates.Rewind();
                    }
                    else
                    {
                        Assert.True(gates.Store());
                    }
                }
                Interlocked.Add(ref busy, two.Dma.IsBusy ? 1 : 0);
                onGates = !onGates;
            }
            Assert.True(!onGates || gates.Store());
            Assert.True(two.Cpu.Halted, $"seed {seed} did not end");
            Assert.True(one.Memory.Ram.AsSpan().SequenceEqual(two.Memory.Ram) && one.Memory.Upper.SequenceEqual(two.Memory.Upper), $"seed {seed}: memory differs");
            Assert.True(one.Cpu.Registers.SequenceEqual(two.Cpu.Registers), $"seed {seed}: {string.Join(' ', one.Cpu.Registers)} and {string.Join(' ', two.Cpu.Registers)}");
            Assert.Equal(one.Dma.State, two.Dma.State);
            Assert.True(Differs(one, two, isExact: false) is null, $"seed {seed}: {Differs(one, two, isExact: false)}");
        });
        Assert.True(busy > 100, $"Only {busy} hand-overs during a transfer.");
        Assert.True(bursts > 30, $"Only {bursts} of them in the middle of a burst.");
    }

    /// <summary>The debug connector asks for the bus at any time. It never gets it during a burst, and the transfer waits while the connector has it.</summary>
    [Fact]
    public void The_debug_connector_and_the_block_mover_share_the_request_wire()
    {
        Computer computer = Create(new TestMemory(), 31, 2, 1);
        Start(computer, Area, Area + 1000, 900);
        computer.Cpu.Halted = true;
        GateEngine gates = new GateEngine(computer, new CpuOptions());
        gates.Load();
        ICircuitSimulator board = gates.Simulator;
        Random random = new Random(3);
        int longest = 0;
        int waited = 0;
        int granted = 0;
        for (int cycle = 0; cycle < 6000; cycle++)
        {
            if (random.Next(60) == 0)
            {
                board.Set("STOP", board.Get("STOP") > 0 ? -1 : 1);
                board.Settle();
            }
            bool owns = gates.ReadDevices().Mover.Owns;
            Assert.False(owns && board.Get("STOPPED") > 0, "STOPPED is + although the block mover has the bus.");
            Assert.False(board.HasConflict);
            waited = board.Get("STOP") > 0 && board.Get("STOPPED") < 0 ? waited + 1 : 0;
            longest = Math.Max(longest, waited);
            granted += board.Get("STOPPED") > 0 ? 1 : 0;
            board.Step();
        }
        Assert.False(gates.ReadDevices().Mover.Status > 0, "The transfer has not come to its end.");
        Assert.True(computer.Memory.Ram.AsSpan(MemorySystem.RamMax + Area, 900).SequenceEqual(computer.Memory.Ram.AsSpan(MemorySystem.RamMax + Area + 1000, 900)));
        Assert.True(granted > 1000);
        Assert.True(longest is > 100 and <= 164, $"The connector waited {longest} cycles.");
    }

    [Theory]
    [InlineData(1, 90)]
    [InlineData(13, 60)]
    [InlineData(-8, 90)]
    public void The_switches_in_the_circuit_do_the_same_as_the_gates(int control, int cycles)
    {
        Computer[] computers = [Create(new TestMemory(), 31, 0, 1), Create(new TestMemory(), 31, 0, 1)];
        foreach (Computer computer in computers)
        {
            // The last of 47 trytes is the one that is looked for, or the first difference.
            computer.Memory.Ram.AsSpan(MemorySystem.RamMax + Area, control == -8 ? 46 : 0).CopyTo(computer.Memory.Ram.AsSpan(MemorySystem.RamMax + Area + 300));
            computer.WritePort(-10, computer.Memory.ReadTryte(Area + 46));
            Start(computer, Area, Area + 300, 47, control);
            computer.Cpu.Halted = true;
        }
        GateEngine[] engines = [new GateEngine(computers[0], new CpuOptions()), new GateEngine(computers[1], new CpuOptions(), CircuitLevel.Transistors)];
        for (int cycle = 0; cycle < cycles; cycle++)
        {
            foreach (GateEngine engine in engines)
            {
                engine.StepCycle();
                Assert.False(engine.Simulator.HasConflict, $"cycle {cycle}, {engine.Level}");
            }
            Assert.Equal(engines[0].ReadDevices().Mover, engines[1].ReadDevices().Mover);
            Assert.Equal(engines[0].Simulator.Read(engines[0].Design.Find("u1").PortNets("A")), engines[1].Simulator.Read(engines[1].Design.Find("u1").PortNets("A")));
        }
        Assert.False(engines[0].ReadDevices().Mover.Status > 0);
        Assert.Equal(control == 1 ? 0 : 1, engines[0].ReadDevices().Mover.Found);
        Assert.True(computers[0].Memory.Ram.AsSpan().SequenceEqual(computers[1].Memory.Ram));
    }

    [Fact]
    public void The_carry_select_board_moves_the_same()
    {
        TestMemory image = Program(77, interrupts: true, watchesClock: true);
        Computer one = Create(image, 31, 2, 77);
        Assert.Equal(StopReason.Halted, new FastEngine(one).Run(1_000_000));
        Computer two = Create(image, 31, 2, 77);
        GateEngine gates = new GateEngine(two, new CpuOptions(true));
        Assert.Equal(StopReason.Halted, gates.Run(1_000_000));
        Assert.True(gates.Store());
        Assert.True(one.Memory.Ram.AsSpan().SequenceEqual(two.Memory.Ram));
        Assert.Equal(one.Cpu.Registers, two.Cpu.Registers);
    }

    /// <summary>Every width of a move and every lane, with what is looked for in all lanes that do not belong to the move.</summary>
    [Fact]
    public void The_gates_find_what_the_model_finds()
    {
        int found = 0;
        for (int count = 1; count <= 6; count++)
        {
            for (int place = 0; place <= count; place++)
            {
                foreach (int control in new[] { 13, -5, -8, 10 })
                {
                    Computer computer = Create(new TestMemory(), 31, 0, 1);
                    bool equal = control > 0;
                    for (int i = -3; i < 9; i++)
                    {
                        bool wanted = i < 0 || i >= count || i == place;
                        computer.Memory.WriteTryte(Area + i, wanted == equal ? 0 : 1);
                        computer.Memory.WriteTryte(Area + 100 + i, 0);
                    }
                    Start(computer, Area, Area + 100, count, control);
                    computer.Cpu.Halted = true;
                    GateEngine gates = new GateEngine(computer, new CpuOptions());
                    gates.Run(60);
                    DmaState mover = gates.ReadDevices().Mover;
                    Assert.Equal((0, place), (mover.Status, mover.Source - mover.Found - Area));
                    Assert.Equal(place < count, mover.Found > 0);
                    found += mover.Found;
                }
            }
        }
        Assert.True(found > 100);
    }

    [Fact]
    public void Every_module_is_small_enough_to_look_at()
    {
        Queue<ModuleDef> pending = new Queue<ModuleDef>([BlockMoverChip.Module.Value]);
        HashSet<string> seen = new HashSet<string>();
        while (pending.TryDequeue(out ModuleDef? module))
        {
            if (module.VectorOf is not null || !seen.Add(module.Name))
            {
                continue;
            }
            Assert.True(module.Instances.Count is >= 3 and <= 40, $"{module.Name} has {module.Instances.Count} parts.");
            Assert.True(module.Doc.Length > 100, $"{module.Name} explains too little.");
            foreach (ModuleDef part in module.Instances.Select((InstanceDef i) => i.Cell).OfType<ModuleDef>())
            {
                pending.Enqueue(part);
            }
        }
        Assert.True(seen.Count > 10);
    }

    /// <param name="only">Numbers of programs, when it is not all from the first one on.</param>
    private static void Compare(int waits, int firstSeed, int programs, bool large = false, int block = 0, int[]? only = null)
    {
        Lock gate = new Lock();
        List<string> wrong = [];
        long lent = 0;
        Parallel.ForEach(only ?? [.. Enumerable.Range(0, programs)], new ParallelOptions { MaxDegreeOfParallelism = 6 }, (int index) =>
        {
            int seed = firstSeed + index;
            int features = index % 32;
            TestMemory image = Program(seed, interrupts: index % 3 != 0, watchesClock: true, block, spoilsA: only is not null);
            Computer one = Create(image, features, waits, seed, large, block);
            FastEngine fast = new FastEngine(one);
            StopReason modelEnds;
            try
            {
                modelEnds = fast.Run(1_000_000);
            }
            catch (InvalidOperationException e)
            {
                lock (gate)
                {
                    wrong.Add($"seed {seed} features {features}: {e.Message}");
                }
                return;
            }
            Computer two = Create(image, features, waits, seed, large, block);
            GateEngine gates = new GateEngine(two, new CpuOptions(LargeCache: large)) { SkipIdleCycles = seed % 2 == 0 };
            StopReason circuitEnds = gates.Run(1_000_000);
            bool conflict = gates.Simulator.HasConflict;
            Assert.True(gates.Store());
            long[] model = fast.Statistics.CyclesByCause();
            long[] circuit = Enum.GetValues<CycleCause>().Select((CycleCause cause) => gates.Causes[cause]).ToArray();
            // The circuits run on for a moment after the last HLT.
            circuit[(int)CycleCause.Asleep] -= circuit.Sum() - model.Sum();
            foreach (long[] causes in new[] { model, circuit })
            {
                // When HLT meets an interrupt that already waits, the engines draw the line between the two at different places. That was so before U19.
                causes[(int)CycleCause.Trap] += causes[(int)CycleCause.Asleep];
                causes[(int)CycleCause.Asleep] = 0;
            }
            Interlocked.Add(ref lent, model[(int)CycleCause.Lent]);
            int[] log = Read(one.Memory);
            int[] logOnGates = Read(two.Memory);
            int same = log.Zip(logOnGates).TakeWhile(((int Fast, int Gates) pair) => pair.Fast == pair.Gates).Count();
            string problem = modelEnds != StopReason.Halted || circuitEnds != StopReason.Halted ? $"ended with {modelEnds}, on gates {circuitEnds}"
                : conflict ? "two drivers fight on a wire"
                : same < log.Length ? $"note {same}: {log[same]}, on gates {logOnGates[same]}"
                : !one.Cpu.Registers.SequenceEqual(two.Cpu.Registers) ? $"registers {string.Join(' ', one.Cpu.Registers)}, on gates {string.Join(' ', two.Cpu.Registers)}"
                : !one.Memory.Ram.AsSpan().SequenceEqual(two.Memory.Ram) || !one.Memory.Upper.SequenceEqual(two.Memory.Upper) ? "memory differs: " + string.Join(", ", Enumerable.Range(-MemorySystem.RamMax, 2 * MemorySystem.RamMax).Where((int a) => one.Memory.ReadTryte(a) != two.Memory.ReadTryte(a)).Take(8).Select((int a) => $"{a} is {one.Memory.ReadTryte(a)}, on gates {two.Memory.ReadTryte(a)}"))
                : Differs(one, two) is string difference ? difference
                : one.Dma.State != two.Dma.State ? $"{one.Dma.State}, on gates {two.Dma.State}"
                : !model.SequenceEqual(circuit) ? $"causes {string.Join(' ', model)}, on gates {string.Join(' ', circuit)}" : "";
            if (problem != "")
            {
                lock (gate)
                {
                    wrong.Add($"seed {seed} features {features}: {problem}");
                }
            }
        });
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {programs} differ\n{string.Join('\n', wrong.OrderBy((string w) => w.Length).Take(12))}");
        Assert.True(lent > programs * 200, $"The bus was away for only {lent} cycles.");
    }

    /// <summary>Compares the disk, its controller, and the frames that were sent.</summary>
    /// <param name="isExact">Both took the same cycles. Otherwise a counter that is not in use may stand somewhere else, depending on who had the bus in the last cycle.</param>
    private static string? Differs(Computer one, Computer two, bool isExact = true)
    {
        DiskState disk = one.Disk.State with { Buffer = [] };
        DiskState diskOnGates = two.Disk.State with { Buffer = [] };
        diskOnGates = isExact || diskOnGates.Status > 0 ? diskOnGates : diskOnGates with { Beat = disk.Beat };
        NetworkCopy copy = one.Network.Copy;
        NetworkCopy copyOnGates = two.Network.Copy;
        copyOnGates = isExact || copyOnGates.Direction != 0 ? copyOnGates : copyOnGates with { Beat = copy.Beat };
        if (disk != diskOnGates)
        {
            return $"{disk}, on gates {diskOnGates}";
        }
        if (!((TestDisk)one.Disk.Store!).Content.SequenceEqual(((TestDisk)two.Disk.Store!).Content))
        {
            return "the disks differ";
        }
        if (copy != copyOnGates)
        {
            return $"{copy}, on gates {copyOnGates}";
        }
        // The very last one may still be on its way on one side.
        List<short[]> frames = Sent(one);
        List<short[]> framesOnGates = Sent(two);
        return Math.Abs(frames.Count - framesOnGates.Count) > 1 || frames.Zip(framesOnGates).Any(((short[] First, short[] Second) pair) => !pair.First.SequenceEqual(pair.Second))
            ? "the frames that were sent differ" : null;
    }

    private static List<short[]> Sent(Computer computer)
    {
        List<short[]> frames = [];
        while (computer.Network.Cable.TryTakeSent(out short[]? frame))
        {
            frames.Add(frame);
        }
        return frames;
    }

    private static int[] Read(MemorySystem memory)
    {
        return Enumerable.Range(0, 600).Select((int i) => memory.ReadWord(Log + (2 * i))).ToArray();
    }

    private static void Start(Computer computer, int source, int destination, int count, int control = 1)
    {
        computer.WritePort(-8, source);
        computer.WritePort(-7, destination);
        computer.WritePort(-6, count);
        computer.WritePort(-9, control);
    }

    internal static Computer Create(TestMemory image, int features, int waits, int seed, bool large = true, int block = 0)
    {
        Computer computer = new Computer(new ComputerOptions
        {
            Time = new FixedTime(),
            WaitStates = waits,
            Switches = T3.FromPlanes((uint)features, 0),
            Disk = new TestDisk(8, 5),
            LargeCache = large,
        });
        Lockstep.Image(image)(computer.Memory);
        computer.Network.Cable.Station = 1;
        for (int i = 0; i < 6; i++)
        {
            short[] frame = [.. Enumerable.Range(0, 3 + (i * 37)).Select((int place) => (short)(place == 0 ? 1 : (place * 31) + i))];
            computer.Network.Cable.Receive([.. frame, NetworkPort.CheckOf(frame)]);
        }
        Random random = new Random(seed);
        for (int i = 0; i < AreaSize; i++)
        {
            computer.Memory.WriteTryte(block + Area + i, random.Next(-T3.TryteMax, T3.TryteMax + 1));
        }
        return computer;
    }

    /// <summary>
    /// A loop of all sorts of instructions, among them orders for the block mover and the disk in the memory that the loop reads and writes.
    /// </summary>
    /// <param name="spoilsA">As it was until 2027-01-01: after an interrupt A is 0. Programs that were kept because they showed an error need it.</param>
    internal static TestMemory Program(int seed, bool interrupts, bool watchesClock, int block = 0, bool spoilsA = false)
    {
        Random random = new Random(seed);
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        w.L(Op.Mov, Reg.SP, Reg.A, 60_000).L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec).L(Op.Mov, Reg.X, Reg.A, Log);
        if (interrupts)
        {
            Out(w, 19, random.Next(250, 900));
            Out(w, 10, 1);
            Out(w, 20, 1);
        }
        w.Mov(Reg.Y, block + Private).Mov(Reg.C, 3).Mov(Reg.D, 5).Mov(Reg.E, 7).L(Op.Mov, Reg.FP, Reg.A, 3);
        w.R(Op.Sei, Reg.A, (Reg)(interrupts ? 1 : -1)).Label("again");
        Reg[] free = [Reg.C, Reg.D, Reg.E];
        for (int i = 0; i < 40; i++)
        {
            Reg one = free[random.Next(3)];
            Reg two = free[random.Next(3)];
            string next = "next" + i;
            switch (random.Next(23))
            {
                case 0:
                    w.R(Op.Mul, one, two);
                    break;
                case 1 or 2:
                    w.R(Op.Ld, one, Reg.Y);
                    break;
                case 3 or 4:
                    w.R(Op.St, one, Reg.Y);
                    break;
                case 5:
                    w.I(Op.In, one, Reg.A, watchesClock ? random.Next(-13, -4) : 91);
                    break;
                case 6 or 7 or 8:
                    Order(w, seed, random, i, always: !watchesClock, block + Area);
                    break;
                case 22:
                    // Everything is done, and what the chips have written must be there, whatever the cache has kept from before.
                    Wait(w, "quiet" + i);
                    Wait(w, "rests" + i, 58);
                    w.Label("still" + i).I(Op.In, Reg.A, Reg.A, 111).I(Op.Cmp, Reg.A, Reg.A, 15).To("still" + i, Op.Jmp, Cond.GT, Form.I);
                    w.L(Op.Lda, one, Reg.A, block + Area + 700 + random.Next(300)).L(Op.Lda, two, Reg.A, block + DiskArea + random.Next(300)).R(Op.Xor, one, two);
                    break;
                case 9:
                    w.To(next, Op.Jmp, random.Next(3) switch { 0 => Cond.AL, 1 => Cond.EQ, _ => Cond.GT }, Form.L).R(Op.Mul, one, two).Label(next);
                    break;
                case 10 or 11 when watchesClock:
                    w.Special(Op.Mfs, one, SpecialReg.Cyc).R(Op.Stp, one, Reg.X);
                    break;
                case 12:
                    w.To("leaf", Op.Call, Cond.AL, Form.L);
                    break;
                case 13 when interrupts:
                    w.Halt();
                    break;
                case 14 or 18:
                    // 2026-12-26: the disk borrows the bus like the block mover, so both engines agree about it to the cycle.
                    DiskOrder(w, random, i, always: !watchesClock, block);
                    break;
                case 19 or 20:
                    NetworkOrder(w, random, i, always: !watchesClock, block);
                    break;
                case 21 when watchesClock:
                    w.I(Op.In, one, Reg.A, random.Next(2) == 0 ? random.Next(53, 59) : random.Next(109, 113));
                    break;
                case 15 when watchesClock:
                    w.Special(Op.Mfs, Reg.A, SpecialReg.Cfg).Special(Op.Mts, Reg.A, SpecialReg.Cfg);
                    break;
                default:
                    w.R(random.Next(2) == 0 ? Op.Add : Op.Sub, one, two);
                    break;
            }
        }
        w.To("again", Op.Djnz, Cond.AL, Form.L, Reg.FP);
        Wait(w, "last");
        Wait(w, "disk", 58);
        w.Label("net").I(Op.In, Reg.A, Reg.A, 111).I(Op.Cmp, Reg.A, Reg.A, 15).To("net", Op.Jmp, Cond.GT, Form.I);
        w.R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        w.Label("leaf").R(Op.Add, Reg.C, Reg.E).R(Op.Ret);
        w.Label("tick").Special(Op.Mfs, Reg.B, SpecialReg.Cyc).R(Op.Stp, Reg.B, Reg.X).Special(Op.Mfs, Reg.B, SpecialReg.Epc).R(Op.Stp, Reg.B, Reg.X);
        w.R(Op.Stp, Reg.A, Reg.X);
        Out(w, 9, 1);
        // 2027-01-01: LDP came before SUB and so A was always 0 after an interrupt. A loop that waits for a chip could end too early then,
        // and the program read memory that was being moved.
        if (spoilsA)
        {
            w.R(Op.Ldp, Reg.A, Reg.X).I(Op.Sub, Reg.X, Reg.X, 2);
        }
        else
        {
            w.I(Op.Sub, Reg.X, Reg.X, 2).R(Op.Ldp, Reg.A, Reg.X);
        }
        w.R(Op.Reti);
        w.At(Vectors - 90).To("tick", Op.Jmp, Cond.AL, Form.L);
        w.Finish();
        return image;
    }

    /// <summary>What a tryte of the area holds at the beginning.</summary>
    private static int Start(int seed, int place)
    {
        Random random = new Random(seed);
        int tryte = 0;
        for (int i = 0; i <= place; i++)
        {
            tryte = random.Next(-T3.TryteMax, T3.TryteMax + 1);
        }
        return tryte;
    }

    /// <summary>Sometimes the transfer before is still going on. Then the new order is ignored, which both engines must do alike.</summary>
    private static void Order(ProgramWriter w, int seed, Random random, int number, bool always, int area)
    {
        int control = random.Next(10) switch { 0 or 1 or 2 => 1, 3 => -1, 4 => 4, 5 => 2, 6 => 13, 7 => -5, 8 => -8, _ => 10 };
        bool looks = control is 13 or -5 or -8 or 10;
        int rows = random.Next(3) == 0 ? random.Next(0, 5) : 1;
        int count = random.Next(4) switch { 0 => random.Next(-1, 8), 1 => random.Next(80, 170), _ => random.Next(1, 60) };
        if (always || random.Next(2) == 0)
        {
            Wait(w, "free" + number);
        }
        // What is looked for is there now and then: a number from the area, or the place where its zeros in front end.
        int from = control is -5 or -8 ? area - random.Next(90) : random.Next(8) == 0 ? ProgramWriter.Rom + random.Next(300, 500) : area + 700 + random.Next(1000);
        Out(w, -8, from);
        Out(w, -7, control == -8 ? random.Next(2) == 0 ? from : area - random.Next(90) : area + 700 + random.Next(1000));
        Out(w, -6, count);
        Out(w, -5, rows);
        Out(w, -11, random.Next(-60, 60));
        Out(w, -12, random.Next(-60, 60));
        if (control is 4 or 2)
        {
            Out(w, -10, random.Next(-9000, 9000));
        }
        if (control is 13 or -5)
        {
            Out(w, -10, control == 13 && from >= area ? Start(seed, from - area + random.Next(1, 100)) : 0);
        }
        Out(w, -9, control == 13 && random.Next(20) == 0 ? 11 : control);
        if (always || random.Next(3) == 0)
        {
            Wait(w, "done" + number);
            if (looks)
            {
                w.I(Op.In, Reg.B, Reg.A, -13).R(Op.Stp, Reg.B, Reg.X);
            }
        }
    }

    /// <summary>The disk moves something in or beside the memory that everybody else uses.</summary>
    private static void DiskOrder(ProgramWriter w, Random random, int number, bool always, int block)
    {
        if (always || random.Next(2) == 0)
        {
            Wait(w, "disk" + number, 58);
        }
        int sector = random.Next(0, 9);
        Out(w, 55, sector);
        Out(w, 56, block + (random.Next(3) == 0 && !always ? Area + random.Next(400) : DiskArea + random.Next(300)));
        Out(w, 57, random.Next(6) == 0 ? 2 : 1);
        Out(w, 54, random.Next(10) switch { 0 => 7, 1 or 2 or 3 => 2, _ => 1 });
        if (random.Next(3) == 0)
        {
            // And a copy on the disk. One in three goes nowhere, because the places overlap or do not exist.
            Wait(w, "copied" + number, 58);
            Out(w, 55, random.Next(0, 8));
            Out(w, 56, random.Next(0, 10));
            Out(w, 57, random.Next(1, 3));
            Out(w, 54, 3);
        }
        if (random.Next(4) == 0)
        {
            Wait(w, "moved" + number, 58);
        }
    }

    /// <summary>A frame goes out, or one that has come in goes to memory.</summary>
    private static void NetworkOrder(ProgramWriter w, Random random, int number, bool always, int block)
    {
        if (always || random.Next(2) == 0)
        {
            // Below 0 it sends, above 15 it copies.
            string label = "net" + number;
            w.Label(label).I(Op.In, Reg.A, Reg.A, 111).I(Op.Cmp, Reg.A, Reg.A, 0).To(label, Op.Jmp, Cond.LT, Form.I).I(Op.Cmp, Reg.A, Reg.A, 15).To(label, Op.Jmp, Cond.GT, Form.I);
        }
        Out(w, 109, block + (always ? DiskArea + 2000 : Area + 300) + random.Next(100));
        int length = random.Next(3) switch { 0 => random.Next(0, 10), 1 => random.Next(75, 90), _ => random.Next(1, 364) };
        Out(w, 110, length);
        // What has come in depends on the time.
        Out(w, 108, always || random.Next(2) == 0 ? 1 : -1);
        // 2026-12-26: after a short frame the copy can be over before these writes, and after a change of the engine it takes a little longer. Then the time decides whether they count.
        if (random.Next(5) == 0 && (!always || length >= 75))
        {
            Out(w, 109, 77);
            Out(w, 110, 5);
        }
    }

    private static void Wait(ProgramWriter w, string label, int port = -9)
    {
        w.Label(label).I(Op.In, Reg.A, Reg.A, port).I(Op.Cmp, Reg.A, Reg.A, 0).To(label, Op.Jmp, Cond.GT, Form.I);
    }

    private static void Out(ProgramWriter writer, int port, int value)
    {
        writer.Mov(Reg.A, value).I(Op.Out, Reg.A, Reg.A, port);
    }
}
