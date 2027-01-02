using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>
/// U26 on the board sees every cycle of the bus. The fast engine only tells what it has worked out. Both have to count the same: random programs that were
/// made for other chips, with the watcher switched on from outside.
/// </summary>
public sealed class WatchBoardTests
{
    /// <summary>Instructions that wait for each other, and a timer that interrupts them.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    public void Both_engines_count_the_same(int waits)
    {
        Compare(64, waits, (int seed) => InterruptAtWorkTests.Create(InterruptAtWorkTests.Program(700 + seed), seed % 32, waits));
    }

    /// <summary>The block mover, the disk and the network borrow the bus.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    public void Both_engines_count_the_same_while_others_have_the_bus(int waits)
    {
        Compare(32, waits, (int seed) => BlockMoverTests.Create(BlockMoverTests.Program(900 + seed, seed % 3 != 0, true), seed % 32, waits, seed));
    }

    /// <summary>Accesses that the page guard refuses, words across two pages, SWP, and virtual addresses.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Both_engines_count_the_same_behind_the_page_guard(bool mapped)
    {
        Compare(60, 5, (int seed) => VirtualMemoryBoardTests.Create(seed, large: true, mapped));
    }

    /// <summary>The programs read the counters at any moment, and an interrupt notes in which cycle it came.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(7)]
    public void A_program_sees_the_same_on_both_engines(int waits)
    {
        Lock gate = new Lock();
        List<string> wrong = [];
        int interrupts = 0;
        Parallel.For(0, 64, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            TestMemory image = Program(seed);
            Computer one = InterruptAtWorkTests.Create(image, seed % 32, waits);
            FastEngine fast = new FastEngine(one);
            Assert.Equal(StopReason.Halted, fast.Run(1_000_000));
            Computer two = InterruptAtWorkTests.Create(image, seed % 32, waits);
            GateEngine gates = new GateEngine(two, new CpuOptions());
            Assert.Equal(StopReason.Halted, gates.Run(1_000_000));
            Assert.True(gates.Store());
            Interlocked.Add(ref interrupts, (int)fast.Statistics.Interrupts);
            int[] log = Notes(one);
            int[] logOnGates = Notes(two);
            int same = log.Zip(logOnGates).TakeWhile(((int Fast, int Gates) pair) => pair.Fast == pair.Gates).Count();
            string problem = same < log.Length ? $"note {same}: {string.Join(' ', log.Skip(Math.Max(same - 4, 0)).Take(9))}, on gates {string.Join(' ', logOnGates.Skip(Math.Max(same - 4, 0)).Take(9))}"
                : !one.Cpu.Registers.SequenceEqual(two.Cpu.Registers) ? "registers" : "";
            if (problem != "")
            {
                lock (gate)
                {
                    wrong.Add($"seed {seed} features {seed % 32}: {problem}");
                }
            }
        });
        Assert.True(wrong.Count == 0, $"{wrong.Count} of 64 differ with {waits} wait states\n{string.Join('\n', wrong.OrderBy((string w) => w.Length).Take(12))}");
        Assert.True(interrupts > 500, $"Only {interrupts} interrupts.");
    }

    /// <summary>
    /// The disk keeps the bus while the processor sleeps. Here one of its own moves wakes the processor, in any cycle of a burst, and nobody knows
    /// that before. Both engines must let go of the bus after the same burst.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void A_move_of_the_disk_wakes_the_processor(int waits)
    {
        List<string> wrong = [];
        Parallel.For(0, 96, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            Random random = new Random(seed);
            TestMemory image = new TestMemory();
            ProgramWriter w = new ProgramWriter(image);
            w.L(Op.Mov, Reg.SP, Reg.A, 60_000).L(Op.Mov, Reg.X, Reg.A, Log).L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec);
            Out(w, InterruptController.SecondBase + 1, 27);
            for (int place = -1; place <= 1; place++)
            {
                int from = Data + (486 * (place + 1)) + random.Next(400);
                Out(w, 150, place);
                Out(w, 151, from);
                Out(w, 152, from);
                Out(w, 153, WatchDevice.IsOn);
            }
            Out(w, 149, 4 + WatchDevice.Clears);
            Out(w, 55, 1);
            Out(w, 56, Data);
            Out(w, 57, 2);
            Out(w, 54, 1);
            w.Mov(Reg.FP, 3).R(Op.Sei, Reg.A, (Reg)1).Label("sleep").Halt().Special(Op.Mfs, Reg.A, SpecialReg.Cyc).R(Op.Stp, Reg.A, Reg.X).To("sleep", Op.Djnz, Cond.AL, Form.L, Reg.FP);
            w.Label("busy").I(Op.In, Reg.A, Reg.A, 58).I(Op.Cmp, Reg.A, Reg.A, 0).To("busy", Op.Jmp, Cond.GT, Form.I);
            w.Special(Op.Mfs, Reg.A, SpecialReg.Cyc).R(Op.Stp, Reg.A, Reg.X).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
            w.Label("handler").Special(Op.Mfs, Reg.A, SpecialReg.Cyc).R(Op.Stp, Reg.A, Reg.X).I(Op.Out, Reg.A, Reg.A, 154).Mov(Reg.A, 27).I(Op.Out, Reg.A, Reg.A, InterruptController.SecondBase).R(Op.Reti);
            w.At(Vectors + (9 * (-10 - InterruptController.WatchLine))).To("handler", Op.Jmp, Cond.AL, Form.L);
            w.Finish();
            Computer one = BlockMoverTests.Create(image, seed % 32, waits, seed);
            Assert.Equal(StopReason.Halted, new FastEngine(one).Run(200_000));
            Computer two = BlockMoverTests.Create(image, seed % 32, waits, seed);
            GateEngine gates = new GateEngine(two, new CpuOptions());
            Assert.Equal(StopReason.Halted, gates.Run(200_000));
            Assert.True(gates.Store());
            int[] notes = Notes(one)[..7];
            int[] onGates = Notes(two)[..7];
            Assert.NotEqual(0, notes[6]);
            if (!notes.SequenceEqual(onGates))
            {
                lock (wrong)
                {
                    wrong.Add($"seed {seed}: {string.Join(' ', notes)}, on gates {string.Join(' ', onGates)}");
                }
            }
        });
        Assert.True(wrong.Count == 0, $"{wrong.Count} of 96 differ\n{string.Join('\n', wrong.Take(8))}");
    }

    /// <summary>What does not depend on the time comes out the same when the engines take turns.</summary>
    [Fact]
    public void The_engines_can_take_turns()
    {
        Parallel.For(0, 24, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            TestMemory image = Program(seed, interrupts: false);
            Computer one = InterruptAtWorkTests.Create(image, seed % 8, 2);
            Assert.Equal(StopReason.Halted, new FastEngine(one).Run(1_000_000));
            Computer two = InterruptAtWorkTests.Create(image, seed % 8, 2);
            FastEngine fast = new FastEngine(two);
            GateEngine gates = new GateEngine(two, new CpuOptions());
            Random random = new Random(seed);
            StopReason reason = StopReason.Budget;
            for (int turn = 0; reason != StopReason.Halted; turn++)
            {
                reason = turn % 2 == 0 ? fast.Run(random.Next(1, 200)) : gates.Run(random.Next(1, 200));
                Assert.True(turn < 20_000, "The program never ends.");
                if (turn % 2 == 1)
                {
                    Assert.True(gates.Store());
                }
            }
            one.Advance(20);
            two.Advance(20);
            WatchCounts expected = one.Watcher.State.Counts;
            WatchCounts counts = two.Watcher.State.Counts;
            Assert.Equal((seed, expected.Writes, expected.Reads, expected.Ports, expected.Hits), (seed, counts.Writes, counts.Reads, counts.Ports, counts.Hits));
            // How many were under way when the chip began depends on the turns.
            Assert.InRange(counts.Instructions - expected.Instructions, -3, 3);
            Assert.Equal(one.Watcher.State.Hit, two.Watcher.State.Hit);
        });
    }

    /// <summary>A loop that touches a place all the time must not make the simulator crawl. It once took minutes.</summary>
    [Fact]
    public void Many_touches_cost_little()
    {
        Computer computer = InterruptAtWorkTests.Create(Simple((ProgramWriter w) =>
        {
            Place(w, Data, Data + 100);
            Out(w, 149, 1 + WatchDevice.Clears);
            w.Label("again").I(Op.St, Reg.C, Reg.Y, 3).I(Op.Add, Reg.C, Reg.C, 1).I(Op.St, Reg.C, Reg.Y, 5).To("again", Op.Jmp, Cond.AL, Form.L);
        }), 31, 2);
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        new FastEngine(computer).Run(2_000_000);
        Assert.True(computer.Watcher.State.Counts.Hits > 100_000);
        Assert.True(watch.ElapsedMilliseconds < 8_000, $"{watch.ElapsedMilliseconds} ms");
    }

    /// <summary>Without the data cache: that one still knows what was loaded later, and then a load does not go over the bus.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    public void Steps_that_are_taken_back_count_once(int features)
    {
        Computer computer = InterruptAtWorkTests.Create(Program(3, interrupts: false), features, 2);
        FastEngine engine = new FastEngine(computer) { Recording = true };
        for (int i = 0; i < 150; i++)
        {
            engine.Step();
        }
        // Fetches and waiting depend on what the caches still know.
        (int, int, int, int, int) Counted()
        {
            WatchCounts counts = computer.Watcher.Whole.Counts;
            return (counts.Instructions, counts.Reads, counts.Writes, counts.Ports, counts.Hits);
        }
        (int, int, int, int, int) plain = Counted();
        foreach (int steps in new[] { 1, 1, 1, 2, 2, 3, 40, 1, 7 })
        {
            for (int i = 0; i < steps; i++)
            {
                Assert.True(engine.StepBack());
            }
            for (int i = 0; i < steps; i++)
            {
                engine.Step();
            }
            Assert.Equal((steps, plain), (steps, Counted()));
        }
    }

    /// <summary>The store is over for the processor, but not yet on the bus, when somebody goes a step back.</summary>
    [Fact]
    public void A_touch_that_is_under_way_survives_a_step_back()
    {
        TestMemory image = Simple((ProgramWriter w) =>
        {
            Place(w, Data, Data);
            Out(w, 149, 4 + WatchDevice.Clears);
            w.Mov(Reg.B, 1).Mov(Reg.B, 2).Mov(Reg.B, 3).Mov(Reg.B, 4).I(Op.St, Reg.C, Reg.Y, 0);
            for (int i = 0; i < 24; i++)
            {
                w.Mov(Reg.D, i);
            }
            w.Halt();
        });
        foreach (int features in new[] { 0, 31 })
        {
            for (int behind = 1; behind < 8; behind++)
            {
                Computer computer = InterruptAtWorkTests.Create(image, features, 2);
                FastEngine engine = new FastEngine(computer) { Recording = true };
                for (int i = 0; i < 18 + behind; i++)
                {
                    engine.Step();
                }
                engine.StepBack();
                engine.Run(100_000);
                computer.Advance(20);
                WatchState state = computer.Watcher.State;
                Assert.Equal((features, behind, true, 1, 31), (features, behind, state.Hit.IsThere, state.Counts.Writes, state.Counts.Instructions));
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void Stopped_and_started_again_at_once(int waits)
    {
        Parallel.For(0, 32 * 4, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int index) =>
        {
            TestMemory image = Simple((ProgramWriter w) =>
            {
                w.Mov(Reg.D, 1).Mov(Reg.E, 0);
                Out(w, 149, 1 + WatchDevice.Clears);
                w.I(Op.St, Reg.C, Reg.Y, 3).I(Op.Ld, Reg.C, Reg.Y, 3).I(Op.St, Reg.C, Reg.Y, 5).I(Op.St, Reg.C, Reg.Y, 6).I(Op.Out, Reg.E, Reg.A, 149);
                for (int i = 0; i < index / 32; i++)
                {
                    w.Mov(Reg.B, i);
                }
                w.I(Op.Out, Reg.D, Reg.A, 149);
                for (int i = 0; i < 12; i++)
                {
                    w.Mov(Reg.B, i);
                }
                w.Halt();
            });
            Computer one = InterruptAtWorkTests.Create(image, index % 32, waits);
            new FastEngine(one).Run(100_000);
            Computer two = InterruptAtWorkTests.Create(image, index % 32, waits);
            GateEngine gates = new GateEngine(two, new CpuOptions());
            gates.Run(100_000);
            Assert.True(gates.Store());
            one.Advance(20);
            WatchCounts model = one.Watcher.State.Counts;
            Assert.Equal((index, model), (index, two.Watcher.State.Counts with { Asleep = model.Asleep }));
        });
    }

    /// <summary>An engine that has run for long takes over a young snapshot in which the chip runs.</summary>
    [Fact]
    public void A_snapshot_from_an_earlier_time_counts_from_there()
    {
        TestMemory image = Simple((ProgramWriter w) =>
        {
            Out(w, 149, 1 + WatchDevice.Clears);
            w.Label("again").I(Op.Add, Reg.C, Reg.C, 1).To("again", Op.Jmp, Cond.AL, Form.L);
        });
        Computer young = InterruptAtWorkTests.Create(image, 0, 2);
        new FastEngine(young).Run(500);
        Computer old = InterruptAtWorkTests.Create(Simple((ProgramWriter w) => w.Label("again").To("again", Op.Jmp, Cond.AL, Form.L)), 0, 2);
        FastEngine engine = new FastEngine(old);
        engine.Run(100_000);
        Snapshot.Restore(old, Snapshot.Save(young));
        (long instructions, int counted) = (old.Cpu.Instructions, old.Watcher.State.Counts.Instructions);
        engine.Run(200_000);
        Assert.Equal(old.Cpu.Instructions - instructions, old.Watcher.Whole.Counts.Instructions - counted);
    }

    private static TestMemory Simple(Action<ProgramWriter> body)
    {
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        w.L(Op.Mov, Reg.SP, Reg.A, 60_000).L(Op.Mov, Reg.X, Reg.A, Log).L(Op.Mov, Reg.Y, Reg.A, Data);
        body(w);
        w.Finish();
        return image;
    }

    private static void Out(ProgramWriter w, int port, int value)
    {
        w.L(Op.Mov, Reg.A, Reg.A, value).I(Op.Out, Reg.A, Reg.A, port);
    }

    private static void Place(ProgramWriter w, int from, int to)
    {
        Out(w, 150, 0);
        Out(w, 151, from);
        Out(w, 152, to);
        Out(w, 153, WatchDevice.IsOn);
    }

    private const int Vectors = 72_900;
    private const int Log = 3000;
    private const int Data = 40_000;

    private static int[] Notes(Computer computer)
    {
        return Enumerable.Range(0, 2000).Select((int i) => computer.Memory.ReadWord(Log + (2 * i))).ToArray();
    }

    /// <summary>All sorts of instructions, among them loads and stores around the watched places, and orders to the chip.</summary>
    private static TestMemory Program(int seed, bool interrupts = true)
    {
        Random random = new Random(seed);
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        w.L(Op.Mov, Reg.SP, Reg.A, 60_000).L(Op.Mov, Reg.X, Reg.A, Log).L(Op.Mov, Reg.Y, Reg.A, Data).L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec);
        Out(w, InterruptController.SecondBase + 1, 27);
        for (int place = -1; place <= 1; place++)
        {
            int from = Data + random.Next(-20, 20);
            Out(w, 150, place);
            Out(w, 151, from);
            Out(w, 152, from + random.Next(6));
            Out(w, 153, random.Next(-1, 2) + WatchDevice.IsOn);
        }
        Out(w, 149, 1 + (interrupts ? 3 : 0) + WatchDevice.Clears);
        w.Mov(Reg.C, 7).Mov(Reg.D, 5).R(Op.Sei, Reg.A, (Reg)1).Mov(Reg.FP, 6).Label("again");
        Op[] moves = [Op.Ld, Op.St, Op.Ldt, Op.Stt, Op.Swp];
        for (int i = 0; i < 70; i++)
        {
            switch (random.Next(9))
            {
                case 0:
                    w.R(random.Next(3) == 0 ? Op.Div : Op.Mul, Reg.C, Reg.D).I(Op.Add, Reg.C, Reg.C, 5);
                    break;
                case 1:
                    w.R(Op.Add, Reg.B, Reg.C);
                    break;
                case 2:
                    // One of the counters, at this very moment.
                    int select = random.Next(-13, 14);
                    Out(w, 150, select);
                    w.I(Op.In, Reg.B, Reg.A, 156).R(Op.Stp, Reg.B, Reg.X).Mov(Reg.A, 1000 + (int)Math.Round(select / 3.0)).R(Op.Stp, Reg.A, Reg.X);
                    break;
                case 3:
                    w.To("sub", Op.Call);
                    break;
                case 4 when interrupts && random.Next(4) == 0:
                    Out(w, 149, (random.Next(3) == 0 ? 0 : 1) + 3);
                    break;
                default:
                    w.I(moves[random.Next(moves.Length)], random.Next(2) == 0 ? Reg.B : Reg.C, Reg.Y, random.Next(-24, 28));
                    break;
            }
        }
        Out(w, 149, 1 + (interrupts ? 3 : 0));
        w.To("again", Op.Djnz, Cond.AL, Form.L, Reg.FP).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        w.Label("sub").I(Op.St, Reg.C, Reg.Y, random.Next(-24, 28)).R(Op.Ret);
        // Who, where and when. Only then the chip may note the next one.
        w.Label("handler").R(Op.Stm, Reg.A, Reg.SP);
        foreach (int port in new[] { 154, 155 })
        {
            w.I(Op.In, Reg.A, Reg.A, port).R(Op.Stp, Reg.A, Reg.X);
        }
        w.Special(Op.Mfs, Reg.A, SpecialReg.Cyc).R(Op.Stp, Reg.A, Reg.X).Special(Op.Mfs, Reg.A, SpecialReg.Epc).R(Op.Stp, Reg.A, Reg.X);
        w.I(Op.Out, Reg.A, Reg.A, 154).Mov(Reg.A, 27).I(Op.Out, Reg.A, Reg.A, InterruptController.SecondBase).R(Op.Ldp, Reg.A, Reg.SP).R(Op.Reti);
        w.At(Vectors + (9 * (-10 - InterruptController.WatchLine))).To("handler", Op.Jmp, Cond.AL, Form.L);
        w.Finish();
        return image;
    }

    private static void Compare(int programs, int waits, Func<int, Computer> create)
    {
        Lock gate = new Lock();
        List<string> wrong = [];
        long hits = 0;
        Parallel.For(0, programs, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            Computer one = create(seed);
            Computer two = create(seed);
            Start(one, seed);
            Start(two, seed);
            Assert.Equal(StopReason.Halted, new FastEngine(one).Run(1_000_000));
            GateEngine gates = new GateEngine(two, new CpuOptions(LargeGuard: two.LargeGuard)) { SkipIdleCycles = seed % 2 == 0 };
            Assert.Equal(StopReason.Halted, gates.Run(1_000_000));
            Assert.True(gates.Store());
            // The circuits run on for a moment after the last HLT, and it leaves the pipeline.
            one.Advance(20);
            WatchState model = Settled(one.Watcher.State, 0);
            WatchState circuit = Settled(two.Watcher.State, (int)(two.Cpu.Cycles - one.Cpu.Cycles));
            Interlocked.Add(ref hits, circuit.Counts.Hits);
            if (model != circuit)
            {
                lock (gate)
                {
                    wrong.Add($"seed {seed} features {seed % 32}: {Differences(model.Counts, circuit.Counts)} {(model.Hit == circuit.Hit ? "" : $"{model.Hit}, on gates {circuit.Hit}")}");
                }
            }
        });
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {programs} differ with {waits} wait states\n{string.Join('\n', wrong.OrderBy((string w) => w.Length).Take(14))}");
        Assert.True(hits > programs * 10, $"Only {hits} hits.");
    }

    private static string Differences(WatchCounts model, WatchCounts circuit)
    {
        return string.Join(", ", Enum.GetValues<WatchCount>().Where((WatchCount c) => model[c] != circuit[c]).Select((WatchCount c) => $"{c} {model[c]} on gates {circuit[c]}"));
    }

    private static WatchState Settled(WatchState state, int behind)
    {
        return state with { Seen = default, Counts = state.Counts with { Asleep = state.Counts.Asleep - behind } };
    }

    /// <summary>Three places in the memory that these programs use most.</summary>
    private static void Start(Computer computer, int seed)
    {
        Random random = new Random(seed);
        for (int place = -1; place <= 1; place++)
        {
            int from = random.Next(-2000, 30_000);
            computer.WritePort(150, place);
            computer.WritePort(151, from);
            computer.WritePort(152, from + random.Next(40_000));
            computer.WritePort(153, random.Next(-1, 2) + WatchDevice.IsOn);
        }
        computer.WritePort(149, 1);
    }
}
