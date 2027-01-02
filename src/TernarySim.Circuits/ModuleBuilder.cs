using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using TernarySim.Core;

namespace TernarySim.Circuits;

/// <summary>A signal inside a module under construction: some trits, lowest first.</summary>
public sealed class Sig
{
    internal Sig(ModuleBuilder owner, IReadOnlyList<NetSlice> parts)
    {
        Owner = owner;
        Parts = Merge(parts);
        Width = Parts.Sum((NetSlice p) => p.Width);
    }

    internal ModuleBuilder Owner { get; }

    internal NetSlice[] Parts { get; }

    public int Width { get; }

    /// <summary>One trit.</summary>
    public Sig this[int index] => Slice(index, 1);

    /// <summary>A range of trits: s[0..9] is the low tryte of a word.</summary>
    public Sig this[Range range]
    {
        get
        {
            (int offset, int length) = range.GetOffsetAndLength(Width);
            return Slice(offset, length);
        }
    }

    public Sig Slice(int offset, int width)
    {
        if (offset < 0 || width < 1 || offset + width > Width)
        {
            throw new ArgumentOutOfRangeException(nameof(offset), $"Trits {offset}..{offset + width - 1} do not exist in a signal {Width} wide.");
        }
        List<NetSlice> parts = new List<NetSlice>();
        int skip = offset;
        int need = width;
        foreach (NetSlice part in Parts)
        {
            if (skip >= part.Width)
            {
                skip -= part.Width;
                continue;
            }
            int take = Math.Min(part.Width - skip, need);
            parts.Add(new NetSlice(part.NetId, part.Offset + skip, take));
            skip = 0;
            need -= take;
            if (need == 0)
            {
                break;
            }
        }
        return new Sig(Owner, parts);
    }

    /// <summary>Joins signals into one, first argument lowest.</summary>
    public static Sig Concat(params IEnumerable<Sig> signals)
    {
        List<Sig> list = signals.ToList();
        return new Sig(list[0].Owner, list.SelectMany((Sig s) => s.Parts).ToList());
    }

    /// <summary>The same signal several times over.</summary>
    public static Sig Repeat(Sig signal, int count)
    {
        return Concat(Enumerable.Repeat(signal, count));
    }

    private static NetSlice[] Merge(IReadOnlyList<NetSlice> parts)
    {
        List<NetSlice> merged = new List<NetSlice>();
        foreach (NetSlice part in parts)
        {
            if (merged.Count > 0)
            {
                NetSlice last = merged[^1];
                if (last.NetId == part.NetId && last.Offset + last.Width == part.Offset)
                {
                    merged[^1] = last with { Width = last.Width + part.Width };
                    continue;
                }
            }
            merged.Add(part);
        }
        return merged.ToArray();
    }
}

/// <summary>A placed cell. Index it by port name to use its outputs.</summary>
public sealed class ModuleInstance
{
    private readonly Dictionary<string, Sig> _outputs;

    internal ModuleInstance(string name, CellDef cell, Dictionary<string, Sig> outputs)
    {
        Name = name;
        Cell = cell;
        _outputs = outputs;
    }

    public string Name { get; }

    public CellDef Cell { get; }

    public Sig this[string port] => _outputs.TryGetValue(port, out Sig? signal)
        ? signal
        : throw new ArgumentException($"{Cell.Name} has no output called {port}.");
}

/// <summary>
/// Describes a circuit in code. Declare inputs, place gates, registers and other modules, name the outputs, build.
/// CLK and RST ports are added and passed down automatically.
/// </summary>
public sealed class ModuleBuilder
{
    private sealed class NetInfo
    {
        public required string Name { get; init; }
        public required int Width { get; set; }
        public required NetRole Role { get; set; }
        public required bool Binary { get; set; }
        public bool IsPort { get; init; }
        public bool IsAuto { get; init; }
    }

    private const string ClockDoc = "The clock. Every flip-flop in here takes its new value while the clock goes to +.";
    private const string ResetDoc = "Reset: + puts every register in here back to its first value at the next clock edge.";

