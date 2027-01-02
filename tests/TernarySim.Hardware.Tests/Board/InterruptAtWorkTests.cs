using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>
/// An interrupt that finds the processor at work takes the place of the instruction in Decode. Both engines must choose the same instruction and
/// enter the handler in the same cycle, whatever the older instructions wait for.
/// </summary>
public sealed class InterruptAtWorkTests
{
    private const int Vectors = 72_900;
    private const int Log = 3000;
    private const int Notes = 60;

    /// <summary>What the handler saw: the cycle counter, the timer, where it goes back to, and the flags it goes back with.</summary>
    private sealed record Note(int Cycle, int Count, int Return, int Flags);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    public void The_timer_interrupts_both_engines_at_the_same_instruction(int waits)
    {
        Compare(waits, 1000 * waits, 96);
    }

    [Theory]
    [Trait("Kind", "Long")]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    public void Hundreds_of_programs_are_interrupted_at_the_same_instruction(int waits)
    {
        Compare(waits, 100_000 + (1000 * waits), 320);
    }

    /// <summary>The same programs, and now and then they sleep until the next tick. It may come while HLT is still behind a multiplication or a fetch.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    public void Programs_that_sleep_have_the_same_causes(int waits)
    {
        Compare(waits, 7064 + (1000 * waits), 32, sleeps: true);
    }

