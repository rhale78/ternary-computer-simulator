using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Hardware.Cpu;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The network controller in gates against the device of the fast engine, compared in every single clock cycle.</summary>
public sealed class NetworkChipTests
{
    [Fact]
    public void Chip_and_device_agree_in_every_cycle()
    {
        int fetched = 0;
        int sent = 0;
        int lost = 0;
        int wrong = 0;
        Parallel.For(0, 40, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            NetworkBench bench = new NetworkBench(seed);
            bench.Run(20_000, handOver: false);
            Interlocked.Add(ref fetched, bench.Fetched);
            Interlocked.Add(ref sent, bench.Sent);
            Interlocked.Add(ref lost, bench.Lost);
            Interlocked.Add(ref wrong, bench.Wrong);
        });
        Assert.True(fetched > 500, $"Only {fetched} fetched.");
        Assert.True(sent > 500, $"Only {sent} sent.");
        Assert.True(lost > 100, $"Only {lost} lost.");
        Assert.True(wrong > 100, $"Only {wrong} wrong.");
    }

    [Fact]
    public void They_can_take_over_from_each_other_in_the_middle_of_a_frame()
    {
        int handOvers = 0;
        Parallel.For(100, 130, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            NetworkBench bench = new NetworkBench(seed);
            bench.Run(12_000, handOver: true);
            Interlocked.Add(ref handOvers, bench.BusyHandOvers);
        });
        Assert.True(handOvers > 500, $"Only {handOvers} hand-overs during a frame.");
    }

    [Fact]
    public void The_switches_in_the_circuit_do_the_same_as_the_gates()
    {
        NetworkBench bench = new NetworkBench(7, transistors: true);
        bench.Run(12_000, handOver: true);
        Assert.True(bench.Fetched > 3, $"Only {bench.Fetched} fetched.");
    }

    [Fact]
    public void The_longest_frame_goes_out_and_comes_in()
    {
        NetworkBench bench = new NetworkBench(1);
        bench.Longest();
    }

    [Fact]
    public void Every_module_is_small_enough_to_look_at()
    {
        Queue<ModuleDef> pending = new Queue<ModuleDef>([NetworkChip.Module.Value]);
        HashSet<string> seen = new HashSet<string>();
        List<string> macros = [];
        while (pending.TryDequeue(out ModuleDef? module))
        {
            if (module.VectorOf is not null || !seen.Add(module.Name))
            {
                continue;
            }
            Assert.InRange(module.Instances.Count, 3, 40);
            Assert.True(module.Doc.Length > 100, $"{module.Name} explains too little.");
            macros.AddRange(module.Instances.Select((InstanceDef i) => i.Cell).OfType<MacroDef>().Select((MacroDef m) => m.Name));
            foreach (ModuleDef part in module.Instances.Select((InstanceDef i) => i.Cell).OfType<ModuleDef>())
            {
                pending.Enqueue(part);
            }
        }
        // Only the memory for whole frames is not made of gates.
        Assert.Equal(["NetworkMemory"], macros);
    }
}

/// <summary>
/// The chip with its socket on one computer, the device on another. Both get the same accesses and the same frames from outside.
/// </summary>
internal sealed class NetworkBench
{
    private static readonly Lazy<Design> Circuit = new(CreateCircuit);

    private readonly Random _random;
    private readonly int _seed;
    private readonly Computer _board = new Computer(new ComputerOptions { WaitStates = 0 });
    private readonly Computer _model = new Computer(new ComputerOptions { WaitStates = 0 });
    private readonly ICircuitSimulator _chip;
    private readonly NetworkTransfer _transfer;
    private int _cycle;

    /// <summary>The processor of this bench has let go of the bus.</summary>
    private bool _isLent;

    public NetworkBench(int seed, bool transistors = false)
    {
        _seed = seed;
        _random = new Random(seed);
        IMacroBehavior Macro(InstanceNode node)
        {
            return node.Cell.Name == "NetworkMemory" ? new NetworkMemoryBehavior(_board) : new NetworkSocketBehavior(_board);
        }
        _chip = transistors ? new Circuits.Transistors.TransistorSimulator(Circuit.Value, Macro) : new CircuitSimulator(Circuit.Value, Macro);
        _transfer = new NetworkTransfer(_chip, _board.Network, "chip");
        for (int i = 0; i < 3000; i++)
        {
            int value = i % 40 == 0 ? _random.Next(0, 4) : _random.Next(-9841, 9842);
            _board.Memory.WriteTryte(i, value);
            _model.Memory.WriteTryte(i, value);
        }
        foreach (Computer computer in Both)
        {
            computer.Network.Cable.Station = 2;
        }
    }

    public int Fetched { get; private set; }

    public int Sent { get; private set; }

    public int Lost { get; private set; }

    public int Wrong { get; private set; }

    public int BusyHandOvers { get; private set; }

