using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

public sealed class EngineTests
{
    private const int Vectors = -729000;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TimerInterrupts_ArriveBetweenInstructionsAndReturn(bool exact)
    {
        Computer computer = Asm.NewComputer(121);
        FastEngine engine = new(computer) { ExactTiming = exact };
        // The handler counts in E and acknowledges; the program counts in A.
        new Asm(computer.Memory, Vectors - 90).L(Op.Jmp, 0, 0, 2000 - (Vectors - 90) - 3);
        new Asm(computer.Memory, 2000).I(Op.Add, Asm.E, Asm.E, 1).R(Op.Stm, Asm.A, Asm.SP).I(Op.Mov, Asm.A, 0, 1).I(Op.Out, Asm.A, 0, 9).R(Op.Ldp, Asm.A, Asm.SP).R(Op.Reti);
        Asm asm = new(computer.Memory, 1000);
        asm.I(Op.Mov, Asm.B, 0, 500).I(Op.Out, Asm.B, 0, 19).I(Op.Mov, Asm.B, 0, 1).I(Op.Out, Asm.B, 0, 10).I(Op.Out, Asm.B, 0, 20).R(Op.Sei, 0, 1);
        int loop = asm.Here;
        asm.I(Op.Add, Asm.A, Asm.A, 1).I(Op.Cmp, 0, Asm.A, 5000).Jump(Op.Jmp, Cond.LT, loop).R(Op.Sei, 0, -1).R(Op.Hlt);
        Assert.Equal(StopReason.Halted, engine.Run(1_000_000));
        Assert.Equal(5000, computer.Cpu.Registers[4]);
        Assert.Equal(700000, computer.Cpu.Registers[0]);
        Assert.InRange(computer.Cpu.Registers[8], 15, 100);
        Assert.Equal(computer.Cpu.Registers[8], engine.Statistics.Interrupts);
        Assert.Equal(-10, computer.Cpu.Cause);
    }

    /// <summary>How the host slices time must not matter.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RunningInSlices_GivesTheSameHistoryAsOneRun(bool exact)
    {
        List<(int Slice, bool Watched)> ways = [(1_000_000, false), (1, false), (7, false), (333, true)];
        string? first = null;
        foreach ((int slice, bool watched) in ways)
        {
            Computer computer = Asm.NewComputer(121, disk: new TestDisk(20));
            FastEngine engine = new(computer) { ExactTiming = exact, Recording = watched };
            LoadTimerProgram(computer);
            while (computer.Cpu.Cycles < 40000)
            {
                engine.Run(Math.Min(slice, 40000 - computer.Cpu.Cycles));
            }
            string state = $"{string.Join(' ', computer.Cpu.Registers)} {computer.Cpu.Pc} {computer.Cpu.Cycles} {computer.Cpu.Instructions} {computer.Timer.Count}";
            first ??= state;
            Assert.Equal(first, state);
        }
    }

    [Fact]
    public void Halt_WaitsForAnEnabledInterruptAndReturnsBehindItself()
    {
        Computer computer = Asm.NewComputer(121);
        FastEngine engine = new(computer);
        new Asm(computer.Memory, Vectors - 99).I(Op.In, Asm.D, 0, 27).I(Op.Mov, Asm.A, 0, 3).I(Op.Out, Asm.A, 0, 9).R(Op.Reti);
        new Asm(computer.Memory, 1000).I(Op.Mov, Asm.A, 0, 3).I(Op.Out, Asm.A, 0, 10).R(Op.Sei, 0, 1).R(Op.Hlt).I(Op.Mov, Asm.B, 0, 9).R(Op.Sei, 0, -1).R(Op.Hlt);
        Assert.Equal(StopReason.Halted, engine.Run(10_000));
        Assert.True(computer.Cpu.Halted);
        Assert.Equal(long.MaxValue, engine.CyclesUntilNextEvent);
        long waiting = computer.Cpu.Cycles;
        Assert.Equal(StopReason.Halted, engine.Run(10_000));
        Assert.Equal(waiting, computer.Cpu.Cycles);
        computer.Keyboard.Press(65, 'a');
        Assert.Equal(0, engine.CyclesUntilNextEvent);
        engine.Step();
        Assert.Equal((Vectors - 99, 1006), (computer.Cpu.Pc, computer.Cpu.Epc));
        Assert.Equal(StopReason.Halted, engine.Run(10_000));
        Assert.Equal(9, computer.Cpu.Registers[5]);
        Assert.Equal(T3.Join('a', 65), computer.Cpu.Registers[7]);
        // Interrupts are off now, so a key cannot wake it.
        computer.Keyboard.Press(65, 'a');
        Assert.Equal(StopReason.Halted, engine.Run(10_000));
        Assert.Equal(1010, computer.Cpu.Pc);
    }

