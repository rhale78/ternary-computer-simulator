using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;
using Xunit.Abstractions;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The network controller in its place on the board, used by programs.</summary>
public sealed class NetworkBoardTests
{
    private const int Vectors = 72_900;
    private const int LineTrit = 729;
    private const int Outgoing = 20_000;
    private const int Incoming = 25_000;

    /// <summary>Trytes of an answer: so few that the sender is always at rest again when the next frame comes.</summary>
    private const int Answer = 9;

    private readonly ITestOutputHelper _output;

    public NetworkBoardTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void On_the_board_the_chip_does_in_every_cycle_what_the_device_does()
    {
        int interrupts = 0;
        int fetched = 0;
        int sent = 0;
        Parallel.For(0, 24, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            NetworkShadow run = new NetworkShadow(seed, Endless(seed));
            run.Run(8000);
            Interlocked.Add(ref interrupts, run.Interrupts);
            Interlocked.Add(ref fetched, run.Fetched);
            Interlocked.Add(ref sent, run.Sent);
        });
        Assert.True(interrupts > 200, $"Only {interrupts} interrupts.");
        Assert.True(fetched > 200, $"Only {fetched} frames fetched.");
        Assert.True(sent > 200, $"Only {sent} frames sent.");
    }

    [Fact]
    public void The_engines_can_take_turns_in_the_middle_of_a_frame()
    {
        int busy = 0;
        Parallel.For(50, 74, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            NetworkShadow run = new NetworkShadow(seed, Endless(seed));
            Random random = new Random(seed);
            for (int turn = 0; turn < 25; turn++)
            {
                run.Run(random.Next(20, 500));
                run.TakeTurns(random.Next(1, 700));
            }
            Interlocked.Add(ref busy, run.BusyTurns);
        });
        Assert.True(busy > 100, $"Only {busy} turns began during a frame.");
    }

    /// <summary>A program that sleeps until a frame comes and answers it sees the same on both engines, and skipping idle cycles changes nothing.</summary>
    [Fact]
    public void Sleeping_until_a_frame_comes_takes_the_same_time_everywhere()
    {
        Computer slow = Sleeper();
        GateEngine everyCycle = new GateEngine(slow, new CpuOptions()) { SkipIdleCycles = false };
        Computer quick = Sleeper();
        GateEngine skipping = new GateEngine(quick, new CpuOptions());
        Computer fast = Sleeper();
        FastEngine direct = new FastEngine(fast);
        Assert.Equal(StopReason.Halted, everyCycle.Run(200_000));
        Assert.Equal(StopReason.Halted, skipping.Run(200_000));
        Assert.Equal(StopReason.Halted, direct.Run(200_000));
        Assert.True(everyCycle.Store());
        Assert.True(skipping.Store());
        foreach (Computer computer in new[] { slow, quick, fast })
        {
            computer.Advance(2000);
            for (short i = 0; i < 5; i++)
            {
                Assert.True(computer.Network.Cable.TryTakeSent(out short[]? answer), $"Only {i} answers.");
                Assert.Equal(Frame(3, 7, i, Answer), answer);
            }
            Assert.Equal(0, computer.ReadPort(NetworkPort.Base + 4));
        }
        Assert.Equal(slow.Cpu.Registers, quick.Cpu.Registers);
        // 2026-12-26: a third of the cycles until then. Now the program asks again and again until the chip has copied the frame.
        Assert.True(skipping.SimulatedCycles < everyCycle.SimulatedCycles * 6 / 10, $"{skipping.SimulatedCycles} of {everyCycle.SimulatedCycles} cycles were computed.");
        Assert.Equal(slow.Cpu.Registers, fast.Cpu.Registers);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_hand_over_in_any_cycle_of_a_frame_loses_nothing(bool toGates)
    {
        Parallel.For(0, 80, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int moment) =>
        {
            Computer computer = Sleeper();
            GateEngine gates = new GateEngine(computer, new CpuOptions());
            FastEngine fast = new FastEngine(computer);
            void Run(bool onGates, long cycles)
            {
                if (!onGates)
                {
                    fast.Run(cycles);
                    return;
                }
                gates.Run(cycles);
                Assert.True(gates.Store());
            }
            Run(!toGates, 100 + (7 * moment));
            Run(toGates, 150);
            Run(!toGates, 20 + moment);
            fast.Run(100_000);
            computer.Advance(2000);
            for (short i = 0; i < 5; i++)
            {
                Assert.True(computer.Network.Cable.TryTakeSent(out short[]? answer), $"moment {moment}: only {i} answers.");
                Assert.Equal(Frame(3, 7, i, Answer), answer);
            }
        });
    }

    [Fact]
    public void The_reset_button_makes_the_chip_forget_what_was_on_its_way()
    {
        Computer computer = Sleeper();
        GateEngine gates = new GateEngine(computer, new CpuOptions());
        gates.Run(600);
        Assert.True(computer.Network.Cable.Waiting > 0);
        gates.Reset();
        Assert.Equal(0, computer.Network.Cable.Waiting);
        Assert.True(gates.Store());
        NetworkState state = computer.Network.State;
        Assert.Equal((0, 0, false, false), (state.Used, state.Got, state.Carrier, state.Sending));
        computer.Advance(500);
        Assert.Equal(9, computer.ReadPort(NetworkPort.Base + 3));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_slowest_way_through_the_board_does_not_lead_through_the_network_controller(bool fast)
    {
        Design design = Board.Elaborate(new CpuOptions(fast));
        TimingReport report = TimingAnalysis.Run(design);
        _output.WriteLine($"{design.Top.Name}: {design.GateCount} gates, {design.FlopCount} flip-flops, {design.NetCount} nets, depth {design.Depth}, {report.MaximumFrequencyHz / 1e6:F3} MHz, period {report.MinimumPeriodNs:F1} ns");
        foreach (string name in new[] { "u2", "u9", "u15", "u16" })
        {
            InstanceNode chip = design.Find(name);
            _output.WriteLine($"{name}: {TransistorTotals.Under(chip).Devices} transistors in {TransistorTotals.Under(chip).Cells.Sum((CellTransistors c) => c.Instances)} gates and flip-flops");
        }
        _output.WriteLine($"board: {TransistorTotals.Under(design.Root).Devices} transistors in {TransistorTotals.Under(design.Root).Cells.Sum((CellTransistors c) => c.Instances)} cells");
        _output.WriteLine($"from {report.CriticalPath[0].Node.Path} to {report.CriticalPath[^1].Node.Path}");
        Assert.DoesNotContain(report.CriticalPath, (TimingStep s) => s.Node.Path.StartsWith("u16/", StringComparison.Ordinal));
    }

    private static short[] Frame(short to, short from, short number, int length)
    {
        short[] frame = [to, from, number, .. Enumerable.Range(1, length - 3).Select((int i) => (short)((100 * i) - number))];
        return [.. frame, NetworkPort.CheckOf(frame)];
    }

    /// <summary>Sends the beginning of every frame back to where it came from, five times, and sleeps in between.</summary>
    private static Computer Sleeper()
    {
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        w.L(Op.Mov, Reg.SP, Reg.A, 60_000).L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec);
        Out(w, 106, 1);
        Out(w, 10, LineTrit);
        w.Mov(Reg.FP, 5).Label("sleep").R(Op.Sei, Reg.A, (Reg)1).Halt();
        w.To("sleep", Op.Djnz, Cond.AL, Form.I, Reg.FP).Special(Op.Mfs, Reg.E, SpecialReg.Cyc).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        // Fetch it, put the sender in the place of the receiver, send the beginning.
        w.Label("got").L(Op.Mov, Reg.X, Reg.A, Incoming).I(Op.Out, Reg.X, Reg.A, 109);
        Out(w, 108, -1);
        Wait(w, "comes");
        w.L(Op.Lda, Reg.A, Reg.A, Incoming + 1).L(Op.Sta, Reg.A, Reg.A, Incoming);
        w.Label("busy").I(Op.In, Reg.A, Reg.A, 111).I(Op.Cmp, Reg.A, Reg.A, 0).To("busy", Op.Jmp, Cond.LT);
        // The address has counted up with the copy.
        w.I(Op.Out, Reg.X, Reg.A, 109);
        Out(w, 110, Answer);
        Out(w, 108, 1);
        Wait(w, "goes");
        Out(w, 9, LineTrit);
        w.R(Op.Reti);
        w.At(Vectors + (9 * -16)).To("got", Op.Jmp, Cond.AL, Form.L);
        w.Finish();
        Computer computer = SerialShadow.Create(image, Computer.AllFeatures, 2);
        computer.Network.Cable.Station = 7;
        computer.Advance(2);
        for (short i = 0; i < 5; i++)
        {
            computer.Network.Cable.Receive(Frame(7, 3, i, 43));
        }
        return computer;
    }

    private static TestMemory Endless(int seed)
    {
        Random random = new Random(seed);
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        w.L(Op.Mov, Reg.SP, Reg.A, 60_000).L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec);
        Out(w, 19, random.Next(300, 900));
        Out(w, 20, 1);
        Out(w, 10, 1 + LineTrit);
        Out(w, 106, 1);
        w.R(Op.Sei, Reg.A, (Reg)1).Label("again");
        for (int i = 0; i < 40; i++)
        {
            switch (random.Next(9))
            {
                case 0 or 1 or 2:
                    w.L(Op.Mov, Reg.X, Reg.A, Outgoing + random.Next(200)).I(Op.Out, Reg.X, Reg.A, 109);
                    Out(w, 110, random.Next(0, 12));
                    Out(w, 108, 1);
                    break;
                case 3:
                    w.L(Op.Mov, Reg.X, Reg.A, Incoming + random.Next(200)).I(Op.Out, Reg.X, Reg.A, 109);
                    Out(w, 108, -1);
                    break;
                case 4:
                    Out(w, 106, random.Next(4) == 0 ? random.Next(-4, 5) : 1);
                    break;
                case 5:
                    w.R(Op.Sei, Reg.A, (Reg)1).Halt();
                    break;
                case 6:
                    string delay = "delay" + i;
                    w.Mov(Reg.FP, random.Next(2, 60)).Label(delay).To(delay, Op.Djnz, Cond.AL, Form.I, Reg.FP);
                    break;
                default:
                    foreach (int port in new[] { 111, 110, 112, 107, 106, 108, 111 }.Take(random.Next(1, 8)))
                    {
                        w.I(Op.In, Reg.B, Reg.A, port).R(Op.Add, Reg.C, Reg.B);
                    }
                    break;
            }
        }
        w.To("again", Op.Jmp, Cond.AL, Form.L);
        foreach (int line in new[] { 0, 6 })
        {
            w.Label("line" + line).R(Op.Stm, Reg.A, Reg.SP).R(Op.Stm, Reg.B, Reg.SP);
            if (line == 6)
            {
                w.L(Op.Mov, Reg.A, Reg.A, Incoming).I(Op.Out, Reg.A, Reg.A, 109);
                Out(w, 108, -1);
                w.L(Op.Lda, Reg.A, Reg.A, Incoming + 1);
                // An interrupt because the sender rests would come again and again.
                Out(w, 106, 1);
            }
            Out(w, 9, T3.Pow3(line));
            w.R(Op.Ldp, Reg.B, Reg.SP).R(Op.Ldp, Reg.A, Reg.SP).R(Op.Reti);
        }
        foreach (int line in new[] { 0, 6 })
        {
            w.At(Vectors + (9 * (-10 - line))).To("line" + line, Op.Jmp, Cond.AL, Form.L);
        }
        w.Finish();
        return image;
    }

    /// <summary>Until the chip has copied the frame over the bus: trit 3 of STATUS is + so long.</summary>
    private static void Wait(ProgramWriter writer, string label)
    {
        writer.Label(label).I(Op.In, Reg.A, Reg.A, 111).I(Op.Cmp, Reg.A, Reg.A, 13).To(label, Op.Jmp, Cond.GT);
    }

    private static void Out(ProgramWriter writer, int port, int value)
    {
        writer.Mov(Reg.A, value).I(Op.Out, Reg.A, Reg.A, port);
    }
}

