using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Tests;

namespace TernarySim.Machine.Tests;

/// <summary>The binary coprocessor U27 as the fast engine has it, seen through its ports.</summary>
public sealed class BinaryChipTests
{
    private static BinaryDevice Chip()
    {
        return new Computer(new ComputerOptions()).Binary;
    }

    /// <summary>Waits for the end and returns how many cycles that took.</summary>
    private static int Finish(BinaryDevice chip)
    {
        int cycles = 0;
        for (; T3.GetTrit(chip.Read(0), 3) > 0; cycles++)
        {
            chip.Advance(1);
            Assert.True(cycles < 100, "It never ends.");
        }
        return cycles;
    }

    private static int Write(BinaryDevice chip, int register, int value)
    {
        chip.Write(register, value);
        return Finish(chip);
    }

    private static void Set(BinaryDevice chip, int halfPort, uint value)
    {
        Assert.Equal(13, Write(chip, halfPort, (int)(value >> 16)));
        Assert.Equal(13, Write(chip, halfPort, (int)(value & 0xFFFF)));
    }

    /// <summary>A as two halves. It is the same afterwards.</summary>
    private static uint Get(BinaryDevice chip)
    {
        Assert.Equal(18, Write(chip, 0, BinaryDevice.ToHalf));
        uint upper = (uint)chip.Read(1);
        Write(chip, 0, BinaryDevice.ToHalf);
        return (upper << 16) | (uint)chip.Read(1);
    }

    [Fact]
    public void Every_order_gives_what_other_computers_calculate()
    {
        Random random = new Random(1);
        BinaryDevice chip = Chip();
        uint high = 0;
        for (int i = 0; i < 20_000; i++)
        {
            int order = BinaryOrders.All[i % BinaryOrders.All.Length];
            uint a = BinaryOrders.Value(random);
            uint b = BinaryOrders.Value(random);
            Set(chip, BinaryDevice.HalfPort, a);
            Set(chip, BinaryDevice.SecondHalfPort, b);
            high = chip.State.High;
            (uint A, uint? High, bool Carry, bool Overflow) expected = BinaryOrders.Expect(order, a, b, high);
            int cycles = Write(chip, 0, order);
            int steps = order switch
            {
                BinaryDevice.Multiply or BinaryDevice.Divide or BinaryDevice.ToNumber => 32,
                BinaryDevice.ToHalf => 16,
                BinaryDevice.ShiftLeft or BinaryDevice.ShiftRight or BinaryDevice.ShiftSigned or BinaryDevice.Rotate => (int)(b % 32),
                _ => 0,
            };
            string what = $"order {order} with {a:X8} and {b:X8}";
            Assert.Equal((what, steps + 2), (what, cycles));
            int status = chip.Read(0);
            Assert.Equal((what, -1), (what, T3.GetTrit(status, 3)));
            Assert.Equal((what, Math.Sign((int)expected.A), expected.Carry ? 1 : 0, expected.Overflow ? 1 : 0), (what, T3.GetTrit(status, 0), T3.GetTrit(status, 1), T3.GetTrit(status, 2)));
            Assert.Equal((what, expected.High ?? high), (what, chip.State.High));
            if (order == BinaryDevice.ToNumber && !expected.Overflow)
            {
                Assert.Equal((what, (int)a), (what, chip.Read(1)));
            }
            if (order == BinaryDevice.Copy)
            {
                Write(chip, 0, BinaryDevice.Xor);
                expected.A = 0;
            }
            Assert.Equal((what, expected.A), (what, Get(chip)));
        }
    }

    [Theory]
    [InlineData(BinaryDevice.NumberPort)]
    [InlineData(BinaryDevice.SecondPort)]
    public void A_ternary_number_becomes_twos_complement(int port)
    {
        Random random = new Random(2);
        BinaryDevice chip = Chip();
        foreach (int number in Enumerable.Range(-20, 41).Concat([T3.WordMax, -T3.WordMax, 65535, 65536]).Concat(Enumerable.Range(0, 2000).Select((int _) => random.Next(-T3.WordMax, T3.WordMax + 1))))
        {
            Assert.Equal(20, Write(chip, port, number));
            Assert.Equal((uint)number, port == BinaryDevice.NumberPort ? chip.State.A : chip.State.B);
        }
    }

