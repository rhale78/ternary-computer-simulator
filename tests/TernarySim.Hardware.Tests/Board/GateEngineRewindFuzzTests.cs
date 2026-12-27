using System.Collections.Concurrent;
using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>Random programs that are left by <see cref="GateEngine.Rewind"/> at random quarters of random cycles, next to a fast engine that never stops.</summary>
public sealed class GateEngineRewindFuzzTests
{
    /// <summary>TERNARY_FUZZ multiplies the number of programs.</summary>
    private static readonly int Factor = int.TryParse(Environment.GetEnvironmentVariable("TERNARY_FUZZ"), out int factor) ? factor : 1;

    private static void Fuzz(int first, int count, Func<int, (TestMemory Image, bool Ends)> program, CircuitLevel level, Func<int, int> stay)
    {
        ConcurrentQueue<string> problems = new ConcurrentQueue<string>();
        int left = 0;
        int finished = 0;
        int interrupts = 0;
        Parallel.For(first, first + count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            Random random = new Random(seed);
            int cfg = random.Next(2) == 0 ? Computer.AllFeatures : T3.FromPlanes((uint)random.Next(32), 0);
            int waits = random.Next(9);
            (TestMemory image, bool ends) = program(seed);
            string name = $"seed {seed}, CFG {cfg}, {waits} waits, {level}";
            try
            {
                Lockstep run = new Lockstep(name, Lockstep.Image(image), cfg, waits, new CpuOptions(seed % 5 == 0), level);
                for (int turn = 0; turn < 400 && !run.IsDone; turn++)
                {
                    int length = stay(random.Next());
                    for (int i = 0; i < length && !run.IsDone; i++)
                    {
                        Feed(run, random);
                        run.Cycle(i == length - 1 ? random.Next(2, 5) : 4);
                    }
                    if (random.Next(4) == 0 && run.Engine.Phase == 0 && !run.IsDone)
                    {
                        run.Engine.StepPhase();
                    }
                    Interlocked.Add(ref finished, run.Rewind());
                    Interlocked.Increment(ref left);
                    if (random.Next(3) == 0)
                    {
                        run.RunFast(random.Next(1, 12));
                        run.CompareAll();
                    }
                }
                for (int i = 0; i < 40 && ends && !run.IsDone; i++)
                {
                    run.Run(3_000, (int _) => Feed(run, random));
                }
                if (ends && !run.IsDone && !run.Computer.Cpu.Halted)
                {
                    // Keys and mouse cost time as well. Without them it must come to its end.
                    run.Run(400_000);
                }
                if (ends && !run.IsDone)
                {
                    run.Rewind();
                    // With slow memory and a short timer the handlers can eat up all the time. Then the program does not end undisturbed either.
                    Lockstep alone = new Lockstep(name, Lockstep.Image(image), cfg, waits, new CpuOptions(seed % 5 == 0), level);
                    Assert.True(SleepsForGood(run.Computer) || !alone.Run(150_000), $"{name}: the program does not end. PC {run.Computer.Cpu.Pc}, asleep {run.Computer.Cpu.Halted}, "
                        + $"lines {run.Computer.Interrupts.Pending} of {run.Computer.Interrupts.Enabled}, timer {run.Computer.Timer.Count} of {run.Computer.Timer.Reload}, {run.Instructions} instructions");
                }
                Interlocked.Add(ref interrupts, run.Interrupts);
            }
            catch (Exception e)
            {
                problems.Enqueue($"{name}: {e.Message}\n{string.Join('\n', (e.StackTrace ?? "").Split('\n').Take(6))}");
            }
        });
        Assert.True(problems.IsEmpty, $"{problems.Count} of {count}:\n" + string.Join("\n", problems.Take(4)));
        Assert.True(left > count && finished > 0, $"{left} times left, {finished} instructions had to finish, {interrupts} interrupts");
    }

    /// <summary>Some programs go to sleep without having switched on anything that could wake them. A lost interrupt would look different.</summary>
    private static bool SleepsForGood(Computer computer)
    {
        return computer.Cpu.Halted && !computer.InterruptPending && computer.CyclesUntilNextEvent == long.MaxValue;
    }

    private static void Feed(Lockstep run, Random random)
    {
        if (random.Next(150) != 0 || !run.IsLevel)
        {
            return;
        }
        int code = random.Next(65, 91);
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

    [Fact]
    public void Programs_that_change_their_own_code_do_not_notice()
    {
        Fuzz(1000, 40 * Factor, (int seed) => (RandomProgram.Create(seed, 40, true), true), CircuitLevel.Gates, (int r) => 1 + (r % 25));
    }

    [Fact]
    public void Programs_with_interrupts_from_timer_keyboard_mouse_and_disk_do_not_notice()
    {
        Fuzz(2000, 24 * Factor, (int seed) => (DeviceProgram.Create(seed, 12), true), CircuitLevel.Gates, (int r) => 1 + (r % 60));
    }

    /// <summary>The handler of its short timer may take longer than the timer needs, so half of these programs have no end.</summary>
    [Fact]
    public void Programs_at_the_borders_of_memory_do_not_notice()
    {
        Fuzz(3000, 24 * Factor, (int seed) => (BorderProgram.Create(seed, 20, seed % 2 == 0), seed % 2 != 0), CircuitLevel.Gates, (int r) => 1 + (r % 40));
    }

    [Fact]
    public void The_transistors_do_the_same()
    {
        Fuzz(4000, 8 * Factor, (int seed) => (seed % 2 == 0 ? DeviceProgram.Create(seed, 6) : RandomProgram.Create(seed, 25, true), true), CircuitLevel.Transistors, (int r) => 1 + (r % 30));
    }

    private static Computer Load(Action<ProgramWriter> write)
    {
        TestMemory image = new TestMemory();
        ProgramWriter writer = new ProgramWriter(image);
        write(writer);
        writer.Finish();
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), WaitStates = 2, Switches = Computer.AllFeatures });
        Lockstep.Image(image)(computer.Memory);
        return computer;
    }

    /// <summary>A fault is counted when it traps. An older instruction may still be on its way then, and the user would see nothing move.</summary>
    [Fact]
    public void Every_step_moves_the_line_that_is_shown()
    {
        const int Vectors = 72_900;
        Computer computer = Load((ProgramWriter w) =>
        {
            w.L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec).Mov(Reg.FP, 5).Label("top");
            w.To("next").R(Op.Nop).Label("next").R(Op.Ill).I(Op.Add, Reg.B, Reg.B, 1).R(Op.Ill).I(Op.Add, Reg.C, Reg.C, 1).R(Op.Mov, Reg.D, Reg.C).Mov(Reg.E, 0).R(Op.Div, Reg.D, Reg.E);
            w.To("top", Op.Djnz, Cond.AL, Form.I, Reg.FP).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
            w.At(Vectors - 9).To("fault");
            w.At(Vectors - 18).To("fault");
            w.At(Vectors + 400).Label("fault").Special(Op.Mfs, Reg.Y, SpecialReg.Epc).I(Op.Add, Reg.Y, Reg.Y, 1).Special(Op.Mts, Reg.Y, SpecialReg.Epc).R(Op.Reti);
        });
        GateEngine engine = new GateEngine(computer, new CpuOptions());
        CpuState shown = new CpuState();
        long before = 0;
        string path = "";
        for (int step = 0; !shown.Halted; step++)
        {
            Assert.True(step < 200, "The program does not end.");
            StopReason reason = engine.StepInstruction();
            engine.ObserveOldest(shown);
            Assert.True(shown.Instructions > before || reason == StopReason.Halted, $"step {step} at {shown.Pc} still shows {before} instructions: {path}");
            before = shown.Instructions;
            path += $"{shown.Pc - ProgramWriter.Rom}/{before} ";
        }
        Assert.True(shown.Registers[5] == 5, path);
    }

    /// <summary>One loop stores 1, 2, 3 and so on. Whoever runs it, whenever they take turns: each store stops the machine once.</summary>
    [Theory]
    [InlineData("data", false)]
    [InlineData("port", false)]
    [InlineData("code", false)]
    [InlineData("data", true)]
    [InlineData("port", true)]
    public void No_stop_is_lost_when_the_engines_take_turns(string kind, bool rewind)
    {
        Random random = new Random(5);
        Computer computer = Load((ProgramWriter w) => w.Label("top").I(Op.Add, Reg.A, Reg.A, 1).L(Op.Sta, Reg.A, Reg.A, 500).I(Op.Out, Reg.A, Reg.A, 100)
            .I(Op.Add, Reg.B, Reg.B, 1).R(Op.Xor, Reg.C, Reg.B).I(Op.Mul, Reg.D, Reg.C, 3).To("top"));
        FastEngine fast = new FastEngine(computer);
        GateEngine engine = new GateEngine(computer, new CpuOptions()) { Breakpoints = fast.Breakpoints };
        _ = kind switch
        {
            "data" => fast.Breakpoints.AddData(500, 1, DataAccess.Write),
            "port" => fast.Breakpoints.AddPort(100, DataAccess.Write),
            _ => fast.Breakpoints.AddCode(ProgramWriter.Rom + 2),
        };
        int hits = 0;
        void Stopped(StopReason reason, string by)
        {
            if (reason is StopReason.Watchpoint or StopReason.Breakpoint)
            {
                hits++;
                Assert.True(hits == computer.Cpu.Registers[4], $"{by}: stop {hits} came at store {computer.Cpu.Registers[4]}");
            }
        }
        for (int turn = 0; turn < 400; turn++)
        {
            StopReason reason = engine.Run(random.Next(1, 40));
            if (reason == StopReason.Budget)
            {
                for (int i = random.Next(4); i > 0 && reason == StopReason.Budget; i--)
                {
                    reason = engine.StepPhase();
                }
            }
            Stopped(reason, "circuits");
            if (rewind)
            {
                engine.Rewind();
            }
            else
            {
                Assert.True(engine.Store());
            }
            Stopped(engine.StopOnLeaving, "leaving");
            Stopped(fast.Run(random.Next(1, 20)), "fast");
        }
        Assert.True(hits > 50, $"only {hits} stops");
        Assert.Equal(hits, fast.Breakpoints.All[0].HitCount);
    }
}
