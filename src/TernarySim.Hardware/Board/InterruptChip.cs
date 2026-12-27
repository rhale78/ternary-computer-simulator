using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;

namespace TernarySim.Hardware.Chips;

/// <summary>U9 and U24: latches nine request lines and offers the most urgent one to the processor.</summary>
internal static class InterruptChip
{
    public const int Lines = 9;

    public static readonly Lazy<ModuleDef> Module = new(Create);

    private static readonly Lazy<ModuleDef> RequestModule = new(CreateRequest);
    private static readonly Lazy<ModuleDef> TrioModule = new(CreateTrio);
    private static readonly Lazy<ModuleDef> PriorityModule = new(CreatePriority);
    private static readonly Lazy<ModuleDef> VectorModule = new(CreateVector);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("InterruptController")
        {
            PinDocs = PinTexts.Of("InterruptController"),
            Title = "Interrupt controller",
            Summary = "Remembers which devices have asked for attention and passes the most urgent request to the processor.",
            Doc = "Nine lines fit one tryte exactly: trit i of a port belongs to line i.\n\n"
                + "Some devices ask with a short pulse (timer, disk, host bridge), others hold their line as long as they have something (keyboard, mouse). One kind of latch serves both: a request sets it, "
                + "writing + to PENDING clears it, and if both happen at once the request wins. So a pulse is never lost, and a device that still holds its line is latched again at once.\n\n"
                + "ENABLE masks lines without forgetting them. The lowest enabled line wins; its vector number is -10 - line and travels to the processor on four wires while IRQ is +.\n\n"
                + "**Two of these chips make eighteen lines.** U24 stands behind U9: its IRQ and VEC go into IRQ_IN and VEC_IN of U9, and U9 passes them on when none of its own lines is active. "
                + "The pin SECOND tells a chip which of the two it is, and with that the numbers of its lines, 0 to 8 or 9 to 17.",
        };
        b.ShareClock(oneInput: true);
        b.BufferReset();
        Sig lines = b.Input("LINE", Lines, NetRole.Control, true);
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        Sig direction = b.Input("RW", 1, NetRole.Control);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        // 2026-12-26: for a chip behind this one, and for the place of this one.
        Sig requestIn = b.Input("IRQ_IN", 1, NetRole.Control, true);
        Sig vectorIn = b.Input("VEC_IN", 4);
        Sig second = b.Input("SECOND", 1, NetRole.Control, true);
        Sig bus = b.InOut("D", 9);

        ModuleInstance access = b.Add(PortAccess.Module.Value, "access",
            ("REG", register), ("SELECT", select), ("RW", direction), ("READY", ready));
        Sig plus = b.Gate(Gates.IsPlus, "data_plus", bus);
        List<Sig> pending = new List<Sig>();
        List<Sig> enabled = new List<Sig>();
        List<Sig> active = new List<Sig>();
        for (int i = 0; i < Lines; i++)
        {
            ModuleInstance request = b.Add(RequestModule.Value, "line" + i,
                ("LINE", lines[i]), ("DATA", plus[i]), ("ACKNOWLEDGE", access["WRITE0"]), ("LOAD_ENABLE", access["WRITE1"]));
            pending.Add(request["PENDING"]);
            enabled.Add(request["ENABLED"]);
            active.Add(request["ACTIVE"]);
        }
        ModuleInstance priority = b.Add(PriorityModule.Value, "priority", ("ACTIVE", Sig.Concat(active)));
        ModuleInstance vector = b.Add(VectorModule.Value, "vector", ("LINE", priority["LINE"]), ("ANY", priority["ANY"]), ("SECOND", second));

