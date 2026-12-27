using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>U17: three counters for programs.</summary>
internal static class CounterChip
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    /// <summary>The counters by place, as parts of the chip.</summary>
    public static readonly IReadOnlyList<string> Names = ["counter_minus", "counter_zero", "counter_plus"];

    /// <summary>COUNTS, STARTS, PERIOD(18) -> COUNT(18), ENDS. U23 divides the clock with it.</summary>
    public static ModuleDef Count => CountModule.Value;

    private const int Word = 18;

    private static readonly Lazy<ModuleDef> AccessModule = new(CreateAccess);
    private static readonly Lazy<ModuleDef> CounterModule = new(CreateCounter);
    private static readonly Lazy<ModuleDef> SettingsModule = new(CreateSettings);
    private static readonly Lazy<ModuleDef> EdgeModule = new(CreateEdge);
    private static readonly Lazy<ModuleDef> CountModule = new(CreateCount);
    private static readonly Lazy<ModuleDef> PulseModule = new(CreatePulse);
    private static readonly Lazy<ModuleDef> EndsModule = new(CreateEnds);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("Counters")
        {
            PinDocs = PinTexts.Of("Counters"),
            Title = "Three counters",
            Summary = "Three 18-trit counters that measure time, count pulses and make pulses, while the processor does something else.",
            Doc = "The timer U10 belongs to the operating system. These three belong to programs, in the tradition of the 8253 of the first PCs.\n\n"
                + "Each counter runs down from RELOAD and starts again, or stops when MODE says once. What makes it step is one trit of MODE: the clock, a rising edge on its pin IN, or the end of the counter before it. "
                + "So two counters in a row reach up to 193,710,244 times further than one.\n\n"
                + "Its pin OUT is + while COUNT is greater than COMPARE and - while it is not. That makes pulses of any width without any work for the processor. At rest it is 0: a motor or a lamp can tell off from low.\n\n"
                + "CHANNEL names the counter that the other registers belong to: one trit for three counters. ENDED has a trit for each of them, so one read tells everything.",
        };
        b.ShareClock();
        b.BufferReset();
        // The board's address and data wires have to charge one gate each here instead of dozens; without that the whole machine would have to slow down.
        Sig register = b.Gate(Gates.Buf, "register_amplifier", b.Input("REG", 2, NetRole.Address));
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        Sig direction = b.Input("RW", 1, NetRole.Control);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig bus = b.InOut("D", Word);
        Sig written = b.Gate(Gates.Buf, "data_amplifier", bus);
        Sig incoming = b.Input("IN", 3);
        ModuleInstance access = b.Add(AccessModule.Value, "access", ("REG", register), ("SELECT", select), ("RW", direction), ("READY", ready));
        Sig channel = b.Reg("channel", written[0], access["WRITE_CHANNEL"], resetTo: 0);
        Sig[] chosen = [b.Gate(Gates.Nti, "is_minus", channel), b.Gate(Gates.IsZero, "is_zero", channel), b.Gate(Gates.IsPlus, "is_plus", channel)];
        Sig ended = b.Wire("just_ended", 3, NetRole.Control, true);
        ModuleInstance[] counters = Enumerable.Range(0, 3).Select((int i) => b.Add(CounterModule.Value, Names[i],
            ("D", written), ("CHOSEN", chosen[i]), ("WRITE_RELOAD", access["WRITE_RELOAD"]), ("WRITE_COMPARE", access["WRITE_COMPARE"]), ("WRITE_MODE", access["WRITE_MODE"]),
            ("IN", incoming[i]), ("BEFORE_ENDED", ended[(i + 2) % 3]))).ToArray();
        Sig All(string port)
        {
            return Sig.Concat(counters.Select((ModuleInstance c) => c[port]));
        }
        b.Drive(ended, All("JUST_ENDED"));
        ModuleInstance ends = b.Add(EndsModule.Value, "ends", ("ENDS", All("ENDS")), ("ASKS", All("ASKS")), ("D", written[0..3]), ("ACKNOWLEDGE", access["ACKNOWLEDGE"]));

        Sig OfChannel(string port)
        {
            return b.Gate(Gates.Mux3, "chosen_" + port.ToLowerInvariant(), channel, counters[0][port], counters[1][port], counters[2][port]);
        }
        Sig nothing = b.Const(0, Word);
        ModuleInstance word = b.Add(RegisterSelector.For(Word), "chosen_register", ("REG", register),
            (RegisterSelector.Port(-4), nothing), (RegisterSelector.Port(-3), nothing), (RegisterSelector.Port(-2), nothing),
            (RegisterSelector.Port(-1), b.Widen(ends["ENDED"], Word)), (RegisterSelector.Port(0), b.Widen(channel, Word)),
            (RegisterSelector.Port(1), OfChannel("COUNT")), (RegisterSelector.Port(2), OfChannel("RELOAD")), (RegisterSelector.Port(3), OfChannel("COMPARE")),
            (RegisterSelector.Port(4), b.Widen(OfChannel("MODE"), Word)));
        b.DriveBus("drive_data", bus, access["READS"], word["Q"]);
        b.Output("OUT", All("OUT"), NetRole.Data);
        b.Output("IRQ", ends["IRQ"], NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateAccess()
    {
        ModuleBuilder b = new ModuleBuilder("CounterAccess")
        {
            Title = "Access to the counters",
            Summary = "Tells reads from writes and finds the register that a write is meant for.",
            Doc = "The registers are ENDED -1, CHANNEL 0, COUNT 1, RELOAD 2, COMPARE 3 and MODE 4. COUNT can only be read: a counter starts from RELOAD.\n\n"
                + "A read holds the bus as long as the transaction lasts. A write takes effect only once, in the cycle in which READY is +.",
        };
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        // 2026-12-26: one reader on the wire that all chips share, not two.
        Sig direction = b.Gate(Gates.Buf, "direction_amplifier", b.Input("RW", 1, NetRole.Control));
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        b.Output("READS", b.And("reads", select, b.Gate(Gates.IsPlus, "is_read", direction)), NetRole.Control, true);
        Sig writes = b.And("writes", select, b.Gate(Gates.Nti, "is_write", direction), ready);
        Sig lowMinus = b.Gate(Gates.Nti, "low_minus", register[0]);
        Sig lowZero = b.Gate(Gates.IsZero, "low_zero", register[0]);
        Sig lowPlus = b.Gate(Gates.IsPlus, "low_plus", register[0]);
        Sig highZero = b.Gate(Gates.IsZero, "high_zero", register[1]);
        Sig highPlus = b.Gate(Gates.IsPlus, "high_plus", register[1]);
        void Write(string name, Sig low, Sig high)
        {
            b.Output(name, b.And(name.ToLowerInvariant(), writes, low, high), NetRole.Control, true);
        }
        Write("ACKNOWLEDGE", lowMinus, highZero);
        Write("WRITE_CHANNEL", lowZero, highZero);
        Write("WRITE_RELOAD", lowMinus, highPlus);
        Write("WRITE_COMPARE", lowZero, highPlus);
        Write("WRITE_MODE", lowPlus, highPlus);
        return b.Build();
    }

    private static ModuleDef CreateCounter()
    {
        ModuleBuilder b = new ModuleBuilder("CounterUnit")
        {
            Title = "Counter",
            Summary = "One of the three counters: its settings, what makes it step, the count and the pulse.",
            Doc = "The three-way selector in the middle is the whole choice of what to count. SOURCE is one trit: at 0 the counter steps in every clock cycle, at + when a rising edge has come in, at - when the counter before it has ended.\n\n"
                + "The news of an end goes to the next counter through a flip-flop, so that one steps a cycle later. Without it the three counters, which stand in a ring, would form a loop of gates that never settles.\n\n"
                + "A step counts only while the counter runs and has a period. Writing MODE does not disturb it. Only a start from standstill loads COUNT.",
        };
        b.BufferReset();
        Sig data = b.Input("D", Word);
        Sig chosen = b.Input("CHOSEN", 1, NetRole.Control, true);
        string[] writes = ["WRITE_RELOAD", "WRITE_COMPARE", "WRITE_MODE"];
        (string Port, Sig Value)[] mine = writes.Select((string name) => (name, b.And("my_" + name.ToLowerInvariant(), chosen, b.Input(name, 1, NetRole.Control, true)))).ToArray();
        Sig incoming = b.Input("IN");
        Sig before = b.Input("BEFORE_ENDED", 1, NetRole.Control, true);

        Sig ends = b.Wire("ends", 1, NetRole.Control, true);
        ModuleInstance settings = b.Add(SettingsModule.Value, "settings", [("D", data), ("ENDS", ends), .. mine]);
        Sig rises = b.Add(EdgeModule.Value, "edge", ("IN", incoming))["RISES"];
        Sig step = b.Gate(Gates.Mux3, "step", settings["SOURCE"], before, b.Const(1, 1), rises);
        Sig counts = b.And("counts", settings["ACTIVE"], step);
        ModuleInstance count = b.Add(CountModule.Value, "count", ("COUNTS", counts), ("STARTS", settings["STARTS"]), ("PERIOD", settings["PERIOD"]));
        b.Drive(ends, count["ENDS"]);
        b.Output("COUNT", count["COUNT"], NetRole.Data);
        b.Output("RELOAD", settings["RELOAD"], NetRole.Data);
        b.Output("COMPARE", settings["COMPARE"], NetRole.Data);
        b.Output("MODE", settings["MODE"], NetRole.Control);
        b.Output("ASKS", settings["ASKS"], NetRole.Control, true);
        b.Output("ENDS", ends, NetRole.Control, true);
        b.Output("JUST_ENDED", b.Reg("just_ended", ends, resetTo: -1), NetRole.Control, true);
        b.Output("OUT", b.Add(PulseModule.Value, "pulse", ("COUNT", count["COUNT"]), ("COMPARE", settings["COMPARE"]), ("ACTIVE", settings["ACTIVE"]))["OUT"], NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreateSettings()
    {
        ModuleBuilder b = new ModuleBuilder("CounterSettings")
        {
            Title = "Settings of a counter",
            Summary = "Keeps RELOAD, COMPARE and the four trits of MODE.",
            Doc = "MODE has one trit per question. Trit 0: does it run? Trit 1: only once? Trit 2: what does it count? Trit 3: does it ask for an interrupt at the end?\n\n"
                + "RUNNING is the only one that the counter changes by itself: when it is to run once, the end switches it off. A program that writes MODE in the same cycle has the last word. STARTS is + only when a counter that stood still is switched on, so the other trits can be changed without a dent in the pulses.\n\n"
                + "A period of 0 or less would never end, so the counter then stands still: ACTIVE is + only when it runs and has a period.",
        };
        b.ShareClock();
        b.BufferReset();
        Sig data = b.Input("D", Word);
        Sig writeReload = b.Input("WRITE_RELOAD", 1, NetRole.Control, true);
        Sig writeCompare = b.Input("WRITE_COMPARE", 1, NetRole.Control, true);
        Sig writeMode = b.Input("WRITE_MODE", 1, NetRole.Control, true);
        Sig ends = b.Input("ENDS", 1, NetRole.Control, true);

        Sig reload = b.Reg("reload", data, writeReload, resetTo: 0);
        Sig hasPeriod = b.Gate(Gates.IsPlus, "has_period", b.Add(Words.Sign(Word), "period_sign", ("A", reload))["S"]);
        Sig turnsOn = b.Gate(Gates.IsPlus, "turns_on", data[0]);
        Sig once = b.Reg("once", b.Gate(Gates.IsPlus, "once_on", data[1]), writeMode, resetTo: -1);
        Sig source = b.Reg("source", data[2], writeMode, resetTo: 0);
        Sig asks = b.Reg("asks", b.Gate(Gates.IsPlus, "asks_on", data[3]), writeMode, resetTo: -1);
        Sig running = b.Wire("running_now", 1, NetRole.Control, true);
        Sig stays = b.And("goes_on", running, b.Gate(Gates.Nand2, "not_over", ends, once));
        b.Drive(running, b.Reg("running", b.Pick("next_running", writeMode, stays, turnsOn), resetTo: -1));

        // Inside the chip yes is + and no is -; a program reads + and 0.
        Sig answers = b.Gate(Gates.Max, "mode_word", Sig.Concat(running, once, asks), b.Const(0, 1));
        b.Output("RELOAD", reload, NetRole.Data);
        b.Output("PERIOD", b.Gate(Gates.Gate0, "period", hasPeriod, reload), NetRole.Data);
        b.Output("COMPARE", b.Reg("compare", data, writeCompare, resetTo: 0), NetRole.Data);
        b.Output("SOURCE", source, NetRole.Control);
        b.Output("ASKS", asks, NetRole.Control, true);
        b.Output("ACTIVE", b.And("active", running, hasPeriod), NetRole.Control, true);
        b.Output("STARTS", b.And("starts", writeMode, turnsOn, b.Gate(Gates.Sti, "stands", running)), NetRole.Control, true);
        b.Output("MODE", Sig.Concat(answers[0], answers[1], source, answers[2]), NetRole.Control);
        return b.Build();
    }

    private static ModuleDef CreateEdge()
    {
        ModuleBuilder b = new ModuleBuilder("CounterEdge")
        {
            Title = "Edge finder",
            Summary = "Brings the wire IN in step with the clock and gives one pulse for every rising edge.",
            Doc = "Two flip-flops in a row take the level over from the world outside, which does not know the clock, and a third one remembers how it was a cycle earlier. RISES is + when the level is + now and was not + before.\n\n"
                + "Both ways to + count, from 0 and from -. The way from - to 0 does not. An edge is seen two cycles after it happened, and a pulse must last a whole cycle to be seen at all.",
        };
        Sig incoming = b.Input("IN");
        Sig first = b.Reg("first", incoming, resetTo: 0);
        Sig second = b.Reg("second", first, resetTo: 0);
        Sig before = b.Reg("before", second, resetTo: 0);
        b.Output("RISES", b.And("rises", b.Gate(Gates.IsPlus, "is_plus", second), b.Gate(Gates.Pti, "was_not_plus", before)), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateCount()
    {
        ModuleBuilder b = new ModuleBuilder("CountDown")
        {
            Title = "Count",
            Summary = "An 18-trit register that goes down by one with every step and begins again at the end.",
            Doc = "It works like the timer U10. When the next value would no longer be positive, PERIOD is loaded instead and ENDS is + for this one cycle, so a period takes exactly RELOAD steps.\n\n"
                + "Counting down needs no comparison with a limit: the end is where the sign changes, and the sign finder sees that. STARTS loads PERIOD at any time.",
        };
        b.BufferReset();
        Sig counts = b.Input("COUNTS", 1, NetRole.Control, true);
        Sig starts = b.Input("STARTS", 1, NetRole.Control, true);
        Sig period = b.Input("PERIOD", Word);
        Sig count = b.Wire("count_now", Word);
        Sig less = b.Named("one_less", b.Add(TimerChip.Down.Value, "subtract_one", ("A", count))["S"]);
        Sig left = b.Add(Words.Sign(Word), "left_sign", ("A", less))["S"];
        Sig ends = b.And("ends", counts, b.Not("at_end", b.Gate(Gates.IsPlus, "some_left", left)));
        Sig next = b.Pick("next", b.Or("load", starts, ends), less, period);
        b.Drive(count, b.Reg("count", next, b.Or("changes", counts, starts), resetTo: 0));
        b.Output("COUNT", count, NetRole.Data);
        b.Output("ENDS", ends, NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreatePulse()
    {
        ModuleBuilder b = new ModuleBuilder("PulseWidth")
        {
            Title = "Pulse",
            Summary = "OUT is + while COUNT is greater than COMPARE, - while it is not, and 0 while the counter stands still.",
            Doc = "COUNT runs from RELOAD down to 1. So OUT is + for the first RELOAD - COMPARE steps of each period and - for the rest: COMPARE sets the width of the pulse, RELOAD how often it comes.\n\n"
                + "Greater means that COUNT - COMPARE is positive. The sign finder for sums sees that without subtracting. "
                + "The yes-or-no answer has the levels + and - already, and a zero gate makes the pin 0 while the counter rests.",
        };
        Sig count = b.Input("COUNT", Word);
        Sig compare = b.Input("COMPARE", Word);
        Sig active = b.Input("ACTIVE", 1, NetRole.Control, true);
        Sig sign = b.Add(Words.SumSign(Word), "difference_sign", ("A", count), ("B", b.Gate(Gates.Sti, "minus_compare", compare)))["S"];
        b.Output("OUT", b.Gate(Gates.Gate0, "pin", active, b.Gate(Gates.IsPlus, "is_greater", sign)), NetRole.Data, false);
        return b.Build();
    }

    private static ModuleDef CreateEnds()
    {
        ModuleBuilder b = new ModuleBuilder("CounterEnds")
        {
            Title = "Ends",
            Summary = "Remembers which counters have come to their end, and asks for an interrupt for those that may.",
            Doc = "Next = ends now, or (ended before and not acknowledged). The new end comes last in this formula, so an acknowledge in the same cycle cannot take it away.\n\n"
                + "The interrupt line is held as long as there is an end that nobody has acknowledged. So it does not matter if the processor is busy with something else for a while.",
        };
        Sig ends = b.Input("ENDS", 3, NetRole.Control, true);
        Sig asks = b.Input("ASKS", 3, NetRole.Control, true);
        Sig data = b.Input("D", 3);
        Sig acknowledge = b.Input("ACKNOWLEDGE", 1, NetRole.Control, true);
        Sig ended = b.Wire("ended_now", 3, NetRole.Control, true);
        Sig keep = b.Gate(Gates.Nand2, "not_acknowledged", acknowledge, b.Gate(Gates.IsPlus, "named", data));
        b.Drive(ended, b.Reg("ended", b.Gate(Gates.Or2, "next", ends, b.Gate(Gates.And2, "still_there", ended, keep)), resetTo: -1));
        Sig asking = b.Gate(Gates.And2, "asking", ended, asks);
        b.Output("ENDED", b.Gate(Gates.Max, "ended_word", ended, b.Const(0, 1)), NetRole.Data, false);
        b.Output("IRQ", b.Or("request", asking[0], asking[1], asking[2]), NetRole.Control, true);
        return b.Build();
    }
}
