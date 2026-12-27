using TernarySim.Circuits.Transistors;

namespace TernarySim.Circuits.Tests.Transistors;

public sealed class SchematicTests
{
    public static TheoryData<string> CellNames => new TheoryData<string>(AllCells().Select((CellDef c) => c.Name));

    [Theory]
    [MemberData(nameof(CellNames))]
    public void Devices_DoNotOverlap_AndEverythingFitsOnTheSheet(string name)
    {
        Schematic drawing = Schematic.For(Cell(name));
        Assert.Equal(drawing.Circuit.Devices.Count, drawing.Devices.Count);
        HashSet<GridPoint> taken = new HashSet<GridPoint>();
        foreach (PlacedDevice device in drawing.Devices)
        {
            foreach (GridPoint point in SchematicPlacer.BodyOf(device.Facing, device.Center))
            {
                Assert.True(taken.Add(point), $"{name}: {drawing.Circuit.Devices[device.Device].Name} overlaps another device at {point}");
            }
        }
        foreach (SchematicLabel label in drawing.Labels)
        {
            foreach (GridPoint point in AreaOf(label))
            {
                Assert.True(taken.Add(point), $"{name}: label {label.Text} at {label.At} covers something at {point}");
            }
        }
        IEnumerable<GridPoint> wirePoints = drawing.Wires.SelectMany((SchematicWire w) => PointsAlong(w.Points)).Concat(drawing.Rails.SelectMany(PointsOf));
        foreach (GridPoint point in wirePoints)
        {
            Assert.False(taken.Contains(point), $"{name}: a wire runs through a device or label at {point}");
        }
        Assert.All(taken.Concat(wirePoints), (GridPoint p) => Assert.True(p.X >= 0 && p.Y >= 0 && p.X <= drawing.Width && p.Y <= drawing.Height));
    }

    /// <summary>Reads the netlist back from the drawing alone and compares it with the circuit.</summary>
    [Theory]
    [MemberData(nameof(CellNames))]
    public void TheDrawing_ConnectsExactlyTheRightPins(string name)
    {
        Schematic drawing = Schematic.For(Cell(name));
        TransistorCircuit circuit = drawing.Circuit;
        Dictionary<object, object> parent = new Dictionary<object, object>();
        object Root(object item)
        {
            parent.TryAdd(item, item);
            while (!parent[item].Equals(item))
            {
                item = parent[item];
            }
            return item;
        }

        void Join(object a, object b)
        {
            parent[Root(a)] = Root(b);
        }

        HashSet<GridPoint> dots = drawing.Dots.Select((SchematicDot d) => d.At).ToHashSet();
        Dictionary<GridPoint, List<int>> passing = new Dictionary<GridPoint, List<int>>();
        for (int w = 0; w < drawing.Wires.Count; w++)
        {
            IReadOnlyList<GridPoint> points = drawing.Wires[w].Points;
            string wire = "wire" + w;
            Join(wire, points[0]);
            Join(wire, points[^1]);
            GridPoint[] all = PointsAlong(points).ToArray();
            for (int i = 1; i < all.Length - 1; i++)
            {
                if (!passing.TryGetValue(all[i], out List<int>? list))
                {
                    passing[all[i]] = list = new List<int>();
                }
                list.Add(w);
            }
        }
        HashSet<GridPoint> ends = drawing.Wires.SelectMany((SchematicWire w) => new[] { w.Points[0], w.Points[^1] }).ToHashSet();
        foreach ((GridPoint at, List<int> through) in passing)
        {
            Assert.False(ends.Contains(at) || dots.Contains(at), $"{name}: a wire passes the junction at {at} without ending there");
            Assert.True(through.Count <= 2, $"{name}: {through.Count} wires at {at}");
        }
        foreach (SchematicRail rail in drawing.Rails)
        {
            foreach (GridPoint point in PointsOf(rail))
            {
                Assert.False(passing.ContainsKey(point), $"{name}: a wire crosses a rail at {point}");
                if (parent.ContainsKey(point) || drawing.Devices.Any((PlacedDevice d) => d.Drain == point || d.Source == point))
                {
                    Join(point, "rail" + rail.Node);
                }
            }
        }
        foreach (SchematicLabel label in drawing.Labels)
        {
            Join(label.At, "name" + label.Text);
        }
        foreach (SchematicPin pin in drawing.Pins)
        {
            Join(pin.At, "name" + circuit.Nodes[pin.Node].Name);
        }

        Dictionary<object, int> nodeOf = new Dictionary<object, int>();
        Dictionary<int, object> groupOf = new Dictionary<int, object>();
        void Expect(GridPoint at, int node, string what)
        {
            object group = Root(at);
            Assert.True(nodeOf.TryAdd(group, node) || nodeOf[group] == node, $"{name}: {what} is wired to {circuit.Nodes[nodeOf[group]].Name}, not {circuit.Nodes[node].Name}");
            Assert.True(groupOf.TryAdd(node, group) || groupOf[node].Equals(group), $"{name}: {what} is not connected to the rest of {circuit.Nodes[node].Name}");
        }

        for (int rail = 0; rail < 3; rail++)
        {
            nodeOf[Root("rail" + rail)] = rail;
        }
        foreach (PlacedDevice placed in drawing.Devices)
        {
            Transistor device = circuit.Devices[placed.Device];
            Expect(placed.Gate, device.Gate, device.Name + " gate");
            Expect(placed.Drain, device.Drain, device.Name + " drain");
            Expect(placed.Source, device.Source, device.Name + " source");
        }
        foreach (SchematicPin pin in drawing.Pins)
        {
            Expect(pin.At, pin.Node, "pin");
        }
        Assert.Equal(circuit.Inputs.Count + 1, drawing.Pins.Count);
    }