    private readonly List<NetInfo> _nets = new List<NetInfo>();
    private readonly List<PortDef> _ports = new List<PortDef>();
    private readonly Dictionary<string, int> _portNets = new Dictionary<string, int>();
    private readonly List<(string Name, CellDef Cell, Dictionary<string, NetSlice[]> Connections)> _instances = new();
    private readonly HashSet<string> _instanceNames = new HashSet<string>();
    private readonly List<(NetSlice[] Target, NetSlice[] Source)> _aliases = new();
    private int _autoNumber;
    private Sig? _nearReset;
    private int _clockLimit;
    private bool _clockHasOneInput;
    private int _clockNet = -1;
    private int _clockGroup;
    private int _clockLoad;

    public ModuleBuilder(string name)
    {
        Name = name;
        Title = name;
    }

    public string Name { get; }

    public string Title { get; init; }

    public string Summary { get; init; } = "";

    public string Doc { get; init; } = "";

    /// <summary>Gives the explanation for a pin by its name (<see cref="PortDef.Doc"/>), or an empty text.</summary>
    public Func<string, string>? PinDocs { get; init; }

    public CellDef? VectorOf { get; init; }

    /// <summary>The module's clock input, created on first use.</summary>
    public Sig Clock => ImplicitInput("CLK", NetRole.Clock, false);

    /// <summary>The module's reset input, created on first use. + resets.</summary>
    public Sig Reset => ImplicitInput("RST", NetRole.Control, true);

    /// <summary>
    /// Puts a buffer into the reset line for all flip-flops and parts placed from here on. The wire outside then has to
    /// charge one gate instead of every flip-flop in this module.
    /// </summary>
    public void BufferReset()
    {
        _nearReset = Gate(Gates.Buf, "reset_buffer", Reset);
    }

    /// <summary>Everything placed from here on is reset by this signal and no longer by the module's own reset line.</summary>
    public void ResetFrom(Sig reset)
    {
        Check(reset);
        _nearReset = reset;
    }

    /// <summary>
    /// From here on flip-flops and parts get the clock from buffers in this module, a new one whenever the last would have to
    /// charge more than <paramref name="limit"/> inputs. Buffers behind buffers make a clock tree.
    /// </summary>
    /// <param name="limit">So many inputs for each buffer.</param>
    /// <param name="oneInput">For a chip on a board: when it needs several buffers, one more in front of them is all that the wire outside has to charge.</param>
    public void ShareClock(int limit = 27, bool oneInput = false)
    {
        _clockLimit = limit;
        _clockHasOneInput = oneInput;
    }

    /// <summary>
    /// The same one-trit signal several times, each from a buffer of its own. One output that has to charge a hundred inputs
    /// is slow; it is quicker to let it charge a few buffers and to share the inputs out among them.
    /// </summary>
    public Sig Amplify(string name, Sig signal, int copies)
    {
        return Gate(Gates.Buf, name, Sig.Concat(Enumerable.Repeat(signal, copies)));
    }

    public Sig Input(string name, int width = 1, NetRole role = NetRole.Data, bool binary = false)
    {
        return AddPort(new PortDef(name, PortDirection.In, width, role, binary));
    }

    /// <summary>A bidirectional port. Connect tri-state drivers and readers to the returned signal.</summary>
    public Sig InOut(string name, int width, NetRole role = NetRole.Data)
    {
        return AddPort(new PortDef(name, PortDirection.InOut, width, role, false, true));
    }

    /// <summary>Exposes a signal as an output port.</summary>
    public void Output(string name, Sig value, NetRole? role = null, bool? binary = null, bool triState = false)
    {
        Check(value);
        NetInfo first = _nets[value.Parts[0].NetId];
        Sig port = AddPort(new PortDef(name, PortDirection.Out, value.Width, role ?? first.Role, binary ?? first.Binary, triState));
        _aliases.Add((port.Parts, value.Parts));
    }

    /// <summary>Declares a named signal before its source exists, for feedback. Give it a source with Drive.</summary>
    public Sig Wire(string name, int width, NetRole role = NetRole.Data, bool binary = false)
    {
        return Whole(AddNet(new NetInfo { Name = name, Width = width, Role = role, Binary = binary }));
    }

    /// <summary>Connects a declared wire to its source.</summary>
    public void Drive(Sig wire, Sig source)
    {
        Check(wire);
        Check(source);
        if (wire.Width != source.Width)
        {
            throw new ArgumentException($"{Name}: cannot drive {Describe(wire)} ({wire.Width} trits) from {Describe(source)} ({source.Width} trits).");
        }
        _aliases.Add((wire.Parts, source.Parts));
    }

