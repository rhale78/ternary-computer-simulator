namespace TernarySim.Circuits.Transistors;

/// <summary>A series-parallel network that has no devices yet. Listed from top to bottom of the schematic.</summary>
internal abstract record SwitchSpec
{
    public static LeafSpec N(int gate, string condition)
    {
        return new LeafSpec(ChannelType.N, ThresholdClass.Low, gate, condition);
    }

    public static LeafSpec NHigh(int gate, string condition)
    {
        return new LeafSpec(ChannelType.N, ThresholdClass.High, gate, condition);
    }

    public static LeafSpec P(int gate, string condition)
    {
        return new LeafSpec(ChannelType.P, ThresholdClass.Low, gate, condition);
    }

    public static LeafSpec PHigh(int gate, string condition)
    {
        return new LeafSpec(ChannelType.P, ThresholdClass.High, gate, condition);
    }

    public static SwitchSpec Series(params IEnumerable<SwitchSpec> parts)
    {
        SwitchSpec[] flat = parts.SelectMany((SwitchSpec p) => p is SeriesSpec s ? s.Parts : [p]).ToArray();
        return flat.Length == 1 ? flat[0] : new SeriesSpec(flat);
    }

    public static SwitchSpec Parallel(params IEnumerable<SwitchSpec> parts)
    {
        SwitchSpec[] flat = parts.SelectMany((SwitchSpec p) => p is ParallelSpec s ? s.Parts : [p]).ToArray();
        return flat.Length == 1 ? flat[0] : new ParallelSpec(flat);
    }
}

internal sealed record LeafSpec(ChannelType Type, ThresholdClass Threshold, int Gate, string Condition) : SwitchSpec;

internal sealed record SeriesSpec(IReadOnlyList<SwitchSpec> Parts) : SwitchSpec;

internal sealed record ParallelSpec(IReadOnlyList<SwitchSpec> Parts) : SwitchSpec;

/// <summary>A transmission gate that is open while the N gate is + and the P gate is -.</summary>
internal readonly record struct PassSpec(int NGate, int PGate, string Condition);

internal sealed record PassRowSpec(int From, params PassSpec[] Gates);

/// <summary>A device from a rail to the output of a pass stage.</summary>
internal sealed record TieSpec(int Rail, LeafSpec Device);

/// <summary>Collects nodes, devices and stages of one cell.</summary>
internal sealed class CircuitBuilder
{
    private readonly List<CircuitNode> _nodes =
    [
        new CircuitNode(TransistorCircuit.RailMinus, "-5 V", CircuitNodeKind.Rail, "negative supply, level -"),
        new CircuitNode(TransistorCircuit.RailZero, "0 V", CircuitNodeKind.Rail, "middle supply, level 0"),
        new CircuitNode(TransistorCircuit.RailPlus, "+5 V", CircuitNodeKind.Rail, "positive supply, level +"),
    ];

    private readonly List<Transistor> _devices = new List<Transistor>();
    private readonly List<CircuitStage> _stages = new List<CircuitStage>();
    private int _column;
    private int _band;
    private int _pCount;
    private int _nCount;
    private int _stackCount;

    public int Input(string name)
    {
        return AddNode(name, CircuitNodeKind.Input, "input " + name);
    }

    public int Output(string name)
    {
        return AddNode(name, CircuitNodeKind.Output, "output " + name);
    }

    public int Signal(string name, string meaning)
    {
        return AddNode(name, CircuitNodeKind.Signal, meaning);
    }

    /// <summary>Later stages go to the next row of the schematic.</summary>
    public void NextBand()
    {
        _band++;
    }

    /// <summary>Later stages go to the right of all stages so far.</summary>
    public void NextColumn()
    {
        _column++;
        _band = 0;
    }

    /// <param name="name">Name of the stage.</param>
    /// <param name="group">Group of all its devices, or null for pull up, middle and pull down.</param>
    /// <param name="output">Node it drives.</param>
    /// <param name="up">Network to +5 V.</param>
    /// <param name="middle">Network to 0 V.</param>
    /// <param name="down">Network to -5 V.</param>
    /// <param name="feedback">True when it is part of the return path of a latch.</param>
    public void Static(string name, string? group, int output, SwitchSpec? up, SwitchSpec? middle, SwitchSpec? down, bool feedback = false)
    {
        SwitchNetwork? upNet = up is null ? null : Place(up, TransistorCircuit.RailPlus, output, group ?? "pull up", true);
        SwitchNetwork? middleNet = middle is null ? null : Place(middle, TransistorCircuit.RailZero, output, group ?? "middle", true);
        SwitchNetwork? downNet = down is null ? null : Place(down, output, TransistorCircuit.RailMinus, group ?? "pull down", false);
        _stages.Add(new StaticStage(_stages.Count, name, _column, _band, output, feedback, upNet, middleNet, downNet));
    }

