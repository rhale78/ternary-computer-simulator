using System.Collections.Concurrent;
using TernarySim.Circuits;
using TernarySim.Hardware.Datapath;

namespace TernarySim.Hardware.Cpu;

/// <summary>Guesses in Decode whether a jump will be taken.</summary>
internal static class Predictor
{
    private static readonly ConcurrentDictionary<bool, ModuleDef> Cache = new();
    private static readonly Lazy<ModuleDef> TableModule = new(CreateTable);
    private static readonly Lazy<ModuleDef> GroupModule = new(CreateGroup);

    public static ModuleDef Build(bool fast)
    {
        return Cache.GetOrAdd(fast, Create);
    }

    private static ModuleDef Create(bool fast)
    {
        ModuleBuilder b = new ModuleBuilder(fast ? "PredictorFast" : "Predictor")
        {
            PinDocs = PinTexts.Of("Predictor"),
            Title = "Branch predictor",
            Summary = "Sends Fetch to the likely target before the jump has been worked out.",
            Doc = "A jump is settled in Execute, two stages after Fetch, so two instructions would be fetched for nothing each time it is taken. "
                + "Guessing in Decode saves one of them.\n\n"
                + "Every jump leaves a trace in a table of 27 counters, found by the last three trits of its address. One trit is a complete saturating counter: "
                + "- means it was not taken lately, + means it was, and 0 means no idea. Then the direction decides: jumps backwards are usually loops, so they are guessed as taken. "
                + "Moving the counter one step toward the outcome is a single ANY gate, the sign of old + outcome; a binary design needs two bits and several gates.\n\n"
                + "A wrong guess is never dangerous. Execute compares it with the truth and corrects the PC.",
        };
        Sig enable = b.Input("ENABLE", 1, NetRole.Control, true);
        Sig jump = b.Input("JUMP", 1, NetRole.Control, true);
        Sig viaRegister = b.Input("VIA_REGISTER", 1, NetRole.Control, true);
        Sig countLoop = b.Input("DJNZ", 1, NetRole.Control, true);
        Sig condition = b.Input("CC", 2, NetRole.Control);
        Sig index = b.Input("INDEX", 3, NetRole.Address);
        Sig next = b.Input("NEXT", 18, NetRole.Address);
        Sig offset = b.Input("OFFSET", 18);
        Sig learn = b.Input("LEARN", 1, NetRole.Control, true);
        Sig learnIndex = b.Input("LEARN_INDEX", 3, NetRole.Address);
        Sig learnOld = b.Input("LEARN_OLD");
        Sig learnTaken = b.Input("LEARN_TAKEN", 1, NetRole.Control, true);

        Sig updated = b.Gate(Gates.Any, "one_step", learnOld, learnTaken);
        Sig counter = b.Add(TableModule.Value, "history", ("INDEX", index), ("WRITE", learn), ("WRITE_INDEX", learnIndex), ("D", updated))["Q"];
        Sig direction = b.Add(Words.Sign(), "direction", ("A", offset))["S"];
        Sig backward = b.Gate(Gates.Nti, "backward", direction);
        Sig guess = b.Gate(Gates.Mux3, "guess", counter, b.Const(-1, 1), backward, b.Const(1, 1));
        Sig relative = b.Or("relative", b.And("relative_jump", jump, b.Not("has_offset", viaRegister)), countLoop);
        Sig always = b.And("always", jump, b.Gate(Gates.IsZero, "cc_low_zero", condition[0]), b.Gate(Gates.IsZero, "cc_high_zero", condition[1]));
        b.Output("TAKE", b.And("take", enable, relative, b.Or("likely", always, guess)), NetRole.Control, true);
        b.Output("TARGET", b.Add(Adders.Get(18, fast), "target", ("A", next), ("B", offset), ("CIN", b.Const(0, 1)))["S"], NetRole.Address);
        b.Output("COUNTER", counter, NetRole.Data, false);
        return b.Build();
    }

    private static ModuleDef CreateTable()
    {
        ModuleBuilder b = new ModuleBuilder("HistoryTable")
        {
            Title = "History table",
            Summary = "27 counters of one trit each, with one read and one write port.",
            Doc = "The low two trits of the index pick one of nine counters in every group, the high trit picks the group. Three trits address exactly 27 counters.",
        };
        b.ShareClock();
        Sig index = b.Input("INDEX", 3, NetRole.Address);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig writeIndex = b.Input("WRITE_INDEX", 3, NetRole.Address);
        Sig data = b.Input("D");
        GateDef[] detectors = [Gates.Nti, Gates.IsZero, Gates.IsPlus];
        string[] names = ["minus", "zero", "plus"];
        Sig[] outputs = new Sig[3];
        b.BufferReset();
        for (int i = 0; i < 3; i++)
        {
            Sig here = b.And("write_" + names[i], write, b.Gate(detectors[i], "is_" + names[i], writeIndex[2]));
            outputs[i] = b.Add(GroupModule.Value, "group_" + names[i], ("INDEX", index[0..2]), ("WRITE", here), ("WRITE_INDEX", writeIndex[0..2]), ("D", data))["Q"];
        }
        b.Output("Q", b.Gate(Gates.Mux3, "group", index[2], outputs[0], outputs[1], outputs[2]));
        return b.Build();
    }

    private static ModuleDef CreateGroup()
    {
        ModuleBuilder b = new ModuleBuilder("HistoryGroup")
        {
            Title = "Nine history counters",
            Summary = "One third of the history table.",
            Doc = "Each counter is one flip-flop. Reading is a two-level tree of three-way selectors, writing raises the load line of one counter.",
        };
        Sig index = b.Input("INDEX", 2, NetRole.Address);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig writeIndex = b.Input("WRITE_INDEX", 2, NetRole.Address);
        Sig data = b.Input("D");
        GateDef[] detectors = [Gates.Nti, Gates.IsZero, Gates.IsPlus];
        Sig[] low = detectors.Select((GateDef g, int i) => b.Gate(g, "low" + i, writeIndex[0])).ToArray();
        Sig[] high = detectors.Select((GateDef g, int i) => b.Gate(g, "high" + i, writeIndex[1])).ToArray();
        Sig[] counters = new Sig[9];
        for (int i = 0; i < 9; i++)
        {
            counters[i] = b.Reg("counter" + i, data, b.And("load" + i, write, low[i % 3], high[i / 3]), resetTo: 0);
        }
        Sig[] rows = new Sig[3];
        for (int i = 0; i < 3; i++)
        {
            rows[i] = b.Gate(Gates.Mux3, "row" + i, index[0], counters[3 * i], counters[(3 * i) + 1], counters[(3 * i) + 2]);
        }
        b.Output("Q", b.Gate(Gates.Mux3, "read", index[1], rows[0], rows[1], rows[2]));
        return b.Build();
    }
}
