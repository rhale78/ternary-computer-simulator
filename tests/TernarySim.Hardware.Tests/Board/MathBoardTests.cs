using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.Tests;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>U25 on the board: programs that calculate, poll and wait for line 11 need the same cycles on both engines.</summary>
public sealed class MathBoardTests
{
    private const int Vectors = 72_900;
    private const int Log = 3000;
    private const int LogEnd = 12_000;
    private const int Rounds = 40;

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    public void Both_engines_need_the_same_cycles(int waits)
    {
        Parallel.For(0, 48, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            TestMemory image = Program(seed, out List<(int, int, int)> _, tells: seed % 7 != 0);
            Computer one = Create(image, seed % 32, waits, seed % 7 != 0);
            Assert.Equal(StopReason.Halted, new FastEngine(one).Run(1_000_000));
            Computer two = Create(image, seed % 32, waits, seed % 7 != 0);
            GateEngine gates = new GateEngine(two, new CpuOptions());
            Assert.Equal(StopReason.Halted, gates.Run(1_000_000));
            Assert.True(gates.Store());
            Compare(one, two, $"seed {seed}");
        });
    }

    /// <summary>The engines take turns, also in the middle of a division. The results are those of the software.</summary>
    [Theory]
    [InlineData(CircuitLevel.Gates, 24)]
    [InlineData(CircuitLevel.Transistors, 2)]
    public void The_engines_can_take_turns(CircuitLevel level, int programs)
    {
        int busy = 0;
        Parallel.For(0, programs, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            TestMemory image = Program(seed, out List<(int Order, int A, int B)> orders);
            Computer one = Create(image, seed % 32, 2, true);
            Assert.Equal(StopReason.Halted, new FastEngine(one).Run(1_000_000));
            Computer two = Create(image, seed % 32, 2, true);
            FastEngine fast = new FastEngine(two);
            GateEngine gates = new GateEngine(two, new CpuOptions(), level);
            Random random = new Random(seed);
            StopReason reason = StopReason.Budget;
            for (int turn = 0; reason != StopReason.Halted; turn++)
            {
                reason = turn % 2 == 0 ? fast.Run(random.Next(1, 150)) : gates.Run(random.Next(1, 150));
                Assert.True(turn < 20_000, "The program never ends.");
                Interlocked.Add(ref busy, turn % 2 == 1 && gates.ReadDevices().Math.Phase != MathPhase.Idle ? 1 : 0);
                if (turn % 2 == 1)
                {
                    Assert.True(gates.Store());
                }
            }
            foreach (Computer computer in new[] { one, two })
            {
                for (int i = 0; i < orders.Count; i++)
                {
                    (int order, int a, int b) = orders[i];
                    (int Result, int Status) expected = MathOrders.Expect(order, a, b);
                    Assert.Equal((i, expected), (i, (computer.Memory.ReadWord(LogEnd + (4 * i)), computer.Memory.ReadWord(LogEnd + (4 * i) + 2))));
                }
            }
        });
        Assert.True(busy > programs, $"The chip was at work only {busy} times.");
    }

    /// <summary>Somebody moves the switch while the machine runs on gates.</summary>
    [Fact]
    public void The_switch_works_at_once()
    {
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        w.L(Op.Mov, Reg.X, Reg.A, Log).Label("again").I(Op.In, Reg.B, Reg.A, 148).R(Op.St, Reg.B, Reg.X).To("again").Finish();
        Computer computer = Create(image, 0, 2, true);
        GateEngine gates = new GateEngine(computer, new CpuOptions());
        foreach (bool isThere in new[] { true, false, true })
        {
            computer.HasMathChip = isThere;
            gates.SeeOutside();
            gates.Run(200);
            Assert.Equal(isThere ? 1 : -1, gates.Simulator.Get("MATH"));
            Assert.True(gates.Store());
            Assert.Equal(isThere ? 14 : 0, computer.Memory.ReadWord(Log));
        }
    }

    private static void Compare(Computer one, Computer two, string place)
    {
        // The circuits run on for a moment after HLT. The program itself has written down its cycles, so they are in the memory.
        Assert.Equal((place, one.Cpu.Instructions), (place, two.Cpu.Instructions));
        Assert.Equal(one.Cpu.Registers, two.Cpu.Registers);
        Assert.True(one.Memory.Ram.AsSpan().SequenceEqual(two.Memory.Ram), place);
        Assert.Equal(one.MathChip.State, two.MathChip.State);
    }

    private static Computer Create(TestMemory image, int features, int waits, bool chip)
    {
        Computer computer = new Computer(new ComputerOptions { Switches = T3.FromPlanes((uint)features, 0), WaitStates = waits, Time = new FixedTime(), MathChip = chip });
        Lockstep.Image(image)(computer.Memory);
        computer.Clock.Sync = ClockSync.Never;
        return computer;
    }

    /// <summary>Forty orders. After some of them the program reads STATUS until it is ready, after others it works on and waits for the interrupt.</summary>
    private static TestMemory Program(int seed, out List<(int Order, int A, int B)> orders, bool tells = true)
    {
        Random random = new Random(seed);
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        orders = [];
        w.L(Op.Mov, Reg.SP, Reg.A, 60_000).L(Op.Mov, Reg.X, Reg.A, Log).L(Op.Mov, Reg.Y, Reg.A, LogEnd).L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec);
        w.Mov(Reg.A, 9).I(Op.Out, Reg.A, Reg.A, InterruptController.SecondBase + 1).R(Op.Sei, Reg.A, (Reg)1);
        foreach ((int a, int b) in MathOrders.Pairs(random, Rounds))
        {
            int order = MathOrders.All[random.Next(MathOrders.All.Length)];
            bool waits = tells && random.Next(3) == 0;
            orders.Add((order, a, b));
            string wait = "wait" + orders.Count;
            w.L(Op.Mov, Reg.A, Reg.A, a).L(Op.Mov, Reg.B, Reg.A, b).I(Op.Out, Reg.A, Reg.A, 145).I(Op.Out, Reg.B, Reg.A, 146).Mov(Reg.D, 0);
            w.Mov(Reg.C, order + (waits ? MathDevice.Tells : 0)).I(Op.Out, Reg.C, Reg.A, 144);
            for (int i = random.Next(10); i > 0; i--)
            {
                if (random.Next(2) == 0)
                {
                    w.R(Op.Mul, Reg.E, Reg.B);
                }
                else
                {
                    // Too early: the order goes on without these.
                    w.I(Op.In, Reg.E, Reg.A, random.Next(144, 149)).R(Op.Stp, Reg.E, Reg.X);
                }
            }
            w.Label(wait);
            if (waits)
            {
                w.I(Op.Cmp, Reg.D, Reg.D, 0).To(wait, Op.Jmp, Cond.EQ);
            }
            else
            {
                w.I(Op.In, Reg.C, Reg.A, 144).I(Op.Cmp, Reg.C, Reg.C, 0).To(wait, Op.Jmp, Cond.GT);
            }
            w.I(Op.In, Reg.C, Reg.A, 147).R(Op.Stp, Reg.C, Reg.Y).I(Op.In, Reg.C, Reg.A, 144).R(Op.Stp, Reg.C, Reg.Y);
            w.Special(Op.Mfs, Reg.C, SpecialReg.Cyc).R(Op.Stp, Reg.C, Reg.X);
        }
        w.R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        w.Label("handler").R(Op.Stp, Reg.A, Reg.SP).Special(Op.Mfs, Reg.A, SpecialReg.Cyc).R(Op.Stp, Reg.A, Reg.X).Mov(Reg.A, 9).I(Op.Out, Reg.A, Reg.A, InterruptController.SecondBase)
            .Mov(Reg.D, 1).R(Op.Ldm, Reg.A, Reg.SP).R(Op.Reti);
        w.At(Vectors + (9 * (-10 - InterruptController.MathLine))).To("handler", Op.Jmp, Cond.AL, Form.L);
        w.Finish();
        return image;
    }
}
