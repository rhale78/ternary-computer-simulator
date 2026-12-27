using TernarySim.Circuits;

namespace TernarySim.Hardware.Datapath;

/// <summary>Nine words with two read ports and two write ports.</summary>
public static class RegisterFile
{
    /// <summary>
    /// Part names in the order of the register field, -4 to 4. Each part has an output Q, so
    /// <see cref="CircuitSimulator.ReadRegister"/> and WriteRegister work with these paths.
    /// </summary>
    public static readonly IReadOnlyList<string> RegisterNames = ["sp", "fp", "y", "x", "a", "b", "c", "d", "e"];

    private static readonly Lazy<ModuleDef> Module = new(Create);

    public static ModuleDef Build()
    {
        return Module.Value;
    }

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("RegisterFile")
        {
            PinDocs = PinTexts.Of("RegisterFile"),
            Title = "Register file",
            Summary = "The nine registers of the T18, read twice and written up to twice in every cycle.",
            Doc = "Two trits name exactly nine registers, so no address is wasted; binary needs three bits for eight or four for nine. "
                + "Each write port has a decoder that wakes the one register it names, and each read port is a two-level tree of three-way selectors. "
                + "A register only changes at the clock edge, so a value being written this cycle would be read one cycle late. "
                + "The bypass in each read port notices that case and hands over the new value directly. "
                + "If both write ports name the same register, port 1 wins, in the register and in the bypass alike.",
        };
        b.ShareClock();
        Sig readAddress1 = b.Input("RA1", 2, NetRole.Address);
        Sig readAddress2 = b.Input("RA2", 2, NetRole.Address);
        Sig write1 = b.Input("WE1", 1, NetRole.Control, true);
        Sig writeAddress1 = b.Input("WA1", 2, NetRole.Address);
        Sig writeData1 = b.Input("WD1", 18);
        Sig write2 = b.Input("WE2", 1, NetRole.Control, true);
        Sig writeAddress2 = b.Input("WA2", 2, NetRole.Address);
        Sig writeData2 = b.Input("WD2", 18);