    [Fact]
    public void The_bits_can_be_read_and_written_as_trits()
    {
        Random random = new Random(3);
        BinaryDevice chip = Chip();
        for (int i = 0; i < 1000; i++)
        {
            uint value = BinaryOrders.Value(random);
            chip.Write(BinaryDevice.LowPort, BinaryOrders.Coded(value & 0xFFFF));
            chip.Write(BinaryDevice.UpperPort, BinaryOrders.Coded(value >> 16));
            Assert.Equal(value, chip.State.A);
            Assert.False(chip.IsBusy);
            Assert.Equal(BinaryOrders.Coded(value & 0xFFFF), chip.Read(BinaryDevice.LowPort));
            Assert.Equal(BinaryOrders.Coded(value >> 16), chip.Read(BinaryDevice.UpperPort));
        }
        chip.Write(BinaryDevice.LowPort, -T3.WordMax);
        Assert.Equal(0u, chip.State.A & 0xFFFF);
    }

    /// <summary>A program waits while STATUS is above 0. Bits that were written directly must not look like work, whatever the sign of A is.</summary>
    [Theory]
    [InlineData(BinaryDevice.LowPort)]
    [InlineData(BinaryDevice.UpperPort)]
    public void After_a_reset_written_bits_look_finished(int port)
    {
        BinaryDevice chip = Chip();
        chip.Write(port, 1);
        Assert.Equal(-BinaryDevice.StateTrit + 1, chip.Read(0));
    }

    /// <summary>A damaged file may say what no chip can be in the middle of. The two engines would go different ways from there.</summary>
    [Theory]
    [InlineData(2, 1, 5)]
    [InlineData(2, 0, 5)]
    [InlineData(2, -9, 5)]
    [InlineData(2, -2, 40)]
    [InlineData(2, 7, 0)]
    [InlineData(1, 7, 33)]
    [InlineData(-2, -8, 6)]
    [InlineData(-1, -8, 3)]
    [InlineData(4, 7, 3)]
    public void A_moment_that_cannot_be_starts_as_after_a_reset(int phase, int job, int count)
    {
        Computer one = new Computer(new ComputerOptions());
        one.Binary.State = new BinaryState { A = 7, Phase = (BinaryPhase)phase, Job = job, Count = count };
        Computer two = new Computer(new ComputerOptions());
        Snapshot.Restore(two, Snapshot.Save(one));
        Assert.Equal(new BinaryState(), two.Binary.State);
    }

    [Fact]
    public void Two_bytes_go_into_a_checksum_in_twelve_cycles()
    {
        Random random = new Random(4);
        BinaryDevice chip = Chip();
        uint sum = uint.MaxValue;
        Set(chip, BinaryDevice.HalfPort, sum);
        for (int i = 0; i < 2000; i++)
        {
            byte one = (byte)(i < 256 ? i : random.Next(256));
            byte two = (byte)random.Next(256);
            Assert.Equal(12, Write(chip, BinaryDevice.BytesPort, one + (two * T3.TryteMod)));
            sum = BinaryOrders.Crc(sum, one, two);
            Assert.Equal(sum, chip.State.A);
        }
    }

    [Fact]
    public void While_it_works_nothing_can_be_written_and_wrong_orders_start_nothing()
    {
        BinaryDevice chip = Chip();
        Assert.Equal(0, chip.Read(0));
        Assert.Equal(32, chip.Read(BinaryDevice.BitsPort));
        chip.Write(BinaryDevice.NumberPort, 1000);
        for (int register = -4; register <= 4; register++)
        {
            chip.Write(register, 5);
        }
        Finish(chip);
        Assert.Equal((1000u, 0u), (chip.State.A, chip.State.B));
        for (int order = -13; order <= 13; order++)
        {
            chip.Write(0, order);
            Assert.Equal((order, BinaryOrders.All.Contains(order)), (order, chip.IsBusy));
            Finish(chip);
        }
        chip.Write(BinaryDevice.BitsPort, 7);
        Assert.False(chip.IsBusy);
    }

    /// <summary>In the middle of a division the machine is saved, loaded into another one, and both go on.</summary>
    [Fact]
    public void A_saved_moment_has_the_work_in_it()
    {
        Computer one = new Computer(new ComputerOptions());
        Write(one.Binary, BinaryDevice.NumberPort, T3.WordMax);
        Write(one.Binary, BinaryDevice.SecondPort, 12345);
        one.Binary.Write(0, BinaryDevice.Divide);
        one.Binary.Advance(13);
        Computer two = new Computer(new ComputerOptions());
        Snapshot.Restore(two, Snapshot.Save(one));
        Assert.Equal(one.Binary.State, two.Binary.State);
        Assert.True(two.Binary.IsBusy);
        Finish(two.Binary);
        Assert.Equal(((uint)(T3.WordMax / 12345), (uint)(T3.WordMax % 12345)), (two.Binary.State.A, two.Binary.State.High));
    }
}
