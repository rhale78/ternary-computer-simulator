namespace TernarySim.Circuits;

/// <summary>One placed cell in the expanded design. The tree of these is what the views walk through.</summary>
public sealed class InstanceNode
{
    internal InstanceNode(string name, string path, CellDef cell, InstanceNode? parent, int[] nets)
    {
        Name = name;
        Path = path;
        Cell = cell;
        Parent = parent;
        Nets = nets;
    }

    public string Name { get; }

    /// <summary>Names from the top down, separated by slashes. The root has an empty path.</summary>
    public string Path { get; }

    public CellDef Cell { get; }

    public InstanceNode? Parent { get; }

    public IReadOnlyList<InstanceNode> Children { get; internal set; } = [];

    /// <summary>
    /// Global net of every local trit. For a module these follow the module's nets; for any other cell, its ports.
    /// </summary>
    public int[] Nets { get; }

    /// <summary>Global nets of a port, lowest trit first.</summary>
    public ReadOnlySpan<int> PortNets(string port)
    {
        int offset = Cell is ModuleDef module ? module.Nets[module.PortNets[port]].Offset : Cell.PortOffset(port);
        return Nets.AsSpan(offset, Cell.Port(port).Width);
    }
}

/// <summary>
/// A module expanded down to gates and flip-flops, with every wire numbered and the gates sorted so that each one
/// is evaluated after everything it depends on.
/// </summary>
public sealed class Design
{
    /// <summary>Global nets 0, 1 and 2 are the supply rails -, 0 and +.</summary>
    internal const int RailMinus = 0;

    internal const int WiresPerGate = 6;

    internal enum RunKind
    {
        Gates,
        Resolvers,
        Macro,
    }

    internal readonly record struct Run(RunKind Kind, int Start, int Count);

    /// <param name="Idle">Its level while no driver is on: 0 where resistors pull it there, else floating.</param>
    internal readonly record struct Resolver(int Net, int Start, int Count, byte Idle);

    internal sealed record MacroPortNets(PortDef Port, int[] ReadNets, int[] DriveNets, int EnableNet);

    internal sealed record MacroSlot(InstanceNode Node, Dictionary<string, MacroPortNets> Ports);

    private Design(ModuleDef top, InstanceNode root)
    {
        Top = top;
        Root = root;
    }

    public ModuleDef Top { get; }

    public InstanceNode Root { get; }

    public int NetCount { get; private set; }

    public int GateCount => GateNodes.Length;

    public int FlopCount => FlopNodes.Length;

    /// <summary>Gates on the longest path between registers, which sets the highest clock speed.</summary>
    public int Depth { get; private set; }

    /// <summary>Gates in evaluation order.</summary>
    public IReadOnlyList<InstanceNode> Gates => GateNodes;

    /// <summary>Logic level of each gate in <see cref="Gates"/>, starting at 1.</summary>
    public IReadOnlyList<int> GateLevels => GateDepths;

    internal InstanceNode[] GateNodes { get; private set; } = [];

    internal int[] GateDepths { get; private set; } = [];

    /// <summary>Six numbers per gate: four input nets, the start of its truth table, the output net.</summary>
    internal int[] GateWires { get; private set; } = [];

    internal byte[] Tables { get; private set; } = [];

    internal InstanceNode[] FlopNodes { get; private set; } = [];

    /// <summary>Five numbers per flip-flop: D, EN or -1, RST or -1, reset level, Q.</summary>
    internal int[] FlopWires { get; private set; } = [];

    internal Resolver[] Resolvers { get; private set; } = [];

    /// <summary>Two numbers per bus driver: enable net, data net.</summary>
    internal int[] ResolverWires { get; private set; } = [];

    internal MacroSlot[] Macros { get; private set; } = [];

    internal Run[] Runs { get; private set; } = [];

    public static Design Elaborate(ModuleDef top)
    {
        return new Elaborator().Run(top);
    }

    /// <summary>Finds an instance by path, for example "cpu/alu/adder/fa3".</summary>
    public InstanceNode Find(string path)
    {
        return TryFind(path) ?? throw new ArgumentException($"There is no part at '{path}'.");
    }

