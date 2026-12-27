using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Tests;

namespace TernarySim.Machine.Tests;

/// <summary>The math chip as docs/spec/02-machine.md describes it, k=16. What the software of os/lib/float.c gives is what <see cref="TernaryFloat"/> gives; its own tests prove that.</summary>
public sealed class MathChipTests
{
    private const int Command = 144;
    private const int A = 145;
    private const int B = 146;
    private const int Result = 147;
    private const int Here = 148;
    private const int Unit = 4_782_969;
    private const int Busy = 27;
    private const int Finished = -27;

    [Fact]
    public void A_program_sees_whether_the_chip_is_there()
    {
        Computer computer = Asm.NewComputer();
        Assert.Equal(MathDevice.MantissaTrits, computer.ReadPort(Here));
        computer.WritePort(A, 12345);
        computer.HasMathChip = false;
        Assert.All(Enumerable.Range(Command - 4, 9), (int port) => Assert.Equal(0, computer.ReadPort(port)));
        computer.WritePort(A, 1);
        computer.WritePort(Command, MathDevice.Add);
        Assert.Equal(0, computer.ReadPort(Command));
        computer.HasMathChip = true;
        Assert.Equal((0, 0, 14), (computer.ReadPort(A), computer.ReadPort(Command), computer.ReadPort(Here)));
        Assert.True(Asm.NewComputer().HasMathChip);
        Assert.False(new Computer(new ComputerOptions { MathChip = false }).HasMathChip);
    }

