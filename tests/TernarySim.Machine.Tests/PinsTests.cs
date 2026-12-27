using System.IO.Compression;
using System.Security.Cryptography;
using TernarySim.Core;

namespace TernarySim.Machine.Tests;

/// <summary>The general-purpose pins as docs/spec/02-machine.md describes them, k=0.</summary>
public sealed class PinsTests
{
    private const int LineTrit = 6561;

    [Fact]
    public void After_a_reset_every_pin_is_an_input_that_rests_at_0()
    {
        Computer computer = Asm.NewComputer();
        for (int port = -4; port <= 4; port++)
        {
            Assert.Equal(0, computer.ReadPort(port));
        }
        computer.WritePort(1, 9841);
        computer.WritePort(0, 1234);
        computer.WritePort(-2, 40);
        computer.WritePort(-4, 9841);
        Assert.Equal((1234, 9841, 40, 9841), (computer.ReadPort(0), computer.ReadPort(1), computer.ReadPort(-2), computer.ReadPort(-4)));
        computer.Header[17] = 1;
        computer.Advance(5);
        Assert.Equal((6561, 6561), (computer.ReadPort(-1), computer.ReadPort(-3)));
        computer.Reset();
        Assert.Equal((0, 0, 0, 0, 0), (computer.ReadPort(0), computer.ReadPort(1), computer.ReadPort(-2), computer.ReadPort(-4), computer.ReadPort(-3)));
        Assert.Equal(1, computer.Header[17]);
    }

