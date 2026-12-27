using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The serial chip in gates against the device of the fast engine, compared in every single clock cycle.</summary>
public sealed class SerialChipTests
{
    [Fact]
    public void Chip_and_device_agree_in_every_cycle()
    {
        int received = 0;
        int lost = 0;
        int wrong = 0;
        Parallel.For(0, 40, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            SerialBench bench = new SerialBench(seed);
            bench.Run(20_000, handOver: false);
            Interlocked.Add(ref received, bench.Received);
            Interlocked.Add(ref lost, bench.Lost);
            Interlocked.Add(ref wrong, bench.Wrong);
        });
        Assert.True(received > 1000, $"Only {received} received.");
        Assert.True(lost > 100, $"Only {lost} lost.");
        Assert.True(wrong > 100, $"Only {wrong} wrong.");
    }

    [Fact]
    public void They_can_take_over_from_each_other_in_the_middle_of_a_character()
    {
        int handOvers = 0;
        Parallel.For(100, 130, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            SerialBench bench = new SerialBench(seed);
            bench.Run(12_000, handOver: true);
            Interlocked.Add(ref handOvers, bench.BusyHandOvers);
        });
        Assert.True(handOvers > 500, $"Only {handOvers} hand-overs during a character.");
    }

    [Fact]
    public void The_switches_in_the_circuit_do_the_same_as_the_gates()
    {
        SerialBench bench = new SerialBench(7, transistors: true);
        bench.Run(12_000, handOver: true);
        Assert.True(bench.Received > 3, $"Only {bench.Received} received.");
    }

    [Fact]
    public void Every_module_is_small_enough_to_look_at()
    {
        Queue<ModuleDef> pending = new Queue<ModuleDef>([SerialChip.Module.Value]);
        HashSet<string> seen = new HashSet<string>();
        while (pending.TryDequeue(out ModuleDef? module))
        {
            if (module.VectorOf is not null || !seen.Add(module.Name))
            {
                continue;
            }
            Assert.InRange(module.Instances.Count, 3, 40);
            Assert.True(module.Doc.Length > 100, $"{module.Name} explains too little.");
            Assert.DoesNotContain(module.Instances, (InstanceDef i) => i.Cell is MacroDef);
            foreach (ModuleDef part in module.Instances.Select((InstanceDef i) => i.Cell).OfType<ModuleDef>())
            {
                pending.Enqueue(part);
            }
        }
        Assert.True(seen.Count > 10);
    }
}

/// <summary>
/// The chip with its socket on one computer, the device on another. Both get the same accesses and the same characters from outside.
/// </summary>
internal sealed class SerialBench
{
    private static readonly Lazy<Design> Circuit = new(CreateCircuit);

    private readonly Random _random;
    private readonly int _seed;
    private readonly Computer _board = new Computer(new ComputerOptions());
    private readonly Computer _model = new Computer(new ComputerOptions());
    private readonly ICircuitSimulator _chip;
    private readonly SerialTransfer _transfer;

    public SerialBench(int seed, bool transistors = false)
    {
        _seed = seed;
        _random = new Random(seed);
        IMacroBehavior Macro(InstanceNode node)
        {
            return new SerialSocketBehavior(_board);
        }
        _chip = transistors ? new Circuits.Transistors.TransistorSimulator(Circuit.Value, Macro) : new CircuitSimulator(Circuit.Value, Macro);
        _transfer = new SerialTransfer(_chip, _board.Serial, "chip");
    }

    public int Received { get; private set; }

    public int Lost { get; private set; }

    public int Wrong { get; private set; }

    public int BusyHandOvers { get; private set; }

    public void Run(int cycles, bool handOver)
    {
        for (int i = 0; i < cycles; i++)
        {
            if (_random.Next(150) == 0)
            {
                FromOutside();
            }
            if (handOver && _random.Next(200) == 0)
            {
                TakeTurns();
            }
            Cycle(i);
        }
        Assert.Equal(_model.Serial.Cable.Damaged, _board.Serial.Cable.Damaged);
    }

