namespace TernarySim.Circuits;

/// <summary>What a net carries. The views use it to colour, show and hide wires.</summary>
public enum NetRole
{
    Data,
    Address,
    Control,
    Clock,
    Flag,
    Power,
}

public enum PortDirection
{
    In,
    Out,
    InOut,
}

/// <summary>Level codes shared by every simulator and by the web protocol.</summary>
public static class Level
{
    public const byte Minus = 0;
    public const byte Zero = 1;
    public const byte Plus = 2;

    /// <summary>Nothing drives the net, and no resistor holds it. The simulation reads it as 0.</summary>
    public const byte Floating = 3;

    /// <summary>Two drivers disagree.</summary>
    public const byte Conflict = 4;

    public static byte FromTrit(int trit)
    {
        return (byte)(trit + 1);
    }

    public static int ToTrit(byte level)
    {
        return level <= Plus ? level - 1 : 0;
    }
}

/// <param name="Name">Port name, unique in its cell.</param>
/// <param name="Direction">Direction seen from the cell.</param>
/// <param name="Width">Width in trits.</param>
/// <param name="Role">What it carries.</param>
/// <param name="Binary">True when only - and + are used (a two-level control signal).</param>
/// <param name="TriState">True when the cell can stop driving the port.</param>
/// <param name="Doc">One or two short sentences for a beginner: what the pin carries, what +, 0 and - mean on it, who drives it.</param>
public sealed record PortDef(
    string Name,
    PortDirection Direction,
    int Width = 1,
    NetRole Role = NetRole.Data,
    bool Binary = false,
    bool TriState = false,
    string Doc = "");

/// <summary>Anything that can be placed in a circuit.</summary>
public abstract class CellDef
{
    protected CellDef(string name, IReadOnlyList<PortDef> ports)
    {
        Name = name;
        Title = name;
        Ports = ports;
        int offset = 0;
        foreach (PortDef port in ports)
        {
            if (!_offsets.TryAdd(port.Name, offset))
            {
                throw new ArgumentException($"{name} has two ports called {port.Name}.");
            }
            offset += port.Width;
        }
        PortTrits = offset;
    }

    private readonly Dictionary<string, int> _offsets = new Dictionary<string, int>();

    /// <summary>Unique identifier. Two cells with the same name must be the same circuit.</summary>
    public string Name { get; }

    public string Title { get; init; }

    /// <summary>One plain sentence for tooltips.</summary>
    public string Summary { get; init; } = "";

    /// <summary>Longer teaching text, Markdown.</summary>
    public string Doc { get; init; } = "";

    public IReadOnlyList<PortDef> Ports { get; }

    /// <summary>Total width of all ports.</summary>
    public int PortTrits { get; }

    public bool HasPort(string name)
    {
        return _offsets.ContainsKey(name);
    }

    public PortDef Port(string name)
    {
        return Ports.FirstOrDefault((PortDef p) => p.Name == name)
            ?? throw new ArgumentException($"{Name} has no port called {name}.");
    }

    /// <summary>Position of a port's lowest trit when all ports are laid end to end.</summary>
    public int PortOffset(string name)
    {
        return _offsets.TryGetValue(name, out int offset)
            ? offset
            : throw new ArgumentException($"{Name} has no port called {name}.");
    }
}

/// <summary>A combinational gate with up to four one-trit inputs and one output called Y.</summary>
public sealed class GateDef : CellDef
{
    public const string OutputName = "Y";

    private readonly Func<int[], int> _function;

    public GateDef(string name, string symbol, string[] inputs, Func<int[], int> function, bool binary = false, string[]? binaryInputs = null)
        : base(name, BuildPorts(inputs, binary, binaryInputs))
    {
        if (inputs.Length is < 1 or > 4)
        {
            throw new ArgumentException("A gate has one to four inputs.");
        }
        Symbol = symbol;
        InputNames = inputs;
        Binary = binary;
        _function = function;
        Table = BuildTable();
    }

