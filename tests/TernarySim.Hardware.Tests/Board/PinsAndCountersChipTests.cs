using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The chips with the pins and the counters in gates against the devices of the fast engine, compared in every single clock cycle.</summary>
public sealed class PinsAndCountersChipTests
{
    [Fact]
    public void Chips_and_devices_agree_in_every_cycle()
    {
        int changes = 0;
        int ends = 0;
        int requests = 0;
        Parallel.For(0, 32, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            PinsBench bench = new PinsBench(seed);
            bench.Run(12_000, handOver: false);
            Interlocked.Add(ref changes, bench.Changes);
            Interlocked.Add(ref ends, bench.Ends);
            Interlocked.Add(ref requests, bench.Requests);
        });
        Assert.True(changes > 1000, $"Only {changes} changes read.");
        Assert.True(ends > 1000, $"Only {ends} ends read.");
        Assert.True(requests > 1000, $"Only {requests} requests.");
    }

    [Fact]
    public void They_can_take_over_from_each_other_at_any_time()
    {
        int busy = 0;
        Parallel.For(100, 124, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            PinsBench bench = new PinsBench(seed);
            bench.Run(8_000, handOver: true);
            Interlocked.Add(ref busy, bench.BusyHandOvers);
        });
        Assert.True(busy > 200, $"Only {busy} hand-overs while something moved.");
    }

    [Fact]
    public void The_switches_in_the_circuit_do_the_same_as_the_gates()
    {
        PinsBench bench = new PinsBench(7, transistors: true);
        bench.Run(6_000, handOver: true);
        Assert.True(bench.Ends > 20, $"Only {bench.Ends} ends.");
    }

    [Fact]
    public void Every_module_is_small_enough_to_look_at()
    {
        Queue<ModuleDef> pending = new Queue<ModuleDef>([PinsChip.Module.Value, CounterChip.Module.Value]);
        HashSet<string> seen = new HashSet<string>();
        while (pending.TryDequeue(out ModuleDef? module))
        {
            // The sign of a sum comes from the library of the processor, where it has two parts.
            if (module.VectorOf is not null || module == TernarySim.Hardware.Datapath.Words.SumSign() || !seen.Add(module.Name))
            {
                continue;
            }
            Assert.True(module.Instances.Count is >= 3 and <= 40, $"{module.Name} has {module.Instances.Count} parts.");
            Assert.True(module.Doc.Length > 100, $"{module.Name} explains too little.");
            Assert.DoesNotContain(module.Instances, (InstanceDef i) => i.Cell is MacroDef);
            foreach (ModuleDef part in module.Instances.Select((InstanceDef i) => i.Cell).OfType<ModuleDef>())
            {
                pending.Enqueue(part);
            }
        }
        Assert.True(seen.Count > 12);
    }
}

/// <summary>Both chips with their header on one computer, both devices on another. They get the same accesses and the same levels from outside.</summary>
internal sealed class PinsBench
{
    private static readonly Lazy<Design> Circuit = new(CreateCircuit);

    private readonly Random _random;
    private readonly int _seed;
    private readonly Computer _board = new Computer(new ComputerOptions());
    private readonly Computer _model = new Computer(new ComputerOptions());
    private readonly ICircuitSimulator _chip;
    private readonly PinsTransfer _pins;
    private readonly CounterTransfer _counters;

    public PinsBench(int seed, bool transistors = false)
    {
        _seed = seed;
        _random = new Random(seed);
        IMacroBehavior Macro(InstanceNode node)
        {
            return new PinSwitchesBehavior(_board);
        }
        _chip = transistors ? new TransistorSimulator(Circuit.Value, Macro) : new CircuitSimulator(Circuit.Value, Macro);
        _pins = new PinsTransfer(_chip, _board.Pins, "pins");
        _counters = new CounterTransfer(_chip, _board.Counters, "counters");
    }

    public int Changes { get; private set; }

    public int Ends { get; private set; }

    public int Requests { get; private set; }

    public int BusyHandOvers { get; private set; }

    public void Run(int cycles, bool handOver)
    {
        for (int i = 0; i < cycles; i++)
        {
            if (_random.Next(12) == 0)
            {
                int contact = _random.Next(PinHeader.Contacts);
                int? level = _random.Next(4) switch { 0 => null, int value => value - 2 };
                _board.Header[contact] = level;
                _model.Header[contact] = level;
            }
            if (handOver && _random.Next(100) == 0)
            {
                TakeTurns();
            }
            Cycle(i);
        }
    }

