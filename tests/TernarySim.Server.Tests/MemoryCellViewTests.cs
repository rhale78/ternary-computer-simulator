using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Hardware;
using TernarySim.Server.Circuits;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>The memory cell can be opened on the page like a gate, and shows the trit that its pin KEPT tells.</summary>
public sealed class MemoryCellViewTests
{
    private readonly TransistorSource _source = new TransistorSource();

    [Fact]
    public void ItIsInEveryCatalogWithItsDrawing()
    {
        CellCatalog catalog = new CellCatalog(Board.Elaborate(new CpuOptions()), _source.CountOf);
        CellDto cell = catalog.Describe("MEMCELL")!;
        Assert.Equal(("macro", 22), (cell.Kind, cell.Totals.Transistors));
        TransistorDto drawing = _source.Describe(catalog.TryGet("MEMCELL")!)!;
        Assert.Equal(22, drawing.Devices.Length);
        Assert.Empty(drawing.States);
        Assert.Equal(["BIT", "D", "NOT_OPEN", "NOT_STORE", "OPEN", "STORE"], drawing.Pins.Select((TransistorPin p) => p.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TheTritInTheLoopIsTheOneThatThePinTells()
    {
        TransistorCircuit circuit = TransistorLibrary.For(MemoryCell.Def);
        IFetProbe probe = _source.CreateProbe(MemoryCell.Def)!;
        int loop = circuit.Node(MemoryCell.Kept).Id;
        foreach (byte kept in new[] { Level.Minus, Level.Zero, Level.Plus })
        {
            foreach (byte data in new[] { Level.Minus, Level.Zero, Level.Plus })
            {
                byte[] payload = new byte[probe.PayloadLength];
                probe.Fill([data, Level.Minus, Level.Plus, Level.Minus, Level.Plus, kept, Level.Floating], 0, payload);
                Assert.Equal((kept, Level.Floating), (payload[loop], payload[circuit.Output]));
                probe.Fill([data, Level.Minus, Level.Plus, Level.Plus, Level.Minus, kept, kept], 0, payload);
                Assert.Equal((kept, kept), (payload[loop], payload[circuit.Output]));
                // The loop is open and takes the new trit; the array has it after the clock edge.
                probe.Fill([data, Level.Plus, Level.Minus, Level.Minus, Level.Plus, kept, Level.Floating], 0, payload);
                Assert.Equal(data, payload[loop]);
            }
        }
    }
}
