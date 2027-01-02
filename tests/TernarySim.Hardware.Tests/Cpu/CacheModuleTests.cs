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

    /// <summary>The bus listener and a cache: what another chip writes leaves, everything else stays, and no load ever sees an old tryte.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhatAnotherChipWrites_LeavesTheCache(bool large)
    {
        Design whole = Design.Elaborate(T18.Build(new CpuOptions(LargeCache: large)));
        ModuleBuilder b = new ModuleBuilder("ListenerAndCache");
        b.ShareClock();
        ModuleInstance listener = b.Add(whole.Find("listener").Cell, "listener",
            ("DROP", b.Input("DROP", 1, NetRole.Control, true)), ("A", b.Input("A", 18, NetRole.Address)), ("SIZE", b.Input("SIZE", 1, NetRole.Control)));
        ModuleInstance made = b.Add(whole.Find("icache").Cell, "icache",
        [
            ("ENABLE", b.Const(1, 1)), ("READ", b.Input("READ", 1, NetRole.Control, true)), ("ADDRESS", b.Input("ADDRESS", 18, NetRole.Address)), ("CLEAR", b.Input("CLEAR", 1, NetRole.Control, true)),
            ("BUS_DONE", b.Input("BUS_DONE", 1, NetRole.Control, true)), ("BUS_DATA", b.Input("BUS_DATA", 27)),
            .. Enumerable.Range(0, 3).SelectMany((int i) => new (string, Sig)[] { ("LOOK_INDEX" + i, listener["INDEX" + i]), ("LOOK_TAG" + i, listener["TAG" + i]), ("DROP" + i, listener["DROP" + i]) }),
        ]);
        b.Output("HIT", made["HIT"], NetRole.Control, true);
        CircuitSimulator cache = new CircuitSimulator(Design.Elaborate(b.Build()), (InstanceNode node) => T18.CreateMacro(node)!);
        int places = large ? 2187 : 729;
        int last = large ? UpperMax - 3 : 2_391_481;
        Random random = new Random(6);
        Dictionary<int, int> held = new Dictionary<int, int>();
        int Place(int address)
        {
            return ((address % places) + places) % places;
        }
        bool Served(int address)
        {
            return address >= -2_391_484 && address <= last;
        }
        int dropped = 0;
        int spared = 0;
        int hits = 0;
        cache.Set("CLEAR", 1);
        cache.Step();
        cache.Set("CLEAR", -1);
        for (int turn = 0; turn < 8000; turn++)
        {
            int address = T3.Wrap18((long)Places[random.Next(Places.Length)] + random.Next(-4, 5));
            int other = T3.Wrap18((long)Places[random.Next(Places.Length)] + random.Next(-4, 5) + (random.Next(4) == 0 ? places : 0));
            int size = random.Next(1, 4);
            // Both at the same time: the processor may go on while another chip writes.
            bool reads = random.Next(4) > 0;
            bool drops = random.Next(2) == 0;
            string context = $"turn {turn}, {(reads ? "reads " + address : "")} {(drops ? $"drops {size} at {other}" : "")}";
            cache.Set("READ", reads ? 1 : -1);
            cache.Set("ADDRESS", address);
            cache.Set("DROP", drops ? 1 : -1);
            cache.Set("A", other);
            cache.Set("SIZE", size - 2);
            bool here = reads && Served(address) && Enumerable.Range(address, 3).All((int a) => held.TryGetValue(Place(a), out int what) && what == a);
            cache.Set("BUS_DONE", reads && !here && !drops ? 1 : -1);
            cache.Settle();
            Assert.True(cache.Get("HIT") == (here ? 1 : -1), context);
            hits += here ? 1 : 0;
            cache.Step();
            if (reads && !here && !drops && Served(address))
            {
                for (int i = 0; i < 3; i++)
                {
                    held[Place(address + i)] = address + i;
                }
            }
            if (drops && Served(other))
            {
                for (int i = 0; i < size; i++)
                {
                    if (held.TryGetValue(Place(other + i), out int what) && what == other + i)
                    {
                        held.Remove(Place(other + i));
                        dropped++;
                    }
                    else
                    {
                        spared++;
                    }
                }
            }
        }
        Assert.True(hits > 200 && dropped > 300 && spared > 300, $"{hits} hits, {dropped} dropped, {spared} others.");
    }
}
