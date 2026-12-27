namespace TernarySim.Circuits;

/// <summary>Sorts the work of one clock cycle so that the same kind of work comes in long stretches. The results do not depend on it.</summary>
public sealed partial class CircuitSimulator
{
    internal enum StretchKind : byte
    {
        Resolvers,
        Macro,
        OneInput,
        TwoInputs,
        ThreeInputs,
        FourInputs,
    }

    /// <summary>Start is an index into the wires for gates, a number for resolvers and macros.</summary>
    internal readonly record struct Stretch(StretchKind Kind, int Start, int Count);

    /// <summary>Flip-flops that share their enable and reset wires, as the trits of one register do. -1 means there is no such wire.</summary>
    private readonly record struct FlopGroup(int Enable, int Reset, int Start, int Count, int Area);

    /// <summary>
    /// Stretches that are computed one after the other. Those of area 0 always are. The others are left out as long as nothing in the area or on
    /// the wires that lead into it has changed; Check and CheckCount say which of these wires are read here for the first time.
    /// </summary>
    internal readonly record struct Segment(int Area, int Start, int Count, int Check, int CheckCount, int Gates);

    /// <param name="Order">The gates in the order of the wires.</param>
    internal sealed record Plan(Segment[] Segments, Stretch[] Stretches, int[] Wires, int[] Checks, int Areas, Dictionary<string, int> AreaOf, int[] Order);

