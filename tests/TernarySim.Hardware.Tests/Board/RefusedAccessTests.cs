using System.Collections.Concurrent;
using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>
/// Loads and stores that the page guard refuses now and then, with their word in the data cache or not, inside of a page or on its border. Both engines
/// must need the same number of cycles. Until 2026-12-31 the fast engine counted one too few when the word of a refused load was in the cache: the data
/// cache takes such a load away from the bus before the guard has spoken, and in that one cycle Fetch gets the bus for a read that nobody needs.
/// </summary>
public sealed class RefusedAccessTests
{
    private const int Vectors = 72_900;
    private const int Page = 90;

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void BothEnginesNeedTheSameNumberOfCycles(int waits)
    {
        ConcurrentBag<(int Length, string Text)> wrong = [];
        int refused = 0;
        Parallel.For(0, 480, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            (TestMemory image, string text) = Program(seed);
            Computer one = Create(image, waits);
            FastEngine fast = new FastEngine(one);
            Assert.Equal(StopReason.Halted, fast.Run(1_000_000));
            Computer two = Create(image, waits);
            GateEngine gates = new GateEngine(two, new CpuOptions()) { SkipIdleCycles = false };
            while (gates.Simulator.Get("HALTED") < 0 && two.Cpu.Cycles < one.Cpu.Cycles + 1000)
            {
                gates.StepCycle();
            }
            Interlocked.Add(ref refused, (int)fast.Statistics.Traps);
            if (one.Cpu.Cycles != two.Cpu.Cycles)
            {
                wrong.Add((text.Length, $"seed {seed}, {one.Cpu.Cycles} cycles, on gates {two.Cpu.Cycles}: {text}"));
            }
        });
        Assert.True(wrong.IsEmpty, $"{wrong.Count} differ\n{string.Join('\n', wrong.OrderBy(((int Length, string Text) w) => w.Length).Take(9).Select(((int Length, string Text) w) => w.Text))}");
        Assert.True(refused > 300, $"Only {refused} were refused.");
    }

    private static Computer Create(TestMemory image, int waits)
    {
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), WaitStates = waits });
        Lockstep.Image(image)(computer.Memory);
        return computer;
    }

    private static (TestMemory Image, string Text) Program(int seed)
    {
        Random random = new Random(seed);
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        List<string> text = [];
        int features = random.Next(32) | 1;
        // On the border, or some words before it.
        int place = (729 * Page) + 364 - (random.Next(3) * 7);
        w.L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec).L(Op.Mov, Reg.Y, Reg.A, place).L(Op.Mov, Reg.SP, Reg.A, place).Mov(Reg.C, 3).Mov(Reg.D, 5).Mov(Reg.E, 7);
        w.L(Op.Mov, Reg.A, Reg.A, T3.FromPlanes((uint)features, 0) + Computer.GuardSwitch).Special(Op.Mts, Reg.A, SpecialReg.Cfg);
        int known = random.Next(4);
        for (int i = 0; i < 2; i++)
        {
            if ((known >> i & 1) != 0)
            {
                w.L(Op.Mov, Reg.A, Reg.A, (729 * (Page + i)) + random.Next(2)).Special(Op.Mts, Reg.A, SpecialReg.Cause);
            }
        }
        w.Mov(Reg.A, 0).Special(Op.Mts, Reg.A, SpecialReg.Flags);
        text.Add($"features {features}, pages {known}, at {place}");
        for (int i = 2 + random.Next(9); i > 0; i--)
        {
            Reg one = new[] { Reg.C, Reg.D, Reg.E }[random.Next(3)];
            switch (random.Next(8))
            {
                case 0 or 1:
                    w.I(Op.Ld, one, Reg.Y, 0);
                    text.Add("LD " + one);
                    break;
                case 2:
                    w.I(Op.St, one, Reg.Y, 0);
                    text.Add("ST " + one);
                    break;
                case 3:
                    Op op = new[] { Op.Swp, Op.Ldt, Op.Ldp, Op.Stt }[random.Next(4)];
                    w.R(op, one, Reg.Y).L(Op.Mov, Reg.Y, Reg.A, place);
                    text.Add($"{op} {one}");
                    break;
                case 4:
                    w.R(Op.Add, one, Reg.E);
                    text.Add($"ADD {one}, E");
                    break;
                case 5 or 6:
                    w.Mov(Reg.A, -1).Special(Op.Mts, Reg.A, SpecialReg.Cause);
                    text.Add("empty the guard");
                    break;
                default:
                    w.R(random.Next(2) == 0 ? Op.Mul : Op.Mulw, one, Reg.E);
                    text.Add($"MUL {one}, E");
                    break;
            }
        }
        w.Halt();
        w.Label("missing").Special(Op.Mfs, Reg.B, SpecialReg.Cause).I(Op.Add, Reg.B, Reg.B, 5).Special(Op.Mts, Reg.B, SpecialReg.Cause).R(Op.Reti);
        w.Label("read_only").Special(Op.Mfs, Reg.B, SpecialReg.Cause).I(Op.Add, Reg.B, Reg.B, 6).Special(Op.Mts, Reg.B, SpecialReg.Cause).R(Op.Reti);
        w.At(Vectors - 36).To("missing", Op.Jmp, Cond.AL, Form.L);
        w.At(Vectors - 45).To("read_only", Op.Jmp, Cond.AL, Form.L);
        w.Finish();
        return (image, string.Join("; ", text));
    }
}
