using System.Security.Cryptography;
using System.Text.Json;
using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Circuits;

/// <summary>
/// The parts list of one design in the shapes the browser wants. It never changes, so any thread may read it.
/// </summary>
public sealed class CellCatalog
{
    private const int FindLimit = 50;

    private readonly Design _design;
    private readonly Dictionary<string, CellDef> _cells = new Dictionary<string, CellDef>();
    private readonly Dictionary<CellDef, CellTotals> _totals = new Dictionary<CellDef, CellTotals>();
    private readonly Func<CellDef, int> _transistorCount;

    /// <param name="design">The expanded circuit.</param>
    /// <param name="transistorCount">Transistors inside a gate, flip-flop or bus driver.</param>
    public CellCatalog(Design design, Func<CellDef, int> transistorCount)
    {
        _design = design;
        _transistorCount = transistorCount;
        Collect(design.Top);
        foreach (GateDef gate in Gates.All)
        {
            Collect(gate);
        }
        Collect(Gates.TriState);
        Collect(MemoryCell.Def);
        foreach (bool hasEnable in (bool[])[false, true])
        {
            foreach (int? reset in (int?[])[null, -1, 0, 1])
            {
                Collect(Flops.Get(hasEnable, reset));
            }
        }
        Hash = ComputeHash();
    }

    /// <summary>Changes when any cell definition or drawing changes.</summary>
    public string Hash { get; }

    public Design Design => _design;

    public CellTotals Totals => TotalsOf(_design.Top);

    public CellDef? TryGet(string name)
    {
        return _cells.GetValueOrDefault(name);
    }

    public CellDto? Describe(string name)
    {
        return _cells.TryGetValue(name, out CellDef? cell) ? Describe(cell) : null;
    }

    public FindResult[] Find(string query)
    {
        string text = query.Trim();
        if (text.Length == 0)
        {
            return [];
        }
        List<(int Rank, InstanceNode Node)> found = new List<(int Rank, InstanceNode Node)>();
        Queue<InstanceNode> pending = new Queue<InstanceNode>(_design.Root.Children);
        while (pending.TryDequeue(out InstanceNode? node))
        {
            int rank = Rank(node, text);
            if (rank >= 0)
            {
                found.Add((rank, node));
            }
            foreach (InstanceNode child in node.Children)
            {
                pending.Enqueue(child);
            }
        }
        // The queue walks level by level and OrderBy keeps that order, so parts near the top come first.
        return found.OrderBy(((int Rank, InstanceNode Node) f) => f.Rank).Take(FindLimit)
            .Select(((int Rank, InstanceNode Node) f) => new FindResult(f.Node.Path, f.Node.Cell.Name, f.Node.Cell.Title, KindOf(f.Node.Cell)))
            .ToArray();
    }

    public static string KindOf(CellDef cell)
    {
        return cell switch
        {
            GateDef => "gate",
            FlopDef => "flop",
            TriStateDef => "tristate",
            ConstDef => "const",
            MacroDef => "macro",
            PassiveDef => "passive",
            _ => "module",
        };
    }

    private static int Rank(InstanceNode node, string text)
    {
        if (node.Path.Equals(text, StringComparison.OrdinalIgnoreCase) || node.Name.Equals(text, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }
        if (node.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase) || node.Cell.Name.Equals(text, StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }
        if (node.Cell.Title.Contains(text, StringComparison.OrdinalIgnoreCase) || node.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
        {
            return 2;
        }
        bool elsewhere = node.Cell.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
            || (text.Contains('/') && node.Path.Contains(text, StringComparison.OrdinalIgnoreCase));
        return elsewhere ? 3 : -1;
    }

    private void Collect(CellDef cell)
    {
        if (!_cells.TryAdd(cell.Name, cell) || cell is not ModuleDef module)
        {
            return;
        }
        if (module.VectorOf is not null)
        {
            Collect(module.VectorOf);
        }
        foreach (InstanceDef instance in module.Instances)
        {
            Collect(instance.Cell);
        }
    }

    private string ComputeHash()
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        // The transistor drawings live in the same assembly as the cells, so its version stands for them.
        hash.AppendData(typeof(CellDef).Module.ModuleVersionId.ToByteArray());
        foreach (string name in _cells.Keys.Order(StringComparer.Ordinal))
        {
            hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(Describe(_cells[name]), WireJson.Default.CellDto));
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset().AsSpan(0, 8));
    }

    private CellTotals TotalsOf(CellDef cell)
    {
        lock (_totals)
        {
            if (_totals.TryGetValue(cell, out CellTotals? known))
            {
                return known;
            }
            CellTotals totals;
            if (cell is ModuleDef module)
            {
                int gates = 0;
                int flops = 0;
                int transistors = 0;
                foreach (InstanceDef instance in module.Instances)
                {
                    CellTotals part = TotalsOf(instance.Cell);
                    gates += part.Gates;
                    flops += part.Flops;
                    transistors += part.Transistors;
                }
                totals = new CellTotals(gates, flops, transistors);
            }
            else
            {
                totals = new CellTotals(cell is GateDef ? 1 : 0, cell is FlopDef ? 1 : 0, _transistorCount(cell));
            }
            _totals[cell] = totals;
            return totals;
        }
    }

    private CellDto Describe(CellDef cell)
    {
        ModuleDef? module = cell as ModuleDef;
        GateDef? gate = cell as GateDef;
        PassiveDef? passive = cell as PassiveDef;
        return new CellDto
        {
            Name = cell.Name,
            Title = cell.Title,
            Summary = cell.Summary,
            Doc = cell.Doc,
            Kind = KindOf(cell),
            Ports = cell.Ports.Select((PortDef p) => new PortDto(p.Name, DirectionOf(p), p.Width, RoleOf(p.Role), p.Binary, p.Doc.Length > 0 ? p.Doc : null)).ToArray(),
            Totals = TotalsOf(cell),
            Nets = module?.Nets.Select((NetDef n) => new NetDto(n.Id, n.Name, n.Width, RoleOf(n.Role), n.Binary, n.Offset)).ToArray(),
            PortNets = module?.PortNets.ToDictionary((KeyValuePair<string, int> p) => p.Key, (KeyValuePair<string, int> p) => p.Value),
            Instances = module?.Instances.Select(Describe).ToArray(),
            Aliases = module?.Aliases.Select((AliasDef a) => new AliasDto(Slices(a.Target), Slices(a.Source))).ToArray(),
            VectorOf = module?.VectorOf?.Name,
            Symbol = gate?.Symbol,
            Inputs = gate?.InputNames.ToArray(),
            Table = gate is null ? null : Array.ConvertAll(gate.Table, (byte level) => (int)level),
            Value = (cell as ConstDef)?.Value,
            Part = passive?.Kind,
            PartValue = passive?.Value,
        };
    }

    private static InstanceDto Describe(InstanceDef instance)
    {
        return new InstanceDto(
            instance.Name,
            instance.Cell.Name,
            instance.Cell.Title,
            KindOf(instance.Cell),
            instance.Connections.ToDictionary(
                (KeyValuePair<string, NetSlice[]> c) => c.Key,
                (KeyValuePair<string, NetSlice[]> c) => Slices(c.Value)));
    }

    private static int[][] Slices(NetSlice[] slices)
    {
        return Array.ConvertAll(slices, (NetSlice s) => new int[] { s.NetId, s.Offset, s.Width });
    }

    private static string RoleOf(NetRole role)
    {
        return role.ToString().ToLowerInvariant();
    }

    private static string DirectionOf(PortDef port)
    {
        return port.Direction.ToString().ToLowerInvariant();
    }
}
