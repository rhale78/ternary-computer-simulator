using System.Text;
using System.Text.Json;
using TernarySim.Circuits.Transistors;

namespace TernarySim.Circuits.Export;

/// <summary>
/// The transistor drawing of one cell as JSON: the same placement the web page draws (<see cref="Schematic"/>), plus for a
/// gate the settled levels and the conducting devices for every input combination. Programs that make pictures read it.
/// </summary>
public static class TransistorDrawingJson
{
    public static string Write(CellDef cell)
    {
        Schematic drawing = Schematic.For(cell);
        TransistorCircuit circuit = drawing.Circuit;
        using MemoryStream stream = new MemoryStream();
        using (Utf8JsonWriter json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteString("cell", cell.Name);
            json.WriteNumber("width", drawing.Width);
            json.WriteNumber("height", drawing.Height);

            json.WriteStartArray("nodes");
            foreach (CircuitNode node in circuit.Nodes)
            {
                json.WriteStartObject();
                json.WriteNumber("id", node.Id);
                json.WriteString("name", node.Name);
                json.WriteString("kind", node.Kind == CircuitNodeKind.Rail ? "rail" : node.Kind == CircuitNodeKind.Input ? "input" : node.Kind == CircuitNodeKind.Output ? "output" : "internal");
                json.WriteEndObject();
            }
            json.WriteEndArray();

            json.WriteStartArray("devices");
            foreach (PlacedDevice placed in drawing.Devices)
            {
                Transistor device = circuit.Devices[placed.Device];
                json.WriteStartObject();
                json.WriteNumber("id", device.Id);
                json.WriteString("name", device.Name);
                json.WriteString("type", device.Type.ToString()[..1].ToLowerInvariant());
                json.WriteString("threshold", device.Threshold == ThresholdClass.High ? "high" : "low");
                json.WriteString("group", device.Group);
                json.WriteNumber("gate", device.Gate);
                json.WriteNumber("drain", device.Drain);
                json.WriteNumber("source", device.Source);
                json.WriteNumber("x", placed.Center.X);
                json.WriteNumber("y", placed.Center.Y);
                json.WriteBoolean("mirrored", placed.Facing == DeviceFacing.GateDown);
                json.WriteBoolean("rotated", placed.Facing != DeviceFacing.GateLeft);
                json.WriteEndObject();
            }
            json.WriteEndArray();

            json.WriteStartArray("wires");
            foreach (SchematicWire wire in drawing.Wires)
            {
                WritePath(json, wire.Node, wire.Points.Select((GridPoint p) => (p.X, p.Y)));
            }
            foreach (SchematicRail rail in drawing.Rails)
            {
                WritePath(json, rail.Node, [(rail.X1, rail.Y), (rail.X2, rail.Y)]);
            }
            json.WriteEndArray();

            json.WriteStartArray("dots");
            foreach (SchematicDot dot in drawing.Dots)
            {
                json.WriteStartObject();
                json.WriteNumber("node", dot.Node);
                json.WriteNumber("x", dot.At.X);
                json.WriteNumber("y", dot.At.Y);
                json.WriteEndObject();
            }
            json.WriteEndArray();

            json.WriteStartArray("pins");
            foreach (SchematicPin pin in drawing.Pins)
            {
                json.WriteStartObject();
                json.WriteNumber("node", pin.Node);
                json.WriteString("name", circuit.Nodes[pin.Node].Name);
                json.WriteNumber("x", pin.At.X);
                json.WriteNumber("y", pin.At.Y);
                json.WriteString("side", pin.IsInput ? "left" : "right");
                json.WriteEndObject();
            }
            json.WriteEndArray();

            json.WriteStartArray("labels");
            foreach (SchematicLabel label in drawing.Labels)
            {
                json.WriteStartObject();
                json.WriteString("text", label.Text);
                json.WriteNumber("x", label.At.X);
                json.WriteNumber("y", label.At.Y);
                json.WriteNumber("node", label.Node);
                json.WriteString("side", label.Side.ToString().ToLowerInvariant());
                json.WriteEndObject();
            }
            foreach (SchematicRail rail in drawing.Rails)
            {
                string text = rail.Node == TransistorCircuit.RailPlus ? "+5 V" : rail.Node == TransistorCircuit.RailMinus ? "-5 V" : "0 V";
                json.WriteStartObject();
                json.WriteString("text", text);
                json.WriteNumber("x", rail.X1 + 1);
                json.WriteNumber("y", rail.Y);
                json.WriteNumber("node", rail.Node);
                json.WriteString("side", rail.Node == TransistorCircuit.RailMinus ? "below" : "above");
                json.WriteEndObject();
            }
            json.WriteEndArray();

            json.WriteStartArray("blocks");
            foreach (SchematicBlock block in drawing.Blocks)
            {
                json.WriteStartObject();
                json.WriteString("text", block.Group);
                json.WriteNumber("x1", block.X1);
                json.WriteNumber("y1", block.Y1);
                json.WriteNumber("x2", block.X2);
                json.WriteNumber("y2", block.Y2);
                json.WriteEndObject();
            }
            json.WriteEndArray();

            json.WriteStartArray("states");
            if (cell is GateDef gate)
            {
                for (int index = 0; index < gate.Table.Length; index++)
                {
                    byte[] inputs = new byte[gate.InputNames.Count];
                    int rest = index;
                    for (int i = 0; i < inputs.Length; i++)
                    {
                        inputs[i] = (byte)(rest % 3);
                        rest /= 3;
                    }
                    SwitchSolution solution = SwitchSolver.Solve(circuit, inputs);
                    json.WriteStartObject();
                    json.WriteStartArray("inputs");
                    foreach (byte level in inputs)
                    {
                        json.WriteNumberValue(level - 1);
                    }
                    json.WriteEndArray();
                    json.WriteStartArray("levels");
                    for (int node = 0; node < circuit.Nodes.Count; node++)
                    {
                        json.WriteNumberValue(solution.LevelOf(node) - 1);
                    }
                    json.WriteEndArray();
                    json.WriteStartArray("on");
                    for (int device = 0; device < circuit.Devices.Count; device++)
                    {
                        if (solution.IsConducting(device))
                        {
                            json.WriteNumberValue(device);
                        }
                    }
                    json.WriteEndArray();
                    json.WriteEndObject();
                }
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WritePath(Utf8JsonWriter json, int node, IEnumerable<(int X, int Y)> points)
    {
        json.WriteStartObject();
        json.WriteNumber("node", node);
        json.WriteStartArray("points");
        foreach ((int x, int y) in points)
        {
            json.WriteNumberValue(x);
            json.WriteNumberValue(y);
        }
        json.WriteEndArray();
        json.WriteEndObject();
    }
}
