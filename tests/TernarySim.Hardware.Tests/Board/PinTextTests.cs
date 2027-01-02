using System.Text;
using TernarySim.Circuits;
using TernarySim.Hardware.Chips;
using Xunit.Abstractions;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>Whoever points at a pin reads what it is for. So every pin of every chip has a text, and so have the large parts of the processor.</summary>
public sealed class PinTextTests
{
    private readonly ITestOutputHelper _output;

    public PinTextTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_pin_of_every_chip_and_connector_explains_itself(bool everyGate)
    {
        ModuleDef board = Board.Build(new CpuOptions(EveryGate: everyGate));
        CheckAll([board, .. board.Instances.Select((InstanceDef part) => part.Cell), .. PinsChip.Header.Value.Instances.Select((InstanceDef part) => part.Cell)]);
    }

    /// <summary>A text for a pin that is not there is a slip of the pen, or the pin has got another name.</summary>
    [Fact]
    public void No_text_is_left_without_its_pin()
    {
        Dictionary<string, CellDef> cells = new Dictionary<string, CellDef>();
        Stack<CellDef> pending = new Stack<CellDef>([Board.Build(new CpuOptions()), Board.Build(new CpuOptions(false, false, true))]);
        while (pending.TryPop(out CellDef? cell))
        {
            if (cells.TryAdd(cell.Name, cell) && cell is ModuleDef module)
            {
                foreach (InstanceDef part in module.Instances)
                {
                    pending.Push(part.Cell);
                }
            }
        }
        foreach ((string part, Dictionary<string, string> texts) in PinTexts.Parts)
        {
            CellDef cell = Assert.Contains(part, cells as IReadOnlyDictionary<string, CellDef>);
            Assert.All(texts.Keys, (string pin) => Assert.True(cell.HasPort(pin), $"{part} has no pin {pin}"));
        }
    }

    /// <summary>One or two short sentences, not an essay: they stand in a small box at the pointer.</summary>
    [Fact]
    public void The_texts_are_short_and_whole_sentences()
    {
        ModuleDef board = Board.Build(new CpuOptions());
        foreach (PortDef pin in board.Instances.SelectMany((InstanceDef part) => part.Cell.Ports).Where((PortDef p) => p.Doc.Length > 0))
        {
            Assert.InRange(pin.Doc.Length, 10, 240);
            Assert.EndsWith(".", pin.Doc);
        }
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, true, true)]
    public void Every_pin_of_the_large_parts_of_the_processor_explains_itself(bool fast, bool largeCache, bool largeGuard)
    {
        ModuleDef chip = T18.Build(new CpuOptions(fast, largeCache, LargeGuard: largeGuard));
        List<CellDef> cells = [];
        foreach (InstanceDef part in chip.Instances)
        {
            cells.Add(part.Cell);
            if (part.Name is "core" or "icache" or "dcache")
            {
                foreach (InstanceDef inner in ((ModuleDef)part.Cell).Instances)
                {
                    cells.Add(inner.Cell);
                    if (inner.Name == "execute")
                    {
                        cells.AddRange(((ModuleDef)inner.Cell).Instances.Select((InstanceDef i) => i.Cell));
                    }
                }
            }
        }
        CheckAll(cells);
    }

    private void CheckAll(IEnumerable<CellDef> cells)
    {
        StringBuilder missing = new StringBuilder();
        foreach (CellDef cell in cells.DistinctBy((CellDef c) => c.Name).Where((CellDef c) => c is not (ConstDef or GateDef or FlopDef or TriStateDef) && c is not ModuleDef { VectorOf: not null }))
        {
            string[] pins = [.. cell.Ports.Where((PortDef p) => string.IsNullOrWhiteSpace(p.Doc)).Select((PortDef p) => $"{p.Name}:{p.Width}{(p.Binary ? "b" : "")}{p.Direction}")];
            if (pins.Length > 0)
            {
                missing.AppendLine($"{cell.Name} [{cell.GetType().Name}]: {string.Join(' ', pins)}");
            }
        }
        _output.WriteLine(missing.ToString());
        Assert.True(missing.Length == 0, "Pins without a text:\n" + missing);
    }
}
