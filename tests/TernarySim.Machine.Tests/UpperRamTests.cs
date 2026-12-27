using System.Buffers.Binary;
using System.IO.Compression;
using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>The second block of RAM, trit 14 = + : 3^14 trytes around 4,782,969. Written from docs/spec/02-machine.md.</summary>
public sealed class UpperRamTests
{
    private const int First = 2_391_485;
    private const int Centre = 4_782_969;
    private const int Last = 7_174_453;
    private const int B = Asm.B + 4;

    [Fact]
    public void It_keeps_what_is_written_up_to_its_edges()
    {
        MemorySystem memory = new();
        memory.WriteTryte(First, 1);
        memory.WriteTryte(Centre, 2);
        memory.WriteTryte(Last, 3);
        Assert.Equal((1, 2, 3), (memory.ReadTryte(First), memory.ReadTryte(Centre), memory.ReadTryte(Last)));
        // A word over an edge: only the half that has memory is kept.
        memory.WriteWord(First - 1, T3.Join(5, 6));
        Assert.Equal(T3.Join(0, 6), memory.ReadWord(First - 1));
        memory.WriteWord(Last, T3.Join(7, 8));
        Assert.Equal(T3.Join(7, 0), memory.ReadWord(Last));
        memory.WriteWord(Centre, -T3.WordMax);
        Assert.Equal(-T3.WordMax, memory.ReadWord(Centre));
        // Trit 14 = - is no memory, nor is anything above.
        memory.WriteTryte(-Centre, 9);
        memory.WriteTryte(Last + 1, 9);
        memory.WriteTryte(Centre + 4_782_969, 9);
        Assert.Equal((0, 0, 0), (memory.ReadTryte(-Centre), memory.ReadTryte(Last + 1), memory.ReadTryte(Centre + 4_782_969)));
        Assert.True(memory.Keeps(First) && memory.Keeps(Last) && memory.Keeps(Last + T3.WordMod));
        Assert.False(memory.Keeps(First - 1) || memory.Keeps(Last + 1) || memory.Keeps(-Centre));
    }

    [Theory]
    [InlineData(First - 5)]
    [InlineData(First)]
    [InlineData(Centre)]
    [InlineData(Last - 5)]
    [InlineData(Last - 11)]
    public void Blocks_go_in_and_out(int address)
    {
        MemorySystem memory = new();
        short[] block = [.. Enumerable.Range(1, 12).Select((int i) => (short)i)];
        memory.WriteBlock(address, block);
        short[] back = new short[12];
        memory.ReadBlock(address, back);
        Assert.Equal(block.Select((short t, int i) => address + i is >= First and <= Last ? t : (short)0), back);
    }

    [Fact]
    public void A_machine_can_be_built_without_it()
    {
        Computer computer = new(new ComputerOptions { UpperRam = false });
        computer.Memory.WriteWord(Centre, 12345678);
        Assert.Equal(0, computer.Memory.ReadWord(Centre));
        Assert.False(computer.Memory.Keeps(Centre));
        Assert.True(computer.Memory.Keeps(MemorySystem.RamMax));
    }

    [Theory]
    [InlineData(First, 2, true)]
    [InlineData(Last - 1457, 2, true)]
    [InlineData(First - 1, 1, false)]
    [InlineData(Last - 1456, 2, false)]
    [InlineData(MemorySystem.RamMax - 10, 9, false)]
    public void The_disk_reaches_it_but_not_over_its_edges(int address, int count, bool works)
    {
        TestDisk disk = new(100);
        disk.Data[0] = 42;
        disk.Data[(count * 729) - 1] = 43;
        Computer computer = Asm.NewComputer(disk: disk);
        computer.WritePort(55, 0);
        computer.WritePort(56, address);
        computer.WritePort(57, count);
        computer.WritePort(54, 1);
        Assert.Equal(works ? 1 : -1, computer.ReadPort(58));
        Asm.PassTransfers(computer);
        Assert.Equal(works ? (42, 43) : (0, 0), (computer.Memory.ReadTryte(address), computer.Memory.ReadTryte(address + (count * 729) - 1)));
    }

