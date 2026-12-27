using System.Collections.Concurrent;

namespace TernarySim.Circuits.Transistors;

/// <summary>
/// Delay of one cell in the usual linear form: a fixed part per input pin, plus a slope times the load outside. Both come from
/// the voltages in the cell: every way in which one input can change is computed with a small and with a large load.
/// </summary>
/// <remarks>
/// Makers of cell libraries do the same and call it characterisation. A node has arrived when it stays within half a level of
/// where it ends (<see cref="VoltageSimulator.Margin"/>); a short pulse on the way counts, since it could be stored.
/// Every input comes through a resistor of one channel, once suddenly and once slowly. A transmission gate has no
/// supply of its own: what its driver has to charge behind the pin is in the figures of this cell, and
/// <see cref="PassDelayNs"/> gives what a weaker driver costs.
/// </remarks>
public sealed class CellTiming
{
    /// <summary>The two loads of the measurement, in femtofarads: about three readers, and about thirty.</summary>
    private const double SmallLoad = 30;
    private const double LargeLoad = 300;

    /// <summary>Extra loads at the input that changes, so that it is once sudden and once as slow as behind a weak gate. The later output counts.</summary>
    private static readonly double[] InputLoads = [0, 90];

    private static readonly ConcurrentDictionary<string, Lazy<CellTiming>> Cache = new();

    private readonly TransistorCircuit _circuit;
    private readonly Dictionary<string, (double FixedNs, double PerFemtoFarad)> _delays = new Dictionary<string, (double FixedNs, double PerFemtoFarad)>();
    private readonly Dictionary<string, double> _pinLoad = new Dictionary<string, double>();
    private readonly Dictionary<string, double> _behindPin = new Dictionary<string, double>();
    private readonly List<string> _passPins = new List<string>();

    private CellTiming(CellDef cell)
    {
        _circuit = TransistorLibrary.For(cell);
        DriveKiloOhms = _circuit.Stages.Where((CircuitStage s) => s.Output == _circuit.Output).Max(Resistance);
        foreach (int input in _circuit.Inputs)
        {
            string pin = _circuit.Nodes[input].Name;
            _pinLoad[pin] = NodeLoad(input);
            _behindPin[pin] = LoadBehind(input, out bool reachesOutput);
            if (reachesOutput)
            {
                _passPins.Add(pin);
            }
        }
        if (cell is FlopDef flop)
        {
            MeasureFlop(flop);
        }
        else
        {
            foreach (int input in _circuit.Inputs)
            {
                string pin = _circuit.Nodes[input].Name;
                AddDelay(pin, InputLoads.Max((double l) => SlowestChange(cell, pin, l, SmallLoad)), InputLoads.Max((double l) => SlowestChange(cell, pin, l, LargeLoad)));
            }
        }
    }

    /// <summary>Data pins that reach the output through transmission gates alone, so that their driver also drives the output.</summary>
    public IReadOnlyList<string> PassPins => _passPins;

    /// <summary>Resistance between the output and the supply that drives it. Counts one channel for the driver of a pass pin.</summary>
    public double DriveKiloOhms { get; }

    /// <summary>For flip-flops: how long before the clock edge the inputs must be steady.</summary>
    public double SetupNs { get; private set; }

    public static CellTiming For(CellDef cell)
    {
        return Cache.GetOrAdd(cell.Name, (string _) => new Lazy<CellTiming>(() => new CellTiming(cell))).Value;
    }

    /// <summary>What the pin adds to the load of whoever drives it, without wiring.</summary>
    public double PinFemtoFarads(string pin)
    {
        return _pinLoad[pin];
    }

    /// <summary>Time from a change on an input pin to the output. For flip-flops only CLK has one.</summary>
    public double DelayNs(string pin, double outsideFemtoFarads)
    {
        (double fixedNs, double perFemtoFarad) = _delays[pin];
        return fixedNs + (perFemtoFarad * outsideFemtoFarads);
    }

    /// <summary>Extra time to charge everything behind the transmission gates of a pin when its driver is weaker than one channel.</summary>
    public double PassDelayNs(string pin, double driverKiloOhms)
    {
        return Process.DelayNs(Math.Max(0, driverKiloOhms - Process.ChannelKiloOhms), _behindPin[pin]);
    }

