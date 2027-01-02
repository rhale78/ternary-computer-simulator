using System.IO.Compression;
using System.Security.Cryptography;
using TernarySim.Core;

namespace TernarySim.Machine.Tests;

/// <summary>The network controller as docs/spec/02-machine.md describes it, k=12.</summary>
public sealed class NetworkPortTests
{
    private const int Control = 106;
    private const int Station = 107;
    private const int Command = 108;
    private const int Address = 109;
    private const int Length = 110;
    private const int Status = 111;
    private const int Errors = 112;
    private const int Buffer = 5000;

    /// <summary>The bit of line 6 as a program writes it.</summary>
    private const int LineTrit = 729;

    [Fact]
    public void After_a_reset_nothing_waits_and_nothing_is_sent()
    {
        Computer computer = Asm.NewComputer();
        Assert.Equal(0, computer.ReadPort(Station));
        Assert.Equal(9, computer.ReadPort(Status));
        Assert.Equal(0, computer.ReadPort(Length));
        Assert.Equal(0, computer.ReadPort(Errors));
        Assert.Equal(0, computer.ReadPort(Control));
        Assert.Equal(long.MaxValue, computer.Network.CyclesUntilEvent);
        Assert.True(computer.Network.IsAtRest);
    }

    [Fact]
    public void A_frame_goes_from_the_memory_of_one_machine_into_that_of_another()
    {
        Computer left = Plugged(1);
        Computer right = Plugged(2);
        short[] text = [2, 0, 100, -100, 9841, -9841, 0];
        Send(left, text);
        Assert.Equal(-9, left.ReadPort(Status));
        left.Advance((9 * 8) - 1);
        Assert.Equal(-9, left.ReadPort(Status));
        left.Advance(1);
        Assert.Equal(9, left.ReadPort(Status));
        left.Advance(1);
        Assert.True(left.Network.Cable.TryTakeSent(out short[]? frame));
        // The chip has put its own station in and the check behind.
        Assert.Equal([2, 1, 100, -100, 9841, -9841, 0], frame![..7]);
        Assert.Equal(NetworkPort.CheckOf(frame.AsSpan(0, 7)), frame[7]);
        Assert.True(right.Network.Cable.Receive(frame));
        right.Advance((9 * 8) + 4);
        Assert.Equal(10, right.ReadPort(Status));
        Assert.Equal(8, right.ReadPort(Length));
        int flushes = right.CacheFlushes;
        List<int> sizes = [];
        right.Memory.ChangedByChip += (int _, int size) => sizes.Add(size);
        Assert.Equal(frame, Fetch(right));
        // One for each transaction. 2026-12-31: each of them emptied the caches, now they only drop these trytes.
        Assert.Equal((3, 8, flushes), (sizes.Count, sizes.Sum(), right.CacheFlushes));
        Assert.Equal(9, right.ReadPort(Status));
        Assert.Equal(0, right.ReadPort(Length));
    }

    [Fact]
    public void Only_its_own_frames_and_those_for_everybody_get_in()
    {
        Computer computer = Plugged(3);
        foreach (int to in new[] { 1, 3, 2, 0, 4, -3, 3 + 27, 3 - 6561, 3 })
        {
            computer.Network.Cable.Receive(Checked([(short)to, 1, 7]));
            computer.Advance(100);
        }
        Assert.Equal([3, 0, 3], Enumerable.Range(0, 3).Select((int _) => (int)Fetch(computer)[0]));
        Assert.Equal(0, computer.ReadPort(Errors));
    }

