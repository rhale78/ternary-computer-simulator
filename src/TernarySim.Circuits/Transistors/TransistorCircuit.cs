namespace TernarySim.Circuits.Transistors;

public enum ChannelType
{
    N,
    P,
}

/// <summary>Low threshold devices switch at half a rail step (2.5 V), high threshold devices at one and a half (7.5 V).</summary>
public enum ThresholdClass
{
    Low,
    High,
}

public enum CircuitNodeKind
{
    /// <summary>A supply rail.</summary>
    Rail,
    Input,
    Output,

    /// <summary>An internal wire that drives the gate of some device, so its level matters.</summary>
    Signal,

    /// <summary>The joint between two devices in series. Its level only matters while the path conducts.</summary>
    Stack,
}

/// <param name="Id">Index in <see cref="TransistorCircuit.Nodes"/>. 0, 1 and 2 are the rails -5 V, 0 V and +5 V.</param>
/// <param name="Name">Short name, shown on the schematic.</param>
/// <param name="Kind">What the node is for.</param>
/// <param name="Meaning">One plain phrase for tooltips.</param>
public sealed record CircuitNode(int Id, string Name, CircuitNodeKind Kind, string Meaning);

/// <param name="Id">Index in <see cref="TransistorCircuit.Devices"/>.</param>
/// <param name="Name">P1, N1 and so on, unique in the cell.</param>
/// <param name="Type">Channel type.</param>
/// <param name="Threshold">Threshold class.</param>
/// <param name="Gate">Node that controls the channel.</param>
/// <param name="Drain">Channel end towards the output.</param>
/// <param name="Source">Channel end towards the supply rail or the data input.</param>
/// <param name="Group">What it belongs to: decode A, pull up, middle, pull down, pass and similar.</param>
/// <param name="Stage">Index in <see cref="TransistorCircuit.Stages"/>.</param>
/// <param name="Condition">When it conducts, in words: "A is -".</param>
public sealed record Transistor(
    int Id,
    string Name,
    ChannelType Type,
    ThresholdClass Threshold,
    int Gate,
    int Drain,
    int Source,
    string Group,
    int Stage,
    string Condition);

/// <summary>Devices in series and parallel between two nodes, listed from top to bottom and left to right.</summary>
public abstract record SwitchNetwork
{
    /// <summary>Most devices that lie in series on any path.</summary>
    public abstract int Height { get; }
}

public sealed record DeviceSwitch(int Device) : SwitchNetwork
{
    public override int Height => 1;
}

public sealed record SeriesSwitch(IReadOnlyList<SwitchNetwork> Parts) : SwitchNetwork
{
    public override int Height => Parts.Sum((SwitchNetwork p) => p.Height);
}

public sealed record ParallelSwitch(IReadOnlyList<SwitchNetwork> Parts) : SwitchNetwork
{
    public override int Height => Parts.Max((SwitchNetwork p) => p.Height);
}

/// <summary>A part of a circuit that drives one node.</summary>
/// <param name="Id">Index in <see cref="TransistorCircuit.Stages"/>.</param>
/// <param name="Name">What it is, such as "NTI" or "output".</param>
/// <param name="Column">Column of the schematic, from the left.</param>
/// <param name="Band">Row within the column, from the top.</param>
/// <param name="Output">The node it drives.</param>
/// <param name="IsFeedback">True when it closes a storage loop.</param>
public abstract record CircuitStage(int Id, string Name, int Column, int Band, int Output, bool IsFeedback);

/// <summary>Networks from the output to the +5 V, 0 V and -5 V rails.</summary>
public sealed record StaticStage(int Id, string Name, int Column, int Band, int Output, bool IsFeedback, SwitchNetwork? PullUp, SwitchNetwork? Middle, SwitchNetwork? PullDown)
    : CircuitStage(Id, Name, Column, Band, Output, IsFeedback);

/// <summary>Transmission gates from data nodes to the output, plus at most one device that ties the output to a rail.</summary>
public sealed record PassStage(int Id, string Name, int Column, int Band, int Output, bool IsFeedback, IReadOnlyList<PassRow> Rows, int? TieDevice)
    : CircuitStage(Id, Name, Column, Band, Output, IsFeedback);

/// <summary>Transmission gates in series from <paramref name="From"/> to the output of the stage.</summary>
public sealed record PassRow(int From, IReadOnlyList<PassGate> Gates);

/// <summary>A transmission gate. Either device is null where a single one is enough.</summary>
public sealed record PassGate(int Left, int Right, int? NDevice, int? PDevice);

/// <summary>A cell as MOSFETs between three supply rails.</summary>
public sealed class TransistorCircuit
{
    public const int RailMinus = 0;
    public const int RailZero = 1;
    public const int RailPlus = 2;

    internal TransistorCircuit(string cellName, IReadOnlyList<CircuitNode> nodes, IReadOnlyList<Transistor> devices, IReadOnlyList<CircuitStage> stages, bool triState)
    {
        CellName = cellName;
        Nodes = nodes;
        Devices = devices;
        Stages = stages;
        IsTriState = triState;
        Inputs = nodes.Where((CircuitNode n) => n.Kind == CircuitNodeKind.Input).Select((CircuitNode n) => n.Id).ToArray();
        Output = nodes.Single((CircuitNode n) => n.Kind == CircuitNodeKind.Output).Id;
        List<int>[] channels = nodes.Select((CircuitNode _) => new List<int>()).ToArray();
        foreach (Transistor device in devices)
        {
            channels[device.Drain].Add(device.Id);
            channels[device.Source].Add(device.Id);
        }
        ChannelsAt = channels.Select((List<int> c) => c.ToArray()).ToArray();
    }

    public string CellName { get; }

    public IReadOnlyList<CircuitNode> Nodes { get; }

    public IReadOnlyList<Transistor> Devices { get; }

    public IReadOnlyList<CircuitStage> Stages { get; }

    /// <summary>Input nodes in port order. Solvers take levels in this order.</summary>
    public IReadOnlyList<int> Inputs { get; }

    public int Output { get; }

    /// <summary>True when the output may be left floating on purpose.</summary>
    public bool IsTriState { get; }

    /// <summary>For each node, the devices whose channel ends there.</summary>
    internal int[][] ChannelsAt { get; }

    public CircuitNode Node(string name)
    {
        return Nodes.FirstOrDefault((CircuitNode n) => n.Name == name)
            ?? throw new ArgumentException($"{CellName} has no node called {name}.");
    }

    internal bool IsSource(int node)
    {
        return Nodes[node].Kind is CircuitNodeKind.Rail or CircuitNodeKind.Input;
    }
}
