namespace TernarySim.Circuits.Transistors;

/// <summary>A point on the drawing grid. X grows to the right, Y downwards.</summary>
public readonly record struct GridPoint(int X, int Y);

public enum DeviceFacing
{
    /// <summary>Channel vertical, gate on the left.</summary>
    GateLeft,

    /// <summary>Channel horizontal, gate above.</summary>
    GateUp,

    /// <summary>Channel horizontal, gate below.</summary>
    GateDown,
}

/// <param name="Device">Index in <see cref="TransistorCircuit.Devices"/>.</param>
/// <param name="Center">Middle of the channel. The channel ends are two units away along it, the gate three units across.</param>
/// <param name="Facing">Orientation.</param>
/// <param name="Gate">Where the gate wire attaches.</param>
/// <param name="Drain">Where the drain attaches.</param>
/// <param name="Source">Where the source attaches.</param>
/// <param name="NameAt">Where the name goes: to the right of this point when the gate is on the left, otherwise centred on it.</param>
public sealed record PlacedDevice(int Device, GridPoint Center, DeviceFacing Facing, GridPoint Gate, GridPoint Drain, GridPoint Source, GridPoint NameAt);

/// <summary>A piece of wire between two junctions or pins. All segments are horizontal or vertical.</summary>
public sealed record SchematicWire(int Node, IReadOnlyList<GridPoint> Points);

/// <summary>A supply line. Lines of the same rail are one node, however many there are. The name goes at the left end.</summary>
public sealed record SchematicRail(int Node, int X1, int X2, int Y, bool NameBelow);

/// <summary>Marks wires that are joined. Wires that cross without a dot are not connected.</summary>
public sealed record SchematicDot(int Node, GridPoint At);

/// <summary>A pin of the cell, drawn at the left edge for inputs and the right edge for outputs.</summary>
public sealed record SchematicPin(int Node, GridPoint At, bool IsInput);

public enum LabelSide
{
    /// <summary>The text ends at the anchor.</summary>
    Left,

    /// <summary>The text starts at the anchor.</summary>
    Right,

    /// <summary>The text is centred above the anchor.</summary>
    Above,

    /// <summary>The text is centred below the anchor.</summary>
    Below,
}

/// <summary>A net name. All wires, labels and pins with the same name are connected.</summary>
public sealed record SchematicLabel(int Node, GridPoint At, LabelSide Side, string Text);

/// <summary>The area of devices that belong together, for captions and highlights.</summary>
public sealed record SchematicBlock(string Group, int X1, int Y1, int X2, int Y2);

/// <summary>A drawing of a cell on a grid: about ten pixels per unit look right.</summary>
public sealed record Schematic(
    TransistorCircuit Circuit,
    int Width,
    int Height,
    IReadOnlyList<PlacedDevice> Devices,
    IReadOnlyList<SchematicWire> Wires,
    IReadOnlyList<SchematicRail> Rails,
    IReadOnlyList<SchematicDot> Dots,
    IReadOnlyList<SchematicPin> Pins,
    IReadOnlyList<SchematicLabel> Labels,
    IReadOnlyList<SchematicBlock> Blocks)
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Schematic> Cache = new();

    /// <summary>The drawing of a cell. Built on first use.</summary>
    public static Schematic For(CellDef cell)
    {
        return Cache.GetOrAdd(cell.Name, (string _) => Place(TransistorLibrary.For(cell)));
    }

    /// <summary>Draws with as many real wires as possible while the drawing as a whole stays easy to follow.</summary>
    public static Schematic Place(TransistorCircuit circuit)
    {
        int acceptable = Math.Max(5, circuit.Devices.Count / 4);
        for (int maxCrossings = 3; ; maxCrossings--)
        {
            Schematic drawing = new SchematicPlacer(circuit, maxCrossings).Run();
            if (maxCrossings == 0 || drawing.CountCrossings() <= acceptable)
            {
                return drawing;
            }
        }
    }

    /// <summary>Points where two wires cross without being connected.</summary>
    public int CountCrossings()
    {
        HashSet<GridPoint> inside = new HashSet<GridPoint>();
        int crossings = 0;
        foreach (SchematicWire wire in Wires)
        {
            for (int i = 1; i < wire.Points.Count; i++)
            {
                GridPoint at = wire.Points[i - 1];
                while (at != wire.Points[i])
                {
                    at = new GridPoint(at.X + Math.Sign(wire.Points[i].X - at.X), at.Y + Math.Sign(wire.Points[i].Y - at.Y));
                    bool isEnd = i == wire.Points.Count - 1 && at == wire.Points[i];
                    crossings += !isEnd && !inside.Add(at) ? 1 : 0;
                }
            }
        }
        return crossings;
    }

    /// <summary>Width of a label in grid units at the intended text size.</summary>
    public static int TextWidth(string text)
    {
        return (int)Math.Ceiling((text.Length * 0.62) + 0.4);
    }
}
