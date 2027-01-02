using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The pins and the counters in their place on the board, used by programs, while somebody outside moves the switches.</summary>
public sealed class PinsBoardTests
{
    private const int Vectors = 72_900;
    private const int Log = 3000;

    /// <summary>What a handler saw: the cycle counter, its line, which ends or changes, and the count or the levels.</summary>
    private sealed record Note(int Cycle, int Line, int News, int Value)
    {
        public const int Size = 8;
    }

    [Fact]
    public void On_the_board_the_chips_do_in_every_cycle_what_the_devices_do()
    {
        int interrupts = 0;
        int accesses = 0;
        Parallel.For(0, 24, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            PinsShadow run = new PinsShadow(seed, Endless(seed));
            run.Run(6000);
            Interlocked.Add(ref interrupts, run.Interrupts);
            Interlocked.Add(ref accesses, run.Accesses);
        });
        Assert.True(interrupts > 400, $"Only {interrupts} interrupts.");
        Assert.True(accesses > 3000, $"Only {accesses} port accesses.");
    }

    [Fact]
    public void The_engines_can_take_turns_at_any_time()
    {
        int busy = 0;
        Parallel.For(50, 70, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            PinsShadow run = new PinsShadow(seed, Endless(seed));
            Random random = new Random(seed);
            for (int turn = 0; turn < 20; turn++)
            {
                run.Run(random.Next(20, 400));
                run.TakeTurns(random.Next(1, 700));
            }
            Interlocked.Add(ref busy, run.BusyTurns);
        });
        Assert.True(busy > 100, $"Only {busy} turns began while a counter ran.");
    }

    /// <summary>A program sleeps, and counters and switches wake it. Every handler starts in the same cycle on both engines.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_sleeping_processor_is_woken_in_the_same_cycle_on_both_engines(bool skips)
    {
        int ends = 0;
        int changes = 0;
        long computed = 0;
        long passed = 0;
        Parallel.For(0, 32, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            Random random = new Random(seed);
            TestMemory image = Sleeper(random);
            int features = T3.FromPlanes((uint)random.Next(32), 0);
            int waits = random.Next(6);
            Computer model = SerialShadow.Create(image, features, waits);
            Computer board = SerialShadow.Create(image, features, waits);
            FastEngine fast = new FastEngine(model);
            GateEngine gates = new GateEngine(board, new CpuOptions()) { SkipIdleCycles = skips };
            PinsTransfer pins = new PinsTransfer(gates.Simulator, board.Pins);
            CounterTransfer counters = new CounterTransfer(gates.Simulator, board.Counters);
            void Pass(int cycles)
            {
                fast.Run(cycles);
                gates.Run(model.Cpu.Cycles - board.Cpu.Cycles);
                Assert.Equal(model.Cpu.Cycles, board.Cpu.Cycles);
            }
            while (model.Cpu.Cycles < 15_000)
            {
                Pass(random.Next(3) == 0 ? random.Next(1, 12) : random.Next(20, 900));
                for (int tries = 0; !model.Cpu.Halted || !model.DevicesAreLevel || !gates.IsLive || model.Pins.State != pins.Read() || model.Counters.State != counters.Read(); tries++)
                {
                    Assert.True(tries < 3000, $"seed {seed}: {model.Pins.State} {model.Counters.State}, on gates {pins.Read()} {counters.Read()}");
                    Pass(1);
                }
                int contact = random.Next(PinHeader.Contacts);
                int? level = random.Next(5) == 0 ? null : random.Next(-1, 2);
                model.Header[contact] = level;
                board.Header[contact] = level;
            }
            Assert.True(gates.Store());
            List<Note> expected = Read(model);
            List<Note> found = Read(board);
            Assert.True(expected.SequenceEqual(found), $"seed {seed}: {expected.Except(found).FirstOrDefault()}, on gates {found.Except(expected).FirstOrDefault()}");
            Interlocked.Add(ref ends, expected.Count((Note n) => n.Line == InterruptController.CountersLine));
            Interlocked.Add(ref changes, expected.Count((Note n) => n.Line == InterruptController.PinsLine));
            Interlocked.Add(ref computed, gates.SimulatedCycles);
            Interlocked.Add(ref passed, board.Cpu.Cycles);
        });
        Assert.True(ends > 200, $"Only {ends} ends.");
        Assert.True(changes > 200, $"Only {changes} changes.");
        if (skips)
        {
            Assert.True(computed < passed * 3 / 4, $"{computed} of {passed} cycles were computed.");
        }
    }

    [Fact]
    public void After_a_reset_both_chips_are_at_rest()
    {
        Computer computer = SerialShadow.Create(Endless(3), Computer.AllFeatures, 0);
        GateEngine engine = new GateEngine(computer, new CpuOptions());
        engine.Run(3000);
        engine.Reset();
        engine.StepCycle();
        Assert.Equal(new CountersState(), new CounterTransfer(engine.Simulator, computer.Counters).Read());
        Assert.Equal(new PinsState(), new PinsTransfer(engine.Simulator, computer.Pins).Read());
    }

    private static List<Note> Read(Computer computer)
    {
        List<Note> notes = [];
        for (int at = Log; computer.Memory.ReadWord(at) is int cycle and > 0; at += Note.Size)
        {
            notes.Add(new Note(cycle, computer.Memory.ReadWord(at + 2), computer.Memory.ReadWord(at + 4), computer.Memory.ReadWord(at + 6)));
        }
        return notes;
    }

    /// <summary>Two counters in a row and all pins of bank A may wake the processor.</summary>
    private static TestMemory Sleeper(Random random)
    {
        TestMemory image = new TestMemory();
        ProgramWriter w = Begin(image);
        w.Mov(Reg.X, Log);
        Out(w, 3, random.Next(3) == 0 ? 0 : T3.FromPlanes((uint)random.Next(512), 0));
        Counter(w, -1, random.Next(20, 700), 10, 1 + (random.Next(2) * 27));
        Counter(w, 0, random.Next(1, 5), 1, 1 - 9 + (random.Next(2) * 27));
        Counter(w, 1, random.Next(1, 4), 1, 1 + 9 + 27);
        Out(w, 10, 2187 + 6561);
        w.R(Op.Sei, Reg.A, (Reg)1).Label("again").Halt().To("again", Op.Jmp, Cond.AL, Form.L);
        Handler(w, 7, () => w.Special(Op.Mfs, Reg.B, SpecialReg.Cyc).R(Op.Stp, Reg.B, Reg.X).Mov(Reg.B, 7).R(Op.Stp, Reg.B, Reg.X)
            .I(Op.In, Reg.B, Reg.A, 116).R(Op.Stp, Reg.B, Reg.X).I(Op.Out, Reg.B, Reg.A, 116).I(Op.In, Reg.B, Reg.A, 118).R(Op.Stp, Reg.B, Reg.X));
        Handler(w, 8, () => w.Special(Op.Mfs, Reg.B, SpecialReg.Cyc).R(Op.Stp, Reg.B, Reg.X).Mov(Reg.B, 8).R(Op.Stp, Reg.B, Reg.X)
            .I(Op.In, Reg.B, Reg.A, 2).R(Op.Stp, Reg.B, Reg.X).I(Op.Out, Reg.B, Reg.A, 2).I(Op.In, Reg.B, Reg.A, 0).R(Op.Stp, Reg.B, Reg.X));
        w.Finish();
        return image;
    }

    private static TestMemory Endless(int seed)
    {
        Random random = new Random(seed);
        TestMemory image = new TestMemory();
        ProgramWriter w = Begin(image);
        Out(w, 19, random.Next(300, 900));
        Out(w, 20, 1);
        Out(w, 10, 1 + 2187 + 6561);
        w.R(Op.Sei, Reg.A, (Reg)1).Label("again");
        for (int i = 0; i < 45; i++)
        {
            switch (random.Next(9))
            {
                case 0 or 1:
                    Out(w, random.Next(-4, 4), random.Next(-T3.TryteMax, T3.TryteMax + 1));
                    break;
                case 2 or 3:
                    Counter(w, random.Next(-1, 2), random.Next(-1, 60), random.Next(-1, 60), random.Next(-13, 14) + (27 * random.Next(2)));
                    break;
                case 4:
                    w.R(Op.Sei, Reg.A, (Reg)1).Halt();
                    break;
                case 5:
                    string delay = "delay" + i;
                    w.Mov(Reg.FP, random.Next(2, 40)).Label(delay).To(delay, Op.Djnz, Cond.AL, Form.I, Reg.FP);
                    break;
                default:
                    for (int count = random.Next(1, 7); count > 0; count--)
                    {
                        w.I(Op.In, Reg.B, Reg.A, random.Next(2) == 0 ? random.Next(-4, 5) : random.Next(113, 122)).R(Op.Add, Reg.C, Reg.B);
                    }
                    break;
            }
        }
        w.To("again", Op.Jmp, Cond.AL, Form.L);
        Handler(w, 0, () => { });
        Handler(w, 7, () => w.I(Op.In, Reg.B, Reg.A, 116).I(Op.Out, Reg.B, Reg.A, 116));
        Handler(w, 8, () => w.I(Op.In, Reg.B, Reg.A, 2).I(Op.Out, Reg.B, Reg.A, 2).I(Op.In, Reg.B, Reg.A, -3).I(Op.Out, Reg.B, Reg.A, -3));
        w.Finish();
        return image;
    }

    private static ProgramWriter Begin(TestMemory image)
    {
        ProgramWriter w = new ProgramWriter(image);
        w.L(Op.Mov, Reg.SP, Reg.A, 60_000).L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec);
        return w;
    }

    private static void Counter(ProgramWriter w, int channel, int reload, int compare, int mode)
    {
        Out(w, 117, channel);
        Out(w, 119, reload);
        Out(w, 120, compare);
        Out(w, 121, mode);
    }

    private static void Handler(ProgramWriter w, int line, Action body)
    {
        w.Label("line" + line).R(Op.Stm, Reg.A, Reg.SP).R(Op.Stm, Reg.B, Reg.SP);
        body();
        Out(w, 9, T3.Pow3(line));
        w.R(Op.Ldp, Reg.B, Reg.SP).R(Op.Ldp, Reg.A, Reg.SP).R(Op.Reti);
        int here = w.Here;
        w.At(Vectors + (9 * (-10 - line))).To("line" + line, Op.Jmp, Cond.AL, Form.L).At(here);
    }

    private static void Out(ProgramWriter writer, int port, int value)
    {
        writer.Mov(Reg.A, value).I(Op.Out, Reg.A, Reg.A, port);
    }
}