    /// <summary>Drawing hint: inverter, nti, pti, buffer, min, max, sum, cons, any, mul, mux3, mux2 and so on.</summary>
    public string Symbol { get; }

    public IReadOnlyList<string> InputNames { get; }

    /// <summary>True for two-level gates, which are plain binary CMOS.</summary>
    public bool Binary { get; }

    /// <summary>Output levels. Index = level(input 0) + 3 level(input 1) + 9 level(input 2) + 27 level(input 3).</summary>
    public byte[] Table { get; }

    /// <summary>Evaluates the gate on trits (-1, 0, 1).</summary>
    public int Evaluate(params int[] trits)
    {
        return _function(trits);
    }

    private static PortDef[] BuildPorts(string[] inputs, bool binary, string[]? binaryInputs)
    {
        List<PortDef> ports = new List<PortDef>();
        foreach (string input in inputs)
        {
            bool two = binary || (binaryInputs is not null && binaryInputs.Contains(input));
            ports.Add(new PortDef(input, PortDirection.In, 1, two ? NetRole.Control : NetRole.Data, two));
        }
        ports.Add(new PortDef(OutputName, PortDirection.Out, 1, binary ? NetRole.Control : NetRole.Data, binary));
        return ports.ToArray();
    }

    private byte[] BuildTable()
    {
        int size = 1;
        for (int i = 0; i < InputNames.Count; i++)
        {
            size *= 3;
        }
        byte[] table = new byte[size];
        int[] trits = new int[InputNames.Count];
        for (int index = 0; index < size; index++)
        {
            int rest = index;
            for (int i = 0; i < trits.Length; i++)
            {
                trits[i] = (rest % 3) - 1;
                rest /= 3;
            }
            table[index] = Level.FromTrit(_function(trits));
        }
        return table;
    }
}

/// <summary>A one-trit flip-flop. Ports: D, optional EN, optional RST, CLK, Q.</summary>
public sealed class FlopDef : CellDef
{
    public FlopDef(string name, bool hasEnable, int? resetTo)
        : base(name, BuildPorts(hasEnable, resetTo.HasValue))
    {
        HasEnable = hasEnable;
        ResetTo = resetTo;
    }

    public bool HasEnable { get; }

    /// <summary>The trit loaded while RST is +, or null when there is no reset.</summary>
    public int? ResetTo { get; }

    private static PortDef[] BuildPorts(bool hasEnable, bool hasReset)
    {
        List<PortDef> ports = [new PortDef("D", PortDirection.In)];
        if (hasEnable)
        {
            ports.Add(new PortDef("EN", PortDirection.In, 1, NetRole.Control, true));
        }
        if (hasReset)
        {
            ports.Add(new PortDef("RST", PortDirection.In, 1, NetRole.Control, true));
        }
        ports.Add(new PortDef("CLK", PortDirection.In, 1, NetRole.Clock));
        ports.Add(new PortDef("Q", PortDirection.Out));
        return ports.ToArray();
    }
}

/// <summary>A one-trit bus driver. Ports: EN, A, Y. Y floats unless EN is +.</summary>
public sealed class TriStateDef : CellDef
{
    public TriStateDef()
        : base("TBUF",
        [
            new PortDef("EN", PortDirection.In, 1, NetRole.Control, true),
            new PortDef("A", PortDirection.In),
            new PortDef("Y", PortDirection.Out, 1, NetRole.Data, false, true),
        ])
    {
        Title = "Bus driver";
        Summary = "Passes A to the bus while EN is +, otherwise lets go of the wire.";
    }
}

/// <summary>Trits tied to the supply rails.</summary>
public sealed class ConstDef : CellDef
{
    public ConstDef(int value, int width)
        : base($"CONST_{width}_{(value < 0 ? "m" : "p")}{Math.Abs(value)}", [new PortDef("Y", PortDirection.Out, width)])
    {
        Value = value;
        Title = value.ToString();
        Summary = "A constant: each trit is wired straight to a supply rail.";
    }

