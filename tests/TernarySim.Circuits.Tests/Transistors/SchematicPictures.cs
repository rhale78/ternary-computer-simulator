using System.Text;
using TernarySim.Circuits.Transistors;

namespace TernarySim.Circuits.Tests.Transistors;

/// <summary>Writes every schematic as SVG to artifacts/schematics, for looking at them.</summary>
public sealed class SchematicPictures
{
    private const int Unit = 10;

    [Fact]
    public void EveryCell_IsWrittenAsAnSvgFile()
    {
        DirectoryInfo? folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "TernarySim.slnx")))
        {
            folder = folder.Parent;
        }
        Assert.NotNull(folder);
        string target = Path.Combine(folder.FullName, "artifacts", "schematics");
        Directory.CreateDirectory(target);
        foreach (CellDef cell in SchematicTests.AllCells())
        {
            File.WriteAllText(Path.Combine(target, cell.Name + ".svg"), Draw(Schematic.For(cell)));
        }
    }

    private static string Draw(Schematic drawing)
    {
        StringBuilder svg = new StringBuilder();
        string[] colors = ["#1565c0", "#546e7a", "#c62828"];
        svg.Append($"<svg xmlns='http://www.w3.org/2000/svg' width='{drawing.Width * Unit}' height='{drawing.Height * Unit}' font-family='Consolas,monospace' font-size='10'><rect width='100%' height='100%' fill='white'/>");
        foreach (SchematicBlock block in drawing.Blocks)
        {
            svg.Append($"<rect x='{(block.X1 * Unit) - 3}' y='{(block.Y1 * Unit) - 3}' width='{((block.X2 - block.X1) * Unit) + 6}' height='{((block.Y2 - block.Y1) * Unit) + 6}' fill='#eef3f8' rx='4'/>");
        }
        foreach (SchematicWire wire in drawing.Wires)
        {
            string color = wire.Node < 3 ? colors[wire.Node] : "#222";
            svg.Append($"<polyline fill='none' stroke='{color}' stroke-width='1.3' points='{string.Join(" ", wire.Points.Select((GridPoint p) => $"{p.X * Unit},{p.Y * Unit}"))}'/>");
        }
        foreach (SchematicRail rail in drawing.Rails)
        {
            svg.Append($"<line x1='{rail.X1 * Unit}' x2='{rail.X2 * Unit}' y1='{rail.Y * Unit}' y2='{rail.Y * Unit}' stroke='{colors[rail.Node]}' stroke-width='3'/>");
            svg.Append($"<text x='{rail.X1 * Unit}' y='{(rail.Y * Unit) + (rail.NameBelow ? 13 : -5)}' fill='{colors[rail.Node]}'>{drawing.Circuit.Nodes[rail.Node].Name}</text>");
        }
        foreach (SchematicDot dot in drawing.Dots)
        {
            svg.Append($"<circle cx='{dot.At.X * Unit}' cy='{dot.At.Y * Unit}' r='3' fill='#222'/>");
        }
        foreach (PlacedDevice placed in drawing.Devices)
        {
            Transistor device = drawing.Circuit.Devices[placed.Device];
            int angle = placed.Facing switch { DeviceFacing.GateLeft => 0, DeviceFacing.GateUp => 90, _ => -90 };
            string color = device.Type == ChannelType.P ? "#c62828" : "#1565c0";
            bool p = device.Type == ChannelType.P;
            svg.Append($"<g transform='translate({placed.Center.X * Unit},{placed.Center.Y * Unit}) rotate({angle})' stroke='{color}' stroke-width='1.6' fill='none'>");
            svg.Append("<path d='M0,-20 V-8 H-10 M0,20 V8 H-10 M-10,-12 V12'/>");
            svg.Append(device.Threshold == ThresholdClass.High ? "<path d='M-12,-12 V12' stroke-width='3'/>" : "");
            svg.Append(p ? "<path d='M-15,-10 V10 M-30,0 H-21'/><circle cx='-18' cy='0' r='3'/>" : "<path d='M-15,-10 V10 M-30,0 H-15'/>");
            svg.Append("</g>");
            bool side = placed.Facing == DeviceFacing.GateLeft;
            svg.Append($"<text x='{(placed.NameAt.X * Unit) + (side ? 4 : 0)}' y='{(placed.NameAt.Y * Unit) + 4}' text-anchor='{(side ? "start" : "middle")}' fill='{color}'>{device.Name}</text>");
        }
        foreach (SchematicLabel label in drawing.Labels)
        {
            (int dx, int dy, string anchor) = label.Side switch
            {
                LabelSide.Left => (-3, 3, "end"),
                LabelSide.Right => (3, 3, "start"),
                LabelSide.Above => (0, -4, "middle"),
                _ => (0, 12, "middle"),
            };
            svg.Append($"<text x='{(label.At.X * Unit) + dx}' y='{(label.At.Y * Unit) + dy}' text-anchor='{anchor}' fill='#2e7d32'>{label.Text}</text>");
        }
        foreach (SchematicPin pin in drawing.Pins)
        {
            svg.Append($"<circle cx='{pin.At.X * Unit}' cy='{pin.At.Y * Unit}' r='4' fill='white' stroke='#222' stroke-width='1.5'/>");
            svg.Append($"<text font-weight='bold' font-size='12' x='{(pin.At.X * Unit) + (pin.IsInput ? -8 : 8)}' y='{(pin.At.Y * Unit) + 4}' text-anchor='{(pin.IsInput ? "end" : "start")}'>{drawing.Circuit.Nodes[pin.Node].Name}</text>");
        }
        return svg.Append("</svg>").ToString();
    }
}
