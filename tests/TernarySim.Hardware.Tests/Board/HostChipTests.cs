using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The host bridge in gates against the device of the fast engine, compared in every single clock cycle.</summary>
public sealed class HostChipTests
{
    private const int Block = 3000;
    private const int Text = 3100;

    [Fact]
    public void Chip_and_device_agree_in_every_cycle()
    {
        int requests = 0;
        Parallel.For(0, 30, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            HostChipBench bench = new HostChipBench(seed);
            bench.Run(3000, handOver: false);
            Interlocked.Add(ref requests, bench.Requests);
        });
        Assert.True(requests > 1000, $"Only {requests} requests.");
    }

    [Fact]
    public void They_can_take_over_from_each_other_at_any_time()
    {
        int rings = 0;
        Parallel.For(100, 120, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            HostChipBench bench = new HostChipBench(seed);
            bench.Run(3000, handOver: true);
            Interlocked.Add(ref rings, bench.HandOversWhileItRings);
        });
        Assert.True(rings > 20, $"Only {rings} hand-overs while the interrupt line was up.");
    }

    [Fact]
    public void The_switches_in_the_circuit_do_the_same_as_the_gates()
    {
        HostChipBench bench = new HostChipBench(5, transistors: true);
        bench.Run(3000, handOver: true);
        Assert.True(bench.Requests > 30, $"Only {bench.Requests} requests.");
    }

    /// <summary>Only the word 1 is an order. Each of the 18 trits can spoil it.</summary>
    [Fact]
    public void Every_other_word_starts_nothing()
    {
        HostChipBench bench = new HostChipBench(1);
        bench.Command(0);
        bench.Command(-1);
        for (int place = 1; place < 18; place++)
        {
            bench.Command(1 + T3.Pow3(place));
            bench.Command(1 - T3.Pow3(place));
        }
        Assert.Equal(0, bench.Requests);
        bench.Command(1);
        Assert.Equal(1, bench.Requests);
    }

    /// <summary>What is behind the chip is not part of the machine. The rest is made of gates, and every part explains itself.</summary>
    [Fact]
    public void Only_the_folder_is_not_made_of_gates()
    {
        Queue<ModuleDef> pending = new Queue<ModuleDef>([HostChip.Module.Value]);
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
        Assert.Equal(["HostFolder"], macros);
    }

    /// <summary>A program on the whole board: it fills in a request, runs it, sleeps until line 4 wakes it and takes the answer.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(Computer.AllFeatures, 2)]
    public void A_request_on_the_board_answers_and_wakes_the_processor(int features, int waits)
    {
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        w.L(Op.Mov, Reg.SP, Reg.A, 60_000).L(Op.Mov, Reg.A, Reg.A, 7290).Special(Op.Mts, Reg.A, SpecialReg.Ivec);
        w.L(Op.Mov, Reg.A, Reg.A, 81).I(Op.Out, Reg.A, Reg.A, InterruptController.Base + 1);
        w.L(Op.Mov, Reg.A, Reg.A, Block).I(Op.Out, Reg.A, Reg.A, HostBridge.Base + 1);
        w.L(Op.Lda, Reg.C, Reg.A, Block + 10);
        w.Mov(Reg.A, 1).I(Op.Out, Reg.A, Reg.A, HostBridge.Base);
        w.L(Op.Lda, Reg.D, Reg.A, Block + 10).R(Op.Sei, Reg.A, (Reg)1).Halt();
        w.At(7290 - 126).L(Op.Mov, Reg.E, Reg.A, 77).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        w.Finish();
        Computer board = new Computer(new ComputerOptions { Switches = features, WaitStates = waits, Time = new FixedTime(), HostFiles = new TestFiles() });
        Lockstep.Image(image)(board.Memory);
        // Operation 5: seek handle 1 to 4321. The answer is the place.
        foreach ((int offset, int value) in new[] { (0, 5), (2, 1), (4, Text), (6, 4321), (8, 0), (10, -9) })
        {
            board.Memory.WriteBlock(Block + offset, [(short)T3.Lo(value), (short)T3.Hi(value)]);
        }
        GateEngine gates = new GateEngine(board, new CpuOptions());
        gates.Run(5000);
        Assert.Equal(Block, gates.ReadDevices().HostRequest);
        Assert.True(gates.Store());
        Assert.Equal((-9, 4321, 77), (board.Cpu.Registers[(int)Reg.C + 4], board.Cpu.Registers[(int)Reg.D + 4], board.Cpu.Registers[(int)Reg.E + 4]));
        Assert.Equal((5, 4321, Block), (board.Host.LastOperation, board.Host.LastResult, board.Host.Request));
    }
}

/// <summary>The chip on one computer, the device on another. They get the same accesses, and each has its own files with the same content.</summary>
internal sealed class HostChipBench
{
    private const int Trytes = 2000;
    private static readonly Lazy<Design> Circuit = new(CreateCircuit);

    private readonly Random _random;
    private readonly int _seed;
    private readonly Computer _board = new Computer(new ComputerOptions { HostFiles = new TestFiles() });
    private readonly Computer _model = new Computer(new ComputerOptions { HostFiles = new TestFiles() });
    private readonly ICircuitSimulator _chip;
    private readonly HostTransfer _host;