    /// <summary>
    /// Orders all gates, buses and macros, in long stretches of the same kind. Nothing ever comes before something that it reads from.
    /// </summary>
    /// <param name="design">The circuit.</param>
    /// <param name="restful">Parts of the top module that often have nothing to do.</param>
    internal static Plan PlanGates(Design design, IReadOnlyCollection<string> restful)
    {
        const int size = Design.WiresPerGate;
        const int kinds = 6;
        int gates = design.GateCount;
        int resolvers = design.Resolvers.Length;
        int nodes = gates + resolvers + design.Macros.Length;
        int[] makerOf = new int[design.NetCount];
        Array.Fill(makerOf, -1);
        int[][] reads = new int[nodes][];
        StretchKind[] kindOf = new StretchKind[nodes];
        for (int i = 0; i < gates; i++)
        {
            ReadOnlySpan<int> gate = design.GateWires.AsSpan(i * size, size);
            makerOf[gate[5]] = i;
            // The rail for - counts as 0 in the index of the truth table, so unused inputs at the end can be left out.
            int count = 4;
            while (count > 1 && gate[count - 1] == Design.RailMinus)
            {
                count--;
            }
            reads[i] = gate[..count].ToArray();
            kindOf[i] = (StretchKind)((int)StretchKind.OneInput + count - 1);
        }
        for (int i = 0; i < resolvers; i++)
        {
            Design.Resolver bus = design.Resolvers[i];
            makerOf[bus.Net] = gates + i;
            reads[gates + i] = design.ResolverWires[(bus.Start * 2)..((bus.Start + bus.Count) * 2)];
            kindOf[gates + i] = StretchKind.Resolvers;
        }
        for (int i = 0; i < design.Macros.Length; i++)
        {
            int node = gates + resolvers + i;
            Design.MacroSlot slot = design.Macros[i];
            MacroDef cell = (MacroDef)slot.Node.Cell;
            foreach (Design.MacroPortNets port in slot.Ports.Values)
            {
                foreach (int net in port.EnableNet < 0 ? port.DriveNets : [.. port.DriveNets, port.EnableNet])
                {
                    makerOf[net] = node;
                }
            }
            reads[node] = slot.Ports.Values.Where((Design.MacroPortNets p) => p.Port.Direction != PortDirection.Out && !cell.SampledInputs.Contains(p.Port.Name))
                .SelectMany((Design.MacroPortNets p) => p.ReadNets).ToArray();
            kindOf[node] = StretchKind.Macro;
        }
        int[] areaOf = new int[nodes];
        Dictionary<string, int> names = FindAreas(design, restful, makerOf, reads, areaOf);
        int areas = names.Count == 0 ? 1 : names.Values.Max() + 1;
        // A flip-flop wakes its own area when it changes, see ClockEdge.
        int[] flopAreaOf = new int[design.NetCount];
        for (int i = 0; i < design.FlopCount; i++)
        {
            flopAreaOf[design.FlopWires[(5 * i) + 4]] = AreaOf(design.FlopNodes[i], names);
        }

        int[] waiting = new int[nodes];
        List<int>?[] readers = new List<int>?[nodes];
        Queue<int>[] ready = Enumerable.Range(0, areas * kinds).Select((int _) => new Queue<int>()).ToArray();
        for (int i = 0; i < nodes; i++)
        {
            foreach (int net in reads[i])
            {
                if (makerOf[net] >= 0)
                {
                    waiting[i]++;
                    (readers[makerOf[net]] ??= new List<int>()).Add(i);
                }
            }
            if (waiting[i] == 0)
            {
                ready[(areaOf[i] * kinds) + (int)kindOf[i]].Enqueue(i);
            }
        }
        List<Segment> segments = new List<Segment>();
        List<Stretch> stretches = new List<Stretch>();
        List<int> wires = new List<int>(design.GateWires.Length);
        List<int> checks = new List<int>();
        List<int> order = new List<int>(gates);
        HashSet<(int Area, int Net)> known = new HashSet<(int Area, int Net)>();
        for (int left = nodes; left > 0;)
        {
            int area = Enumerable.Range(0, areas).MaxBy((int a) => Enumerable.Range(a * kinds, kinds).Sum((int q) => ready[q].Count));
            int firstStretch = stretches.Count;
            int firstCheck = checks.Count;
            int firstGate = order.Count;
            while (true)
            {
                int kind = Enumerable.Range(0, kinds).MaxBy((int k) => ready[(area * kinds) + k].Count);
                Queue<int> queue = ready[(area * kinds) + kind];
                if (queue.Count == 0)
                {
                    break;
                }
                int start = wires.Count;
                int done = 0;
                while (queue.TryDequeue(out int i))
                {
                    if (i < gates)
                    {
                        order.Add(i);
                        wires.AddRange(reads[i]);
                        wires.AddRange(design.GateWires.AsSpan((i * size) + 4, 2));
                    }
                    else
                    {
                        stretches.Add(new Stretch((StretchKind)kind, i < gates + resolvers ? i - gates : i - gates - resolvers, 1));
                    }
                    done++;
                    foreach (int net in reads[i])
                    {
                        // What the area makes itself can only change after something else has.
                        if (area > 0 && net > Design.RailMinus + 2 && (makerOf[net] >= 0 ? areaOf[makerOf[net]] : flopAreaOf[net]) != area && known.Add((area, net)))
                        {
                            checks.Add(net);
                        }
                    }
                    foreach (int reader in readers[i] ?? [])
                    {
                        if (--waiting[reader] == 0)
                        {
                            ready[(areaOf[reader] * kinds) + (int)kindOf[reader]].Enqueue(reader);
                        }
                    }
                }
                if (kind >= (int)StretchKind.OneInput)
                {
                    stretches.Add(new Stretch((StretchKind)kind, start, done));
                }
                left -= done;
            }
            if (stretches.Count == firstStretch)
            {
                throw new InvalidOperationException($"{design.Top.Name}: the gates are not in an order in which they can be computed.");
            }
            segments.Add(new Segment(area, firstStretch, stretches.Count - firstStretch, firstCheck, checks.Count - firstCheck, order.Count - firstGate));
        }
        return new Plan(segments.ToArray(), stretches.ToArray(), wires.ToArray(), checks.ToArray(), areas, names, order.ToArray());
    }

