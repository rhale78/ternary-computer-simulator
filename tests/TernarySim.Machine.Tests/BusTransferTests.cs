using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>Disk and network copy over the bus, as docs/spec/02-machine.md describes it: k=6, k=12 and "Sharing the bus".</summary>
public sealed class BusTransferTests
{
    private const int DiskCommand = 54;
    private const int DiskStatus = 58;
    private const int To = 5000;

    /// <summary>What the processor gets between two bursts of the disk. 27 until 2026-12-26: a program without caches had a quarter of its speed then. 162 until 2027-01-01.</summary>
    private const int DiskPause = 81;

    /// <summary>Preparation, nine bursts of one cycle for the change of drivers and 27 moves each, eight pauses between them, and the cycle in which the chip looks what is next.</summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, 1)]
    [InlineData(2, 3)]
    [InlineData(8, 2)]
    public void A_sector_takes_its_time_when_the_processor_is_awake(int waits, int sectors)
    {
        TestDisk disk = Numbered(20);
        Computer computer = Asm.NewComputer(waits: waits, disk: disk);
        Order(computer, 1, 4, To, sectors);
        int bursts = 9 * sectors;
        Assert.Equal(81 + (bursts * (1 + (27 * (1 + waits)))) + (DiskPause * (bursts - 1)) + 1, Asm.PassTransfers(computer));
        Assert.Equal((0, 9), (computer.ReadPort(DiskStatus), computer.ReadPort(9)));
        Assert.True(disk.Data.AsSpan(4 * 729, 729 * sectors).SequenceEqual(computer.Memory.Ram.AsSpan(MemorySystem.RamMax + To, 729 * sectors)));
        Assert.Equal((4 + sectors, To + (729 * sectors), 0), (computer.ReadPort(55), computer.ReadPort(56), computer.ReadPort(57)));
    }

    /// <summary>2027-01-01: nobody needs the bus then, so the nine bursts of a sector follow each other at once. Before the next sector the disk takes its 81 cycles all the same.</summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, 1)]
    [InlineData(2, 3)]
    [InlineData(8, 2)]
    public void Without_a_pause_when_the_processor_sleeps(int waits, int sectors)
    {
        TestDisk disk = Numbered(20);
        Computer computer = Asm.NewComputer(waits: waits, disk: disk);
        computer.Cpu.Halted = true;
        Order(computer, 1, 4, To, sectors);
        Assert.Equal((sectors * (81 + 1 + (243 * (1 + waits)))) + 1, Asm.PassTransfers(computer));
        Assert.True(disk.Data.AsSpan(4 * 729, 729 * sectors).SequenceEqual(computer.Memory.Ram.AsSpan(MemorySystem.RamMax + To, 729 * sectors)));
    }

    /// <summary>An interrupt ends that: what was decided at the beginning of a burst holds for the next one, and then the processor has its pause.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Who_is_woken_gets_the_bus_back_after_two_bursts_at_most(bool exact)
    {
        for (int reload = 300; reload < 700; reload += 7)
        {
            Computer computer = Asm.NewComputer(Computer.AllFeatures, 2, Numbered(20));
            Asm program = new Asm(computer.Memory, 1000);
            program.L(Op.Mov, Asm.A, Asm.A, 30_000).R(Op.Mts, Asm.A, (int)SpecialReg.Ivec);
            foreach ((int port, int value) in new[] { (19, reload), (10, 1), (20, 1), (55, 2), (56, To), (57, 3), (54, 1) })
            {
                program.L(Op.Mov, Asm.A, Asm.A, value).I(Op.Out, Asm.A, Asm.A, port);
            }
            program.R(Op.Sei, Asm.A, 1).R(Op.Hlt);
            Asm handler = new Asm(computer.Memory, 30_000 - 90);
            handler.I(Op.Ld, Asm.B, Asm.SP, 0).R(Op.Hlt);
            computer.Cpu.Registers[Asm.SP + 4] = 60_000;
            FastEngine engine = new(computer) { ExactTiming = exact };
            while (!computer.Cpu.Halted)
            {
                engine.Step();
            }
            while (computer.Cpu.Pc > 20_000 == false)
            {
                engine.Step();
            }
            long woken = computer.Cpu.Cycles;
            engine.Step();
            Assert.InRange(computer.Cpu.Cycles - woken, 1, 2 * 82 + 30);
        }
    }

