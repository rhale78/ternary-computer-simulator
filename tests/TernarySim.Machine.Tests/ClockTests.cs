using System.IO.Compression;
using System.Security.Cryptography;
using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>U23 on the fast engine: carries, setting, the alarm, the three ways to follow the host, and the battery.</summary>
public sealed class ClockTests
{
    private const int Second = ClockDevice.CyclesPerSecond;

    [Theory]
    [InlineData("2027-02-28 23:59:59", "2027-03-01 00:00:00")]
    [InlineData("2028-02-28 23:59:59", "2028-02-29 00:00:00")]
    [InlineData("2028-02-29 23:59:59", "2028-03-01 00:00:00")]
    [InlineData("2000-02-28 23:59:59", "2000-02-29 00:00:00")]
    [InlineData("2026-12-31 23:59:59", "2027-01-01 00:00:00")]
    [InlineData("2026-04-30 23:59:59", "2026-05-01 00:00:00")]
    [InlineData("2026-07-31 12:59:59", "2026-07-31 13:00:00")]
    [InlineData("2026-07-31 12:34:59", "2026-07-31 12:35:00")]
    public void Every_carry_is_right(string before, string after)
    {
        Computer computer = Free(out FakeTime _);
        Set(computer, before);
        // Set has used one cycle.
        computer.Advance(Second - 2);
        Assert.Equal(Text(before), Shown(computer));
        computer.Advance(1);
        Assert.Equal(Text(after), Shown(computer));
    }

    [Fact]
    public void Every_day_from_1980_to_2099_is_right()
    {
        Computer computer = Free(out FakeTime _);
        DateTime day = new(1980, 1, 1, 23, 59, 59);
        Set(computer, "1980-01-01 23:59:59");
        while (day.Year < 2100)
        {
            Assert.Equal($"{day:yyyy-MM-dd HH:mm:ss} {(int)day.DayOfWeek}", Shown(computer));
            computer.Advance(Second);
            day = day.AddDays(1);
            foreach ((int port, int value) in new[] { (75, 23), (74, 59), (73, 59) })
            {
                computer.WritePort(port, value);
            }
            computer.Advance(1);
        }
    }

    [Fact]
    public void Nothing_moves_while_a_program_holds_the_clock()
    {
        Computer computer = Free(out FakeTime _);
        Set(computer, "2026-12-31 23:59:58");
        computer.WritePort(ClockDevice.ControlPort, ClockDevice.Hold);
        computer.Advance(10L * Second);
        Assert.Equal(Text("2026-12-31 23:59:58"), Shown(computer));
        computer.WritePort(ClockDevice.ControlPort, -ClockDevice.Hold);
        // Letting go begins a whole second.
        computer.Advance(Second - 1);
        Assert.Equal(Text("2026-12-31 23:59:58"), Shown(computer));
        computer.Advance(1);
        Assert.Equal(Text("2026-12-31 23:59:59"), Shown(computer));
    }

    [Fact]
    public void Each_trit_of_the_control_word_switches_on_or_off_and_zero_leaves_it()
    {
        Computer computer = Free(out FakeTime _);
        computer.WritePort(ClockDevice.ControlPort, ClockDevice.Hold + ClockDevice.Alarm);
        Assert.Equal(ClockDevice.Hold + ClockDevice.Alarm, computer.ReadPort(ClockDevice.ControlPort));
        computer.WritePort(ClockDevice.ControlPort, ClockDevice.AlarmBank);
        Assert.Equal(ClockDevice.Hold + ClockDevice.AlarmBank + ClockDevice.Alarm, computer.ReadPort(ClockDevice.ControlPort));
        computer.WritePort(ClockDevice.ControlPort, -ClockDevice.Hold - ClockDevice.Alarm);
        Assert.Equal(ClockDevice.AlarmBank, computer.ReadPort(ClockDevice.ControlPort));
    }

    [Theory]
    [InlineData(ClockSync.Never)]
    [InlineData(ClockSync.EverySecond)]
    public void The_alarm_goes_off_once(ClockSync sync)
    {
        Computer computer = Free(out FakeTime time);
        computer.Clock.Sync = sync;
        Set(computer, "2026-12-26 13:44:58");
        SetAlarm(computer, "2026-12-26 13:45:00");
        Pass(computer, time, 1);
        Assert.Equal(ClockDevice.Alarm, computer.ReadPort(ClockDevice.ControlPort));
        Pass(computer, time, 1);
        Assert.Equal(ClockDevice.Rang, computer.ReadPort(ClockDevice.ControlPort));
        computer.WritePort(ClockDevice.ControlPort, -ClockDevice.Rang);
        Assert.Equal(0, computer.ReadPort(ClockDevice.ControlPort));
        Pass(computer, time, 5);
        Assert.Equal(0, computer.ReadPort(ClockDevice.ControlPort));
    }

