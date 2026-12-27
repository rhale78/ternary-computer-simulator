using TernarySim.Circuits.Transistors;

namespace TernarySim.Circuits.Tests.Transistors;

/// <summary>
/// A second opinion on a settled state, written from section 1 of 05-circuits.md and not from the solver: threshold
/// rules in volts, and rail levels that only travel through channels able to pass them completely.
/// </summary>
internal static class SpecRules
{
    public static void Check(SwitchSolution state, string where)
    {
        TransistorCircuit circuit = state.Circuit;
        HashSet<double>[] reached = circuit.Nodes.Select((CircuitNode _) => new HashSet<double>()).ToArray();
        Queue<(int Node, double Volts)> pending = new Queue<(int Node, double Volts)>();
        foreach (CircuitNode node in circuit.Nodes.Where(IsSource))
        {
            pending.Enqueue((node.Id, state.VoltsOf(node.Id)));
        }
        while (pending.TryDequeue(out (int Node, double Volts) from))
        {
            foreach (Transistor device in circuit.Devices.Where((Transistor d) => d.Drain == from.Node || d.Source == from.Node))
            {
                int other = device.Drain == from.Node ? device.Source : device.Drain;
                if (!IsSource(circuit.Nodes[other]) && IsOn(device, state.VoltsOf(device.Gate), from.Volts, from.Volts) && reached[other].Add(from.Volts))
                {
                    pending.Enqueue((other, from.Volts));
                }
            }
        }
        foreach (Transistor device in circuit.Devices)
        {
            double drain = state.VoltsOf(device.Drain);
            double source = state.VoltsOf(device.Source);
            bool on = IsOn(device, state.VoltsOf(device.Gate), drain, source);
            Assert.True(on == state.IsConducting(device.Id), $"{where}: {device.Name} should be {(on ? "on" : "off")}");
            Assert.True(!on || drain == source, $"{where}: current flows through {device.Name}, {drain} V to {source} V");
        }
        foreach (CircuitNode node in circuit.Nodes.Where((CircuitNode n) => n.Kind is CircuitNodeKind.Signal or CircuitNodeKind.Output))
        {
            if (circuit.IsTriState && node.Kind == CircuitNodeKind.Output && reached[node.Id].Count == 0)
            {
                continue;
            }
            Assert.True(reached[node.Id].Count == 1, $"{where}: {node.Name} is reached by {reached[node.Id].Count} levels");
            Assert.Equal(reached[node.Id].Single(), state.VoltsOf(node.Id));
        }
    }

    private static bool IsOn(Transistor device, double gate, double a, double b)
    {
        double threshold = device.Threshold == ThresholdClass.Low ? 2.5 : 7.5;
        return device.Type == ChannelType.N ? gate - Math.Min(a, b) > threshold : Math.Max(a, b) - gate > threshold;
    }

    private static bool IsSource(CircuitNode node)
    {
        return node.Kind is CircuitNodeKind.Rail or CircuitNodeKind.Input;
    }
}
