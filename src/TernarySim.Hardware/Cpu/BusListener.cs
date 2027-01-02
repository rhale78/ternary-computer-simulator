using System.Collections.Concurrent;
using TernarySim.Circuits;

namespace TernarySim.Hardware.Cpu;

/// <summary>Reads along while another chip writes into memory, and tells the caches which entries to drop. Other processors call this snooping.</summary>
internal static class BusListener
{
    private static readonly ConcurrentDictionary<bool, ModuleDef> Modules = new();

    public static ModuleDef Build(bool large)
    {
        return Modules.GetOrAdd(large, Create);
    }

    private static ModuleDef Create(bool large)
    {
        ModuleBuilder b = new ModuleBuilder("BusListener" + new CpuOptions(LargeCache: large).Suffix)
        {
            PinDocs = PinTexts.Of("BusListener"),
            Title = "Bus listener",
            Summary = "Finds the cache entries that another chip is writing over.",
            Doc = "The processor has let go of the address wires then, but it can still read them. The address is taken apart in the same way as for a load: a row and a tag for each of the three banks. "
                + "SIZE tells how many banks are meant, as in the data cache. Both caches look there, and an entry whose tag is the same is no longer in use after the clock edge.\n\n"
                + "So a cache never keeps a tryte that memory has no longer, and everything else stays. Large computers with several processors do the same and call it snooping.\n\n"
                + "While DROP is - the address stops at a row of gates, so that the adder behind it rests during the accesses of the processor itself.",
        };
        Sig drop = b.Input("DROP", 1, NetRole.Control, true);
        Sig address = b.Input("A", 18, NetRole.Address);
        Sig size = b.Input("SIZE", 1, NetRole.Control);
        Sig open = b.Amplify("drop_amplifiers", drop, 3);
        Sig gates = Sig.Concat(Sig.Repeat(open[0], 6), Sig.Repeat(open[1], 6), Sig.Repeat(open[2], 6));
        ModuleInstance place = b.Add(Cache.Address(large), "place", ("ADDRESS", b.Gate(Gates.Gate0, "gate", gates, address)));
        Sig more = b.Not("more_than_one", b.Gate(Gates.Nti, "is_tryte", size));
        ModuleInstance needs = b.Add(Cache.LaneNeeds, "needs", ("LANE", place["LANE"]), ("D", Sig.Concat(b.Const(1, 1), more, b.Gate(Gates.IsPlus, "is_three", size))));
        Sig meant = b.And("meant", drop, place["IN_RANGE"]);
        for (int i = 0; i < 3; i++)
        {
            b.Output("INDEX" + i, place["INDEX" + i], NetRole.Address);
            b.Output("TAG" + i, place["TAG" + i], NetRole.Address);
            b.Output("DROP" + i, b.And("drop_" + Cache.BankName(i), meant, needs["Q"][i]), NetRole.Control, true);
        }
        return b.Build();
    }
}