    private static void Compare(int waits, int firstSeed, int programs, bool sleeps = false)
    {
        Lock gate = new Lock();
        List<string> wrong = [];
        int notes = 0;
        Parallel.For(0, programs, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int index) =>
        {
            int seed = firstSeed + index;
            int features = index % 32;
            TestMemory image = Program(seed, sleeps);
            Computer one = Create(image, features, waits);
            FastEngine fast = new FastEngine(one);
            Assert.Equal(StopReason.Halted, fast.Run(1_000_000));
            Computer two = Create(image, features, waits);
            GateEngine gates = new GateEngine(two, new CpuOptions()) { SkipIdleCycles = seed % 2 == 0 };
            Assert.Equal(StopReason.Halted, gates.Run(1_000_000));
            Assert.True(gates.Store());
            long[] model = fast.Statistics.CyclesByCause();
            long[] circuit = Enum.GetValues<CycleCause>().Select((CycleCause cause) => gates.Causes[cause]).ToArray();
            // The circuits run on for a moment after the last HLT.
            circuit[(int)CycleCause.Asleep] -= circuit.Sum() - model.Sum();
            Note[] seen = Read(one.Memory);
            Note[] seenOnGates = Read(two.Memory);
            Interlocked.Add(ref notes, seen.Length);
            int same = seen.Zip(seenOnGates).TakeWhile(((Note Fast, Note Gates) pair) => pair.Fast == pair.Gates).Count();
            string problem = same < Math.Max(seen.Length, seenOnGates.Length)
                ? $"interrupt {same}: {seen.ElementAtOrDefault(same)}, on gates {seenOnGates.ElementAtOrDefault(same)}"
                : !one.Cpu.Registers.SequenceEqual(two.Cpu.Registers) ? $"registers {string.Join(' ', one.Cpu.Registers)}, on gates {string.Join(' ', two.Cpu.Registers)}"
                : !model.SequenceEqual(circuit) ? $"causes {string.Join(' ', model)}, on gates {string.Join(' ', circuit)}" : "";
            if (problem != "")
            {
                lock (gate)
                {
                    wrong.Add($"seed {seed} features {features}: {problem}");
                }
            }
        });
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {programs} differ\n{string.Join('\n', wrong.Take(12))}");
        Assert.True(notes > programs * 5, $"Only {notes} interrupts.");
    }

    private static Note[] Read(MemorySystem memory)
    {
        return Enumerable.Range(0, Notes).Select((int i) => Log + (8 * i)).TakeWhile((int at) => memory.ReadWord(at) > 0)
            .Select((int at) => new Note(memory.ReadWord(at), memory.ReadWord(at + 2), memory.ReadWord(at + 4), memory.ReadWord(at + 6))).ToArray();
    }

    internal static Computer Create(TestMemory image, int features, int waits)
    {
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), WaitStates = waits, Switches = T3.FromPlanes((uint)features, 0) });
        Lockstep.Image(image)(computer.Memory);
        return computer;
    }

    /// <summary>A loop of all sorts of instructions that wait for each other, and a timer that interrupts it again and again.</summary>
    internal static TestMemory Program(int seed, bool sleeps = false)
    {
        Random random = new Random(seed);
        Random sleepy = new Random(seed + 1_000_003);
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        w.L(Op.Mov, Reg.SP, Reg.A, 60_000).L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec).Mov(Reg.X, Log);
        Out(w, 19, random.Next(250, 600));
        Out(w, 10, 1);
        Out(w, 20, 1);
        w.Mov(Reg.Y, 5000).Mov(Reg.C, 3).Mov(Reg.D, 5).Mov(Reg.E, 7).L(Op.Mov, Reg.FP, Reg.A, 12).R(Op.Sei, Reg.A, (Reg)1).Label("again");
        Reg[] free = [Reg.C, Reg.D, Reg.E];
        for (int i = 0; i < 50; i++)
        {
            Reg one = free[random.Next(3)];
            Reg two = free[random.Next(3)];
            string next = "next" + i;
            switch (random.Next(18))
            {
                case 16:
                    // The line may be asking all this time. It gets through when it is switched on again, and then the question is behind which instruction.
                    Out(w, 10, 0);
                    w.R(random.Next(2) == 0 ? Op.Mulw : Op.Add, one, two).R(Op.Ld, one, Reg.Y);
                    Out(w, 10, 1);
                    break;
                case 17:
                    w.Mov(two, 1 + random.Next(9)).R(random.Next(2) == 0 ? Op.Mulw : Op.Divm, two, one).R(Op.Add, two, one);
                    break;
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
                    w.I(Op.Out, one, Reg.A, 200);
                    break;
                case 6:
                    w.I(Op.In, one, Reg.A, 91);
                    break;
                case 7:
                    w.R(Op.Sei, Reg.A, (Reg)(random.Next(2) == 0 ? -1 : 1));
                    break;
                case 8:
                    w.Special(Op.Mts, one, SpecialReg.Scr0);
                    break;
                case 9:
                    w.To(next, Op.Jmp, random.Next(3) switch { 0 => Cond.AL, 1 => Cond.EQ, _ => Cond.GT }, Form.L).R(Op.Mul, one, two).Label(next);
                    break;
                case 10:
                    w.Special(Op.Mfs, one, SpecialReg.Cyc);
                    break;
                case 11:
                    w.To("leaf", Op.Call, Cond.AL, Form.L);
                    break;
                default:
                    w.R(random.Next(2) == 0 ? Op.Add : Op.Sub, one, two);
                    break;
            }
            if (sleeps && sleepy.Next(8) == 0)
            {
                w.R(Op.Sei, Reg.A, (Reg)1).Halt();
            }
        }
        w.R(Op.Sei, Reg.A, (Reg)1).To("again", Op.Djnz, Cond.AL, Form.I, Reg.FP).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        w.Label("leaf").R(Op.Add, Reg.C, Reg.E).R(Op.Ret);
        w.Label("tick").Special(Op.Mfs, Reg.B, SpecialReg.Cyc).R(Op.Stp, Reg.B, Reg.X).I(Op.In, Reg.B, Reg.A, 18).R(Op.Stp, Reg.B, Reg.X);
        w.Special(Op.Mfs, Reg.B, SpecialReg.Epc).R(Op.Stp, Reg.B, Reg.X).Special(Op.Mfs, Reg.B, SpecialReg.Efl).R(Op.Stp, Reg.B, Reg.X);
        Out(w, 9, 1);
        w.R(Op.Reti);
        w.At(Vectors - 90).To("tick", Op.Jmp, Cond.AL, Form.L);
        w.Finish();
        return image;
    }

    private static void Out(ProgramWriter writer, int port, int value)
    {
        writer.Mov(Reg.A, value).I(Op.Out, Reg.A, Reg.A, port);
    }
}