        ModuleDef decoder = WriteDecoder();
        Sig load1 = b.Add(decoder, "decode1", ("EN", write1), ("A", writeAddress1))["Y"];
        Sig load2 = b.Add(decoder, "decode2", ("EN", write2), ("A", writeAddress2))["Y"];
        ModuleDef register = WordRegister();
        List<(string Port, Sig Value)> words = new List<(string Port, Sig Value)>();
        for (int i = 0; i < RegisterNames.Count; i++)
        {
            Sig value = b.Add(register, RegisterNames[i], ("WE1", load1[i]), ("WD1", writeData1), ("WE2", load2[i]), ("WD2", writeData2))["Q"];
            words.Add((RegisterNames[i].ToUpperInvariant(), value));
        }
        ModuleDef readPort = ReadPort();
        (string Port, Sig Value)[] shared =
        [
            .. words,
            ("WE1", write1), ("WA1", writeAddress1), ("WD1", writeData1),
            ("WE2", write2), ("WA2", writeAddress2), ("WD2", writeData2),
        ];
        b.Output("RD1", b.Add(readPort, "read1", [("RA", readAddress1), .. shared])["RD"]);
        b.Output("RD2", b.Add(readPort, "read2", [("RA", readAddress2), .. shared])["RD"]);
        return b.Build();
    }

    private static ModuleDef WriteDecoder()
    {
        ModuleBuilder b = new ModuleBuilder("WriteDecoder")
        {
            Title = "Write decoder",
            Summary = "Raises one of nine load lines while EN is +.",
            Doc = "Each address trit is split into three yes-or-no signals: is it -, is it 0, is it +. "
                + "An AND of one signal from each trit and the write enable then picks out one register. Line 0 is SP (-4), line 8 is E (+4).",
        };
        Sig enable = b.Input("EN", 1, NetRole.Control, true);
        Sig address = b.Input("A", 2, NetRole.Address);
        GateDef[] detectors = [Gates.Nti, Gates.IsZero, Gates.IsPlus];
        string[] words = ["minus", "zero", "plus"];
        Sig[][] match = new Sig[2][];
        for (int trit = 0; trit < 2; trit++)
        {
            match[trit] = new Sig[3];
            for (int level = 0; level < 3; level++)
            {
                match[trit][level] = b.Gate(detectors[level], $"{(trit == 0 ? "low" : "high")}_{words[level]}", address[trit]);
            }
        }
        List<Sig> lines = new List<Sig>();
        for (int i = 0; i < 9; i++)
        {
            lines.Add(b.Gate(Gates.And3, "load_" + RegisterNames[i], enable, match[1][i / 3], match[0][i % 3]));
        }
        b.Output("Y", Sig.Concat(lines), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef WordRegister()
    {
        ModuleBuilder b = new ModuleBuilder("WordRegister")
        {
            Title = "18-trit register with two inputs",
            Summary = "Holds one word and loads it from either write port.",
            Doc = "Eighteen flip-flops share one load line. A selector in front of them takes the data of write port 1 whenever that port writes, "
                + "which is how port 1 wins when both ports write here. Eighteen trits hold about as much as 28.5 bits.",
        };
        Sig write1 = b.Input("WE1", 1, NetRole.Control, true);
        Sig data1 = b.Input("WD1", 18);
        Sig write2 = b.Input("WE2", 1, NetRole.Control, true);
        Sig data2 = b.Input("WD2", 18);
        Sig next = b.Gate(Gates.Mux2, "pick", write1, data2, data1);
        Sig load = b.Gate(Gates.Or2, "load", write1, write2);
        b.BufferReset();
        b.Output("Q", b.Reg("value", next, load, resetTo: 0));
        return b.Build();
    }

    private static ModuleDef ReadPort()
    {
        ModuleBuilder b = new ModuleBuilder("RegisterReadPort")
        {
            Title = "Read port with bypass",
            Summary = "Selects one of nine registers, or the value being written to it right now.",
            Doc = "The low address trit picks one register out of each group of three, the high trit picks the group: "
                + "two levels of three-way selectors where binary needs four levels of two-way ones for nine registers. "
                + "Two comparators then check whether a write port is aimed at the same register. If so, its data overtakes the stored value; port 1 comes last, so it wins.",
        };
        Sig address = b.Input("RA", 2, NetRole.Address);
        Sig[] words = RegisterNames.Select((string n) => b.Input(n.ToUpperInvariant(), 18)).ToArray();
        Sig[] writes = new Sig[2];
        Sig[] targets = new Sig[2];
        Sig[] data = new Sig[2];
        for (int i = 0; i < 2; i++)
        {
            writes[i] = b.Input("WE" + (i + 1), 1, NetRole.Control, true);
            targets[i] = b.Input("WA" + (i + 1), 2, NetRole.Address);
            data[i] = b.Input("WD" + (i + 1), 18);
        }
        Sig low = b.Gate(Gates.Mux3, "sp_fp_y", address[0], words[0], words[1], words[2]);
        Sig middle = b.Gate(Gates.Mux3, "x_a_b", address[0], words[3], words[4], words[5]);
        Sig high = b.Gate(Gates.Mux3, "c_d_e", address[0], words[6], words[7], words[8]);
        Sig value = b.Gate(Gates.Mux3, "stored", address[1], low, middle, high);
        for (int i = 1; i >= 0; i--)
        {
            string port = (i + 1).ToString();
            Sig sameLow = b.Gate(Gates.Same, "same_low" + port, address[0], targets[i][0]);
            Sig sameHigh = b.Gate(Gates.Same, "same_high" + port, address[1], targets[i][1]);
            Sig overtake = b.Gate(Gates.And3, "overtake" + port, writes[i], sameLow, sameHigh);
            value = b.Gate(Gates.Mux2, "bypass" + port, overtake, value, data[i]);
        }
        b.Output("RD", value);
        return b.Build();
    }
}
