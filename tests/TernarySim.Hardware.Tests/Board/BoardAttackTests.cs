using System.Diagnostics;
using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Machine;
using Xunit.Abstractions;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>
/// Tries to make the two engines disagree. The long versions run for BOARD_FUZZ_SECONDS from BOARD_FUZZ_SEED on, so that several processes
/// can share the work.
/// </summary>
public sealed class BoardAttackTests
{
    private readonly ITestOutputHelper _output;

    public BoardAttackTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void Programs_on_the_borders_of_memory_behave_the_same()
    {
        Several(0, 40, RunBorders);
    }

    [Fact]
    public void Both_engines_stop_at_the_same_places()
    {
        Several(0, 60, Of("stops"));
    }

    [Fact]
    public void Nothing_the_host_calls_changes_the_result()
    {
        Several(0, 60, Of("calls"));
    }

    [Fact]
    public void No_tick_of_the_timer_is_lost_whatever_the_host_calls()
    {
        Several(0, 60, RunTicks);
    }

    /// <summary>With virtual addresses: watched words in two frames, instructions in two pages, page faults, and snapshots in the middle of all this.</summary>
    [Theory]
    [InlineData("mapped stops")]
    [InlineData("mapped calls")]
    public void Mapped_programs_stop_and_go_on_the_same(string what)
    {
        Several(0, 40, Of(what));
    }

    [Theory]
    [InlineData("borders", 260_011)]
    [InlineData("borders", 8_450_183)]
    [InlineData("stops", 760_740)]
    // The instruction cache kept the first trytes of the upper RAM as those of -2,391,484.
    [InlineData("borders", 760_018)]
    [InlineData("stops", 10_228)]
    public void What_once_went_wrong(string what, int seed)
    {
        Guard(seed, Of(what));
    }