    /// <summary>Gives a signal a readable name and, if wanted, a role. Returns the renamed signal.</summary>
    public Sig Named(string name, Sig source, NetRole? role = null)
    {
        NetInfo info = _nets[source.Parts[0].NetId];
        Sig wire = Wire(name, source.Width, role ?? info.Role, info.Binary);
        Drive(wire, source);
        return wire;
    }

    /// <summary>A constant, tied to the rails.</summary>
    public Sig Const(int value, int width)
    {
        string name = $"const{_autoNumber++}";
        return Add(new ConstDef(value, width), name)["Y"];
    }

    /// <summary>
    /// Places a gate. When some inputs are wider than one trit the gate is repeated per trit, and one-trit inputs
    /// are shared by every copy.
    /// </summary>
    public Sig Gate(GateDef gate, string name, params Sig[] inputs)
    {
        if (inputs.Length != gate.InputNames.Count)
        {
            throw new ArgumentException($"{Name}/{name}: {gate.Name} needs {gate.InputNames.Count} inputs, not {inputs.Length}.");
        }
        List<(string Port, Sig Value)> connections = new List<(string Port, Sig Value)>();
        for (int i = 0; i < inputs.Length; i++)
        {
            connections.Add((gate.InputNames[i], inputs[i]));
        }
        return Repeated(gate, name, connections)[GateDef.OutputName];
    }

    /// <summary>
    /// Places a register as wide as <paramref name="d"/>. It loads on the rising clock when
    /// <paramref name="enable"/> is absent or +, and takes <paramref name="resetTo"/> (one trit value for every position) while RST is +.
    /// </summary>
    public Sig Reg(string name, Sig d, Sig? enable = null, int? resetTo = null)
    {
        FlopDef flop = Flops.Get(enable is not null, resetTo);
        List<(string Port, Sig Value)> connections = [("D", d), ("CLK", NearClock(d.Width))];
        if (enable is not null)
        {
            connections.Add(("EN", enable));
        }
        if (resetTo.HasValue)
        {
            connections.Add(("RST", _nearReset ?? Reset));
        }
        return Repeated(flop, name, connections)["Q"];
    }

    /// <summary>A shared wire with several drivers, at most one of which should be enabled.</summary>
    public Sig TriStateBus(string name, int width, params (string Name, Sig Enable, Sig Data)[] drivers)
    {
        Sig bus = Wire(name, width);
        foreach ((string driver, Sig enable, Sig data) in drivers)
        {
            DriveBus(driver, bus, enable, data);
        }
        return bus;
    }

    /// <summary>Adds one tri-state driver to a bus.</summary>
    public void DriveBus(string name, Sig bus, Sig enable, Sig data)
    {
        CellDef cell = data.Width == 1 ? Gates.TriState : VectorCells.Get(Gates.TriState, data.Width, ["EN"]);
        Add(cell, name, ("EN", enable), ("A", data), ("Y", bus));
    }

    /// <summary>
    /// Places a cell. Outputs that are not connected here get a new net and are read from the result.
    /// CLK and RST are connected automatically.
    /// </summary>
    public ModuleInstance Add(CellDef cell, string name, params (string Port, Sig Value)[] connections)
    {
        if (!_instanceNames.Add(name))
        {
            throw new ArgumentException($"{Name} already has a part called {name}.");
        }
        Dictionary<string, NetSlice[]> wires = new Dictionary<string, NetSlice[]>();
        Dictionary<string, Sig> outputs = new Dictionary<string, Sig>();
        foreach ((string portName, Sig value) in connections)
        {
            Check(value);
            PortDef port = cell.Port(portName);
            if (port.Width != value.Width)
            {
                throw new ArgumentException($"{Name}/{name}: port {portName} of {cell.Name} is {port.Width} trits wide, the signal is {value.Width}.");
            }
            wires.Add(portName, value.Parts);
            if (port.Direction != PortDirection.In)
            {
                outputs.Add(portName, value);
            }
        }
        int outputCount = cell.Ports.Count((PortDef p) => p.Direction != PortDirection.In);
        foreach (PortDef port in cell.Ports)
        {
            if (wires.ContainsKey(port.Name))
            {
                continue;
            }
            if (port.Direction != PortDirection.In)
            {
                string netName = outputCount == 1 ? name : $"{name}.{port.Name}";
                Sig signal = Whole(AddNet(new NetInfo { Name = netName, Width = port.Width, Role = port.Role, Binary = port.Binary, IsAuto = true }));
                wires.Add(port.Name, signal.Parts);
                outputs.Add(port.Name, signal);
            }
            else if (port.Name == "CLK")
            {
                wires.Add(port.Name, NearClock(InputsBehind(cell, port.Name)).Parts);
            }
            else if (port.Name == "RST")
            {
                wires.Add(port.Name, (_nearReset ?? Reset).Parts);
            }
            else if (cell is not PassiveDef)
            {
                throw new ArgumentException($"{Name}/{name}: input {port.Name} of {cell.Name} is not connected.");
            }
        }
        _instances.Add((name, cell, wires));
        return new ModuleInstance(name, cell, outputs);
    }

