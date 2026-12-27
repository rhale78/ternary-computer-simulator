using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;

namespace TernarySim.Hardware.Chips;

/// <summary>The video memory inside U8: three banks with one door for the processor and one for the beam.</summary>
internal static class VideoMemory
{
    /// <summary>Trits that pick a row of a bank.</summary>
    public const int RowTrits = 10;

    public static readonly Lazy<ModuleDef> Module = new(Create);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("VideoMemory")
        {
            Title = "Video memory",
            Summary = "177,147 trytes that the processor and the beam can reach at the same time.",
            Doc = "Three banks as in the main memory, for the same reason: any three trytes in a row lie in three different banks. The processor's rows come from the memory controller U3. For the beam the chip does that work itself: where the lowest address trit wraps from + to -, the row goes up by one, and the rotation puts the first tryte first.\n\n"
                + "Every cell has two doors. So the processor never waits for the beam, and there is no snow on the screen when both want something in the same cycle.",
        };
        Sig select = b.Input("BANK_SELECT", 3, NetRole.Control, true);
        Sig read = b.Input("READ", 1, NetRole.Control, true);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig data = b.Input("BANK_D", 27);
        Sig address = b.Input("ADDRESS", RowTrits + 1, NetRole.Address);
        Sig lane = address[0];
        Sig row = address[1..(RowTrits + 1)];
        Sig next = b.Add(Wiring.Incrementer(RowTrits), "next_row", ("A", row))["S"];
        Sig lanes = b.Amplify("lane_amplifiers", lane, 2);
        Sig[] rows = [b.Gate(Gates.Mux3, "row_minus", lanes[0], row, next, next), b.Gate(Gates.Mux3, "row_zero", lanes[1], row, row, next), row];
        List<Sig> answers = new List<Sig>();
        for (int i = 0; i < 3; i++)
        {
            ModuleInstance bank = b.Add(MemoryGates.VideoBank.Value, "bank_" + BankLocator.BankNames[i],
                ("ROW", b.Input("ROW" + i, RowTrits, NetRole.Address)), ("SELECT", select[i]), ("READ", read), ("WRITE", write), ("D", data[(9 * i)..((9 * i) + 9)]), ("BEAM_ROW", rows[i]));
            b.Output("Q" + i, bank["Q"], triState: true);
            answers.Add(bank["BEAM_Q"]);
        }
        b.Output("PICTURE", b.Add(LaneRotator.ToLanes(9), "rotation", ("LANE", lane), ("D", Sig.Concat(answers)))["Q"], NetRole.Data);
        return b.Build();
    }
}