/// <summary>Runs the board and gives the device of a second computer the same bus accesses that U16 sees.</summary>
internal sealed class NetworkShadow
{
    private const int Unknown = -1;

    private readonly Random _random;
    private readonly int _seed;
    private readonly Computer _board;
    private readonly Computer _model;
    private readonly GateEngine _engine;
    private readonly NetworkTransfer _transfer;
    private readonly int[] _select;
    private readonly int[] _register;
    private readonly int[] _direction;
    private readonly int[] _ready;
    private readonly int[] _data;
    private readonly int[] _line;
    private readonly int[] _interrupt;
    private readonly int[] _lent;
    private readonly int[] _granted;
    private readonly int[] _others;
    private int _start = Unknown;

    public NetworkShadow(int seed, TestMemory program)
    {
        _seed = seed;
        _random = new Random(seed);
        int switches = T3.FromPlanes((uint)_random.Next(32), 0);
        int waits = _random.Next(9);
        _board = SerialShadow.Create(program, switches, waits);
        _model = SerialShadow.Create(program, switches, waits);
        for (int i = 0; i < 300; i++)
        {
            int value = _random.Next(-9841, 9842);
            _board.Memory.WriteTryte(20_000 + i, value);
            _model.Memory.WriteTryte(20_000 + i, value);
        }
        _board.Network.Cable.Station = 2;
        _model.Network.Cable.Station = 2;
        _engine = new GateEngine(_board, new CpuOptions());
        _transfer = new NetworkTransfer(_engine.Simulator, _board.Network);
        _select = Pin("SELECT");
        _register = Pin("REG");
        _direction = Pin("RW");
        _ready = Pin("READY");
        _data = Pin("D");
        _line = Pin("TX");
        _interrupt = Pin("IRQ");
        _lent = Pin("LENT");
        _granted = Pin("HLDA_IN");
        _others = Pin("HOLD_IN");
    }