    public int Value { get; }
}

/// <summary>A part that is simulated by its behaviour: memory arrays, ROM, video, disk and similar.</summary>
public sealed class MacroDef : CellDef
{
    /// <param name="name">Unique name.</param>
    /// <param name="ports">Ports. Outputs may be tri-state; InOut ports always are.</param>
    /// <param name="sampledInputs">Inputs that only matter at the clock edge, so no output depends on them within a cycle.</param>
    public MacroDef(string name, IReadOnlyList<PortDef> ports, IReadOnlyCollection<string>? sampledInputs = null)
        : base(name, ports)
    {
        SampledInputs = new HashSet<string>(sampledInputs ?? []);
    }

    public IReadOnlySet<string> SampledInputs { get; }

    /// <summary>For outputs that follow only some of the inputs: which ones. An output that is not here may depend on all of them. Used by the timing analysis.</summary>
    public IReadOnlyDictionary<string, string[]> AnswersTo { get; init; } = new Dictionary<string, string[]>();
}

/// <summary>A resistor, capacitor, crystal, LED or similar. Drawn and explained, not simulated logically.</summary>
public sealed class PassiveDef : CellDef
{
    public PassiveDef(string name, string kind, string value, IReadOnlyList<PortDef> ports)
        : base(name, ports)
    {
        Kind = kind;
        Value = value;
    }

    /// <summary>resistor, capacitor, electrolytic, crystal, led, switch, connector, regulator.</summary>
    public string Kind { get; }

    /// <summary>Printed value, such as 100 nF.</summary>
    public string Value { get; }

    /// <summary>The port whose wires this part holds at 0 V while no driver is on, or null.</summary>
    public string? PullsToZero { get; init; }
}

/// <param name="Id">Index in the module's net list.</param>
/// <param name="Name">Name inside the module.</param>
/// <param name="Width">Width in trits.</param>
/// <param name="Role">What it carries.</param>
/// <param name="Binary">True for two-level nets.</param>
/// <param name="Offset">Position of its lowest trit among all trits of the module.</param>
public sealed record NetDef(int Id, string Name, int Width, NetRole Role, bool Binary, int Offset);

/// <summary>Some neighbouring trits of a net.</summary>
public readonly record struct NetSlice(int NetId, int Offset, int Width);

/// <param name="Name">Unique in the module.</param>
/// <param name="Cell">What is placed here.</param>
/// <param name="Connections">For each connected port, the trits it is wired to, lowest first.</param>
public sealed record InstanceDef(string Name, CellDef Cell, IReadOnlyDictionary<string, NetSlice[]> Connections);

/// <summary>Trits that are the same wire under two names, for example where a bus is split or joined.</summary>
public sealed record AliasDef(NetSlice[] Target, NetSlice[] Source);

/// <summary>A circuit made of other cells.</summary>
public sealed class ModuleDef : CellDef
{
    internal ModuleDef(
        string name,
        IReadOnlyList<PortDef> ports,
        IReadOnlyDictionary<string, int> portNets,
        IReadOnlyList<NetDef> nets,
        IReadOnlyList<InstanceDef> instances,
        IReadOnlyList<AliasDef> aliases)
        : base(name, ports)
    {
        PortNets = portNets;
        Nets = nets;
        Instances = instances;
        Aliases = aliases;
        TotalTrits = nets.Sum((NetDef n) => n.Width);
    }

    /// <summary>The net behind each port.</summary>
    public IReadOnlyDictionary<string, int> PortNets { get; }

    public IReadOnlyList<NetDef> Nets { get; }

    public IReadOnlyList<InstanceDef> Instances { get; }

    public IReadOnlyList<AliasDef> Aliases { get; }

    /// <summary>Total width of all nets.</summary>
    public int TotalTrits { get; }

    /// <summary>When this module is just one cell repeated per trit, that cell. Views draw one symbol with a count.</summary>
    public CellDef? VectorOf { get; init; }
}