    public InstanceNode? TryFind(string path)
    {
        InstanceNode node = Root;
        if (path.Length == 0)
        {
            return node;
        }
        foreach (string name in path.Split('/'))
        {
            InstanceNode? next = node.Children.FirstOrDefault((InstanceNode c) => c.Name == name);
            if (next is null)
            {
                return null;
            }
            node = next;
        }
        return node;
    }

    /// <summary>Number of placed cells of each kind.</summary>
    public IReadOnlyDictionary<string, int> CountCells()
    {
        Dictionary<string, int> counts = new Dictionary<string, int>();
        Stack<InstanceNode> pending = new Stack<InstanceNode>([Root]);
        while (pending.TryPop(out InstanceNode? node))
        {
            if (node.Cell is not ModuleDef)
            {
                counts[node.Cell.Name] = counts.GetValueOrDefault(node.Cell.Name) + 1;
            }
            foreach (InstanceNode child in node.Children)
            {
                pending.Push(child);
            }
        }
        return counts;
    }

    /// <summary>Readable names of a global net, for messages. Slow.</summary>
    public string NamesOf(int net)
    {
        List<string> names = new List<string>();
        Queue<InstanceNode> pending = new Queue<InstanceNode>([Root]);
        while (pending.Count > 0 && names.Count < 4)
        {
            InstanceNode node = pending.Dequeue();
            if (node.Cell is ModuleDef module)
            {
                foreach (NetDef def in module.Nets)
                {
                    for (int i = 0; i < def.Width; i++)
                    {
                        if (node.Nets[def.Offset + i] == net)
                        {
                            string trit = def.Width > 1 ? $"[{i}]" : "";
                            names.Add((node.Path.Length > 0 ? node.Path + "/" : "") + def.Name + trit);
                        }
                    }
                }
            }
            foreach (InstanceNode child in node.Children)
            {
                pending.Enqueue(child);
            }
        }
        return string.Join(" = ", names);
    }

    private sealed class Elaborator
    {
        private readonly List<int> _parent = [0, 1, 2];
        private readonly List<InstanceNode> _gates = new List<InstanceNode>();
        private readonly List<InstanceNode> _flops = new List<InstanceNode>();
        private readonly List<InstanceNode> _drivers = new List<InstanceNode>();
        private readonly List<InstanceNode> _macros = new List<InstanceNode>();
        private readonly List<InstanceNode> _pulls = new List<InstanceNode>();
        private readonly List<InstanceNode> _all = new List<InstanceNode>();

        public Design Run(ModuleDef top)
        {
            int[] ports = new int[top.PortTrits];
            for (int i = 0; i < ports.Length; i++)
            {
                ports[i] = NewNet();
            }
            InstanceNode root = Expand(top, "", "", null, ports);
            int netCount = Compress();
            Design design = new Design(top, root);
            if (RailsShorted())
            {
                throw new InvalidOperationException($"{top.Name}: a constant is wired to a different constant, which shorts the supply.");
            }
            Sort(design, netCount);
            return design;
        }

        private InstanceNode Expand(CellDef cell, string name, string path, InstanceNode? parent, int[] portNets)
        {
            if (cell is not ModuleDef module)
            {
                InstanceNode leaf = new InstanceNode(name, path, cell, parent, portNets);
                _all.Add(leaf);
                Register(leaf);
                return leaf;
            }
            int[] nets = new int[module.TotalTrits];
            Array.Fill(nets, -1);
            foreach (PortDef port in module.Ports)
            {
                int local = module.Nets[module.PortNets[port.Name]].Offset;
                int outer = module.PortOffset(port.Name);
                for (int i = 0; i < port.Width; i++)
                {
                    if (nets[local + i] < 0)
                    {
                        nets[local + i] = portNets[outer + i];
                    }
                    else
                    {
                        Join(nets[local + i], portNets[outer + i]);
                    }
                }
            }
            for (int i = 0; i < nets.Length; i++)
            {
                if (nets[i] < 0)
                {
                    nets[i] = NewNet();
                }
            }
            foreach (AliasDef alias in module.Aliases)
            {
                int[] target = Gather(module, nets, alias.Target);
                int[] source = Gather(module, nets, alias.Source);
                for (int i = 0; i < target.Length; i++)
                {
                    Join(target[i], source[i]);
                }
            }
            InstanceNode node = new InstanceNode(name, path, module, parent, nets);
            _all.Add(node);
            List<InstanceNode> children = new List<InstanceNode>(module.Instances.Count);
            foreach (InstanceDef instance in module.Instances)
            {
                int[] childPorts = new int[instance.Cell.PortTrits];
                foreach (PortDef port in instance.Cell.Ports)
                {
                    int offset = instance.Cell.PortOffset(port.Name);
                    if (instance.Connections.TryGetValue(port.Name, out NetSlice[]? slices))
                    {
                        Gather(module, nets, slices).CopyTo(childPorts, offset);
                    }
                    else
                    {
                        for (int i = 0; i < port.Width; i++)
                        {
                            childPorts[offset + i] = NewNet();
                        }
                    }
                }
                string childPath = path.Length == 0 ? instance.Name : path + "/" + instance.Name;
                children.Add(Expand(instance.Cell, instance.Name, childPath, node, childPorts));
            }
            node.Children = children;
            return node;
        }