    public HostChipBench(int seed, bool transistors = false)
    {
        _seed = seed;
        _random = new Random(seed);
        IMacroBehavior Macro(InstanceNode node)
        {
            return new HostFolderBehavior(_board);
        }
        _chip = transistors ? new TransistorSimulator(Circuit.Value, Macro) : new CircuitSimulator(Circuit.Value, Macro);
        _host = new HostTransfer(_chip, _board, "host");
        for (int i = 0; i < Trytes; i++)
        {
            int value = i % 2 == 0 ? _random.Next(0, 20) : 0;
            _board.Memory.WriteTryte(i, value);
            _model.Memory.WriteTryte(i, value);
        }
        _chip.Set("REG", 0);
        _chip.Set("RW", 0);
        _chip.Set("READY", -1);
        _chip.Set("SELECT", -1);
        _chip.Set("DRIVE", -1);
        _chip.Set("VALUE", 0);
        _host.Load();
        _chip.Settle();
    }

    public int Requests { get; private set; }

    public int HandOversWhileItRings { get; private set; }

    public void Run(int cycles, bool handOver)
    {
        for (int i = 0; i < cycles; i++)
        {
            if (handOver && _random.Next(20) == 0)
            {
                TakeTurns();
            }
            int register = _random.Next(3) > 0 ? _random.Next(0, 2) : _random.Next(-4, 5);
            int value = register == 0 ? _random.Next(3) == 0 ? _random.Next(-5, 6) : 1
                : _random.Next(4) == 0 ? _random.Next(-T3.WordMax, T3.WordMax + 1) : _random.Next(0, Trytes - 20);
            Cycle(register, _random.Next(-1, 2), value, ready: _random.Next(3) > 0, selected: _random.Next(10) > 0, $"seed {_seed}, cycle {i}");
        }
    }

    public void Command(int value)
    {
        Cycle(0, -1, value, ready: true, selected: true, $"command {value}");
    }

    private static Design CreateCircuit()
    {
        ModuleBuilder b = new ModuleBuilder("HostBench");
        Sig bus = b.Wire("bus", 18);
        ModuleInstance chip = b.Add(HostChip.Module.Value, "host",
            ("REG", b.Input("REG", 2)), ("RW", b.Input("RW")), ("READY", b.Input("READY", 1, NetRole.Control, true)), ("SELECT", b.Input("SELECT", 1, NetRole.Control, true)), ("D", bus));
        b.DriveBus("driver", bus, b.Input("DRIVE", 1, NetRole.Control, true), b.Input("VALUE", 18));
        b.Output("BUS", bus);
        b.Output("IRQ", chip["IRQ"], NetRole.Control, true);
        b.Output("FLUSH", chip["FLUSH"], NetRole.Control, true);
        return Design.Elaborate(b.Build());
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
        int port = HostBridge.Base + register;
        if (direction > 0 && selected)
        {
            int expected = _model.ReadPort(port);
            int read = _chip.Get("BUS");
            // Nobody drives the bus for a register that does not exist. On the board a resistor then holds it at 0.
            Assert.True(register == 1 ? read == expected : _chip.Read(_chip.Design.Find("host").PortNets("D").ToArray()) == 0, $"{place}: port {port} should be {expected} and is {read}.");
        }
        int flushes = _model.CacheFlushes;
        bool flush = _chip.Get("FLUSH") > 0;
        _chip.Step();
        if (direction < 0 && selected && ready)
        {
            _model.WritePort(port, value);
        }
        bool ran = _model.CacheFlushes != flushes;
        Requests += ran ? 1 : 0;
        Assert.True(flush == ran, $"{place}: FLUSH should be {ran}.");
        Assert.True(_chip.Get("IRQ") > 0 == Pulsed(_model), $"{place}: IRQ should be {Pulsed(_model)}.");
        Assert.False(Pulsed(_board), $"{place}: the pulse has gone past the wire.");
        InterruptTransfer.Withdraw(_model.Interrupts, InterruptController.HostLine);
        Compare(place, ran);
    }

    private void Compare(string place, bool memory)
    {
        Assert.True(_model.Host.Request == _host.Request, $"{place}: REQUEST should be {_model.Host.Request} and is {_host.Request}.");
        Assert.Equal((_model.Host.LastOperation, _model.Host.LastResult), (_board.Host.LastOperation, _board.Host.LastResult));
        Assert.True(!memory || _model.Memory.Ram.AsSpan().SequenceEqual(_board.Memory.Ram), $"{place}: the memories differ.");
    }

    private static bool Pulsed(Computer computer)
    {
        return (computer.Interrupts.Pending & (1 << InterruptController.HostLine)) != 0;
    }

    /// <summary>The device on the board's computer runs some requests, and the chip continues from there. A pulse that is on the wire must not get lost.</summary>
    private void TakeTurns()
    {
        bool rings = _chip.Get("IRQ") > 0;
        HandOversWhileItRings += rings ? 1 : 0;
        _host.Store();
        Assert.Equal(rings, Pulsed(_board));
        InterruptTransfer.Withdraw(_board.Interrupts, InterruptController.HostLine);
        int address = _random.Next(0, Trytes - 20);
        foreach (Computer computer in new[] { _board, _model })
        {
            computer.WritePort(HostBridge.Base + 1, address);
            computer.WritePort(HostBridge.Base, 1);
            InterruptTransfer.Withdraw(computer.Interrupts, InterruptController.HostLine);
        }
        _host.Load();
        _chip.Settle();
        Assert.True(_chip.Get("IRQ") < 0);
    }
}