    [Fact]
    public void The_alarm_goes_off_when_the_clock_is_set_past_it_and_not_when_it_is_set_back()
    {
        Computer computer = Free(out FakeTime _);
        Set(computer, "2026-12-26 13:00:00");
        SetAlarm(computer, "2026-12-26 13:45:00");
        Set(computer, "2025-01-01 00:00:00");
        computer.Advance(10);
        Assert.Equal(ClockDevice.Alarm, computer.ReadPort(ClockDevice.ControlPort));
        Set(computer, "2027-01-01 00:00:00");
        computer.Advance(10);
        Assert.Equal(ClockDevice.Rang, computer.ReadPort(ClockDevice.ControlPort));
    }

    [Fact]
    public void The_alarm_registers_can_be_read_back()
    {
        Computer computer = Free(out FakeTime _);
        SetAlarm(computer, "2031-02-03 04:05:06");
        computer.WritePort(ClockDevice.ControlPort, ClockDevice.AlarmBank);
        Assert.Equal([6, 5, 4, 3, 2, 2031, 0], new[] { 73, 74, 75, 76, 71, 70, 69 }.Select(computer.ReadPort));
    }

    [Fact]
    public void Every_second_shows_the_host_whatever_the_machine_does()
    {
        FakeTime time = new();
        Computer computer = Asm.NewComputer(time: time);
        Assert.Equal(ClockSync.EverySecond, computer.Clock.Sync);
        computer.Advance(100L * Second);
        Assert.Equal(Text("2026-12-24 13:05:09"), Shown(computer));
        time.Now += TimeSpan.FromDays(40);
        Assert.Equal(Text("2027-02-02 13:05:09"), Shown(computer));
    }

    [Fact]
    public void A_time_set_by_hand_stays_under_every_second()
    {
        FakeTime time = new();
        Computer computer = Asm.NewComputer(time: time);
        Set(computer, "2030-06-01 08:00:00");
        computer.Advance(10);
        time.Now += TimeSpan.FromSeconds(61);
        Assert.Equal(Text("2030-06-01 08:01:01"), Shown(computer));
        computer.WritePort(ClockDevice.ControlPort, ClockDevice.FollowHost);
        computer.Advance(10);
        Assert.Equal(Text("2026-12-24 13:06:10"), Shown(computer));
        Assert.Equal(TimeSpan.Zero, computer.Clock.Difference);
    }

    [Fact]
    public void Every_five_minutes_the_host_corrects_what_the_cycles_have_counted()
    {
        FakeTime time = new();
        Computer computer = Asm.NewComputer(time: time);
        computer.Clock.Sync = ClockSync.EveryFiveMinutes;
        computer.Advance(1);
        // The machine manages half of its speed.
        time.Now += TimeSpan.FromSeconds(200);
        computer.Advance(100L * Second);
        computer.Clock.SyncWhenDue();
        computer.Advance(1);
        Assert.Equal(Text("2026-12-24 13:06:49"), Shown(computer));
        time.Now += TimeSpan.FromSeconds(100);
        computer.Clock.SyncWhenDue();
        computer.Advance(1);
        Assert.Equal(Text("2026-12-24 13:10:09"), Shown(computer));
    }

    [Fact]
    public void Never_means_only_by_hand_and_the_difference_stays()
    {
        Computer computer = Free(out FakeTime time);
        Set(computer, "2026-12-24 14:05:09");
        computer.Advance(10);
        time.Now += TimeSpan.FromHours(10);
        computer.Clock.SyncWhenDue();
        computer.Advance(10);
        Assert.Equal(Text("2026-12-24 14:05:09"), Shown(computer));
        computer.Clock.SyncNow();
        computer.Advance(10);
        Assert.Equal(Text("2026-12-25 00:05:09"), Shown(computer));
    }

    [Fact]
    public void Milliseconds_count_the_real_time_in_every_mode_and_cannot_be_written()
    {
        Computer computer = Free(out FakeTime time);
        time.Now += TimeSpan.FromMilliseconds(1500);
        computer.Advance(7L * Second);
        computer.WritePort(72, 5);
        Assert.Equal(1500, computer.ReadPort(72));
    }

    [Fact]
    public void Reset_leaves_the_time_alone_but_forgets_hold_and_alarm()
    {
        Computer computer = Free(out FakeTime _);
        Set(computer, "2031-02-03 04:05:06");
        SetAlarm(computer, "2032-01-01 00:00:00");
        computer.WritePort(ClockDevice.ControlPort, ClockDevice.Hold + ClockDevice.AlarmBank);
        computer.Reset();
        Assert.Equal(0, computer.ReadPort(ClockDevice.ControlPort));
        Assert.Equal(Text("2031-02-03 04:05:06"), Shown(computer));
    }

