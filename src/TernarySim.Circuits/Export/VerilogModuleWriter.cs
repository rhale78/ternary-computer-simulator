using System.Text;

namespace TernarySim.Circuits.Export;

/// <summary>Writes one module made of other cells.</summary>
/// <remarks>
/// In the design an alias just says that two names are one wire. Verilog needs a direction for that, and an assignment
/// turns a floating wire into a driven one. So wires with bus drivers are never assigned: all their names are replaced by one of them.
/// </remarks>
internal sealed class VerilogModuleWriter
{
    private readonly ModuleDef _module;
    private readonly IReadOnlyDictionary<CellDef, string> _cellNames;
    private readonly IReadOnlyDictionary<CellDef, string> _addedClocks;
    private readonly Dictionary<string, string> _portNames = new Dictionary<string, string>();
    private readonly Dictionary<string, string> _instanceNames = new Dictionary<string, string>();
    private readonly string[] _netNames;
    private readonly int[] _netOf;
    private readonly PortDef?[] _portOf;

    /// <summary>For each trit of the module the trit whose name is written instead. Mostly itself.</summary>
    private readonly int[] _writtenAs;
    private readonly bool[] _isBus;
    private readonly bool _isTop;
    private readonly VerilogNames _names = new VerilogNames();
    private readonly List<(string Name, PortDef Port)> _pulls = new List<(string Name, PortDef Port)>();

    public VerilogModuleWriter(ModuleDef module, IReadOnlyDictionary<CellDef, string> cellNames, IReadOnlyDictionary<CellDef, string> addedClocks, bool isTop)
    {
        _isTop = isTop;
        _module = module;
        _addedClocks = addedClocks;
        _cellNames = cellNames;
        _netNames = new string[module.Nets.Count];
        _netOf = new int[module.TotalTrits];
        _portOf = new PortDef?[module.Nets.Count];
        foreach (NetDef net in module.Nets)
        {
            Array.Fill(_netOf, net.Id, net.Offset, net.Width);
        }
        foreach (PortDef port in module.Ports)
        {
            _portOf[module.PortNets[port.Name]] = port;
        }
        _writtenAs = Enumerable.Range(0, module.TotalTrits).ToArray();
        _isBus = new bool[module.TotalTrits];
    }

    public ModuleText Write()
    {
        NameEverything();
        JoinBuses();
        FindOpenBuses();
        List<(int[] Targets, int[] Sources)> assignments = Direct();
        ShortenAutomaticWires(assignments);

        StringBuilder body = new StringBuilder();
        HashSet<int> used = new HashSet<int>();
        foreach ((int[] targets, int[] sources) in assignments)
        {
            // Trits that were given one common name in the meantime need no assignment.
            int[] open = Enumerable.Range(0, targets.Length).Where((int i) => _writtenAs[targets[i]] != _writtenAs[sources[i]]).ToArray();
            if (open.Length > 0)
            {
                body.Append($"    assign {Expression(open.Select((int i) => targets[i]), used)} = {Expression(open.Select((int i) => sources[i]), used)};\n");
            }
        }
        foreach (InstanceDef instance in _module.Instances)
        {
            WriteInstance(instance, body, used);
        }

        StringBuilder text = VerilogWriter.Begin(_module, _cellNames[_module], _portNames, "wire", _addedClocks.GetValueOrDefault(_module));
        foreach (NetDef net in _module.Nets.Where((NetDef n) => _portOf[n.Id] is null && used.Contains(n.Id)))
        {
            WriteDeclaration(net, text);
        }
        if (_pulls.Count > 0)
        {
            text.Append("    // Resistors on a bus that nothing outside pulls to 0. Only for simulation.\n`ifndef SYNTHESIS\n");
            foreach ((string name, PortDef port) in _pulls)
            {
                text.Append($"    pulldown {name} [{(2 * port.Width) - 1}:0] ({_portNames[port.Name]});\n");
            }
            text.Append("`endif\n");
        }
        text.Append(body).Append("endmodule\n");
        return new ModuleText(_cellNames[_module], text.ToString(), _instanceNames);
    }

