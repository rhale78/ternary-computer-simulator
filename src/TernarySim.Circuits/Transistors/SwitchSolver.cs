namespace TernarySim.Circuits.Transistors;

public enum NodeStatus
{
    /// <summary>Connected to one rail level through channels that pass it completely.</summary>
    Driven,

    /// <summary>Connected only through a device that cuts off before the full level is reached.</summary>
    Weak,

    /// <summary>Connected to nothing; the node keeps the charge it had.</summary>
    Floating,

    /// <summary>Pulled towards two different levels at once.</summary>
    Fighting,
}

/// <summary>Conducting devices that join two supply levels, which wastes current for as long as the input stays.</summary>
public sealed record SupplyPath(int FromNode, int ToNode, IReadOnlyList<int> Devices);

/// <summary>One gate delay of settling: node voltages in half steps (2.5 V) after it.</summary>
internal sealed record SolverWave(sbyte[] Volts, bool[] Conducting);

/// <summary>State of a cell once it has settled for one set of inputs.</summary>
public sealed class SwitchSolution
{
    private readonly sbyte[] _volts;
    private readonly NodeStatus[] _status;
    private readonly bool[] _conducting;

    internal SwitchSolution(TransistorCircuit circuit, sbyte[] volts, NodeStatus[] status, bool[] conducting, bool settled, IReadOnlyList<SolverWave> waves, sbyte[] before)
    {
        Circuit = circuit;
        _volts = volts;
        _status = status;
        _conducting = conducting;
        Settled = settled;
        Waves = waves;
        Before = before;
        SteadyPaths = FindSteadyPaths();
        Problem = FindProblem();
    }

    public TransistorCircuit Circuit { get; }

    /// <summary>False if the circuit kept switching and never came to rest.</summary>
    public bool Settled { get; }

    public IReadOnlyList<SupplyPath> SteadyPaths { get; }

    /// <summary>What is wrong with this state in one sentence, or null when it is a proper logic state.</summary>
    public string? Problem { get; }

    /// <summary>Every level that matters is driven fully to one rail and no steady current flows.</summary>
    public bool IsClean => Problem is null;

    internal sbyte[] Volts => _volts;

    /// <summary>Voltages before the inputs changed.</summary>
    internal sbyte[] Before { get; }

    internal IReadOnlyList<SolverWave> Waves { get; }

    public bool IsConducting(int device)
    {
        return _conducting[device];
    }

    public NodeStatus StatusOf(int node)
    {
        return _status[node];
    }

    public double VoltsOf(int node)
    {
        return _volts[node] * SwitchSolver.VoltsPerStep;
    }

    /// <summary>Nearest logic level. Voltages half way between two rails count as the middle level.</summary>
    public byte LevelOf(int node)
    {
        return Level.FromTrit(_volts[node] / 2);
    }

    /// <summary>The same state with another charge on a node that nothing in this cell drives, such as a bus that others use.</summary>
    internal SwitchSolution WithCharge(int node, byte level)
    {
        if (_status[node] != NodeStatus.Floating)
        {
            throw new InvalidOperationException($"{Circuit.CellName} drives {Circuit.Nodes[node].Name} itself.");
        }
        sbyte[] volts = (sbyte[])_volts.Clone();
        volts[node] = (sbyte)(2 * Level.ToTrit(level));
        return new SwitchSolution(Circuit, volts, _status, SwitchSolver.Conducting(Circuit, volts, volts), Settled, Waves, Before);
    }

    private IReadOnlyList<SupplyPath> FindSteadyPaths()
    {
        List<SupplyPath> paths = new List<SupplyPath>();
        for (int start = 0; start < Circuit.Nodes.Count; start++)
        {
            if (!Circuit.IsSource(start))
            {
                continue;
            }
            int[] via = new int[Circuit.Nodes.Count];
            Array.Fill(via, -1);
            Queue<int> pending = new Queue<int>([start]);
            HashSet<int> seen = [start];
            while (pending.TryDequeue(out int node))
            {
                foreach (int id in Circuit.ChannelsAt[node])
                {
                    if (!_conducting[id])
                    {
                        continue;
                    }
                    Transistor device = Circuit.Devices[id];
                    int other = device.Drain == node ? device.Source : device.Drain;
                    if (!seen.Add(other))
                    {
                        continue;
                    }
                    via[other] = id;
                    if (!Circuit.IsSource(other))
                    {
                        pending.Enqueue(other);
                    }
                    else if (_volts[other] > _volts[start])
                    {
                        paths.Add(new SupplyPath(start, other, Trace(via, start, other)));
                    }
                }
            }
        }
        return paths;
    }

    private int[] Trace(int[] via, int start, int end)
    {
        List<int> devices = new List<int>();
        for (int node = end; node != start;)
        {
            Transistor device = Circuit.Devices[via[node]];
            devices.Add(device.Id);
            node = device.Drain == node ? device.Source : device.Drain;
        }
        devices.Reverse();
        return devices.ToArray();
    }

