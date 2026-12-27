using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The memory chips of a board with every gate: one wire of each predecoder, and a cell that shows what is addressed.</summary>
public sealed class MemoryGatesTests
{
    [Fact]
    public void TheCellOnShowIsTheOneThatIsAddressed()
    {
        Lockstep run = new Lockstep("cells", Lockstep.Image(DeviceProgram.Create(4, 25)), Computer.AllFeatures, 2, new CpuOptions(EveryGate: true));
        Design design = run.Engine.Design;
        (string Path, int Centre, int Trit)[] chips =
        [
            ("u4", 0, -1), ("u5", 0, 0), ("u6", 0, 1), ("u20", MemorySystem.UpperCentre, -1), ("u22", MemorySystem.UpperCentre, 1),
            ("u8/memory/bank_minus", MemorySystem.VramCentre, -1), ("u8/memory/bank_plus", MemorySystem.VramCentre, 1),
        ];
        int Read(string chip, string port)
        {
            return run.Engine.Simulator.Read(design.Find(chip).PortNets(port));
        }
        int writes = 0;
        int reads = 0;
        HashSet<int> trits = new HashSet<int>();
        for (int i = 0; i < 3000 && !run.IsDone; i++)
        {
            run.Cycle();
            foreach ((string path, int centre, int trit) in chips)
            {
                string cell = path + "/one_cell";
                int kept = T3.GetTrit(run.Computer.Memory.ReadTryte(centre + (3 * Read(path, "ROW")) + trit), 0);
                Assert.True(kept == Read(cell, "KEPT"), $"cycle {i}, {path}");
                bool isRead = Read(path, "SELECT") > 0 && Read(path, "READ") > 0;
                bool isWritten = Read(path, "SELECT") > 0 && Read(path, "WRITE") > 0;
                Assert.Equal((isRead ? 1 : -1, isRead ? -1 : 1), (Read(cell, "OPEN"), Read(cell, "NOT_OPEN")));
                Assert.Equal((isWritten ? 1 : -1, isWritten ? -1 : 1), (Read(cell, "STORE"), Read(cell, "NOT_STORE")));
                Assert.True(!isWritten || Read(cell, "D") == T3.GetTrit(Read(path, "D"), 0));
                reads += isRead ? 1 : 0;
                writes += isWritten ? 1 : 0;
                trits.Add(isRead || isWritten ? kept : 0);
            }
        }
        Assert.True(reads > 100 && writes > 20 && trits.Count == 3, $"{reads} reads, {writes} writes, {trits.Count} trits");
    }

    [Theory]
    [InlineData("u4", 12)]
    [InlineData("u20", 13)]
    [InlineData("u7/bank_zero", 8)]
    public void OneWireOfEachPredecoderIsPlus(string chip, int trits)
    {
        Design design = Design.Elaborate((ModuleDef)Board.Elaborate(new CpuOptions(EveryGate: true)).Find(chip + "/select").Cell);
        CircuitSimulator select = new CircuitSimulator(design);
        Random random = new Random(1);
        for (int i = 0; i < 500; i++)
        {
            int row = random.Next(-T3.Pow3(trits) / 2, (T3.Pow3(trits) / 2) + 1);
            select.Set("ROW", row);
            select.Settle();
            int offset = 0;
            foreach (PortDef port in design.Top.Ports.Where((PortDef p) => p.Direction == PortDirection.Out))
            {
                int[] nets = design.Root.PortNets(port.Name).ToArray();
                int plus = Enumerable.Range(0, nets.Length).Single((int w) => select.Read(nets.AsSpan(w, 1)) > 0);
                int width = nets.Length == 3 ? 1 : 2;
                Assert.Equal(T3.FromTrits(Enumerable.Range(0, width).Select((int t) => (sbyte)T3.GetTrit(row, offset + t)).ToArray()) + (nets.Length / 2), plus);
                offset += width;
            }
            Assert.Equal(trits, offset);
        }
    }

    [Fact]
    public void TheCellCountsAsItsTransistors()
    {
        InstanceNode cell = Board.Elaborate(new CpuOptions(EveryGate: true)).Find("u4/one_cell");
        Assert.Equal(TransistorLibrary.For(MemoryCell.Def).Devices.Count, TransistorTotals.Under(cell).Devices);
    }
}
