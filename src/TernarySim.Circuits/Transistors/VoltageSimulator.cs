namespace TernarySim.Circuits.Transistors;

/// <summary>
/// Computes the voltages in a small piece of circuit as they change: every node is a capacitor, every channel a resistor
/// that opens evenly over the first volt above its threshold. The process is that of <see cref="Process"/>.
/// </summary>
/// <remarks>
/// The same model as in the page (<c>web/src/lab/sim/analog.ts</c>), but for any number of cells that are wired together. It
/// sees what counting resistors cannot see: a channel closes again when its own end comes too close to the voltage of its
/// gate, so devices with a high threshold let little through when they are in series.
/// Left out: saturation, the coupling of a gate to its own channel, leakage.
/// </remarks>
public sealed class VoltageSimulator
{
    /// <summary>Volts from one level to the next.</summary>
    public const double Step = 5;

    /// <summary>A node has a level while it is nearer to it than to any other.</summary>
    public const double Margin = Step / 2;

    private const double LowThreshold = 2.5;
    private const double HighThreshold = 7.5;

    /// <summary>Volts above the threshold at which a channel is fully open.</summary>
    private const double Opening = 1;

    /// <summary>Shortest and longest step in picoseconds. The step grows while little moves.</summary>
    private const double ShortestPs = 1;
    private const double LongestPs = 40;

    /// <summary>Volts that the fastest node should move in one step.</summary>
    private const double MovePerStep = 0.05;

    /// <summary>Volts per picosecond below which nothing happens any more.</summary>
    private const double Settled = 4e-6;

    private readonly List<double> _farads = [0, 0, 0];
    private readonly List<bool> _fixed = [true, true, true];
    private readonly List<double> _volts = [-Step, 0, Step];
    private readonly List<Channel> _channels = new List<Channel>();
    private Channel[] _all = [];
    private double[] _now = [];
    private double[] _load = [];
    private double[] _conductance = [];
    private double[] _current = [];

    private readonly record struct Channel(int Gate, int Drain, int Source, bool IsP, double Threshold, double Siemens);

    /// <summary>Adds a node and returns its number. 0, 1 and 2 are the supplies of -5 V, 0 V and +5 V.</summary>
    public int AddNode(double femtoFarads = 0)
    {
        _farads.Add(femtoFarads);
        _fixed.Add(false);
        _volts.Add(0);
        return _farads.Count - 1;
    }

    public void AddLoad(int node, double femtoFarads)
    {
        _farads[node] += femtoFarads;
    }

    /// <summary>A resistor that is always there, for example in place of whatever drives an input.</summary>
    public void AddResistor(int a, int b, double kiloOhms)
    {
        _channels.Add(new Channel(-1, a, b, false, 0, 1 / kiloOhms));
    }

    /// <summary>Adds the devices of a cell.</summary>
    /// <param name="ports">The nodes to use for its inputs and its output, by name.</param>
    /// <returns>For each node of the cell its number here.</returns>
    public int[] AddCell(TransistorCircuit cell, IReadOnlyDictionary<string, int> ports)
    {
        int[] map = cell.Nodes.Select((CircuitNode n) => n.Kind == CircuitNodeKind.Rail ? n.Id : ports.TryGetValue(n.Name, out int known) ? known : AddNode()).ToArray();
        foreach (Transistor device in cell.Devices)
        {
            (int gate, int drain, int source) = (map[device.Gate], map[device.Drain], map[device.Source]);
            _farads[gate] += Process.GateFemtoFarads;
            _farads[drain] += Process.ChannelFemtoFarads;
            _farads[source] += Process.ChannelFemtoFarads;
            double threshold = device.Threshold == ThresholdClass.High ? HighThreshold : LowThreshold;
            _channels.Add(new Channel(gate, drain, source, device.Type == ChannelType.P, threshold, 1 / Process.ChannelKiloOhms));
        }
        return map;
    }

    public double Volts(int node)
    {
        return _volts[node];
    }

    /// <summary>Holds a node at a voltage from now on.</summary>
    public void Hold(int node, double volts)
    {
        _fixed[node] = true;
        _volts[node] = volts;
    }

    /// <summary>Puts a node at a voltage and lets it go.</summary>
    public void Start(int node, double volts)
    {
        _volts[node] = volts;
    }

    /// <summary>Runs until nothing moves any more.</summary>
    /// <param name="watched">Nodes to watch.</param>
    /// <param name="longestPs">Gives up after this time.</param>
    /// <returns>For each watched node the time in ps after which it stays within <see cref="Margin"/> of where it ends; 0 when it always was.</returns>
    public double[] Run(IReadOnlyList<int> watched, double longestPs = 1_000_000)
    {
        _all = _channels.ToArray();
        _now = _volts.ToArray();
        _load = _farads.Select((double f) => Math.Max(1e-3, f)).ToArray();
        _conductance = new double[_now.Length];
        _current = new double[_now.Length];
        List<double> times = new List<double>();
        List<float>[] traces = watched.Select((int _) => new List<float>()).ToArray();
        double step = ShortestPs;
        for (double time = 0; time < longestPs; )
        {
            times.Add(time);
            for (int i = 0; i < traces.Length; i++)
            {
                traces[i].Add((float)_now[watched[i]]);
            }
            step = Math.Min(step, longestPs - time);
            double moved = Advance(step);
            time += step;
            if (moved < Settled * step)
            {
                break;
            }
            step = Math.Clamp(step * Math.Clamp(MovePerStep / moved, 0.3, 1.5), ShortestPs, LongestPs);
        }
        for (int node = 0; node < _now.Length; node++)
        {
            _volts[node] = _now[node];
        }
        double[] arrivals = new double[watched.Count];
        for (int i = 0; i < arrivals.Length; i++)
        {
            double end = _now[watched[i]];
            int last = traces[i].FindLastIndex((float v) => Math.Abs(v - end) > Margin);
            if (last >= 0 && last + 1 < times.Count)
            {
                double before = Math.Abs(traces[i][last] - end);
                double after = Math.Abs(traces[i][last + 1] - end);
                arrivals[i] = times[last] + ((times[last + 1] - times[last]) * (before - Margin) / (before - after));
            }
            else if (last >= 0)
            {
                arrivals[i] = longestPs;
            }
        }
        return arrivals;
    }

    /// <summary>One step in time. Returns how far the fastest node moved.</summary>
    private double Advance(double stepPs)
    {
        double[] volts = _now;
        double[] conductance = _conductance;
        double[] current = _current;
        Array.Clear(conductance);
        Array.Clear(current);
        foreach (ref readonly Channel channel in _all.AsSpan())
        {
            double drain = volts[channel.Drain];
            double source = volts[channel.Source];
            double open = channel.Siemens;
            if (channel.Gate >= 0)
            {
                double gate = volts[channel.Gate];
                double over = (channel.IsP ? Math.Max(drain, source) - gate : gate - Math.Min(drain, source)) - channel.Threshold;
                if (over <= 0)
                {
                    continue;
                }
                open *= Math.Min(1, over / Opening);
            }
            conductance[channel.Drain] += open;
            conductance[channel.Source] += open;
            current[channel.Drain] += open * source;
            current[channel.Source] += open * drain;
        }
        double fastest = 0;
        for (int node = 3; node < volts.Length; node++)
        {
            if (conductance[node] > 0 && !_fixed[node])
            {
                double share = 1 - Math.Exp(-stepPs * conductance[node] / _load[node]);
                double by = ((current[node] / conductance[node]) - volts[node]) * share;
                volts[node] += by;
                fastest = Math.Max(fastest, Math.Abs(by));
            }
        }
        return fastest;
    }
}