    private void AddDelay(string pin, double small, double large)
    {
        double slope = Math.Max(0, (large - small) / (LargeLoad - SmallLoad));
        _delays[pin] = (small - (slope * SmallLoad), slope);
    }

    private static double VoltsOf(byte level)
    {
        return (level - 1) * VoltageSimulator.Step;
    }

    /// <summary>A copy of the cell with a driver at every input.</summary>
    private sealed class Bench
    {
        private readonly Dictionary<string, int> _sources = new Dictionary<string, int>();
        private readonly int _reference;

        /// <param name="moving">The input that is going to change.</param>
        /// <param name="inputLoad">Extra load of its driver.</param>
        public Bench(CellTiming timing, string moving, double inputLoad, double load)
        {
            Dictionary<string, int> ports = new Dictionary<string, int>();
            foreach (int input in timing._circuit.Inputs)
            {
                string pin = timing._circuit.Nodes[input].Name;
                _sources[pin] = Volts.AddNode();
                ports[pin] = Volts.AddNode(pin == moving ? inputLoad : 0);
                Volts.AddResistor(_sources[pin], ports[pin], Process.ChannelKiloOhms);
            }
            // The same driver without what lies behind transmission gates: when it arrives, the clock for the delay starts.
            _reference = Volts.AddNode(inputLoad + timing._pinLoad[moving]);
            Volts.AddResistor(_sources[moving], _reference, Process.ChannelKiloOhms);
            Nodes = Volts.AddCell(timing._circuit, ports);
            Volts.AddLoad(Nodes[timing._circuit.Output], load);
        }

        public VoltageSimulator Volts { get; } = new VoltageSimulator();

        /// <summary>For each node of the cell its number in the simulator.</summary>
        public int[] Nodes { get; }

        public void Set(string pin, byte level)
        {
            Volts.Hold(_sources[pin], VoltsOf(level));
        }

        public void Settle()
        {
            Volts.Run([]);
        }

        /// <summary>Time in ns from the arrival of the input to that of the last of these nodes.</summary>
        public double Measure(params int[] nodes)
        {
            double[] times = Volts.Run([_reference, .. nodes]);
            return (times[1..].Max() - times[0]) / 1000;
        }
    }

    private double SlowestChange(CellDef cell, string moving, double inputLoad, double load)
    {
        string[] pins = _circuit.Inputs.Select((int i) => _circuit.Nodes[i].Name).ToArray();
        byte[][] allowed = pins.Select((string p) => cell.Port(p).Binary ? new byte[] { Level.Minus, Level.Plus } : [Level.Minus, Level.Zero, Level.Plus]).ToArray();
        int mine = Array.IndexOf(pins, moving);
        int output = _circuit.Output;
        double worst = 0;
        int others = allowed.Where((byte[] _, int i) => i != mine).Aggregate(1, (int product, byte[] a) => product * a.Length);
        for (int combination = 0; combination < others; combination++)
        {
            Bench bench = new Bench(this, moving, inputLoad, load);
            int rest = combination;
            for (int i = 0; i < pins.Length; i++)
            {
                if (i != mine)
                {
                    bench.Set(pins[i], allowed[i][rest % allowed[i].Length]);
                    rest /= allowed[i].Length;
                }
            }
            foreach (byte from in allowed[mine])
            {
                foreach (byte to in allowed[mine].Where((byte l) => l != from))
                {
                    // A bus that nobody drives may be at any level when its driver starts.
                    foreach (byte left in _circuit.IsTriState ? new[] { Level.Minus, Level.Zero, Level.Plus } : [Level.Zero])
                    {
                        bench.Set(moving, from);
                        bench.Settle();
                        if (_circuit.IsTriState && moving == "EN" && from == Level.Minus)
                        {
                            bench.Volts.Start(bench.Nodes[output], VoltsOf(left));
                        }
                        bench.Set(moving, to);
                        worst = Math.Max(worst, bench.Measure(bench.Nodes[output]));
                    }
                }
            }
        }
        return worst;
    }

