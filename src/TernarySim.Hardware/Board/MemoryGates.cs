using System.Collections.Concurrent;
using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Core;
using TernarySim.Hardware.Cpu;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>
/// The memory chips with everything around the cells made of gates, for a board that is built with CpuOptions.EveryGate.
/// Only the cells stay an array. What a single one of them is made of shows <see cref="MemoryCell"/>, which stands next to the array.
/// </summary>
internal static class MemoryGates
{
    /// <summary>How the address trits of a bank are shared out: for each predecoder the number of its trits, lowest first.</summary>
    /// <param name="Name">Of the array.</param>
    /// <param name="Columns">These pick a tryte in the open line.</param>
    /// <param name="Lines">These pick a line.</param>
    public sealed record Shape(string Name, int[] Columns, int[] Lines)
    {
        public int Trits => Columns.Sum() + Lines.Sum();

        /// <summary>The wires into the array: one group for each predecoder.</summary>
        public IEnumerable<(string Port, int Offset, int Trits)> Groups
        {
            get
            {
                int offset = 0;
                for (int i = 0; i < Columns.Length + Lines.Length; i++)
                {
                    bool isColumn = i < Columns.Length;
                    int trits = isColumn ? Columns[i] : Lines[i - Columns.Length];
                    yield return (isColumn ? "COLUMN" + i : "LINE" + (i - Columns.Length), offset, trits);
                    offset += trits;
                }
            }
        }
    }

    public static readonly Shape RamShape = new Shape("RamArray", [2, 2, 2], [2, 2, 2]);
    public static readonly Shape UpperShape = new Shape("UpperRamArray", [2, 2, 2], [2, 2, 2, 1]);
    public static readonly Shape RomShape = new Shape("RomArray", [2, 2], [2, 2]);
    public static readonly Shape VideoShape = new Shape("VideoArray", [2, 2, 1], [2, 2, 1]);

    public static readonly Lazy<ModuleDef> Ram = new(() => CreateRam(RamShape, "RamChip", "RAM bank, every gate", "Main memory"));
    public static readonly Lazy<ModuleDef> UpperRam = new(() => CreateRam(UpperShape, "UpperRamChip", "Upper RAM bank, every gate", "Upper RAM"));
    public static readonly Lazy<ModuleDef> Rom = new(CreateRom);

    /// <summary>A bank of the video memory. The beam has a door of its own.</summary>
    public static readonly Lazy<ModuleDef> VideoBank = new(CreateVideoBank);

    private static readonly ConcurrentDictionary<int, ModuleDef> Predecoders = new();
    private static readonly ConcurrentDictionary<string, ModuleDef> Selectors = new();
    private static readonly Lazy<ModuleDef> RomBank = new(CreateRomBank);

    /// <summary>The behaviour of one of the arrays, or null for another part.</summary>
    public static IMacroBehavior? CreateMacro(InstanceNode node, Computer computer)
    {
        return node.Cell.Name switch
        {
            "RamArray" => new RamArrayBehavior(computer.Memory, 0, RamShape),
            "UpperRamArray" => new RamArrayBehavior(computer.Memory, MemorySystem.UpperCentre, UpperShape),
            "RomArray" => new RomArrayBehavior(computer.Memory),
            "VideoArray" => new VideoArrayBehavior(computer.Memory),
            "MEMCELL" => new CellBehavior(),
            _ => null,
        };
    }

