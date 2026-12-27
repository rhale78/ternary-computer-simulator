using TernarySim.Circuits;
using TernarySim.Core;

namespace TernarySim.Hardware.Tests.Cpu;

/// <summary>One cache alone, against the rules of docs/spec/05-circuits.md: which addresses it serves, which it keeps apart, what a store changes.</summary>
public sealed class CacheModuleTests
{
    private const int UpperMax = 7_174_453;

    /// <summary>Where a trit of the tag, the end of the entries or the end of what is cached changes.</summary>
    private static readonly int[] Places =
    [
        0, 1000, 364, 365, 1093, 1094, -364, -365, -1094, 797_161, -797_161, 1_594_323, 1_594_323 + 88_573, -1_594_323, 2_391_484, 2_391_485, -2_391_484, -2_391_485,
        4_782_969, 4_782_969 + 1093, 4_782_969 + 1_594_323, UpperMax, UpperMax - 3, UpperMax + 1, 3 * 4_782_969, -4_782_969, 27 * 4_782_969, T3.WordMax,
    ];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheDataCache_KeepsWhatTheSpecSays(bool large)
    {
        Design whole = Design.Elaborate(T18.Build(new CpuOptions(LargeCache: large)));
        Design design = Design.Elaborate((ModuleDef)whole.Find("dcache").Cell);
        CircuitSimulator cache = new CircuitSimulator(design, (InstanceNode node) => T18.CreateMacro(node)!);
        int places = large ? 2187 : 729;
        int last = large ? UpperMax - 3 : 2_391_481;
        Random random = new Random(5);
        Dictionary<int, int> memory = new Dictionary<int, int>();
        Dictionary<int, int> held = new Dictionary<int, int>();
        int hits = 0;
        int hitsAbove = 0;
        int Read(int address)
        {
            return memory.GetValueOrDefault(T3.Wrap18(address));
        }
        int Place(int address)
        {
            return ((address % places) + places) % places;
        }
        cache.Set("ENABLE", 1);
        cache.Set("CLEAR", 1);
        cache.Set("MEMORY", 1);
        cache.Step();
        cache.Set("CLEAR", -1);
        for (int turn = 0; turn < 6000; turn++)
        {
            int address = T3.Wrap18((long)Places[random.Next(Places.Length)] + random.Next(-4, 5));
            int size = random.Next(1, 3);
            bool stores = random.Next(4) == 0;
            int value = random.Next(-T3.WordMax, T3.WordMax + 1);
            bool served = address >= -2_391_484 && address <= last;
            bool here = served && Enumerable.Range(address, size).All((int a) => held.TryGetValue(Place(a), out int what) && what == a);
            string context = $"turn {turn}, {(stores ? "store" : "load")} of {size} at {address}";
            cache.Set("ADDRESS", address);
            cache.Set("SIZE", size == 2 ? 0 : -1);
            cache.Set("ACCESS", stores ? -1 : 1);
            cache.Set("STORE", value);
            cache.Set("BUS_DONE", -1);
            cache.Settle();
            Assert.True(cache.Get("HIT") == (here && !stores ? 1 : -1), context);
            Assert.True(cache.Get("MISS") == (served && !here && !stores ? 1 : -1), context);
            if (here && !stores)
            {
                hits++;
                hitsAbove += address > 2_391_484 ? 1 : 0;
                int expected = size == 2 ? T3.Join(Read(address), Read(address + 1)) : Read(address);
                Assert.True(cache.Read(design.Root.PortNets("DATA")[..(9 * size)]) == expected, context);
                cache.Step();
                continue;
            }
            cache.Set("BUS_DONE", 1);
            if (stores)
            {
                for (int i = 0; i < size; i++)
                {
                    int one = T3.Wrap18(address + (long)i);
                    if (TestMemory.IsWritable(one))
                    {
                        memory[one] = i == 0 ? T3.Lo(value) : T3.Hi(value);
                    }
                }
            }
            else
            {
                for (int i = 0; i < 3; i++)
                {
                    cache.Write(design.Root.PortNets("BUS_DATA")[(9 * i)..((9 * i) + 9)], Read(address + i));
                    if (served)
                    {
                        held[Place(address + i)] = address + i;
                    }
                }
            }
            cache.Step();
        }
        Assert.True(hits > 300, $"Only {hits} hits.");
        Assert.True(large == hitsAbove > 100, $"{hitsAbove} hits in the upper RAM.");
    }
}