    public int Interrupts { get; private set; }

    public int Fetched { get; private set; }

    public int Sent { get; private set; }

    public int BusyTurns { get; private set; }

    public void Run(int cycles)
    {
        for (int i = 0; i < cycles; i++)
        {
            if (_random.Next(200) == 0 && _board.Network.Cable.Waiting == 0)
            {
                Feed();
            }
            Cycle();
        }
    }

    /// <summary>Empties the pipeline, compares, and lets the fast engine continue on the same computer for a while.</summary>
    public void TakeTurns(int cycles)
    {
        _engine.Simulator.Set("STOP", 1);
        _engine.Simulator.Settle();
        for (int i = 0; _engine.Simulator.Get("STOPPED") <= 0; i++)
        {
            Assert.True(i < 2000, "The pipeline does not empty.");
            Cycle();
        }
        if (_board.Network.Cable.Waiting > 0)
        {
            return;
        }
        BusyTurns += _transfer.IsBusy ? 1 : 0;
        Assert.True(_engine.Store());
        Assert.Equal(_model.Network.State, _board.Network.State);
        // The latch of the interrupt controller sees the wire one cycle later.
        bool latched = (_board.Interrupts.Pending & (1 << InterruptController.NetworkLine)) != 0;
        Assert.True(latched || (_model.Interrupts.Levels & (1 << InterruptController.NetworkLine)) == 0);
        Assert.Equal(_model.Network.Interrupt && latched, (_board.Interrupts.Levels & (1 << InterruptController.NetworkLine)) != 0);
        new FastEngine(_board).Run(cycles);
        while (_board.Network.Cable.TryTakeSent(out _))
        {
        }
        Snapshot.Restore(_model, Snapshot.Save(_board));
        Assert.Equal(_model.Network.State, _board.Network.State);
        _start = Unknown;
    }