    [Fact]
    public void Registers_keep_what_is_written_and_are_locked_while_the_chip_works()
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(A, T3.WordMax);
        computer.WritePort(B, -7_654_321);
        computer.WritePort(Result, 5);
        computer.WritePort(Here, 5);
        Assert.Equal((T3.WordMax, -7_654_321, 0, 14, 0), (computer.ReadPort(A), computer.ReadPort(B), computer.ReadPort(Result), computer.ReadPort(Here), computer.ReadPort(Command)));
        computer.WritePort(Command, 0);
        computer.WritePort(Command, 9);
        Assert.Equal(0, computer.ReadPort(Command));
        computer.WritePort(Command, MathDevice.Add);
        Assert.Equal(Busy, computer.ReadPort(Command));
        computer.WritePort(A, 1);
        computer.WritePort(Command, MathDevice.Divide);
        computer.Advance(3);
        Assert.Equal(Busy, computer.ReadPort(Command));
        computer.Advance(1);
        Assert.Equal(Finished + 1, computer.ReadPort(Command));
        Assert.Equal((T3.WordMax, TernaryFloat.Add(T3.WordMax, -7_654_321)), (computer.ReadPort(A), computer.ReadPort(Result)));
        computer.Reset();
        Assert.Equal((0, 0, 0, 0), (computer.ReadPort(A), computer.ReadPort(B), computer.ReadPort(Result), computer.ReadPort(Command)));
    }

    [Theory]
    [InlineData(MathDevice.Add, 4)]
    [InlineData(MathDevice.Subtract, 4)]
    [InlineData(MathDevice.Compare, 4)]
    [InlineData(MathDevice.Multiply, 16)]
    [InlineData(MathDevice.Divide, 34)]
    [InlineData(MathDevice.FromWhole, 2)]
    [InlineData(MathDevice.ToWhole, 6)]
    [InlineData(MathDevice.Round, 6)]
    public void Every_order_takes_its_number_of_cycles(int order, int cycles)
    {
        Computer computer = Asm.NewComputer();
        foreach (int tells in new[] { 0, MathDevice.Tells })
        {
            computer.WritePort(A, 1_594_323);
            computer.WritePort(B, Unit + 1_000_000);
            computer.WritePort(Command, order + tells);
            Assert.Equal(tells == 0 ? long.MaxValue : cycles, computer.CyclesUntilNextEvent);
            computer.Advance(cycles - 1);
            Assert.True(computer.ReadPort(Command) > 0);
            Assert.Equal((true, 0), (computer.MathChip.IsBusy, computer.PendingLines));
            computer.Advance(1);
            Assert.Equal((false, tells == 0 ? 0 : 1 << InterruptController.MathLine), (computer.MathChip.IsBusy, computer.PendingLines));
        }
    }

    [Fact]
    public void Every_result_has_the_trits_of_the_software()
    {
        int[] kinds = new int[4];
        Computer computer = Asm.NewComputer();
        foreach ((int a, int b) in Pairs(new Random(5), 60_000))
        {
            foreach (int order in MathOrders.All)
            {
                (int expected, int status) = MathOrders.Expect(order, a, b);
                computer.WritePort(A, a);
                computer.WritePort(B, b);
                computer.WritePort(Command, order);
                computer.Advance(40);
                int result = computer.ReadPort(Result);
                int state = computer.ReadPort(Command);
                if (result != expected || state != status)
                {
                    Assert.Fail($"order {order}, {a} and {b}: {result} and status {state} instead of {expected} and {status}");
                }
                kinds[0] += T3.GetTrit(status, 1) > 0 ? 1 : 0;
                kinds[1] += T3.GetTrit(status, 1) < 0 ? 1 : 0;
                kinds[2] += T3.GetTrit(status, 2) > 0 ? 1 : 0;
                kinds[3] += T3.GetTrit(status, 0) == 0 ? 1 : 0;
            }
        }
        Assert.All(kinds, (int count) => Assert.True(count > 1000, string.Join(' ', kinds)));
    }

    [Fact]
    public void A_snapshot_in_the_middle_goes_on()
    {
        Random random = new(6);
        foreach (int order in MathOrders.All)
        {
            for (int cycles = 0; cycles < 38; cycles++)
            {
                (int a, int b) = Pairs(random, 1).First();
                Computer computer = Asm.NewComputer();
                computer.WritePort(A, a);
                computer.WritePort(B, b);
                computer.WritePort(Command, order + MathDevice.Tells);
                computer.Advance(cycles);
                Computer loaded = Asm.NewComputer();
                Snapshot.Restore(loaded, Snapshot.Save(computer));
                Assert.Equal(computer.MathChip.State, loaded.MathChip.State);
                loaded.Advance(40);
                Assert.Equal(MathOrders.Expect(order, a, b), (loaded.ReadPort(Result), loaded.ReadPort(Command)));
                Assert.Equal(1 << InterruptController.MathLine, loaded.PendingLines);
            }
        }
    }

    [Fact]
    public void An_older_snapshot_gives_a_chip_as_after_a_reset()
    {
        Computer old = Asm.NewComputer();
        old.WritePort(119, 55);
        old.WritePort(127, 4);
        Computer computer = Asm.NewComputer();
        computer.WritePort(A, 5);
        computer.WritePort(Command, MathDevice.Divide);
        Snapshot.Restore(computer, DmaTests.Pack(OldSnapshots.Version13(Snapshot.Save(old)), 13));
        Assert.Equal((55, 4), (computer.ReadPort(119), computer.ReadPort(127)));
        Assert.Equal(new MathState(), computer.MathChip.State);
    }

    /// <summary>A program that calculates is taken back step by step, and forward again.</summary>
    [Fact]
    public void Steps_back_bring_the_chip_along()
    {
        Computer computer = Asm.NewComputer();
        Asm a = new Asm(computer.Memory, 1000);
        a.L(Op.Mov, Asm.A, Asm.A, 1_594_323).L(Op.Mov, Asm.B, Asm.B, 6_000_000).I(Op.Mov, Asm.D, Asm.D, 20).R(Op.Sei, 0, -1);
        int next = a.Here;
        a.I(Op.Out, Asm.A, 0, A).I(Op.Out, Asm.B, 0, B).I(Op.Mov, Asm.C, Asm.C, MathDevice.Divide).I(Op.Out, Asm.C, 0, Command);
        int wait = a.Here;
        a.I(Op.In, Asm.C, 0, Command).I(Op.Cmp, Asm.C, Asm.C, 0).Jump(Op.Jmp, Cond.GT, wait).I(Op.In, Asm.A, 0, Result).Jump(Op.Djnz, Cond.AL, next, Asm.D).R(Op.Hlt);
        FastEngine engine = new FastEngine(computer);
        engine.Recording = true;
        List<(MathState State, long Cycles)> path = [];
        do
        {
            path.Add((computer.MathChip.State, computer.Cpu.Cycles));
        }
        while (engine.Step() != StopReason.Halted);
        int last = computer.ReadPort(Result);
        while (engine.RecordedSteps > 7)
        {
            Assert.True(engine.StepBack());
        }
        Assert.Equal(path[7], (computer.MathChip.State, computer.Cpu.Cycles));
        Assert.Equal(StopReason.Halted, engine.Run(1_000_000));
        Assert.Equal(last, computer.ReadPort(Result));
    }

    private static IEnumerable<(int A, int B)> Pairs(Random random, int count)
    {
        return MathOrders.Pairs(random, count);
    }
}