    /// <summary>The same program in both blocks does the same, also after it has changed itself, and the timing knows that nothing of the upper one is cached.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Programs_run_in_it(bool exact)
    {
        (int, long) Run(int at, int cfg, bool large = false)
        {
            Computer computer = Asm.NewComputer(cfg);
            computer.LargeCache = large;
            FastEngine engine = new(computer) { ExactTiming = exact };
            LoopAt(computer, at);
            computer.Cpu.Pc = at;
            Assert.Equal(StopReason.Halted, engine.Run(10_000_000));
            Assert.Equal((7000, 7000), (computer.Cpu.Registers[B], computer.Cpu.Registers[B + 1]));
            return (computer.Cpu.Registers[B], computer.Cpu.Cycles);
        }
        Assert.Equal(Run(1000, 0), Run(Centre, 0));
        long cached = Run(1000, Computer.AllFeatures).Item2;
        long upper = Run(Centre, Computer.AllFeatures).Item2;
        if (exact)
        {
            // The large cache makes no difference between the two.
            Assert.Equal(Run(1000, Computer.AllFeatures, true), Run(Centre, Computer.AllFeatures, true));
            Assert.True(upper > 2 * cached, $"{upper} cycles above, {cached} below");
            Assert.Equal(Run(1000, Computer.AllFeatures - Computer.InstructionCacheSwitch - Computer.DataCacheSwitch).Item2, upper);
        }
    }

    [Fact]
    public void Jumps_between_the_blocks_and_single_steps_agree_with_a_whole_run()
    {
        Computer whole = Asm.NewComputer(Computer.AllFeatures);
        Computer stepped = Asm.NewComputer(Computer.AllFeatures);
        foreach (Computer computer in new[] { whole, stepped })
        {
            // Below, a loop calls a function above 50 times.
            Asm below = new(computer.Memory, 1000);
            below.I(Op.Mov, Asm.D, 0, 50);
            int again = below.Here;
            below.L(Op.Mov, Asm.X, 0, Centre).R(Op.Call, Asm.X, (int)Cond.AL).Jump(Op.Djnz, Cond.AL, again, Asm.D).R(Op.Hlt);
            new Asm(computer.Memory, Centre).I(Op.Add, Asm.B, Asm.B, 7).R(Op.Ret);
        }
        FastEngine steps = new(stepped) { CountAddresses = true };
        while (!stepped.Cpu.Halted)
        {
            steps.Step();
        }
        FastEngine run = new(whole);
        StopReason reason = run.Run(1_000_000);
        Assert.True(reason == StopReason.Halted, $"{reason} pc={whole.Cpu.Pc} halted={whole.Cpu.Halted} n={whole.Cpu.Instructions} cycles={whole.Cpu.Cycles} {string.Join(' ', whole.Cpu.Registers)}");
        Assert.Equal((350, whole.Cpu.Cycles), (stepped.Cpu.Registers[B], stepped.Cpu.Cycles));
        Assert.Equal(350, whole.Cpu.Registers[B]);
        Assert.Equal(50, steps.ExecutionCount(Centre));
        Assert.Contains((Centre, 50L), steps.HottestAddresses(10));
    }

    [Fact]
    public void A_store_changes_code_that_has_run()
    {
        Computer computer = Asm.NewComputer();
        new Asm(computer.Memory, Centre).I(Op.Add, Asm.B, Asm.B, 7).R(Op.Hlt);
        FastEngine engine = new(computer);
        computer.Cpu.Pc = Centre;
        engine.Run(1000);
        new Asm(computer.Memory, Centre).I(Op.Add, Asm.B, Asm.B, 9).R(Op.Hlt);
        computer.Cpu.Halted = false;
        computer.Cpu.Pc = Centre;
        engine.Run(1000);
        Assert.Equal(16, computer.Cpu.Registers[B]);
    }

    [Fact]
    public void The_history_takes_back_what_was_stored()
    {
        Computer computer = Asm.NewComputer(disk: new TestDisk(100));
        computer.Memory.WriteWord(Centre + 500, 777);
        new Asm(computer.Memory, Centre).I(Op.Mov, Asm.A, 0, 5).L(Op.Sta, Asm.A, 0, Centre + 500).R(Op.Hlt);
        FastEngine engine = new(computer) { Recording = true };
        computer.Cpu.Pc = Centre;
        engine.Run(1000);
        Assert.Equal(5, computer.Memory.ReadWord(Centre + 500));
        while (engine.RecordedSteps > 0)
        {
            engine.StepBack();
        }
        Assert.Equal((777, Centre), (computer.Memory.ReadWord(Centre + 500), computer.Cpu.Pc));
    }

