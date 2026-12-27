using TernarySim.Circuits;

namespace TernarySim.Hardware.Cpu;

/// <summary>Stage 4: loads, stores and ports.</summary>
internal static class MemoryStage
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("MemoryStage")
        {
            PinDocs = PinTexts.Of("MemoryStage"),
            Title = "Memory",
            Summary = "Waits for the data of a load or store. All other instructions pass through.",
            Doc = "One trit, ACCESS, says read, nothing or write. The data cache or the bus answers with READY; until then the whole pipeline behind this stage waits.\n\n"
                + "RET is a load whose result goes to the PC instead of a register. A load of one tryte clears the upper nine trits, and that is all it takes to widen a balanced number.\n\n"
                + "SWP needs the bus twice. When the old word has arrived, OLD keeps it and HALF turns to +: now the same instruction asks for a write to the same place. "
                + "The bus is wanted all the time, and Memory goes before Fetch, so nothing gets in between.\n\n"
                + "LOOKS is + while the frame of a virtual address is looked up. The bus is not asked until that is done, but the stage waits already.\n\n"
                + "REFUSED comes from the page guard. Then there is no access at all, nothing to wait for, and Execute takes the trap in the same cycle.",
        };
        b.ShareClock();
        Sig access = b.Input("ACCESS", 1, NetRole.Control);
        Sig size = b.Input("SIZE", 1, NetRole.Control);
        Sig returns = b.Input("RET", 1, NetRole.Control, true);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig data = b.Input("DATA", 18);
        Sig refused = b.Input("REFUSED", 1, NetRole.Control, true);
        Sig allowed = b.Not("allowed", refused);
        // 2026-12-26: SWP reads first and writes then.
        // Sig request = b.Gate(Gates.Gate0, "request", allowed, access);
        // Sig waits = b.Gate(Gates.Nor2, "waits", idle, ready);
        Sig swap = b.Input("SWAP", 1, NetRole.Control, true);
        Sig half = b.Wire("half_done", 1, NetRole.Control, true);
        Sig wanted = b.Pick("access_now", half, access, b.Const(-1, 1));
        Sig request = b.Gate(Gates.Gate0, "request", allowed, wanted);
        Sig idle = b.Gate(Gates.IsZero, "idle", request);
        Sig isLoad = b.Gate(Gates.IsPlus, "is_load", request);
        Sig first = b.And("first_half", swap, isLoad);
        Sig waits = b.Not("waits", b.Or("done", idle, b.And("finished", ready, b.Not("not_first", first))));
        b.Drive(half, b.Reg("half", b.Pick("next_half", ready, half, first), resetTo: -1));
        Sig isTryte = b.Gate(Gates.Nti, "is_tryte", size);
        Sig high = b.Gate(Gates.Gate0, "high_tryte", b.Not("is_word", isTryte), data[9..18]);
        Sig arrived = b.Named("arrived", Sig.Concat(data[0..9], high));
        Sig old = b.Reg("old", arrived, first);
        Sig loaded = b.Pick("loaded", b.Amplify("half_amplifier", half, 1), arrived, old);
        b.Output("LOADED", loaded);
        // 2026-12-26: while the frame of a virtual address is looked up, nothing may reach the bus yet.
        b.Output("REQUEST", b.Gate(Gates.Gate0, "to_bus", b.Not("has_address", b.Input("LOOKS", 1, NetRole.Control, true)), wanted), NetRole.Control);
        b.Output("ALLOWED", allowed, NetRole.Control, true);
        b.Output("IS_LOAD", b.Or("loads", isLoad, half), NetRole.Control, true);
        b.Output("WAITS", waits, NetRole.Control, true);
        b.Output("RETURN", b.And("return", returns, allowed, b.Not("goes_on", waits)), NetRole.Control, true);
        return b.Build();
    }
}
