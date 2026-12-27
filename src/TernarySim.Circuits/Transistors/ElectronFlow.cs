namespace TernarySim.Circuits.Transistors;

/// <summary>One device that electrons cross, from the more negative end to the more positive one.</summary>
/// <param name="Device">The transistor.</param>
/// <param name="FromNode">Where the electrons come from.</param>
/// <param name="ToNode">Where they go.</param>
/// <param name="Order">0 for the first device on the way; parallel devices share a number.</param>
public sealed record FlowStep(int Device, int FromNode, int ToNode, int Order);

/// <summary>The charge that moves when one node changes its voltage.</summary>
/// <param name="Node">The node that changes.</param>
/// <param name="Wave">Gate delays since the inputs changed, starting at 0. Paths with the same number happen together.</param>
/// <param name="FromVolts">Voltage before.</param>
/// <param name="ToVolts">Voltage after.</param>
/// <param name="Steps">Devices crossed, in the order the electrons meet them.</param>
public sealed record FlowPath(int Node, int Wave, double FromVolts, double ToVolts, IReadOnlyList<FlowStep> Steps);

/// <summary>
/// Where electrons go while a cell moves from one state to the next. A node that rises gives electrons to a higher rail;
/// a node that falls is filled with electrons from a lower one. An input that feeds a transmission gate counts as a rail,
/// because the cell that drives it supplies the charge. Joints that are cut off from all supplies may still exchange charge
/// with each other; such a path ends at the other joint.
/// </summary>
public sealed class ElectronFlow
{
    private ElectronFlow(SwitchSolution after, IReadOnlyList<FlowPath> paths)
    {
        After = after;
        Paths = paths;
    }

    /// <summary>The settled state at the end.</summary>
    public SwitchSolution After { get; }

    /// <summary>In time order. A node appears twice when it glitches on the way to its final level.</summary>
    public IReadOnlyList<FlowPath> Paths { get; }

    public static ElectronFlow Between(SwitchSolution before, ReadOnlySpan<byte> inputs)
    {
        return Of(SwitchSolver.Solve(before.Circuit, inputs, before));
    }

    /// <summary>The flow that led to a state, starting from the state that was given to the solver as the previous one.</summary>
    public static ElectronFlow Of(SwitchSolution after)
    {
        TransistorCircuit circuit = after.Circuit;
        List<FlowPath> paths = new List<FlowPath>();
        sbyte[] old = after.Before;
        for (int wave = 0; wave < after.Waves.Count; wave++)
        {
            SolverWave now = after.Waves[wave];
            for (int node = 0; node < old.Length; node++)
            {
                if (!circuit.IsSource(node) && now.Volts[node] != old[node])
                {
                    paths.Add(new FlowPath(node, wave, old[node] * SwitchSolver.VoltsPerStep, now.Volts[node] * SwitchSolver.VoltsPerStep, Trace(circuit, now, node, old)));
                }
            }
            old = now.Volts;
        }
        return new ElectronFlow(after, paths);
    }

    /// <summary>All devices on conducting routes between the node and the supplies on the side it moves towards.</summary>
    private static IReadOnlyList<FlowStep> Trace(TransistorCircuit circuit, SolverWave now, int node, sbyte[] old)
    {
        bool rising = now.Volts[node] > old[node];
        bool fromSupply = true;
        Dictionary<int, (int Near, int Far, int Distance)> used = new Dictionary<int, (int Near, int Far, int Distance)>();
        List<(int Device, int Near, int Far)> route = new List<(int Device, int Near, int Far)>();
        HashSet<int> visited = [node];

        void Walk(int at)
        {
            foreach (int id in circuit.ChannelsAt[at])
            {
                if (!now.Conducting[id])
                {
                    continue;
                }
                Transistor device = circuit.Devices[id];
                int other = device.Drain == at ? device.Source : device.Drain;
                route.Add((id, at, other));
                bool isEnd = fromSupply == circuit.IsSource(other);
                if (isEnd)
                {
                    int level = fromSupply ? now.Volts[other] : old[other];
                    if (rising ? level > old[node] : level < old[node])
                    {
                        for (int i = 0; i < route.Count; i++)
                        {
                            if (!used.TryGetValue(route[i].Device, out (int Near, int Far, int Distance) known) || known.Distance > i)
                            {
                                used[route[i].Device] = (route[i].Near, route[i].Far, i);
                            }
                        }
                    }
                }
                if (!circuit.IsSource(other) && visited.Add(other))
                {
                    Walk(other);
                    visited.Remove(other);
                }
                route.RemoveAt(route.Count - 1);
            }
        }

        Walk(node);
        if (used.Count == 0)
        {
            fromSupply = false;
            Walk(node);
        }
        int last = used.Count == 0 ? 0 : used.Values.Max(((int Near, int Far, int Distance) u) => u.Distance);
        return used
            .Select((KeyValuePair<int, (int Near, int Far, int Distance)> u) => rising
                ? new FlowStep(u.Key, u.Value.Near, u.Value.Far, u.Value.Distance)
                : new FlowStep(u.Key, u.Value.Far, u.Value.Near, last - u.Value.Distance))
            .OrderBy((FlowStep s) => s.Order).ThenBy((FlowStep s) => s.Device)
            .ToArray();
    }
}
