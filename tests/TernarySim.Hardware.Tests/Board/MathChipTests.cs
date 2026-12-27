using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Machine;
using TernarySim.Tests;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The math chip in gates against the device of the fast engine: every register, in every single clock cycle.</summary>
public sealed class MathChipTests
{
    [Fact]
    public void Chip_and_device_agree_in_every_cycle()
    {
        int orders = 0;
        Parallel.For(0, 24, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            MathBench bench = new MathBench(seed);
            bench.Run(20_000, handOver: false);
            Interlocked.Add(ref orders, bench.Orders);
        });
        Assert.True(orders > 10_000, $"Only {orders} orders.");
    }

    [Fact]
    public void They_can_take_over_from_each_other_at_any_time()
    {
        Parallel.For(100, 112, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) => new MathBench(seed).Run(10_000, handOver: true));
    }

    [Fact]
    public void The_switches_in_the_circuit_do_the_same_as_the_gates()
    {
        MathBench bench = new MathBench(7, transistors: true);
        bench.Run(3_000, handOver: true);
        Assert.True(bench.Orders > 100, $"Only {bench.Orders} orders.");
    }

    /// <summary>The numbers and results of the software, not of the other half of this work.</summary>
    [Fact]
    public void The_gates_give_the_trits_of_the_software()
    {
        (int A, int B)[] pairs = MathOrders.Pairs(new Random(11), 6000).ToArray();
        Parallel.For(0, 4, (int part) =>
        {
            MathBench bench = new MathBench(part);
            for (int i = part; i < pairs.Length; i += 4)
            {
                int order = MathOrders.All[(i / 4) % MathOrders.All.Length];
                (int a, int b) = pairs[i];
                Assert.Equal((order, a, b, MathOrders.Expect(order, a, b)), (order, a, b, bench.Calculate(order, a, b)));
            }
        });
    }
}

/// <summary>The chip on one computer, the device on another. They get the same accesses.</summary>
internal sealed class MathBench
{
    private static readonly Lazy<Design> Circuit = new(CreateCircuit);

    private readonly Random _random;
    private readonly int _seed;
    private readonly Computer _board = new Computer(new ComputerOptions());
    private readonly Computer _model = new Computer(new ComputerOptions());
    private readonly ICircuitSimulator _chip;
    private readonly MathTransfer _math;
    private readonly (int A, int B)[] _pairs;

    public MathBench(int seed, bool transistors = false)
    {
        _seed = seed;
        _random = new Random(seed);
        _pairs = MathOrders.Pairs(_random, 500).ToArray();
        IMacroBehavior None(InstanceNode node)
        {
            throw new InvalidOperationException("The chip has no part without a circuit.");
        }
        _chip = transistors ? new TransistorSimulator(Circuit.Value, None) : new CircuitSimulator(Circuit.Value, None);
        _math = new MathTransfer(_chip, _board.MathChip, "math");
        foreach ((string name, int value) in new[] { ("REG", 0), ("RW", 0), ("READY", -1), ("SELECT", -1), ("DRIVE", -1), ("VALUE", 0), ("POWER", 1), ("RST", -1) })
        {
            _chip.Set(name, value);
        }
        _math.Load();
        _chip.Settle();
    }

    public int Orders { get; private set; }

    public static Design CreateCircuit()
    {
        ModuleBuilder b = new ModuleBuilder("MathBench");
        Sig bus = b.Wire("bus", 18);
        ModuleInstance chip = b.Add(MathChip.Module.Value, "math",
            ("REG", b.Input("REG", 2)), ("RW", b.Input("RW")), ("READY", b.Input("READY", 1, NetRole.Control, true)), ("SELECT", b.Input("SELECT", 1, NetRole.Control, true)),
            ("POWER", b.Input("POWER", 1, NetRole.Control, true)), ("D", bus));
        b.DriveBus("driver", bus, b.Input("DRIVE", 1, NetRole.Control, true), b.Input("VALUE", 18));
        b.Output("BUS", bus);
        b.Output("DONE", chip["DONE"]);
        return Design.Elaborate(b.Build());
    }

    public void Run(int cycles, bool handOver)
    {
        for (int i = 0; i < cycles; i++)
        {
            string place = $"seed {_seed}, cycle {i}";
            if (handOver && _random.Next(20) == 0)
            {
                TakeTurns();
            }
            if (_random.Next(1000) == 0)
            {
                _model.HasMathChip = !_model.HasMathChip;
                _board.HasMathChip = _model.HasMathChip;
                _chip.Set("POWER", _model.HasMathChip ? 1 : -1);
                Cycle(0, 0, 0, ready: false, selected: false, place, compares: false);
                Compare(place);
            }
            (int a, int b) = _pairs[_random.Next(_pairs.Length)];
            int kind = _random.Next(_model.MathChip.IsBusy ? 12 : 5);
            (int register, int direction, int value) = kind switch
            {
                0 => (1, -1, _random.Next(20) == 0 ? _random.Next(-T3.WordMax, T3.WordMax + 1) : a),
                1 => (2, -1, _random.Next(20) == 0 ? _random.Next(-T3.WordMax, T3.WordMax + 1) : b),
                2 => (0, -1, _random.Next(-4, 5) + (9 * _random.Next(-1, 2))),
                3 => (_random.Next(-4, 5), -1, _random.Next(-T3.WordMax, T3.WordMax + 1)),
                _ => (_random.Next(-4, 5), _random.Next(2), 0),
            };
            Cycle(register, direction, value, ready: _random.Next(4) > 0, selected: _random.Next(12) > 0, place);
        }
    }

    public (int Result, int Status) Calculate(int order, int a, int b)
    {
        Cycle(1, -1, a, true, true, "a");
        Cycle(2, -1, b, true, true, "b");
        Cycle(0, -1, order, true, true, "order");
        while (_math.IsBusy)
        {
            Cycle(0, 1, 0, true, true, $"{order} with {a} and {b}");
        }
        return (Read(3), Read(0));
    }

    private int Read(int register)
    {
        Cycle(register, 1, 0, true, true, "read");
        return _chip.Get("BUS");
    }

    private void Compare(string place)
    {
        MathState chip = _math.Read();
        if (_model.MathChip.State != chip)
        {
            Assert.Fail($"{place}: should be {_model.MathChip.State} and is {chip}.");
        }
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
        int port = MathDevice.Base + register;
        if (compares && direction > 0)
        {
            int expected = selected ? _model.ReadPort(port) : 0;
            Assert.True(expected == _chip.Get("BUS"), $"{place}: port {port} should be {expected} and is {_chip.Get("BUS")}.");
        }
        _model.MoreInterrupts.Write(0, T3.TryteMax);
        bool done = _chip.Get("DONE") > 0;
        _chip.Step();
        _model.Advance(1);
        Assert.True(done == (_model.MoreInterrupts.Pending != 0), $"{place}: DONE is {done}.");
        if (direction < 0 && selected && ready)
        {
            bool rests = !_model.MathChip.IsBusy;
            _model.WritePort(port, value);
            Orders += rests && _model.MathChip.IsBusy ? 1 : 0;
        }
        if (compares)
        {
            Compare(place);
        }
    }

    /// <summary>The device on the board's computer goes on for a while, and the chip continues from there.</summary>
    private void TakeTurns()
    {
        _math.Store();
        Assert.Equal(_model.MathChip.State, _board.MathChip.State);
        int cycles = _random.Next(0, 20);
        _board.Advance(cycles);
        _model.Advance(cycles);
        _math.Load();
        _chip.Settle();
    }
}
