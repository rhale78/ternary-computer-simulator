using System.Text;
using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;
using Xunit.Abstractions;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>How well the fast engine predicts the cycles that the gates really need.</summary>
public sealed class BoardTimingTests
{
    private static readonly string[] Names = ["sort", "copy", "recursion", "digits", "walk"];

    private readonly ITestOutputHelper _output;

    public BoardTimingTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void The_timing_model_is_exact_for_the_usual_settings()
    {
        Compare(1, [0, 1, 7, 15, 31]);
    }

    [Theory]
    [Trait("Kind", "Long")]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(8)]
    public void The_timing_model_is_exact_for_every_switch_setting(int waits)
    {
        Compare(waits, Enumerable.Range(0, 32).ToArray());
    }

    private void Compare(int waits, int[] settings)
    {
        string[] lines = new string[settings.Length];
        long worst = 0;
        Lock gate = new Lock();
        Parallel.For(0, settings.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int index) =>
        {
            int features = settings[index];
            int cfg = T3.FromPlanes((uint)features, 0);
            StringBuilder line = new StringBuilder();
            string[] switches = ["PIPE", "FWD", "BP", "IC", "DC"];
            line.Append(string.Join('+', switches.Where((string _, int i) => (features & (1 << i)) != 0)).PadRight(20));
            foreach (string name in Names)
            {
                (long gates, long model, long instructions) = Measure(name, cfg, waits);
                long error = model - gates;
                line.Append($"{name} {gates,7} {error,3}  ");
                lock (gate)
                {
                    worst = Math.Max(worst, Math.Abs(error));
                }
            }
            lines[index] = line.ToString();
        });
        _output.WriteLine($"{waits} wait states; cycles in gates and how many more the model counts");
        foreach (string line in lines)
        {
            _output.WriteLine(line);
        }
        Assert.True(worst == 0, $"The model is off by {worst} cycles.");
    }

    private static (long Gates, long Model, long Instructions) Measure(string name, int cfg, int waits)
    {
        Computer one = Create(name, cfg, waits);
        FastEngine fast = new FastEngine(one);
        Assert.Equal(StopReason.Halted, fast.Run(10_000_000));
        Computer two = Create(name, cfg, waits);
        GateEngine gates = new GateEngine(two, new CpuOptions());
        while (gates.Simulator.Get("HALTED") < 0)
        {
            Assert.Equal(StopReason.Budget, gates.StepCycle());
        }
        long cycles = two.Cpu.Cycles;
        Assert.True(gates.Store());
        Assert.Equal(one.Cpu.Instructions, two.Cpu.Instructions);
        Assert.Equal(one.Cpu.Registers, two.Cpu.Registers);
        Assert.True(one.Memory.Ram.AsSpan().SequenceEqual(two.Memory.Ram));
        return (cycles, one.Cpu.Cycles, one.Cpu.Instructions);
    }

    private static Computer Create(string name, int cfg, int waits)
    {
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        w.Mov(Reg.SP, 60_000).Mov(Reg.C, 1);
        switch (name)
        {
            case "sort":
                // Bubble sort of 40 words, sorted from the worst order.
                for (int i = 0; i < 40; i++)
                {
                    image[3000 + (2 * i)] = 9000 - (i * 7);
                }
                w.Mov(Reg.D, 39).Label("pass").Mov(Reg.X, 3000).R(Op.Mov, Reg.FP, Reg.D).Label("pair");
                w.R(Op.Ld, Reg.A, Reg.X).I(Op.Ld, Reg.B, Reg.X, 2).R(Op.Cmp, Reg.A, Reg.B).To("sorted", Op.Jmp, Cond.LE);
                w.R(Op.St, Reg.B, Reg.X).I(Op.St, Reg.A, Reg.X, 2).Label("sorted").I(Op.Add, Reg.X, Reg.X, 2).To("pair", Op.Djnz, Cond.AL, Form.I, Reg.FP);
                w.To("pass", Op.Djnz, Cond.AL, Form.I, Reg.D);
                break;
            case "copy":
                // A text with 600 characters: length, then copy.
                for (int i = 0; i < 600; i++)
                {
                    image[4000 + i] = 32 + (i % 90);
                }
                w.Mov(Reg.X, 4000).Label("length").R(Op.Ldtp, Reg.A, Reg.X).I(Op.Cmp, Reg.A, Reg.A, 0).To("length", Op.Jmp, Cond.NE);
                w.Mov(Reg.X, 4000).L(Op.Mov, Reg.Y, Reg.A, 20_000).Label("copy").R(Op.Ldtp, Reg.A, Reg.X).R(Op.Sttp, Reg.A, Reg.Y).I(Op.Cmp, Reg.A, Reg.A, 0).To("copy", Op.Jmp, Cond.NE);
                break;
            case "recursion":
                w.Mov(Reg.A, 13).To("fib", Op.Call).To("done");
                w.Label("fib").I(Op.Cmp, Reg.A, Reg.A, 2).To("deeper", Op.Jmp, Cond.GE).R(Op.Ret);
                w.Label("deeper").R(Op.Stm, Reg.A, Reg.SP).I(Op.Sub, Reg.A, Reg.A, 1).To("fib", Op.Call).R(Op.Ldp, Reg.B, Reg.SP).R(Op.Stm, Reg.A, Reg.SP);
                w.I(Op.Sub, Reg.A, Reg.B, 2).To("fib", Op.Call).R(Op.Ldp, Reg.B, Reg.SP).R(Op.Add, Reg.A, Reg.B).R(Op.Ret).Label("done");
                break;
            case "walk":
                // Rows that share cache entries push each other out.
                w.Mov(Reg.D, 12).Label("round").L(Op.Mov, Reg.X, Reg.A, 90_000).Mov(Reg.FP, 7).Label("row");
                w.R(Op.Ld, Reg.A, Reg.X).I(Op.Ld, Reg.B, Reg.X, 3).R(Op.Add, Reg.C, Reg.A).I(Op.St, Reg.C, Reg.X, 2).L(Op.Ld, Reg.B, Reg.X, 729).I(Op.St, Reg.B, Reg.X, 6);
                w.I(Op.Add, Reg.X, Reg.X, 364).To("row", Op.Djnz, Cond.AL, Form.I, Reg.FP).To("round", Op.Djnz, Cond.AL, Form.I, Reg.D);
                break;
            default:
                // Decimal digits of 60 numbers.
                w.Mov(Reg.FP, 60).L(Op.Mov, Reg.E, Reg.A, 193_710_244).Label("number").R(Op.Mov, Reg.A, Reg.E).Mov(Reg.X, 5000).Label("digit");
                w.R(Op.Mov, Reg.B, Reg.A).I(Op.Mod, Reg.B, Reg.B, 10).I(Op.Add, Reg.B, Reg.B, 48).R(Op.Sttp, Reg.B, Reg.X).I(Op.Div, Reg.A, Reg.A, 10);
                w.I(Op.Cmp, Reg.A, Reg.A, 0).To("digit", Op.Jmp, Cond.NE).L(Op.Sub, Reg.E, Reg.E, 1_234_567).To("number", Op.Djnz, Cond.AL, Form.I, Reg.FP);
                break;
        }
        w.R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        w.Finish();
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), WaitStates = waits, Switches = cfg });
        Lockstep.Image(image)(computer.Memory);
        return computer;
    }
}
