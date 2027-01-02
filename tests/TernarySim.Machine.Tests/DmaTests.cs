using System.IO.Compression;
using System.Security.Cryptography;
using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>The block mover as docs/spec/02-machine.md describes it, k=-1.</summary>
public sealed class DmaTests
{
    private const int Control = -9;
    private const int Source = -8;
    private const int Destination = -7;
    private const int Count = -6;
    private const int Rows = -5;
    private const int Value = -10;
    private const int SourceStep = -11;
    private const int DestinationStep = -12;
    private const int Up = 1;
    private const int Down = -1;
    private const int Found = -13;
    private const int Fill = 4;
    private const int FindEqual = 13;
    private const int FindOther = -5;
    private const int Compare = -8;
    private const int CompareEqual = 10;
    private const int From = 5000;
    private const int To = 9000;
    private const int Results = 20_000;

    [Fact]
    public void The_registers_keep_what_is_written_and_a_reset_clears_them()
    {
        Computer computer = Asm.NewComputer();
        int[] ports = [Source, Destination, Count, SourceStep, DestinationStep];
        for (int i = 0; i < ports.Length; i++)
        {
            computer.WritePort(ports[i], 193_710_244 - (i * 7_654_321));
        }
        computer.WritePort(Rows, 100);
        computer.WritePort(Value, 19_683 + 77);
        computer.WritePort(Found, 2);
        for (int i = 0; i < ports.Length; i++)
        {
            Assert.Equal(193_710_244 - (i * 7_654_321), computer.ReadPort(ports[i]));
        }
        Assert.Equal((100, 77, 0, 0), (computer.ReadPort(Rows), computer.ReadPort(Value), computer.ReadPort(Control), computer.ReadPort(Found)));
        computer.Reset();
        Assert.All(ports, (int port) => Assert.Equal(0, computer.ReadPort(port)));
        Assert.Equal((1, 0, 0), (computer.ReadPort(Rows), computer.ReadPort(Value), computer.ReadPort(Control)));
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(-4, 5)]
    [InlineData(5, 0)]
    [InlineData(5, -1)]
    public void Nothing_to_move_is_refused(int count, int rows)
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(Count, count);
        computer.WritePort(Rows, rows);
        computer.WritePort(Control, Up);
        Assert.Equal(-1, computer.ReadPort(Control));
        Assert.False(computer.Dma.IsBusy);
        computer.WritePort(Rows, 1);
        computer.WritePort(Count, 1);
        computer.WritePort(Control, 3);
        Assert.Equal(-1, computer.ReadPort(Control));
        Run(computer, Up);
        Assert.Equal(0, computer.ReadPort(Control));
    }

    [Fact]
    public void Writes_during_a_transfer_are_ignored()
    {
        Computer computer = Prepared(1);
        Set(computer, From, To, 200);
        computer.WritePort(Control, Up);
        foreach (int port in new[] { Source, Destination, Count, Rows, Value, SourceStep, DestinationStep, Control })
        {
            computer.WritePort(port, -1);
        }
        Finish(computer);
        Assert.Equal(computer.Memory.Ram.AsSpan(MemorySystem.RamMax + From, 200), computer.Memory.Ram.AsSpan(MemorySystem.RamMax + To, 200));
        Assert.Equal((From + 200, To + 200, 200, 1), (computer.ReadPort(Source), computer.ReadPort(Destination), computer.ReadPort(Count), computer.ReadPort(Rows)));
    }

    /// <summary>All lengths, all alignments, both directions, with source and destination that overlap in every way.</summary>
    [Fact]
    public void Copies_like_memmove()
    {
        int seed = 0;
        foreach (int count in Enumerable.Range(1, 12).Concat([80, 81, 82, 83, 163, 244, 1000]))
        {
            foreach (int distance in new[] { -400, -7, -3, -2, -1, 0, 1, 2, 3, 4, 8, 400 })
            {
                Computer computer = Prepared(++seed);
                int from = From + (seed % 3);
                short[] expected = [.. computer.Memory.Ram];
                Array.Copy(expected, MemorySystem.RamMax + from, expected, MemorySystem.RamMax + from + distance, count);
                bool down = distance > 0;
                Set(computer, down ? from + count : from, (down ? from + count : from) + distance, count);
                Run(computer, down ? Down : Up);
                Assert.True(expected.AsSpan().SequenceEqual(computer.Memory.Ram), $"{count} trytes by {distance}");
            }
        }
    }

    [Theory]
    [InlineData(Up, 7, 5)]
    [InlineData(Down, 7, 5)]
    [InlineData(Up, 80, 40)]
    [InlineData(Down, 1, 100)]
    [InlineData(Up, 82, 1)]
    public void Copies_rectangles(int control, int width, int rows)
    {
        Computer computer = Prepared(9);
        short[] expected = [.. computer.Memory.Ram];
        const int pitch = 90;
        const int otherPitch = 111;
        for (int row = 0; row < rows; row++)
        {
            Array.Copy(expected, MemorySystem.RamMax + From + (row * pitch), expected, MemorySystem.RamMax + To + (row * otherPitch), width);
        }
        int last = control > 0 ? 0 : 1;
        Set(computer, From + (last * (((rows - 1) * pitch) + width)), To + (last * (((rows - 1) * otherPitch) + width)), width);
        computer.WritePort(Rows, rows);
        computer.WritePort(SourceStep, control * (pitch - width));
        computer.WritePort(DestinationStep, control * (otherPitch - width));
        Run(computer, control);
        Assert.True(expected.AsSpan().SequenceEqual(computer.Memory.Ram));
        Assert.Equal(1, computer.ReadPort(Rows));
    }

    [Theory]
    [InlineData(4, 1, 1)]
    [InlineData(4, 50, 3)]
    [InlineData(2, 50, 3)]
    [InlineData(4, 300, 1)]
    public void Fills(int control, int width, int rows)
    {
        Computer computer = Prepared(10);
        short[] expected = [.. computer.Memory.Ram];
        for (int row = 0; row < rows; row++)
        {
            Array.Fill(expected, (short)-4321, MemorySystem.RamMax + To + (400 * row), width);
        }
        bool down = control == 2;
        Set(computer, 0, To + (down ? (400 * (rows - 1)) + width : 0), width);
        computer.WritePort(Rows, rows);
        computer.WritePort(DestinationStep, down ? width - 400 : 400 - width);
        computer.WritePort(Value, -4321);
        Run(computer, control);
        Assert.True(expected.AsSpan().SequenceEqual(computer.Memory.Ram));
    }

    [Fact]
    public void A_copy_upwards_repeats_a_pattern()
    {
        Computer computer = Prepared(11);
        computer.Memory.WriteBlock(To, [1, 2, 3, 4, 5, 6, 7]);
        Set(computer, To, To + 7, 93);
        Run(computer, Up);
        Assert.All(Enumerable.Range(0, 100), (int i) => Assert.Equal((i % 7) + 1, computer.Memory.ReadTryte(To + i)));
    }

    [Fact]
    public void Reads_ROM_and_video_memory_and_writes_only_where_memory_keeps_it()
    {
        Computer computer = Prepared(12);
        for (int i = 0; i < MemorySystem.RomSize; i++)
        {
            computer.Memory.Rom[i] = (short)(i % 9000);
        }
        short[] rom = [.. computer.Memory.Rom];
        Set(computer, MemorySystem.RomCentre - 40, MemorySystem.VramCentre + 100, 81);
        Run(computer, Up);
        Assert.Equal(rom.AsSpan(9841 - 40, 81), computer.Memory.Vram.AsSpan(88573 + 100, 81));
        Set(computer, From, MemorySystem.RomCentre, 81);
        Run(computer, Up);
        Assert.Equal(rom, computer.Memory.Rom);
        // The last tryte of RAM and two that do not exist.
        int last = MemorySystem.RamMax;
        Set(computer, last, To, 3);
        Run(computer, Up);
        Assert.Equal((computer.Memory.ReadTryte(last), 0, 0), (computer.Memory.ReadTryte(To), computer.Memory.ReadTryte(To + 1), computer.Memory.ReadTryte(To + 2)));
    }

    /// <summary>Every length and every place, and a look at what stands behind the block and before it: that must not count.</summary>
    [Theory]
    [InlineData(FindEqual, 0)]
    [InlineData(FindEqual, 4321)]
    [InlineData(FindOther, 0)]
    [InlineData(FindOther, -9841)]
    public void Searches_for_the_first_tryte_that_is_or_is_not_the_value(int control, int value)
    {
        foreach (int count in Enumerable.Range(1, 10).Concat([80, 81, 82, 83, 163, 400]))
        {
            foreach (int place in Enumerable.Range(0, Math.Min(count, 7)).Concat([count / 2, count - 2, count - 1, count]).Where((int p) => p >= 0).Distinct())
            {
                Computer computer = Prepared(20);
                int other = value + 1;
                (int usual, int wanted) = control == FindEqual ? (other, value) : (value, other);
                computer.Memory.WriteBlock(From - 5, [.. Enumerable.Repeat((short)wanted, count + 10)]);
                computer.Memory.WriteBlock(From, [.. Enumerable.Repeat((short)usual, count)]);
                if (place < count)
                {
                    computer.Memory.WriteTryte(From + place, wanted);
                    computer.Memory.WriteTryte(From + count - 1, wanted);
                }
                short[] before = [.. computer.Memory.Ram];
                Set(computer, From, To, count);
                computer.WritePort(Value, value);
                int flushes = computer.CacheFlushes;
                Run(computer, control);
                string at = $"{count} trytes, place {place}";
                int found = computer.ReadPort(Found);
                Assert.True(place < count ? found is >= 1 and <= 3 : found == 0, $"{at}: FOUND is {found}");
                Assert.True(From + place == computer.ReadPort(Source) - found, at);
                Assert.Equal((To, count, 1, value), (computer.ReadPort(Destination), computer.ReadPort(Count), computer.ReadPort(Rows), computer.ReadPort(Value)));
                Assert.Equal(flushes, computer.CacheFlushes);
                Array.Clear(before, MemorySystem.RamMax + 1000, 100);
                Assert.True(before.AsSpan().SequenceEqual(computer.Memory.Ram), at);
            }
        }
    }

    [Theory]
    [InlineData(Compare)]
    [InlineData(CompareEqual)]
    public void Compares_two_blocks(int control)
    {
        foreach (int count in Enumerable.Range(1, 10).Concat([80, 81, 82, 83, 163, 400]))
        {
            foreach (int place in Enumerable.Range(0, Math.Min(count, 7)).Concat([count / 2, count - 1, count]).Distinct())
            {
                Computer computer = Prepared(21 + count);
                short[] block = new short[count + 10];
                computer.Memory.ReadBlock(From - 5, block);
                bool equal = control == CompareEqual;
                short[] second = [.. block.Select((short t, int i) => i - 5 == place || (i - 5 > place && i % 2 == 0) || i is < 5 || i >= count + 5 ? equal ? t : Next(t) : equal ? Next(t) : t)];
                computer.Memory.WriteBlock(To - 5, second);
                Set(computer, From, To, count);
                int flushes = computer.CacheFlushes;
                Run(computer, control);
                int found = computer.ReadPort(Found);
                string at = $"{count} trytes, place {place}";
                Assert.True(place < count ? found is >= 1 and <= 3 : found == 0, $"{at}: FOUND is {found}");
                Assert.True((From + place, To + place) == (computer.ReadPort(Source) - found, computer.ReadPort(Destination) - found), at);
                Assert.Equal(flushes, computer.CacheFlushes);
            }
        }
    }

    [Fact]
    public void Nothing_can_be_looked_for_downwards_and_every_order_clears_FOUND()
    {
        Computer computer = Prepared(22);
        Set(computer, From, From, 5);
        Run(computer, CompareEqual);
        Assert.Equal((2, From + 2), (computer.ReadPort(Found), computer.ReadPort(Source)));
        foreach (int control in new[] { -1 + 9, -1 - 9, -1 + 3 + 9, -1 + 3 - 9 })
        {
            computer.WritePort(Control, control);
            Assert.Equal((-1, false, From + 2), (computer.ReadPort(Control), computer.Dma.IsBusy, computer.ReadPort(Source)));
        }
        Run(computer, CompareEqual);
        Assert.NotEqual(0, computer.ReadPort(Found));
        Run(computer, Up);
        Assert.Equal(0, computer.ReadPort(Found));
    }

    /// <summary>ROWS says in which row it was: that one counts among those that are left.</summary>
    [Fact]
    public void A_search_in_a_rectangle_leaves_the_number_of_rows()
    {
        Computer computer = Prepared(23);
        computer.Memory.WriteBlock(From, new short[1000]);
        computer.Memory.WriteTryte(From + 60, 5);                 // between two rows
        computer.Memory.WriteTryte(From + (3 * 100) + 49, 5);
        Set(computer, From, To, 50);
        computer.WritePort(Rows, 8);
        computer.WritePort(SourceStep, 50);
        computer.WritePort(Value, 5);
        Run(computer, FindEqual);
        Assert.Equal((5, From + 349), (computer.ReadPort(Rows), computer.ReadPort(Source) - computer.ReadPort(Found)));
        // The next order begins from the start again, whatever the last one was doing when it ended.
        Set(computer, From + 349, To, 4);
        computer.WritePort(Rows, 1);
        Run(computer, Up);
        Assert.Equal((5, 0, 0, 0), (computer.Memory.ReadTryte(To), computer.Memory.ReadTryte(To + 1), computer.Memory.ReadTryte(To + 2), computer.Memory.ReadTryte(To + 3)));
    }

    [Theory]
    [InlineData(FindEqual, 500, 2)]
    [InlineData(FindEqual, 82, 0)]
    [InlineData(Compare, 500, 2)]
    [InlineData(Compare, 82, 8)]
    public void Looking_takes_as_long_as_moving(int control, int count, int waits)
    {
        Computer computer = Prepared(24, cfg: 0, waits);
        computer.Memory.WriteBlock(From, new short[count]);
        computer.Memory.WriteBlock(To, new short[count]);
        Set(computer, From, To, count);
        computer.WritePort(Value, 1);
        FastEngine engine = Program(computer, control);
        engine.Run(10_000_000);
        Assert.Equal(0, computer.ReadPort(Found));
        AssertAway(engine, count, moveTakes: (control == Compare ? 2L : 1L) * (1 + waits));
    }

    /// <summary>
    /// For how long the processor had to do without the bus. With the pipeline and the caches off it needs it for every instruction, so it waits for nearly
    /// all of that time. (Until 2026-12-31 for all of it and one cycle more, because the bus was lent only between two instructions. Now the one that has
    /// been fetched goes on through the four stages that need no bus.) To the cycle this is compared with the gates in BlockMoverTests.
    /// </summary>
    private static void AssertAway(FastEngine engine, int count, long moveTakes)
    {
        int moves = (count + 2) / 3;
        int bursts = (moves + 26) / 27;
        long away = bursts + (moves * moveTakes);
        Assert.InRange(engine.Statistics.CyclesByCause()[(int)CycleCause.Lent], away - (4 * bursts), away);
    }

    /// <summary>The table of docs/spec/02-machine.md, for a program that only asks STATUS, with the pipeline off so that nothing overlaps.</summary>
    [Theory]
    [InlineData(1, 2)]
    [InlineData(81, 2)]
    [InlineData(82, 2)]
    [InlineData(500, 0)]
    [InlineData(500, 8)]
    public void The_bus_is_away_as_long_as_the_specification_says(int count, int waits)
    {
        Computer computer = Prepared(13, cfg: 0, waits);
        Set(computer, From, To, count);
        FastEngine engine = Program(computer, Up);
        engine.Run(10_000_000);
        AssertAway(engine, count, moveTakes: 2L * (1 + waits));
        Assert.Equal(engine.Statistics.Cycles, engine.Statistics.CyclesByCause().Sum());
    }

    [Theory]
    [InlineData(2, 217)]
    [InlineData(8, 541)]
    public void No_burst_is_longer_than_the_specification_says(int waits, int limit)
    {
        Computer computer = Prepared(14, cfg: Computer.AllFeatures, waits);
        Set(computer, From, To, 3);
        computer.WritePort(Rows, 100);
        computer.WritePort(Control, Up);
        computer.Advance(1);
        long longest = 0;
        while (computer.Dma.IsBusy)
        {
            long length = 1 + computer.Dma.Grant();
            longest = Math.Max(longest, length);
            computer.Advance(length - 1);
            Assert.False(computer.Dma.Owns);
            computer.Advance(26);
            Assert.True(!computer.Dma.IsBusy || computer.CyclesUntilHold == 1);
            computer.Advance(1);
        }
        Assert.Equal(limit, longest);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(31)]
    public void The_caches_do_not_keep_old_data(int features)
    {
        Computer computer = Asm.NewComputer(T3.FromPlanes((uint)features, 0));
        computer.Cpu.Cfg = computer.Switches;
        Asm a = new Asm(computer.Memory, 1000);
        // Reads the word, copies another over it, and reads it again. Then does the same with an instruction.
        a.L(Op.Mov, Asm.X, 0, To).R(Op.Ld, Asm.B, Asm.X);
        a.L(Op.Mov, Asm.A, 0, From).I(Op.Out, Asm.A, 0, Source).L(Op.Mov, Asm.A, 0, To).I(Op.Out, Asm.A, 0, Destination);
        a.I(Op.Mov, Asm.A, 0, 2).I(Op.Out, Asm.A, 0, Count).I(Op.Mov, Asm.A, 0, 1).I(Op.Out, Asm.A, 0, Control);
        int wait = a.Here;
        a.I(Op.In, Asm.A, 0, Control).I(Op.Cmp, Asm.A, Asm.A, 0).Jump(Op.Jmp, Cond.NE, wait);
        a.R(Op.Ld, Asm.C, Asm.X).R(Op.Sei, 0, -1).R(Op.Hlt);
        computer.Memory.WriteWord(From, 123_456);
        computer.Memory.WriteWord(To, -777);
        FastEngine engine = new FastEngine(computer);
        Assert.Equal(StopReason.Halted, engine.Run(100_000));
        Assert.Equal((-777, 123_456), (computer.Cpu.Registers[Asm.B + 4], computer.Cpu.Registers[Asm.C + 4]));
    }

    [Fact]
    public void A_transfer_goes_on_while_the_processor_sleeps_with_interrupts_off()
    {
        Computer computer = Prepared(15);
        Set(computer, From, To, 1000);
        new Asm(computer.Memory, 1000).I(Op.Mov, Asm.A, 0, Up).I(Op.Out, Asm.A, 0, Control).R(Op.Sei, 0, -1).R(Op.Hlt);
        FastEngine engine = new FastEngine(computer);
        Assert.Equal(StopReason.Halted, engine.Run(100_000));
        Assert.Equal(0, computer.ReadPort(Control));
        Assert.Equal(computer.Memory.Ram.AsSpan(MemorySystem.RamMax + From, 1000), computer.Memory.Ram.AsSpan(MemorySystem.RamMax + To, 1000));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Every_step_is_an_instruction_and_can_be_taken_back(bool exact)
    {
        Computer computer = Prepared(16, Computer.AllFeatures);
        Set(computer, From, From + 5, 400);
        FastEngine engine = Program(computer, Up);
        short[] program = [.. computer.Memory.Ram];
        engine.ExactTiming = exact;
        engine.Recording = true;
        List<(int Pc, long Cycles, DmaState State)> path = [];
        while (true)
        {
            path.Add((computer.Cpu.Pc, computer.Cpu.Cycles, computer.Dma.State));
            long count = computer.Cpu.Instructions;
            if (engine.Step() == StopReason.Halted)
            {
                break;
            }
            Assert.Equal(count + 1, computer.Cpu.Instructions);
        }
        short[] after = [.. computer.Memory.Ram];
        Assert.False(after.AsSpan().SequenceEqual(program));
        for (int back = path.Count / 2; back >= 0; back -= Math.Max(1, path.Count / 4))
        {
            while (engine.RecordedSteps > back)
            {
                Assert.True(engine.StepBack());
            }
            Assert.Equal(path[back].Pc, computer.Cpu.Pc);
            // A burst that came first in a step belongs to the step before it, so going back may end right behind that burst.
            Assert.InRange(computer.Cpu.Cycles - path[back].Cycles, 0, 230);
            Assert.True(computer.Cpu.Cycles > path[back].Cycles || path[back].State == computer.Dma.State);
            Assert.True(back > 0 || computer.Memory.Ram.AsSpan().SequenceEqual(program));
            Assert.Equal(StopReason.Halted, engine.Run(1_000_000));
            Assert.True(computer.Memory.Ram.AsSpan().SequenceEqual(after), $"again from step {back}");
            back = Math.Min(back, engine.RecordedSteps);
        }
    }

    /// <summary>A loan belongs to its time. After a reset, when the clock begins at 0 again, nobody may wait for its end.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(Computer.AllFeatures)]
    public void After_a_reset_nobody_waits_for_a_loan_from_before(int cfg)
    {
        Computer computer = Prepared(16, cfg);
        computer.Cpu.Cycles = 3_000_000_000;
        Set(computer, From, To, 400);
        FastEngine engine = Program(computer, Up);
        Assert.Equal(StopReason.Halted, engine.Run(1_000_000));
        long[] cycles = new long[2];
        for (int i = 0; i < 2; i++)
        {
            computer.Reset();
            computer.Cpu.Cfg = cfg;
            computer.Cpu.Pc = 1000;
            Set(computer, From, To, 400);
            Assert.Equal(StopReason.Halted, (i == 0 ? engine : new FastEngine(computer)).Run(1_000_000));
            cycles[i] = computer.Cpu.Cycles;
        }
        Assert.InRange(cycles[0], 1, 5000);
        Assert.InRange(cycles[0] - cycles[1], -50, 50);
    }

    /// <summary>The same for steps back: forward again nobody waits for the end of a loan that has not happened yet.</summary>
    [Fact]
    public void Steps_back_over_a_transfer_take_its_loans_with_them()
    {
        Computer computer = Prepared(16, Computer.AllFeatures);
        Set(computer, From, To, 400);
        Asm a = new Asm(computer.Memory, 1000);
        for (int i = 0; i < 300; i++)
        {
            a.L(Op.Sta, Asm.B, 0, 15_000);
        }
        a.I(Op.Mov, Asm.A, 0, Up).I(Op.Out, Asm.A, 0, Control);
        int wait = a.Here;
        a.I(Op.In, Asm.A, 0, Control).I(Op.Cmp, Asm.A, Asm.A, 0).Jump(Op.Jmp, Cond.NE, wait).R(Op.Sei, 0, -1).R(Op.Hlt);
        FastEngine engine = new FastEngine(computer) { Recording = true };
        while (engine.Step() != StopReason.Halted)
        {
        }
        long first = computer.Cpu.Cycles;
        while (engine.RecordedSteps > 10)
        {
            Assert.True(engine.StepBack());
        }
        long back = computer.Cpu.Cycles;
        engine.Step();
        engine.Step();
        Assert.InRange(computer.Cpu.Cycles - back, 1, 50);
        while (engine.Step() != StopReason.Halted)
        {
        }
        // The caches are not taken back, so the code is there already and it can only be quicker.
        Assert.InRange(computer.Cpu.Cycles - first, -1000, 50);
    }

    /// <summary>What the timing model has seen when it looked ahead the last time is old when the pipeline has been switched off since.</summary>
    [Fact]
    public async Task A_port_access_ends_when_the_pipeline_was_switched_off_during_a_transfer()
    {
        await Task.Run(() =>
        {
            for (int pause = 0; pause < 60; pause++)
            {
                Computer computer = Prepared(16, Computer.AllFeatures, waits: 4);
                Set(computer, From, To, 2000);
                Asm a = new Asm(computer.Memory, 1000);
                a.I(Op.Mov, Asm.A, 0, Up).I(Op.Out, Asm.A, 0, Control);
                for (int i = 0; i < pause; i++)
                {
                    a.R(Op.Nop);
                }
                a.R(Op.Mfs, Asm.B, (int)SpecialReg.Cyc).R(Op.Sei, 0, -1).R(Op.Mfs, Asm.B, (int)SpecialReg.Cyc).I(Op.Mov, Asm.A, 0, 0).R(Op.Mts, Asm.A, (int)SpecialReg.Cfg);
                for (int i = 0; i < 60; i++)
                {
                    a.I(Op.Out, Asm.A, 0, 42);
                }
                a.R(Op.Hlt);
                new FastEngine(computer).Run(100_000);
                Assert.True(computer.Cpu.Halted);
            }
        }).WaitAsync(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public void A_search_can_be_taken_back_and_saved_half_way()
    {
        Computer computer = Prepared(25, Computer.AllFeatures);
        computer.Memory.WriteBlock(From, new short[900]);
        computer.Memory.WriteTryte(From + 700, 9);
        Set(computer, From, To, 900);
        computer.WritePort(Value, 9);
        FastEngine engine = Program(computer, FindEqual);
        engine.Recording = true;
        for (int i = 0; i < 6; i++)
        {
            engine.Run(20);
        }
        Assert.True(computer.Dma.IsBusy);
        Computer loaded = Asm.NewComputer();
        Snapshot.Restore(loaded, Snapshot.Save(computer));
        Assert.Equal(computer.Dma.State, loaded.Dma.State);
        for (int round = 0; round < 2; round++)
        {
            Assert.Equal(StopReason.Halted, engine.Run(1_000_000));
            Assert.Equal(From + 700, computer.ReadPort(Source) - computer.ReadPort(Found));
            while (round == 0 && engine.RecordedSteps > 10)
            {
                Assert.True(engine.StepBack());
            }
            Assert.True(round == 1 || (computer.Dma.IsBusy && computer.ReadPort(Found) == 0));
        }
        Assert.Equal(StopReason.Halted, new FastEngine(loaded).Run(1_000_000));
        Assert.Equal(From + 700, loaded.ReadPort(Source) - loaded.ReadPort(Found));
    }

    /// <summary>Version 6 knew a block mover that could not look for anything.</summary>
    [Fact]
    public void A_snapshot_of_a_chip_that_only_moves_goes_on()
    {
        Computer computer = Prepared(26, Computer.AllFeatures);
        Set(computer, From, To, 1000);
        Program(computer, Up).Run(97);
        Assert.True(computer.Dma.IsBusy);
        byte[] now = Snapshot.Save(computer);
        byte[] data = OldSnapshots.Version10(now);
        int memory = data.Length - (2 * (MemorySystem.RamSize + MemorySystem.RomSize + MemorySystem.VramSize));
        Computer loaded = Asm.NewComputer();
        Snapshot.Restore(loaded, Pack(GuardTests.WithoutTurn([.. data.AsSpan(0, memory - 2 - ClockDevice.SavedBytes), .. data.AsSpan(memory)]), 6));
        Assert.Equal(computer.Dma.State, loaded.Dma.State);
        Assert.Equal(StopReason.Halted, new FastEngine(loaded).Run(1_000_000));
        Assert.Equal(loaded.Memory.Ram.AsSpan(MemorySystem.RamMax + From, 1000), loaded.Memory.Ram.AsSpan(MemorySystem.RamMax + To, 1000));
    }

    [Fact]
    public void A_snapshot_in_the_middle_of_a_transfer_goes_on()
    {
        Computer computer = Prepared(17, Computer.AllFeatures);
        Set(computer, From, To, 1000);
        FastEngine engine = Program(computer, Up);
        for (int i = 0; i < 12; i++)
        {
            engine.Run(97);
            Computer loaded = Asm.NewComputer();
            Snapshot.Restore(loaded, Snapshot.Save(computer));
            Assert.Equal(computer.Dma.State, loaded.Dma.State);
            Assert.True(loaded.Dma.IsBusy);
            Assert.Equal(StopReason.Halted, new FastEngine(loaded).Run(1_000_000));
            Assert.Equal(loaded.Memory.Ram.AsSpan(MemorySystem.RamMax + From, 1000), loaded.Memory.Ram.AsSpan(MemorySystem.RamMax + To, 1000));
        }
    }

    [Fact]
    public void A_snapshot_from_before_gives_a_chip_as_after_a_reset()
    {
        Computer old = Asm.NewComputer();
        old.Memory.Ram[12345] = 42;
        old.WritePort(119, 55);
        byte[] now = Snapshot.Save(old);
        byte[] data = OldSnapshots.Version10(now);
        int memory = data.Length - (2 * (MemorySystem.RamSize + MemorySystem.RomSize + MemorySystem.VramSize));
        byte[] before = GuardTests.WithoutTurn([.. data.AsSpan(0, memory - DmaDevice.SavedBytes - ClockDevice.SavedBytes), .. data.AsSpan(memory)]);
        Computer computer = Prepared(18);
        Set(computer, From, To, 100);
        computer.WritePort(Control, Up);
        Snapshot.Restore(computer, Pack(before, 5));
        Assert.Equal((42, 55), (computer.Memory.Ram[12345], computer.ReadPort(119)));
        Assert.Equal(new DmaState(), computer.Dma.State);
    }

    /// <summary>The timer interrupts in every few cycles; no interrupt may wait for more than one burst, and none may disturb the transfer.</summary>
    [Fact]
    public void Interrupts_get_their_turn_between_two_bursts()
    {
        Computer computer = Prepared(19, Computer.AllFeatures);
        Set(computer, From, To, 2000);
        computer.WritePort(19, 331);
        computer.WritePort(10, 1);
        Asm handler = new Asm(computer.Memory, -729_000 - 90);
        handler.R(Op.Stm, Asm.A, Asm.SP).I(Op.In, Asm.A, 0, 18).R(Op.Sttp, Asm.A, Asm.E).I(Op.Mov, Asm.A, 0, 1).I(Op.Out, Asm.A, 0, 9).R(Op.Ldp, Asm.A, Asm.SP).R(Op.Reti);
        FastEngine engine = Program(computer, Up, prepare: (Asm a) => a.L(Op.Mov, Asm.E, 0, Results).I(Op.Mov, Asm.A, 0, 1).I(Op.Out, Asm.A, 0, 20).R(Op.Sei, 0, 1));
        Assert.Equal(StopReason.Halted, engine.Run(1_000_000));
        Assert.Equal(computer.Memory.Ram.AsSpan(MemorySystem.RamMax + From, 2000), computer.Memory.Ram.AsSpan(MemorySystem.RamMax + To, 2000));
        int[] waited = Enumerable.Range(Results, 100).Select((int at) => computer.Memory.ReadTryte(at)).TakeWhile((int left) => left > 0).Select((int left) => 331 - left).ToArray();
        Assert.True(waited.Length >= 10, $"{waited.Length} interrupts");
        Assert.True(waited.Max() is > 100 and < 164 + 60, $"the longest wait was {waited.Max()} cycles");
    }

    /// <summary>The file around the data of a snapshot, as an older version wrote it.</summary>
    internal static byte[] Pack(byte[] data, int version)
    {
        byte[] packed = new byte[BrotliEncoder.GetMaxCompressedLength(data.Length)];
        Assert.True(BrotliEncoder.TryCompress(data, packed, out int size));
        return [.. "TSNP"u8, .. BitConverter.GetBytes(version), .. BitConverter.GetBytes(data.Length), 0, 0, 0, 0, .. SHA256.HashData(data).AsSpan(0, 16), .. packed.AsSpan(0, size)];
    }

    private static short Next(short tryte)
    {
        return (short)(tryte == T3.TryteMax ? 0 : tryte + 1);
    }

    private static Computer Prepared(int seed, int cfg = Computer.AllFeatures, int waits = 2)
    {
        Computer computer = Asm.NewComputer(cfg, waits);
        computer.Cpu.Cfg = cfg;
        Random random = new Random(seed);
        for (int i = 4000; i < 16_000; i++)
        {
            computer.Memory.Ram[MemorySystem.RamMax + i] = (short)random.Next(-T3.TryteMax, T3.TryteMax + 1);
        }
        return computer;
    }

    private static void Set(Computer computer, int source, int destination, int count)
    {
        computer.WritePort(Source, source);
        computer.WritePort(Destination, destination);
        computer.WritePort(Count, count);
    }

    /// <summary>Starts a transfer, waits until STATUS says that it is over, and halts.</summary>
    private static FastEngine Program(Computer computer, int control, Action<Asm>? prepare = null)
    {
        Asm a = new Asm(computer.Memory, 1000);
        prepare?.Invoke(a);
        a.I(Op.Mov, Asm.A, 0, control).I(Op.Out, Asm.A, 0, Control);
        int wait = a.Here;
        a.I(Op.In, Asm.A, 0, Control).I(Op.Cmp, Asm.A, Asm.A, 0).Jump(Op.Jmp, Cond.NE, wait).R(Op.Sei, 0, -1).R(Op.Hlt);
        return new FastEngine(computer);
    }

    private static void Run(Computer computer, int control)
    {
        computer.Cpu.Pc = 1000;
        computer.Cpu.Halted = false;
        Assert.Equal(StopReason.Halted, Program(computer, control).Run(10_000_000));
        Assert.Equal(0, computer.ReadPort(Control));
        computer.Memory.WriteBlock(1000, new short[100]);
    }

    /// <summary>Lets a transfer that has begun come to its end while the processor sleeps.</summary>
    private static void Finish(Computer computer)
    {
        computer.Cpu.Halted = true;
        Assert.Equal(StopReason.Halted, new FastEngine(computer).Run(1_000_000));
    }
}