    /// <summary>The cells of a bank and what cannot be drawn one by one.</summary>
    private static MacroDef CreateArray(Shape shape, bool writable, string beam, string title, string doc)
    {
        List<PortDef> ports = shape.Groups.Select(((string Port, int Offset, int Trits) g) => new PortDef(g.Port, PortDirection.In, T3.Pow3(g.Trits), NetRole.Address, true)).ToList();
        ports.Add(new PortDef("OPEN", PortDirection.In, 1, NetRole.Control, true));
        if (writable)
        {
            ports.Add(new PortDef("STORE", PortDirection.In, 1, NetRole.Control, true));
            ports.Add(new PortDef("D", PortDirection.In, 9));
        }
        ports.Add(new PortDef("BITS", PortDirection.Out, 9));
        if (writable)
        {
            ports.Add(new PortDef("KEPT", PortDirection.Out, 1));
        }
        if (beam.Length > 0)
        {
            ports.AddRange(shape.Groups.Select(((string Port, int Offset, int Trits) g) => new PortDef(beam + g.Port, PortDirection.In, T3.Pow3(g.Trits), NetRole.Address, true)));
            ports.Add(new PortDef(beam + "BITS", PortDirection.Out, 9));
        }
        int lines = T3.Pow3(shape.Lines.Sum());
        int columns = T3.Pow3(shape.Columns.Sum());
        return new MacroDef(shape.Name, ports, writable ? ["STORE", "D"] : [])
        {
            Title = title,
            Summary = $"{lines:N0} lines with {columns:N0} trytes each: {9L * lines * columns:N0} cells.",
            Doc = doc,
            AnswersTo = beam.Length == 0 ? new Dictionary<string, string[]>() : new Dictionary<string, string[]>
            {
                ["BITS"] = [.. shape.Groups.Select(((string Port, int Offset, int Trits) g) => g.Port), "OPEN"],
                ["KEPT"] = shape.Groups.Select(((string Port, int Offset, int Trits) g) => g.Port).ToArray(),
                [beam + "BITS"] = shape.Groups.Select(((string Port, int Offset, int Trits) g) => beam + g.Port).ToArray(),
            },
        };
    }

    private static readonly MacroDef RamCells = CreateArray(RamShape, true, "", "RAM cells", CellsDoc("line"));
    private static readonly MacroDef UpperCells = CreateArray(UpperShape, true, "", "Upper RAM cells", CellsDoc("line"));
    private static readonly MacroDef VideoCells = CreateArray(VideoShape, true, "BEAM_", "Video memory cells",
        CellsDoc("line") + "\n\nEach cell has a second pair of access switches with lines and bit lines of its own for the beam. Two readers never disturb each other, not even at the same cell.");
    private static readonly MacroDef RomCells = CreateArray(RomShape, false, "", "ROM cells",
        "Every line ends in a small AND of one wire from each LINE group, and every column in one of the COLUMN groups. In the crossing there is no loop that keeps a trit, only a transistor to one of the three supplies, or rather the place for it: the mask with which the chip is made decides which.\n\n"
        + "So the contents need no power, and nothing can change them. They are simulated as an array of numbers.");

    private static string CellsDoc(string line)
    {
        return $"Every {line} ends in a small AND: it opens when its wire in each of the LINE groups is +. The COLUMN groups do the same for the switches that connect nine of the bit lines with BITS. These last gates are the same thousands of times over, so they belong to the array and are not drawn one by one.\n\n"
            + "In each crossing sits a cell of 22 transistors like the one beside this array. The cells are simulated as an array of numbers; their transistors would be many millions.\n\n"
            + "KEPT is no wire of a real chip. It tells that cell which trit is in the lowest place of the tryte that is addressed now, so that you can look into a real one.";
    }

    /// <summary>k trits -> 3^k wires, of which exactly one is +.</summary>
    private static ModuleDef Predecoder(int trits)
    {
        return Predecoders.GetOrAdd(trits, CreatePredecoder);
    }

    private static ModuleDef CreatePredecoder(int trits)
    {
        int count = T3.Pow3(trits);
        ModuleBuilder b = new ModuleBuilder("Predecoder" + trits)
        {
            Title = $"Predecoder, {trits} to {count}",
            Summary = $"Turns {(trits == 1 ? "one address trit" : trits + " address trits")} into {count} wires, of which exactly one is +.",
            Doc = "Three detectors look at each trit: is it -, 0 or +? "
                + (trits == 1 ? "With a single trit that is already the answer." : $"An AND for every combination does the rest. Wire i stands for the number i - {count / 2}.")
                + "\n\nA memory with a thousand lines would need a thousand ANDs with seven inputs each. It is cheaper to decode two trits at a time and to combine the groups only at the line itself. More trits in a group would make it slower, because every detector would have to drive more gates.",
        };
        Sig address = b.Input("A", trits, NetRole.Address);
        Sig minus = b.Gate(Gates.Nti, "is_minus", address);
        Sig zero = b.Gate(Gates.IsZero, "is_zero", address);
        Sig plus = b.Gate(Gates.IsPlus, "is_plus", address);
        Sig[] answers = Enumerable.Range(0, trits).Select((int i) => Sig.Concat(minus[i], zero[i], plus[i])).ToArray();
        if (trits == 1)
        {
            b.Output("Y", answers[0], NetRole.Address, true);
            return b.Build();
        }
        Sig[] inputs = answers.Select((Sig answer, int trit) => Sig.Concat(Enumerable.Range(0, count).Select((int i) => answer[i / T3.Pow3(trit) % 3]))).ToArray();
        b.Output("Y", b.Gate(Gates.And2, "line", inputs), NetRole.Address, true);
        return b.Build();
    }

