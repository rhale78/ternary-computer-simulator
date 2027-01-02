using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Machine;
using TernarySim.Tests;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The binary coprocessor in gates against the device of the fast engine: every register, in every single clock cycle.</summary>
public sealed class BinaryChipTests
{
    [Fact]
    public void Chip_and_device_agree_in_every_cycle()
    {
        int orders = 0;
        Parallel.For(0, 16, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            BinaryBench bench = new BinaryBench(seed);
            bench.Run(15_000, handOver: false);
            Interlocked.Add(ref orders, bench.Orders);
        });
        Assert.True(orders > 8_000, $"Only {orders} orders.");
    }

    [Fact]
    public void They_can_take_over_from_each_other_at_any_time()
    {
        Parallel.For(100, 108, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) => new BinaryBench(seed).Run(8_000, handOver: true));
    }

    [Fact]
    public void The_switches_in_the_circuit_do_the_same_as_the_gates()
    {
        BinaryBench bench = new BinaryBench(7, transistors: true);
        bench.Run(2_000, handOver: true);
        Assert.True(bench.Orders > 50, $"Only {bench.Orders} orders.");
    }

    /// <summary>The results of C#, not those of the other half of this work.</summary>
    [Fact]
    public void The_gates_calculate_as_other_computers_do()
    {
        Parallel.For(0, 4, (int part) =>
        {
            Random random = new Random(part);
            BinaryBench bench = new BinaryBench(part);
            for (int i = 0; i < 600; i++)
            {
                int order = BinaryOrders.All[i % BinaryOrders.All.Length];
                uint a = BinaryOrders.Value(random);
                uint b = BinaryOrders.Value(random);
                (uint A, uint High, bool Carry, bool Overflow, uint Before) result = bench.Calculate(order, a, b);
                (uint A, uint? High, bool Carry, bool Overflow) expected = BinaryOrders.Expect(order, a, b, result.Before);
                Assert.Equal((order, a, b, expected.A, expected.High ?? result.Before, expected.Carry, expected.Overflow), (order, a, b, result.A, result.High, result.Carry, result.Overflow));
            }
        });
    }
}

/// <summary>The chip on one computer, the device on another. They get the same accesses.</summary>
internal sealed class BinaryBench
{
    private static readonly Lazy<Design> Circuit = new(CreateCircuit);

    private readonly Random _random;
    private readonly int _seed;
    private readonly Computer _board = new Computer(new ComputerOptions());
    private readonly Computer _model = new Computer(new ComputerOptions());
    private readonly ICircuitSimulator _chip;
    private readonly BinaryTransfer _binary;

    public BinaryBench(int seed, bool transistors = false)
    {
        _seed = seed;
        _random = new Random(seed);
        IMacroBehavior None(InstanceNode node)
        {
            throw new InvalidOperationException("The chip has no part without a circuit.");
        }
        _chip = transistors ? new TransistorSimulator(Circuit.Value, None) : new CircuitSimulator(Circuit.Value, None);
        _binary = new BinaryTransfer(_chip, _board.Binary, "binary");
        foreach ((string name, int value) in new[] { ("REG", 0), ("RW", 0), ("READY", -1), ("SELECT", -1), ("DRIVE", -1), ("VALUE", 0), ("RST", -1) })
        {
            _chip.Set(name, value);
        }
        _binary.Load();
        _chip.Settle();
    }

    public int Orders { get; private set; }