    [Theory]
    [Trait("Kind", "Long")]
    [InlineData("borders")]
    [InlineData("stops")]
    [InlineData("calls")]
    [InlineData("ticks")]
    public void Many_more_of_them(string what)
    {
        Action<int> run = Of(what);
        int seconds = int.Parse(Environment.GetEnvironmentVariable("BOARD_FUZZ_SECONDS") ?? "50");
        int first = int.Parse(Environment.GetEnvironmentVariable("BOARD_FUZZ_SEED") ?? "10000");
        Stopwatch watch = Stopwatch.StartNew();
        int count = 0;
        Parallel.For(first, first + 1_000_000, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed, ParallelLoopState loop) =>
        {
            Guard(seed, run);
            Interlocked.Increment(ref count);
            if (watch.Elapsed.TotalSeconds > seconds)
            {
                loop.Stop();
            }
        });
        _output.WriteLine($"{count} programs");
    }

    private static Action<int> Of(string what)
    {
        return what switch
        {
            "borders" => RunBorders,
            "stops" => (int seed) => RunBreakpoints(seed, false),
            "mapped stops" => (int seed) => RunBreakpoints(seed, true),
            "calls" => (int seed) => RunCalls(seed, false),
            "mapped calls" => (int seed) => RunCalls(seed, true),
            _ => RunTicks,
        };
    }

    private static void Several(int first, int count, Action<int> run)
    {
        Parallel.For(first, first + count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) => Guard(seed, run));
    }

    private static void Guard(int seed, Action<int> run)
    {
        try
        {
            run(seed);
        }
        catch (Exception e)
        {
            throw new InvalidOperationException($"Seed {seed}: {e.Message}", e);
        }
    }

    /// <summary>Compared after every instruction, with interrupts, keys, transfers, hand-overs and wait-state switches that move.</summary>
    private static void RunBorders(int seed)
    {
        Random random = new Random(seed);
        int cfg = T3.FromPlanes((uint)random.Next(32), 0);
        Lockstep run = new Lockstep($"border program {seed}, CFG {cfg}", Lockstep.Image(BorderProgram.Create(seed, 40, true)), cfg, random.Next(9), new CpuOptions(seed % 5 == 0, seed / 10 % 3 == 1));
        for (int turn = 0; turn < 80 && !run.IsDone; turn++)
        {
            run.Run(random.Next(1, 700), (int _) =>
            {
                Feed(run, random);
                if (random.Next(300) == 0)
                {
                    // On the board at once too, because the comparison looks at the pipeline before the engine does.
                    int waits = random.Next(9);
                    run.Computer.WaitStates = waits;
                    run.Engine.Simulator.Set("WAITS", waits - 4);
                    run.Engine.Simulator.Settle();
                }
            });
            run.HandBack();
            run.RunFast(random.Next(0, 40));
            run.CompareAll();
        }
        Assert.True(run.Instructions > 100, $"Only {run.Instructions} instructions.");
    }

    private static void Feed(Lockstep run, Random random)
    {
        if (random.Next(150) != 0 || !run.IsLevel)
        {
            return;
        }
        int code = random.Next(1, 100);
        bool key = random.Next(3) > 0;
        foreach (Computer computer in new[] { run.Computer, run.Reference })
        {
            if (key)
            {
                computer.Keyboard.Press(code, code + 32);
            }
            else
            {
                computer.Mouse.Update(code % 80, code % 25, code, code, code % 2, 1);
            }
        }
    }

    /// <summary>The same rules, conditions and program on both engines: they must stop equally often, for the same reasons and in the same state.</summary>
    private static void RunBreakpoints(int seed, bool mapped)
    {
        Random random = new Random(seed);
        int cfg = T3.FromPlanes((uint)random.Next(32), 0);
        TestMemory image = mapped ? MappedProgram.Create(seed, 25, false, cfg, false) : BorderProgram.Create(seed, 25, false);
        Computer one = Quiet(image, cfg, random.Next(9));
        Computer two = Quiet(image, cfg, one.WaitStates);
        FastEngine fast = new FastEngine(one);
        GateEngine gates = new GateEngine(two, new CpuOptions());

        // Places to stop come from a run without any.
        Computer scout = Quiet(image, cfg, 0);
        FastEngine explorer = new FastEngine(scout);
        List<int> path = new List<int>();
        while (explorer.Step() == StopReason.Budget && path.Count < 5000)
        {
            path.Add(scout.Cpu.Pc);
        }
        int[] data = [797_161, -797_161, 1_594_323 - 88_573, 1_594_323 + 88_573, 40_000, 40_729, 59_998, 60_000, 12_010, 0, 2_391_485, 7_174_453];
        if (mapped)
        {
            data = [.. MappedProgram.Frames.SelectMany((int f) => new[] { (729 * f) + 365, (729 * f) - 363 })];
        }
        string?[] conditions = [null, null, null, "A > 0", "S < 0", "C != 0"];
        for (int i = random.Next(1, 6); i > 0; i--)
        {
            int kind = random.Next(4);
            int place = kind < 2 ? path[random.Next(path.Count)] : kind == 2 ? data[random.Next(data.Length)] - random.Next(3) : new[] { 27, 101, 63, 40, 43 }[random.Next(5)];
            int length = random.Next(1, 6);
            DataAccess access = new[] { DataAccess.Read, DataAccess.Write, DataAccess.Any, DataAccess.Change }[random.Next(4)];
            string? condition = conditions[random.Next(conditions.Length)];
            long skip = random.Next(3) == 0 ? random.Next(4) : 0;
            foreach (BreakpointSet set in new[] { fast.Breakpoints, gates.Breakpoints })
            {
                Breakpoint rule = kind < 2 ? set.AddCode(place, condition) : kind == 2 ? set.AddData(place, length, access, condition) : set.AddPort(place, access, condition);
                rule.SkipCount = skip;
            }
        }
        for (int stop = 0; stop < 150; stop++)
        {
            StopReason expected = fast.Run(1_000_000);
            StopReason actual = StopReason.Budget;
            for (int i = 0; i < 5000 && actual == StopReason.Budget; i++)
            {
                actual = random.Next(20) == 0 ? gates.StepInstruction() : random.Next(20) == 0 ? gates.StepCycle() : gates.Run(random.Next(1, 200));
            }
            string where = $"CFG {cfg}, {one.WaitStates} wait states, rules {string.Join("; ", fast.Breakpoints.All.Select((Breakpoint b) => $"{b.Kind} {b.Start}+{b.Length} {b.Access} skip {b.SkipCount}"))}; stop {stop} at {one.Cpu.Pc} because of rule {fast.Breakpoints.LastHit?.Id} ({fast.Breakpoints.LastHit?.Kind}), gates at {two.Cpu.Pc} because of {gates.Breakpoints.LastHit?.Id}: ";
            Assert.True(expected == actual, where + $"{expected} and {actual}");
            if (random.Next(4) == 0 || expected == StopReason.Halted)
            {
                Assert.True(gates.Store());
            }
            Assert.True(one.Cpu.Pc == two.Cpu.Pc || expected == StopReason.Halted, where + "PC");
            Assert.True(one.Cpu.Registers.SequenceEqual(two.Cpu.Registers), where + $"registers {string.Join(' ', one.Cpu.Registers)} and {string.Join(' ', two.Cpu.Registers)}");
            Assert.True((one.Cpu.S, one.Cpu.C, one.Cpu.Instructions) == (two.Cpu.S, two.Cpu.C, two.Cpu.Instructions), where + $"flags or count {one.Cpu.Instructions} {two.Cpu.Instructions}");
            Assert.True(fast.Breakpoints.LastHit?.Id == gates.Breakpoints.LastHit?.Id, where + "rule");
            Assert.True(fast.Breakpoints.All.Select((Breakpoint b) => b.HitCount).SequenceEqual(gates.Breakpoints.All.Select((Breakpoint b) => b.HitCount)), where + "hit counts");
            if (expected == StopReason.Halted)
            {
                break;
            }
        }
        Assert.True(one.Memory.Ram.AsSpan().SequenceEqual(two.Memory.Ram));
        Assert.True(one.Memory.Upper.SequenceEqual(two.Memory.Upper));
    }

    /// <summary>Every call of the engine in random order, at random phases of the clock. The program must not notice.</summary>
    private static void RunCalls(int seed, bool mapped)
    {
        Computer computer = Call(seed, false, mapped, out Computer expected);
        Assert.Equal(expected.Cpu.Flags, computer.Cpu.Flags);
        Assert.Equal(expected.Cpu.Instructions, computer.Cpu.Instructions);
        Assert.True(expected.Memory.Ram.AsSpan().SequenceEqual(computer.Memory.Ram), "RAM");
        Assert.True(expected.Memory.Vram.AsSpan().SequenceEqual(computer.Memory.Vram), "VRAM");
        Assert.True(expected.Memory.Upper.SequenceEqual(computer.Memory.Upper), "upper RAM");
        Assert.Equal(expected.Interrupts.Pending, computer.Interrupts.Pending);
    }

    /// <summary>The same with a running timer. Its period must hold through every change of engine, skipped sleep and half cycle.</summary>
    private static void RunTicks(int seed)
    {
        Computer computer = Call(seed, true, false, out Computer _);
        long ticks = computer.Memory.ReadWord(BorderProgram.TickCounter) + (computer.Interrupts.Pending & 1);
        long counted = (ticks * computer.Timer.Reload) + computer.Timer.Reload - computer.Timer.Count;
        Assert.InRange(computer.Cpu.Cycles - counted, 10, 350);
    }

    private static Computer Call(int seed, bool ticks, bool mapped, out Computer expected)
    {
        Random random = new Random(seed);
        int cfg = T3.FromPlanes((uint)random.Next(32), 0);
        TestMemory image = mapped ? MappedProgram.Create(seed, 40, false, cfg, false) : BorderProgram.Create(seed, 40, false, ticks);
        expected = Quiet(image, cfg, 0);
        FastEngine reference = new FastEngine(expected);
        Assert.Equal(StopReason.Halted, reference.Run(10_000_000));
        Assert.True(expected.Cpu.I <= 0);

        Computer computer = Quiet(image, cfg, random.Next(9));
        FastEngine fast = new FastEngine(computer);
        GateEngine gates = new GateEngine(computer, new CpuOptions());
        CpuState seen = new CpuState();
        for (int i = 0; ; i++)
        {
            Assert.True(i < 100_000, "The program does not end.");
            StopReason reason = StopReason.Budget;
            switch (random.Next(14))
            {
                case 0 or 1:
                    reason = gates.StepPhase();
                    break;
                case 2:
                    reason = gates.StepCycle();
                    break;
                case 3:
                    reason = gates.StepInstruction();
                    break;
                case 4 or 5:
                    reason = gates.Run(random.Next(1, 200));
                    break;
                case 6:
                    gates.Observe(seen);
                    break;
                case 7:
                    Assert.True(gates.Store());
                    break;
                case 8:
                    Assert.True(gates.Store());
                    reason = fast.Run(random.Next(1, 100));
                    break;
                case 9:
                    computer.WaitStates = random.Next(9);
                    break;
                case 10:
                    gates.SkipIdleCycles = random.Next(2) == 0;
                    break;
                case 11:
                    gates.Simulator.Settle();
                    break;
                case 12 when random.Next(3) == 0:
                    Assert.True(gates.Store());
                    Snapshot.Restore(computer, Snapshot.Save(computer));
                    break;
                case 13:
                    if (gates.Breakpoints.IsEmpty)
                    {
                        gates.Breakpoints.AddData(random.Next(-5, 5) + 40_000, 3, DataAccess.Any);
                        gates.Breakpoints.AddCode(MemorySystem.RomCentre + random.Next(300));
                    }
                    else
                    {
                        gates.Breakpoints.Clear();
                    }
                    break;
            }
            Assert.False(gates.Simulator.HasConflict);
            gates.Observe(seen);
            if (reason == StopReason.Halted && seen.I <= 0)
            {
                break;
            }
        }
        Assert.True(gates.Store());
        Assert.Equal(expected.Cpu.Registers, computer.Cpu.Registers);
        Assert.Equal((expected.Cpu.Pc, expected.Cpu.Cfg), (computer.Cpu.Pc, computer.Cpu.Cfg));
        Assert.Equal(expected.Keyboard.Count, computer.Keyboard.Count);
        Assert.Equal(expected.System.Read(2), computer.System.Read(2));
        return computer;
    }

    /// <summary>A computer with a full keyboard queue in which nothing depends on time.</summary>
    private static Computer Quiet(TestMemory image, int cfg, int waits)
    {
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), HostFiles = new TestFiles(), WaitStates = waits, Switches = cfg, RandomSeed = 7 });
        Lockstep.Image(image)(computer.Memory);
        for (int key = 1; key <= 100; key++)
        {
            computer.Keyboard.Press(key);
        }
        computer.Mouse.Update(3, 4, 5, 6, 1, 2);
        return computer;
    }
}