/// <summary>Runs the board and gives the devices of a second computer the same bus accesses that U17 and U18 see.</summary>
internal sealed class PinsShadow
{
    private readonly Random _random;
    private readonly int _seed;
    private readonly Computer _board;
    private readonly Computer _model;
    private readonly GateEngine _engine;
    private readonly PinsTransfer _pins;
    private readonly CounterTransfer _counters;
    private readonly int[] _selectPins;
    private readonly int[] _selectCounters;
    private readonly int[] _register;
    private readonly int[] _direction;
    private readonly int[] _ready;
    private readonly int[] _data;

    public PinsShadow(int seed, TestMemory program)
    {
        _seed = seed;
        _random = new Random(seed);
        _board = SerialShadow.Create(program, T3.FromPlanes((uint)_random.Next(32), 0), _random.Next(9));
        _model = new Computer(new ComputerOptions());
        _engine = new GateEngine(_board, new CpuOptions());
        _pins = new PinsTransfer(_engine.Simulator, _board.Pins);
        _counters = new CounterTransfer(_engine.Simulator, _board.Counters);
        int[] Pin(string chip, string name)
        {
            return _engine.Design.Find(chip).PortNets(name).ToArray();
        }
        _selectPins = Pin("u18", "SELECT");
        _selectCounters = Pin("u17", "SELECT");
        _register = Pin("u17", "REG");
        _direction = Pin("u17", "RW");
        _ready = Pin("u17", "READY");
        _data = Pin("u17", "D");
    }