    public ModuleDef Build()
    {
        PlaceClockBuffers();
        int[] merged = MergeWholeNets(out List<(NetSlice[] Target, NetSlice[] Source)> remaining);
        int[] newId = new int[_nets.Count];
        List<NetDef> nets = new List<NetDef>();
        int offset = 0;
        for (int i = 0; i < _nets.Count; i++)
        {
            if (merged[i] != i)
            {
                continue;
            }
            newId[i] = nets.Count;
            nets.Add(new NetDef(nets.Count, _nets[i].Name, _nets[i].Width, _nets[i].Role, _nets[i].Binary, offset));
            offset += _nets[i].Width;
        }
        NetSlice[] Remap(NetSlice[] parts)
        {
            return parts.Select((NetSlice p) => p with { NetId = newId[merged[p.NetId]] }).ToArray();
        }
        List<InstanceDef> instances = new List<InstanceDef>();
        foreach ((string name, CellDef cell, Dictionary<string, NetSlice[]> connections) in _instances)
        {
            instances.Add(new InstanceDef(name, cell, connections.ToDictionary((KeyValuePair<string, NetSlice[]> c) => c.Key, (KeyValuePair<string, NetSlice[]> c) => Remap(c.Value))));
        }
        return new ModuleDef(
            Name,
            _ports.ToArray(),
            _portNets.ToDictionary((KeyValuePair<string, int> p) => p.Key, (KeyValuePair<string, int> p) => newId[merged[p.Value]]),
            nets,
            instances,
            remaining.Select(((NetSlice[] Target, NetSlice[] Source) a) => new AliasDef(Remap(a.Target), Remap(a.Source))).ToArray())
        {
            Title = Title,
            Summary = Summary,
            Doc = Doc,
            VectorOf = VectorOf,
        };
    }

    /// <summary>The clock for a part with this many clock inputs.</summary>
    private Sig NearClock(int inputs)
    {
        if (_clockLimit == 0)
        {
            return Clock;
        }
        if (_clockNet < 0)
        {
            _clockNet = AddNet(new NetInfo { Name = "near_clock", Width = 1, Role = NetRole.Clock, Binary = false });
        }
        else if (_clockLoad > 0 && _clockLoad + inputs > _clockLimit)
        {
            _clockGroup++;
            _clockLoad = 0;
            _nets[_clockNet].Width++;
        }
        _clockLoad += inputs;
        return new Sig(this, [new NetSlice(_clockNet, _clockGroup, 1)]);
    }

    private void PlaceClockBuffers()
    {
        if (_clockNet < 0)
        {
            return;
        }
        int count = _nets[_clockNet].Width;
        CellDef cell = count == 1 ? Gates.Buf : VectorCells.Get(Gates.Buf, count, []);
        _clockLimit = 0;
        Sig source = _clockHasOneInput && count > 1 ? Gate(Gates.Buf, "clock_input", Clock) : Clock;
        Add(cell, "clock_buffers", ("A", Sig.Concat(Enumerable.Repeat(source, count))), (GateDef.OutputName, Whole(_clockNet)));
    }

    /// <summary>What <see cref="InputsBehind"/> has found out. A finished module never changes, and without this the whole tree below it is counted again for each level above.</summary>
    private static readonly ConditionalWeakTable<ModuleDef, ConcurrentDictionary<string, int>> KnownInputs = new();

