using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

public sealed class DebuggingTests
{
    private readonly Computer _computer = Asm.NewComputer(121, disk: new TestDisk(20));
    private readonly FastEngine _engine;

    public DebuggingTests()
    {
        _engine = new FastEngine(_computer);
    }

    /// <summary>1000: A counts up in memory word 5000; 1005 is the store.</summary>
    private void LoadCounter()
    {
        new Asm(_computer.Memory, 1000).L(Op.Lda, Asm.A, 0, 5000).I(Op.Add, Asm.A, Asm.A, 1).L(Op.Sta, Asm.A, 0, 5000).Jump(Op.Jmp, Cond.AL, 1000);
    }

    [Fact]
    public void ACodeBreakpoint_StopsBeforeTheInstructionEachTimeRound()
    {
        LoadCounter();
        Breakpoint breakpoint = _engine.Breakpoints.AddCode(1005);
        for (int round = 1; round <= 3; round++)
        {
            Assert.Equal(StopReason.Breakpoint, _engine.Run(10_000));
            Assert.Equal(1005, _computer.Cpu.Pc);
            Assert.Equal(round, _computer.Cpu.Registers[4]);
            Assert.Equal(round - 1, _computer.Memory.ReadWord(5000));
            Assert.Same(breakpoint, _engine.Breakpoints.LastHit);
            Assert.Equal(round, breakpoint.HitCount);
        }
        breakpoint.Enabled = false;
        Assert.Equal(StopReason.Budget, _engine.Run(1000));
        Assert.True(_engine.Breakpoints.Remove(breakpoint.Id));
        Assert.True(_engine.Breakpoints.IsEmpty);
        Assert.False(_engine.Breakpoints.Remove(breakpoint.Id));
    }

    [Fact]
    public void AConditionWithASymbol_AndASkipCount()
    {
        LoadCounter();
        _engine.Breakpoints.Symbols = (string name) => name == "counter" ? 5000 : null;
        Breakpoint breakpoint = _engine.Breakpoints.AddCode(1005, "A > 5 && [counter] == A - 1");
        breakpoint.SkipCount = 2;
        Assert.Equal(StopReason.Breakpoint, _engine.Run(100_000));
        Assert.Equal(8, _computer.Cpu.Registers[4]);
        Assert.Equal(3, breakpoint.HitCount);
    }

    [Theory]
    [InlineData(DataAccess.Read, 1003)]
    [InlineData(DataAccess.Write, 1008)]
    [InlineData(DataAccess.Change, 1008)]
    public void ADataWatch_StopsRightAfterTheAccess(DataAccess access, int pc)
    {
        LoadCounter();
        _engine.Breakpoints.AddData(5001, 1, access);
        Assert.Equal(access == DataAccess.Change ? StopReason.Budget : StopReason.Watchpoint, _engine.Run(300));
        if (access == DataAccess.Change)
        {
            // The high tryte changes only when the counter passes 9841.
            _computer.Memory.WriteWord(5000, 9840);
            _computer.Cpu.Pc = 1000;
            Assert.Equal(StopReason.Watchpoint, _engine.Run(300));
            Assert.InRange(_computer.Memory.ReadWord(5000), 9841, 9842);
        }
        Assert.Equal(pc, _computer.Cpu.Pc);
    }

    [Theory]
    [InlineData(DataAccess.Read)]
    [InlineData(DataAccess.Write)]
    [InlineData(DataAccess.Change)]
    public void AnExchange_ReadsAndWrites(DataAccess access)
    {
        new Asm(_computer.Memory, 1000).L(Op.Mov, Asm.X, 0, 5000).I(Op.Mov, Asm.A, 0, 7).R(Op.Swp, Asm.A, Asm.X).R(Op.Hlt);
        _computer.Memory.WriteWord(5000, 3);
        _engine.Breakpoints.AddData(5000, 2, access);
        Assert.Equal(StopReason.Watchpoint, _engine.Run(1000));
        Assert.Equal(1006, _computer.Cpu.Pc);
        Assert.Equal(3, _computer.Cpu.Registers[4]);
        Assert.Equal(7, _computer.Memory.ReadWord(5000));
    }

    [Fact]
    public void AWatchOutsideTheRange_DoesNotStop()
    {
        LoadCounter();
        _engine.Breakpoints.AddData(5002, 10, DataAccess.Any | DataAccess.Change);
        _engine.Breakpoints.AddData(4990, 10, DataAccess.Any | DataAccess.Change);
        Assert.Equal(StopReason.Budget, _engine.Run(1000));
    }

