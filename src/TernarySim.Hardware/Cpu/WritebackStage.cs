using TernarySim.Circuits;

namespace TernarySim.Hardware.Cpu;

/// <summary>Stage 5: the register file gets the results.</summary>
internal static class WritebackStage
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("WritebackStage")
        {
            PinDocs = PinTexts.Of("WritebackStage"),
            Title = "Writeback",
            Summary = "Chooses between the loaded and the computed value and writes the registers.",
            Doc = "The first write port takes the main result to rd. The second takes a stepped address back to its base register, so PUSH, POP, CALL and RET finish in one pass. "
                + "RETIRE is + for one cycle whenever an instruction is complete; counting it gives instructions per second.",
        };
        Sig valid = b.Input("VALID", 1, NetRole.Control, true);
        Sig moves = b.Input("MOVES", 1, NetRole.Control, true);
        Sig result = b.Input("RESULT", 18);
        Sig loaded = b.Input("LOADED", 18);
        Sig isLoad = b.Input("IS_LOAD", 1, NetRole.Control, true);
        b.Output("VALUE", b.Pick("value", isLoad, result, loaded));
        b.Output("RETIRE", b.And("retire", valid, moves), NetRole.Control, true);
        return b.Build();
    }
}