    /// <summary>Ports first, because they are seen from outside, then parts, because they make up the paths, then wires.</summary>
    private void NameEverything()
    {
        VerilogNames names = _names;
        foreach (PortDef port in _module.Ports)
        {
            string name = names.Claim(port.Name);
            _portNames.Add(port.Name, name);
            _netNames[_module.PortNets[port.Name]] = name;
        }
        if (_addedClocks.ContainsKey(_module))
        {
            names.Claim("CLK");
        }
        foreach (InstanceDef instance in _module.Instances)
        {
            _instanceNames.Add(instance.Name, names.Claim(instance.Name));
        }
        foreach (NetDef net in _module.Nets.Where((NetDef n) => _portOf[n.Id] is null))
        {
            _netNames[net.Id] = names.Claim(net.Name, "_w");
        }
    }

    private static bool CanFloat(PortDef port)
    {
        return port.Direction == PortDirection.InOut || (port.TriState && port.Direction == PortDirection.Out);
    }

    /// <summary>Finds the wires that have bus drivers and gives all aliases of such a wire one name.</summary>
    private void JoinBuses()
    {
        foreach (PortDef port in _module.Ports.Where(CanFloat))
        {
            NetDef net = _module.Nets[_module.PortNets[port.Name]];
            Array.Fill(_isBus, true, net.Offset, net.Width);
        }
        foreach (InstanceDef instance in _module.Instances.Where((InstanceDef i) => i.Cell is not PassiveDef))
        {
            foreach (PortDef port in instance.Cell.Ports.Where(CanFloat))
            {
                foreach (int trit in Trits(instance.Connections[port.Name]))
                {
                    _isBus[trit] = true;
                }
            }
        }
        for (bool changed = true; changed;)
        {
            changed = false;
            foreach ((int target, int source) in _module.Aliases.SelectMany(Pairs))
            {
                // An ordinary output that shows a bus only reads it.
                if (_isBus[target] == _isBus[source] && !_isBus[target])
                {
                    continue;
                }
                if (IsPlainPort(target) || IsPlainPort(source))
                {
                    continue;
                }
                _isBus[target] = true;
                _isBus[source] = true;
                int a = Written(target);
                int b = Written(source);
                if (a == b)
                {
                    continue;
                }
                if (_portOf[_netOf[a]] is not null && _portOf[_netOf[b]] is not null)
                {
                    throw new NotSupportedException($"{_module.Name}: {_netNames[_netOf[a]]} and {_netNames[_netOf[b]]} are the same bus under two port names, which Verilog cannot say.");
                }
                bool keepA = _portOf[_netOf[a]] is not null || (_portOf[_netOf[b]] is null && a < b);
                _writtenAs[keepA ? b : a] = keepA ? a : b;
                changed = true;
            }
        }
        for (int i = 0; i < _writtenAs.Length; i++)
        {
            _writtenAs[i] = Written(i);
            if (_isBus[i] && _portOf[_netOf[i]] is { Direction: PortDirection.In })
            {
                throw new NotSupportedException($"{_module.Name}: bus drivers sit directly on {_netNames[_netOf[i]]}, which is an input.");
            }
        }
    }

    /// <summary>
    /// A wire of this module that is a bus is a tri0 net. A port cannot be one for every tool, so where a port is the last piece of a
    /// bus, resistors pull it to 0: an ordinary output with bus drivers on it, and the open ends of the outermost module.
    /// </summary>
    private void FindOpenBuses()
    {
        foreach (PortDef port in _module.Ports)
        {
            NetDef net = _module.Nets[_module.PortNets[port.Name]];
            if (CanFloat(port) ? _isTop : _isBus.AsSpan(net.Offset, net.Width).Contains(true))
            {
                _pulls.Add((_names.Claim("pull_" + port.Name), port));
            }
        }
    }

    private int Written(int trit)
    {
        while (_writtenAs[trit] != trit)
        {
            trit = _writtenAs[trit];
        }
        return trit;
    }

