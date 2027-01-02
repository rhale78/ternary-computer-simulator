using System.IO.Compression;
using System.Security.Cryptography;
using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>Modes and the page guard. That every instruction obeys them is checked by <see cref="LockstepTests"/>; these say in words what the rules are.</summary>
public sealed class GuardTests
{
    private const int Page = 40 * 729;

    private static (Computer Computer, FastEngine Engine) Program(int mode, Action<Asm> write, int cfg = Computer.AllFeatures + Computer.GuardSwitch)
    {
        Computer computer = Asm.NewComputer(cfg);
        write(new Asm(computer.Memory, 1000));
        computer.Cpu.Mode = mode;
        computer.Cpu.Registers[Asm.X + 4] = Page;
        computer.Cpu.Registers[4] = 77;
        return (computer, new FastEngine(computer));
    }

    [Theory]
    [InlineData(Op.Sei)]
    [InlineData(Op.Hlt)]
    [InlineData(Op.Reti)]
    [InlineData(Op.Mts)]
    [InlineData(Op.In)]
    [InlineData(Op.Out)]
    public void OnlyAnOrdinaryProgramIsKeptFromTheHardware(Op op)
    {
        foreach (int mode in new[] { -1, 0, 1 })
        {
            (Computer computer, FastEngine engine) = Program(mode, (Asm a) => a.R(op, Asm.A, 0));
            engine.Step();
            Assert.Equal(mode > 0 ? -3 : 0, computer.Cpu.Cause);
            if (mode > 0)
            {
                Assert.Equal((1000, -1, 1), (computer.Cpu.Epc, computer.Cpu.Mode, T3.GetTrit(computer.Cpu.Efl, 3)));
            }
        }
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -4)]
    [InlineData(1, -4)]
    public void APageThatIsNotInTheGuardTraps(int mode, int vector)
    {
        (Computer computer, FastEngine engine) = Program(mode, (Asm a) => a.R(Op.Stp, Asm.A, Asm.X));
        engine.Step();
        Assert.Equal(vector == 0 ? 0 : vector + Page, computer.Cpu.Cause);
        Assert.Equal(vector == 0 ? 77 : 0, computer.Memory.ReadWord(Page));
        Assert.Equal(vector == 0 ? Page + 2 : Page, computer.Cpu.Registers[Asm.X + 4]);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -5)]
    [InlineData(1, 0)]
    public void SwpNeedsTheRightToWrite(int right, int vector)
    {
        (Computer computer, FastEngine engine) = Program(right < 0 ? -1 : 1, (Asm a) => a.I(Op.Swp, Asm.A, Asm.X, 2));
        computer.Memory.WriteWord(Page + 2, 55);
        if (right >= 0)
        {
            Enter(computer, engine, Page + right);
        }
        engine.Step();
        bool refused = vector != 0;
        Assert.Equal(refused ? vector + Page : 0, computer.Cpu.Cause);
        Assert.Equal(refused ? (55, 77) : (77, 55), (computer.Memory.ReadWord(Page + 2), computer.Cpu.Registers[4]));
    }

    [Fact]
    public void WithTheSwitchOffEveryPageIsOpen()
    {
        (Computer computer, FastEngine engine) = Program(1, (Asm a) => a.R(Op.Stp, Asm.A, Asm.X), Computer.AllFeatures);
        engine.Step();
        Assert.Equal(77, computer.Memory.ReadWord(Page));
    }

    [Theory]
    [InlineData(-364, 0, 0)]
    [InlineData(364, 1, 0)]
    [InlineData(365, 1, -4)]
    [InlineData(-365, 1, -4)]
    [InlineData(0, 0, 0)]
    public void AnEntryOpensOnePage(int offset, int right, int vector)
    {
        (Computer computer, FastEngine engine) = Program(1, (Asm a) => a.I(Op.Ldt, Asm.B, Asm.X, offset));
        Enter(computer, engine, Page + right);
        engine.Step();
        Assert.Equal(vector, T3.Mask(computer.Cpu.Cause, 40));
    }

    /// <summary>
    /// A word on the last tryte of a page lies in two pages and needs both. They are asked for in the order of the addresses, and nothing happens
    /// before both have said yes. Until 2026-12-31 the second page was not asked for, and a program could read and write one tryte behind its last page.
    /// </summary>
    [Theory]
    [InlineData(Op.Ld, 1, 1, 0, 0)]
    [InlineData(Op.Ld, 0, 0, 0, 0)]
    [InlineData(Op.Ld, 0, null, -4, 1)]
    [InlineData(Op.Ld, null, 1, -4, 0)]
    [InlineData(Op.St, 1, 1, 0, 0)]
    [InlineData(Op.St, 1, 0, -5, 1)]
    [InlineData(Op.St, 1, null, -4, 1)]
    [InlineData(Op.St, 0, null, -5, 0)]
    [InlineData(Op.St, null, null, -4, 0)]
    [InlineData(Op.Swp, 1, 1, 0, 0)]
    [InlineData(Op.Swp, 1, 0, -5, 1)]
    public void AWordOnTheBorderNeedsBothPages(Op op, int? first, int? second, int vector, int culprit)
    {
        foreach (bool exact in new[] { true, false })
        {
            (Computer computer, FastEngine engine) = Program(1, (Asm a) => a.I(op, Asm.A, Asm.X, 364));
            engine.ExactTiming = exact;
            computer.Memory.WriteTryte(Page + 364, 11);
            computer.Memory.WriteTryte(Page + 365, 22);
            if (first is int one)
            {
                Enter(computer, engine, Page + one);
            }
            if (second is int two)
            {
                Enter(computer, engine, Page + 729 + two);
            }
            long before = computer.Cpu.Instructions;
            engine.Step();
            Assert.Equal(vector == 0 ? 0 : Page + (729 * culprit) + vector, computer.Cpu.Cause);
            bool stored = vector == 0 && op != Op.Ld;
            Assert.Equal(stored ? (77, 0) : (11, 22), (computer.Memory.ReadTryte(Page + 364), computer.Memory.ReadTryte(Page + 365)));
            Assert.Equal(vector == 0 && op != Op.St ? 11 + (22 * 19683) : 77, computer.Cpu.Registers[4]);
            Assert.Equal(before + 1, computer.Cpu.Instructions);
        }
    }

    /// <summary>The pointer of a push does not move when the second page says no, a CALL does not jump, and a tryte needs only its own page.</summary>
    [Fact]
    public void ARefusalOfTheSecondPageChangesNothing()
    {
        (Computer computer, FastEngine engine) = Program(1, (Asm a) => a.I(Op.Call, 0, 0, 100));
        Enter(computer, engine, Page + 1);
        computer.Cpu.Registers[0] = Page + 366;
        engine.Step();
        Assert.Equal((-4 + Page + 729, Page + 366, 1000), (computer.Cpu.Cause, computer.Cpu.Registers[0], computer.Cpu.Epc));

        (computer, engine) = Program(1, (Asm a) => a.I(Op.Ldt, Asm.B, Asm.X, 364));
        Enter(computer, engine, Page);
        engine.Step();
        Assert.Equal(0, computer.Cpu.Cause);
    }

    [Fact]
    public void AnEntryWithRight0IsForReadingOnly()
    {
        (Computer computer, FastEngine engine) = Program(1, (Asm a) => a.R(Op.Ldp, Asm.B, Asm.X).R(Op.Stp, Asm.A, Asm.X));
        Enter(computer, engine, Page);
        engine.Step();
        Assert.Equal(0, computer.Cpu.Cause);
        engine.Step();
        Assert.Equal(-5 + Page, computer.Cpu.Cause);
    }

    [Fact]
    public void AWriteToCauseWithoutARightEmptiesTheGuard()
    {
        (Computer computer, FastEngine engine) = Program(1, (Asm a) => a.R(Op.Ldp, Asm.B, Asm.X));
        Enter(computer, engine, Page + 1);
        Enter(computer, engine, -1);
        Assert.All(computer.Cpu.Guard, (int entry) => Assert.Equal(CpuState.NoPage, entry));
        engine.Step();
        Assert.Equal(-4 + Page, computer.Cpu.Cause);
    }

    /// <summary>A trap that the kernel answers with an entry and RETI: the program notices nothing but the time.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheKernelFillsTheGuardAndTheInstructionRunsAgain(bool exact)
    {
        (Computer computer, FastEngine engine) = Program(1, (Asm a) => a.R(Op.Stp, Asm.A, Asm.X).R(Op.Stp, Asm.A, Asm.X).R(Op.Int));
        engine.ExactTiming = exact;
        new Asm(computer.Memory, -729000 - 36)
            .R(Op.Mfs, Asm.E, -2).I(Op.Add, Asm.E, Asm.E, 5).R(Op.Mts, Asm.E, -2).R(Op.Reti);
        engine.Run(400);
        Assert.Equal((77, 77, Page + 4), (computer.Memory.ReadWord(Page), computer.Memory.ReadWord(Page + 2), computer.Cpu.Registers[Asm.X + 4]));
    }

    [Fact]
    public void ASnapshotAndAStepBackKeepModeAndGuard()
    {
        (Computer computer, FastEngine engine) = Program(1, (Asm a) => a.R(Op.Ldp, Asm.B, Asm.X));
        Enter(computer, engine, Page + 1);
        byte[] saved = Snapshot.Save(computer);
        Computer other = Asm.NewComputer();
        Snapshot.Restore(other, saved);
        Assert.Equal(computer.Cpu.Guard, other.Cpu.Guard);
        Assert.Equal((1, 0), (other.Cpu.Mode, other.Cpu.GuardNext));

        engine.Recording = true;
        Enter(computer, engine, Page);
        Enter(computer, engine, -1);
        engine.Step();
        Assert.Equal(-1, computer.Cpu.Mode);
        Assert.True(engine.StepBack());
        Assert.Equal(1, computer.Cpu.Mode);
        Assert.True(engine.StepBack());
        Assert.Equal((2, 1), (computer.Cpu.Guard.Count((int entry) => entry != CpuState.NoPage), computer.Cpu.GuardNext));
        Assert.True(engine.StepBack());
        Assert.Equal((Page + 1, 1, 0), (computer.Cpu.Guard.Max(), computer.Cpu.Guard.Count((int entry) => entry != CpuState.NoPage), computer.Cpu.GuardNext));
    }

    /// <summary>Four pages of one set: their numbers differ by multiples of nine.</summary>
    private static int Rival(int i)
    {
        return Page + (729 * 9 * i);
    }

    private static int VectorOfAStore(Computer computer, FastEngine engine, int address)
    {
        CpuState cpu = computer.Cpu;
        (cpu.Pc, cpu.Mode, cpu.Cause, cpu.Registers[Asm.X + 4]) = (1000, 1, 0, address);
        engine.Step();
        return T3.Mask(cpu.Cause, 40);
    }

    [Fact]
    public void ThreePagesOfASetStayKnownAndTheFourthReplacesTheOldest()
    {
        (Computer computer, FastEngine engine) = Program(1, (Asm a) => a.R(Op.Stp, Asm.A, Asm.X));
        for (int i = 0; i < 3; i++)
        {
            Enter(computer, engine, Rival(i) + 1);
        }
        Assert.Equal([0, 0, 0, -4], Enumerable.Range(0, 4).Select((int i) => VectorOfAStore(computer, engine, Rival(i))));
        Enter(computer, engine, Rival(3) + 1);
        Assert.Equal([-4, 0, 0, 0], Enumerable.Range(0, 4).Select((int i) => VectorOfAStore(computer, engine, Rival(i))));
        // Way 0 to 2 for the groups -, 0 and +, and in each the set, which is the low two trits of the page number + 4.
        int set = T3.Mask(40, 4) + 4;
        Assert.Equal([Rival(3) + 1, Rival(1) + 1, Rival(2) + 1], [computer.Cpu.Guard[set], computer.Cpu.Guard[9 + set], computer.Cpu.Guard[18 + set]]);
        Assert.Equal(0, computer.Cpu.GuardNext);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public void WhenAPageIsThereTwiceTheWiderRightCounts(int first, int second)
    {
        (Computer computer, FastEngine engine) = Program(1, (Asm a) => a.R(Op.Stp, Asm.A, Asm.X));
        Enter(computer, engine, Page + first);
        Enter(computer, engine, Page + second);
        Assert.Equal(0, VectorOfAStore(computer, engine, Page));
        // Two others drive out the older entry only, or with a third one both.
        Enter(computer, engine, Rival(1));
        Enter(computer, engine, Rival(2));
        Assert.Equal(second > 0 ? 0 : -5, VectorOfAStore(computer, engine, Page));
        Enter(computer, engine, Rival(3));
        Assert.Equal(-4, VectorOfAStore(computer, engine, Page));
    }

    [Fact]
    public void EmptyingTheGuardLeavesTheTurnWhereItIs()
    {
        (Computer computer, FastEngine engine) = Program(1, (Asm a) => a.R(Op.Ldp, Asm.B, Asm.X));
        Assert.Equal(-1, computer.Cpu.GuardNext);
        Enter(computer, engine, Page);
        Enter(computer, engine, -1);
        Assert.Equal(0, computer.Cpu.GuardNext);
        Enter(computer, engine, Page);
        Enter(computer, engine, Page);
        Assert.Equal(-1, computer.Cpu.GuardNext);
        computer.Reset();
        Assert.Equal(-1, computer.Cpu.GuardNext);
        Enter(computer, engine, Page);
        computer.Reset();
        Assert.Equal(-1, computer.Cpu.GuardNext);
    }

    /// <summary>Before version 8 an entry stood in another place and there was no turn. The entries are dropped, because the kernel fills them again.</summary>
    [Fact]
    public void ASnapshotOfVersion7LoadsWithAnEmptyGuard()
    {
        (Computer computer, FastEngine engine) = Program(1, (Asm a) => a.R(Op.Ldp, Asm.B, Asm.X));
        Enter(computer, engine, Page + 1);
        computer.WritePort(119, 55);
        byte[] now = Snapshot.Save(computer);
        byte[] data = OldSnapshots.Version10(now);
        int memory = data.Length - (2 * (MemorySystem.RamSize + MemorySystem.RomSize + MemorySystem.VramSize));
        byte[] before = WithoutTurn([.. data.AsSpan(0, memory - ClockDevice.SavedBytes), .. data.AsSpan(memory)]);
        byte[] packed = new byte[BrotliEncoder.GetMaxCompressedLength(before.Length)];
        Assert.True(BrotliEncoder.TryCompress(before, packed, out int size));
        byte[] version7 = [.. "TSNP"u8, .. BitConverter.GetBytes(7), .. BitConverter.GetBytes(before.Length), 0, 0, 0, 0, .. SHA256.HashData(before).AsSpan(0, 16), .. packed.AsSpan(0, size)];
        Computer other = Asm.NewComputer();
        FastEngine second = new(other);
        Enter(other, second, Page + 1);
        Snapshot.Restore(other, version7);
        Assert.All(other.Cpu.Guard, (int entry) => Assert.Equal(CpuState.NoPage, entry));
        Assert.Equal((-1, 1, 55), (other.Cpu.GuardNext, other.Cpu.Mode, other.ReadPort(119)));
        second.Step();
        Assert.Equal(-4 + Page, other.Cpu.Cause);
    }

    /// <summary>The unpacked bytes of a snapshot as they were before version 8: the turn stands behind the entries, and they behind the rest of the processor.</summary>
    internal static byte[] WithoutTurn(byte[] data)
    {
        const int turn = (18 * 4) + 1 + (2 * 8) + (4 * CpuState.GuardEntries);
        return [.. data.AsSpan(0, turn), .. data.AsSpan(turn + 4)];
    }

    /// <summary>81 entries: pages that shared one of nine sets have 27 to choose from, and only those a multiple of 27 apart are still in each other's way.</summary>
    [Fact]
    public void TheLargeGuardHasRoomForThreeTimesAsMany()
    {
        // In this order the three pages of each large set go into different groups.
        int[] neighbours = [40, 49, 58, 31, 67, 22, 76, 85, 13];
        foreach (bool large in new[] { false, true })
        {
            (Computer computer, FastEngine engine) = Program(1, (Asm a) => a.R(Op.Stp, Asm.A, Asm.X));
            computer.LargeGuard = large;
            foreach (int page in neighbours)
            {
                Enter(computer, engine, (729 * page) + 1);
            }
            Assert.Equal(large ? 9 : 3, neighbours.Count((int page) => VectorOfAStore(computer, engine, 729 * page) == 0));
            Enter(computer, engine, (729 * (40 + 54)) + 1);
            Enter(computer, engine, (729 * (40 - 54)) + 1);
            Enter(computer, engine, (729 * (40 + 81)) + 1);
            Assert.Equal([-4, 0, 0, 0], new[] { 40, 94, -14, 121 }.Select((int page) => VectorOfAStore(computer, engine, 729 * page)));
        }
    }

    [Fact]
    public void AResetDoesNotChangeTheKindOfGuard()
    {
        Computer computer = new(new ComputerOptions { LargeGuard = true });
        Assert.True(computer.LargeGuard);
        computer.Reset();
        Assert.True(computer.LargeGuard);
    }

    /// <summary>Whoever steps back or changes the chip must not find entries where another page belongs.</summary>
    [Fact]
    public void AnotherGuardIsEmpty()
    {
        (Computer computer, FastEngine engine) = Program(1, (Asm a) => a.R(Op.Stp, Asm.A, Asm.X));
        foreach (bool large in new[] { true, false, true })
        {
            Enter(computer, engine, Page + 1);
            Assert.Equal(0, VectorOfAStore(computer, engine, Page));
            computer.LargeGuard = large;
            Assert.All(computer.Cpu.Guard, (int entry) => Assert.Equal(CpuState.NoPage, entry));
            Assert.Equal(-4, VectorOfAStore(computer, engine, Page));
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ASnapshotKeepsTheEntriesForAMachineWithTheSameGuard(bool saved, bool restored)
    {
        (Computer computer, FastEngine engine) = Program(1, (Asm a) => a.R(Op.Stp, Asm.A, Asm.X));
        computer.LargeGuard = saved;
        computer.Cpu.Frame = -77;
        for (int page = 0; page < 100; page++)
        {
            Enter(computer, engine, (729 * page) + (page % 2));
        }
        byte[] snapshot = Snapshot.Save(computer);
        Computer other = Asm.NewComputer();
        other.LargeGuard = restored;
        Enter(other, new FastEngine(other), Page);
        Snapshot.Restore(other, snapshot);
        Assert.Equal(restored, other.LargeGuard);
        Assert.Equal(computer.Cpu.GuardNext, other.Cpu.GuardNext);
        Assert.Equal(saved == restored ? computer.Cpu.Guard : Enumerable.Repeat(CpuState.NoPage, CpuState.MostGuardEntries), other.Cpu.Guard);
        Assert.Equal(saved == restored ? computer.Cpu.Frames : new int[CpuState.MostGuardEntries], other.Cpu.Frames);

        Snapshot.Copy(computer, other);
        Assert.Equal(saved, other.LargeGuard);
        Assert.Equal(computer.Cpu.Guard, other.Cpu.Guard);
        Assert.Equal(computer.Cpu.Frames, other.Cpu.Frames);
    }

    [Fact]
    public void StepsBackBringTheLargeGuardBack()
    {
        (Computer computer, FastEngine engine) = Program(1, (Asm a) => a.R(Op.Stp, Asm.A, Asm.X));
        computer.LargeGuard = true;
        engine.Recording = true;
        for (int i = 0; i < CpuState.MostGuardEntries; i++)
        {
            // Every set once in each group.
            Enter(computer, engine, (729 * ((27 * (i / 27)) + ((i + (i / 27)) % 27))) + 1);
        }
        int[] before = [.. computer.Cpu.Guard];
        Assert.DoesNotContain(CpuState.NoPage, before);
        Enter(computer, engine, -1);
        Assert.All(computer.Cpu.Guard, (int entry) => Assert.Equal(CpuState.NoPage, entry));
        Assert.True(engine.StepBack());
        Assert.Equal(before, computer.Cpu.Guard);
    }

    /// <summary>In the other guard the same place means another set: page 1 would come back as page -8. So nobody can step back into the time of another processor.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NobodyStepsBackIntoAnotherGuard(bool large)
    {
        (Computer computer, FastEngine engine) = Program(1, (Asm a) => a.R(Op.Stp, Asm.A, Asm.X));
        computer.LargeGuard = large;
        engine.Recording = true;
        Enter(computer, engine, 729 + 1);
        Enter(computer, engine, Page + 1);
        computer.LargeGuard = !large;
        Assert.False(engine.StepBack());
        Assert.Equal(0, engine.RecordedSteps);
        Assert.All(computer.Cpu.Guard, (int entry) => Assert.Equal(CpuState.NoPage, entry));
        Enter(computer, engine, Page + 1);
        Enter(computer, engine, -1);
        Assert.True(engine.StepBack());
        Assert.Equal(0, VectorOfAStore(computer, engine, Page));
    }

    /// <summary>What the kernel does: one MTS CAUSE in kernel mode, somewhere else.</summary>
    private static void Enter(Computer computer, FastEngine engine, int entry)
    {
        CpuState cpu = computer.Cpu;
        (int pc, int mode, int e) = (cpu.Pc, cpu.Mode, cpu.Registers[8]);
        new Asm(computer.Memory, 5000).R(Op.Mts, Asm.E, -2);
        (cpu.Pc, cpu.Mode, cpu.Registers[8]) = (5000, -1, entry);
        engine.Step();
        (cpu.Pc, cpu.Mode, cpu.Registers[8]) = (pc, mode, e);
    }
}