    private static Design CreateCircuit()
    {
        ModuleBuilder b = new ModuleBuilder("PinsBench");
        Sig bus = b.Wire("bus", 18);
        (string Port, Sig Value)[] port = [("REG", b.Input("REG", 2)), ("RW", b.Input("RW")), ("READY", b.Input("READY", 1, NetRole.Control, true))];
        Sig a = b.Wire("a", 9);
        Sig other = b.Wire("b", 9);
        Sig incoming = b.Wire("in", 3);
        ModuleInstance pins = b.Add(PinsChip.Module.Value, "pins", [.. port, ("SELECT", b.Input("SELECT_PINS", 1, NetRole.Control, true)), ("D", bus[0..9]), ("A", a), ("B", other)]);
        ModuleInstance counters = b.Add(CounterChip.Module.Value, "counters",
            [.. port, ("SELECT", b.Input("SELECT_COUNTERS", 1, NetRole.Control, true)), ("D", bus), ("IN", incoming)]);
        b.Add(PinsChip.Header.Value, "header", ("A", a), ("B", other), ("DRIVES_A", pins["DRIVES_A"]), ("DRIVES_B", pins["DRIVES_B"]), ("OUT", counters["OUT"]), ("IN", incoming));
        b.DriveBus("driver", bus, b.Input("DRIVE", 1, NetRole.Control, true), b.Input("VALUE", 18));
        b.Output("BUS", bus);
        b.Output("WIRES_A", a);
        b.Output("WIRES_B", other);
        b.Output("OUT", counters["OUT"]);
        b.Output("PINS_IRQ", pins["IRQ"]);
        b.Output("COUNTERS_IRQ", counters["IRQ"]);
        return Design.Elaborate(b.Build());
    }

    private void Cycle(int number)
    {
        bool counters = _random.Next(2) == 0;
        int register = _random.Next(-4, 5);
        int direction = _random.Next(6) == 0 ? -1 : _random.Next(2);
        bool ready = _random.Next(3) > 0;
        bool selected = _random.Next(10) > 0;
        int value = !counters ? _random.Next(-T3.WordMax, T3.WordMax + 1) : register switch
        {
            2 or 3 => _random.Next(30) == 0 ? _random.Next(-T3.WordMax, T3.WordMax + 1) : _random.Next(-1, 25),
            4 => _random.Next(-40, 41),
            _ => _random.Next(-13, 14),
        };
        if (direction < 0 && _random.Next(counters ? 4 : 2) != 0)
        {
            direction = 0;
        }
        _chip.Set("REG", register);
        _chip.Set("RW", direction);
        _chip.Set("READY", ready ? 1 : -1);
        _chip.Set("SELECT_PINS", selected && !counters ? 1 : -1);
        _chip.Set("SELECT_COUNTERS", selected && counters ? 1 : -1);
        _chip.Set("DRIVE", direction < 0 ? 1 : -1);
        _chip.Set("VALUE", value);
        _chip.Settle();
        string place = $"seed {_seed}, cycle {number}";
        Assert.True(_model.Pins.Interrupt == _chip.Get("PINS_IRQ") > 0, $"{place}: the interrupt line of the pins should be {_model.Pins.Interrupt}.");
        Assert.True(_model.Counters.Interrupt == _chip.Get("COUNTERS_IRQ") > 0, $"{place}: the interrupt line of the counters should be {_model.Counters.Interrupt}.");
        Assert.Equal(_model.Pins.Wires, T3.Join(_chip.Get("WIRES_A"), _chip.Get("WIRES_B")));
        Assert.Equal(_model.Counters.Out(0) + (3 * _model.Counters.Out(1)) + (9 * _model.Counters.Out(2)), _chip.Get("OUT"));
        Assert.False(_chip.HasConflict, place);
        Requests += (_model.Pins.Interrupt ? 1 : 0) + (_model.Counters.Interrupt ? 1 : 0);
        int port = (counters ? CounterDevice.Base : PinsDevice.Base) + register;
        if (direction > 0 && selected)
        {
            int expected = _model.ReadPort(port);
            Assert.True(expected == _chip.Get("BUS"), $"{place}: port {port} should be {expected} and is {_chip.Get("BUS")}.");
            Changes += port is 2 or -3 && expected != 0 ? 1 : 0;
            Ends += port == 116 && expected != 0 ? 1 : 0;
        }
        _chip.Step();
        _model.Advance(1);
        if (direction < 0 && selected && ready)
        {
            _model.WritePort(port, value);
        }
        Assert.True(_model.Pins.State == _pins.Read(), $"{place}: should be {_model.Pins.State} and is {_pins.Read()}.");
        Assert.True(_model.Counters.State == _counters.Read(), $"{place}: should be {_model.Counters.State} and is {_counters.Read()}.");
    }

    /// <summary>The devices on the board's computer go on for a while, and the chips continue from there.</summary>
    private void TakeTurns()
    {
        BusyHandOvers += _pins.IsBusy || _counters.IsBusy ? 1 : 0;
        _pins.Store();
        _counters.Store();
        Assert.Equal(_model.Pins.State, _board.Pins.State);
        Assert.Equal(_model.Counters.State, _board.Counters.State);
        int cycles = _random.Next(0, 300);
        _board.Advance(cycles);
        _model.Advance(cycles);
        _pins.Load();
        _counters.Load();
        _chip.Settle();
    }
}
