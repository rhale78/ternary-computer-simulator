using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>Keyboard and mouse port in gates against the devices of the fast engine, compared in every single clock cycle.</summary>
public sealed class InputChipTests
{
    [Theory]
    [InlineData(1, 12)]
    [InlineData(100, 200)]
    public void Chip_and_devices_agree_in_every_cycle(int first, int keysPerThousand)
    {
        int full = 0;
        Parallel.For(first, first + 12, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            Bench bench = new Bench(seed, keysPerThousand);
            bench.Run(4000, handOver: seed % 2 == 0);
            Interlocked.Add(ref full, bench.Dropped);
        });
        Assert.Equal(keysPerThousand > 100, full > 0);
    }

    [Fact]
    public void The_switches_in_the_circuit_do_the_same_as_the_gates()
    {
        Bench bench = new Bench(7, 30, transistors: true);
        bench.Run(1500, handOver: true);
    }

    /// <summary>Both counters stop at the end of nine trits.</summary>
    [Fact]
    public void The_counters_do_not_run_over()
    {
        Bench bench = new Bench(2, 0);
        for (int i = 0; i < 5; i++)
        {
            bench.Mouse(i, 0, 0, 0, 0, 4000);
            bench.Cycle();
        }
        bench.Cycle();
        Assert.Equal(9841, bench.State.Wheel);
        bench.Mouse(1, 0, 0, 0, 0, -30_000);
        bench.Cycle();
        bench.Cycle();
        Assert.Equal((0, 6), (bench.State.Wheel, bench.State.Events));
    }

    /// <summary>A program that changes the video mode gets the place in the new pixels in the very next cycle.</summary>
    [Fact]
    public void A_new_video_mode_is_seen_at_once()
    {
        Bench bench = new Bench(3, 0);
        bench.Mouse(40, 13, 121, 80, 0, 0);
        bench.Cycle();
        bench.Cycle();
        foreach (int mode in new[] { 2, 0, 2, 1 })
        {
            bench.Mode(mode);
            bench.Cycle(35);
            bench.Mode(mode == 2 ? 0 : 2);
            bench.Cycle(34);
        }
        Assert.Equal(0, bench.State.Wheel);
    }

    /// <summary>The chip alone, with its two parts without gates, beside a computer that never sees gates.</summary>
    private sealed class Bench
    {
        private readonly Random _random;
        private readonly int _keys;
        private readonly Computer _computer = new Computer(new ComputerOptions());
        private readonly Computer _model = new Computer(new ComputerOptions());
        private readonly ICircuitSimulator _chip;
        private readonly KeyboardTransfer _keyboard;
        private readonly MouseTransfer _mouse;
        private readonly List<Action> _arrivals = [];
        private KeysAndMouseBehavior _desk = null!;
        private bool _isTold = true;

        public Bench(int seed, int keysPerThousand, bool transistors = false)
        {
            _random = new Random(seed);
            _keys = keysPerThousand;
            Design design = Design.Elaborate(InputChip.Module.Value);
            _chip = transistors ? new TransistorSimulator(design, Create) : new CircuitSimulator(design, Create);
            _keyboard = new KeyboardTransfer(_chip, _computer.Keyboard, "");
            _mouse = new MouseTransfer(_chip, _computer.Mouse, "");
            _chip.Set("RST", 1);
            _chip.Step();
            _chip.Set("RST", -1);
            Load();
        }

        public int Dropped { get; private set; }

        public InputState State => _mouse.Read(_keyboard);

        public void Run(int cycles, bool handOver)
        {
            // Like a program that is busy with something else for a long time.
            for (int cycle = 0; cycle < cycles; cycle++)
            {
                bool looks = cycle / 500 % 3 != 0;
                Happen();
                if (handOver && _random.Next(20) == 0)
                {
                    _keyboard.Store();
                    _mouse.Store();
                    Arrive();
                    Assert.Equal(GateEngine.ReadDevices(_model).Input, GateEngine.ReadDevices(_computer).Input);
                    Assert.Equal(_model.Interrupts.Levels, _computer.Interrupts.Levels);
                    Load();
                }
                Cycle(looks && _random.Next(4) == 0 ? _random.Next(23, 41) : 0, _random.Next(3) != 0, _random.Next(5) == 0 ? -1 : 1);
                if (_random.Next(60) == 0)
                {
                    // An OUT ends with the clock edge.
                    Mode(_random.Next(3));
                }
            }
        }

        public void Mode(int mode)
        {
            _computer.WritePort(VideoDevice.Base, mode);
            _model.WritePort(VideoDevice.Base, mode);
            _isTold = false;
        }

        public void Mouse(int column, int row, int x, int y, int buttons, int wheel)
        {
            _computer.Mouse.Update(column, row, x, y, buttons, wheel);
            _arrivals.Add(() => _model.Mouse.Update(column, row, x, y, buttons, wheel));
        }

        public void Cycle(int port = 0, bool ready = true, int direction = 1)
        {
            bool keyboard = port is >= 23 and <= 31;
            bool mouse = port is >= 32 and <= 40;
            _chip.Set("SEL_KEYBOARD", keyboard ? 1 : -1);
            _chip.Set("SEL_MOUSE", mouse ? 1 : -1);
            _chip.Set("REG", keyboard ? port - 27 : mouse ? port - 36 : 0);
            _chip.Set("RW", direction);
            _chip.Set("READY", ready ? 1 : -1);
            _chip.Settle();
            Assert.Equal(_model.Interrupts.Levels >> InterruptController.KeyboardLine & 1, _chip.Get("IRQ_KEYBOARD") > 0 ? 1 : 0);
            Assert.Equal(_model.Interrupts.Levels >> InterruptController.MouseLine & 1, _chip.Get("IRQ_MOUSE") > 0 ? 1 : 0);
            if ((keyboard || mouse) && direction > 0 && ready)
            {
                Assert.True(_model.ReadPort(port) == _chip.Get("D"), $"port {port}: on gates {_chip.Get("D")}");
            }
            Assert.False(_chip.HasConflict);
            _chip.Step();
            Arrive();
            if (_arrivals.Count == 0 && !_computer.Keyboard.HasArrivals && !_computer.Mouse.HasArrivals)
            {
                InputState expected = GateEngine.ReadDevices(_model).Input;
                // The registers get the new pixels one cycle after the mode, but nobody can see that from outside.
                Assert.Equal(_isTold ? expected : expected with { PixelX = State.PixelX, PixelY = State.PixelY }, State);
            }
            _isTold = true;
        }

        /// <summary>One thing at most of each kind, because the chip takes one in a cycle.</summary>
        private void Happen()
        {
            if (_random.Next(1000) < _keys)
            {
                (int code, int character, bool shift, bool ctrl, bool alt) = (_random.Next(122), _random.Next(-3, 300), _random.Next(3) == 0, _random.Next(3) == 0, _random.Next(3) == 0);
                bool isUp = _random.Next(2) == 0;
                bool fits = isUp ? _computer.Keyboard.Release(code, character, shift, ctrl, alt) : _computer.Keyboard.Press(code, character, shift, ctrl, alt);
                Dropped += fits ? 0 : 1;
                _arrivals.Add(() => _ = isUp ? _model.Keyboard.Release(code, character, shift, ctrl, alt) : _model.Keyboard.Press(code, character, shift, ctrl, alt));
            }
            if (_random.Next(12) == 0)
            {
                Mouse(_random.Next(-1, 82), _random.Next(-1, 28), _random.Next(700), _random.Next(500), _random.Next(14), _random.Next(3) == 0 ? _random.Next(-6000, 6000) : 0);
            }
        }

        private void Arrive()
        {
            foreach (Action arrival in _arrivals)
            {
                arrival();
            }
            _arrivals.Clear();
        }

        private void Load()
        {
            _keyboard.Load();
            _mouse.Load();
            _desk.Forget();
            _chip.Settle();
        }

        private IMacroBehavior Create(InstanceNode node)
        {
            IMacroBehavior behavior = Board.CreateMacro(node, _computer);
            _desk = behavior as KeysAndMouseBehavior ?? _desk;
            return behavior;
        }
    }
}