    [Fact]
    public void StackAccessesOfCallAndReturn_AreWatched()
    {
        new Asm(_computer.Memory, 1000).I(Op.Call, 0, 0, 10);
        new Asm(_computer.Memory, 1012).R(Op.Ret);
        _engine.Breakpoints.AddData(699998, 2, DataAccess.Any);
        Assert.Equal(StopReason.Watchpoint, _engine.Run(1000));
        Assert.Equal(1012, _computer.Cpu.Pc);
        Assert.Equal(StopReason.Watchpoint, _engine.Run(1000));
        Assert.Equal(1002, _computer.Cpu.Pc);
    }

    [Fact]
    public void APortWatch_SeesInAndOut()
    {
        new Asm(_computer.Memory, 1000).I(Op.Out, Asm.A, 0, 100).I(Op.In, Asm.A, 0, 101).R(Op.Hlt);
        _engine.Breakpoints.AddPort(100, DataAccess.Read);
        _engine.Breakpoints.AddPort(101, DataAccess.Read);
        Assert.Equal(StopReason.Watchpoint, _engine.Run(1000));
        Assert.Equal(1004, _computer.Cpu.Pc);
        Assert.Equal(101, _engine.Breakpoints.LastHit!.Start);
    }

    [Theory]
    [InlineData("1 + 2 * 3 == 7", 1)]
    [InlineData("-(2 - 5) % 2", 1)]
    [InlineData("!0 && 0t1T == 2 || 0", 1)]
    [InlineData("0t1+1", 2)]
    [InlineData("0t+-0", 6)]
    [InlineData("0t+-0 - 0t1-1", 4)]
    [InlineData("a == 12 && C == -4 && SP == 700000", 1)]
    [InlineData("S < 0 && CARRY == 0 && I == -1", 1)]
    [InlineData("[300] + tryte[301]", 19683 * 2 + 3 + 2)]
    [InlineData("'x' >= 120", 1)]
    [InlineData("5 / 0", 0)]
    [InlineData("PC != 1000", 0)]
    public void Conditions_AreCalculated(string text, int expected)
    {
        _computer.Cpu.Registers[4] = 12;
        _computer.Cpu.Registers[6] = -4;
        _computer.Cpu.S = -1;
        _computer.Memory.WriteWord(300, T3.Join(3, 2));
        Assert.Equal(expected, ConditionExpression.Parse(text).Evaluate(_computer));
    }

    [Theory]
    [InlineData("A >")]
    [InlineData("(A")]
    [InlineData("nowhere == 1")]
    [InlineData("A # 1")]
    [InlineData("1 2")]
    [InlineData("99999999999")]
    public void WrongConditions_AreRefused(string text)
    {
        Assert.Throws<FormatException>(() => _engine.Breakpoints.AddCode(1, text));
        Assert.True(_engine.Breakpoints.IsEmpty);
    }

    [Fact]
    public void StepBack_ReturnsThroughInterruptsStoresAndDiskTransfers()
    {
        EngineTests.LoadTimerProgram(_computer);
        ((TestDisk)_computer.Disk.Store!).Data.AsSpan().Fill(55);
        _engine.Recording = true;
        List<(string State, int Sum)> history = [];
        for (int i = 0; i < 3000; i++)
        {
            history.Add((Describe(), Sum()));
            _engine.Step();
        }
        Assert.True(_engine.Statistics.Interrupts > 3);
        Assert.Equal(55, _computer.Memory.ReadTryte(30000));
        Assert.Equal(3000, _engine.RecordedSteps);
        for (int i = history.Count - 1; i >= 0; i--)
        {
            Assert.True(_engine.StepBack());
            Assert.Equal(history[i], (Describe(), Sum()));
        }
        Assert.Equal(0, _computer.Memory.ReadTryte(30000));
        Assert.False(_engine.StepBack());
    }

