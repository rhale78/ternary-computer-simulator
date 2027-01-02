using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The serial port in its place on the board, used by programs.</summary>
public sealed class SerialBoardTests
{
    private const int Vectors = 72_900;
    private const int Table = 5000;
    private const int Buffer = 20_000;

    [Fact]
    public void On_the_board_the_chip_does_in_every_cycle_what_the_device_does()
    {
        int interrupts = 0;
        int accesses = 0;
        Parallel.For(0, 24, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            SerialShadow run = new SerialShadow(seed, Endless(seed));
            run.Run(8000);
            Interlocked.Add(ref interrupts, run.Interrupts);
            Interlocked.Add(ref accesses, run.Accesses);
        });
        Assert.True(interrupts > 200, $"Only {interrupts} interrupts.");
        Assert.True(accesses > 2000, $"Only {accesses} port accesses.");
    }

    [Fact]
    public void The_engines_can_take_turns_in_the_middle_of_a_character()
    {
        int busy = 0;
        Parallel.For(50, 74, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            SerialShadow run = new SerialShadow(seed, Endless(seed));
            Random random = new Random(seed);
            for (int turn = 0; turn < 25; turn++)
            {
                run.Run(random.Next(20, 500));
                run.TakeTurns(random.Next(1, 700));
            }
            Interlocked.Add(ref busy, run.BusyTurns);
        });
        Assert.True(busy > 100, $"Only {busy} turns began during a character.");
    }

    /// <summary>A program that sleeps until a character comes sees the same on both engines, and skipping idle cycles changes nothing.</summary>
    [Fact]
    public void Sleeping_until_a_character_comes_takes_the_same_time_everywhere()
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
            Assert.Equal(Enumerable.Range(1, 9).Select((int i) => 111 * i), Enumerable.Range(0, 9).Select((int i) => (int)computer.Memory.Ram[Buffer + i + MemorySystem.RamMax]));
        }
        Assert.Equal(slow.Cpu.Registers, quick.Cpu.Registers);
        Assert.True(skipping.SimulatedCycles < everyCycle.SimulatedCycles / 3, $"{skipping.SimulatedCycles} of {everyCycle.SimulatedCycles} cycles were computed.");
        Assert.Equal(slow.Cpu.Registers, fast.Cpu.Registers);
    }

    /// <summary>Sends the trytes 1..200 to itself, polling, and adds up what comes back.</summary>
    [Theory]
    [InlineData(Computer.AllFeatures, 2)]
    [InlineData(0, 0)]
    public void A_program_can_talk_to_itself_on_both_engines(int cfg, int waits)
    {
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        Out(w, 92, 20);
        Out(w, 93, 3);
        w.Mov(Reg.C, 0).Mov(Reg.D, 0).Mov(Reg.FP, 60).Label("next");
        w.Label("full").I(Op.In, Reg.A, Reg.A, 91).I(Op.Shr, Reg.A, Reg.A, 2).I(Op.Cmp, Reg.A, Reg.A, 0 - 9 + 1).To("full", Op.Jmp, Cond.LT);
        w.I(Op.Add, Reg.D, Reg.D, 37).I(Op.Out, Reg.D, Reg.A, 90);
        w.Label("empty").I(Op.In, Reg.A, Reg.A, 90).I(Op.Cmp, Reg.A, Reg.A, 0).To("empty", Op.Jmp, Cond.EQ);
        w.R(Op.Add, Reg.C, Reg.A).To("next", Op.Djnz, Cond.AL, Form.I, Reg.FP);
        w.I(Op.In, Reg.B, Reg.A, 94).Halt();
        w.Finish();
        Computer board = SerialShadow.Create(image, cfg, waits);
        Computer model = SerialShadow.Create(image, cfg, waits);
        GateEngine gates = new GateEngine(board, new CpuOptions());
        FastEngine fast = new FastEngine(model);
        Assert.Equal(StopReason.Halted, gates.Run(200_000));
        Assert.Equal(StopReason.Halted, fast.Run(200_000));
        Assert.True(gates.Store());
        Assert.Equal(37 * 61 * 30, board.Cpu.Registers[(int)Reg.C + 4]);
        Assert.Equal(0, board.Cpu.Registers[(int)Reg.B + 4]);
        Assert.Equal(model.Cpu.Registers, board.Cpu.Registers);
    }

    private static Computer Sleeper()
    {
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        w.L(Op.Mov, Reg.SP, Reg.A, 60_000).L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec);
        Out(w, 93, 1);
        Out(w, 10, 243);
        w.L(Op.Mov, Reg.X, Reg.A, Buffer).Mov(Reg.FP, 9).Label("sleep").R(Op.Sei, Reg.A, (Reg)1).Halt();
        w.To("sleep", Op.Djnz, Cond.AL, Form.I, Reg.FP).Special(Op.Mfs, Reg.E, SpecialReg.Cyc).R(Op.Sei, Reg.A, (Reg)(-1)).Halt();
        w.Label("got").I(Op.In, Reg.A, Reg.A, 90).R(Op.Sttp, Reg.A, Reg.X);
        Out(w, 9, 243);
        w.R(Op.Reti);
        w.At(Vectors + (9 * -15)).To("got", Op.Jmp, Cond.AL, Form.L);
        w.Finish();
        Computer computer = SerialShadow.Create(image, Computer.AllFeatures, 2);
        computer.Serial.Cable.Plug = SerialPlug.Cable;
        for (int i = 1; i <= 9; i++)
        {
            computer.Serial.Cable.Receive(111 * i);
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
        Out(w, 10, 1 + 243);
        Out(w, 92, random.Next(2, 25));
        w.R(Op.Sei, Reg.A, (Reg)1).Label("again");
        for (int i = 0; i < 40; i++)
        {
            switch (random.Next(9))
            {
                case 0 or 1 or 2:
                    Out(w, 90, random.Next(-T3.TryteMax, T3.TryteMax + 1));
                    break;
                case 3 when random.Next(3) == 0:
                    Out(w, 92, random.Next(2, 40));
                    break;
                case 4:
                    Out(w, 93, random.Next(3) == 0 ? random.Next(-4, 5) : 1 + (3 * random.Next(2)));
                    break;
                case 5:
                    w.R(Op.Sei, Reg.A, (Reg)1).Halt();
                    break;
                case 6:
                    string delay = "delay" + i;
                    w.Mov(Reg.FP, random.Next(2, 60)).Label(delay).To(delay, Op.Djnz, Cond.AL, Form.I, Reg.FP);
                    break;
                default:
                    foreach (int port in new[] { 91, 90, 94, 92, 93, 91 }.Take(random.Next(1, 7)))
                    {
                        w.I(Op.In, Reg.B, Reg.A, port).R(Op.Add, Reg.C, Reg.B);
                    }
                    break;
            }
        }
        w.To("again", Op.Jmp, Cond.AL, Form.L);
        foreach (int line in new[] { 0, 5 })
        {
            w.Label("line" + line).R(Op.Stm, Reg.A, Reg.SP).R(Op.Stm, Reg.B, Reg.SP);
            if (line == 5)
            {
                w.I(Op.In, Reg.B, Reg.A, 90).L(Op.Lda, Reg.A, Reg.A, Table).R(Op.Add, Reg.A, Reg.B).L(Op.Sta, Reg.A, Reg.A, Table);
            }
            Out(w, 9, T3.Pow3(line));
            w.R(Op.Ldp, Reg.B, Reg.SP).R(Op.Ldp, Reg.A, Reg.SP).R(Op.Reti);
        }
        foreach (int line in new[] { 0, 5 })
        {
            w.At(Vectors + (9 * (-10 - line))).To("line" + line, Op.Jmp, Cond.AL, Form.L);
        }
        w.Finish();
        return image;
    }

    private static void Out(ProgramWriter writer, int port, int value)
    {
        writer.Mov(Reg.A, value).I(Op.Out, Reg.A, Reg.A, port);
    }
}