    private int[] Pin(string name)
    {
        return _engine.Design.Find("u16").PortNets(name).ToArray();
    }

    private void Cycle()
    {
        if (!_engine.IsLive)
        {
            _engine.Load();
        }
        ICircuitSimulator circuit = _engine.Simulator;
        string place = $"seed {_seed}, cycle {_board.Cpu.Cycles}";
        Assert.True(_model.Network.Line == circuit.Read(_line), $"{place}: the line should be at {_model.Network.Line}.");
        Assert.True(_model.Network.Interrupt == circuit.Read(_interrupt) > 0, $"{place}: the interrupt line should be {_model.Network.Interrupt}.");
        bool selected = circuit.Read(_select) > 0 && circuit.Read(_ready) > 0;
        int register = circuit.Read(_register);
        int direction = circuit.Read(_direction);
        int value = circuit.Read(_data);
        if (selected && direction > 0)
        {
            int expected = _model.ReadPort(NetworkPort.Base + register);
            Assert.True(expected == value, $"{place}: register {register} should be {expected} and is {value}.");
        }
        bool lent = circuit.Read(_lent) > 0;
        bool granted = circuit.Read(_granted) > 0 && circuit.Read(_others) <= 0;
        long interrupts = _engine.Interrupts;
        Assert.Equal(StopReason.Budget, _engine.StepCycle());
        Interrupts += (int)(_engine.Interrupts - interrupts);
        Assert.False(circuit.HasConflict);
        NetworkCopy before = _model.Network.Copy;
        // The other computer has a memory of its own, and the program of the board does not write to that one.
        for (int i = 0; before.Owns && before.Direction > 0 && i < 3; i++)
        {
            _model.Memory.WriteTryte(before.Address + i, _board.Memory.ReadTryte(before.Address + i));
        }
        _model.IsLent = lent;
        _model.Advance(1);
        if (granted && before.Wants && !before.Owns)
        {
            _model.GrantBus();
        }
        if (selected && direction < 0)
        {
            _model.WritePort(NetworkPort.Base + register, value);
            _start = before.Direction == 0 ? _model.Network.Copy.Address : _start;
        }
        NetworkCopy copy = _model.Network.Copy;
        if (copy.Direction != 0 || before.Direction != 0)
        {
            Assert.True(copy.ToString() == _transfer.ReadCopy().ToString(), $"{place}: should be {copy} and is {_transfer.ReadCopy()}.");
        }
        if (before.Direction < 0 && copy.Direction == 0)
        {
            Fetched++;
        }
        if (before.Direction < 0 && copy.Direction == 0 && _start != Unknown)
        {
            short[] frame = new short[copy.Address - _start];
            short[] onBoard = new short[frame.Length];
            _model.Memory.ReadBlock(_start, frame);
            _board.Memory.ReadBlock(_start, onBoard);
            Assert.True(frame.AsSpan().SequenceEqual(onBoard), $"{place}: the frame in memory is another one.");
        }
        NetworkState state = _transfer.Read();
        Assert.True(_model.Network.State == state, $"{place}: should be {_model.Network.State} and is {state}.");
        while (_model.Network.Cable.TryTakeSent(out short[]? sent))
        {
            Assert.True(_board.Network.Cable.TryTakeSent(out short[]? other), $"{place}: the chip has not sent its frame.");
            Assert.Equal(sent, other);
            Sent++;
        }
    }

    private void Feed()
    {
        int count = _random.Next(1, 6);
        bool wrong = _random.Next(6) == 0;
        short[] frame = [(short)_random.Next(0, 4), .. Enumerable.Range(0, _random.Next(2, 9)).Select((int _) => (short)_random.Next(-9000, 9000))];
        frame = [.. frame, (short)(NetworkPort.CheckOf(frame) / 3)];
        if (!wrong)
        {
            frame[^1] = NetworkPort.CheckOf(frame.AsSpan(0, frame.Length - 1));
        }
        foreach (Computer computer in new[] { _board, _model })
        {
            for (int i = 0; i < count; i++)
            {
                computer.Network.Cable.Receive(frame);
            }
        }
    }
}