        private void Register(InstanceNode leaf)
        {
            switch (leaf.Cell)
            {
                case GateDef:
                    _gates.Add(leaf);
                    break;
                case FlopDef:
                    _flops.Add(leaf);
                    break;
                case TriStateDef:
                    _drivers.Add(leaf);
                    break;
                case MacroDef:
                    _macros.Add(leaf);
                    break;
                case PassiveDef { PullsToZero: not null }:
                    _pulls.Add(leaf);
                    break;
                case ConstDef constant:
                {
                    int rest = constant.Value;
                    for (int i = 0; i < leaf.Nets.Length; i++)
                    {
                        int trit = (((rest % 3) + 4) % 3) - 1;
                        rest = (rest - trit) / 3;
                        Join(trit + 1, leaf.Nets[i]);
                    }
                    break;
                }
            }
        }

        private static int[] Gather(ModuleDef module, int[] nets, NetSlice[] slices)
        {
            int[] result = new int[slices.Sum((NetSlice s) => s.Width)];
            int position = 0;
            foreach (NetSlice slice in slices)
            {
                Array.Copy(nets, module.Nets[slice.NetId].Offset + slice.Offset, result, position, slice.Width);
                position += slice.Width;
            }
            return result;
        }

        private int NewNet()
        {
            _parent.Add(_parent.Count);
            return _parent.Count - 1;
        }

        private int Root(int net)
        {
            while (_parent[net] != net)
            {
                _parent[net] = _parent[_parent[net]];
                net = _parent[net];
            }
            return net;
        }

        private void Join(int a, int b)
        {
            int rootA = Root(a);
            int rootB = Root(b);
            if (rootA != rootB)
            {
                _parent[Math.Max(rootA, rootB)] = Math.Min(rootA, rootB);
            }
        }

        private bool RailsShorted()
        {
            return Root(1) != 1 || Root(2) != 2;
        }

        private int Compress()
        {
            int[] dense = new int[_parent.Count];
            Array.Fill(dense, -1);
            int count = 0;
            for (int i = 0; i < _parent.Count; i++)
            {
                int root = Root(i);
                if (dense[root] < 0)
                {
                    dense[root] = count++;
                }
                dense[i] = dense[root];
            }
            foreach (InstanceNode node in _all)
            {
                for (int i = 0; i < node.Nets.Length; i++)
                {
                    node.Nets[i] = dense[node.Nets[i]];
                }
            }
            return count;
        }

