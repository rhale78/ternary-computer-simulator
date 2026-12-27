using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;

namespace TernarySim.Hardware.Chips;

/// <summary>U10: counts clock cycles down and asks for an interrupt at zero.</summary>
internal static class TimerChip
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    /// <summary>A -> S = A - 1.</summary>
    public static readonly Lazy<ModuleDef> Down = new(CreateDown);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("Timer")
        {
            PinDocs = PinTexts.Of("Timer"),
            Title = "Interval timer",
            Summary = "An 18-trit counter that runs down once per clock cycle and pulses the interrupt line whenever it gets to zero.",
            Doc = "The operating system uses it to take the processor away from one program and give it to the next.\n\n"
                + "COUNT goes down by one per cycle. When the next value would no longer be positive, RELOAD is loaded instead and TICK is + for exactly one cycle, so the period is RELOAD cycles without any drift. "
                + "Counting down needs no comparison with a limit: the end is where the sign changes, and the sign finder sees that.\n\n"
                + "Writing + to CONTROL loads COUNT and starts it, 0 stops it. With a period of 0 or less it stands still.",
        };
        b.ShareClock(oneInput: true);
        b.BufferReset();
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        Sig direction = b.Input("RW", 1, NetRole.Control);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig bus = b.InOut("D", 18);
        // 2026-12-26: one reader for each trit of the data bus, which all chips share.
        Sig written = b.Gate(Gates.Buf, "data_amplifier", bus);
        ModuleInstance access = b.Add(PortAccess.Module.Value, "access",
            ("REG", register), ("SELECT", select), ("RW", direction), ("READY", ready));

        Sig reload = b.Reg("reload", written, access["WRITE1"], resetTo: 0);
        Sig hasPeriod = b.Gate(Gates.IsPlus, "has_period", b.Add(Words.Sign(18), "period_sign", ("A", reload))["S"]);
        Sig period = b.Gate(Gates.Gate0, "period", hasPeriod, reload);

        Sig startValue = b.Add(Words.Sign(18), "control_sign", ("A", written))["S"];
        Sig turnsOn = b.Gate(Gates.IsPlus, "turns_on", startValue);
        Sig running = b.Reg("running", turnsOn, access["WRITE2"], resetTo: -1);
        Sig starts = b.And("starts", access["WRITE2"], turnsOn);

        Sig count = b.Wire("count_now", 18);
        Sig less = b.Named("one_less", b.Add(Down.Value, "subtract_one", ("A", count))["S"]);
        Sig left = b.Add(Words.Sign(18), "left_sign", ("A", less))["S"];
        Sig counts = b.And("counts", running, hasPeriod, b.Not("not_written", access["WRITE2"]));
        Sig tick = b.And("tick", counts, b.Not("at_end", b.Gate(Gates.IsPlus, "some_left", left)));
        Sig load = b.Or("load", starts, tick);
        Sig next = b.Pick("next", load, less, period);
        b.Drive(count, b.Reg("count", next, b.Or("changes", counts, starts), resetTo: 0));

        // 2026-12-26: one driver for both. Every driver more makes the data wires slower for the whole board.
        b.DriveBus("drive_data", bus, b.Or("reads", access["READ0"], access["READ1"]), b.Gate(Gates.Buf, "amplifier", b.Pick("chosen", access["READ0"], reload, count)));
        b.DriveBus("drive_control", bus[0], access["READ2"], b.Gate(Gates.Max, "control_word", running, b.Const(0, 1)));
        b.Output("TICK", tick, NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateDown()
    {
        ModuleBuilder b = new ModuleBuilder("SubtractOne18")
        {
            Title = "Subtract one",
            Summary = "Takes 1 away from a word with one half adder per trit.",
            Doc = "The same chain of half adders that adds one, only the first carry is - instead of +. There is no borrow to invent: a carry in balanced ternary can be negative.",
        };
        Sig number = b.Input("A", 18);
        Sig carry = b.Const(-1, 1);
        List<Sig> sums = new List<Sig>();
        for (int i = 0; i < 18; i++)
        {
            sums.Add(b.Gate(Gates.Sum, "sum" + i, number[i], carry));
            if (i < 17)
            {
                carry = b.Gate(Gates.Cons, "carry" + i, number[i], carry);
            }
        }
        b.Output("S", Sig.Concat(sums));
        return b.Build();
    }
}
