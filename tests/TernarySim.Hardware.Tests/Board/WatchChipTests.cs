using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The bus watcher in gates against its rules in the machine: every register, in every single clock cycle.</summary>
public sealed class WatchChipTests
{
    [Fact]
    public void Chip_and_device_agree_in_every_cycle()
    {
        int hits = 0;
        Parallel.For(0, 16, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) => Interlocked.Add(ref hits, new WatchBench(seed).Run(6_000)));
        Assert.True(hits > 1_000, $"Only {hits} hits.");
    }

    [Fact]
    public void The_switches_in_the_circuit_do_the_same_as_the_gates()
    {
        Assert.True(new WatchBench(3, transistors: true).Run(1_500) > 10);
    }
}

internal sealed class WatchBench
{
    private static readonly Lazy<Design> Circuit = new(CreateCircuit);

    private readonly Random _random;
    private readonly int _seed;
    private readonly WatchDevice _model = new Computer(new ComputerOptions()).Watcher;
    private readonly ICircuitSimulator _chip;
    private readonly WatchTransfer _registers;
    private readonly WatchDevice _loaded = new Computer(new ComputerOptions()).Watcher;

    public WatchBench(int seed, bool transistors = false)
    {
        _seed = seed;
        _random = new Random(seed);
        IMacroBehavior None(InstanceNode node)
        {
            throw new InvalidOperationException("The chip has no part without a circuit.");
        }
        _chip = transistors ? new TransistorSimulator(Circuit.Value, None) : new CircuitSimulator(Circuit.Value, None);
        _registers = new WatchTransfer(_chip, _loaded, "watch");
        foreach (string name in new[] { "A", "SIZE", "RW", "VALUE" })
        {
            _chip.Set(name, 0);
        }
        foreach (string name in new[] { "READY", "SELECT", "SPACE", "LENT", "CODE", "RETIRE", "HALTED", "DRIVE", "RST" })
        {
            _chip.Set(name, -1);
        }
        _registers.Load();
        _chip.Settle();
    }

    /// <returns>How many transfers touched a place.</returns>
    public int Run(int cycles)
    {
        int hits = 0;
        int register = 0;
        WatchPins pins = default;
        bool mine = false;
        int value = 0;
        for (int i = 0; i < cycles; i++)
        {
            string place = $"seed {_seed}, cycle {i}";
            if (_random.Next(50) == 0)
            {
                // The model takes over for a moment.
                _registers.Store();
                Assert.Equal(_model.State, _loaded.State);
                _registers.Load();
            }
            if (pins.IsReady || pins.Direction == 0)
            {
                mine = _random.Next(5) == 0;
                register = _random.Next(-4, 5);
                bool isPort = mine || _random.Next(6) == 0;
                bool lent = !isPort && _random.Next(4) == 0;
                int direction = _random.Next(-1, 2);
                int address = mine ? WatchDevice.Base + register : Address();
                pins = new WatchPins(address, isPort ? 2 : direction > 0 || lent ? _random.Next(1, 4) : _random.Next(1, 3), direction, isPort, false, lent, false, false, IsCode: !isPort && !lent && direction > 0 && _random.Next(3) == 0);
                value = mine ? Value(register) : _random.Next(-T3.WordMax, T3.WordMax + 1);
            }
            pins = pins with { IsReady = _random.Next(3) > 0, Retires = _random.Next(2) == 0, Sleeps = _random.Next(4) == 0 };
            Cycle(pins, mine, register, value, place);
            hits = _model.State.Hit.IsThere ? hits + 1 : hits;
        }
        return hits;
    }

    private static Design CreateCircuit()
    {
        ModuleBuilder b = new ModuleBuilder("WatchBench");
        Sig bus = b.Wire("bus", 18);
        Sig address = b.Input("A", 18);
        Sig Yes(string name)
        {
            return b.Input(name, 1, NetRole.Control, true);
        }
        ModuleInstance chip = b.Add(WatchChip.Module.Value, "watch",
            ("REG", address[0..2]), ("SELECT", Yes("SELECT")), ("RW", b.Input("RW")), ("READY", Yes("READY")), ("D", bus), ("A", address), ("SIZE", b.Input("SIZE")),
            ("SPACE", Yes("SPACE")), ("LENT", Yes("LENT")), ("CODE", Yes("CODE")), ("RETIRE", Yes("RETIRE")), ("HALTED", Yes("HALTED")));
        b.DriveBus("driver", bus, Yes("DRIVE"), b.Input("VALUE", 18));
        b.Output("BUS", bus);
        b.Output("IRQ", chip["IRQ"]);
        return Design.Elaborate(b.Build());
    }

    private int Address()
    {
        return _random.Next(8) switch
        {
            0 => T3.WordMax - _random.Next(4),
            1 => -T3.WordMax + _random.Next(4),
            2 => _random.Next(-T3.WordMax, T3.WordMax + 1),
            _ => _random.Next(-20, 20),
        };
    }

    private int Value(int register)
    {
        return register switch
        {
            // Mostly it goes on running, and the counters keep what they have.
            -4 => (_random.Next(8) == 0 ? _random.Next(-1, 2) : 1) + (3 * _random.Next(-1, 2)) + (_random.Next(8) == 0 ? 9 : 0),
            -2 or -1 => Address(),
            _ => _random.Next(-T3.WordMax, T3.WordMax + 1),
        };
    }

    private void Cycle(in WatchPins pins, bool mine, int register, int value, string place)
    {
        _chip.Set("A", pins.Address);
        _chip.Set("SIZE", pins.Size - 2);
        _chip.Set("RW", pins.Direction);
        _chip.Set("SPACE", pins.IsPort ? -1 : 1);
        _chip.Set("READY", pins.IsReady ? 1 : -1);
        _chip.Set("LENT", pins.IsLent ? 1 : -1);
        _chip.Set("CODE", pins.IsCode ? 1 : -1);
        _chip.Set("RETIRE", pins.Retires ? 1 : -1);
        _chip.Set("HALTED", pins.Sleeps ? 1 : -1);
        _chip.Set("SELECT", mine ? 1 : -1);
        _chip.Set("DRIVE", pins.Direction < 0 ? 1 : -1);
        _chip.Set("VALUE", value);
        _chip.Settle();
        Assert.False(_chip.HasConflict, place);
        if (mine && pins.Direction > 0)
        {
            Assert.True(_model.Read(register) == _chip.Get("BUS"), $"{place}: register {register} should be {_model.Read(register)} and is {_chip.Get("BUS")}.");
        }
        Assert.True(_model.Asks == _chip.Get("IRQ") > 0, place);
        _chip.Step();
        _model.Clock(pins);
        if (mine && pins.Direction < 0 && pins.IsReady)
        {
            _model.Write(register, value);
        }
        WatchState chip = _registers.Read();
        if (_model.State != chip)
        {
            Assert.Fail($"{place}: should be {_model.State} and is {chip}.");
        }
    }
}