    private string? FindProblem()
    {
        if (!Settled)
        {
            return "The circuit never comes to rest.";
        }
        foreach (CircuitNode node in Circuit.Nodes)
        {
            if (node.Kind is not (CircuitNodeKind.Signal or CircuitNodeKind.Output))
            {
                continue;
            }
            switch (_status[node.Id])
            {
                case NodeStatus.Weak:
                    return $"{node.Name} only reaches {VoltsOf(node.Id)} V, because a device cuts off before the full level.";
                case NodeStatus.Fighting:
                    return $"{node.Name} is pulled towards two levels at once.";
                case NodeStatus.Floating when !(Circuit.IsTriState && node.Kind == CircuitNodeKind.Output):
                    return $"Nothing drives {node.Name}.";
            }
        }
        if (SteadyPaths.Count > 0)
        {
            SupplyPath path = SteadyPaths[0];
            return $"Steady current from {Circuit.Nodes[path.FromNode].Name} to {Circuit.Nodes[path.ToNode].Name}.";
        }
        return null;
    }
}

/// <summary>
/// Finds the settled state of a cell from the threshold rules alone. Voltages are whole numbers of half rail steps:
/// -2, 0 and +2 are the rails, and -1 and +1 are what is left of a level after a device that cannot pass it fully.
/// </summary>
/// <remarks>
/// Settling runs in rounds of one gate delay. In each round the gates see the voltages of the round before, and every
/// rail and input is followed through the channels that let it pass. An N channel passes anything below its gate
/// voltage minus the threshold and holds higher voltages to that limit; a P channel is the mirror image. Once all driven
/// nodes are at rest, joints that are cut off from every supply but still connected to each other share their charge.
/// </remarks>
public static class SwitchSolver
{
    public const double VoltsPerStep = 2.5;

    private const int MaxRounds = 200;
    private const int Strong = 0;
    private const int UpTo = 1;
    private const int DownTo = 2;

    /// <param name="circuit">The cell.</param>
    /// <param name="inputs">Level codes in the order of <see cref="TransistorCircuit.Inputs"/>.</param>
    /// <param name="previous">The state before, which supplies stored charge. Without it all nodes start at 0 V.</param>
    public static SwitchSolution Solve(TransistorCircuit circuit, ReadOnlySpan<byte> inputs, SwitchSolution? previous = null)
    {
        if (inputs.Length != circuit.Inputs.Count)
        {
            throw new ArgumentException($"{circuit.CellName} has {circuit.Inputs.Count} inputs, not {inputs.Length}.");
        }
        int nodeCount = circuit.Nodes.Count;
        sbyte[] volts = previous is null ? new sbyte[nodeCount] : (sbyte[])previous.Volts.Clone();
        volts[TransistorCircuit.RailMinus] = -2;
        volts[TransistorCircuit.RailZero] = 0;
        volts[TransistorCircuit.RailPlus] = 2;
        sbyte[] before = (sbyte[])volts.Clone();
        for (int i = 0; i < inputs.Length; i++)
        {
            volts[circuit.Inputs[i]] = (sbyte)(2 * Level.ToTrit(inputs[i]));
        }
        List<SolverWave> waves = new List<SolverWave>();
        NodeStatus[] status = new NodeStatus[nodeCount];
        bool settled = false;
        for (int round = 0; round < MaxRounds && !settled; round++)
        {
            ushort[] arrivals = Spread(circuit, volts);
            sbyte[] next = (sbyte[])volts.Clone();
            for (int node = 0; node < nodeCount; node++)
            {
                if (!circuit.IsSource(node))
                {
                    status[node] = Combine(arrivals[node], volts[node], out next[node]);
                }
            }
            settled = next.AsSpan().SequenceEqual(volts) && !ShareCharge(circuit, status, next);
            if (!settled)
            {
                waves.Add(new SolverWave(next, ConductingBetween(circuit, volts, next)));
            }
            volts = next;
        }
        return new SwitchSolution(circuit, volts, status, Conducting(circuit, volts, volts), settled, waves, before);
    }

    /// <summary>Limit up to which an N channel passes voltages, or down to which a P channel does, in half steps.</summary>
    private static int Limit(Transistor device, int gate)
    {
        int threshold = device.Threshold == ThresholdClass.Low ? 1 : 3;
        return device.Type == ChannelType.N ? gate - threshold : gate + threshold;
    }

    internal static bool[] Conducting(TransistorCircuit circuit, sbyte[] gates, sbyte[] ends)
    {
        bool[] result = new bool[circuit.Devices.Count];
        foreach (Transistor device in circuit.Devices)
        {
            int limit = Limit(device, gates[device.Gate]);
            int a = ends[device.Drain];
            int b = ends[device.Source];
            result[device.Id] = device.Type == ChannelType.N ? Math.Min(a, b) < limit : Math.Max(a, b) > limit;
        }
        return result;
    }

