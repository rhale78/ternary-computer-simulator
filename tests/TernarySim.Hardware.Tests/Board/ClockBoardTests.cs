using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>U23 on the board, with programs that set it and read it.</summary>
public sealed class ClockBoardTests
{
    private const int Log = 30_000;

    /// <summary>The same program on both engines: the same numbers read, the same cycle, the same chip at the end.</summary>
    [Fact]
    public void Programs_see_the_same_clock_on_both_engines()
    {
        int seconds = 0;
        Parallel.For(0, 24, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            Random random = new Random(seed);
            TestMemory image = Program(random);
            (int features, int waits) = (T3.FromPlanes((uint)random.Next(32), 0), random.Next(9));
            Computer model = Create(image, features, waits);
            Computer board = Create(image, features, waits);
            Assert.Equal(StopReason.Halted, new FastEngine(model).Run(1_000_000));
            GateEngine gates = new GateEngine(board, new CpuOptions());
            Assert.Equal(StopReason.Halted, gates.Run(1_000_000));
            Assert.True(gates.Store());
            int[] expected = Enumerable.Range(0, 200).Select((int i) => model.Memory.ReadWord(Log + (2 * i))).ToArray();
            int[] found = Enumerable.Range(0, 200).Select((int i) => board.Memory.ReadWord(Log + (2 * i))).ToArray();
            Assert.Equal(expected, found);
            Assert.Equal(model.Clock.State with { Left = 0 }, board.Clock.State with { Left = 0 });
            Interlocked.Add(ref seconds, expected.Zip(expected.Skip(1)).Count(((int First, int Second) p) => p.Second == p.First + 1));
        });
        Assert.True(seconds > 24, $"Only {seconds} seconds passed.");
    }

    [Fact]
    public void The_engines_can_take_turns()
    {
        Parallel.For(50, 62, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            Random random = new Random(seed);
            TestMemory image = Program(random);
            Computer model = Create(image, Computer.AllFeatures, 2);
            Computer board = Create(image, Computer.AllFeatures, 2);
            GateEngine gates = new GateEngine(board, new CpuOptions());
            FastEngine other = new FastEngine(board);
            for (int turn = 0; turn < 30; turn++)
            {
                gates.Run(random.Next(1, 300));
                Assert.True(gates.Store());
                other.Run(random.Next(1, 300));
            }
            long wanted = board.Cpu.Instructions;
            FastEngine fast = new FastEngine(model);
            while (model.Cpu.Instructions < wanted)
            {
                fast.Step();
            }
            Assert.Equal(model.Cpu.Pc, board.Cpu.Pc);
            Assert.Equal(model.Clock.State.Alarm, board.Clock.State.Alarm);
            // Each hand-over costs a few cycles, so only what the program has written can be compared.
            Assert.Equal((model.Clock.State.IsHeld, model.Clock.State.ShowsAlarm), (board.Clock.State.IsHeld, board.Clock.State.ShowsAlarm));
        });
    }

    /// <summary>The skipped cycles of a sleeping processor count for the clock as well.</summary>
    [Fact]
    public void A_second_passes_while_the_processor_sleeps()
    {
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        w.L(Op.Mov, Reg.SP, Reg.A, 60_000).L(Op.Mov, Reg.A, Reg.A, 7290).Special(Op.Mts, Reg.A, SpecialReg.Ivec);
        Out(w, TimerDevice.Base + 1, 50_000);
        Out(w, TimerDevice.Base + 2, 1);
        Out(w, InterruptController.Base + 1, 1);
        w.R(Op.Sei, Reg.A, (Reg)1).Label("sleep").Halt().To("sleep");
        w.At(7290 - 90).Mov(Reg.A, 1).I(Op.Out, Reg.A, Reg.A, InterruptController.Base).R(Op.Reti);
        w.Finish();
        Computer board = Create(image, Computer.AllFeatures, 2);
        GateEngine gates = new GateEngine(board, new CpuOptions());
        gates.Run((3L * ClockDevice.CyclesPerSecond) + 1000);
        // The first second was over after 700 cycles.
        Assert.Equal(13, gates.ReadDevices().Clock.Time.Second);
        Assert.True(gates.SimulatedCycles < 200_000, $"{gates.SimulatedCycles} cycles were computed.");
    }

    [Fact]
    public void A_reset_leaves_the_time_alone()
    {
        Computer board = Create(Program(new Random(1)), Computer.AllFeatures, 2);
        GateEngine gates = new GateEngine(board, new CpuOptions());
        gates.StepCycle();
        ClockState wanted = new ClockState { Time = ClockFields.From(new DateTime(2031, 2, 3, 4, 5, 6)), Left = 4000, IsArmed = true, IsHeld = true };
        Assert.True(gates.Store());
        board.Clock.State = wanted;
        gates.StepCycle();
        gates.Reset();
        Assert.Equal(wanted.Time, gates.ReadDevices().Clock.Time);
        Assert.False(gates.ReadDevices().Clock.IsArmed || gates.ReadDevices().Clock.IsHeld);
        Assert.Equal(wanted.Time, board.Clock.State.Time);
    }

    /// <summary>Under the usual setting the board shows the real time and a difference, too.</summary>
    [Fact]
    public void The_board_follows_the_host()
    {
        MovingTime time = new MovingTime();
        Computer board = new Computer(new ComputerOptions { Time = time });
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        w.Label("again");
        foreach (int register in new[] { 70, 71, 76, 75, 74, 73, 72 })
        {
            w.I(Op.In, Reg.B, Reg.A, register).L(Op.Sta, Reg.B, Reg.A, Log + (2 * (register - 70)));
        }
        w.To("again").Finish();
        Lockstep.Image(image)(board.Memory);
        GateEngine gates = new GateEngine(board, new CpuOptions());
        gates.Run(300);
        time.Now += TimeSpan.FromSeconds(100_000);
        gates.Run(600);
        DateTime now = time.Now.DateTime;
        Assert.Equal([now.Year, now.Month, 100_000_000, now.Second, now.Minute, now.Hour, now.Day],
            Enumerable.Range(0, 7).Select((int i) => board.Memory.ReadWord(Log + (2 * i))));
    }

    private static Computer Create(TestMemory image, int features, int waits)
    {
        Computer computer = new Computer(new ComputerOptions { Switches = features, WaitStates = waits, Time = new FixedTime() });
        Lockstep.Image(image)(computer.Memory);
        computer.Clock.Sync = ClockSync.Never;
        ClockState state = computer.Clock.State;
        state.Left = 700;
        computer.Clock.State = state;
        return computer;
    }

    /// <summary>Sets time and alarm in random order and writes down what it reads.</summary>
    private static TestMemory Program(Random random)
    {
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        w.L(Op.Mov, Reg.X, Reg.A, Log);
        for (int i = 0; i < 100; i++)
        {
            int port = random.Next(3) == 0 ? ClockDevice.ControlPort : random.Next(68, 77);
            if (port != 72 && random.Next(2) == 0)
            {
                Out(w, port, port switch { 68 => random.Next(-40, 41), 70 => random.Next(1980, 2100), 71 => random.Next(1, 13), 76 => random.Next(1, 32), 75 or 69 => random.Next(0, 7), _ => random.Next(0, 60) });
            }
            w.I(Op.In, Reg.B, Reg.A, port).R(Op.Stp, Reg.B, Reg.X);
            if (random.Next(4) == 0)
            {
                w.I(Op.In, Reg.B, Reg.A, 73).R(Op.Stp, Reg.B, Reg.X);
            }
        }
        w.R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        w.Finish();
        return image;
    }

    private static void Out(ProgramWriter writer, int port, int value)
    {
        writer.Mov(Reg.A, value).I(Op.Out, Reg.A, Reg.A, port);
    }
}