    public void Pass(string name, string group, int output, IReadOnlyList<PassRowSpec> rows, TieSpec? tie = null, bool feedback = false)
    {
        List<PassRow> placed = new List<PassRow>();
        foreach (PassRowSpec row in rows)
        {
            List<PassGate> gates = new List<PassGate>();
            int left = row.From;
            for (int i = 0; i < row.Gates.Length; i++)
            {
                PassSpec spec = row.Gates[i];
                int right = i == row.Gates.Length - 1 ? output : NewStack();
                int p = AddDevice(ChannelType.P, ThresholdClass.Low, spec.PGate, right, left, group, spec.Condition);
                int n = AddDevice(ChannelType.N, ThresholdClass.Low, spec.NGate, right, left, group, spec.Condition);
                gates.Add(new PassGate(left, right, n, p));
                left = right;
            }
            placed.Add(new PassRow(row.From, gates));
        }
        int? tieDevice = tie is null
            ? null
            : AddDevice(tie.Device.Type, tie.Device.Threshold, tie.Device.Gate, output, tie.Rail, group, tie.Device.Condition);
        _stages.Add(new PassStage(_stages.Count, name, _column, _band, output, feedback, placed, tieDevice));
    }

    /// <summary>One device used as a switch. Only right where it never has to pass the level it is bad at.</summary>
    public void PassSingle(int output, int from, LeafSpec spec)
    {
        int device = AddDevice(spec.Type, spec.Threshold, spec.Gate, output, from, "pass", spec.Condition);
        PassGate gate = spec.Type == ChannelType.N ? new PassGate(from, output, device, null) : new PassGate(from, output, null, device);
        _stages.Add(new PassStage(_stages.Count, "pass", _column, _band, output, false, [new PassRow(from, [gate])], null));
    }

    public TransistorCircuit Build(string cellName, bool triState = false)
    {
        return new TransistorCircuit(cellName, _nodes, _devices, _stages, triState);
    }

    private SwitchNetwork Place(SwitchSpec spec, int top, int bottom, string group, bool railOnTop)
    {
        switch (spec)
        {
            case LeafSpec leaf:
                return new DeviceSwitch(railOnTop
                    ? AddDevice(leaf.Type, leaf.Threshold, leaf.Gate, bottom, top, group, leaf.Condition)
                    : AddDevice(leaf.Type, leaf.Threshold, leaf.Gate, top, bottom, group, leaf.Condition));
            case ParallelSpec parallel:
                return new ParallelSwitch(parallel.Parts.Select((SwitchSpec p) => Place(p, top, bottom, group, railOnTop)).ToArray());
            case SeriesSpec series:
            {
                List<SwitchNetwork> parts = new List<SwitchNetwork>();
                int upper = top;
                for (int i = 0; i < series.Parts.Count; i++)
                {
                    int lower = i == series.Parts.Count - 1 ? bottom : NewStack();
                    parts.Add(Place(series.Parts[i], upper, lower, group, railOnTop));
                    upper = lower;
                }
                return new SeriesSwitch(parts);
            }
            default:
                throw new ArgumentException("Unknown network part.");
        }
    }

    private int AddDevice(ChannelType type, ThresholdClass threshold, int gate, int drain, int source, string group, string condition)
    {
        string name = type == ChannelType.P ? "P" + ++_pCount : "N" + ++_nCount;
        _devices.Add(new Transistor(_devices.Count, name, type, threshold, gate, drain, source, group, _stages.Count, condition));
        return _devices.Count - 1;
    }

    private int NewStack()
    {
        return AddNode("j" + ++_stackCount, CircuitNodeKind.Stack, "joint between devices in series");
    }

    private int AddNode(string name, CircuitNodeKind kind, string meaning)
    {
        if (_nodes.Any((CircuitNode n) => n.Name == name))
        {
            throw new ArgumentException($"There are two nodes called {name}.");
        }
        _nodes.Add(new CircuitNode(_nodes.Count, name, kind, meaning));
        return _nodes.Count - 1;
    }
}