    [Fact]
    public void A_snapshot_brings_it_back()
    {
        Computer computer = Asm.NewComputer();
        int empty = Unpacked(Snapshot.Save(computer));
        computer.Memory.WriteTryte(First, 11);
        computer.Memory.WriteTryte(Centre, -12);
        computer.Memory.WriteTryte(Last, 13);
        computer.Memory.WriteTryte(First + 50_000, 14);
        computer.Memory.WriteTryte(First + 50_000, 0);
        byte[] saved = Snapshot.Save(computer);
        Assert.Equal(empty + (3 * (2 + (2 * 2187))), Unpacked(saved));

        Computer other = Asm.NewComputer();
        other.Memory.WriteTryte(Centre + 100_000, 99);
        Snapshot.Restore(other, saved);
        Assert.True(computer.Memory.Upper.SequenceEqual(other.Memory.Upper));
        Assert.Equal((11, -12, 13, 0), (other.Memory.ReadTryte(First), other.Memory.ReadTryte(Centre), other.Memory.ReadTryte(Last), other.Memory.ReadTryte(Centre + 100_000)));

        Computer copy = Asm.NewComputer();
        copy.Memory.WriteTryte(Centre + 100_000, 99);
        Snapshot.Copy(other, copy);
        Assert.True(computer.Memory.Upper.SequenceEqual(copy.Memory.Upper));
        copy.Memory.ClearUpper();
        Assert.False(copy.Memory.Upper.ContainsAnyExcept((short)0));
    }

    /// <summary>An empty block takes no room, so a snapshot of today differs from one of version 8 only in its version.</summary>
    [Fact]
    public void An_old_snapshot_leaves_it_empty()
    {
        Computer computer = Asm.NewComputer();
        computer.Memory.WriteTryte(500, 5);
        computer.Cpu.Guard[4] = 729 + 1;
        computer.Cpu.GuardNext = 0;
        byte[] now = Snapshot.Save(computer);
        byte[] data = OldSnapshots.Version10(now);
        int memory = data.Length - (2 * (MemorySystem.RamSize + MemorySystem.RomSize + MemorySystem.VramSize));
        byte[] saved = DmaTests.Pack([.. data.AsSpan(0, memory - ClockDevice.SavedBytes), .. data.AsSpan(memory)], 8);
        computer.Memory.WriteTryte(Centre, 9);
        (computer.Cpu.Guard[4], computer.Cpu.GuardNext) = (CpuState.NoPage, 1);
        Snapshot.Restore(computer, saved);
        Assert.Equal((730, 0), (computer.Cpu.Guard[4], computer.Cpu.GuardNext));
        Assert.Equal((5, 0), (computer.Memory.ReadTryte(500), computer.Memory.ReadTryte(Centre)));
    }

    [Fact]
    public void A_full_one_fits_into_a_snapshot_and_a_smaller_machine_refuses_it()
    {
        Computer computer = Asm.NewComputer();
        Random random = new(5);
        for (int address = First; address <= Last; address++)
        {
            computer.Memory.WriteTryte(address, random.Next(-T3.TryteMax, T3.TryteMax + 1));
        }
        byte[] saved = Snapshot.Save(computer);
        Computer other = Asm.NewComputer();
        Snapshot.Restore(other, saved);
        Assert.True(computer.Memory.Upper.SequenceEqual(other.Memory.Upper));

        Computer small = new(new ComputerOptions { UpperRam = false });
        small.Memory.WriteTryte(500, 5);
        Assert.Throws<InvalidDataException>(() => Snapshot.Restore(small, saved));
        Assert.Equal(5, small.Memory.ReadTryte(500));
    }

    private static int Unpacked(byte[] snapshot)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(snapshot.AsSpan(8));
    }

    private static void LoopAt(Computer computer, int at)
    {
        Asm asm = new Asm(computer.Memory, at).I(Op.Mov, Asm.B, 0, 0).L(Op.Mov, Asm.D, 0, 1000).L(Op.Mov, Asm.X, 0, at + 200);
        int loop = asm.Here;
        asm.I(Op.Ld, Asm.A, Asm.X, 0).I(Op.Add, Asm.A, Asm.A, 7).I(Op.St, Asm.A, Asm.X, 0).I(Op.Add, Asm.B, Asm.B, 7).Jump(Op.Djnz, Cond.AL, loop, Asm.D);
        asm.L(Op.Lda, Asm.C, 0, at + 200).R(Op.Hlt);
    }
}
