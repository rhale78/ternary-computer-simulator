using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.Tests;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>U27 on the board: programs that calculate and look at STATUS need the same cycles on both engines.</summary>
public sealed class BinaryBoardTests
{
    private const int Log = 3000;
    private const int Results = 12_000;
    private const int Rounds = 30;

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    public void Both_engines_need_the_same_cycles(int waits)
    {
        Parallel.For(0, 24, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            TestMemory image = Program(seed, out List<(int, uint, uint)> _);
            Computer one = Create(image, seed % 32, waits);
            Assert.Equal(StopReason.Halted, new FastEngine(one).Run(1_000_000));
            Computer two = Create(image, seed % 32, waits);
            GateEngine gates = new GateEngine(two, new CpuOptions());
            Assert.Equal(StopReason.Halted, gates.Run(1_000_000));
            Assert.True(gates.Store());
            Assert.Equal((seed, one.Cpu.Instructions), (seed, two.Cpu.Instructions));
            Assert.Equal(one.Cpu.Registers, two.Cpu.Registers);
            Assert.True(one.Memory.Ram.AsSpan().SequenceEqual(two.Memory.Ram), $"seed {seed}");
            Assert.Equal(one.Binary.State, two.Binary.State);
        });
    }

    /// <summary>The engines take turns, also in the middle of a division. The results are those of C#.</summary>
    [Theory]
    [InlineData(CircuitLevel.Gates, 12)]
    [InlineData(CircuitLevel.Transistors, 1)]
    public void The_engines_can_take_turns(CircuitLevel level, int programs)
    {
        int busy = 0;
        Parallel.For(0, programs, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            TestMemory image = Program(seed, out List<(int Order, uint A, uint B)> orders);
            Computer computer = Create(image, seed % 32, 2);
            FastEngine fast = new FastEngine(computer);
            GateEngine gates = new GateEngine(computer, new CpuOptions(), level);
            Random random = new Random(seed);
            StopReason reason = StopReason.Budget;
            for (int turn = 0; reason != StopReason.Halted; turn++)
            {
                reason = turn % 2 == 0 ? fast.Run(random.Next(1, 150)) : gates.Run(random.Next(1, 150));
                Assert.True(turn < 20_000, "The program never ends.");
                Interlocked.Add(ref busy, turn % 2 == 1 && gates.ReadDevices().Binary.Phase != BinaryPhase.Idle ? 1 : 0);
                if (turn % 2 == 1)
                {
                    Assert.True(gates.Store());
                }
            }
            for (int i = 0; i < orders.Count; i++)
            {
                (int order, uint a, uint b) = orders[i];
                uint expected = BinaryOrders.Expect(order, a, b, 0).A;
                Assert.Equal((i, order, BinaryOrders.Coded(expected & 0xFFFF), BinaryOrders.Coded(expected >> 16)),
                    (i, order, computer.Memory.ReadWord(Results + (4 * i)), computer.Memory.ReadWord(Results + (4 * i) + 2)));
            }
        });
        Assert.True(busy > programs, $"The chip was at work only {busy} times.");
    }

    private static Computer Create(TestMemory image, int features, int waits)
    {
        Computer computer = new Computer(new ComputerOptions { Switches = T3.FromPlanes((uint)features, 0), WaitStates = waits, Time = new FixedTime() });
        Lockstep.Image(image)(computer.Memory);
        computer.Clock.Sync = ClockSync.Never;
        return computer;
    }

    /// <summary>Thirty orders with two numbers of 32 bits each. Now and then the program looks at a register too early.</summary>
    private static TestMemory Program(int seed, out List<(int Order, uint A, uint B)> orders)
    {
        Random random = new Random(seed);
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        orders = [];
        int waits = 0;
        w.L(Op.Mov, Reg.X, Reg.A, Log).L(Op.Mov, Reg.Y, Reg.A, Results);
        void Write(int register, int value)
        {
            string wait = "wait" + waits++;
            w.L(Op.Mov, Reg.A, Reg.A, value).I(Op.Out, Reg.A, Reg.A, BinaryDevice.Base + register);
            for (int i = random.Next(4); i > 0; i--)
            {
                w.I(Op.In, Reg.E, Reg.A, BinaryDevice.Base + random.Next(-4, 5)).R(Op.Stp, Reg.E, Reg.X);
            }
            w.Label(wait).I(Op.In, Reg.C, Reg.A, BinaryDevice.Base).I(Op.Cmp, Reg.C, Reg.C, BinaryDevice.StateTrit / 2).To(wait, Op.Jmp, Cond.GT);
        }
        for (int i = 0; i < Rounds; i++)
        {
            int order = BinaryOrders.All[random.Next(BinaryOrders.All.Length)];
            if (order == BinaryDevice.Exchange)
            {
                order = BinaryDevice.Xor;
            }
            uint a = BinaryOrders.Value(random);
            uint b = BinaryOrders.Value(random);
            orders.Add((order, a, b));
            Write(BinaryDevice.HalfPort, (int)(a >> 16));
            Write(BinaryDevice.HalfPort, (int)(a & 0xFFFF));
            Write(BinaryDevice.SecondHalfPort, (int)(b >> 16));
            Write(BinaryDevice.SecondHalfPort, (int)(b & 0xFFFF));
            Write(BinaryDevice.OrderPort, order);
            w.I(Op.In, Reg.B, Reg.A, BinaryDevice.Base + BinaryDevice.LowPort).R(Op.Stp, Reg.B, Reg.Y);
            w.I(Op.In, Reg.B, Reg.A, BinaryDevice.Base + BinaryDevice.UpperPort).R(Op.Stp, Reg.B, Reg.Y);
            w.Special(Op.Mfs, Reg.C, SpecialReg.Cyc).R(Op.Stp, Reg.C, Reg.X);
        }
        w.Halt();
        w.Finish();
        return image;
    }
}