        private void Sort(Design design, int netCount)
        {
            const int nobody = -1;
            const int outside = -2;
            int gateCount = _gates.Count;

            Dictionary<int, List<(int Enable, int Data)>> buses = new Dictionary<int, List<(int Enable, int Data)>>();
            void AddBusDriver(int net, int enable, int data)
            {
                if (!buses.TryGetValue(net, out List<(int Enable, int Data)>? list))
                {
                    list = new List<(int Enable, int Data)>();
                    buses.Add(net, list);
                }
                list.Add((enable, data));
            }

            foreach (InstanceNode driver in _drivers)
            {
                AddBusDriver(driver.PortNets("Y")[0], driver.PortNets("EN")[0], driver.PortNets("A")[0]);
            }
            List<MacroSlot> macros = new List<MacroSlot>();
            foreach (InstanceNode macro in _macros)
            {
                Dictionary<string, MacroPortNets> ports = new Dictionary<string, MacroPortNets>();
                foreach (PortDef port in macro.Cell.Ports)
                {
                    int[] nets = macro.PortNets(port.Name).ToArray();
                    if (port.Direction == PortDirection.In)
                    {
                        ports.Add(port.Name, new MacroPortNets(port, nets, [], -1));
                    }
                    else if (port.Direction == PortDirection.InOut || port.TriState)
                    {
                        int enable = netCount++;
                        int[] hidden = new int[nets.Length];
                        for (int i = 0; i < nets.Length; i++)
                        {
                            hidden[i] = netCount++;
                            AddBusDriver(nets[i], enable, hidden[i]);
                        }
                        ports.Add(port.Name, new MacroPortNets(port, nets, hidden, enable));
                    }
                    else
                    {
                        ports.Add(port.Name, new MacroPortNets(port, nets, nets, -1));
                    }
                }
                macros.Add(new MacroSlot(macro, ports));
            }
            design.NetCount = netCount;
            design.Macros = macros.ToArray();

            List<Resolver> resolvers = new List<Resolver>();
            List<int> resolverWires = new List<int>();
            HashSet<int> pulled = _pulls.SelectMany((InstanceNode p) => p.PortNets(((PassiveDef)p.Cell).PullsToZero!).ToArray()).ToHashSet();
            foreach (KeyValuePair<int, List<(int Enable, int Data)>> bus in buses.OrderBy((KeyValuePair<int, List<(int Enable, int Data)>> b) => b.Key))
            {
                resolvers.Add(new Resolver(bus.Key, resolverWires.Count / 2, bus.Value.Count, pulled.Contains(bus.Key) ? Level.Zero : Level.Floating));
                foreach ((int enable, int data) in bus.Value)
                {
                    resolverWires.Add(enable);
                    resolverWires.Add(data);
                }
            }

            // Who drives each net. Nodes are numbered: gates, then bus resolvers, then macros.
            int resolverBase = gateCount;
            int macroBase = gateCount + resolvers.Count;
            int nodeCount = macroBase + macros.Count;
            int[] driverOf = new int[netCount];
            Array.Fill(driverOf, nobody);
            void SetDriver(int net, int driver, string who)
            {
                if (driverOf[net] != nobody)
                {
                    throw new InvalidOperationException($"{design.Top.Name}: {design.NamesOf(net)} has two drivers; the second is {who}.");
                }
                driverOf[net] = driver;
            }
            for (int rail = 0; rail < 3; rail++)
            {
                driverOf[rail] = outside;
            }
            foreach (PortDef port in design.Top.Ports.Where((PortDef p) => p.Direction != PortDirection.Out))
            {
                foreach (int net in design.Root.PortNets(port.Name))
                {
                    if (port.Direction == PortDirection.In)
                    {
                        SetDriver(net, outside, "input " + port.Name);
                    }
                }
            }
            for (int i = 0; i < gateCount; i++)
            {
                SetDriver(_gates[i].PortNets(GateDef.OutputName)[0], i, _gates[i].Path);
            }
            foreach (InstanceNode flop in _flops)
            {
                SetDriver(flop.PortNets("Q")[0], outside, flop.Path);
            }
            for (int i = 0; i < resolvers.Count; i++)
            {
                SetDriver(resolvers[i].Net, resolverBase + i, "a bus");
            }
            for (int i = 0; i < macros.Count; i++)
            {
                foreach (MacroPortNets port in macros[i].Ports.Values)
                {
                    foreach (int net in port.DriveNets)
                    {
                        SetDriver(net, macroBase + i, macros[i].Node.Path);
                    }
                    if (port.EnableNet >= 0)
                    {
                        SetDriver(port.EnableNet, macroBase + i, macros[i].Node.Path);
                    }
                }
            }

            void RequireDriver(int net, string reader)
            {
                if (driverOf[net] == nobody)
                {
                    throw new InvalidOperationException($"{design.Top.Name}: nothing drives {design.NamesOf(net)}, which {reader} reads.");
                }
            }

            List<int>[] inputs = new List<int>[nodeCount];
            for (int i = 0; i < gateCount; i++)
            {
                GateDef gate = (GateDef)_gates[i].Cell;
                inputs[i] = new List<int>(4);
                for (int k = 0; k < gate.InputNames.Count; k++)
                {
                    RequireDriver(_gates[i].Nets[k], _gates[i].Path);
                    inputs[i].Add(_gates[i].Nets[k]);
                }
            }
            for (int i = 0; i < resolvers.Count; i++)
            {
                inputs[resolverBase + i] = resolverWires.GetRange(resolvers[i].Start * 2, resolvers[i].Count * 2);
                foreach (int net in inputs[resolverBase + i])
                {
                    RequireDriver(net, "a bus driver");
                }
            }
            for (int i = 0; i < macros.Count; i++)
            {
                List<int> reads = new List<int>();
                MacroDef cell = (MacroDef)macros[i].Node.Cell;
                foreach (MacroPortNets port in macros[i].Ports.Values.Where((MacroPortNets p) => p.Port.Direction != PortDirection.Out))
                {
                    foreach (int net in port.ReadNets)
                    {
                        RequireDriver(net, macros[i].Node.Path);
                    }
                    if (!cell.SampledInputs.Contains(port.Port.Name))
                    {
                        reads.AddRange(port.ReadNets);
                    }
                }
                inputs[macroBase + i] = reads;
            }
            foreach (InstanceNode flop in _flops)
            {
                foreach (PortDef port in flop.Cell.Ports.Where((PortDef p) => p.Direction == PortDirection.In))
                {
                    RequireDriver(flop.PortNets(port.Name)[0], flop.Path);
                }
            }
            foreach (PortDef port in design.Top.Ports.Where((PortDef p) => p.Direction == PortDirection.Out))
            {
                foreach (int net in design.Root.PortNets(port.Name))
                {
                    RequireDriver(net, "output " + port.Name);
                }
            }

            int[] level = Levelise(inputs, driverOf, out int placed);
            if (placed < nodeCount)
            {
                IEnumerable<string> stuck = Enumerable.Range(0, nodeCount).Where((int n) => level[n] == 0).Take(12)
                    .Select((int n) => n < gateCount ? _gates[n].Path : n < macroBase ? design.NamesOf(resolvers[n - resolverBase].Net) : macros[n - macroBase].Node.Path);
                throw new InvalidOperationException($"{design.Top.Name}: gates feed back into themselves without a register: {string.Join(", ", stuck)}.");
            }
            design.Depth = nodeCount == 0 ? 0 : level.Max();
            Store(design, inputs, level, resolvers, resolverWires, resolverBase, macroBase, nodeCount);
        }