    [Theory]
    [InlineData(ClockSync.EverySecond)]
    [InlineData(ClockSync.Never)]
    public void The_battery_carries_the_clock_over_a_night(ClockSync sync)
    {
        Computer computer = Free(out FakeTime time);
        computer.Clock.Sync = sync;
        Set(computer, "2031-02-03 04:05:06");
        computer.Advance(10);
        ClockBattery kept = computer.Clock.Battery;
        FakeTime later = new() { Now = time.Now + TimeSpan.FromHours(8) };
        Computer next = Asm.NewComputer(time: later);
        next.Clock.Sync = sync;
        next.Clock.Battery = kept;
        Assert.Equal(Text("2031-02-03 12:05:06"), Shown(next));
    }

    [Fact]
    public void Snapshots_and_copies_keep_all_of_it()
    {
        Random random = new(5);
        Computer computer = Free(out FakeTime time);
        for (int i = 0; i < 300; i++)
        {
            Disturb(computer, random);
            Computer loaded = Asm.NewComputer(time: time);
            loaded.Clock.Sync = ClockSync.Never;
            Snapshot.Restore(loaded, Snapshot.Save(computer));
            Computer copy = Asm.NewComputer(time: time);
            Snapshot.Copy(computer, copy);
            Assert.Equal(ClockSync.Never, copy.Clock.Sync);
            long cycles = random.Next(3) == 0 ? random.Next(3) : random.NextInt64(3L * Second);
            foreach (Computer each in new[] { computer, loaded, copy })
            {
                each.Advance(cycles);
            }
            Assert.Equal(computer.Clock.State, loaded.Clock.State);
            Assert.Equal(computer.Clock.State, copy.Clock.State);
            Assert.Equal((computer.Clock.Difference, computer.Clock.Difference), (loaded.Clock.Difference, copy.Clock.Difference));
        }
    }

    [Fact]
    public void It_does_not_matter_in_how_many_pieces_time_passes()
    {
        Random random = new(9);
        Computer one = Free(out FakeTime _);
        Computer other = Free(out FakeTime _);
        for (int i = 0; i < 3000; i++)
        {
            int seed = random.Next();
            Disturb(one, new Random(seed));
            Disturb(other, new Random(seed));
            int cycles = random.Next(2) == 0 ? random.Next(6) : random.Next(3 * Second);
            one.Advance(cycles);
            for (int left = cycles; left > 0;)
            {
                int piece = Math.Min(left, random.Next(4) == 0 ? 1 : random.Next(1, Second));
                other.Advance(piece);
                left -= piece;
            }
            Assert.Equal(one.Clock.State, other.Clock.State);
        }
    }

    [Fact]
    public void An_old_snapshot_takes_the_time_of_the_host()
    {
        FakeTime time = new();
        Computer old = Asm.NewComputer(time: time);
        old.Memory.Ram[12345] = 42;
        byte[] now = Snapshot.Save(old);
        byte[] data = OldSnapshots.Version10(now);
        int memory = data.Length - (2 * (MemorySystem.RamSize + MemorySystem.RomSize + MemorySystem.VramSize));
        byte[] before = [.. data.AsSpan(0, memory - ClockDevice.SavedBytes), .. data.AsSpan(memory)];
        byte[] packed = new byte[BrotliEncoder.GetMaxCompressedLength(before.Length)];
        Assert.True(BrotliEncoder.TryCompress(before, packed, out int size));
        byte[] version9 = [.. now.AsSpan(0, 4), .. BitConverter.GetBytes(9), .. BitConverter.GetBytes(before.Length), 0, 0, 0, 0,
            .. SHA256.HashData(before).AsSpan(0, 16), .. packed.AsSpan(0, size)];
        Computer computer = Free(out FakeTime other);
        Set(computer, "2031-02-03 04:05:06");
        SetAlarm(computer, "2032-01-01 00:00:00");
        computer.Advance(10);
        other.Now += TimeSpan.FromSeconds(20);
        Snapshot.Restore(computer, version9);
        Assert.Equal(42, computer.Memory.Ram[12345]);
        Assert.Equal((Text("2026-12-24 13:05:29"), 0), (Shown(computer), computer.ReadPort(ClockDevice.ControlPort)));
        Assert.Equal(TimeSpan.Zero, computer.Clock.Difference);
    }