/// <summary>Runs the board and gives the device of a second computer the same bus accesses that U15 sees.</summary>
internal sealed class SerialShadow
{
    private readonly Random _random;
    private readonly int _seed;
    private readonly Computer _board;
    private readonly Computer _model;
    private readonly GateEngine _engine;
    private readonly SerialTransfer _transfer;
    private readonly int[] _select;
    private readonly int[] _register;
    private readonly int[] _direction;
    private readonly int[] _ready;
    private readonly int[] _data;
    private readonly int[] _line;
    private readonly int[] _interrupt;

    public SerialShadow(int seed, TestMemory program)
    {
        _seed = seed;
        _random = new Random(seed);
        _board = Create(program, T3.FromPlanes((uint)_random.Next(32), 0), _random.Next(9));
        _model = new Computer(new ComputerOptions());
        _board.Serial.Cable.Plug = SerialPlug.Cable;
        _model.Serial.Cable.Plug = SerialPlug.Cable;
        _engine = new GateEngine(_board, new CpuOptions());
        _transfer = new SerialTransfer(_engine.Simulator, _board.Serial);
        _select = Pin("SELECT");
        _register = Pin("REG");
        _direction = Pin("RW");
        _ready = Pin("READY");
        _data = Pin("D");
        _line = Pin("TX");
        _interrupt = Pin("IRQ");
    }

