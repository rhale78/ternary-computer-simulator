using TernarySim.Core;

namespace TernarySim.Machine.Tests;

/// <summary>The serial port where two things happen at the same moment.</summary>
public sealed class SerialEdgeTests
{
    private const int Data = 90;
    private const int Status = 91;
    private const int Rate = 92;
    private const int Control = 93;
    private const int Errors = 94;

    /// <summary>
    /// A new RATE counts from the next trit on, for the chip and for whoever listens at the socket. So wherever it falls into two characters
    /// that follow each other, both arrive.
    /// </summary>
    [Theory]
    [InlineData(20, 7)]
    [InlineData(7, 20)]
    [InlineData(5, 200)]
    [InlineData(2, 3)]
    public void A_new_rate_in_any_cycle_loses_nothing_that_is_sent(int before, int after)
    {
        for (int moment = 0; moment < 26 * before; moment++)
        {
            Computer computer = Connected();
            computer.WritePort(Rate, before);
            computer.Advance(3);
            computer.WritePort(Data, 4711);
            computer.Advance(1);
            computer.WritePort(Data, -1234);
            computer.Advance(moment);
            computer.WritePort(Rate, after);
            computer.Advance(30 * Math.Max(before, after));
            Assert.True(computer.Serial.Cable.Damaged == 0, $"RATE written {moment} cycles after the start damaged a character.");
            Assert.Equal([4711, -1234], Sent(computer));
        }
    }

    [Theory]
    [InlineData(-9841)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(9841)]
    public void Odd_rates_are_the_same_in_large_and_small_steps(int rate)
    {
        Computer single = Connected();
        Computer many = Connected();
        foreach (Computer computer in new[] { single, many })
        {
            computer.WritePort(Rate, rate);
            computer.WritePort(Data, 99);
            computer.Serial.Cable.Receive(-99);
        }
        for (int i = 0; i < 300_000; i++)
        {
            single.Advance(1);
        }
        many.Advance(300_000);
        Assert.Equal(single.Serial.State, many.Serial.State);
        Assert.Equal(Sent(single), Sent(many));
    }

    /// <summary>The program reads DATA in every cycle around the one in which the next tryte arrives.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void A_read_in_the_cycle_of_an_arrival_loses_nothing_and_the_interrupt_stays(int waiting)
    {
        for (int moment = 0; moment < 40; moment++)
        {
            Computer computer = Connected();
            computer.WritePort(Rate, 5);
            computer.WritePort(Control, 1);
            computer.WritePort(10, 243);
            for (int i = 1; i <= waiting + 1; i++)
            {
                computer.Serial.Cable.Receive(i);
            }
            computer.Advance((60 * (waiting + 1)) - 25 + moment);
            Assert.Equal(1, computer.ReadPort(Data));
            computer.WritePort(9, 243);
            computer.Advance(100);
            Assert.True(computer.InterruptPending, $"No interrupt after a read at {moment}.");
            for (int i = 2; i <= waiting; i++)
            {
                Assert.Equal(i, computer.ReadPort(Data));
            }
            int errors = computer.ReadPort(Errors);
            int last = computer.ReadPort(Data);
            Assert.True((errors, last) is (0, > 0) or (27, 0), $"read at {moment}: {errors} errors and then {last}.");
            Assert.True(waiting == 3 || errors == 0);
            computer.Advance(1);
            computer.WritePort(9, 243);
            Assert.False(computer.InterruptPending);
        }
    }

    [Fact]
    public void A_snapshot_in_any_cycle_of_two_characters_changes_nothing()
    {
        // From 1 on: characters that still wait outside are not part of a snapshot.
        for (int moment = 1; moment < 26 * 5; moment++)
        {
            Computer computer = Connected();
            computer.WritePort(Rate, 5);
            computer.WritePort(Data, 4711);
            computer.Advance(1);
            computer.WritePort(Data, -1234);
            computer.Serial.Cable.Receive(808);
            computer.Advance(moment);
            List<int> sent = Sent(computer);
            Computer other = Connected();
            Snapshot.Restore(other, Snapshot.Save(computer));
            foreach (Computer each in new[] { computer, other })
            {
                each.Advance(200);
            }
            Assert.Equal(computer.Serial.State, other.Serial.State);
            Assert.Equal([4711, -1234], sent.Concat(Sent(other)));
            Assert.Equal(0, other.Serial.Cable.Damaged);
        }
    }

    /// <summary>What came while the machine was off or before somebody pressed reset was for a program that is gone.</summary>
    [Fact]
    public void After_a_reset_the_port_hears_nothing_from_before()
    {
        Computer computer = Connected();
        for (int i = 1; i <= 50; i++)
        {
            computer.Serial.Cable.Receive(i);
        }
        computer.WritePort(Data, 5);
        computer.Advance(2500);
        computer.Reset();
        Assert.Equal(0, computer.Serial.Cable.Waiting);
        computer.Advance(20_000);
        Assert.Equal(9 + 27, computer.ReadPort(Status));
        Assert.Equal(0, computer.ReadPort(Errors));
        Assert.Equal([5], Sent(computer));
        computer.Serial.Cable.Receive(77);
        computer.WritePort(Data, 78);
        computer.Advance(2000);
        Assert.Equal(77, computer.ReadPort(Data));
        Assert.Equal([78], Sent(computer));
    }

    /// <summary>A reset cuts the character on the outgoing wire. The one that follows at once must not suffer from that.</summary>
    [Fact]
    public void A_reset_in_any_cycle_of_a_character_does_not_spoil_the_next_one()
    {
        for (int moment = 1; moment < 13 * 81; moment += 7)
        {
            Computer computer = Connected();
            computer.WritePort(Data, 9841);
            computer.Advance(moment);
            computer.Reset();
            Sent(computer);
            computer.WritePort(Data, -321);
            computer.Advance(2000);
            Assert.True(Sent(computer) is [-321], $"reset after {moment} cycles");
        }
    }

    [Fact]
    public void A_snapshot_does_not_play_a_character_without_a_cable()
    {
        Computer computer = Connected();
        computer.Serial.Cable.Receive(808);
        computer.Advance(300);
        Computer unplugged = Asm.NewComputer();
        Snapshot.Restore(unplugged, Snapshot.Save(computer));
        unplugged.Advance(5000);
        // Cut short, it may still pass the check, but it cannot be what was sent.
        Assert.NotEqual(808, unplugged.ReadPort(Data));
    }

    private static Computer Connected()
    {
        Computer computer = Asm.NewComputer();
        computer.Serial.Cable.Plug = SerialPlug.Cable;
        return computer;
    }

    private static List<int> Sent(Computer computer)
    {
        List<int> sent = [];
        while (computer.Serial.Cable.TryTakeSent(out short tryte))
        {
            sent.Add(tryte);
        }
        return sent;
    }
}
