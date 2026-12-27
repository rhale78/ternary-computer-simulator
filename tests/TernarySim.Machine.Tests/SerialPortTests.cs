using TernarySim.Core;

namespace TernarySim.Machine.Tests;

/// <summary>The serial port as docs/spec/02-machine.md describes it, k=10.</summary>
public sealed class SerialPortTests
{
    private const int Data = 90;
    private const int Status = 91;
    private const int Rate = 92;
    private const int Control = 93;
    private const int Errors = 94;

    [Fact]
    public void A_character_checks_itself()
    {
        for (int tryte = -T3.TryteMax; tryte <= T3.TryteMax; tryte += 7)
        {
            int frame = SerialCable.Frame(tryte);
            Assert.Equal(1, T3.GetTrit(frame, 0));
            Assert.Equal(tryte, T3.Lo(T3.Shr(frame, 1)));
            Assert.Equal(0, T3.GetTrit(frame, 11));
            Assert.Equal(0, Enumerable.Range(1, 10).Sum((int i) => T3.GetTrit(frame, i)) % 3);
        }
    }

    [Fact]
    public void After_a_reset_it_rests_at_81_cycles_per_trit()
    {
        Computer computer = Asm.NewComputer();
        Assert.Equal(81, computer.ReadPort(Rate));
        Assert.Equal(0, computer.ReadPort(Control));
        Assert.Equal(0, computer.ReadPort(Data));
        Assert.Equal(9 - 27, computer.ReadPort(Status));
        Assert.Equal(long.MaxValue, computer.Serial.CyclesUntilEvent);
        Assert.True(computer.Serial.IsAtRest);
        computer.WritePort(Rate, 500);
        computer.WritePort(Control, 1 + 3);
        Assert.Equal(500, computer.ReadPort(Rate));
        Assert.Equal(4, computer.ReadPort(Control));
        computer.Reset();
        Assert.Equal(81, computer.ReadPort(Rate));
        Assert.Equal(0, computer.ReadPort(Control));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(10)]
    [InlineData(81)]
    [InlineData(2187)]
    public void Loopback_brings_every_tryte_back(int rate)
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(Rate, rate);
        computer.WritePort(Control, 3);
        foreach (int tryte in new[] { 0, 1, -1, 9841, -9841, 65, -4021 })
        {
            computer.WritePort(Data, tryte);
            Assert.Equal(-1, Sender(computer));
            computer.Advance(1);
            Assert.Equal(0, Sender(computer));
            computer.Advance((12L * rate) - 1);
            Assert.Equal(0, Sender(computer));
            computer.Advance(1);
            Assert.Equal(1, Sender(computer));
            computer.Advance(3);
            Assert.Equal(1, Waiting(computer));
            Assert.Equal(tryte, computer.ReadPort(Data));
            Assert.Equal(0, Waiting(computer));
        }
        Assert.Equal(0, computer.ReadPort(Errors));
        Assert.False(computer.Serial.Cable.TryTakeSent(out _));
    }

    [Fact]
    public void Two_machines_talk_through_a_cable_in_both_directions()
    {
        Computer left = Connected();
        Computer right = Connected();
        Random random = new Random(1);
        Queue<int> toRight = new Queue<int>();
        Queue<int> toLeft = new Queue<int>();
        int arrived = 0;
        for (int i = 0; i < 6000; i++)
        {
            arrived += Turn(left, random, toRight, toLeft);
            arrived += Turn(right, random, toLeft, toRight);
            int cycles = random.Next(1, 300);
            left.Advance(cycles);
            right.Advance(cycles);
            Carry(left, right);
            Carry(right, left);
        }
        Assert.True(arrived > 1000, $"Only {arrived} characters.");
        Assert.Equal(0, left.ReadPort(Errors));
        Assert.Equal(0, right.ReadPort(Errors));
    }

    [Fact]
    public void A_character_is_handed_out_when_its_stop_trit_is_over()
    {
        Computer computer = Connected();
        computer.WritePort(Data, 77);
        computer.WritePort(Data, 78);
        computer.Advance(1);
        computer.WritePort(Data, 79);
        computer.Advance((12 * 81) - 1);
        Assert.False(computer.Serial.Cable.TryTakeSent(out _));
        computer.Advance(1);
        Assert.True(computer.Serial.Cable.TryTakeSent(out short first));
        // The second write came while the first tryte was still waiting, and took its place.
        Assert.Equal(78, first);
        // The next character follows without a gap.
        computer.Advance((12 * 81) - 1);
        Assert.False(computer.Serial.Cable.TryTakeSent(out _));
        computer.Advance(1);
        Assert.True(computer.Serial.Cable.TryTakeSent(out short second));
        Assert.Equal(79, second);
    }

    [Fact]
    public void The_queue_keeps_three_trytes_and_counts_the_others()
    {
        Computer computer = Connected();
        for (int i = 1; i <= 20; i++)
        {
            computer.Serial.Cable.Receive(100 + i);
        }
        computer.Advance(5 * 12 * 81);
        Assert.Equal(3, Waiting(computer));
        computer.Advance(100_000);
        Assert.Equal([101, 102, 103, 0], Enumerable.Range(0, 4).Select((int _) => computer.ReadPort(Data)));
        Assert.Equal(27 * SerialPort.MaxErrors, computer.ReadPort(Errors));
        Assert.Equal(0, computer.ReadPort(Errors));
    }

    [Fact]
    public void Any_single_wrong_trit_is_noticed()
    {
        Random random = new Random(3);
        for (int i = 0; i < 300; i++)
        {
            Computer computer = Connected();
            int place = random.Next(12);
            int frame = SerialCable.Frame(random.Next(-T3.TryteMax, T3.TryteMax + 1));
            int old = T3.GetTrit(frame, place);
            int wrong = T3.Sum(old, random.Next(2) == 0 ? 1 : -1);
            computer.Serial.Cable.ReceiveFrame(frame + ((wrong - old) * T3.Pow3(place)));
            computer.Advance(20 * 81);
            if (place > 0)
            {
                Assert.Equal(1, computer.ReadPort(Errors));
                Assert.Equal(0, Waiting(computer));
            }

            // Without its start a character can be taken for another one that begins later, but the line recovers.
            computer.Advance(20 * 81);
            while (Waiting(computer) > 0)
            {
                computer.ReadPort(Data);
            }
            computer.Serial.Cable.Receive(1234);
            computer.Advance(20 * 81);
            Assert.Equal(1234, computer.ReadPort(Data));
        }
    }

    [Fact]
    public void The_interrupt_line_is_held_while_something_waits()
    {
        Computer computer = Connected();
        computer.WritePort(Control, 1);
        computer.WritePort(10, 243);
        computer.Serial.Cable.Receive(5);
        computer.Serial.Cable.Receive(6);
        long passed = 0;
        while (!computer.InterruptPending)
        {
            long until = computer.CyclesUntilNextEvent;
            Assert.InRange(until, 1, 12 * 81);
            computer.Advance(until);
            passed += until;
            Assert.True(passed < 2000);
        }
        Assert.Equal(-15, computer.InterruptVector);
        computer.Advance(1000);
        Assert.Equal(5, computer.ReadPort(Data));
        computer.WritePort(9, 243);
        Assert.True(computer.InterruptPending);
        Assert.Equal(6, computer.ReadPort(Data));
        Assert.True(computer.InterruptPending);
        computer.Advance(1);
        computer.WritePort(9, 243);
        Assert.False(computer.InterruptPending);
    }

    [Fact]
    public void The_sense_trit_tells_what_is_plugged_in()
    {
        Computer computer = Asm.NewComputer();
        foreach ((SerialPlug plug, int sense) in new[] { (SerialPlug.Loopback, 0), (SerialPlug.Cable, 1), (SerialPlug.None, -1) })
        {
            computer.Serial.Cable.Plug = plug;
            computer.Advance(2);
            Assert.Equal(sense, T3.GetTrit(computer.ReadPort(Status), 3));
        }
    }

    [Fact]
    public void A_loopback_plug_does_the_same_outside_the_chip()
    {
        Computer computer = Asm.NewComputer();
        computer.Serial.Cable.Plug = SerialPlug.Loopback;
        computer.WritePort(Data, -321);
        computer.Advance(13 * 81);
        Assert.Equal(-321, computer.ReadPort(Data));
        computer.Serial.Cable.Plug = SerialPlug.None;
        computer.WritePort(Data, -321);
        computer.Advance(13 * 81);
        Assert.Equal(0, Waiting(computer));
        Assert.Equal(1, Sender(computer));
    }

    /// <summary>The device skips the cycles in which only counters move. Nobody may be able to tell.</summary>
    [Fact]
    public void Many_cycles_at_once_are_the_same_as_one_by_one()
    {
        for (int seed = 0; seed < 60; seed++)
        {
            Random random = new Random(seed);
            Computer single = Asm.NewComputer();
            Computer many = Asm.NewComputer();
            Computer[] both = [single, many];
            foreach (Computer computer in both)
            {
                computer.WritePort(10, 243);
            }
            for (int i = 0; i < 400; i++)
            {
                RandomAction(random, both);
                int cycles = random.Next(3) == 0 ? random.Next(1, 4) : random.Next(1, 400);
                long promise = many.Serial.CyclesUntilEvent;
                bool interrupt = many.Serial.Interrupt;
                for (int n = 1; n <= cycles; n++)
                {
                    single.Advance(1);
                    Assert.True(interrupt || !single.Serial.Interrupt || n >= promise, $"seed {seed}: the interrupt came after {n} cycles, promised were {promise}.");
                }
                many.Advance(cycles);
                Assert.Equal(single.Serial.State, many.Serial.State);
                Assert.Equal(single.Serial.Line, many.Serial.Line);
                Assert.Equal(single.Serial.Cable.Level, many.Serial.Cable.Level);
                Assert.Equal(single.Interrupts.Pending, many.Interrupts.Pending);
                bool sent = single.Serial.Cable.TryTakeSent(out short first);
                Assert.Equal(sent, many.Serial.Cable.TryTakeSent(out short second));
                Assert.Equal(first, second);
            }
            Assert.Equal(single.Serial.Cable.Damaged, many.Serial.Cable.Damaged);
        }
    }

    [Fact]
    public void A_snapshot_can_be_taken_in_the_middle_of_a_character()
    {
        Computer computer = Connected();
        computer.WritePort(Rate, 30);
        computer.Serial.Cable.Receive(4711);
        computer.WritePort(Data, -4711);
        computer.Advance(157);
        byte[] snapshot = Snapshot.Save(computer);
        Computer other = Connected();
        Snapshot.Restore(other, snapshot);
        Assert.Equal(computer.Serial.State, other.Serial.State);
        other.Advance(12 * 30);
        Assert.Equal(4711, other.ReadPort(Data));
        Assert.True(other.Serial.Cable.TryTakeSent(out short sent));
        Assert.Equal(-4711, sent);
    }

    /// <summary>Snapshots from before there was a serial port: the same bytes without its part and the network's.</summary>
    [Fact]
    public void A_snapshot_of_version_1_gives_a_port_as_after_a_reset()
    {
        const int SerialBytes = 108;
        Computer old = Asm.NewComputer();
        old.Memory.Ram[12345] = 42;
        byte[] snapshot = NetworkPortTests.WithoutNetwork(Snapshot.Save(old), 1, SerialBytes);
        Computer computer = Connected();
        computer.WritePort(Data, 4711);
        computer.Advance(100);
        Snapshot.Restore(computer, snapshot);
        Assert.Equal(42, computer.Memory.Ram[12345]);
        Assert.Equal(Connected().Serial.State, computer.Serial.State with { Sense = Connected().Serial.State.Sense });
    }

    [Theory]
    [InlineData(SerialPlug.None, 0, 0)]
    [InlineData(SerialPlug.Loopback, 2, 2)]
    [InlineData(SerialPlug.Cable, 2, 3)]
    public void The_cable_counts_the_characters_that_went_each_way(SerialPlug plug, int sent, int received)
    {
        Computer computer = Asm.NewComputer();
        computer.Serial.Cable.Plug = plug;
        computer.WritePort(Data, 5);
        computer.Advance(1);
        computer.WritePort(Data, 6);
        for (int i = 0; i < 3; i++)
        {
            computer.Serial.Cable.Receive(i);
        }
        computer.Advance(5 * 12 * SerialPort.DefaultRate);
        Assert.Equal((sent, received), (computer.Serial.Cable.Sent, computer.Serial.Cable.Received));
    }

    [Fact]
    public void A_full_cable_drops_and_counts()
    {
        Computer computer = Connected();
        for (int i = 0; i < SerialCable.Capacity; i++)
        {
            Assert.True(computer.Serial.Cable.Receive(i));
        }
        Assert.False(computer.Serial.Cable.Receive(1));
        Assert.Equal(1, computer.Serial.Cable.Dropped);
        Assert.Equal(SerialCable.Capacity, computer.Serial.Cable.Waiting);
    }

    private static Computer Connected()
    {
        Computer computer = Asm.NewComputer();
        computer.Serial.Cable.Plug = SerialPlug.Cable;
        return computer;
    }

    private static int Waiting(Computer computer)
    {
        return T3.Mask(computer.ReadPort(Status), 4);
    }

    private static int Sender(Computer computer)
    {
        return T3.GetTrit(computer.ReadPort(Status), 2);
    }

    /// <summary>Takes all there is and sends something now and then.</summary>
    private static int Turn(Computer computer, Random random, Queue<int> sent, Queue<int> expected)
    {
        int count = 0;
        while (Waiting(computer) > 0)
        {
            Assert.Equal(expected.Dequeue(), computer.ReadPort(Data));
            count++;
        }
        if (Sender(computer) >= 0 && random.Next(3) == 0)
        {
            int tryte = random.Next(-T3.TryteMax, T3.TryteMax + 1);
            computer.WritePort(Data, tryte);
            sent.Enqueue(tryte);
        }
        return count;
    }

    private static void Carry(Computer from, Computer to)
    {
        while (from.Serial.Cable.TryTakeSent(out short tryte))
        {
            to.Serial.Cable.Receive(tryte);
        }
    }

    private static void RandomAction(Random random, Computer[] computers)
    {
        int choice = random.Next(12);
        int value = random.Next(-T3.TryteMax, T3.TryteMax + 1);
        int small = random.Next(1, 60);
        foreach (Computer computer in computers)
        {
            switch (choice)
            {
                case 0 or 1 or 2:
                    computer.WritePort(Data, value);
                    break;
                case 3:
                    computer.WritePort(Rate, small);
                    break;
                case 4:
                    computer.WritePort(Control, value);
                    break;
                case 5:
                    computer.ReadPort(Errors);
                    break;
                case 6 or 7:
                    computer.ReadPort(Data);
                    break;
                case 8:
                    computer.Serial.Cable.Plug = (SerialPlug)(small % 3);
                    break;
                case 9 or 10:
                    computer.Serial.Cable.Receive(value);
                    break;
                default:
                    computer.Serial.Cable.ReceiveFrame(value * 3);
                    break;
            }
        }
    }
}
