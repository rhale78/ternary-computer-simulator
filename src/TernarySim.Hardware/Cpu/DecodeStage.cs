using TernarySim.Circuits;

namespace TernarySim.Hardware.Cpu;

/// <summary>Stage 2: splits the instruction into fields and control signals.</summary>
internal static class DecodeStage
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("DecodeStage")
        {
            PinDocs = PinTexts.Of("DecodeStage"),
            Title = "Decode",
            Summary = "Finds out what the instruction wants and which registers it needs.",
            Doc = "The first tryte always has the same layout: rs in trits 0 and 1, rd in 2 and 3, the operation in 4 to 7 and the form in 8. "
                + "So the register numbers can go to the register file at once, while the control table is still working out what they are for. "
                + "The immediate is one tryte, two trytes or absent. Widening it means adding zeros, because balanced numbers have no sign trit to copy.",
        };
        Sig instruction = b.Input("INSTR", 27);
        Sig rs = b.Named("rs", instruction[0..2], NetRole.Address);
        Sig rd = b.Named("rd", instruction[2..4], NetRole.Address);
        Sig form = b.Named("form", instruction[8], NetRole.Control);
        ModuleInstance control = b.Add(ControlTable.Circuit(), "control", ("OP", instruction[4..8]), ("FORM", form));

        Sig stackPointer = b.Const(-4, 2);
        b.Output("SOURCE1", b.Gate(Gates.Mux3, "source1", control["PORT1"], stackPointer, rd, rs), NetRole.Address);
        b.Output("SOURCE2", b.Pick("source2", control["PORT2"], rs, rd), NetRole.Address);

        Sig none = b.Const(0, 9);
        Sig low = b.Gate(Gates.Mux3, "immediate_low", form, none, instruction[9..18], instruction[9..18]);
        Sig high = b.Gate(Gates.Mux3, "immediate_high", form, none, none, instruction[18..27]);
        b.Output("IMM", Sig.Concat(low, high), NetRole.Data);
        foreach (ControlSignal signal in ControlTable.Signals.Where((ControlSignal s) => s.InExecute))
        {
            b.Output(signal.Name, control[signal.Name], NetRole.Control, signal.Binary);
        }
        return b.Build();
    }
}