    /// <summary>The gates hand over in the middle of a burst, and a request is there already. An engine that has never run must not take the processor for asleep.</summary>
    [Fact]
    public void A_new_engine_knows_that_the_processor_is_waking_up()
    {
        Computer computer = Asm.NewComputer(Computer.AllFeatures, 2, Numbered(20));
        computer.Cpu.Halted = true;
        Order(computer, 1, 2, To, 1);
        Asm.Pass(computer, 80);
        computer.Advance(1);
        computer.Cpu.I = 1;
        computer.Cpu.Ivec = 30_000;
        new Asm(computer.Memory, 30_000 - 90).R(Op.Hlt);
        computer.Disk.State = computer.Disk.State with { Wants = true, Owns = true, Stays = true, Beat = 5 };
        computer.WritePort(10, 1);
        computer.WritePort(19, 100_000);
        computer.Interrupts.Pulse(0);
        Assert.True(computer.InterruptPending);
        new FastEngine(computer).Run(3);
        Assert.InRange(computer.Disk.State.Burst, -3, -2);
    }

    [Fact]
    public void The_trytes_come_in_bursts_of_81()
    {
        Computer computer = Asm.NewComputer(disk: Numbered(20));
        computer.Memory.Ram.AsSpan().Fill(7);
        Order(computer, 1, 0, To, 1);
        Assert.Equal(81, Asm.Pass(computer, 81));
        Assert.Equal(7, computer.Memory.ReadTryte(To));
        Assert.Equal(82, Asm.Pass(computer, 1));
        Assert.NotEqual(7, computer.Memory.ReadTryte(To + 80));
        Assert.Equal(7, computer.Memory.ReadTryte(To + 81));
        Assert.Equal((1, To + 81, 1), (computer.ReadPort(DiskStatus), computer.ReadPort(56), computer.ReadPort(57)));
        // Locked, all of them.
        for (int port = DiskCommand; port < DiskStatus; port++)
        {
            int before = computer.ReadPort(port);
            computer.WritePort(port, 2);
            Assert.Equal(before, computer.ReadPort(port));
        }
    }

