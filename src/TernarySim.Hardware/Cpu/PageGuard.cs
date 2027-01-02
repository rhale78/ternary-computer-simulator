using TernarySim.Circuits;
using TernarySim.Core;

namespace TernarySim.Hardware.Cpu;

/// <summary>Keeps programs away from memory that is not theirs.</summary>
internal static class PageGuard
{
    private static readonly Lazy<ModuleDef> SmallModule = new(() => Create(false));
    private static readonly Lazy<ModuleDef> LargeModule = new(() => Create(true));

    /// <summary>Part that holds the trit of <see cref="CpuState.GuardNext"/>.</summary>
    public const string NextPath = "next";

    /// <summary>Part that holds <see cref="CpuState.Frame"/>.</summary>
    public const string FramePath = "frame";

    private const int FrameWidth = 12;
    private const int SetWidth = 2;
    private const int TagWidth = 10;
    private const int Sets = 9;
    private const int LargeSetWidth = 3;
    private const int LargeTagWidth = 9;
    private static readonly string[] Names = ["minus", "zero", "plus"];
    private static readonly GateDef[] Detectors = [Gates.Nti, Gates.IsZero, Gates.IsPlus];
    private static readonly Lazy<ModuleDef> EntryModule = new(CreateEntry);
    private static readonly Lazy<ModuleDef> GroupModule = new(CreateGroup);
    private static readonly Lazy<ModuleDef> CheckModule = new(() => CreateCheck(TagWidth));
    private static readonly Lazy<ModuleDef> LargeCheckModule = new(() => CreateCheck(LargeTagWidth));
    private static readonly Lazy<ModuleDef> FramesModule = new(CreateFrames);

    /// <param name="large">81 entries in memory cells instead of 27 in flip-flops.</param>
    public static ModuleDef Module(bool large)
    {
        return large ? LargeModule.Value : SmallModule.Value;
    }

    /// <summary>The memory cells of one group of the large guard. The behaviour is <see cref="GuardSram"/>.</summary>
    public static MacroDef Sram { get; } = CreateSram();

    /// <summary>Which group a part of <see cref="Sram"/> is, by its path: 0 to 2.</summary>
    public static int GroupOf(string path)
    {
        return Array.FindIndex(Names, (string name) => path.EndsWith("group_" + name, StringComparison.Ordinal));
    }

    /// <summary>The same as <see cref="ToStored"/> and <see cref="FromStored"/> for the large guard, whose tag has one trit less.</summary>
    public static int ToLargeStored(int entry)
    {
        return entry == CpuState.NoPage ? -1 : T3.GetTrit(entry, 0) + (3 * T3.Shr(entry, 6 + LargeSetWidth));
    }

    public static int FromLargeStored(int stored, int row)
    {
        int right = T3.GetTrit(stored, 0);
        return right < 0 ? CpuState.NoPage : (T3.Shr(stored, 1) * T3.Pow3(6 + LargeSetWidth)) + ((row - (GuardSram.Rows / 2)) * 729) + right;
    }

    /// <summary>Part of the guard that holds an entry, numbered like <see cref="CpuState.Guard"/>. Its output is the right and above it the tag.</summary>
    public static string PathOf(int entry)
    {
        return $"group_{Names[entry / Sets]}/entry{entry % Sets}";
    }

    /// <summary>The part that holds an entry of <see cref="CpuState.Frames"/>.</summary>
    public static string FrameOf(int entry)
    {
        return $"frames_{Names[entry / Sets]}/frame{entry % Sets}";
    }

    /// <summary>An entry of <see cref="CpuState.Guard"/> as the flip-flops keep it.</summary>
    public static int ToStored(int entry)
    {
        return entry == CpuState.NoPage ? -1 : T3.GetTrit(entry, 0) + (3 * T3.Shr(entry, 6 + SetWidth));
    }

    public static int FromStored(int stored, int number)
    {
        int right = T3.GetTrit(stored, 0);
        return right < 0 ? CpuState.NoPage : (T3.Shr(stored, 1) * T3.Pow3(6 + SetWidth)) + (((number % Sets) - (Sets / 2)) * 729) + right;
    }

