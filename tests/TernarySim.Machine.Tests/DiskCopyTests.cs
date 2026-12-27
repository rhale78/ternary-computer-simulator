using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>COMMAND 3: the disk controller copies sectors through its own buffer. See k=6 in docs/spec/02-machine.md.</summary>
public sealed class DiskCopyTests
{
    private const int DiskStatus = 58;
    private const int CopySector = 729;

    [Theory]
    [InlineData(0, 1, 2, 9)]
    [InlineData(2, 3, 2, 9)]
    [InlineData(8, 5, 12, 0)]
    public void Sectors_go_to_another_place_without_the_bus(int waits, int count, int from, int to)
    {
        TestDisk disk = Numbered(20);
        short[] before = [.. disk.Data];
        Computer computer = Asm.NewComputer(waits: waits, disk: disk);
        Order(computer, from, to, count);
        Assert.Equal(1, computer.ReadPort(DiskStatus));
        int flushes = computer.CacheFlushes;
        long cycles = 0;
        while (computer.ReadPort(DiskStatus) == 1)
        {
            Assert.False(computer.IsBusWanted);
            Assert.Equal(long.MaxValue, computer.CyclesUntilHold);
            computer.Advance(1);
            cycles++;
        }
        Assert.Equal((CopySector * count) + 1, cycles);
        Assert.Equal((0, 9, flushes), (computer.ReadPort(DiskStatus), computer.ReadPort(9), computer.CacheFlushes));
        Assert.Equal((from + count, to + count, 0), (computer.ReadPort(55), computer.ReadPort(56), computer.ReadPort(57)));
        before.AsSpan(729 * from, 729 * count).CopyTo(before.AsSpan(729 * to));
        Assert.True(before.AsSpan().SequenceEqual(disk.Data));
    }

    /// <summary>The pulse comes in the same cycle however large the steps of the caller are.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(81)]
    [InlineData(5000)]
    public void The_next_event_is_never_late(int most)
    {
        Computer computer = Asm.NewComputer(disk: Numbered(20));
        Order(computer, 0, 10, 4);
        long cycles = 0;
        while (computer.ReadPort(DiskStatus) == 1)
        {
            long step = Math.Min(most, computer.CyclesUntilNextEvent);
            Assert.True(step > 0);
            computer.Advance(step);
            cycles += step;
        }
        Assert.Equal((CopySector * 4) + 1, cycles);
    }

    [Theory]
    [InlineData(0, 10, 10, true)]
    [InlineData(10, 0, 10, true)]
    [InlineData(3, 4, 1, true)]
    [InlineData(0, 9, 10, false)]
    [InlineData(9, 0, 10, false)]
    [InlineData(5, 5, 1, false)]
    [InlineData(0, 11, 10, false)]
    [InlineData(11, 0, 10, false)]
    [InlineData(-1, 5, 1, false)]
    [InlineData(5, -1, 1, false)]
    [InlineData(5, 6, 0, false)]
    [InlineData(5, 6, -1, false)]
    [InlineData(5, T3.WordMax, 1, false)]
    public void Both_places_must_be_on_the_disk_and_apart(int from, int to, int count, bool works)
    {
        TestDisk disk = Numbered(20);
        short[] before = [.. disk.Data];
        Computer computer = Asm.NewComputer(disk: disk);
        Order(computer, from, to, count);
        Assert.Equal(works ? 1 : -1, computer.ReadPort(DiskStatus));
        if (!works)
        {
            Assert.Equal(9, computer.ReadPort(9));
            Asm.Pass(computer, 2000);
            Assert.True(before.AsSpan().SequenceEqual(disk.Data));
        }
    }

    [Fact]
    public void A_program_goes_on_nearly_as_fast_as_without_a_copy()
    {
        long Count(bool isDiskBusy)
        {
            Computer computer = Asm.NewComputer(disk: Numbered(40));
            Asm program = new Asm(computer.Memory, 1000);
            program.L(Op.Mov, Asm.B, Asm.A, 0);
            int again = program.Here;
            program.I(Op.Add, Asm.B, Asm.B, 1).Jump(Op.Jmp, Cond.AL, again);
            if (isDiskBusy)
            {
                Order(computer, 0, 20, 20);
            }
            FastEngine engine = new(computer);
            engine.Run(12_000);
            Assert.Equal(isDiskBusy ? 1 : 0, computer.ReadPort(DiskStatus));
            return computer.Cpu.Registers[Asm.B + 4];
        }
        Assert.Equal(Count(false), Count(true));
    }

    /// <summary>The processor sleeps, as in the kernel.</summary>
    [Fact]
    public void The_line_wakes_the_processor()
    {
        Computer computer = Asm.NewComputer(disk: Numbered(20));
        Asm program = new Asm(computer.Memory, 1000);
        program.L(Op.Mov, Asm.A, Asm.A, 9).I(Op.Out, Asm.A, Asm.A, 10).R(Op.Hlt);
        Order(computer, 0, 10, 3);
        computer.Cpu.Flags = 0;
        FastEngine engine = new(computer);
        engine.Run(3 * CopySector / 2);
        Assert.Equal(1, computer.ReadPort(DiskStatus));
        engine.Run(3 * CopySector);
        Assert.Equal(0, computer.ReadPort(DiskStatus));
    }