    [Fact]
    public void A_sector_is_written_when_all_of_it_is_there()
    {
        TestDisk disk = new(20);
        Computer computer = Asm.NewComputer(disk: disk);
        for (int i = 0; i < 1458; i++)
        {
            computer.Memory.WriteTryte(To + i, i + 1);
        }
        int flushes = computer.CacheFlushes;
        Order(computer, 2, 18, To, 2);
        Asm.Pass(computer, 81 + (8 * (82 + DiskPause)));
        Assert.Equal(0, disk.Data[18 * 729]);
        Asm.Pass(computer, 1);
        Assert.Equal((1, 729, 0), (disk.Data[18 * 729], disk.Data[(19 * 729) - 1], disk.Data[19 * 729]));
        Asm.PassTransfers(computer);
        Assert.Equal(1458, disk.Data[(20 * 729) - 1]);
        Assert.Equal((0, 9, flushes), (computer.ReadPort(DiskStatus), computer.ReadPort(9), computer.CacheFlushes));
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 6)]
    public void A_disk_that_fails_ends_the_transfer(int command, int sector)
    {
        Computer computer = Asm.NewComputer(disk: new BrokenDisk(5));
        computer.Memory.Ram.AsSpan().Fill(7);
        Order(computer, command, 4, To, 5);
        Asm.PassTransfers(computer);
        Assert.Equal((-1, 9, sector), (computer.ReadPort(DiskStatus), computer.ReadPort(9), computer.ReadPort(55)));
        Assert.Equal((command == 1 ? 1 : 7, 7), (computer.Memory.ReadTryte(To + 728), computer.Memory.ReadTryte(To + 729)));
    }

    /// <summary>J2, U12, U16, U19: whoever stands in front goes first, a burst is never cut off, and between two bursts of a chip the processor has 27 cycles, or 81 from the disk.</summary>
    [Fact]
    public void Three_chips_take_turns_and_leave_the_processor_its_share()
    {
        Computer computer = Asm.NewComputer(disk: Numbered(20));
        computer.Network.Cable.Station = 1;
        computer.Advance(5);
        Asm program = new Asm(computer.Memory, 1000);
        program.L(Op.Mov, Asm.B, Asm.A, 2_000);
        program.Jump(Op.Djnz, Cond.AL, 1003, Asm.B);
        program.R(Op.Hlt);
        FastEngine engine = new(computer);
        Order(computer, 1, 0, To, 2);
        computer.WritePort(109, 20_000);
        computer.WritePort(110, 363);
        computer.WritePort(108, 1);
        computer.WritePort(-8, 30_000);
        computer.WritePort(-7, 40_000);
        computer.WritePort(-6, 2_000);
        computer.WritePort(-9, 1);
        long free = 0;
        int together = 0;
        while (computer.Cpu.Instructions < 1500)
        {
            long lent = engine.Statistics.CyclesByCause()[(int)CycleCause.Lent];
            long before = computer.Cpu.Cycles;
            engine.Step();
            lent = engine.Statistics.CyclesByCause()[(int)CycleCause.Lent] - lent;
            // Two or three bursts right behind each other.
            together += lent > 170 ? 1 : 0;
            Assert.True(lent <= (2 * 82) + 163 + 30, $"{lent} cycles without the bus");
            if (lent > 0)
            {
                Assert.True(free is 0 or > 20, $"only {free} cycles between two loans");
                free = 0;
            }
            free += computer.Cpu.Cycles - before - lent;
        }
        Assert.True(together > 0);
        Assert.Equal(StopReason.Halted, engine.Run(1_000_000));
        Assert.False(computer.IsMasterBusy);
        Assert.Equal((0, 0), (computer.ReadPort(DiskStatus), computer.ReadPort(-9)));
    }

    /// <summary>A disk that works must not stop the programs: WIN answered five times slower while a file was copied.</summary>
    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 2)]
    [InlineData(1, 0)]
    public void A_program_keeps_at_least_half_of_its_speed_while_the_disk_works(int command, int waits)
    {
        long Count(bool isDiskBusy)
        {
            Computer computer = Asm.NewComputer(waits: waits, disk: Numbered(20));
            Asm program = new Asm(computer.Memory, 1000);
            program.L(Op.Mov, Asm.B, Asm.A, 0);
            int again = program.Here;
            program.I(Op.Add, Asm.B, Asm.B, 1).Jump(Op.Jmp, Cond.AL, again);
            FastEngine engine = new(computer);
            if (isDiskBusy)
            {
                Order(computer, command, 0, To, 15);
            }
            engine.Run(12_000);
            Assert.Equal(isDiskBusy, computer.IsMasterBusy);
            return computer.Cpu.Registers[Asm.B + 4];
        }
        long alone = Count(false);
        long beside = Count(true);
        Assert.True(beside * 2 >= alone, $"{beside} of {alone} rounds, {100 * beside / alone} %");
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(3, 1)]
    [InlineData(81, 27)]
    [InlineData(82, 28)]
    [InlineData(363, 121)]
    public void A_frame_leaves_ram_three_trytes_at_a_time(int length, int whole)
    {
        Computer computer = Asm.NewComputer();
        computer.Network.Cable.Station = 1;
        computer.Advance(5);
        computer.WritePort(109, To);
        computer.WritePort(110, length);
        computer.WritePort(106, 3);
        computer.WritePort(108, 1);
        int moves = Math.Max(whole, (length + 2) / 3);
        Assert.Equal(-9 + 27, computer.ReadPort(111));
        computer.WritePort(110, 5);
        computer.WritePort(109, 5);
        computer.WritePort(108, 1);
        int bursts = (moves + 26) / 27;
        Assert.Equal((3 * moves) + bursts + (27 * (bursts - 1)), Asm.PassTransfers(computer));
        Assert.Equal(-9, computer.ReadPort(111));
        Assert.False(computer.InterruptPending);
        computer.Advance((9 * (length + 1)) + 3);
        Assert.Equal(9, computer.ReadPort(111));
        Assert.True(computer.Network.Cable.TryTakeSent(out short[]? frame));
        Assert.Equal(length + 1, frame!.Length);
    }

    /// <summary>What was moved is taken back, so the chips have to move it again: also from the middle of a transfer.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Steps_back_through_transfers_and_forward_again_give_the_same(bool exact)
    {
        TestDisk disk = Numbered(20);
        Computer computer = Asm.NewComputer(disk: disk);
        computer.Network.Cable.Station = 1;
        computer.Advance(5);
        computer.Network.Cable.Receive([.. Enumerable.Range(0, 200).Select((int i) => (short)(i == 0 ? 1 : i))]);
        short[] frame = [.. Enumerable.Range(0, 200).Select((int i) => (short)(i == 0 ? 1 : i))];
        computer.Network.Cable.Receive([.. frame, NetworkPort.CheckOf(frame)]);
        computer.Advance(4_000);
        Assert.Equal(201, computer.ReadPort(110));
        Asm program = new Asm(computer.Memory, 1000);
        foreach ((int port, int value) in new[] { (55, 2), (56, To), (57, 1), (54, 1), (109, 30_000), (108, -1) })
        {
            program.L(Op.Mov, Asm.A, Asm.A, value).I(Op.Out, Asm.A, Asm.A, port);
        }
        int again = program.Here;
        program.I(Op.In, Asm.B, Asm.A, 58).I(Op.In, Asm.C, Asm.A, 111).R(Op.Add, Asm.D, Asm.B).R(Op.Add, Asm.D, Asm.C);
        program.Jump(Op.Jmp, Cond.AL, again);
        FastEngine engine = new(computer) { ExactTiming = exact, Recording = true };
        List<string> states = [];
        for (int i = 0; i < 700; i++)
        {
            states.Add(Describe(computer));
            engine.Step();
        }
        Assert.Equal((0, 0), (computer.ReadPort(DiskStatus), computer.ReadPort(110)));
        Assert.Equal(200 - 1, computer.Memory.ReadTryte(30_000 + 199));
        for (int i = states.Count - 1; i >= 0; i--)
        {
            Assert.True(engine.StepBack());
            string now = Describe(computer);
            Assert.True(states[i] == now, $"step {i}: was {states[i]} and is {now}");
            if (i % 97 == 40)
            {
                // Forward to the end and back again.
                for (int n = i; n < states.Count; n++)
                {
                    engine.Step();
                }
                Assert.Equal((0, 0), (computer.ReadPort(DiskStatus), computer.ReadPort(110)));
                Assert.Equal(200 - 1, computer.Memory.ReadTryte(30_000 + 199));
                Assert.Equal(disk.Data[(2 * 729) + 728], computer.Memory.ReadTryte(To + 728));
                for (int n = i; n < states.Count; n++)
                {
                    engine.StepBack();
                }
            }
        }
    }

    [Theory]
    [InlineData(40)]
    [InlineData(200)]
    [InlineData(900)]
    [InlineData(300)]
    [InlineData(1900)]
    [InlineData(2300)]
    public void A_snapshot_in_the_middle_goes_on(int after)
    {
        Computer[] computers = [Asm.NewComputer(disk: Numbered(20)), Asm.NewComputer(disk: Numbered(20))];
        Order(computers[0], 1, 3, To, 2);
        Asm.Pass(computers[0], after);
        Snapshot.Restore(computers[1], Snapshot.Save(computers[0]));
        Assert.Equal(Asm.PassTransfers(computers[0]), Asm.PassTransfers(computers[1]));
        Assert.True(computers[0].Memory.Ram.AsSpan().SequenceEqual(computers[1].Memory.Ram));
        Assert.Equal((0, 5), (computers[1].ReadPort(DiskStatus), computers[1].ReadPort(55)));
    }

    /// <summary>Until 2027-01-01 six pauses of 27 cycles lay between two bursts, and the chip counted up to 4. Such a snapshot goes on with the count of today.</summary>
    [Theory]
    [InlineData(-4)]
    [InlineData(0)]
    [InlineData(4)]
    public void A_snapshot_from_the_time_of_longer_pauses_goes_on(int round)
    {
        Computer[] computers = [Asm.NewComputer(disk: Numbered(20)), Asm.NewComputer(disk: Numbered(20))];
        Order(computers[0], 1, 3, To, 2);
        Asm.Pass(computers[0], 300);
        computers[0].Disk.State = computers[0].Disk.State with { Round = round };
        Snapshot.Restore(computers[1], Snapshot.Save(computers[0]));
        Assert.InRange(computers[1].Disk.State.Round, -1, 1);
        Asm.PassTransfers(computers[1]);
        Assert.True(computers[1].Memory.Ram.AsSpan(MemorySystem.RamMax + To, 1458).SequenceEqual(Numbered(20).Data.AsSpan(3 * 729, 1458)));
        computers[1].Disk.State = computers[1].Disk.State with { Round = round };
        Snapshot.Restore(computers[0], Snapshot.Save(computers[1]));
        Assert.Equal(-1, computers[0].Disk.State.Round);
    }

    /// <summary>While the chip had the bus the old count stood at 4. Today it is -1 there, and nothing sets it at the end of a burst.</summary>
    [Fact]
    public void An_old_snapshot_from_the_last_burst_leaves_the_count_at_the_beginning()
    {
        Computer[] computers = [Asm.NewComputer(disk: Numbered(20)), Asm.NewComputer(disk: Numbered(20))];
        Order(computers[0], 1, 3, To, 1);
        Asm.Pass(computers[0], 81 + (8 * (82 + DiskPause)) - 5);
        Assert.Equal((4, false), (computers[0].Disk.State.Burst, computers[0].Disk.State.Owns));
        computers[0].Disk.State = computers[0].Disk.State with { Wants = true, Owns = true, Beat = -13, Round = 4 };
        Snapshot.Restore(computers[1], Snapshot.Save(computers[0]));
        Asm.PassTransfers(computers[1]);
        Assert.Equal((0, -1), (computers[1].ReadPort(DiskStatus), computers[1].Disk.State.Round));
    }

    private static string Describe(Computer computer)
    {
        long sum = 17;
        foreach (int start in new[] { To, 30_000 })
        {
            foreach (short tryte in computer.Memory.Ram.AsSpan(MemorySystem.RamMax + start, 729))
            {
                sum = (sum * 31) + tryte;
            }
        }
        return $"{computer.Cpu.Pc} {computer.Cpu.Cycles} {string.Join(' ', computer.Cpu.Registers)} disk {computer.Disk.Address} {computer.Disk.Count} {computer.Disk.Status} copy {computer.Network.Copy.Row} {computer.ReadPort(111)} memory {sum}";
    }

    private static void Order(Computer computer, int command, int sector, int address, int count)
    {
        computer.WritePort(55, sector);
        computer.WritePort(56, address);
        computer.WritePort(57, count);
        computer.WritePort(DiskCommand, command);
        Assert.Equal(1, computer.ReadPort(DiskStatus));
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

    /// <summary>One sector does not work. The others hold nothing but 1.</summary>
    private sealed class BrokenDisk(int bad) : ISectorStore
    {
        public int SectorCount => 20;

        public void ReadSector(int sector, Span<short> destination)
        {
            if (sector == bad)
            {
                throw new IOException("A scratch.");
            }
            destination.Fill(1);
        }

        public void WriteSector(int sector, ReadOnlySpan<short> source)
        {
            if (sector == bad)
            {
                throw new IOException("A scratch.");
            }
        }
    }
}