    [Theory]
    [InlineData(ClockSync.Never)]
    [InlineData(ClockSync.EverySecond)]
    public void A_step_back_takes_the_clock_with_it(ClockSync sync)
    {
        Computer computer = Free(out FakeTime _);
        computer.Clock.Sync = sync;
        computer.Advance(Second - 600);
        Asm asm = new(computer.Memory, 1000);
        (int Port, int Value)[] orders = [(68, 1), (70, 2031), (73, 59), (68, -1), (68, 3), (75, 7), (68, 9 - 3)];
        int loop = asm.Here;
        foreach ((int port, int value) in orders)
        {
            asm.L(Op.Mov, Asm.C, 0, value).I(Op.Out, Asm.C, 0, port).I(Op.In, Asm.B, 0, 73);
        }
        asm.Jump(Op.Jmp, Cond.AL, loop);
        FastEngine engine = new(computer) { Recording = true };
        List<string> seen = [];
        for (int i = 0; i < 300; i++)
        {
            seen.Add($"{computer.Cpu.Pc} {computer.Clock.State} {computer.Clock.Difference}");
            engine.Step();
        }
        for (int i = seen.Count - 1; i >= 0; i--)
        {
            Assert.True(engine.StepBack());
            Assert.Equal(seen[i], $"{computer.Cpu.Pc} {computer.Clock.State} {computer.Clock.Difference}");
        }
    }

    /// <summary>Nonsense in the registers must neither stop the machine nor throw.</summary>
    [Fact]
    public void Nonsense_does_no_harm()
    {
        Random random = new(3);
        foreach (ClockSync sync in Enum.GetValues<ClockSync>())
        {
            Computer computer = Free(out FakeTime time);
            computer.Clock.Sync = sync;
            for (int i = 0; i < 3000; i++)
            {
                computer.WritePort(random.Next(68, 77), random.Next(-T3.WordMax, T3.WordMax + 1));
                computer.Advance(random.Next(3));
                time.Now += TimeSpan.FromSeconds(random.Next(3));
                _ = computer.Clock.Battery;
                _ = computer.Clock.Now;
                _ = Enumerable.Range(68, 9).Select(computer.ReadPort).ToArray();
            }
        }
    }

    private static Computer Free(out FakeTime time)
    {
        time = new FakeTime();
        Computer computer = Asm.NewComputer(time: time);
        computer.Clock.Sync = ClockSync.Never;
        return computer;
    }

    private static void Pass(Computer computer, FakeTime time, int seconds)
    {
        time.Now += TimeSpan.FromSeconds(seconds);
        computer.Advance(((long)seconds * Second) + 5);
    }

    /// <summary>Hold, seven registers, let go: what a kernel does.</summary>
    private static void Set(Computer computer, string text)
    {
        DateTime time = DateTime.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        computer.WritePort(ClockDevice.ControlPort, ClockDevice.Hold - ClockDevice.AlarmBank);
        WriteFields(computer, time);
        computer.WritePort(69, (int)time.DayOfWeek);
        computer.WritePort(ClockDevice.ControlPort, -ClockDevice.Hold);
        computer.Advance(1);
    }

    private static void SetAlarm(Computer computer, string text)
    {
        computer.WritePort(ClockDevice.ControlPort, ClockDevice.AlarmBank);
        WriteFields(computer, DateTime.Parse(text, System.Globalization.CultureInfo.InvariantCulture));
        computer.WritePort(ClockDevice.ControlPort, ClockDevice.Alarm - ClockDevice.AlarmBank);
    }

    private static void WriteFields(Computer computer, DateTime time)
    {
        (int Port, int Value)[] fields = [(70, time.Year), (71, time.Month), (76, time.Day), (75, time.Hour), (74, time.Minute), (73, time.Second)];
        foreach ((int port, int value) in fields)
        {
            computer.WritePort(port, value);
        }
    }

    private static string Shown(Computer computer)
    {
        int[] v = new[] { 70, 71, 76, 75, 74, 73, 69 }.Select(computer.ReadPort).ToArray();
        return $"{v[0]:0000}-{v[1]:00}-{v[2]:00} {v[3]:00}:{v[4]:00}:{v[5]:00} {v[6]}";
    }

    private static string Text(string time)
    {
        return $"{time} {(int)DateTime.Parse(time, System.Globalization.CultureInfo.InvariantCulture).DayOfWeek}";
    }

    private static void Disturb(Computer computer, Random random)
    {
        int port = random.Next(68, 77);
        computer.WritePort(port, port switch
        {
            68 => random.Next(-121, 122),
            70 => random.Next(2026, 2030),
            71 => random.Next(1, 13),
            76 => random.Next(27, 32),
            _ => random.Next(-2, 62),
        });
    }
}