    /// <summary>How many gate and flip-flop inputs a wire to this port has to charge.</summary>
    private static int InputsBehind(CellDef cell, string port)
    {
        if (cell is not ModuleDef module)
        {
            return 1;
        }
        ConcurrentDictionary<string, int> known = KnownInputs.GetOrCreateValue(module);
        if (known.TryGetValue(port, out int before))
        {
            return before;
        }
        int net = module.PortNets[port];
        int count = 0;
        foreach (InstanceDef part in module.Instances)
        {
            foreach ((string name, NetSlice[] slices) in part.Connections)
            {
                // The wire first: hardly any connection belongs to it, and only for those the part has to be asked.
                int here = 0;
                foreach (NetSlice slice in slices)
                {
                    here += slice.NetId == net ? 1 : 0;
                }
                if (here > 0 && part.Cell.Port(name).Direction == PortDirection.In)
                {
                    count += here * InputsBehind(part.Cell, name);
                }
            }
        }
        known[port] = count;
        return count;
    }

    /// <summary>Joins two complete nets into one where possible, so the drawing shows a single wire.</summary>
    private int[] MergeWholeNets(out List<(NetSlice[] Target, NetSlice[] Source)> remaining)
    {
        int[] parent = Enumerable.Range(0, _nets.Count).ToArray();
        int Find(int id)
        {
            while (parent[id] != id)
            {
                id = parent[id];
            }
            return id;
        }
        remaining = new List<(NetSlice[] Target, NetSlice[] Source)>();
        foreach ((NetSlice[] target, NetSlice[] source) in _aliases)
        {
            if (IsWhole(target) && IsWhole(source))
            {
                int a = Find(target[0].NetId);
                int b = Find(source[0].NetId);
                if (a == b)
                {
                    continue;
                }
                if (!(_nets[a].IsPort && _nets[b].IsPort))
                {
                    bool keepSource = _nets[b].IsPort || (!_nets[a].IsPort && _nets[a].IsAuto && !_nets[b].IsAuto);
                    parent[keepSource ? a : b] = keepSource ? b : a;
                    continue;
                }
            }
            remaining.Add((target, source));
        }
        return Enumerable.Range(0, _nets.Count).Select(Find).ToArray();
    }

    private bool IsWhole(NetSlice[] parts)
    {
        return parts.Length == 1 && parts[0].Offset == 0 && parts[0].Width == _nets[parts[0].NetId].Width;
    }

    private ModuleInstance Repeated(CellDef cell, string name, List<(string Port, Sig Value)> connections)
    {
        int width = connections.Max(((string Port, Sig Value) c) => c.Value.Width);
        if (width == 1)
        {
            return Add(cell, name, connections.ToArray());
        }
        List<string> shared = new List<string>();
        foreach ((string port, Sig value) in connections)
        {
            if (value.Width == 1)
            {
                shared.Add(port);
            }
            else if (value.Width != width)
            {
                throw new ArgumentException($"{Name}/{name}: port {port} is {value.Width} trits wide, others are {width}.");
            }
        }
        return Add(VectorCells.Get(cell, width, shared), name, connections.ToArray());
    }

    private Sig ImplicitInput(string name, NetRole role, bool binary)
    {
        return _portNets.TryGetValue(name, out int net) ? Whole(net) : AddPort(new PortDef(name, PortDirection.In, 1, role, binary, false, name == "CLK" ? ClockDoc : ResetDoc));
    }

    private Sig AddPort(PortDef port)
    {
        if (_portNets.ContainsKey(port.Name))
        {
            throw new ArgumentException($"{Name} already has a port called {port.Name}.");
        }
        int net = AddNet(new NetInfo { Name = port.Name, Width = port.Width, Role = port.Role, Binary = port.Binary, IsPort = true });
        string doc = PinDocs?.Invoke(port.Name) ?? "";
        _ports.Add(doc.Length > 0 ? port with { Doc = doc } : port);
        _portNets.Add(port.Name, net);
        return Whole(net);
    }

    private int AddNet(NetInfo info)
    {
        _nets.Add(info);
        return _nets.Count - 1;
    }

    private Sig Whole(int net)
    {
        return new Sig(this, [new NetSlice(net, 0, _nets[net].Width)]);
    }

    private void Check(Sig signal)
    {
        if (!ReferenceEquals(signal.Owner, this))
        {
            throw new ArgumentException($"{Name}: the signal {signal.Owner.Describe(signal)} belongs to {signal.Owner.Name}.");
        }
    }

    private string Describe(Sig signal)
    {
        return string.Join(",", signal.Parts.Select((NetSlice p) => _nets[p.NetId].Name));
    }
}