        // Inside the chip yes is + and no is -; a program reads + and 0.
        Sig zero = b.Const(0, 1);
        Sig pendingWord = b.Gate(Gates.Max, "pending_word", Sig.Concat(pending), zero);
        Sig enableWord = b.Gate(Gates.Max, "enable_word", Sig.Concat(enabled), zero);
        Sig current = Sig.Concat(vector["CURRENT"], b.Const(0, 5));
        // 2026-12-26: three drivers for each trit were a load on the bus of every other chip.
        // b.DriveBus("drive_pending", bus, access["READ0"], pendingWord);
        // b.DriveBus("drive_enable", bus, access["READ1"], enableWord);
        // b.DriveBus("drive_current", bus, access["READ2"], current);
        Sig answer = b.Pick("answer", access["READ0"], b.Pick("enable_or_current", access["READ1"], current, enableWord), pendingWord);
        b.DriveBus("drive_data", bus, b.Or("reads", access["READ0"], access["READ1"], access["READ2"]), b.Gate(Gates.Buf, "amplifier", answer));
        b.Output("IRQ", b.Or("any_request", priority["ANY"], requestIn), NetRole.Control, true);
        b.Output("VEC", b.Pick("own_or_behind", priority["ANY"], vectorIn, vector["VECTOR"]), NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreateRequest()
    {
        ModuleBuilder b = new ModuleBuilder("InterruptLine")
        {
            Title = "Interrupt line",
            Summary = "The latch and the enable switch of one line.",
            Doc = "Next pending = request, or (pending and not acknowledged). The request comes last in this formula, so it wins against an acknowledge in the same cycle.",
        };
        Sig line = b.Input("LINE", 1, NetRole.Control, true);
        Sig data = b.Input("DATA", 1, NetRole.Data, true);
        Sig acknowledge = b.Input("ACKNOWLEDGE", 1, NetRole.Control, true);
        Sig loadEnable = b.Input("LOAD_ENABLE", 1, NetRole.Control, true);
        Sig pending = b.Wire("pending_now", 1, NetRole.Control, true);
        Sig keep = b.Gate(Gates.Nand2, "not_acknowledged", acknowledge, data);
        Sig next = b.Or("next", line, b.And("still_pending", pending, keep));
        b.Drive(pending, b.Reg("pending", next, resetTo: -1));
        Sig enabled = b.Reg("enabled", data, loadEnable, resetTo: -1);
        b.Output("PENDING", pending, NetRole.Control, true);
        b.Output("ENABLED", enabled, NetRole.Control, true);
        b.Output("ACTIVE", b.And("active", pending, enabled), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateTrio()
    {
        ModuleBuilder b = new ModuleBuilder("FirstOfThree")
        {
            Title = "First of three",
            Summary = "Names the first of three yes-or-no signals that is +.",
            Doc = "The answer is one trit: - for the first signal, 0 for the second, + for the third. If none is +, ANY is - and the trit means nothing.",
        };
        Sig signals = b.Input("X", 3, NetRole.Control, true);
        Sig secondOrThird = b.Pick("second_or_third", signals[1], b.Const(1, 1), b.Const(0, 1));
        b.Output("FIRST", b.Pick("first", signals[0], secondOrThird, b.Const(-1, 1)), NetRole.Control, false);
        b.Output("ANY", b.Or("any", signals[0], signals[1], signals[2]), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreatePriority()
    {
        ModuleBuilder b = new ModuleBuilder("InterruptPriority")
        {
            Title = "Priority encoder",
            Summary = "Finds the lowest of nine active lines.",
            Doc = "Nine lines are three groups of three. Each group names its own first line with one trit, the same circuit then names the first group that has any, and a selector passes that group's answer. "
                + "The two trits together are the line number, counted from -4 to 4. Two trits for nine lines leave no code unused; binary needs four bits.",
        };
        Sig active = b.Input("ACTIVE", Lines, NetRole.Control, true);
        ModuleInstance[] groups = Enumerable.Range(0, 3)
            .Select((int i) => b.Add(TrioModule.Value, "lines" + (3 * i), ("X", active[(3 * i)..((3 * i) + 3)])))
            .ToArray();
        ModuleInstance top = b.Add(TrioModule.Value, "groups", ("X", Sig.Concat(groups.Select((ModuleInstance g) => g["ANY"]))));
        Sig low = b.Gate(Gates.Mux3, "within_group", top["FIRST"], groups[0]["FIRST"], groups[1]["FIRST"], groups[2]["FIRST"]);
        b.Output("LINE", Sig.Concat(low, top["FIRST"]), NetRole.Control);
        b.Output("ANY", top["ANY"], NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateVector()
    {
        return Logic.Synthesize(
            "InterruptVector",
            [new LogicPort("LINE", 2), new LogicPort("ANY", 1, true), new LogicPort("SECOND", 1, true)],
            [new LogicPort("VECTOR", 4, false, NetRole.Data), new LogicPort("CURRENT", 4, false, NetRole.Data)],
            (int[] x) =>
            {
                int line = x[0] + (x[2] > 0 ? 13 : 4);
                return x[1] > 0 ? [-10 - line, line] : [null, -1];
            },
            "Vector encoder",
            "Turns the winning line into its vector number, -10 - line, and into the value of the CURRENT port.",
            "Vectors -10 to -18 belong to the nine lines of the first chip, -19 to -27 to those of the second. CURRENT is the plain line number, or -1 when no enabled line is waiting. When nothing is waiting the vector does not matter, and that freedom saves a few gates.");
    }
}

/// <summary>What every port chip needs: which of its first three registers is read or written now.</summary>
internal static class PortAccess
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("PortAccess")
        {
            Title = "Port access",
            Summary = "Decodes reads and writes of a chip's registers 0, 1 and 2.",
            Doc = "A device owns nine ports, base - 4 to base + 4, and the two lowest address trits say which one directly. "
                + "RW is one trit: + reads, - writes. A read holds the bus as long as the transaction lasts; a write takes effect only once, in the cycle in which READY is +.",
        };
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        // 2026-12-26: one reader on the wire that all chips share, not two.
        Sig direction = b.Gate(Gates.Buf, "direction_amplifier", b.Input("RW", 1, NetRole.Control));
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig reads = b.And("reads", select, b.Gate(Gates.IsPlus, "is_read", direction));
        Sig writes = b.And("writes", select, b.Gate(Gates.Nti, "is_write", direction), ready);
        Sig lowZero = b.Gate(Gates.IsZero, "low_zero", register[0]);
        Sig highZero = b.Gate(Gates.IsZero, "high_zero", register[1]);
        Sig[] match =
        [
            b.And("is0", lowZero, highZero),
            b.And("is1", b.Gate(Gates.IsPlus, "low_plus", register[0]), highZero),
            b.And("is2", b.Gate(Gates.Nti, "low_minus", register[0]), b.Gate(Gates.IsPlus, "high_plus", register[1])),
        ];
        for (int i = 0; i < 3; i++)
        {
            b.Output("READ" + i, b.And("read" + i, reads, match[i]), NetRole.Control, true);
            b.Output("WRITE" + i, b.And("write" + i, writes, match[i]), NetRole.Control, true);
        }
        return b.Build();
    }
}