    /// <summary>One wrong trit, two wrong trits anywhere, and any damage within nine neighbouring trits are always found.</summary>
    [Fact]
    public void Damage_is_noticed()
    {
        Random random = new Random(5);
        for (int i = 0; i < 1500; i++)
        {
            Computer computer = Plugged(1);
            short[] frame = Checked([1, .. Enumerable.Range(0, random.Next(1, 40)).Select((int _) => (short)random.Next(-9841, 9842))]);
            int trits = 9 * frame.Length;
            // The address itself is left alone: a frame for somebody else is none of our business, right or wrong.
            int count = (i % 3) + 1;
            int first = random.Next(9, count == 3 ? trits - 8 : trits);
            for (int n = 0; n < count; n++)
            {
                int place = n == 0 ? first : count == 2 ? 9 + ((first - 9 + random.Next(1, trits - 9)) % (trits - 9)) : first + (4 * n);
                Turn(frame, place, 1);
            }
            computer.Network.Cable.Receive(frame);
            computer.Advance(trits + 20);
            Assert.Equal((9, 1), (computer.ReadPort(Status), computer.ReadPort(Errors)));
        }
    }

    [Fact]
    public void A_dead_wire_is_not_a_frame()
    {
        Computer computer = Plugged(1);
        computer.Network.Cable.Receive(new short[12]);
        computer.Advance(200);
        Assert.Equal((9, 1), (computer.ReadPort(Status), computer.ReadPort(Errors)));
    }

    [Fact]
    public void Three_frames_wait_and_the_others_are_counted()
    {
        Computer computer = Plugged(1);
        for (short i = 0; i < 20; i++)
        {
            computer.Network.Cable.Receive(Checked([1, 2, i]));
        }
        computer.Advance(10_000);
        Assert.Equal(9 + 3, computer.ReadPort(Status));
        Assert.Equal([0, 1, 2], Enumerable.Range(0, 3).Select((int _) => (int)Fetch(computer)[2]));
        Assert.Equal(27 * NetworkPort.MaxErrors, computer.ReadPort(Errors));
        Assert.Equal(0, computer.ReadPort(Errors));
        // Nothing waits: asking for a frame changes neither memory nor chip.
        computer.Memory.WriteTryte(Buffer, 77);
        computer.WritePort(Address, Buffer);
        computer.WritePort(Command, -1);
        Assert.Equal(77, computer.Memory.ReadTryte(Buffer));
    }