    [Fact]
    public void AnInterruptBetweenEnableAndHalt_DoesNotLeaveTheProgramWaiting()
    {
        Computer computer = Asm.NewComputer(121);
        FastEngine engine = new(computer);
        new Asm(computer.Memory, Vectors - 99).I(Op.In, Asm.D, 0, 27).I(Op.Mov, Asm.A, 0, 3).I(Op.Out, Asm.A, 0, 9).R(Op.Reti);
        new Asm(computer.Memory, 1000).R(Op.Sei, 0, 1).R(Op.Hlt).I(Op.Mov, Asm.B, 0, 9).R(Op.Hlt);
        computer.WritePort(10, 3);
        computer.Keyboard.Press(65, 'a');
        engine.Run(1000);
        Assert.Equal(9, computer.Cpu.Registers[5]);
    }

    [Fact]
    public void AHaltedMachine_LetsTimePassUpToTheNextEvent()
    {
        Computer computer = Asm.NewComputer(121);
        FastEngine engine = new(computer);
        new Asm(computer.Memory, Vectors - 90).R(Op.Hlt);
        new Asm(computer.Memory, 1000).R(Op.Sei, 0, 1).R(Op.Hlt);
        computer.WritePort(10, 1);
        computer.WritePort(19, 5000);
        computer.WritePort(20, 1);
        Assert.Equal(StopReason.Halted, engine.Run(1000));
        Assert.Equal(1000, computer.Cpu.Cycles);
        Assert.Equal(4000, engine.CyclesUntilNextEvent);
        engine.Run(4100);
        Assert.Equal(-10, computer.Cpu.Cause);
        Assert.Equal(2, computer.Cpu.Instructions - 1);
    }

    [Fact]
    public void AnIn_PopsExactlyOneEvent()
    {
        foreach (bool watched in new[] { false, true })
        {
            Computer computer = Asm.NewComputer();
            FastEngine engine = new(computer) { Recording = watched };
            if (watched)
            {
                engine.Breakpoints.AddPort(30);
            }
            computer.Keyboard.Press(65, 'a');
            computer.Keyboard.Press(66, 'b');
            computer.Keyboard.Press(67, 'c');
            new Asm(computer.Memory, 1000).I(Op.In, Asm.A, 0, 27).I(Op.Mov, Asm.X, 0, 27).R(Op.In, Asm.B, Asm.X).R(Op.Hlt);
            engine.Run(1000);
            Assert.Equal((T3.Join('a', 65), T3.Join('b', 66)), (computer.Cpu.Registers[4], computer.Cpu.Registers[5]));
            Assert.Equal(1, computer.Keyboard.Count);
        }
    }

    [Fact]
    public void ADiskTransfer_ReplacesCodeThatHasAlreadyRun()
    {
        TestDisk disk = new(4);
        Computer computer = Asm.NewComputer(121, disk: disk);
        FastEngine engine = new(computer);
        new Asm(computer.Memory, 5000).I(Op.Mov, Asm.A, 0, 1).R(Op.Hlt);
        computer.Memory.ReadBlock(5000, disk.Data.AsSpan(729, 729));
        disk.Data[730] = 222;
        computer.Cpu.Pc = 5000;
        engine.Run(100);
        Assert.Equal(1, computer.Cpu.Registers[4]);
        computer.WritePort(55, 1);
        computer.WritePort(56, 5000);
        computer.WritePort(57, 1);
        computer.WritePort(54, 1);
        // 2026-12-31: to its end. What a program sees of code that is just being moved is not defined.
        Asm.PassTransfers(computer);
        computer.Cpu.Halted = false;
        computer.Cpu.Pc = 5000;
        engine.Run(100);
        Assert.Equal(222, computer.Cpu.Registers[4]);
    }

    /// <summary>When two lines wait, the lower number goes first, no matter when it came the last time before a reset.</summary>
    [Fact]
    public void AfterAReset_TheLinesForgetWhenTheyCame()
    {
        Computer computer = Asm.NewComputer();
        FastEngine engine = new(computer);
        computer.Cpu.Cycles = 3_000_000_000;
        for (int round = 0; round < 2; round++)
        {
            new Asm(computer.Memory, 1000).R(Op.Sei, 0, 1).R(Op.Nop).R(Op.Nop).R(Op.Nop).R(Op.Hlt);
            new Asm(computer.Memory, Vectors - 90).R(Op.Hlt);
            new Asm(computer.Memory, Vectors - 108).R(Op.Hlt);
            computer.Cpu.Pc = 1000;
            computer.Cpu.Ivec = Vectors;
            computer.Cpu.Halted = false;
            computer.WritePort(10, 1 + 9);
            if (round == 0)
            {
                // The timer comes while the program runs.
                computer.WritePort(19, 5);
                computer.WritePort(20, 1);
            }
            else
            {
                computer.Interrupts.Pulse(0);
                computer.Interrupts.Pulse(2);
            }
            engine.Run(200);
            Assert.Equal(-10, computer.Cpu.Cause);
            computer.Reset();
        }
    }