    [Theory]
    [InlineData(1, 8, 1, 0)]                 // the source: found when it is read
    [InlineData(8, 4, 5, 1)]                 // the target: found when it has been written
    public void A_disk_that_fails_ends_the_copy(int from, int to, int bad, int behind)
    {
        Computer computer = Asm.NewComputer(disk: new BrokenDisk(bad));
        Order(computer, from, to, 3);
        Asm.PassTransfers(computer);
        Assert.Equal((-1, 9), (computer.ReadPort(DiskStatus), computer.ReadPort(9)));
        Assert.Equal(bad, (from == bad ? computer.ReadPort(55) : computer.ReadPort(56)) - behind);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(200)]
    [InlineData(728)]
    [InlineData(729)]
    [InlineData(1100)]
    public void A_snapshot_in_the_middle_goes_on(int after)
    {
        TestDisk[] disks = [Numbered(20), Numbered(20)];
        Computer[] computers = [Asm.NewComputer(disk: disks[0]), Asm.NewComputer(disk: disks[1])];
        Order(computers[0], 3, 11, 2);
        computers[0].Advance(after);
        Snapshot.Restore(computers[1], Snapshot.Save(computers[0]));
        // A snapshot does not hold the disk.
        disks[0].Data.CopyTo(disks[1].Data, 0);
        Assert.Equal(Asm.PassTransfers(computers[0]), Asm.PassTransfers(computers[1]));
        Assert.True(disks[0].Data.AsSpan().SequenceEqual(disks[1].Data));
        Assert.True(disks[0].Data.AsSpan(3 * 729, 1458).SequenceEqual(disks[0].Data.AsSpan(11 * 729, 1458)));
        Assert.Equal((0, 5, 13), (computers[1].ReadPort(DiskStatus), computers[1].ReadPort(55), computers[1].ReadPort(56)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Steps_back_through_a_copy_and_forward_again_give_the_same(bool exact)
    {
        TestDisk disk = Numbered(20);
        Computer computer = Asm.NewComputer(disk: disk);
        Asm program = new Asm(computer.Memory, 1000);
        foreach ((int port, int value) in new[] { (55, 2), (56, 12), (57, 2), (54, 3) })
        {
            program.L(Op.Mov, Asm.A, Asm.A, value).I(Op.Out, Asm.A, Asm.A, port);
        }
        int again = program.Here;
        program.I(Op.In, Asm.B, Asm.A, 58).R(Op.Add, Asm.D, Asm.B).Jump(Op.Jmp, Cond.AL, again);
        FastEngine engine = new(computer) { ExactTiming = exact, Recording = true };
        string Describe()
        {
            return $"{computer.Cpu.Pc} {computer.Cpu.Cycles} {string.Join(' ', computer.Cpu.Registers)} {computer.Disk.Sector} {computer.Disk.Address} {computer.Disk.Count} {computer.Disk.Status}";
        }
        List<string> states = [];
        for (int i = 0; i < 1500; i++)
        {
            states.Add(Describe());
            engine.Step();
        }
        Assert.Equal(0, computer.ReadPort(DiskStatus));
        for (int i = states.Count - 1; i >= 0; i--)
        {
            Assert.True(engine.StepBack());
            Assert.Equal(states[i], Describe());
            if (i % 297 == 40)
            {
                for (int n = i; n < states.Count; n++)
                {
                    engine.Step();
                }
                Assert.Equal(0, computer.ReadPort(DiskStatus));
                Assert.True(disk.Data.AsSpan(2 * 729, 1458).SequenceEqual(disk.Data.AsSpan(12 * 729, 1458)));
                for (int n = i; n < states.Count; n++)
                {
                    engine.StepBack();
                }
            }
        }
    }

    private static void Order(Computer computer, int from, int to, int count)
    {
        computer.WritePort(55, from);
        computer.WritePort(56, to);
        computer.WritePort(57, count);
        computer.WritePort(54, 3);
    }

    private static TestDisk Numbered(int sectors)
    {
        TestDisk disk = new(sectors);
        for (int i = 0; i < disk.Data.Length; i++)
        {
            disk.Data[i] = (short)T3.Wrap9(i * 7919L);
        }
        return disk;
    }

    private sealed class BrokenDisk(int bad) : ISectorStore
    {
        public int SectorCount => 20;

        public void ReadSector(int sector, Span<short> destination)
        {
            Check(sector);
            destination.Fill(1);
        }

        public void WriteSector(int sector, ReadOnlySpan<short> source)
        {
            Check(sector);
        }

        private void Check(int sector)
        {
            if (sector == bad)
            {
                throw new IOException("A scratch.");
            }
        }
    }
}