    [Fact]
    public void An_output_shows_at_once_and_an_input_two_cycles_late()
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(1, 1);
        computer.WritePort(0, -1);
        Assert.Equal(-1, computer.ReadPort(0));
        computer.Header[1] = 1;
        computer.Header[9] = -1;
        computer.Advance(1);
        Assert.Equal((-1, 0), (computer.ReadPort(0), computer.ReadPort(-1)));
        computer.Advance(1);
        Assert.Equal((2, -1), (computer.ReadPort(0), computer.ReadPort(-1)));
    }

    [Fact]
    public void Direction_and_enable_know_only_plus_and_0()
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(1, 1 - 3 + 9);
        computer.WritePort(3, -1 + 3);
        computer.WritePort(-2, -9841);
        Assert.Equal((10, 3, 0), (computer.ReadPort(1), computer.ReadPort(3), computer.ReadPort(-2)));
    }

    [Fact]
    public void Where_the_chip_drives_the_outside_cannot_win()
    {
        Computer computer = Asm.NewComputer();
        computer.Header[0] = -1;
        computer.WritePort(0, 1);
        computer.WritePort(1, 1);
        computer.Advance(9);
        Assert.Equal((1, 0), (computer.ReadPort(0), computer.ReadPort(2)));
        Assert.Equal(1, computer.Pins.Wires);
    }

    [Fact]
    public void The_latest_change_counts_until_it_is_acknowledged()
    {
        Computer computer = Asm.NewComputer();
        computer.Header[3] = 1;
        computer.Header[4] = -1;
        computer.Advance(2);
        Assert.Equal(0, computer.ReadPort(2));
        computer.Advance(1);
        Assert.Equal(27 - 81, computer.ReadPort(2));
        computer.Header[3] = 0;
        computer.Header[4] = null;
        computer.Advance(10);
        Assert.Equal(81 - 27, computer.ReadPort(2));
        computer.WritePort(2, -27);
        Assert.Equal(81, computer.ReadPort(2));
        computer.WritePort(-3, 9841);
        Assert.Equal(81, computer.ReadPort(2));
        computer.WritePort(2, 9841);
        Assert.Equal(0, computer.ReadPort(2));
    }

    [Fact]
    public void A_change_in_the_cycle_of_the_acknowledge_is_not_forgotten()
    {
        Computer computer = Asm.NewComputer();
        computer.Header[0] = 1;
        computer.Advance(3);
        computer.WritePort(2, 1);
        Assert.Equal(1, computer.ReadPort(2));
        computer.Advance(1);
        computer.WritePort(2, 1);
        Assert.Equal(0, computer.ReadPort(2));
    }

    [Fact]
    public void An_enabled_pin_holds_line_8_until_its_change_is_acknowledged()
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(10, LineTrit);
        computer.WritePort(-4, 9);
        computer.Header[2] = 1;
        computer.Advance(100);
        Assert.False(computer.InterruptPending);
        Assert.Equal(long.MaxValue, computer.CyclesUntilNextEvent);
        computer.Header[11] = -1;
        int cycles = 0;
        while (!computer.InterruptPending)
        {
            Assert.Equal(1, computer.CyclesUntilNextEvent);
            computer.Advance(1);
            cycles++;
        }
        Assert.Equal(4, cycles);
        Assert.Equal(-18, computer.InterruptVector);
        Assert.Equal(long.MaxValue, computer.CyclesUntilNextEvent);
        computer.WritePort(9, LineTrit);
        Assert.True(computer.InterruptPending);
        computer.WritePort(-3, 9);
        computer.Advance(1);
        computer.WritePort(9, LineTrit);
        Assert.False(computer.InterruptPending);
    }

    /// <summary>Counters and pins go on from a snapshot or a copy as if nothing had happened.</summary>
    [Fact]
    public void A_snapshot_in_any_cycle_changes_nothing()
    {
        Random random = new Random(5);
        Computer computer = Asm.NewComputer();
        for (int i = 0; i < 400; i++)
        {
            Disturb(computer, random);
            Computer loaded = Asm.NewComputer();
            loaded.Header.CopyFrom(computer.Header);
            Snapshot.Restore(loaded, i % 40 == 0 ? Snapshot.Save(computer) : Snapshot.Save(Copy(computer)));
            Computer copy = Copy(computer);
            int cycles = random.Next(1, 12);
            foreach (Computer each in new[] { computer, loaded, copy })
            {
                each.Advance(cycles);
            }
            foreach (Computer other in new[] { loaded, copy })
            {
                Assert.Equal(computer.Pins.State, other.Pins.State);
                Assert.Equal(computer.Counters.State, other.Counters.State);
                Assert.Equal((computer.Interrupts.Pending, computer.Interrupts.Levels), (other.Interrupts.Pending, other.Interrupts.Levels));
            }
        }
    }

    [Fact]
    public void A_snapshot_from_before_gives_chips_as_after_a_reset()
    {
        Computer old = Asm.NewComputer();
        old.Memory.Ram[12345] = 42;
        old.WritePort(92, 55);
        byte[] now = Snapshot.Save(old);
        byte[] data = OldSnapshots.Version10(now);
        int memory = data.Length - (2 * (MemorySystem.RamSize + MemorySystem.RomSize + MemorySystem.VramSize));
        byte[] before = GuardTests.WithoutTurn([.. data.AsSpan(0, memory - PinsDevice.SavedBytes - CounterDevice.SavedBytes - DmaDevice.SavedBytes - ClockDevice.SavedBytes), .. data.AsSpan(memory)]);
        byte[] packed = new byte[BrotliEncoder.GetMaxCompressedLength(before.Length)];
        Assert.True(BrotliEncoder.TryCompress(before, packed, out int size));
        byte[] version4 = [.. now.AsSpan(0, 4), .. BitConverter.GetBytes(4), .. BitConverter.GetBytes(before.Length), 0, 0, 0, 0,
            .. SHA256.HashData(before).AsSpan(0, 16), .. packed.AsSpan(0, size)];
        Computer computer = Asm.NewComputer();
        computer.WritePort(1, 9841);
        computer.WritePort(119, 50);
        computer.WritePort(121, 1);
        Snapshot.Restore(computer, version4);
        Assert.Equal((42, 55), (computer.Memory.Ram[12345], computer.ReadPort(92)));
        Assert.Equal(default, computer.Pins.State);
        Assert.Equal(default, computer.Counters.State);
    }

    internal static void Disturb(Computer computer, Random random)
    {
        if (random.Next(3) == 0)
        {
            computer.Header[random.Next(PinHeader.Contacts)] = random.Next(4) switch { 0 => null, int level => level - 2 };
        }
        switch (random.Next(5))
        {
            case 0:
                computer.WritePort(random.Next(-4, 5), random.Next(-T3.TryteMax, T3.TryteMax + 1));
                break;
            case 1:
                computer.WritePort(117, random.Next(-1, 2));
                break;
            case 2:
                computer.WritePort(random.Next(2) == 0 ? 119 : 120, random.Next(-2, 20));
                break;
            case 3:
                computer.WritePort(121, random.Next(-40, 41));
                break;
            default:
                computer.WritePort(116, random.Next(-13, 14));
                break;
        }
    }

    private static Computer Copy(Computer computer)
    {
        Computer copy = Asm.NewComputer();
        Snapshot.Copy(computer, copy);
        return copy;
    }
}