        private static int[] Levelise(List<int>[] inputs, int[] driverOf, out int placed)
        {
            int nodeCount = inputs.Length;
            int[] waiting = new int[nodeCount];
            int[] fanoutStart = new int[nodeCount + 1];
            for (int n = 0; n < nodeCount; n++)
            {
                foreach (int net in inputs[n])
                {
                    if (driverOf[net] >= 0)
                    {
                        waiting[n]++;
                        fanoutStart[driverOf[net] + 1]++;
                    }
                }
            }
            for (int n = 0; n < nodeCount; n++)
            {
                fanoutStart[n + 1] += fanoutStart[n];
            }
            int[] fanout = new int[fanoutStart[nodeCount]];
            int[] cursor = (int[])fanoutStart.Clone();
            for (int n = 0; n < nodeCount; n++)
            {
                foreach (int net in inputs[n])
                {
                    if (driverOf[net] >= 0)
                    {
                        fanout[cursor[driverOf[net]]++] = n;
                    }
                }
            }
            int[] level = new int[nodeCount];
            int[] reached = new int[nodeCount];
            Queue<int> ready = new Queue<int>();
            for (int n = 0; n < nodeCount; n++)
            {
                if (waiting[n] == 0)
                {
                    ready.Enqueue(n);
                }
            }
            placed = 0;
            while (ready.TryDequeue(out int n))
            {
                placed++;
                level[n] = reached[n] + 1;
                for (int k = fanoutStart[n]; k < fanoutStart[n + 1]; k++)
                {
                    int next = fanout[k];
                    reached[next] = Math.Max(reached[next], level[n]);
                    if (--waiting[next] == 0)
                    {
                        ready.Enqueue(next);
                    }
                }
            }
            return level;
        }