    private bool IsPlainPort(int trit)
    {
        return _portOf[_netOf[trit]] is PortDef port && !CanFloat(port);
    }

    /// <summary>Finds out for each alias which side has the source. The design does not care, an assignment does.</summary>
    private List<(int[] Targets, int[] Sources)> Direct()
    {
        bool[] driven = new bool[_module.TotalTrits];
        foreach (PortDef port in _module.Ports.Where((PortDef p) => p.Direction != PortDirection.Out))
        {
            NetDef net = _module.Nets[_module.PortNets[port.Name]];
            Array.Fill(driven, true, net.Offset, net.Width);
        }
        foreach (InstanceDef instance in _module.Instances.Where((InstanceDef i) => i.Cell is not PassiveDef))
        {
            foreach (PortDef port in instance.Cell.Ports.Where((PortDef p) => p.Direction != PortDirection.In))
            {
                foreach (int trit in Trits(instance.Connections[port.Name]))
                {
                    driven[_writtenAs[trit]] = true;
                }
            }
        }
        List<(int Target, int Source)>[] found = _module.Aliases.Select((AliasDef _) => new List<(int Target, int Source)>()).ToArray();
        List<(int Alias, int Target, int Source)> open = _module.Aliases
            .SelectMany((AliasDef a, int i) => Pairs(a).Select(((int Target, int Source) p) => (i, _writtenAs[p.Target], _writtenAs[p.Source])))
            .Where(((int Alias, int Target, int Source) p) => p.Target != p.Source)
            .ToList();
        for (bool changed = true; changed;)
        {
            changed = false;
            List<(int Alias, int Target, int Source)> waiting = new List<(int Alias, int Target, int Source)>();
            foreach ((int alias, int target, int source) in open)
            {
                if (driven[source] && !driven[target])
                {
                    found[alias].Add((target, source));
                    driven[target] = true;
                    changed = true;
                }
                else if (driven[target] && !driven[source])
                {
                    found[alias].Add((source, target));
                    driven[source] = true;
                    changed = true;
                }
                else if (!driven[target])
                {
                    waiting.Add((alias, target, source));
                }
                else
                {
                    throw new NotSupportedException($"{_module.Name}: {_netNames[_netOf[target]]} and {_netNames[_netOf[source]]} are one wire, and both have a source.");
                }
            }
            open = waiting;
        }
        return found.Where((List<(int Target, int Source)> f) => f.Count > 0)
            .Select((List<(int Target, int Source)> f) => (f.Select(((int Target, int Source) p) => p.Target).ToArray(), f.Select(((int Target, int Source) p) => p.Source).ToArray()))
            .ToList();
    }

    /// <summary>
    /// Many outputs have a wire of their own only because the builder needed one before the output port was named. Where such a wire
    /// goes to one place and nowhere else, the part is connected to that place directly.
    /// </summary>
    private void ShortenAutomaticWires(List<(int[] Targets, int[] Sources)> assignments)
    {
        HashSet<string> outputs = new HashSet<string>();
        foreach (InstanceDef instance in _module.Instances)
        {
            outputs.Add(instance.Name);
            foreach (PortDef port in instance.Cell.Ports)
            {
                outputs.Add($"{instance.Name}.{port.Name}");
            }
        }
        Dictionary<int, List<int>> goesTo = new Dictionary<int, List<int>>();
        foreach ((int[] targets, int[] sources) in assignments)
        {
            for (int i = 0; i < targets.Length; i++)
            {
                if (!goesTo.TryGetValue(sources[i], out List<int>? list))
                {
                    list = new List<int>();
                    goesTo.Add(sources[i], list);
                }
                list.Add(targets[i]);
            }
        }
        foreach (NetDef net in _module.Nets.Where((NetDef n) => _portOf[n.Id] is null && outputs.Contains(n.Name)))
        {
            int[] trits = Enumerable.Range(net.Offset, net.Width).ToArray();
            if (trits.All((int t) => !_isBus[t] && _writtenAs[t] == t && goesTo.TryGetValue(t, out List<int>? list) && list.Count == 1 && _writtenAs[list[0]] == list[0]))
            {
                foreach (int trit in trits)
                {
                    _writtenAs[trit] = goesTo[trit][0];
                }
            }
        }
        for (int i = 0; i < _writtenAs.Length; i++)
        {
            _writtenAs[i] = Written(i);
        }
    }