    [Fact]
    public void PowerRequests_StopTheEngine()
    {
        Computer computer = Asm.NewComputer();
        FastEngine engine = new(computer);
        new Asm(computer.Memory, 1000).I(Op.Mov, Asm.A, 0, 1).I(Op.Out, Asm.A, 0, 102).R(Op.Nop);
        Assert.Equal(StopReason.PowerOff, engine.Run(1000));
        Assert.Equal(1004, computer.Cpu.Pc);
        Assert.Equal(StopReason.PowerOff, engine.Run(1000));
        computer.Reset();
        computer.WritePort(102, 2);
        Assert.Equal(StopReason.Reset, engine.Run(1000));
    }

    [Fact]
    public void Faults_StopOnlyWhenAsked()
    {
        Computer computer = Asm.NewComputer();
        FastEngine engine = new(computer) { StopOnFault = true };
        new Asm(computer.Memory, 1000).I(Op.Div, Asm.A, Asm.B, 0);
        Assert.Equal(StopReason.Trap, engine.Run(1000));
        Assert.Equal((-2, 1000, Vectors - 18), (computer.Cpu.Cause, computer.Cpu.Epc, computer.Cpu.Pc));
        Assert.Equal(1, engine.Statistics.Traps);
    }

    [Fact]
    public void Statistics_CountWhatRan()
    {
        Computer computer = Asm.NewComputer(121);
        FastEngine engine = new(computer) { CountAddresses = true };
        Asm asm = new(computer.Memory, 1000);
        asm.I(Op.Mov, Asm.B, 0, 10);
        asm.R(Op.Stm, Asm.B, Asm.SP).R(Op.Ldp, Asm.A, Asm.SP).Jump(Op.Djnz, Cond.AL, 1002, Asm.B).R(Op.Hlt);
        engine.Run(5000);
        Assert.Equal(32, engine.Statistics.Instructions);
        Assert.Equal((10, 10, 9), (engine.Statistics.MemoryReads, engine.Statistics.MemoryWrites, engine.Statistics.Jumps));
        Assert.Equal(9, engine.Statistics.TakenBranches);
        Assert.Equal(10, engine.Statistics.CountOf(Op.Djnz));
        Assert.Equal(32, engine.Statistics.InstructionMix().Sum((KeyValuePair<Op, long> p) => p.Value));
        Assert.Equal(10, engine.ExecutionCount(1003));
        Assert.Equal(3, engine.HottestAddresses(3).Count);
        Assert.All(engine.HottestAddresses(3), ((int Address, long Count) hot) => Assert.Equal(10, hot.Count));
        engine.ClearStatistics();
        Assert.Equal(0, engine.Statistics.Instructions + engine.ExecutionCount(1003));
    }

    /// <summary>Counts with timer interrupts, one disk transfer and a little memory traffic.</summary>
    internal static void LoadTimerProgram(Computer computer)
    {
        new Asm(computer.Memory, Vectors - 90).L(Op.Jmp, 0, 0, 2000 - (Vectors - 90) - 3);
        new Asm(computer.Memory, 2000).I(Op.Add, Asm.E, Asm.E, 1).R(Op.Stm, Asm.A, Asm.SP).I(Op.Mov, Asm.A, 0, 1).I(Op.Out, Asm.A, 0, 9).R(Op.Ldp, Asm.A, Asm.SP).R(Op.Reti);
        Asm asm = new(computer.Memory, 1000);
        asm.I(Op.Mov, Asm.B, 0, 377).I(Op.Out, Asm.B, 0, 19).I(Op.Mov, Asm.B, 0, 1).I(Op.Out, Asm.B, 0, 10).I(Op.Out, Asm.B, 0, 20);
        asm.L(Op.Mov, Asm.C, 0, 30000).I(Op.Out, Asm.C, 0, 56).I(Op.Out, Asm.B, 0, 57).I(Op.Out, Asm.B, 0, 54).R(Op.Sei, 0, 1);
        int loop = asm.Here;
        asm.I(Op.Add, Asm.A, Asm.A, 7).I(Op.Mul, Asm.D, Asm.A, 3).I(Op.St, Asm.D, Asm.SP, -100).I(Op.Ld, Asm.B, Asm.SP, -100).R(Op.Add, Asm.B, Asm.D);
        asm.I(Op.In, Asm.X, 0, 18).R(Op.Add, Asm.Y, Asm.X).Jump(Op.Jmp, Cond.AL, loop);
    }
}