    /// <summary>ROW -> one group of wires for each predecoder.</summary>
    private static ModuleDef Selector(Shape shape)
    {
        return Selectors.GetOrAdd($"LineSelect{string.Concat(shape.Columns)}_{string.Concat(shape.Lines)}", (string name) =>
        {
            ModuleBuilder b = new ModuleBuilder(name)
            {
                Title = "Line and column select",
                Summary = $"Decodes {shape.Trits} address trits for {T3.Pow3(shape.Lines.Sum()):N0} lines and {T3.Pow3(shape.Columns.Sum()):N0} columns.",
                Doc = "The lower trits choose the column, the upper ones the line, so that the array is about as wide as it is high. Then no wire in it is longer than necessary.\n\n"
                    + "Nothing here depends on whether the chip is selected at all. The lines are ready early, and OPEN has the last word.",
            };
            Sig row = b.Gate(Gates.Buf, "row_amplifier", b.Input("ROW", shape.Trits, NetRole.Address));
            foreach ((string port, int offset, int trits) in shape.Groups)
            {
                b.Output(port, b.Add(Predecoder(trits), port.ToLowerInvariant(), ("A", row[offset..(offset + trits)]))["Y"], NetRole.Address, true);
            }
            return b.Build();
        });
    }

    private static (string Port, Sig Value)[] Select(ModuleBuilder b, Shape shape, Sig row, string name, string prefix = "")
    {
        ModuleInstance select = b.Add(Selector(shape), name, ("ROW", row));
        return shape.Groups.Select(((string Port, int Offset, int Trits) g) => (prefix + g.Port, select[g.Port])).ToArray();
    }

    private static ModuleDef CreateRam(Shape shape, string name, string title, string what)
    {
        ModuleBuilder b = new ModuleBuilder(name)
        {
            PinDocs = PinTexts.Of(name),
            Title = title,
            Summary = $"{what}: a third of its {3 * T3.Pow3(shape.Trits):N0} trytes, with the circuits that find one of them.",
            Doc = "The address goes to the line select, SELECT with READ or WRITE to the two gates that say what is to be done. When the line is open, nine cells are connected with nine bit lines.\n\n"
                + "**Reading:** the cells are weak, because they are small. The sense amplifiers make a strong level out of theirs, and the drivers put it on the wires that all memory chips share.\n\n"
                + "**Writing:** the loop in each of the nine cells opens and takes the new trit. This happens when the clock rises, so a write takes one cycle however many gates the address has to pass.",
        };
        AddDoor(b, shape, shape == RamShape ? RamCells : UpperCells, true);
        return b.Build();
    }

    /// <summary>All of a bank with one door: ROW, SELECT, READ, WRITE and D -> Q.</summary>
    private static ModuleInstance AddDoor(ModuleBuilder b, Shape shape, MacroDef cells, bool writable, params (string Port, Sig Value)[] more)
    {
        Sig row = b.Input("ROW", shape.Trits, NetRole.Address);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        Sig reads = b.And("reads", select, b.Input("READ", 1, NetRole.Control, true));
        List<(string Port, Sig Value)> pins = [.. Select(b, shape, row, "select"), .. more, ("OPEN", reads)];
        if (writable)
        {
            pins.Add(("STORE", b.And("writes", select, b.Input("WRITE", 1, NetRole.Control, true))));
            pins.Add(("D", b.Gate(Gates.Buf, "write_amplifiers", b.Input("D", 9))));
        }
        ModuleInstance array = b.Add(cells, "cells", pins.ToArray());
        if (writable)
        {
            // Beside the array, to be looked into. It drives nothing.
            Sig stores = pins.Single(((string Port, Sig Value) p) => p.Port == "STORE").Value;
            Sig data = pins.Single(((string Port, Sig Value) p) => p.Port == "D").Value;
            b.Add(MemoryCell.Def, "one_cell",
                ("D", data[0]), ("STORE", stores), ("NOT_STORE", b.Gate(Gates.Inv, "not_store", stores)), ("OPEN", reads), ("NOT_OPEN", b.Gate(Gates.Inv, "not_open", reads)), ("KEPT", array["KEPT"]));
        }
        Sig answer = b.Gate(Gates.Buf, "sense_amplifiers", array["BITS"]);
        b.Output("Q", b.TriStateBus("answer", 9, ("drivers", b.Gate(Gates.Buf, "driver_enable", reads), answer)), NetRole.Data, false, true);
        return array;
    }