    // 2026-12-26: nine sets of three. Before, the lowest three trits of the page chose one entry of 27, and two busy pages that
    // agreed in them drove each other out: scrolling in WEB took 360 ms instead of 280.
    private static ModuleDef Create(bool large)
    {
        int setWidth = large ? LargeSetWidth : SetWidth;
        ModuleBuilder b = new ModuleBuilder(large ? "PageGuardLarge" : "PageGuard")
        {
            PinDocs = PinTexts.Of("PageGuard"),
            Title = "Page guard",
            Summary = "Checks whether a program may touch the memory it asks for.",
            Doc = $"Memory is cut into pages of 729 trytes. The upper twelve trits of an address are the number of its page. The guard remembers {(large ? 81 : 27)} pages and what a program may do with each: read only, or read and write.\n\n"
                + $"The entries stand in three groups of {(large ? "27" : "nine")}. The lowest {(large ? "three" : "two")} trits of the page number pick one entry in each group, so three pages have room that agree in them. The {(large ? "nine" : "ten")} trits above are compared with the tags of all three at once. The access may go on when one of them holds the page and allows it. All this happens while the data cache looks for the data, so an access that is allowed takes no extra time.\n\n"
                + "One trit is a complete right: + reads and writes, 0 only reads, - is an empty entry. A binary machine needs two bits for that and has a fourth state left over.\n\n"
                + "The guard does not know which pages belong to whom. If an entry is missing it refuses, and the kernel looks it up in its own table, fills the entry and lets the program try again. "
                + "The trit NEXT says into which group the new entry goes. It takes one step with every entry, from - to 0 to + and back to -. All sets share it, so an entry that has to go is often the oldest of its three, but not always. A binary machine would need a counter of two bits here that leaves out one of its four states.\n\n"
                + "Every entry also has a frame: the place in memory where the page is, for programs with virtual addresses. A new entry takes it from the register `frame`, which the kernel fills first. Without MAP nobody looks at the frames."
                + (large ? "\n\nThis is the large guard. Its entries are in memory cells and not in flip-flops: three times as many, and fewer transistors. Only one row of each group can be read at a time, and more is never wanted." : ""),
        };
        b.ShareClock(3);
        Sig check = b.Input("CHECK", 1, NetRole.Control, true);
        Sig checkFetch = b.Input("CHECK_FETCH", 1, NetRole.Control, true);
        Sig access = b.Input("ACCESS", 1, NetRole.Control);
        Sig page = b.Input("PAGE", 12, NetRole.Address);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig newRight = b.Input("NEW_RIGHT", 1, NetRole.Control);
        Sig newPage = b.Input("NEW_PAGE", 12, NetRole.Address);
        Sig writeFrame = b.Input("WRITE_FRAME", 1, NetRole.Control, true);
        Sig newFrame = b.Input("NEW_FRAME", FrameWidth, NetRole.Address);
        b.BufferReset();

        // These come straight from the operand selector, whose way through the ALU must not wait for all the entries.
        newRight = b.Gate(Gates.Buf, "right_amplifier", newRight);
        newPage = b.Gate(Gates.Buf, "page_amplifier", newPage);
        Sig frameToEnter = b.Reg(FramePath, b.Gate(Gates.Buf, "frame_amplifier", newFrame), writeFrame, resetTo: 0);
        Sig noRight = b.Gate(Gates.Nti, "no_right", newRight);
        Sig clear = b.And("empties", write, noRight);
        Sig enters = b.And("enters", write, b.Not("has_right", noRight));
        Sig next = b.Wire("NEXT", 1, NetRole.Control);
        b.Drive(next, b.Reg(NextPath, b.Gate(Gates.Sum, "step", next, b.Const(1, 1)), enters, resetTo: -1));

        // A flip-flop has an input for the reset, a memory cell has none.
        Sig emptied = large ? b.Or("empties_or_reset", clear, b.Reset) : clear;
        Sig? column = large ? null : b.Amplify("column_amplifiers", page[0], 6);
        Sig? row = large ? null : b.Amplify("row_amplifiers", page[1], 3);
        Sig reads = b.Not("reads", b.Gate(Gates.Nti, "writes", access));
        Sig[] holds = new Sig[3];
        Sig[] denies = new Sig[3];
        Sig[] frames = new Sig[3];
        for (int i = 0; i < 3; i++)
        {
            Sig here = b.And("write_" + Names[i], enters, b.Gate(Detectors[i], "is_" + Names[i], next));
            Sig newEntry = Sig.Concat(newRight, newPage[setWidth..12]);
            Sig entry;
            if (column is null || row is null)
            {
                ModuleInstance cells = b.Add(Sram, "group_" + Names[i],
                    ("INDEX", page[0..setWidth]), ("WRITE", here), ("CLEAR", emptied), ("NEW_INDEX", newPage[0..setWidth]), ("NEW_ENTRY", newEntry), ("NEW_FRAME", frameToEnter));
                (entry, frames[i]) = (cells["ENTRY"], cells["FRAME"]);
            }
            else
            {
                ModuleInstance group = b.Add(GroupModule.Value, "group_" + Names[i],
                    ("COLUMN", column[(2 * i)..((2 * i) + 2)]), ("ROW", row[i]), ("WRITE", here), ("CLEAR", clear), ("WRITE_INDEX", newPage[0..SetWidth]), ("D", newEntry));
                entry = group["Q"];
                frames[i] = b.Add(FramesModule.Value, "frames_" + Names[i], ("COLUMN", column[2 * i]), ("ROW", row[i]), ("LOAD", group["LOADS"]), ("D", frameToEnter))["FRAME"];
            }
            ModuleInstance answer = b.Add((large ? LargeCheckModule : CheckModule).Value, "check_" + Names[i], ("ENTRY", entry), ("TAG", page[setWidth..12]), ("READS", reads));
            holds[i] = answer["HOLDS"];
            denies[i] = answer["DENIES"];
        }
        b.Output("KNOWN", b.Or("known", holds), NetRole.Control, true);
        b.Output("FRAME", b.Pick("frame_of_plus", b.Amplify("plus_amplifier", holds[2], 1), b.Pick("frame_of_zero", b.Amplify("zero_amplifier", holds[1], 1), frames[0], frames[1]), frames[2]), NetRole.Address);
        // The bus waits for the first answer, so it does not wait for the question whether Fetch asks.
        Sig nobody = b.And("nobody_allows", denies);
        Sig refused = b.And("refused", check, nobody);
        b.Output("REFUSED", refused, NetRole.Control, true);
        b.Output("REFUSED_ANY", b.Or("refused_any", refused, b.And("refused_fetch", checkFetch, nobody)), NetRole.Control, true);
        return b.Build();
    }