    private static Design CreateCircuit()
    {
        ModuleBuilder b = new ModuleBuilder("SerialBench");
        Sig bus = b.Wire("bus", 9);
        Sig incoming = b.Wire("incoming", 1);
        Sig sense = b.Wire("sense", 1);
        ModuleInstance chip = b.Add(SerialChip.Module.Value, "chip",
            ("REG", b.Input("REG", 2)), ("SELECT", b.Input("SELECT", 1, NetRole.Control, true)), ("RW", b.Input("RW")), ("READY", b.Input("READY", 1, NetRole.Control, true)),
            ("D", bus), ("RX", incoming), ("SENSE", sense));
        ModuleInstance socket = b.Add(SerialChip.Socket, "socket", ("TX", chip["TX"]), ("RATE", chip["RATE"]));
        b.Drive(incoming, socket["RX"]);
        b.Drive(sense, socket["SENSE"]);
        b.DriveBus("driver", bus, b.Input("DRIVE", 1, NetRole.Control, true), b.Input("VALUE", 9));
        b.Output("BUS", bus);
        b.Output("LINE", chip["TX"]);
        b.Output("IRQ", chip["IRQ"]);
        return Design.Elaborate(b.Build());
    }

    private void Cycle(int number)
    {
        int register = _random.Next(3) == 0 ? 0 : _random.Next(-4, 5);
        int direction = _random.Next(40) == 0 ? -1 : _random.Next(25) == 0 ? 1 : 0;
        bool ready = _random.Next(3) > 0;
        bool selected = _random.Next(10) > 0;
        int value = register switch
        {
            2 => _random.Next(40) == 0 ? _random.Next(-9841, 9842) : _random.Next(1, 40),
            3 => _random.Next(5) == 0 ? _random.Next(-9841, 9842) : _random.Next(2),
            _ => _random.Next(-9841, 9842),
        };
        if (register == 2 && direction < 0 && _random.Next(6) != 0)
        {
            direction = 0;
        }
        _chip.Set("REG", register);
        _chip.Set("RW", direction);
        _chip.Set("READY", ready ? 1 : -1);
        _chip.Set("SELECT", selected ? 1 : -1);
        _chip.Set("DRIVE", direction < 0 ? 1 : -1);
        _chip.Set("VALUE", value);
        _chip.Settle();
        string place = $"seed {_seed}, cycle {number}";
        Assert.True(_model.Serial.Line == _chip.Get("LINE"), $"{place}: the line should be at {_model.Serial.Line}.");
        Assert.True(_model.Serial.Interrupt == _chip.Get("IRQ") > 0, $"{place}: the interrupt line should be {_model.Serial.Interrupt}.");
        Assert.False(_chip.HasConflict);
        if (direction > 0 && selected && register >= 0)
        {
            if (ready || register is 1 or 2 or 3)
            {
                int expected = _model.ReadPort(SerialPort.Base + register);
                Assert.True(expected == _chip.Get("BUS"), $"{place}: register {register} should be {expected} and is {_chip.Get("BUS")}.");
                Received += register == 0 && expected != 0 ? 1 : 0;
                Wrong += register == 4 ? T3.Mask(expected, 13) : 0;
                Lost += register == 4 ? T3.Shr(expected, 3) : 0;
            }
        }
        _chip.Step();
        _model.Advance(1);
        if (direction < 0 && selected && ready)
        {
            _model.WritePort(SerialPort.Base + register, value);
        }
        SerialState expectedState = _model.Serial.State;
        SerialState state = _transfer.Read();
        Assert.True(expectedState == state, $"{place}: should be {expectedState} and is {state}.");
        while (_model.Serial.Cable.TryTakeSent(out short tryte))
        {
            Assert.True(_board.Serial.Cable.TryTakeSent(out short other), $"{place}: the chip has not sent {tryte}.");
            Assert.Equal(tryte, other);
        }
        Assert.False(_board.Serial.Cable.TryTakeSent(out _), $"{place}: the chip has sent too much.");
    }

    private void FromOutside()
    {
        int choice = _random.Next(12);
        int value = _random.Next(-T3.TryteMax, T3.TryteMax + 1);
        int count = _random.Next(1, 7);
        SerialPlug plug = _random.Next(4) switch { 0 => SerialPlug.None, 1 => SerialPlug.Loopback, _ => SerialPlug.Cable };
        foreach (Computer computer in new[] { _board, _model })
        {
            SerialCable cable = computer.Serial.Cable;
            if (choice < 3)
            {
                cable.Plug = plug;
            }
            else if (choice < 9)
            {
                for (int i = 0; i < count; i++)
                {
                    cable.Receive(value + i);
                }
            }
            else
            {
                cable.ReceiveFrame((3 * value) + 1);
            }
        }
    }

    /// <summary>The device on the board's computer goes on for a while, and the chip continues from there.</summary>
    private void TakeTurns()
    {
        BusyHandOvers += _transfer.IsBusy ? 1 : 0;
        _transfer.Store();
        Assert.Equal(_model.Serial.State, _board.Serial.State);
        int cycles = _random.Next(0, 500);
        _board.Advance(cycles);
        _model.Advance(cycles);
        _transfer.Load();
        _chip.Settle();
    }
}