    public static Design CreateCircuit()
    {
        ModuleBuilder b = new ModuleBuilder("BinaryBench");
        Sig bus = b.Wire("bus", 18);
        b.Add(BinaryChip.Module.Value, "binary",
            ("REG", b.Input("REG", 2)), ("RW", b.Input("RW")), ("READY", b.Input("READY", 1, NetRole.Control, true)), ("SELECT", b.Input("SELECT", 1, NetRole.Control, true)), ("D", bus));
        b.DriveBus("driver", bus, b.Input("DRIVE", 1, NetRole.Control, true), b.Input("VALUE", 18));
        b.Output("BUS", bus);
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
            int kind = _random.Next(_model.Binary.IsBusy ? 30 : 9);
            uint bits = BinaryOrders.Value(_random);
            (int register, int direction, int value) = kind switch
            {
                0 => (BinaryDevice.NumberPort, -1, _random.Next(-T3.WordMax, T3.WordMax + 1)),
                1 => (BinaryDevice.SecondPort, -1, _random.Next(3) == 0 ? _random.Next(-T3.WordMax, T3.WordMax + 1) : _random.Next(40)),
                2 => (_random.Next(BinaryDevice.HalfPort, BinaryDevice.SecondHalfPort + 1), -1, (int)(bits & 0xFFFF)),
                3 => (_random.Next(BinaryDevice.UpperPort, BinaryDevice.LowPort + 1), -1, BinaryOrders.Coded(bits & 0xFFFF)),
                4 => (BinaryDevice.BytesPort, -1, (int)(bits & 0xFF) + ((int)((bits >> 8) & 0xFF) * T3.TryteMod)),
                5 or 6 => (BinaryDevice.OrderPort, -1, _random.Next(-13, 14) + (27 * _random.Next(-1, 2))),
                7 => (_random.Next(-4, 5), -1, _random.Next(-T3.WordMax, T3.WordMax + 1)),
                _ => (_random.Next(-4, 5), _random.Next(2), 0),
            };
            Cycle(register, direction, value, ready: _random.Next(4) > 0, selected: _random.Next(12) > 0, place);
        }
    }

    public (uint A, uint High, bool Carry, bool Overflow, uint Before) Calculate(int order, uint a, uint b)
    {
        foreach ((int register, uint half) in new[] { (BinaryDevice.HalfPort, a >> 16), (BinaryDevice.HalfPort, a & 0xFFFF), (BinaryDevice.SecondHalfPort, b >> 16), (BinaryDevice.SecondHalfPort, b & 0xFFFF) })
        {
            Write(register, (int)half);
        }
        uint before = _binary.Read().High;
        Write(BinaryDevice.OrderPort, order);
        BinaryState state = _binary.Read();
        return (state.A, state.High, state.Carry, state.Overflow, before);
    }

    private void Write(int register, int value)
    {
        Cycle(register, -1, value, true, true, "write");
        while (_binary.IsBusy)
        {
            Cycle(0, 1, 0, true, true, $"register {register} with {value}");
        }
    }

    private void Compare(string place)
    {
        BinaryState chip = _binary.Read();
        if (_model.Binary.State != chip)
        {
            Assert.Fail($"{place}: should be {_model.Binary.State} and is {chip}.");
        }
    }

    private void Cycle(int register, int direction, int value, bool ready, bool selected, string place)
    {
        _chip.Set("REG", register);
        _chip.Set("RW", direction);
        _chip.Set("READY", ready ? 1 : -1);
        _chip.Set("SELECT", selected ? 1 : -1);
        _chip.Set("DRIVE", direction < 0 ? 1 : -1);
        _chip.Set("VALUE", value);
        _chip.Settle();
        Assert.False(_chip.HasConflict, place);
        int port = BinaryDevice.Base + register;
        if (direction > 0)
        {
            int expected = selected ? _model.ReadPort(port) : 0;
            Assert.True(expected == _chip.Get("BUS"), $"{place}: port {port} should be {expected} and is {_chip.Get("BUS")}.");
        }
        _chip.Step();
        _model.Advance(1);
        if (direction < 0 && selected && ready)
        {
            bool rests = !_model.Binary.IsBusy;
            _model.WritePort(port, value);
            Orders += rests && _model.Binary.IsBusy ? 1 : 0;
        }
        Compare(place);
    }

    /// <summary>The device on the board's computer goes on for a while, and the chip continues from there.</summary>
    private void TakeTurns()
    {
        _binary.Store();
        Assert.Equal(_model.Binary.State, _board.Binary.State);
        int cycles = _random.Next(0, 20);
        _board.Advance(cycles);
        _model.Advance(cycles);
        _binary.Load();
        _chip.Settle();
    }
}