    [Theory]
    [MemberData(nameof(CellNames))]
    public void Junctions_HaveDots_AndCrossingsAreFew(string name)
    {
        Schematic drawing = Schematic.For(Cell(name));
        Dictionary<GridPoint, int> meeting = new Dictionary<GridPoint, int>();
        foreach (SchematicWire wire in drawing.Wires)
        {
            meeting[wire.Points[0]] = meeting.GetValueOrDefault(wire.Points[0]) + 1;
            meeting[wire.Points[^1]] = meeting.GetValueOrDefault(wire.Points[^1]) + 1;
        }
        HashSet<GridPoint> dots = drawing.Dots.Select((SchematicDot d) => d.At).ToHashSet();
        HashSet<GridPoint> rails = drawing.Rails.SelectMany(PointsOf).ToHashSet();
        foreach ((GridPoint at, int count) in meeting.Where((KeyValuePair<GridPoint, int> m) => m.Value >= 3 && !rails.Contains(m.Key)))
        {
            Assert.True(dots.Contains(at), $"{name}: {count} wires meet at {at} without a dot");
        }
        Assert.InRange(Crossings(drawing), 0, Math.Max(5, drawing.Devices.Count / 4));
        Assert.Equal(Crossings(drawing), drawing.CountCrossings());
    }

    [Theory]
    [MemberData(nameof(CellNames))]
    public void ThePlusRailIsOnTop_InputsLeft_OutputRight(string name)
    {
        Schematic drawing = Schematic.For(Cell(name));
        foreach (SchematicRail plus in drawing.Rails.Where((SchematicRail r) => r.Node == TransistorCircuit.RailPlus && r.X2 - r.X1 > 2))
        {
            Assert.Contains(drawing.Rails, (SchematicRail r) => r.Node == TransistorCircuit.RailMinus && r.X1 == plus.X1 && r.X2 == plus.X2 && r.Y > plus.Y);
        }
        int left = drawing.Devices.Min((PlacedDevice d) => d.Gate.X);
        int right = drawing.Devices.Max((PlacedDevice d) => d.Center.X);
        Assert.All(drawing.Pins, (SchematicPin p) => Assert.True(p.IsInput ? p.At.X < left : p.At.X > right));
        Assert.All(drawing.Wires, (SchematicWire w) => Assert.All(w.Points.Zip(w.Points.Skip(1)), ((GridPoint First, GridPoint Second) s) => Assert.True(s.First.X == s.Second.X ^ s.First.Y == s.Second.Y)));
    }

    internal static int Crossings(Schematic drawing)
    {
        return drawing.Wires.SelectMany((SchematicWire w) => PointsAlong(w.Points).Skip(1).SkipLast(1)).GroupBy((GridPoint p) => p).Count((IGrouping<GridPoint, GridPoint> g) => g.Count() > 1);
    }

    internal static IEnumerable<CellDef> AllCells()
    {
        List<CellDef> cells = [.. Gates.All, Gates.TriState, MemoryCell.Def];
        foreach (bool enable in new[] { false, true })
        {
            foreach (int? reset in new int?[] { null, -1, 0, 1 })
            {
                cells.Add(Flops.Get(enable, reset));
            }
        }
        return cells;
    }

    private static CellDef Cell(string name)
    {
        return AllCells().First((CellDef c) => c.Name == name);
    }

    private static IEnumerable<GridPoint> PointsOf(SchematicRail rail)
    {
        return Enumerable.Range(rail.X1, rail.X2 - rail.X1 + 1).Select((int x) => new GridPoint(x, rail.Y));
    }

    private static IEnumerable<GridPoint> AreaOf(SchematicLabel label)
    {
        int width = Schematic.TextWidth(label.Text);
        return label.Side switch
        {
            LabelSide.Left => Enumerable.Range(1, width).Select((int i) => new GridPoint(label.At.X - i, label.At.Y)),
            LabelSide.Right => Enumerable.Range(1, width).Select((int i) => new GridPoint(label.At.X + i, label.At.Y)),
            LabelSide.Above => Enumerable.Range(0, width + 1).Select((int i) => new GridPoint(label.At.X - (width / 2) + i, label.At.Y - 1)),
            _ => Enumerable.Range(0, width + 1).Select((int i) => new GridPoint(label.At.X - (width / 2) + i, label.At.Y + 1)),
        };
    }

    private static IEnumerable<GridPoint> PointsAlong(IReadOnlyList<GridPoint> points)
    {
        yield return points[0];
        for (int i = 1; i < points.Count; i++)
        {
            GridPoint at = points[i - 1];
            while (at != points[i])
            {
                at = new GridPoint(at.X + Math.Sign(points[i].X - at.X), at.Y + Math.Sign(points[i].Y - at.Y));
                yield return at;
            }
        }
    }
}