    public int Interrupts { get; private set; }

    public int Accesses { get; private set; }

    public int BusyTurns { get; private set; }

    public void Run(int cycles)
    {
        for (int i = 0; i < cycles; i++)
        {
            if (_random.Next(60) == 0)
            {
                int contact = _random.Next(PinHeader.Contacts);
                int? level = _random.Next(5) == 0 ? null : _random.Next(-1, 2);
                _board.Header[contact] = level;
                _model.Header[contact] = level;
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
        BusyTurns += _counters.IsBusy ? 1 : 0;
        Assert.True(_engine.Store());
        Assert.Equal(_model.Pins.State, _board.Pins.State);
        Assert.Equal(_model.Counters.State, _board.Counters.State);
        new FastEngine(_board).Run(cycles);
        Snapshot.Restore(_model, Snapshot.Save(_board));
    }

    private void Cycle()
    {
        if (!_engine.IsLive)
        {
            _engine.Load();
        }
        Circuits.ICircuitSimulator circuit = _engine.Simulator;
        string place = $"seed {_seed}, cycle {_board.Cpu.Cycles}";
        bool pins = circuit.Read(_selectPins) > 0;
        bool counters = circuit.Read(_selectCounters) > 0;
        bool ends = circuit.Read(_ready) > 0 && (pins || counters);
        int port = (pins ? PinsDevice.Base : CounterDevice.Base) + circuit.Read(_register);
        int direction = circuit.Read(_direction);
        int value = circuit.Read(_data);
        if (ends && direction > 0)
        {
            Accesses++;
            int expected = _model.ReadPort(port);
            Assert.True(expected == value, $"{place}: port {port} should be {expected} and is {value}.");
        }
        long interrupts = _engine.Interrupts;
        Assert.Equal(StopReason.Budget, _engine.StepCycle());
        Interrupts += (int)(_engine.Interrupts - interrupts);
        Assert.False(circuit.HasConflict, place);
        _model.Advance(1);
        if (ends && direction < 0)
        {
            Accesses++;
            _model.WritePort(port, value);
        }
        Assert.True(_model.Pins.State == _pins.Read(), $"{place}: should be {_model.Pins.State} and is {_pins.Read()}.");
        Assert.True(_model.Counters.State == _counters.Read(), $"{place}: should be {_model.Counters.State} and is {_counters.Read()}.");
    }
}
