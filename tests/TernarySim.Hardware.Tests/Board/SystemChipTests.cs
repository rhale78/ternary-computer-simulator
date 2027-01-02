using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Hardware.Cpu;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>Sound and system port in gates against the devices of the fast engine, and the waves on the speaker wire against the contract.</summary>
public sealed class SystemChipTests
{
    [Fact]
    public void Chip_and_devices_agree_in_every_cycle()
    {
        Parallel.For(0, 12, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) => new Bench(seed).Run(seed < 6 ? 3000 : 15_000));
    }

    [Fact]
    public void The_switches_in_the_circuit_do_the_same_as_the_gates()
    {
        new Bench(5, transistors: true).Run(400);
    }

    /// <summary>Phase, wave, sample, counter: all of it as docs/spec/02-machine.md says, in every cycle.</summary>
    [Theory]
    [InlineData(-1, 13)]
    [InlineData(0, 13)]
    [InlineData(1, 13)]
    [InlineData(0, 5)]
    public void The_speaker_wire_follows_the_contract(int wave, int volume)
    {
        Bench bench = new Bench(1);
        (int Voice, int Frequency, int Volume, int Wave)[] voices = [(-1, 14_321, volume, wave), (0, 3_000, 13, 0), (1, 90_001, 7, 1)];
        foreach ((int voice, int frequency, int loud, int shape) in voices)
        {
            bench.Write(81, voice);
            bench.Write(83, loud);
            bench.Write(84, shape);
        }
        // From here on they run, so everything before it begins at 0.
        long[] phases = new long[3];
        int[] hiss = new int[3];
        int[] samples = new int[3];
        int[] running = new int[3];
        int[] noise = [.. Enumerable.Repeat(1, 11)];
        int pace = 0;
        int mix = 0;
        int rest = 0;
        int speaker = 0;
        const int half = 2_391_484;
        void Follow()
        {
            int total = rest + mix;
            speaker = total > 1093 ? 1 : total < -1093 ? -1 : 0;
            rest = total - (2187 * speaker);
            mix = samples.Sum();
            bool sounds = running.Any((int f) => f > 0);
            bool step = sounds && pace != 11;
            pace = !sounds ? pace : pace == 11 ? -11 : pace + 1;
            bool isAsked = false;
            for (int i = 0; i < 3; i++)
            {
                int q = (int)Math.Round((double)phases[i] / 59_049);
                int level = voices[i].Wave switch { -1 => 20 * Math.Sign(q), 0 => 20 - Math.Abs(q), _ => 20 * hiss[i] };
                samples[i] = running[i] > 0 ? level * voices[i].Volume : 0;
                if (step && running[i] > 0)
                {
                    phases[i] += running[i];
                    if (phases[i] > half)
                    {
                        phases[i] -= (2 * half) + 1;
                        isAsked |= voices[i].Wave == 1;
                        hiss[i] = voices[i].Wave == 1 ? noise[0] : hiss[i];
                    }
                }
            }
            if (isAsked)
            {
                noise = [T3.Wrap9(noise[1] - noise[10] + 3) is int n ? ((n + 1) % 3) - 1 : 0, .. noise[..10]];
            }
        }
        for (int i = 0; i < 3; i++)
        {
            bench.Write(81, voices[i].Voice);
            Follow();
            bench.Write(82, voices[i].Frequency);
            Follow();
            running[i] = voices[i].Frequency;
        }
        List<int> heard = [];
        for (int cycle = 0; cycle < 4000; cycle++)
        {
            Assert.True(speaker == bench.Left, $"cycle {cycle}: {speaker}, on gates {bench.Left}");
            heard.Add(speaker);
            bench.Cycle();
            Follow();
        }
        Assert.Equal(3, heard.Distinct().Count());
    }

    /// <summary>Phase after phase the same sound on both wires, on one, or on the other.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void A_voice_goes_left_right_or_both_ways(int side)
    {
        Bench bench = new Bench(1);
        bench.Write(85, side);
        bench.Write(84, -1);
        bench.Write(82, 4000);
        (int left, int right) = (0, 0);
        for (int cycle = 0; cycle < 2000; cycle++)
        {
            bench.Cycle();
            left += Math.Abs(bench.Left);
            right += Math.Abs(bench.Right);
        }
        Assert.Equal((side < 1, side > -1), (left > 100, right > 100));
        Assert.True(side != 0 || left == right);
    }

    /// <summary>The volume that the gates have after each beat of the quickest envelope.</summary>
    [Fact]
    public void An_envelope_swells_and_fades()
    {
        Bench bench = new Bench(1);
        bench.Write(83, 11);
        bench.Write(80, 1 + 3 + 9 - 81 - 243 - (4 * T3.Pow3(16)));
        List<int> volumes = [];
        for (int beat = 0; beat < 7; beat++)
        {
            for (int cycle = 0; cycle < 2187; cycle++)
            {
                bench.Cycle();
            }
            volumes.Add(bench.Volume);
        }
        Assert.Equal([12, 13, 13, 13, 12, 11, 11], volumes);
    }

    /// <summary>A tone of 4,000 Hz goes round 40 times in 50,000 cycles of a 5 MHz clock.</summary>
    [Fact]
    public void The_frequency_is_in_hertz()
    {
        Bench bench = new Bench(1);
        bench.Write(84, -1);
        bench.Write(82, 4000);
        int rounds = 0;
        int before = 0;
        long sum = 0;
        for (int cycle = 0; cycle < 50_000; cycle++)
        {
            bench.Cycle();
            int phase = bench.Phase;
            rounds += phase < before ? 1 : 0;
            before = phase;
            sum += bench.Left;
        }
        Assert.InRange(rounds, 39, 40);
        Assert.InRange(sum, -200, 200);
    }

    [Fact]
    public void A_silent_chip_stands_still()
    {
        Bench bench = new Bench(1);
        bench.Write(82, 4000);
        for (int i = 0; i < 500; i++)
        {
            bench.Cycle();
        }
        bench.Write(82, 0);
        bench.Cycle();
        bench.Cycle();
        bench.Cycle();
        int phase = bench.Phase;
        for (int i = 0; i < 100; i++)
        {
            Assert.Equal(0, bench.Left);
            bench.Cycle();
        }
        Assert.Equal(phase, bench.Phase);
    }

    private sealed class Bench
    {
        private static readonly Lazy<Design> Circuit = new(CreateCircuit);

        private readonly Random _random;
        private readonly Computer _computer = new Computer(new ComputerOptions { RandomSeed = 7 });
        private readonly Computer _model = new Computer(new ComputerOptions { RandomSeed = 7 });
        private readonly ICircuitSimulator _chip;
        private readonly SystemTransfer _transfer;
        private readonly int[] _phase;
        private int _turn = 1;
        private readonly List<string> _log = [];
        private readonly List<string> _modelLog = [];

        public Bench(int seed, bool transistors = false)
        {
            _random = new Random(seed);
            Design design = Circuit.Value;
            _chip = transistors ? new TransistorSimulator(design, (InstanceNode node) => Board.CreateMacro(node, _computer)) : new CircuitSimulator(design, (InstanceNode node) => Board.CreateMacro(node, _computer));
            _transfer = new SystemTransfer(_chip, _computer, "chip/");
            _phase = design.Find("chip/sound/voice_zero/phase").PortNets("Q").ToArray();
            Listen(_computer, _log);
            Listen(_model, _modelLog);
            _chip.Set("RST", 1);
            _chip.Step();
            _chip.Set("RST", -1);
            _chip.Settle();
            Assert.Equal(SystemTransfer.Read(_model), _transfer.Read());
            _transfer.Load();
            _chip.Settle();
        }

        public int Left => _chip.Get("LEFT");

        public int Right => _chip.Get("RIGHT");

        public int Phase => _chip.Read(_phase);

        public int Volume => _transfer.Read().Zero.Volume;

        public void Run(int cycles)
        {
            int[] words = [0, 1, 2, -1, 3, 12, 13, 14, 27, -14, 65, 440, 5000, 3 + 6561, -4 * T3.Pow3(16) - 1 - 3 + 9 + 81, -3 * T3.Pow3(16) + 1 - 9, T3.WordMax, -T3.WordMax, 19_683 + 2];
            for (int cycle = 0; cycle < cycles; cycle++)
            {
                int port = _random.Next(3) == 0 ? 0 : _random.Next(2) == 0 ? _random.Next(77, 86) : _random.Next(95, 104);
                int value = _random.Next(3) == 0 ? _random.Next(-T3.WordMax, T3.WordMax) : words[_random.Next(words.Length)];
                if (_random.Next(200) == 0)
                {
                    _computer.System.ClockKilohertz = _model.System.ClockKilohertz = _random.Next(1, 20_000);
                }
                if (_random.Next(50) == 0)
                {
                    _transfer.Load();
                }
                Cycle(port, _random.Next(3) - 1, _random.Next(3) != 0, value);
            }
            Assert.Equal(_modelLog, _log);
            Assert.NotEmpty(_log);
        }

        public void Write(int port, int value)
        {
            Cycle(port, -1, true, value);
        }

        public void Cycle(int port = 0, int direction = 0, bool ready = true, int value = 0)
        {
            bool sound = port is >= 77 and <= 85;
            bool system = port >= 95;
            _turn = -_turn;
            _chip.Set("TURN", _turn);
            _chip.Set("SEL_SOUND", sound ? 1 : -1);
            _chip.Set("SEL_SYSTEM", system ? 1 : -1);
            _chip.Set("REG", sound ? port - 81 : system ? port - 99 : 0);
            _chip.Set("RW", direction);
            _chip.Set("READY", ready ? 1 : -1);
            _chip.Set("DRIVE", direction < 0 ? 1 : -1);
            _chip.Set("VALUE", value);
            _chip.Settle();
            if (direction > 0 && ready && (sound || system))
            {
                if (port == 97)
                {
                    // Nobody can know it, but both are asked.
                    _ = _model.ReadPort(port);
                    Assert.NotEqual(0, _chip.Get("BUS"));
                }
                else
                {
                    int expected = _model.ReadPort(port);
                    Assert.True(expected == _chip.Get("BUS"), $"port {port}: {expected}, on gates {_chip.Get("BUS")}");
                }
            }
            Assert.False(_chip.HasConflict);
            // The registers change with the clock edge, and so does what a program writes. The envelopes go first.
            _model.Sound.Advance(1);
            _computer.Sound.Advance(1);
            _chip.Step();
            if (direction < 0 && ready && (sound || system))
            {
                _model.WritePort(port, value);
            }
            Assert.Equal(SystemTransfer.Read(_model), _transfer.Read());
            Assert.Equal(SystemTransfer.Read(_model), SystemTransfer.Read(_computer));
        }

        private static Design CreateCircuit()
        {
            ModuleBuilder b = new ModuleBuilder("SystemBench");
            Sig bus = b.Wire("bus", 18);
            // On the board the pipeline moves on with the clock edge. Here a wire that changes in every cycle ends the access, or a random number would be read twice.
            Sig turn = b.Input("TURN", 1, NetRole.Control, true);
            ModuleInstance chip = b.Add(SystemChip.Module.Value, "chip",
                ("REG", b.Input("REG", 2)), ("RW", b.Input("RW")), ("READY", b.Input("READY", 1, NetRole.Control, true)), ("SEL_SOUND", b.Input("SEL_SOUND", 1, NetRole.Control, true)),
                ("SEL_SYSTEM", b.And("select_system", b.Input("SEL_SYSTEM", 1, NetRole.Control, true), b.Gate(Gates.Xor2, "is_new", turn, b.Reg("turn_before", turn)))), ("D", bus));
            b.DriveBus("driver", bus, b.Input("DRIVE", 1, NetRole.Control, true), b.Input("VALUE", 18));
            b.Output("BUS", bus);
            b.Output("LEFT", chip["LEFT"]);
            b.Output("RIGHT", chip["RIGHT"]);
            return Design.Elaborate(b.Build());
        }

        private static void Listen(Computer computer, List<string> log)
        {
            computer.System.DebugText += (string text) => log.Add("text " + text);
            computer.System.PostCodeChanged += (int code) => log.Add("post " + code);
            computer.Sound.Changed += (int voice, VoiceState state) => log.Add($"voice {voice} {state}");
        }
    }
}
