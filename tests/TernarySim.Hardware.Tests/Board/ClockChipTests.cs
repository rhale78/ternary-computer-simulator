using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The clock chip in gates against the device of the fast engine, compared in every single clock cycle.</summary>
public sealed class ClockChipTests
{
    [Fact]
    public void Chip_and_device_agree_in_every_cycle()
    {
        int seconds = 0;
        int years = 0;
        int alarms = 0;
        Parallel.For(0, 24, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            ClockBench bench = new ClockBench(seed);
            bench.Run(10_000, handOver: false);
            Interlocked.Add(ref seconds, bench.Seconds);
            Interlocked.Add(ref years, bench.Years);
            Interlocked.Add(ref alarms, bench.Alarms);
        });
        Assert.True(seconds > 2000, $"Only {seconds} seconds.");
        Assert.True(years > 20, $"Only {years} turns of the year.");
        Assert.True(alarms > 50, $"Only {alarms} alarms.");
    }

    [Fact]
    public void They_can_take_over_from_each_other_at_any_time()
    {
        Parallel.For(100, 112, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) => new ClockBench(seed).Run(6_000, handOver: true));
    }

    [Fact]
    public void The_switches_in_the_circuit_do_the_same_as_the_gates()
    {
        ClockBench bench = new ClockBench(7, transistors: true);
        bench.Run(3_000, handOver: true);
        Assert.True(bench.Seconds > 20, $"Only {bench.Seconds} seconds.");
    }

    [Fact]
    public void Every_end_of_a_month_from_1980_to_2099_is_right_in_the_gates()
    {
        ClockBench bench = new ClockBench(1);
        for (DateTime day = new DateTime(1980, 1, 1).AddDays(-1); day.Year < 2099; day = day.AddDays(1).AddMonths(1).AddDays(-1))
        {
            // On the day before the last one, on the last one, and in years that are multiples of 100 there is only 2000.
            foreach (DateTime from in new[] { day.AddDays(-1), day })
            {
                Assert.Equal(ClockFields.From(from.AddDays(1)), bench.AfterMidnight(ClockFields.From(from.AddHours(23).AddMinutes(59).AddSeconds(59))));
            }
        }
    }

    /// <summary>What comes from the host arrives a few cycles later than in the fast engine, but it arrives.</summary>
    [Fact]
    public void Under_every_second_both_show_the_host_and_keep_a_difference()
    {
        ClockBench bench = new ClockBench(3);
        bench.FollowHost();
        Random random = new Random(8);
        for (int i = 0; i < 400; i++)
        {
            switch (random.Next(4))
            {
                case 0:
                    bench.Pass(TimeSpan.FromSeconds(random.Next(100_000)));
                    break;
                case 1:
                    bench.SetByHand(new DateTime(1980, 1, 1).AddSeconds(random.NextInt64(3_700_000_000)));
                    break;
                case 2 when random.Next(5) == 0:
                    bench.Write(ClockDevice.ControlPort, ClockDevice.FollowHost);
                    break;
                default:
                    bench.Pass(TimeSpan.FromSeconds(1));
                    break;
            }
            bench.Settle();
            bench.Compare($"step {i}");
        }
    }

    [Fact]
    public void Sync_now_reaches_the_chip()
    {
        ClockBench bench = new ClockBench(4);
        bench.SetByHand(new DateTime(2030, 1, 1));
        bench.Pass(TimeSpan.FromHours(3));
        Assert.Equal(2030, bench.Chip.Time.Year);
        Assert.Equal(0, bench.Chip.Time.Hour);
        bench.SyncNow();
        bench.Settle();
        Assert.Equal((2030, 3), (bench.Chip.Time.Year, bench.Chip.Time.Hour));
    }
}

/// <summary>The chip on one computer, the device on another. They get the same accesses.</summary>
internal sealed class ClockBench
{
    private static readonly Lazy<Design> Circuit = new(CreateCircuit);

