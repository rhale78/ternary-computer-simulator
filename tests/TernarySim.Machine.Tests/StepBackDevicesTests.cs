using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>A step back turns back the parts that do nothing but count and latch: timer, counters, pins, and their lines at the interrupt controller.</summary>
public sealed class StepBackDevicesTests
{
    private const int Vectors = 7290;
    private const int Ticks = 4000;

    [Theory]
    [InlineData(0, true)]
    [InlineData(0, false)]
    [InlineData(121, true)]
    [InlineData(121, false)]
    public void Every_register_goes_back(int cfg, bool exact)
    {
        Computer computer = Prepared(cfg);
        FastEngine engine = new(computer) { ExactTiming = exact, Recording = true };
        List<string> seen = Walk(engine, computer, 1500);
        Assert.True(computer.Memory.ReadTryte(Ticks) > 10, "The interrupts did not come.");
        for (int i = seen.Count - 1; i >= 0; i--)
        {
            Assert.True(engine.StepBack());
            Assert.Equal(seen[i], Describe(computer));
        }
    }

    [Fact]
    public void The_same_interrupts_come_again()
    {
        Computer computer = Prepared(0);
        FastEngine engine = new(computer) { ExactTiming = false, Recording = true };
        List<string> seen = Walk(engine, computer, 1500);
        for (int i = 0; i < 900; i++)
        {
            Assert.True(engine.StepBack());
        }
        Assert.Equal(seen[600..], Walk(engine, computer, 900));
    }

    /// <summary>In one long run the devices follow the processor only now and then. That must not show.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Steps_go_back_into_the_middle_of_a_run(bool exact)
    {
        Computer stepped = Prepared(0);
        List<string> seen = Walk(new FastEngine(stepped) { ExactTiming = exact }, stepped, 1500);
        Computer computer = Prepared(0);
        FastEngine engine = new(computer) { ExactTiming = exact, Recording = true };
        engine.Run(stepped.Cpu.Cycles);
        int steps = engine.RecordedSteps;
        Assert.InRange(steps, 1490, 1510);
        while (engine.StepBack())
        {
            steps--;
            Assert.True(steps >= seen.Count || seen[steps] == Describe(computer), $"step {steps}: {seen[steps]}\nis {Describe(computer)}");
        }
    }

    /// <summary>A key that came in the meantime is not lost: it still asks.</summary>
    [Fact]
    public void A_line_from_outside_stays_latched()
    {
        Computer computer = Prepared(0);
        FastEngine engine = new(computer) { Recording = true };
        Walk(engine, computer, 20);
        computer.Interrupts.Pulse(InterruptController.KeyboardLine);
        for (int i = 0; i < 10; i++)
        {
            Assert.True(engine.StepBack());
        }
        Assert.NotEqual(0, computer.Interrupts.Pending & (1 << InterruptController.KeyboardLine));
    }

    private static List<string> Walk(FastEngine engine, Computer computer, int steps)
    {
        List<string> seen = [];
        for (int i = 0; i < steps; i++)
        {
            seen.Add(Describe(computer));
            engine.Step();
        }
        return seen;
    }

    /// <summary>A timer, two counters in a row and pins that change all the time, each with its interrupt, and a loop below them.</summary>
    private static Computer Prepared(int cfg)
    {
        Computer computer = Asm.NewComputer(cfg);
        computer.Cpu.Ivec = Vectors;
        computer.Cpu.Registers[Asm.SP + 4] = 5000;
        foreach (int line in new[] { InterruptController.TimerLine, InterruptController.CountersLine, InterruptController.PinsLine })
        {
            Asm entry = new(computer.Memory, Vectors + (9 * (-10 - line)));
            entry.L(Op.Jmp, 0, (int)Cond.AL, Vectors + 900 - entry.Here - 3);
        }
        Asm handler = new(computer.Memory, Vectors + 900);
        handler.I(Op.In, Asm.D, 0, CounterDevice.Base - 1).I(Op.Out, Asm.D, 0, CounterDevice.Base - 1);
        handler.I(Op.In, Asm.D, 0, PinsDevice.Base + 2).I(Op.Out, Asm.D, 0, PinsDevice.Base + 2);
        handler.I(Op.In, Asm.D, 0, InterruptController.Base).I(Op.Out, Asm.D, 0, InterruptController.Base);
        handler.L(Op.Lda, Asm.D, 0, Ticks).I(Op.Add, Asm.D, Asm.D, 1).L(Op.Sta, Asm.D, 0, Ticks).R(Op.Reti);
        Asm asm = new(computer.Memory, 1000);
        Set(asm, TimerDevice.Base + 1, 311);
        Set(asm, TimerDevice.Base + 2, 1);
        Set(asm, CounterDevice.Base, 0);
        Set(asm, CounterDevice.Base + 2, 97);
        Set(asm, CounterDevice.Base + 4, 1);
        Set(asm, CounterDevice.Base, 1);
        Set(asm, CounterDevice.Base + 2, 5);
        Set(asm, CounterDevice.Base + 4, 1 - 9 + 27);
        Set(asm, PinsDevice.Base + 3, 1);
        Set(asm, InterruptController.Base + 1, 1 + 2187 + 6561);
        asm.R(Op.Sei, 0, 1);
        int loop = asm.Here;
        asm.I(Op.Add, Asm.A, Asm.A, 7).L(Op.Sta, Asm.A, 0, 3000).L(Op.Lda, Asm.B, 0, 3000);
        Set(asm, PinsDevice.Base + 1, 1);
        Set(asm, PinsDevice.Base, 1);
        asm.I(Op.In, Asm.B, 0, TimerDevice.Base);
        Set(asm, PinsDevice.Base + 1, 0);
        asm.Jump(Op.Jmp, Cond.AL, loop);
        // From outside the pin is at -. Now and then the chip drives it to +.
        computer.Header[0] = -1;
        return computer;
    }

    private static void Set(Asm asm, int port, int value)
    {
        asm.L(Op.Mov, Asm.C, 0, value).I(Op.Out, Asm.C, 0, port);
    }

    private static string Describe(Computer computer)
    {
        return $"{computer.Cpu.Pc} at {computer.Cpu.Cycles}, timer {computer.Timer.Count} {computer.Timer.Reload} {computer.Timer.Running}, "
            + $"lines {computer.Interrupts.Pending} {computer.Interrupts.Enabled} {computer.Interrupts.Levels}, {computer.Pins.State}, "
            + string.Join(' ', Enumerable.Range(-1, 6).Select((int register) => computer.Counters.Read(register)))
            + $" {computer.Counters.State}, {computer.DevicesAreLevel}";
    }
}