    private static MacroDef CreateSram()
    {
        return new MacroDef("GuardSram",
        [
            new PortDef("INDEX", PortDirection.In, LargeSetWidth, NetRole.Address) { Doc = "The set of the page that is asked for: the lowest three trits of its number." },
            new PortDef("NEW_INDEX", PortDirection.In, LargeSetWidth, NetRole.Address) { Doc = "The set that the new entry goes to." },
            new PortDef("NEW_ENTRY", PortDirection.In, 1 + LargeTagWidth, NetRole.Address) { Doc = "The right of the new entry, and above it the tag." },
            new PortDef("NEW_FRAME", PortDirection.In, FrameWidth, NetRole.Address) { Doc = "The frame of the new entry." },
            new PortDef("WRITE", PortDirection.In, 1, NetRole.Control, true) { Doc = "+ stores the new entry at the clock edge." },
            new PortDef("CLEAR", PortDirection.In, 1, NetRole.Control, true) { Doc = "+ empties all rows at the clock edge. It wins over WRITE." },
            new PortDef("ENTRY", PortDirection.Out, 1 + LargeTagWidth, NetRole.Address) { Doc = "The right and the tag in the row of INDEX. A right of - means that the row is empty." },
            new PortDef("FRAME", PortDirection.Out, FrameWidth, NetRole.Address) { Doc = "The frame in the same row." },
        ], ["NEW_INDEX", "NEW_ENTRY", "NEW_FRAME", "WRITE", "CLEAR"])
        {
            Title = "27 page entries",
            Summary = "One third of the large page guard: a small static memory with one row for each set.",
            Doc = "A row has 22 trits: the right, nine of the tag and twelve of the frame. With 22 transistors for a cell (look at \"Memory cell\") that makes 13,068 for the 594 cells of a group, without what picks the rows. In flip-flops with an enable input it would be three times as much.\n\n"
                + "The cell has one line for storing and another one for reading, so a new entry can go into one row while the guard looks at another. INDEX picks the row that is read, and the answer comes in the same cycle. A new entry is written at the clock edge.\n\n"
                + "CLEAR writes - into the rights of all rows at once. Then every entry is empty, and nobody asks what is left in the tags.",
        };
    }

