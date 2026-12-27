using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The four monitor wires of U8 carry what the beam sends in the cycle on show, whatever way the machine got there.</summary>
public sealed class BeamTests
{
    private const int Vectors = 72_900;

    [Theory]
    [InlineData(CircuitLevel.Gates, false)]
    [InlineData(CircuitLevel.Transistors, false)]
    [InlineData(CircuitLevel.Gates, true)]
    [InlineData(CircuitLevel.Transistors, true)]
    public void The_wires_follow_the_clock(CircuitLevel level, bool everyGate)
    {
        Computer computer = Create();
        GateEngine engine = new GateEngine(computer, new CpuOptions(EveryGate: everyGate), level);
        _late = everyGate;
        engine.Load();
        Check(engine, computer, "loaded");
        HashSet<int> colours = new HashSet<int>();
        HashSet<int> syncs = new HashSet<int>();
        for (int i = 0; i < 700; i++)
        {
            Assert.Equal(StopReason.Budget, engine.StepCycle());
            colours.Add(Check(engine, computer, $"step {i}"));
            syncs.Add(Read(engine, "SYNC"));
        }
        Assert.True(colours.Count > 100, $"{colours.Count} colours");
        Assert.Equal([-1, 0], syncs.Order());
        for (int i = 0; i < 8; i++)
        {
            Assert.Equal(StopReason.Budget, engine.StepPhase());
            Check(engine, computer, $"quarter {i}");
        }

        // The end of a frame, and the first cycles of the next one.
        computer.Cpu.Cycles = (486 * 83_349 / 525) - 40;
        engine.Load();
        for (int i = 0; i < 60; i++)
        {
            engine.StepCycle();
            Check(engine, computer, $"end of the picture {i}");
        }
        Assert.Equal(1, Read(engine, "SYNC"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_wires_are_right_after_sleep_and_reset_and_on_a_copy(bool everyGate)
    {
        Computer computer = Create();
        GateEngine engine = new GateEngine(computer, new CpuOptions(EveryGate: everyGate));
        _late = everyGate;
        long before = 0;
        int jumps = 0;
        for (int i = 0; i < 60; i++)
        {
            // Halted: it sleeps when the 97 cycles are over.
            Assert.True(engine.Run(97) is StopReason.Budget or StopReason.Halted);
            jumps += engine.SimulatedCycles < computer.Cpu.Cycles - before ? 1 : 0;
            before = computer.Cpu.Cycles - engine.SimulatedCycles;
            Check(engine, computer, $"run {i}");
        }
        Assert.True(jumps > 5, "The processor never slept long enough to skip cycles.");

        Computer second = Create();
        GateEngine copy = new GateEngine(second, new CpuOptions(EveryGate: everyGate));
        Snapshot.Copy(computer, second);
        copy.CopyFrom(engine);
        Check(copy, second, "copy");
        copy.StepCycle();
        Check(copy, second, "copy, one cycle on");

        Assert.True(engine.Store());
        engine.Load();
        Check(engine, computer, "stored and loaded");
        engine.StepInstruction();
        engine.Rewind();
        engine.Load();
        Check(engine, computer, "rewound");
        // The left half of the first cell bright: the wires tell the first cycle from the second one.
        computer.Memory.WriteTryte(MemorySystem.VramCentre, 0x258C);
        computer.Memory.WriteTryte(MemorySystem.VramCentre + 1, 13 - (27 * 13));
        engine.Reset();
        Assert.Equal(0, computer.Cpu.Cycles);
        Assert.NotEqual(VideoBeam.At(computer.Video, computer.Memory, 0).Colour, VideoBeam.At(computer.Video, computer.Memory, 1).Colour);
        Check(engine, computer, "reset");
        engine.StepCycle();
        Check(engine, computer, "one cycle after the reset");
    }

    /// <summary>
    /// The chip of gates fetches ahead, so what the program has just written shows a few cycles later than in the calculation. For every coming cycle
    /// this keeps what the beam would send if nothing were written any more.
    /// </summary>
    private readonly Dictionary<long, List<BeamMoment>> _promised = new Dictionary<long, List<BeamMoment>>();
    private bool _late;
    private (int Mode, long Since) _mode;

    private int Check(GateEngine engine, Computer computer, string when)
    {
        BeamMoment beam = VideoBeam.At(computer.Video, computer.Memory, computer.Cpu.Cycles);
        int colour = (729 * Read(engine, "RED")) + (27 * Read(engine, "GREEN")) + Read(engine, "BLUE");
        long now = computer.Cpu.Cycles;
        for (int ahead = 1; _late && ahead <= 5; ahead++)
        {
            if (!_promised.TryGetValue(now + ahead, out List<BeamMoment>? promises))
            {
                _promised[now + ahead] = promises = new List<BeamMoment>();
            }
            promises.Add(VideoBeam.At(computer.Video, computer.Memory, now + ahead));
        }
        if (computer.Video.Mode != _mode.Mode)
        {
            _mode = (computer.Video.Mode, now);
        }
        if (_late && now - _mode.Since < 3)
        {
            // What was fetched for one kind of picture is shown as another kind until the next trytes arrive.
            return colour;
        }
        bool isLate = _promised.TryGetValue(now, out List<BeamMoment>? before) && before.Exists((BeamMoment b) => (b.Colour, b.Sync) == (colour, Read(engine, "SYNC")));
        Assert.True(isLate || (beam.Colour, beam.Sync) == (colour, Read(engine, "SYNC")), $"{when}, cycle {computer.Cpu.Cycles}: {beam}, on the wires {colour} and {Read(engine, "SYNC")}");
        return colour;
    }

    private static int Read(GateEngine engine, string port)
    {
        return engine.Simulator.Read(engine.Design.Find("u8").PortNets(port));
    }

    /// <summary>A program that writes into the first line of a colourful picture, changes a register of U8, and sleeps until the timer wakes it.</summary>
    private static Computer Create()
    {
        TestMemory image = new TestMemory();
        ProgramWriter w = new ProgramWriter(image);
        w.L(Op.Mov, Reg.SP, Reg.A, 60_000).L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec);
        Out(w, 45, 1);
        Out(w, 19, 500);
        Out(w, 10, 1);
        Out(w, 20, 1);
        w.R(Op.Sei, Reg.A, (Reg)1).L(Op.Mov, Reg.X, Reg.A, MemorySystem.VramCentre).Label("again");
        for (int i = 0; i < 60; i++)
        {
            w.I(Op.Add, Reg.B, Reg.B, 77).R(Op.Stp, Reg.B, Reg.X);
        }
        w.Mov(Reg.A, 3).I(Op.Out, Reg.A, Reg.A, 46).Halt().To("again", Op.Jmp, Cond.AL, Form.L);
        w.Label("tick");
        Out(w, 9, 1);
        w.R(Op.Reti);
        w.At(Vectors - 90).To("tick", Op.Jmp, Cond.AL, Form.L);
        w.Finish();
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), WaitStates = 2, Disk = new TestDisk(10, 5) });
        Lockstep.Image(image)(computer.Memory);
        Random random = new Random(7);
        for (int i = 0; i < VideoDevice.PictureTrytes(1); i++)
        {
            computer.Memory.WriteTryte(MemorySystem.VramCentre + i, random.Next(-T3.TryteMax, T3.TryteMax + 1));
        }
        return computer;
    }

    private static void Out(ProgramWriter w, int port, int value)
    {
        w.Mov(Reg.A, value).I(Op.Out, Reg.A, Reg.A, port);
    }
}