    public int Interrupts { get; private set; }

    public int Accesses { get; private set; }

    public int BusyTurns { get; private set; }

    public static Computer Create(TestMemory program, int cfg, int waits)
    {
        Computer computer = new Computer(new ComputerOptions { Switches = cfg, WaitStates = waits });
        Lockstep.Image(program)(computer.Memory);
        return computer;
    }

    public void Run(int cycles)
    {
        for (int i = 0; i < cycles; i++)
        {
            if (_random.Next(200) == 0 && _board.Serial.Cable.Waiting == 0)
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
        if (_board.Serial.Cable.Waiting > 0)
        {
            return;
        }
        BusyTurns += _transfer.IsBusy ? 1 : 0;
        Assert.True(_engine.Store());
        Assert.Equal(_model.Serial.State, _board.Serial.State);
        // The latch of the interrupt controller sees the wire one cycle later.
        bool latched = (_board.Interrupts.Pending & (1 << InterruptController.SerialLine)) != 0;
        Assert.True(latched || (_model.Interrupts.Levels & (1 << InterruptController.SerialLine)) == 0);
        Assert.Equal(_model.Serial.Interrupt && latched, (_board.Interrupts.Levels & (1 << InterruptController.SerialLine)) != 0);
        new FastEngine(_board).Run(cycles);
        while (_board.Serial.Cable.TryTakeSent(out _))
        {
        }
        Snapshot.Restore(_model, Snapshot.Save(_board));
        Assert.Equal(_model.Serial.State, _board.Serial.State);
    }

    private int[] Pin(string name)
    {
        return _engine.Design.Find("u15").PortNets(name).ToArray();
    }

    private void Cycle()
    {
        if (!_engine.IsLive)
        {
            _engine.Load();
        }
        Circuits.ICircuitSimulator circuit = _engine.Simulator;
        string place = $"seed {_seed}, cycle {_board.Cpu.Cycles}";
        Assert.True(_model.Serial.Line == circuit.Read(_line), $"{place}: the line should be at {_model.Serial.Line}.");
        Assert.True(_model.Serial.Interrupt == circuit.Read(_interrupt) > 0, $"{place}: the interrupt line should be {_model.Serial.Interrupt}.");
        bool selected = circuit.Read(_select) > 0 && circuit.Read(_ready) > 0;
        int register = circuit.Read(_register);
        int direction = circuit.Read(_direction);
        int value = circuit.Read(_data);
        if (selected && direction > 0)
        {
            Accesses++;
            int expected = _model.ReadPort(SerialPort.Base + register);
            Assert.True(expected == value, $"{place}: register {register} should be {expected} and is {value}.");
        }
        long interrupts = _engine.Interrupts;
        Assert.Equal(StopReason.Budget, _engine.StepCycle());
        Interrupts += (int)(_engine.Interrupts - interrupts);
        Assert.False(circuit.HasConflict);
        _model.Advance(1);
        if (selected && direction < 0)
        {
            Accesses++;
            _model.WritePort(SerialPort.Base + register, value);
        }
        SerialState state = _transfer.Read();
        Assert.True(_model.Serial.State == state, $"{place}: should be {_model.Serial.State} and is {state}.");
        while (_model.Serial.Cable.TryTakeSent(out short tryte))
        {
            Assert.True(_board.Serial.Cable.TryTakeSent(out short other), $"{place}: the chip has not sent {tryte}.");
            Assert.Equal(tryte, other);
        }
    }

    private void Feed()
    {
        int count = _random.Next(1, 7);
        int value = _random.Next(-9000, 9000);
        bool wrong = _random.Next(6) == 0;
        foreach (Computer computer in new[] { _board, _model })
        {
            for (int i = 0; i < count; i++)
            {
                computer.Serial.Cable.ReceiveFrame(SerialCable.Frame(value + i) + (wrong ? 27 : 0));
            }
        }
    }
}