    /// <summary>
    /// Brings nodes without a full supply connection to one voltage wherever a conducting channel joins them. The result
    /// is their average, in whole half steps towards 0 V. Every change moves voltages closer together, so this ends.
    /// </summary>
    /// <returns>True if anything changed.</returns>
    private static bool ShareCharge(TransistorCircuit circuit, NodeStatus[] status, sbyte[] volts)
    {
        bool changed = false;
        bool again = true;
        while (again)
        {
            again = false;
            bool[] on = Conducting(circuit, volts, volts);
            bool[] seen = new bool[volts.Length];
            for (int start = 0; start < volts.Length; start++)
            {
                if (!CanShare(start) || seen[start])
                {
                    continue;
                }
                seen[start] = true;
                List<int> group = [start];
                for (int i = 0; i < group.Count; i++)
                {
                    foreach (int id in circuit.ChannelsAt[group[i]])
                    {
                        Transistor device = circuit.Devices[id];
                        int other = device.Drain == group[i] ? device.Source : device.Drain;
                        if (on[id] && CanShare(other) && !seen[other])
                        {
                            seen[other] = true;
                            group.Add(other);
                        }
                    }
                }
                sbyte shared = (sbyte)(group.Sum((int n) => (int)volts[n]) / group.Count);
                if (group.Any((int n) => volts[n] != volts[start]))
                {
                    foreach (int node in group)
                    {
                        volts[node] = shared;
                    }
                    again = changed = true;
                }
            }
        }
        return changed;

        bool CanShare(int node)
        {
            return !circuit.IsSource(node) && status[node] is (NodeStatus.Floating or NodeStatus.Weak);
        }
    }

    /// <summary>
    /// Devices that carry charge at some moment while the channel ends move from one voltage to the next. A device that
    /// sits exactly at its cut-off counts, because it refills a joint that shares its charge with a neighbour.
    /// </summary>
    private static bool[] ConductingBetween(TransistorCircuit circuit, sbyte[] old, sbyte[] next)
    {
        bool[] result = new bool[circuit.Devices.Count];
        foreach (Transistor device in circuit.Devices)
        {
            int limit = Limit(device, old[device.Gate]);
            result[device.Id] = device.Type == ChannelType.N
                ? limit > -2 && Math.Min(Math.Min(old[device.Drain], old[device.Source]), Math.Min(next[device.Drain], next[device.Source])) <= limit
                : limit < 2 && Math.Max(Math.Max(old[device.Drain], old[device.Source]), Math.Max(next[device.Drain], next[device.Source])) >= limit;
        }
        return result;
    }

    /// <summary>Follows every rail and input through the channels. The result is a set of (voltage, kind) per node.</summary>
    private static ushort[] Spread(TransistorCircuit circuit, sbyte[] volts)
    {
        ushort[] arrivals = new ushort[circuit.Nodes.Count];
        Stack<(int Node, int Volts, int Kind)> pending = new Stack<(int Node, int Volts, int Kind)>();
        for (int node = 0; node < arrivals.Length; node++)
        {
            if (circuit.IsSource(node))
            {
                pending.Push((node, volts[node], Strong));
            }
        }
        while (pending.TryPop(out (int Node, int Volts, int Kind) from))
        {
            foreach (int id in circuit.ChannelsAt[from.Node])
            {
                Transistor device = circuit.Devices[id];
                int other = device.Drain == from.Node ? device.Source : device.Drain;
                if (circuit.IsSource(other))
                {
                    continue;
                }
                int limit = Limit(device, volts[device.Gate]);
                int value = from.Volts;
                int kind = from.Kind;
                if (device.Type == ChannelType.N ? value >= limit : value <= limit)
                {
                    if (device.Type == ChannelType.N ? limit <= -2 : limit >= 2)
                    {
                        continue;
                    }
                    int cut = device.Type == ChannelType.N ? UpTo : DownTo;
                    if (kind != Strong && kind != cut)
                    {
                        // What can only pull down cannot pull anything up on the far side, and the reverse.
                        continue;
                    }
                    value = limit;
                    kind = cut;
                }
                ushort bit = (ushort)(1 << ((kind * 5) + value + 2));
                if ((arrivals[other] & bit) == 0)
                {
                    arrivals[other] |= bit;
                    pending.Push((other, value, kind));
                }
            }
        }
        return arrivals;
    }

    private static NodeStatus Combine(ushort arrivals, sbyte held, out sbyte volts)
    {
        volts = held;
        if (arrivals == 0)
        {
            return NodeStatus.Floating;
        }
        int low = 3;
        int high = -3;
        int upTo = -3;
        int downTo = 3;
        for (int value = -2; value <= 2; value++)
        {
            if ((arrivals & (1 << (value + 2))) != 0)
            {
                low = Math.Min(low, value);
                high = value;
            }
            if ((arrivals & (1 << (5 + value + 2))) != 0)
            {
                upTo = value;
            }
            if ((arrivals & (1 << (10 + value + 2))) != 0)
            {
                downTo = Math.Min(downTo, value);
            }
        }
        if (high < -2)
        {
            volts = (sbyte)Math.Min(Math.Max((int)held, upTo), downTo);
            return NodeStatus.Weak;
        }
        if (low != high)
        {
            // Equal devices pulling both ways meet half way.
            volts = (sbyte)((low + high) / 2);
            return NodeStatus.Fighting;
        }
        volts = (sbyte)low;
        return upTo > low || downTo < low ? NodeStatus.Fighting : NodeStatus.Driven;
    }
}