    private readonly Random _random;
    private readonly int _seed;
    private readonly MovingTime _time = new MovingTime();
    private readonly Computer _board;
    private readonly Computer _model;
    private readonly ICircuitSimulator _chip;
    private readonly ClockTransfer _clock;

    public ClockBench(int seed, bool transistors = false)
    {
        _seed = seed;
        _random = new Random(seed);
        _board = new Computer(new ComputerOptions { Time = _time });
        _model = new Computer(new ComputerOptions { Time = _time });
        foreach (Computer each in new[] { _board, _model })
        {
            each.Clock.Sync = ClockSync.Never;
        }
        IMacroBehavior Macro(InstanceNode node)
        {
            return new TimeReceiverBehavior(_board.Clock);
        }
        _chip = transistors ? new TransistorSimulator(Circuit.Value, Macro) : new CircuitSimulator(Circuit.Value, Macro);
        _clock = new ClockTransfer(_chip, _board.Clock, "clock");
        _chip.Set("REG", 0);
        _chip.Set("RW", 0);
        _chip.Set("READY", -1);
        _chip.Set("SELECT", -1);
        _chip.Set("DRIVE", -1);
        _chip.Set("VALUE", 0);
        _clock.Load();
        _chip.Settle();
    }

    public int Seconds { get; private set; }

    public int Years { get; private set; }

    public int Alarms { get; private set; }

    public ClockState Chip => _clock.Read();

    public void Run(int cycles, bool handOver)
    {
        for (int i = 0; i < cycles; i++)
        {
            if (_random.Next(60) == 0)
            {
                Wind();
            }
            if (handOver && _random.Next(100) == 0)
            {
                TakeTurns();
            }
            int register = _random.Next(-4, 5);
            int direction = _random.Next(12) == 0 ? -1 : _random.Next(2);
            // Not the order to follow the host: its result comes a cycle later in the chip.
            int value = register == -4 ? _random.Next(-40, 41) : _random.Next(3) == 0 ? _random.Next(-T3.WordMax, T3.WordMax + 1) : _random.Next(0, 60);
            if (register == -4 && _random.Next(2) == 0)
            {
                value = -ClockDevice.Hold;
            }
            Cycle(register, direction, value, ready: _random.Next(3) > 0, selected: _random.Next(10) > 0, $"seed {_seed}, cycle {i}");
        }
    }

    public ClockFields AfterMidnight(ClockFields before)
    {
        _board.Clock.State = new ClockState { Time = before, Left = 1 };
        _clock.Load();
        _chip.Settle();
        _chip.Step();
        return Chip.Time;
    }

    public void FollowHost()
    {
        _board.Clock.Sync = ClockSync.EverySecond;
        _model.Clock.Sync = ClockSync.EverySecond;
        Settle();
    }

    public void SyncNow()
    {
        _board.Clock.SyncNow();
        _model.Clock.SyncNow();
    }

    public void Pass(TimeSpan time)
    {
        _time.Now += time;
    }

    public void SetByHand(DateTime time)
    {
        Write(ClockDevice.ControlPort, ClockDevice.Hold - ClockDevice.AlarmBank);
        ClockFields fields = ClockFields.From(time);
        (int Port, int Value)[] orders = [(70, fields.Year), (71, fields.Month), (76, fields.Day), (69, fields.Weekday), (75, fields.Hour), (74, fields.Minute), (73, fields.Second)];
        foreach ((int port, int value) in orders)
        {
            Write(port, value);
        }
        Write(ClockDevice.ControlPort, -ClockDevice.Hold);
        Settle();
        Compare($"set to {time}");
    }

    public void Write(int port, int value)
    {
        Cycle(port - ClockDevice.Base, -1, value, ready: true, selected: true, "write", compares: false);
    }

    /// <summary>What comes from outside needs up to three cycles.</summary>
    public void Settle()
    {
        for (int i = 0; i < 4; i++)
        {
            Cycle(0, 0, 0, ready: false, selected: false, "settle", compares: false);
        }
    }

