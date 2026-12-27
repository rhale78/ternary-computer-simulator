namespace TernarySim.Circuits.Transistors;

/// <param name="Cell">Name of the cell.</param>
/// <param name="Instances">How often it is placed.</param>
/// <param name="DevicesEach">Transistors in one of them.</param>
public sealed record CellTransistors(string Cell, int Instances, int DevicesEach)
{
    public int Devices => Instances * DevicesEach;
}

/// <summary>How many transistors a part of a design contains. Macros and passive parts are not counted.</summary>
/// <param name="Cells">One entry per kind of cell, largest share first.</param>
public sealed record TransistorTotals(IReadOnlyList<CellTransistors> Cells)
{
    public int Devices { get; } = Cells.Sum((CellTransistors c) => c.Devices);

    /// <summary>Counts everything at and below an instance. Use <see cref="Design.Root"/> for the whole design.</summary>
    public static TransistorTotals Under(InstanceNode node)
    {
        Dictionary<string, (int Instances, int Each)> counts = new Dictionary<string, (int Instances, int Each)>();
        Stack<InstanceNode> pending = new Stack<InstanceNode>([node]);
        while (pending.TryPop(out InstanceNode? next))
        {
            if (TransistorLibrary.TryFor(next.Cell, out TransistorCircuit? circuit))
            {
                counts[next.Cell.Name] = (counts.GetValueOrDefault(next.Cell.Name).Instances + 1, circuit.Devices.Count);
            }
            foreach (InstanceNode child in next.Children)
            {
                pending.Push(child);
            }
        }
        return new TransistorTotals(counts
            .Select((KeyValuePair<string, (int Instances, int Each)> c) => new CellTransistors(c.Key, c.Value.Instances, c.Value.Each))
            .OrderByDescending((CellTransistors c) => c.Devices).ThenBy((CellTransistors c) => c.Cell, StringComparer.Ordinal)
            .ToArray());
    }
}