        private void Store(Design design, List<int>[] inputs, int[] level, List<Resolver> resolvers, List<int> resolverWires, int resolverBase, int macroBase, int nodeCount)
        {
            Dictionary<string, int> tableStart = new Dictionary<string, int>();
            List<byte> tables = new List<byte>();
            foreach (GateDef gate in _gates.Select((InstanceNode g) => (GateDef)g.Cell).DistinctBy((GateDef g) => g.Name))
            {
                tableStart.Add(gate.Name, tables.Count);
                tables.AddRange(gate.Table);
            }
            int[] order = Enumerable.Range(0, nodeCount)
                .OrderBy((int n) => level[n])
                .ThenBy((int n) => n < resolverBase ? 0 : n < macroBase ? 1 : 2)
                .ThenBy((int n) => n < resolverBase ? tableStart[_gates[n].Cell.Name] : 0)
                .ToArray();
            List<Run> runs = new List<Run>();
            List<int> gateWires = new List<int>(_gates.Count * WiresPerGate);
            List<InstanceNode> gateNodes = new List<InstanceNode>(_gates.Count);
            List<int> gateDepths = new List<int>(_gates.Count);
            List<Resolver> orderedResolvers = new List<Resolver>(resolvers.Count);
            List<MacroSlot> orderedMacros = new List<MacroSlot>();
            void Extend(RunKind kind, int index)
            {
                if (runs.Count > 0 && runs[^1].Kind == kind && kind != RunKind.Macro)
                {
                    runs[^1] = runs[^1] with { Count = runs[^1].Count + 1 };
                }
                else
                {
                    runs.Add(new Run(kind, index, 1));
                }
            }
            foreach (int n in order)
            {
                if (n < resolverBase)
                {
                    Extend(RunKind.Gates, gateNodes.Count);
                    InstanceNode gate = _gates[n];
                    for (int k = 0; k < 4; k++)
                    {
                        gateWires.Add(k < inputs[n].Count ? inputs[n][k] : RailMinus);
                    }
                    gateWires.Add(tableStart[gate.Cell.Name]);
                    gateWires.Add(gate.PortNets(GateDef.OutputName)[0]);
                    gateNodes.Add(gate);
                    gateDepths.Add(level[n]);
                }
                else if (n < macroBase)
                {
                    Extend(RunKind.Resolvers, orderedResolvers.Count);
                    orderedResolvers.Add(resolvers[n - resolverBase]);
                }
                else
                {
                    Extend(RunKind.Macro, orderedMacros.Count);
                    orderedMacros.Add(design.Macros[n - macroBase]);
                }
            }
            List<int> flopWires = new List<int>(_flops.Count * 5);
            foreach (InstanceNode flop in _flops)
            {
                FlopDef def = (FlopDef)flop.Cell;
                flopWires.Add(flop.PortNets("D")[0]);
                flopWires.Add(def.HasEnable ? flop.PortNets("EN")[0] : -1);
                flopWires.Add(def.ResetTo.HasValue ? flop.PortNets("RST")[0] : -1);
                flopWires.Add(Level.FromTrit(def.ResetTo ?? 0));
                flopWires.Add(flop.PortNets("Q")[0]);
            }
            design.Tables = tables.ToArray();
            design.GateWires = gateWires.ToArray();
            design.GateNodes = gateNodes.ToArray();
            design.GateDepths = gateDepths.ToArray();
            design.Resolvers = orderedResolvers.ToArray();
            design.ResolverWires = resolverWires.ToArray();
            design.Macros = orderedMacros.ToArray();
            design.Runs = runs.ToArray();
            design.FlopNodes = _flops.ToArray();
            design.FlopWires = flopWires.ToArray();
        }
    }
}