    private static ModuleDef CreateCheck(int tagWidth)
    {
        ModuleBuilder b = new ModuleBuilder(tagWidth == TagWidth ? "PageCheck" : "PageCheckLarge")
        {
            Title = "Page comparator",
            Summary = "Says whether one entry holds the page and allows the access.",
            Doc = (tagWidth == TagWidth ? "Ten" : "Nine") + " gates compare the tag of the entry with the upper trits of the page that is asked for. HOLDS is + when all of them agree and the entry is not empty. DENIES is - only when the entry also has the right: a + for writing, a + or a 0 for reading. The guard has three of these, one for each group.",
        };
        Sig entry = b.Input("ENTRY", 1 + tagWidth);
        Sig tag = b.Input("TAG", tagWidth, NetRole.Address);
        Sig reads = b.Input("READS", 1, NetRole.Control, true);
        Sig right = entry[0];
        Sig same = b.Gate(Gates.Same, "same", entry[1..(1 + tagWidth)], tag);
        Sig inUse = b.Not("in_use", b.Gate(Gates.Nti, "is_empty", right));
        Sig holds = b.And("holds", [inUse, .. Enumerable.Range(0, tagWidth).Select((int i) => same[i])]);
        Sig enough = b.Or("right_is_enough", reads, b.Gate(Gates.IsPlus, "may_write", right));
        b.Output("HOLDS", holds, NetRole.Control, true);
        b.Output("DENIES", b.Gate(Gates.Nand2, "denies", holds, enough), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateGroup()
    {
        ModuleBuilder b = new ModuleBuilder("PageGuardGroup")
        {
            Title = "Nine page entries",
            Summary = "One third of the page guard: one entry for each set.",
            Doc = "Reading is a two-level tree of three-way selectors, writing raises the load line of one entry. CLEAR takes the rights of all nine away at once.",
        };
        b.ShareClock(3);
        Sig column = b.Input("COLUMN", 2, NetRole.Address);
        Sig row = b.Input("ROW", 1, NetRole.Address);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig clear = b.Input("CLEAR", 1, NetRole.Control, true);
        Sig writeIndex = b.Input("WRITE_INDEX", SetWidth, NetRole.Address);
        Sig data = b.Input("D", 1 + TagWidth);
        b.BufferReset();
        Sig[] low = Detectors.Select((GateDef g, int i) => b.Gate(g, "low" + i, writeIndex[0])).ToArray();
        Sig[] high = Detectors.Select((GateDef g, int i) => b.Gate(g, "high" + i, writeIndex[1])).ToArray();
        Sig[] entries = new Sig[Sets];
        Sig[] loads = new Sig[Sets];
        for (int i = 0; i < Sets; i++)
        {
            loads[i] = b.And("load" + i, write, low[i % 3], high[i / 3]);
            entries[i] = b.Add(EntryModule.Value, "entry" + i, ("WRITE", loads[i]), ("CLEAR", clear), ("D", data))["Q"];
        }
        b.Output("LOADS", Sig.Concat(loads), NetRole.Control, true);
        Sig[] rows = new Sig[3];
        for (int i = 0; i < 3; i++)
        {
            // Both wires of COLUMN say the same. Each drives one half of the selectors.
            Sig[] halves = new Sig[2];
            for (int k = 0; k < 2; k++)
            {
                Range part = k == 0 ? 0..5 : 5..(1 + TagWidth);
                halves[k] = b.Gate(Gates.Mux3, $"row{i}_{(k == 0 ? "low" : "high")}", column[k], entries[3 * i][part], entries[(3 * i) + 1][part], entries[(3 * i) + 2][part]);
            }
            rows[i] = Sig.Concat(halves);
        }
        b.Output("Q", b.Gate(Gates.Mux3, "read", row, rows[0], rows[1], rows[2]));
        return b.Build();
    }

    private static ModuleDef CreateFrames()
    {
        ModuleBuilder b = new ModuleBuilder("PageFrames")
        {
            Title = "Nine frames",
            Summary = "Where in memory the pages of one group are.",
            Doc = "One frame number of twelve trits for each entry of the group next to it, written by the same load line and read with the same two trits of the page. "
                + "Only programs with virtual addresses need them, and those give the look-up a cycle of its own. So the wires that select a frame are weak ones, and leave those of the comparison as they were.",
        };
        b.ShareClock(3);
        Sig column = b.Amplify("columns", b.Input("COLUMN", 1, NetRole.Address), 3);
        Sig row = b.Amplify("rows", b.Input("ROW", 1, NetRole.Address), 1);
        Sig loads = b.Input("LOAD", Sets, NetRole.Control, true);
        Sig data = b.Input("D", FrameWidth, NetRole.Address);
        b.BufferReset();
        Sig[] frames = Enumerable.Range(0, Sets).Select((int i) => b.Reg("frame" + i, data, loads[i], resetTo: 0)).ToArray();
        Sig[] rows = Enumerable.Range(0, 3).Select((int i) => b.Gate(Gates.Mux3, "row" + i, column[i], frames[3 * i], frames[(3 * i) + 1], frames[(3 * i) + 2])).ToArray();
        b.Output("FRAME", b.Gate(Gates.Mux3, "read", row, rows[0], rows[1], rows[2]), NetRole.Address);
        return b.Build();
    }

    private static ModuleDef CreateEntry()
    {
        ModuleBuilder b = new ModuleBuilder("PageEntry")
        {
            Title = "Page entry",
            Summary = "One page that the running program may use.",
            Doc = "The lowest trit is the right, the ten above it are the tag. To empty the whole guard, a - on the data line goes into the right of every entry; the tags may stay as they are.",
        };
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig clear = b.Input("CLEAR", 1, NetRole.Control, true);
        Sig data = b.Input("D", 1 + TagWidth);
        Sig right = b.Reg("right", data[0], b.Or("changes", write, clear), resetTo: -1);
        Sig tag = b.Reg("tag", data[1..(1 + TagWidth)], write, resetTo: 0);
        b.Output("Q", Sig.Concat(right, tag));
        return b.Build();
    }
}
