using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>U24 on the board: the alarm of U23 and the end of an order of U19 interrupt both engines in the same clock cycle.</summary>
public sealed class SecondInterruptBoardTests
{
    private const int Vectors = 72_900;
    private const int Log = 3000;
    private const int From = 20_000;
    private const int To = 21_000;

    /// <summary>Asleep and at work, with every setting of the switches: the handler sees the same cycle, the same place and the same ports.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    public void Alarm_and_block_mover_interrupt_both_engines_in_the_same_cycle(int waits)
    {
        int interrupts = 0;
        Parallel.For(0, 64, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int index) =>
        {
            (int features, bool sleeps) = (index % 32, index >= 32);
            TestMemory image = Program(new Random(index), sleeps);
            int[][] seen = new int[2][];
            for (int engine = 0; engine < 2; engine++)
            {
                Computer computer = Create(image, features, waits);
                if (engine == 0)
                {
                    new FastEngine(computer).Run(9000);
                }
                else
                {
                    GateEngine gates = new GateEngine(computer, new CpuOptions());
                    gates.Run(9000);
                    Assert.True(gates.Store());
                }
                // Four words for each interrupt, the first of them the cycle. The last interrupt may have been cut off.
                seen[engine] = Enumerable.Range(0, 60).Where((int i) => computer.Memory.ReadWord(Log + (8 * i)) is > 0 and < 8700)
                    .SelectMany((int i) => Enumerable.Range(4 * i, 4)).Select((int i) => computer.Memory.ReadWord(Log + (2 * i))).ToArray();
                Assert.Equal(computer.Memory.ReadTryte(From + 5), computer.Memory.ReadTryte(To + 5));
            }
            Assert.True(seen[0].SequenceEqual(seen[1]), $"switches {features}: {string.Join(' ', seen[0])}, on gates {string.Join(' ', seen[1])}");
            Interlocked.Add(ref interrupts, seen[0].Length / 4);
            Assert.Contains(-19, seen[0]);
            Assert.Contains(-20, seen[0]);
        });
        Assert.True(interrupts >= 128 + 64, $"{interrupts} interrupts");
    }

    /// <summary>What U24 holds goes along when the engines take turns, also in the middle of a transfer that will ask at its end.</summary>
    [Fact]
    public void The_engines_can_take_turns()
    {
        Parallel.For(0, 12, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            Random random = new Random(100 + seed);
            Computer computer = Create(Program(random, sleeps: false), Computer.AllFeatures, 2);
            GateEngine gates = new GateEngine(computer, new CpuOptions());
            FastEngine fast = new FastEngine(computer);
            while (computer.Cpu.Cycles < 9000)
            {
                gates.Run(random.Next(1, 200));
                (int Pending, int Enabled) before = (gates.ReadDevices().Pending, gates.ReadDevices().Enabled);
                gates.Rewind();
                Assert.Equal(before, (GateEngine.ReadDevices(computer).Pending, GateEngine.ReadDevices(computer).Enabled));
                fast.Run(random.Next(1, 200));
            }
            int[] vectors = Enumerable.Range(0, 10).Select((int i) => computer.Memory.ReadWord(Log + (8 * i) + 6)).ToArray();
            Assert.Contains(-19, vectors);
            Assert.Contains(-20, vectors);
        });
    }

    /// <summary>An alarm that is hours away costs no computed cycles, and it wakes the board.</summary>
    [Fact]
    public void The_board_sleeps_until_the_alarm()
    {
        Computer computer = Create(Program(new Random(1), sleeps: true, minutes: 2), Computer.AllFeatures, 2);
        GateEngine gates = new GateEngine(computer, new CpuOptions());
        gates.Run(125L * ClockDevice.CyclesPerSecond);
        Assert.True(gates.Store());
        int[] vectors = Enumerable.Range(0, 10).Select((int i) => computer.Memory.ReadWord(Log + (8 * i) + 6)).ToArray();
        Assert.Contains(-19, vectors);
        Assert.True(gates.SimulatedCycles < 20_000, $"{gates.SimulatedCycles} cycles were computed.");
    }

    private static Computer Create(TestMemory image, int features, int waits)
    {
        Computer computer = new Computer(new ComputerOptions { Switches = T3.FromPlanes((uint)features, 0), WaitStates = waits, Time = new FixedTime() });
        if (features == Computer.AllFeatures)
        {
            computer.Switches = Computer.AllFeatures;
            computer.Cpu.Cfg = Computer.AllFeatures;
        }
        Lockstep.Image(image)(computer.Memory);
        computer.Clock.Sync = ClockSync.Never;
        ClockState state = computer.Clock.State;
        state.Left = 2500;
        computer.Clock.State = state;
        return computer;
    }

    /// <summary>Sets the alarm to the next second (or some minutes later), lets the block mover work with a wish for an interrupt, and sleeps or counts.</summary>
    private static TestMemory Program(Random random, bool sleeps, int minutes = 0)
    {
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        w.L(Op.Mov, Reg.SP, Reg.A, 60_000).L(Op.Mov, Reg.X, Reg.A, Log).L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec);
        Out(w, InterruptController.SecondBase + 1, 4);
        DateTime at = ClockFields.From(new FixedTime().GetLocalNow().DateTime).ToDateTime().AddSeconds(1).AddMinutes(minutes);
        Out(w, 68, ClockDevice.AlarmBank);
        foreach ((int port, int value) in new[] { (70, at.Year), (71, at.Month), (76, at.Day), (75, at.Hour), (74, at.Minute), (73, at.Second) })
        {
            Out(w, port, value);
        }
        Out(w, 68, ClockDevice.Alarm - ClockDevice.AlarmBank);
        Out(w, -8, From);
        Out(w, -7, To);
        Out(w, -6, random.Next(20, 400));
        w.R(Op.Sei, Reg.A, (Reg)1);
        for (int i = random.Next(8); i > 0; i--)
        {
            w.R(Op.Add, Reg.C, Reg.D);
        }
        Out(w, -9, 1 + 27);
        w.Label("on");
        if (sleeps)
        {
            w.Halt();
        }
        else
        {
            w.R(Op.Add, Reg.C, Reg.D).L(Op.Sta, Reg.C, Reg.A, 40_000).R(Op.Mul, Reg.C, Reg.C);
        }
        w.To("on");
        foreach (int vector in new[] { -19, -20 })
        {
            w.Label("handler" + vector).R(Op.Stp, Reg.A, Reg.SP).Special(Op.Mfs, Reg.A, SpecialReg.Cyc).R(Op.Stp, Reg.A, Reg.X)
                .Special(Op.Mfs, Reg.A, SpecialReg.Epc).R(Op.Stp, Reg.A, Reg.X).I(Op.In, Reg.A, Reg.A, 126).R(Op.Stp, Reg.A, Reg.X)
                .I(Op.Mov, Reg.A, Reg.A, vector).R(Op.Stp, Reg.A, Reg.X);
            if (vector == -19)
            {
                Out(w, 68, -ClockDevice.Rang);
            }
            else
            {
                // The next order, or none any more.
                w.L(Op.Mov, Reg.A, Reg.A, 1 + (27 * random.Next(2))).I(Op.Out, Reg.A, Reg.A, -9);
            }
            Out(w, 126, vector == -19 ? 1 : 3);
            w.R(Op.Reti);
        }
        foreach (int vector in new[] { -19, -20 })
        {
            w.At(Vectors + (9 * vector)).To("handler" + vector, Op.Jmp, Cond.AL, Form.L);
        }
        w.Finish();
        return image;
    }

    private static void Out(ProgramWriter writer, int port, int value)
    {
        writer.Mov(Reg.A, value).I(Op.Out, Reg.A, Reg.A, port);
    }
}