    private void WriteInstance(InstanceDef instance, StringBuilder text, HashSet<int> used)
    {
        switch (instance.Cell)
        {
            case ConstDef constant:
                text.Append($"    assign {Expression(Trits(instance.Connections["Y"]), used)} = {VerilogTrits.Literal(constant.Value, constant.Ports[0].Width)}; // {constant.Value}\n");
                return;
            case PassiveDef passive:
                text.Append($"    // {instance.Name}: {passive.Kind} {passive.Value}, no logic\n");
                return;
        }
        VerilogNames portNames = new VerilogNames();
        List<string> connections = instance.Cell.Ports
            .Select((PortDef p) => $".{portNames.Claim(p.Name)}({Expression(Trits(instance.Connections[p.Name]), used)})")
            .ToList();
        if (_addedClocks.TryGetValue(instance.Cell, out string? clock))
        {
            string source = VerilogWriter.ClockPort(_module) is PortDef own ? _portNames[own.Name] : _addedClocks[_module];
            connections.Add($".{clock}({source})");
        }
        string head = $"    {_cellNames[instance.Cell]} {_instanceNames[instance.Name]} (";
        string line = string.Join(", ", connections);
        text.Append(head.Length + line.Length < 140 ? $"{head}{line});\n" : $"{head}\n        {string.Join(",\n        ", connections)});\n");
    }

    private void WriteDeclaration(NetDef net, StringBuilder text)
    {
        string declaration = $"[{(2 * net.Width) - 1}:0] {_netNames[net.Id]};";
        if (!Enumerable.Range(net.Offset, net.Width).Any((int t) => _isBus[t]))
        {
            text.Append($"    wire {declaration}\n");
            return;
        }
        text.Append("    // A bus: when no driver is on, resistors pull it to 0. Synthesis tools do not know tri0.\n");
        text.Append($"`ifdef SYNTHESIS\n    wire {declaration}\n`else\n    tri0 {declaration}\n`endif\n");
    }

    private IEnumerable<int> Trits(IEnumerable<NetSlice> slices)
    {
        return slices.SelectMany((NetSlice s) => Enumerable.Range(_module.Nets[s.NetId].Offset + s.Offset, s.Width));
    }

    private IEnumerable<(int Target, int Source)> Pairs(AliasDef alias)
    {
        return Trits(alias.Target).Zip(Trits(alias.Source));
    }

    /// <summary>Names some trits, given lowest first. Verilog wants the highest first.</summary>
    private string Expression(IEnumerable<int> trits, HashSet<int> used)
    {
        List<(int Net, int Offset, int Width)> pieces = new List<(int Net, int Offset, int Width)>();
        foreach (int trit in trits.Select((int t) => _writtenAs[t]))
        {
            NetDef net = _module.Nets[_netOf[trit]];
            int offset = trit - net.Offset;
            used.Add(net.Id);
            if (pieces.Count > 0 && pieces[^1].Net == net.Id && pieces[^1].Offset + pieces[^1].Width == offset)
            {
                pieces[^1] = pieces[^1] with { Width = pieces[^1].Width + 1 };
            }
            else
            {
                pieces.Add((net.Id, offset, 1));
            }
        }
        pieces.Reverse();
        IEnumerable<string> names = pieces.Select(((int Net, int Offset, int Width) p) => p.Width == _module.Nets[p.Net].Width
            ? _netNames[p.Net]
            : $"{_netNames[p.Net]}[{(2 * (p.Offset + p.Width)) - 1}:{2 * p.Offset}]");
        return pieces.Count == 1 ? names.Single() : "{" + string.Join(", ", names) + "}";
    }
}
