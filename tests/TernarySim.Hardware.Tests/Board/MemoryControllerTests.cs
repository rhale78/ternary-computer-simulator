using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

public sealed class MemoryControllerTests
{
    private static readonly int[] BorderAddresses =
    [
        0, 1, -1, 2, -2,
        MemorySystem.RamMax, MemorySystem.RamMax - 1, MemorySystem.RamMax - 2, MemorySystem.RamMax + 1,
        -MemorySystem.RamMax, -MemorySystem.RamMax - 1, -MemorySystem.RamMax - 2, -MemorySystem.RamMax - 3,
        MemorySystem.RomCentre, MemorySystem.RomCentre + MemorySystem.RomMax, MemorySystem.RomCentre + MemorySystem.RomMax - 1,
        MemorySystem.RomCentre - MemorySystem.RomMax, MemorySystem.RomCentre - MemorySystem.RomMax - 1, MemorySystem.RomCentre - MemorySystem.RomMax - 2,
        MemorySystem.VramCentre, MemorySystem.VramCentre + MemorySystem.VramMax, MemorySystem.VramCentre + MemorySystem.VramMax - 1,
        MemorySystem.VramCentre - MemorySystem.VramMax, MemorySystem.VramCentre - MemorySystem.VramMax - 1, MemorySystem.VramCentre - MemorySystem.VramMax - 2,
        T3.WordMax, T3.WordMax - 1, -T3.WordMax, 2391484, -2391484, 2391485, 4782969, -4782969,
        MemorySystem.UpperMin - 2, MemorySystem.UpperMax, MemorySystem.UpperMax - 1, MemorySystem.UpperMax + 1, MemorySystem.UpperCentre + (3 * MemorySystem.UpperSize),
    ];

    [Fact]
    public void Each_of_three_trytes_goes_to_its_own_bank_row_and_region()
    {
        CircuitSimulator circuit = new CircuitSimulator(Design.Elaborate(BankLocator.Module.Value));
        foreach (int address in Addresses(400))
        {
            circuit.Set("A", address);
            circuit.Settle();
            bool[] seen = new bool[3];
            for (int k = 0; k < 3; k++)
            {
                int wanted = T3.Wrap18((long)address + k);
                int bank = T3.GetTrit(wanted, 0) + 1;
                Assert.False(seen[bank]);
                seen[bank] = true;
                int row = circuit.Get("ROW" + bank);
                Assert.Equal(wanted, (3 * row) + bank - 1);
                Assert.Equal(k, Math.Max(0, Array.IndexOf(LaneOrder(address), bank)));
            }
        }
    }

    [Fact]
    public void Region_select_agrees_with_the_memory_map()
    {
        CircuitSimulator circuit = new CircuitSimulator(Design.Elaborate(RegionSelect.Module.Value));
        circuit.Set("ENABLE", 1);
        foreach (int address in Addresses(2000))
        {
            int row = (address - T3.GetTrit(address, 0)) / 3;
            circuit.Set("ROW", row);
            circuit.Settle();
            Assert.Equal(Math.Abs(address) <= MemorySystem.RamMax ? 1 : -1, circuit.Get("RAM"));
            Assert.Equal(Math.Abs(address - MemorySystem.RomCentre) <= MemorySystem.RomMax ? 1 : -1, circuit.Get("ROM"));
            Assert.Equal(Math.Abs(address - MemorySystem.VramCentre) <= MemorySystem.VramMax ? 1 : -1, circuit.Get("VIDEO"));
            Assert.Equal(address is >= MemorySystem.UpperMin and <= MemorySystem.UpperMax ? 1 : -1, circuit.Get("UPPER"));
        }
        circuit.Set("ENABLE", -1);
        circuit.Set("ROW", 0);
        circuit.Settle();
        Assert.Equal(-1, circuit.Get("RAM"));
        circuit.Set("ROW", MemorySystem.UpperCentre / 3);
        circuit.Settle();
        Assert.Equal(-1, circuit.Get("UPPER"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(8)]
    public void Ready_comes_after_one_cycle_plus_the_wait_states(int waits)
    {
        CircuitSimulator circuit = new CircuitSimulator(Design.Elaborate(WaitCounter.Module.Value));
        circuit.Set("WAITS", waits - 4);
        circuit.Set("RST", -1);
        circuit.Set("REQUEST", -1);
        circuit.Step();
        Assert.Equal(-1, circuit.Get("READY"));
        circuit.Set("REQUEST", 1);
        for (int transaction = 0; transaction < 3; transaction++)
        {
            for (int cycle = 0; cycle <= waits; cycle++)
            {
                circuit.Settle();
                Assert.Equal(cycle == waits ? 1 : -1, circuit.Get("READY"));
                circuit.Step();
            }
        }
        circuit.Set("REQUEST", -1);
        circuit.Settle();
        Assert.Equal(-1, circuit.Get("READY"));
    }

    [Fact]
    public void Lanes_and_banks_are_rotated_by_the_lowest_address_trit()
    {
        CircuitSimulator toBanks = new CircuitSimulator(Design.Elaborate(LaneRotator.ToBanks(9)));
        CircuitSimulator toLanes = new CircuitSimulator(Design.Elaborate(LaneRotator.ToLanes(9)));
        for (int lane = -1; lane <= 1; lane++)
        {
            toBanks.Set("LANE", lane);
            toLanes.Set("LANE", lane);
            for (int k = 0; k < 3; k++)
            {
                toBanks.Write(toBanks.Design.Root.PortNets("D").Slice(9 * k, 9), 100 + k);
            }
            toBanks.Settle();
            for (int k = 0; k < 3; k++)
            {
                int bank = (lane + 1 + k) % 3;
                Assert.Equal(100 + k, toBanks.Read(toBanks.Design.Root.PortNets("Q").Slice(9 * bank, 9)));
                toLanes.Write(toLanes.Design.Root.PortNets("D").Slice(9 * bank, 9), 200 + k);
            }
            toLanes.Settle();
            for (int k = 0; k < 3; k++)
            {
                Assert.Equal(200 + k, toLanes.Read(toLanes.Design.Root.PortNets("Q").Slice(9 * k, 9)));
            }
        }
    }

    private static int[] LaneOrder(int address)
    {
        int first = T3.GetTrit(address, 0) + 1;
        return [first, (first + 1) % 3, (first + 2) % 3];
    }

    private static IEnumerable<int> Addresses(int count)
    {
        foreach (int address in BorderAddresses)
        {
            yield return T3.Wrap18(address);
        }
        Random random = new Random(5);
        for (int i = 0; i < count; i++)
        {
            int max = (T3.Pow3(random.Next(1, T3.WordTrits + 1)) - 1) / 2;
            yield return random.Next(-max, max + 1);
        }
    }
}
