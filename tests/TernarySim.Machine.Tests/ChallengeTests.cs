using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>Corners of the specification that a review found wrong or untested.</summary>
public sealed class ChallengeTests
{
    /// <summary>Control first, period second: the timer has nothing to count yet and must not stop the world.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ATimerThatGetsItsPeriodAfterTheStart_Runs(bool asleep)
    {
        Computer computer = Asm.NewComputer(121);
        FastEngine engine = new(computer);
        Asm asm = new(computer.Memory, 1000);
        asm.R(Op.Sei, 0, 1);
        if (asleep)
        {
            asm.R(Op.Hlt);
        }
        else
        {
            asm.Jump(Op.Jmp, Cond.AL, asm.Here);
        }
        new Asm(computer.Memory, -729090).R(Op.Sei, 0, -1).R(Op.Hlt);
        computer.WritePort(10, 1);
        computer.WritePort(20, 1);
        computer.WritePort(19, 200);
        Task<StopReason> run = Task.Run(() => engine.Run(5000));
        Assert.Same(run, await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(10))));
        Assert.Equal(StopReason.Halted, await run);
        Assert.Equal(-10, computer.Cpu.Cause);
        Assert.True(computer.Timer.Running);
    }

    [Theory]
    [InlineData(MemorySystem.RomCentre + 5)]
    [InlineData(1_000_000)]
    public void AWriteThatMemoryIgnores_ChangesNothing(int address)
    {
        Computer computer = Asm.NewComputer(121);
        FastEngine engine = new(computer);
        engine.Breakpoints.AddData(address, 2, DataAccess.Change);
        computer.Cpu.Registers[4] = 12345;
        new Asm(computer.Memory, 1000).L(Op.Sta, Asm.A, 0, address).R(Op.Hlt);
        Assert.Equal(StopReason.Halted, engine.Run(1000));
        Assert.Equal(0, computer.Memory.ReadWord(address));
    }

    [Fact]
    public void AStoreOverItsOwnInstruction_TakesAsLongAsAnyOther()
    {
        foreach (int cfg in new[] { 0, 1 + 3, 13, 121 })
        {
            long[] cycles = new long[2];
            for (int i = 0; i < 2; i++)
            {
                Computer computer = Asm.NewComputer(cfg);
                FastEngine engine = new(computer);
                engine.Timing.AlwaysFully = true;
                new Asm(computer.Memory, 1000).L(Op.Stta, Asm.A, 0, i == 0 ? 1000 : 1400).R(Op.Nop).R(Op.Nop).R(Op.Nop).R(Op.Nop).R(Op.Hlt);
                engine.Run(1000);
                cycles[i] = computer.Cpu.Cycles;
            }
            Assert.Equal(cycles[1], cycles[0]);
        }
    }

    [Fact]
    public void DebugText_NeverContainsHalfOfAWideValue()
    {
        Computer computer = Asm.NewComputer();
        string text = "";
        computer.System.DebugText += (string s) => text += s;
        computer.WritePort(99, 'A');
        computer.WritePort(99, 0);
        computer.WritePort(99, -5);
        computer.WritePort(99, T3.Join(-5, 1));
        computer.WritePort(99, 'B');
        Assert.Equal("AB", text);
    }

    /// <summary>With many transfers in the log, each step back must not go through all of them.</summary>
    [Fact]
    public void SteppingBackPastManyTransfers_IsQuickAndExact()
    {
        Computer computer = Asm.NewComputer(121);
        FastEngine engine = new(computer) { Recording = true };
        Asm asm = new(computer.Memory, 1000);
        // Host bridge requests without a folder: each writes its result word into RAM.
        asm.I(Op.Mov, Asm.B, 0, 1).L(Op.Mov, Asm.A, 0, 50000);
        int loop = asm.Here;
        asm.R(Op.Add, Asm.A, Asm.B).I(Op.Out, Asm.A, 0, 64).I(Op.Out, Asm.B, 0, 63).Jump(Op.Jmp, Cond.AL, loop);
        const int steps = 100_000;
        while (computer.Cpu.Instructions < steps)
        {
            engine.Run(10_000);
        }
        Assert.NotEqual(0, computer.Memory.ReadTryte(50500));
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        while (engine.StepBack())
        {
        }
        Assert.Equal(0, computer.Cpu.Instructions);
        Assert.Equal(-1, computer.Memory.Ram.AsSpan(50000 + MemorySystem.RamMax, 40000).IndexOfAnyExcept((short)0));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"{watch.Elapsed}");
    }

    /// <summary>A tight loop reaches 2^32 executions of one address within a minute.</summary>
    [Fact]
    public void ExecutionCounts_GoBeyond32Bits()
    {
        Computer computer = Asm.NewComputer(0);
        FastEngine engine = new(computer) { CountAddresses = true };
        new Asm(computer.Memory, 1000).R(Op.Nop);
        System.Reflection.FieldInfo field = typeof(FastEngine).GetField(
            "_heat", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        Array counts = (Array)field.GetValue(engine)!;
        counts.SetValue(Convert.ChangeType(uint.MaxValue, counts.GetType().GetElementType()!), 1000 - MemorySystem.TrackedMin);
        engine.Step();
        Assert.Equal((1000, 1L + uint.MaxValue), engine.HottestAddresses(1).Single());
    }

    /// <summary>Text from outside must not be able to exhaust the stack, which would end the whole process.</summary>
    [Theory]
    [InlineData("(", 200_000)]
    [InlineData("(", 900)]
    [InlineData("-", 200_000)]
    [InlineData("[", 900)]
    [InlineData("1+", 200_000)]
    public void AConditionThatWouldExhaustTheStack_IsRefused(string opening, int times)
    {
        string text = string.Concat(Enumerable.Repeat(opening, times)) + "1";
        Assert.Throws<FormatException>(() => ConditionExpression.Parse(text));
    }
}