    private static ModuleDef CreateVideoBank()
    {
        ModuleBuilder b = new ModuleBuilder("VideoBank")
        {
            Title = "Bank of the video memory",
            Summary = "59,049 trytes with two doors: one for the processor, one for the beam.",
            Doc = "Each door has its own line select and its own sense amplifiers; only the cells are shared. The door of the processor works like a bank of the main memory.\n\n"
                + "The door of the beam is always open and cannot write. If the processor stores into the very tryte that the beam reads, the beam still gets the old one in this cycle.",
        };
        Sig beamRow = b.Input("BEAM_ROW", VideoShape.Trits, NetRole.Address);
        ModuleInstance array = AddDoor(b, VideoShape, VideoCells, true, Select(b, VideoShape, beamRow, "beam_select", "BEAM_"));
        b.Output("BEAM_Q", b.Gate(Gates.Buf, "beam_sense_amplifiers", array["BEAM_BITS"]), NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreateRomBank()
    {
        ModuleBuilder b = new ModuleBuilder("RomBank")
        {
            Title = "Bank of the ROM",
            Summary = "A third of the ROM, 6,561 trytes.",
            Doc = "Finding a tryte works as in the RAM. What is missing is all that has to do with writing: no write amplifiers and no gate for them.",
        };
        AddDoor(b, RomShape, RomCells, false);
        return b.Build();
    }

    private static ModuleDef CreateRom()
    {
        ModuleBuilder b = new ModuleBuilder("RomChip")
        {
            PinDocs = PinTexts.Of("RomChip"),
            Title = "ROM, every gate",
            Summary = "Holds the BIOS, the first program that runs after power on.",
            Doc = "Three banks in one chip, so instructions of any length can be read in one go. Each has its own address wires and its own select, because the memory controller has already worked out who needs which row.\n\n"
                + "The contents are fixed when the chip is made and stay without power. The processor starts at the centre of this chip, at address -1,594,323.",
        };
        Sig[] rows = Enumerable.Range(0, 3).Select((int i) => b.Input("ROW" + i, RomShape.Trits, NetRole.Address)).ToArray();
        Sig select = b.Input("SELECT", 3, NetRole.Control, true);
        Sig read = b.Input("READ", 1, NetRole.Control, true);
        for (int i = 0; i < 3; i++)
        {
            b.Output("Q" + i, b.Add(RomBank.Value, "bank_" + BankLocator.BankNames[i], ("ROW", rows[i]), ("SELECT", select[i]), ("READ", read))["Q"], NetRole.Data, false, true);
        }
        return b.Build();
    }

    /// <summary>The wires from the predecoders, read back as the number they stand for.</summary>
    private sealed class RowLines
    {
        private readonly (MacroPort Port, int Weight, int Centre)[] _groups;

        public RowLines(MacroPins pins, Shape shape, string prefix = "")
        {
            _groups = shape.Groups.Select(((string Port, int Offset, int Trits) g) => (pins[prefix + g.Port], T3.Pow3(g.Offset), T3.Pow3(g.Trits) / 2)).ToArray();
        }

        public int Read()
        {
            int row = 0;
            foreach ((MacroPort port, int weight, int centre) in _groups)
            {
                row += weight * (port.FirstPlus() - centre);
            }
            return row;
        }
    }

    private sealed class RamArrayBehavior : RamBehavior
    {
        private readonly Shape _shape;
        private RowLines _lines = null!;
        private MacroPort _bits = null!;
        private MacroPort _kept = null!;

        public RamArrayBehavior(MemorySystem memory, int centre, Shape shape)
            : base(memory, centre)
        {
            _shape = shape;
        }

        protected override void BindPins(MacroPins pins)
        {
            // u4/cells: the chip has the name that says which trytes it holds.
            BindBank(pins.Node.Parent!.Name, pins["OPEN"], pins["STORE"], pins["D"]);
            _lines = new RowLines(pins, _shape);
            _bits = pins["BITS"];
            _kept = pins["KEPT"];
        }

        protected override int Row()
        {
            return _lines.Read();
        }

        protected override void Answer(int? tryte)
        {
            _bits.Drive(tryte ?? 0);
            _kept.Drive(LowestTrit(tryte ?? Peek()));
        }
    }

    private sealed class RomArrayBehavior : IMacroBehavior
    {
        private readonly MemorySystem _memory;
        private RowLines _lines = null!;
        private MacroPort _open = null!;
        private MacroPort _bits = null!;
        private int _bank;

        public RomArrayBehavior(MemorySystem memory)
        {
            _memory = memory;
        }

        public void Bind(MacroPins pins)
        {
            _bank = BankOf(pins);
            _lines = new RowLines(pins, RomShape);
            _open = pins["OPEN"];
            _bits = pins["BITS"];
        }

        public void Evaluate()
        {
            _bits.Drive(_open.Read() > 0 ? _memory.Rom[(3 * _lines.Read()) + _bank + MemorySystem.RomMax] : 0);
        }

        public void ClockEdge()
        {
        }
    }

    private sealed class VideoArrayBehavior : IMacroBehavior
    {
        private readonly MemorySystem _memory;
        private RowLines _lines = null!;
        private RowLines _beamLines = null!;
        private MacroPort _open = null!;
        private MacroPort _store = null!;
        private MacroPort _data = null!;
        private MacroPort _bits = null!;
        private MacroPort _beamBits = null!;
        private MacroPort _kept = null!;
        private int _bank;

        public VideoArrayBehavior(MemorySystem memory)
        {
            _memory = memory;
        }

        public void Bind(MacroPins pins)
        {
            _bank = BankOf(pins);
            _lines = new RowLines(pins, VideoShape);
            _beamLines = new RowLines(pins, VideoShape, "BEAM_");
            _open = pins["OPEN"];
            _store = pins["STORE"];
            _data = pins["D"];
            _bits = pins["BITS"];
            _beamBits = pins["BEAM_BITS"];
            _kept = pins["KEPT"];
        }

        public void Evaluate()
        {
            int tryte = _memory.Vram[Place(_lines)];
            _bits.Drive(_open.Read() > 0 ? tryte : 0);
            _kept.Drive(LowestTrit(tryte));
            _beamBits.Drive(_memory.Vram[Place(_beamLines)]);
        }

        public void ClockEdge()
        {
            if (_store.Read() > 0)
            {
                _memory.WriteTryte(MemorySystem.VramCentre - MemorySystem.VramMax + Place(_lines), _data.Read());
            }
        }

        private int Place(RowLines lines)
        {
            return (3 * lines.Read()) + _bank + MemorySystem.VramMax;
        }
    }

    /// <summary>The cell that can be looked into has no trit of its own.</summary>
    private sealed class CellBehavior : IMacroBehavior
    {
        private MacroPort _open = null!;
        private MacroPort _kept = null!;
        private MacroPort _bit = null!;

        public void Bind(MacroPins pins)
        {
            _open = pins["OPEN"];
            _kept = pins[MemoryCell.Kept];
            _bit = pins["BIT"];
        }

        public void Evaluate()
        {
            if (_open.Read() > 0)
            {
                _bit.Drive(_kept.Read());
            }
            else
            {
                _bit.Release();
            }
        }

        public void ClockEdge()
        {
        }
    }

    private static int LowestTrit(int tryte)
    {
        return ((tryte + T3.TryteMax) % 3) - 1;
    }

    /// <summary>The lowest address trit of the trytes in a bank, from the name of the module around the array.</summary>
    private static int BankOf(MacroPins pins)
    {
        return Array.IndexOf(BankLocator.BankNames, pins.Node.Parent!.Name["bank_".Length..]) - 1;
    }
}