    private Computer[] Both => [_board, _model];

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
            RandomCycle();
        }
        Finish();
    }

    public void Longest()
    {
        short[] frame = [.. Enumerable.Range(0, NetworkPort.MaxFrame).Select((int i) => (short)(i == 0 ? 0 : (i * 37) - 5000))];
        frame = [.. frame, NetworkPort.CheckOf(frame)];
        foreach (Computer computer in Both)
        {
            computer.Network.Cable.Receive(frame);
        }
        Cycle(1, -1, 500);
        Cycle(2, -1, NetworkPort.MaxFrame);
        Cycle(0, -1, 1);
        // The copy over the bus comes first, five bursts and the pauses between them.
        for (int i = 0; i < 3700; i++)
        {
            Cycle(3, 0, 0);
        }
        Assert.Equal(1, Sent);
        Assert.Equal(364, Cycle(2, 1, 0));
        Cycle(1, -1, 20_000);
        Cycle(0, -1, -1);
        for (int i = 0; i < 700; i++)
        {
            Cycle(3, 0, 0);
        }
        short[] fetched = new short[364];
        _board.Memory.ReadBlock(20_000, fetched);
        Assert.Equal(frame, fetched);
        Finish();
    }

    private static Design CreateCircuit()
    {
        ModuleBuilder b = new ModuleBuilder("NetworkBench");
        Sig bus = b.Wire("bus", 27);
        Sig direction = b.Wire("direction", 1, NetRole.Control);
        Sig held = b.Input("LENT", 1, NetRole.Control, true);
        Sig incoming = b.Wire("incoming", 1);
        Sig carrier = b.Wire("carrier", 1, NetRole.Control, true);
        Sig station = b.Wire("station", 3);
        ModuleInstance chip = b.Add(NetworkChip.Module.Value, "chip",
            ("REG", b.Input("REG", 2)), ("SELECT", b.Input("SELECT", 1, NetRole.Control, true)), ("RW", direction), ("READY", b.Input("READY", 1, NetRole.Control, true)),
            ("HOLD_IN", b.Const(-1, 1)), ("HLDA_IN", held), ("LENT", held), ("D", bus), ("RX", incoming), ("RX_ON", carrier), ("STATION", station));
        ModuleInstance socket = b.Add(NetworkChip.Socket, "socket", ("TX", chip["TX"]), ("TX_ON", chip["TX_ON"]));
        b.Drive(incoming, socket["RX"]);
        b.Drive(carrier, socket["RX_ON"]);
        b.Drive(station, socket["STATION"]);
        b.DriveBus("direction_driver", direction, b.Not("not_lent", held), b.Input("RW"));
        b.DriveBus("driver", bus[0..18], b.Input("DRIVE", 1, NetRole.Control, true), b.Input("VALUE", 18));
        b.DriveBus("memory", bus, b.Input("ANSWERS", 1, NetRole.Control, true), Sig.Concat(b.Input("LANE0", 9), b.Input("LANE1", 9), b.Input("LANE2", 9)));
        b.Output("BUS", bus[0..18]);
        b.Output("BUS2", bus[18..27]);
        b.Output("DIRECTION", direction, NetRole.Control);
        b.Output("ADDRESS", chip["A"], NetRole.Address);
        b.Output("SIZE", chip["SIZE"], NetRole.Control);
        b.Output("HOLD", chip["HOLD_OUT"], NetRole.Control, true);
        b.Output("LINE", chip["TX"]);
        b.Output("IRQ", chip["IRQ"]);
        b.Output("DROP", chip["DROP"]);
        return Design.Elaborate(b.Build());
    }

    private void Finish()
    {
        Assert.Equal(_model.Network.Cable.Damaged, _board.Network.Cable.Damaged);
        Assert.Equal(_model.Memory.Ram, _board.Memory.Ram);
    }

    private void RandomCycle()
    {
        int register = _random.Next(3) == 0 ? 0 : _random.Next(-4, 5);
        int direction = _random.Next(12) == 0 ? -1 : _random.Next(25) == 0 ? 1 : 0;
        int value = register switch
        {
            0 => _random.Next(-1, 2) + (3 * _random.Next(-2, 3)),
            1 => _random.Next(12) == 0 ? _random.Next(-T3.WordMax, T3.WordMax) : _random.Next(0, 70) * 40,
            2 => _random.Next(12) == 0 ? _random.Next(-9841, 9842) : _random.Next(0, 40),
            _ => _random.Next(-9841, 9842),
        };
        if (register == 0 && direction < 0 && _random.Next(6) != 0)
        {
            direction = 0;
        }
        Cycle(register, direction, value, _random.Next(3) > 0, _random.Next(10) > 0);
    }

    /// <returns>What was on the bus.</returns>
    private int Cycle(int register, int direction, int value, bool ready = true, bool selected = true)
    {
        _isLent = _chip.Get("HOLD") > 0 && (_isLent || _random.Next(3) == 0);
        if (_isLent)
        {
            // The processor waits with everything until it has the bus again.
            (direction, selected, ready) = (0, false, true);
        }
        bool owns = _model.Network.Copy.Owns;
        _chip.Set("LENT", _isLent ? 1 : -1);
        _chip.Set("ANSWERS", -1);
        _chip.Set("REG", register);
        _chip.Set("RW", direction);
        _chip.Set("READY", ready ? 1 : -1);
        _chip.Set("SELECT", selected ? 1 : -1);
        _chip.Set("DRIVE", direction < 0 ? 1 : -1);
        _chip.Set("VALUE", value);
        _chip.Settle();
        string place = $"seed {_seed}, cycle {_cycle++}";
        int address = _chip.Get("ADDRESS");
        if (owns && _chip.Get("DIRECTION") > 0)
        {
            // The memory of this bench.
            _chip.Set("ANSWERS", 1);
            for (int lane = 0; lane < 3; lane++)
            {
                _chip.Set("LANE" + lane, _board.Memory.ReadTryte(address + lane));
            }
            _chip.Settle();
        }
        int bus = _chip.Get("BUS");
        Assert.True(_model.Network.Line == _chip.Get("LINE"), $"{place}: the line should be at {_model.Network.Line}.");
        Assert.True(_model.Network.Interrupt == _chip.Get("IRQ") > 0, $"{place}: the interrupt line should be {_model.Network.Interrupt}.");
        Assert.False(_chip.HasConflict);
        if (direction > 0 && selected && (ready || register != 4))
        {
            int expected = _model.ReadPort(NetworkPort.Base + register);
            Assert.True(expected == bus, $"{place}: register {register} should be {expected} and is {bus}.");
            Wrong += register == 4 ? T3.Mask(expected, 13) : 0;
            Lost += register == 4 ? T3.Shr(expected, 3) : 0;
        }
        bool drop = _chip.Get("DROP") > 0;
        bool changed = false;
        _model.Memory.ChangedByChip = (int _, int _) => changed = true;
        if (owns && _chip.Get("DIRECTION") < 0)
        {
            int[] trytes = [T3.Lo(bus), T3.Hi(bus), _chip.Get("BUS2")];
            for (int lane = 0; lane < 2 + _chip.Get("SIZE"); lane++)
            {
                _board.Memory.WriteTryte(address + lane, trytes[lane]);
            }
        }
        int way = _model.Network.Copy.Direction;
        _chip.Step();
        Pass(_model, _isLent);
        if (direction < 0 && selected && ready)
        {
            _model.WritePort(NetworkPort.Base + register, value);
        }
        Assert.True(drop == changed, $"{place}: the chip says {(drop ? "" : "not ")}that it writes.");
        Fetched += way < 0 && _model.Network.Copy.Direction == 0 ? 1 : 0;
        Assert.Equal(_model.Network.Copy.ToString(), _transfer.ReadCopy().ToString());
        NetworkState expectedState = _model.Network.State;
        NetworkState state = _transfer.Read();
        Assert.True(expectedState == state, $"{place}: should be {expectedState} and is {state}.");
        while (_model.Network.Cable.TryTakeSent(out short[]? frame))
        {
            Assert.True(_board.Network.Cable.TryTakeSent(out short[]? other), $"{place}: the chip has not sent its frame.");
            Assert.Equal(frame, other);
            Sent++;
        }
        Assert.False(_board.Network.Cable.TryTakeSent(out _), $"{place}: the chip has sent too much.");
        return bus;
    }

    private void FromOutside()
    {
        int choice = _random.Next(12);
        int count = _random.Next(1, 5);
        int station = _random.Next(3) == 0 ? _random.Next(0, 14) : 2;
        short[] frame = [.. Enumerable.Range(0, _random.Next(1, 12)).Select((int i) => (short)(i == 0 ? _random.Next(8) == 0 ? 27 : _random.Next(0, 3) : _random.Next(-9841, 9842)))];
        frame = [.. frame, (short)(NetworkPort.CheckOf(frame) + (choice == 11 && Math.Abs((int)NetworkPort.CheckOf(frame)) < 9000 ? 3 : 0))];
        foreach (Computer computer in Both)
        {
            if (choice == 0)
            {
                computer.Network.Cable.Station = station;
                continue;
            }
            for (int i = 0; i < count; i++)
            {
                computer.Network.Cable.Receive(frame);
            }
        }
    }

    /// <summary>The device on the board's computer goes on for a while, and the chip continues from there.</summary>
    private void TakeTurns()
    {
        BusyHandOvers += _transfer.IsBusy ? 1 : 0;
        _transfer.Store();
        Assert.Equal(_model.Network.State, _board.Network.State);
        int cycles = _random.Next(0, 300);
        Assert.Equal(_model.Network.Copy.ToString(), _board.Network.Copy.ToString());
        for (int i = 0; i < cycles; i++)
        {
            Pass(_board, _board.Network.Copy.Wants);
            Pass(_model, _model.Network.Copy.Wants);
        }
        _isLent = _model.Network.Copy.Owns;
        _transfer.Load();
        _chip.Settle();
    }

    /// <summary>One cycle on a computer whose processor does nothing.</summary>
    private static void Pass(Computer computer, bool lent)
    {
        bool begins = lent && !computer.Network.Copy.Owns;
        computer.IsLent = lent;
        computer.Advance(1);
        if (begins)
        {
            computer.GrantBus();
        }
    }
}