    /// <summary>
    /// 2026-12-26: a chip that nobody talks to should cost no time. Each large part of a restful chip is an area. The first gates behind the pins stay
    /// in area 0: the buses change in every cycle, but behind a gate whose enable is off nothing of that arrives.
    /// </summary>
    /// <returns>The area of each path that has one.</returns>
    private static Dictionary<string, int> FindAreas(Design design, IReadOnlyCollection<string> restful, int[] makerOf, int[][] reads, int[] areaOf)
    {
        const int smallest = 24;
        Dictionary<string, int> names = new Dictionary<string, int>();
        if (restful.Count == 0)
        {
            return names;
        }
        string?[] chipOf = design.GateNodes.Select((InstanceNode g) => g.Path.Split('/')[0]).Select((string name) => restful.Contains(name) ? name : null).ToArray();
        HashSet<int> own = new HashSet<int>([0, 1, 2, .. design.FlopWires.Where((int _, int i) => i % 5 == 4)]);
        own.UnionWith(design.Root.Cell is ModuleDef top && top.Ports.Any((PortDef p) => p.Name == "RST") ? design.Root.PortNets("RST").ToArray() : []);
        bool[] isFront = new bool[design.GateCount];
        List<int> inside = new List<int>();
        for (int i = 0; i < design.GateCount; i++)
        {
            if (chipOf[i] is null)
            {
                continue;
            }
            // Gates are sorted by depth, so the makers of the inputs have been looked at.
            isFront[i] = Array.Exists(reads[i], (int net) => makerOf[net] switch
            {
                -1 => !own.Contains(net),
                int maker when maker >= design.GateCount => maker < design.GateCount + design.Resolvers.Length,
                int maker => chipOf[maker] != chipOf[i] || (isFront[maker] && reads[maker].Length == 1),
            });
            if (!isFront[i])
            {
                inside.Add(i);
            }
        }
        string PartOf(int gate)
        {
            string[] path = design.GateNodes[gate].Path.Split('/');
            return path.Length > 2 ? path[0] + "/" + path[1] : path[0];
        }
        foreach (IGrouping<string, int> part in inside.GroupBy(PartOf))
        {
            // Small parts of a chip go together.
            string name = part.Count() >= smallest ? part.Key : part.Key.Split('/')[0];
            if (!names.TryGetValue(name, out int area))
            {
                area = names.Count + 1;
                names.Add(name, area);
            }
            foreach (int gate in part)
            {
                areaOf[gate] = area;
            }
        }
        return names;
    }

    internal static int AreaOf(InstanceNode flop, Dictionary<string, int> areas)
    {
        string[] path = flop.Path.Split('/');
        return (path.Length > 1 && areas.TryGetValue(path[0] + "/" + path[1], out int area)) || areas.TryGetValue(path[0], out area) ? area : 0;
    }

    /// <summary>Three wires per flip-flop: D, the rail with its reset level, Q.</summary>
    private static (FlopGroup[] Groups, int[] Wires) PlanFlops(Design design, Dictionary<string, int> areas)
    {
        int[] flops = design.FlopWires;
        List<FlopGroup> groups = new List<FlopGroup>();
        List<int> wires = new List<int>(design.FlopCount * 3);
        foreach (IGrouping<(int Enable, int Reset, int Area), int> group in Enumerable.Range(0, design.FlopCount).GroupBy((int i) => (flops[(5 * i) + 1], flops[(5 * i) + 2], AreaOf(design.FlopNodes[i], areas))))
        {
            int start = wires.Count / 3;
            foreach (int i in group)
            {
                wires.Add(flops[5 * i]);
                wires.Add(Design.RailMinus + flops[(5 * i) + 3]);
                wires.Add(flops[(5 * i) + 4]);
            }
            groups.Add(new FlopGroup(group.Key.Enable, group.Key.Reset, start, (wires.Count / 3) - start, group.Key.Area));
        }
        return (groups.ToArray(), wires.ToArray());
    }
}