    public void Compare(string place)
    {
        Assert.True(_model.Clock.State == _clock.Read(), $"{place}: should be {_model.Clock.State} and is {_clock.Read()}.");
        Assert.Equal(_model.Clock.Difference, _board.Clock.Difference);
    }

    private static Design CreateCircuit()
    {
        ModuleBuilder b = new ModuleBuilder("ClockBench");
        Sig bus = b.Wire("bus", 18);
        b.Add(ClockChip.Module.Value, "clock",
            ("REG", b.Input("REG", 2)), ("RW", b.Input("RW")), ("READY", b.Input("READY", 1, NetRole.Control, true)), ("SELECT", b.Input("SELECT", 1, NetRole.Control, true)), ("D", bus));
        b.DriveBus("driver", bus, b.Input("DRIVE", 1, NetRole.Control, true), b.Input("VALUE", 18));
        b.Output("BUS", bus);
        return Design.Elaborate(b.Build());
    }

    private void Cycle(int register, int direction, int value, bool ready, bool selected, string place, bool compares = true)
    {
        _chip.Set("REG", register);
        _chip.Set("RW", direction);
        _chip.Set("READY", ready ? 1 : -1);
        _chip.Set("SELECT", selected ? 1 : -1);
        _chip.Set("DRIVE", direction < 0 ? 1 : -1);
        _chip.Set("VALUE", value);
        _chip.Settle();
        Assert.False(_chip.HasConflict, place);
        int port = ClockDevice.Base + register;
        ClockState before = _model.Clock.State;
        if (compares && direction > 0 && selected)
        {
            int expected = _model.ReadPort(port);
            Assert.True(expected == _chip.Get("BUS"), $"{place}: port {port} should be {expected} and is {_chip.Get("BUS")}.");
        }
        _chip.Step();
        _model.Advance(1);
        if (direction < 0 && selected && ready)
        {
            _model.WritePort(port, value);
        }
        if (compares)
        {
            Compare(place);
            Seconds += before.Left == 1 ? 1 : 0;
            Years += _model.Clock.State.Time.Year == before.Time.Year + 1 ? 1 : 0;
            Alarms += _model.Clock.State.Rang && !before.Rang ? 1 : 0;
        }
    }

    /// <summary>Puts both shortly before the next second, often one with many carries, and sometimes with an alarm close by.</summary>
    private void Wind()
    {
        ClockState state = _model.Clock.State;
        DateTime day = new DateTime(1980, 1, 1).AddDays(_random.Next(43_000));
        day = _random.Next(3) switch { 0 => new DateTime(day.Year, 12, 31), 1 => new DateTime(day.Year, day.Month, 1).AddMonths(1).AddDays(-1), _ => day };
        day = day.AddSeconds(_random.Next(3) == 0 ? _random.Next(86_400) : 86_399);
        state.Time = ClockFields.From(day);
        state.Left = _random.Next(1, 12);
        state.IsHeld = false;
        if (_random.Next(2) == 0)
        {
            state.Alarm = ClockFields.From(day.AddSeconds(_random.Next(-1, 3))) with { Weekday = 0 };
            state.IsArmed = true;
        }
        _model.Clock.State = state;
        _board.Clock.State = state;
        _clock.Load();
        _chip.Settle();
    }

    /// <summary>The device on the board's computer goes on for a while, and the chip continues from there.</summary>
    private void TakeTurns()
    {
        _clock.Store();
        Assert.Equal(_model.Clock.State, _board.Clock.State);
        int cycles = _random.Next(0, 300);
        _board.Advance(cycles);
        _model.Advance(cycles);
        _clock.Load();
        _chip.Settle();
    }
}

/// <summary>A clock on the wall that only moves when the test says so.</summary>
internal sealed class MovingTime : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new DateTimeOffset(2026, 12, 24, 13, 5, 9, TimeSpan.Zero);

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override DateTimeOffset GetUtcNow()
    {
        return Now;
    }

    public override long GetTimestamp()
    {
        return Now.UtcTicks;
    }
}