    /// <summary>A transfer ends while an instruction waits in Decode, which then stores into the same place.</summary>
    [Fact]
    public void StepBack_TakesBackAStoreIntoWhatADeviceHasJustWritten()
    {
        MemorySystem memory = _computer.Memory;
        UndoLog log = new UndoLog(_computer, new EngineStatistics());
        memory.WriteTryte(5000, 1);
        log.IsEarly = true;
        memory.WriteBlock(5000, [2, 2]);
        log.IsEarly = false;
        log.Add(_computer.Cpu, 5000, 1, _computer.Cpu.Cycles);
        memory.WriteTryte(5000, 3);
        memory.WriteBlock(5000, [4, 4]);
        Assert.True(log.StepBack(_computer.Cpu));
        Assert.Equal((1, 0), (memory.ReadTryte(5000), memory.ReadTryte(5001)));
        Assert.False(log.StepBack(_computer.Cpu));
        log.Detach();
    }

    [Fact]
    public void Recording_KeepsAtLeastAHundredThousandInstructions()
    {
        LoadCounter();
        _engine.Recording = true;
        _engine.Run(2_000_000);
        long end = _computer.Cpu.Instructions;
        Assert.True(end > 200_000);
        for (int i = 0; i < 100_000; i++)
        {
            Assert.True(_engine.StepBack());
        }
        Assert.Equal(end - 100_000, _computer.Cpu.Instructions);
        int counter = _computer.Memory.ReadWord(5000);
        _engine.Run(1000);
        Assert.InRange(_computer.Memory.ReadWord(5000), counter + 1, counter + 500);
        _engine.Recording = false;
        Assert.False(_engine.StepBack());
    }

    [Fact]
    public void TheLog_IsDroppedWhenSomethingElseMovedTheCpu()
    {
        LoadCounter();
        _engine.Recording = true;
        _engine.Run(1000);
        _computer.Reset();
        Assert.False(_engine.StepBack());
    }

    [Fact]
    public void ASnapshot_ContinuesExactlyWhereItWasTaken()
    {
        EngineTests.LoadTimerProgram(_computer);
        _computer.Keyboard.Press(65, 'a');
        _computer.Memory.WriteTryte(MemorySystem.VramCentre + 5, 1234);
        _computer.WritePort(44, 3);
        _computer.WritePort(43, 99);
        // In the middle of the disk transfer.
        while (_computer.Disk.Activity != 1)
        {
            _engine.Step();
        }
        _engine.Run(20);
        Assert.Equal(1, _computer.Disk.Status);
        byte[] snapshot = Snapshot.Save(_computer);
        Assert.InRange(snapshot.Length, 100, 100_000);

        Computer other = Asm.NewComputer(0, disk: new TestDisk(20));
        FastEngine otherEngine = new(other) { ExactTiming = false };
        _engine.ExactTiming = false;
        otherEngine.Run(500);
        Snapshot.Restore(other, snapshot);
        Assert.Equal(1234, other.Memory.ReadTryte(MemorySystem.VramCentre + 5));
        Assert.Equal(99, other.Video.Palette[16]);
        Assert.Equal(1, other.Keyboard.Count);
        _engine.Run(20_000);
        otherEngine.Run(20_000);
        Assert.Equal(Describe(_computer), Describe(other));
        Assert.True(_computer.Memory.Ram.AsSpan().SequenceEqual(other.Memory.Ram));
        Assert.Equal(0, other.Disk.Status);
    }

    [Fact]
    public void ADamagedSnapshot_ChangesNothing()
    {
        LoadCounter();
        byte[] snapshot = Snapshot.Save(_computer);
        _computer.Cpu.Pc = 77;
        Assert.Throws<InvalidDataException>(() => Snapshot.Restore(_computer, snapshot.AsSpan(0, snapshot.Length / 2)));
        Assert.Throws<InvalidDataException>(() => Snapshot.Restore(_computer, [1, 2, 3]));
        snapshot[^3] ^= 0x55;
        Assert.Throws<InvalidDataException>(() => Snapshot.Restore(_computer, snapshot));
        Assert.Equal(77, _computer.Cpu.Pc);
    }

    private string Describe()
    {
        return Describe(_computer);
    }

    private static string Describe(Computer computer)
    {
        CpuState cpu = computer.Cpu;
        return $"{string.Join(' ', cpu.Registers)} {cpu.Pc} {cpu.Flags} {cpu.Epc} {cpu.Efl} {cpu.Cause} {cpu.Halted} {cpu.Cycles} {cpu.Instructions}";
    }

    private int Sum()
    {
        int sum = 0;
        for (int address = 699800; address < 700000; address++)
        {
            sum += _computer.Memory.ReadTryte(address);
        }
        return sum + _computer.Memory.ReadTryte(30000);
    }
}