    [Fact]
    public void While_it_sends_length_and_a_second_order_are_refused()
    {
        Computer computer = Plugged(1);
        Send(computer, [2, 0, 5]);
        computer.Advance(10);
        computer.WritePort(Length, 7);
        computer.WritePort(Command, 1);
        // The program may use its buffer again at once.
        computer.Memory.WriteTryte(Buffer + 2, 6);
        computer.Advance(200);
        Assert.True(computer.Network.Cable.TryTakeSent(out short[]? frame));
        Assert.Equal(Checked([2, 1, 5]), frame);
        Assert.False(computer.Network.Cable.TryTakeSent(out _));
        // The order in the very last cycle still finds the sender at work, as in the circuit.
        Send(computer, [2, 0, 5]);
        computer.Advance(4 * 9);
        computer.WritePort(Command, 1);
        Assert.Equal(9, computer.ReadPort(Status));
        Assert.False(computer.IsMasterBusy);
        computer.Advance(1);
        Order(computer, 1);
        Assert.Equal(-9, computer.ReadPort(Status));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-5, 0)]
    [InlineData(1, 1)]
    [InlineData(363, 1)]
    [InlineData(364, 0)]
    [InlineData(729, 0)]
    public void The_length_goes_from_1_to_363(int length, int frames)
    {
        Computer computer = Plugged(1);
        computer.WritePort(Address, Buffer);
        computer.WritePort(Length, length);
        Order(computer, 1);
        computer.Advance(9000);
        Assert.Equal(9, computer.ReadPort(Status));
        Assert.Equal(frames, computer.Network.Cable.Sent);
    }

    [Fact]
    public void The_longest_frame_arrives()
    {
        Computer computer = Plugged(1);
        short[] frame = Checked([.. Enumerable.Range(0, NetworkPort.MaxFrame).Select((int i) => (short)(i == 0 ? 0 : (i * 37) - 5000))]);
        Assert.True(computer.Network.Cable.Receive(frame));
        computer.Advance((9 * 364) + 4);
        Assert.Equal(364, computer.ReadPort(Length));
        Assert.Equal(frame, Fetch(computer));
        Assert.False(computer.Network.Cable.Receive(new short[365]));
        Assert.False(computer.Network.Cable.Receive([]));
    }

    [Fact]
    public void The_interrupt_line_is_held_while_a_frame_waits_or_the_sender_rests()
    {
        Computer computer = Plugged(1);
        computer.WritePort(10, LineTrit);
        computer.WritePort(Control, 1);
        Assert.Equal(1, computer.ReadPort(Control));
        computer.Network.Cable.Receive(Checked([1, 2, 3]));
        RunToInterrupt(computer);
        Assert.Equal(-16, computer.InterruptVector);
        computer.WritePort(9, LineTrit);
        Assert.True(computer.InterruptPending);
        Fetch(computer);
        computer.Advance(1);
        computer.WritePort(9, LineTrit);
        Assert.False(computer.InterruptPending);
        Send(computer, [2, 0, 5]);
        computer.WritePort(Control, 1 + 3);
        Assert.Equal(4, computer.ReadPort(Control));
        Assert.False(computer.InterruptPending);
        RunToInterrupt(computer);
        Assert.Equal(9, computer.ReadPort(Status));
        computer.WritePort(Control, 1);
        computer.Advance(1);
        computer.WritePort(9, LineTrit);
        Assert.False(computer.InterruptPending);
    }

    [Fact]
    public void Without_a_plug_a_frame_goes_nowhere()
    {
        Computer computer = Asm.NewComputer();
        Send(computer, [2, 0, 5]);
        computer.Advance(500);
        Assert.Equal(9, computer.ReadPort(Status));
        Assert.False(computer.Network.Cable.TryTakeSent(out _));
        Assert.False(computer.Network.Cable.Receive(Checked([0, 1, 2])));
        computer.Network.Cable.Station = 5;
        computer.Advance(3);
        Assert.Equal(5, computer.ReadPort(Station));
    }

    [Fact]
    public void Pulling_the_plug_cuts_a_frame_short()
    {
        Computer computer = Plugged(1);
        computer.Network.Cable.Receive(Checked([1, 2, 3, 4, 5, 6]));
        computer.Network.Cable.Receive(Checked([1, 2, 3]));
        computer.Advance(40);
        computer.Network.Cable.Station = 0;
        computer.Advance(500);
        Assert.Equal((9, 1, 0), (computer.ReadPort(Status), computer.ReadPort(Errors), computer.Network.Cable.Waiting));
    }

    [Fact]
    public void A_full_cable_drops_and_counts()
    {
        Computer computer = Plugged(1);
        for (int i = 0; i < NetworkCable.Capacity; i++)
        {
            Assert.True(computer.Network.Cable.Receive([1, 2, 3]));
        }
        Assert.False(computer.Network.Cable.Receive([1, 2, 3]));
        Assert.Equal(1, computer.Network.Cable.Dropped);
    }

    [Fact]
    public void After_a_reset_nothing_from_before_is_left()
    {
        Computer computer = Plugged(4);
        for (int i = 0; i < 9; i++)
        {
            computer.Network.Cable.Receive(Checked([4, 2, 3]));
        }
        Send(computer, [2, 0, 5]);
        computer.Advance(20);
        computer.Reset();
        computer.Advance(1000);
        Assert.Equal((9, 0, 4), (computer.ReadPort(Status), computer.ReadPort(Errors), computer.ReadPort(Station)));
        Assert.False(computer.Network.Cable.TryTakeSent(out _));
    }

    /// <summary>The device skips the cycles in which nothing moves. Nobody may be able to tell.</summary>
    [Fact]
    public void Many_cycles_at_once_are_the_same_as_one_by_one()
    {
        long received = 0;
        for (int seed = 0; seed < 60; seed++)
        {
            Random random = new Random(seed);
            Computer single = Asm.NewComputer();
            Computer many = Asm.NewComputer();
            Computer[] both = [single, many];
            foreach (Computer computer in both)
            {
                computer.WritePort(10, LineTrit);
            }
            for (int i = 0; i < 300; i++)
            {
                RandomAction(random, both);
                int cycles = random.Next(3) == 0 ? random.Next(1, 4) : random.Next(1, 400);
                long promise = many.Network.CyclesUntilEvent;
                bool interrupt = many.Network.Interrupt;
                for (int n = 1; n <= cycles; n++)
                {
                    single.Advance(1);
                    Assert.True(interrupt || !single.Network.Interrupt || n >= promise, $"seed {seed}: the interrupt came after {n} cycles, promised were {promise}.");
                }
                many.Advance(cycles);
                Assert.Equal(single.Network.State, many.Network.State);
                Assert.Equal(single.Network.Line, many.Network.Line);
                Assert.Equal(single.Interrupts.Pending, many.Interrupts.Pending);
                bool sent = single.Network.Cable.TryTakeSent(out short[]? first);
                Assert.Equal(sent, many.Network.Cable.TryTakeSent(out short[]? second));
                Assert.Equal(first, second);
            }
            Assert.Equal(single.Memory.Ram, many.Memory.Ram);
            received += single.Network.Cable.Received;
        }
        Assert.True(received > 1000, $"Only {received} frames.");
    }

    [Fact]
    public void A_snapshot_in_any_cycle_changes_nothing()
    {
        for (int moment = 1; moment < 90; moment++)
        {
            Computer computer = Plugged(1);
            computer.Network.Cable.Receive(Checked([1, 2, 30, 31]));
            Send(computer, [2, 0, 5, 6, 7]);
            computer.Advance(moment);
            Computer other = Plugged(1);
            Snapshot.Restore(other, Snapshot.Save(computer));
            Assert.Equal(computer.Network.State, other.Network.State);
            Computer copy = Asm.NewComputer();
            Snapshot.Copy(computer, copy);
            List<short[]> before = Sent(computer);
            foreach (Computer each in new[] { computer, other, copy })
            {
                each.Advance(200);
                Assert.Equal(Checked([1, 2, 30, 31]), Fetch(each));
                Assert.Equal([Checked([2, 1, 5, 6, 7])], before.Concat(Sent(each)));
                Assert.Equal(0, each.ReadPort(Errors));
            }
        }
    }

    /// <summary>Snapshots from before there was a network: the same bytes without its part, which stands just before that of the pins.</summary>
    [Fact]
    public void A_snapshot_of_version_2_gives_a_chip_as_after_a_reset()
    {
        Computer old = Asm.NewComputer();
        old.Memory.Ram[12345] = 42;
        old.WritePort(92, 55);
        byte[] snapshot = WithoutNetwork(Snapshot.Save(old), 2);
        Computer computer = Plugged(6);
        Send(computer, [2, 0, 5]);
        computer.Advance(10);
        Snapshot.Restore(computer, snapshot);
        Assert.Equal(42, computer.Memory.Ram[12345]);
        Assert.Equal(55, computer.ReadPort(92));
        Assert.Equal(Plugged(6).Network.State, computer.Network.State);
    }

    /// <summary>Cuts the network, and as many bytes before it, out of a snapshot.</summary>
    internal static byte[] WithoutNetwork(byte[] now, int version, int more = 0)
    {
        byte[] data = OldSnapshots.Version10(now);
        int memory = data.Length - (2 * (MemorySystem.RamSize + MemorySystem.RomSize + MemorySystem.VramSize));
        // Behind the network stand the pins, the counters and the block mover, which came later still.
        int end = memory - PinsDevice.SavedBytes - CounterDevice.SavedBytes - DmaDevice.SavedBytes - ClockDevice.SavedBytes;
        // The page guard with its turn stands at the end of the processor's part, which comes first.
        const int processor = (18 * 4) + 1 + (2 * 8);
        const int guard = 4 * (CpuState.GuardEntries + 1);
        byte[] before = [.. data.AsSpan(0, processor), .. data.AsSpan(processor + guard, end - NetworkPort.SavedBytes - more - processor - guard), .. data.AsSpan(memory)];
        byte[] packed = new byte[BrotliEncoder.GetMaxCompressedLength(before.Length)];
        Assert.True(BrotliEncoder.TryCompress(before, packed, out int size));
        return [.. now.AsSpan(0, 4), .. BitConverter.GetBytes(version), .. BitConverter.GetBytes(before.Length), 0, 0, 0, 0,
            .. SHA256.HashData(before).AsSpan(0, 16), .. packed.AsSpan(0, size)];
    }

    private static Computer Plugged(int station)
    {
        Computer computer = Asm.NewComputer();
        computer.Network.Cable.Station = station;
        computer.Advance(3);
        return computer;
    }

    private static short[] Checked(short[] frame)
    {
        return [.. frame, NetworkPort.CheckOf(frame)];
    }

    private static void Turn(short[] frame, int place, int by)
    {
        int old = T3.GetTrit(frame[place / 9], place % 9);
        frame[place / 9] += (short)((T3.Sum(old, by) - old) * T3.Pow3(place % 9));
    }

    private static void Send(Computer computer, short[] frame)
    {
        computer.Memory.WriteBlock(Buffer, frame);
        computer.WritePort(Address, Buffer);
        computer.WritePort(Length, frame.Length);
        Order(computer, 1);
    }

    /// <summary>Gives an order and waits until its copy is over.</summary>
    private static void Order(Computer computer, int order)
    {
        computer.WritePort(Command, order);
        Asm.PassTransfers(computer);
    }

    private static short[] Fetch(Computer computer)
    {
        short[] frame = new short[computer.ReadPort(Length)];
        computer.WritePort(Address, Buffer + 729);
        Order(computer, -1);
        computer.Memory.ReadBlock(Buffer + 729, frame);
        return frame;
    }

    private static List<short[]> Sent(Computer computer)
    {
        List<short[]> frames = [];
        while (computer.Network.Cable.TryTakeSent(out short[]? frame))
        {
            frames.Add(frame);
        }
        return frames;
    }

    private static void RunToInterrupt(Computer computer)
    {
        long passed = 0;
        while (!computer.InterruptPending)
        {
            long until = computer.CyclesUntilNextEvent;
            Assert.InRange(until, 1, 100);
            computer.Advance(until);
            passed += until;
            Assert.True(passed < 200);
        }
    }

    private static void RandomAction(Random random, Computer[] computers)
    {
        int choice = random.Next(12);
        int value = random.Next(-9841, 9842);
        short[] frame = [.. Enumerable.Range(0, random.Next(1, 30)).Select((int i) => (short)(i == 0 ? random.Next(0, 3) : random.Next(-9841, 9842)))];
        foreach (Computer computer in computers)
        {
            switch (choice)
            {
                case 0 or 1:
                    Send(computer, frame);
                    break;
                case 2:
                    computer.WritePort(Length, value);
                    break;
                case 3:
                    computer.WritePort(Control, value);
                    break;
                case 4:
                    computer.ReadPort(Errors);
                    break;
                case 5 or 6:
                    Fetch(computer);
                    break;
                case 7:
                    computer.Network.Cable.Station = Math.Abs(value % 3);
                    break;
                case 8:
                    computer.Network.Cable.Receive(frame);
                    break;
                default:
                    computer.Network.Cable.Receive(Checked(frame));
                    break;
            }
        }
    }
}