    /// <summary>
    /// Clock to output: from the arrival of + at the clock to that of the trit at Q. Setup: from the arrival of a change at an
    /// input to the moment when the master latch holds it all the way round its loop.
    /// </summary>
    private void MeasureFlop(FlopDef flop)
    {
        string[] others = _circuit.Inputs.Select((int i) => _circuit.Nodes[i].Name).Where((string p) => p is not "CLK" and not "D").ToArray();
        byte[] levels = [Level.Minus, Level.Zero, Level.Plus];
        int master = _circuit.Node(FlopCircuit.Master).Id;
        int back = _circuit.Node("master back").Id;

        Bench Prepare(string moving, double inputLoad, double load, byte stored)
        {
            Bench bench = new Bench(this, moving, inputLoad, load);
            if (flop.HasEnable)
            {
                bench.Set("EN", Level.Plus);
            }
            if (flop.ResetTo.HasValue)
            {
                bench.Set("RST", Level.Minus);
            }
            bench.Set("D", stored);
            foreach (byte clock in new[] { Level.Minus, Level.Zero, Level.Plus, Level.Zero, Level.Minus })
            {
                bench.Set("CLK", clock);
                bench.Settle();
            }
            return bench;
        }

        double[] toOutput = new double[2];
        foreach ((byte stored, byte next, double inputLoad) in levels.SelectMany((byte _) => levels, (byte s, byte n) => (s, n))
            .Where(((byte Stored, byte Next) c) => c.Stored != c.Next)
            .SelectMany(((byte Stored, byte Next) _) => InputLoads, ((byte Stored, byte Next) c, double l) => (c.Stored, c.Next, l)))
        {
            for (int i = 0; i < toOutput.Length; i++)
            {
                Bench bench = Prepare("CLK", inputLoad, i == 0 ? SmallLoad : LargeLoad, stored);
                bench.Set("D", next);
                bench.Settle();
                bench.Set("CLK", Level.Zero);
                bench.Settle();
                bench.Set("CLK", Level.Plus);
                toOutput[i] = Math.Max(toOutput[i], bench.Measure(bench.Nodes[_circuit.Output]));
            }
            Bench data = Prepare("D", inputLoad, SmallLoad, stored);
            data.Set("D", next);
            SetupNs = Math.Max(SetupNs, data.Measure(data.Nodes[master], data.Nodes[back]));
            foreach (string pin in others)
            {
                // The control pin switches between the stored trit, or the reset value, and the one at D.
                Bench control = Prepare(pin, inputLoad, SmallLoad, stored);
                byte idle = pin == "EN" ? Level.Minus : Level.Plus;
                control.Set(pin, idle);
                control.Settle();
                control.Set("D", next);
                control.Settle();
                foreach (byte level in new[] { Level.FromTrit(-Level.ToTrit(idle)), idle })
                {
                    control.Set(pin, level);
                    SetupNs = Math.Max(SetupNs, control.Measure(control.Nodes[master], control.Nodes[back]));
                }
            }
        }
        AddDelay("CLK", toOutput[0], toOutput[1]);
    }

    /// <summary>Total load of the nodes that open transmission gates connect to an input.</summary>
    private double LoadBehind(int input, out bool reachesOutput)
    {
        double load = 0;
        HashSet<int> reached = [input];
        Queue<int> pending = new Queue<int>([input]);
        while (pending.TryDequeue(out int node))
        {
            foreach (PassStage stage in _circuit.Stages.OfType<PassStage>().Where((PassStage s) => !s.IsFeedback && s.Rows.Any((PassRow r) => r.From == node)))
            {
                if (reached.Add(stage.Output))
                {
                    load += NodeLoad(stage.Output);
                    pending.Enqueue(stage.Output);
                }
            }
        }
        reachesOutput = reached.Contains(_circuit.Output);
        return load;
    }

    private double Resistance(CircuitStage stage)
    {
        return stage switch
        {
            StaticStage s => new[] { s.PullUp, s.Middle, s.PullDown }.Max((SwitchNetwork? n) => n?.Height ?? 0) * Process.ChannelKiloOhms,
            PassStage p => p.Rows.Max((PassRow r) => SourceResistance(r.From) + (r.Gates.Count * Process.ChannelKiloOhms)),
            _ => 0,
        };
    }

    private double SourceResistance(int node)
    {
        return _circuit.Stages.Where((CircuitStage s) => s.Output == node && !s.IsFeedback).Select(Resistance).DefaultIfEmpty(Process.ChannelKiloOhms).Max();
    }

    private double NodeLoad(int node)
    {
        return (_circuit.Devices.Count((Transistor d) => d.Gate == node) * Process.GateFemtoFarads)
            + (_circuit.ChannelsAt[node].Length * Process.ChannelFemtoFarads);
    }
}
