using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>U15: sends and receives trytes one trit after another over a single wire each way.</summary>
internal static class SerialChip
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    /// <summary>J9. The far end of the cable is not part of the machine, so it is played by a behaviour.</summary>
    public static readonly MacroDef Socket = new MacroDef("SerialSocket", PinTexts.Describe("SerialSocket",
    [
        new PortDef("TX", PortDirection.In),
        new PortDef("RATE", PortDirection.In, 9),
        new PortDef("RX", PortDirection.Out),
        new PortDef("SENSE", PortDirection.Out),
    ]), ["TX", "RATE"])
    {
        Title = "Serial socket and cable",
        Summary = "Two signal wires, one in each direction, and a third that tells what is plugged in.",
        Doc = "TX leads out and RX leads in. SENSE is - with nothing plugged in, 0 with a loopback plug, which joins TX to RX, and + with a cable to another computer.\n\n"
            + "This is the edge of the simulated machine. The block plays the characters that come from the other computer on RX, one after another, and writes down what it hears on TX.\n\n"
            + "The nine RATE wires exist only here. A real cable does not have them: the people at both ends agree on a rate beforehand and set it by hand, and if they do not, both see garbage. "
            + "The simulated far end looks at the rate of this chip, so it always speaks at the right speed.",
    };

    private const int CounterTrits = 3;

    private static readonly Lazy<ModuleDef> AccessModule = new(CreateAccess);
    private static readonly Lazy<ModuleDef> SettingsModule = new(CreateSettings);
    private static readonly Lazy<ModuleDef> SenderModule = new(CreateSender);
    private static readonly Lazy<ModuleDef> ReceiverModule = new(CreateReceiver);
    private static readonly Lazy<ModuleDef> QueueModule = new(CreateQueue);
    private static readonly Lazy<ModuleDef> PlaceModule = new(CreatePlace);
    private static readonly Lazy<ModuleDef> QueueCountModule = new(CreateQueueCount);
    internal static readonly Lazy<ModuleDef> ErrorModule = new(CreateErrorCounter);
    private static readonly Lazy<ModuleDef> ErrorNextModule = new(CreateErrorNext);
    private static readonly Lazy<ModuleDef> RateCounterModule = new(CreateRateCounter);
    private static readonly Lazy<ModuleDef> SubtractModule = new(CreateSubtract);
    private static readonly Lazy<ModuleDef> TritCountModule = new(CreateTritCount);
    private static readonly Lazy<ModuleDef> TritCountLessModule = new(CreateTritCountLess);
    private static readonly Lazy<ModuleDef> CheckModule = new(CreateCheck);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("SerialPort")
        {
            PinDocs = PinTexts.Of("SerialPort"),
            Title = "Serial port",
            Summary = "Sends and receives trytes one trit after another, so that a single wire in each direction joins two computers.",
            Doc = "Inside the machine nine wires carry a tryte at once. Over a distance wires are expensive, so here the trits queue up and take turns on one wire. "
                + "There is no clock wire either: the receiver has to find out by itself where a character begins and when to look.\n\n"
                + "**A character** takes twelve trit times: the start `+`, nine data trits with the lowest first, a check trit that makes the sum of the ten trits 0 modulo 3, and the stop `0`. Between characters the wire rests at `0`. "
                + "Because the wire always comes from `0` and the start is `+`, there is always a rising edge to start from.\n\n"
                + "**What the third level buys.** Nine trits have 19,683 values, more than 14 bits (16,384). A binary line sends 14 bits, start, parity and stop as 17 bit times; here it takes 12. "
                + "A line has a limit on how often per second its level may change. Within that limit three levels say 1.58 times as much per change as two. "
                + "The price is distance: with the same voltages at the ends, the third level in the middle leaves only half as much room for noise between neighbours.\n\n"
                + "And the resting level is not one of the two busy ones: a cut wire is at `0` for ever, and nobody can mistake that for a character, because a character begins with `+`. "
                + "On a binary line, rest and a cut wire have to look like one of the two values, an endless row of ones or of zeros. "
                + "Only from a line at rest a cut wire cannot be told, here as there; that is what the SENSE wire is for.\n\n"
                + "**The registers.** DATA takes a tryte to send and gives the oldest one received. STATUS says how many wait, what the sender does and what is plugged in. "
                + "RATE is the length of a trit in clock cycles, CONTROL has the interrupt and the loopback switch, ERRORS counts what went wrong and forgets it when read.\n\n"
                + "With LOOPBACK on, the sender talks to the receiver inside the chip and the outgoing wire rests at `0`. A program can check everything but the cable that way.",
        };
        b.ShareClock(oneInput: true);
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        Sig direction = b.Input("RW", 1, NetRole.Control);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig bus = b.InOut("D", 9);
        Sig incoming = b.Input("RX");
        Sig sense = b.Input("SENSE");

        // 2026-12-26: one reader for each trit of the data bus, which all chips share.
        Sig written = b.Gate(Gates.Buf, "data_amplifier", bus);
        Sig registerNow = b.Gate(Gates.Buf, "register_amplifier", register);
        ModuleInstance access = b.Add(AccessModule.Value, "access", ("REG", registerNow), ("SELECT", select), ("RW", direction), ("READY", ready));
        ModuleInstance settings = b.Add(SettingsModule.Value, "settings", ("D", written), ("WRITE_RATE", access["WRITE_RATE"]), ("WRITE_CONTROL", access["WRITE_CONTROL"]));
        Sig rate = settings["RATE"];
        Sig loopback = settings["LOOPBACK"];

        ModuleInstance sender = b.Add(SenderModule.Value, "sender", ("D", written), ("WRITE", access["WRITE_DATA"]), ("RATE", rate));
        b.Output("TX", b.Gate(Gates.Gate0, "outgoing", b.Not("not_loopback", loopback), sender["LINE"]));

        Sig heard = b.Pick("heard", loopback, incoming, sender["LINE"]);
        ModuleInstance receiver = b.Add(ReceiverModule.Value, "receiver", ("LINE", heard), ("RATE", rate));
        ModuleInstance queue = b.Add(QueueModule.Value, "queue", ("NEW", receiver["TRYTE"]), ("PUSH", receiver["GOT"]), ("TAKE", access["TAKE"]));
        ModuleInstance wrong = b.Add(ErrorModule.Value, "wrong_checks", ("HIT", receiver["BAD"]), ("CLEAR", access["CLEAR"]));
        ModuleInstance lost = b.Add(ErrorModule.Value, "lost_trytes", ("HIT", queue["LOST"]), ("CLEAR", access["CLEAR"]));

        Sig plugged = b.Reg("sense", sense, resetTo: -1);
        Sig zeros = b.Const(0, 9);
        // 2026-12-26: a driver for every register was a load on the bus of all other chips. The selector needs no decoder.
        ModuleInstance chosen = b.Add(RegisterSelector.For(9), "chosen_register",
        [
            ("REG", registerNow), .. new[] { -4, -3, -2, -1 }.Select((int i) => (RegisterSelector.Port(i), zeros)),
            (RegisterSelector.Port(0), queue["FIRST"]), (RegisterSelector.Port(1), Sig.Concat(queue["COUNT"], sender["STATE"], plugged, zeros[0..5])), (RegisterSelector.Port(2), rate),
            (RegisterSelector.Port(3), Sig.Concat(b.Gate(Gates.Max, "control_word", Sig.Concat(settings["LISTEN"], loopback), b.Const(0, 1)), zeros[0..7])),
            (RegisterSelector.Port(4), Sig.Concat(wrong["COUNT"], lost["COUNT"], zeros[0..3])),
        ]);
        b.DriveBus("drive_data", bus, access["READS"], chosen["Q"]);
        b.Output("IRQ", b.And("request", settings["LISTEN"], queue["ANY"]), NetRole.Control, true);
        b.Output("RATE", rate);
        return b.Build();
    }

    private static ModuleDef CreateAccess()
    {
        ModuleBuilder b = new ModuleBuilder("SerialAccess")
        {
            Title = "Serial port access",
            Summary = "Decodes reads and writes of the five registers.",
            Doc = "The two lowest address trits name the register: 0 DATA, 1 STATUS, 2 RATE, 3 CONTROL, 4 ERRORS.\n\n"
                + "Two of the reads change something: DATA takes the tryte out of the queue and ERRORS starts counting again. A read may last several cycles, so that happens only in the one in which READY is +.",
        };
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        // 2026-12-26: one reader on the wire that all chips share, not two.
        Sig direction = b.Gate(Gates.Buf, "direction_amplifier", b.Input("RW", 1, NetRole.Control));
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig reads = b.And("reads", select, b.Gate(Gates.IsPlus, "is_read", direction));
        Sig writes = b.And("writes", select, b.Gate(Gates.Nti, "is_write", direction), ready);
        Sig lowMinus = b.Gate(Gates.Nti, "low_minus", register[0]);
        Sig lowZero = b.Gate(Gates.IsZero, "low_zero", register[0]);
        Sig lowPlus = b.Gate(Gates.IsPlus, "low_plus", register[0]);
        Sig highZero = b.Gate(Gates.IsZero, "high_zero", register[1]);
        Sig highPlus = b.Gate(Gates.IsPlus, "high_plus", register[1]);
        Sig data = b.And("is_data", lowZero, highZero);
        Sig rate = b.And("is_rate", lowMinus, highPlus);
        Sig control = b.And("is_control", lowZero, highPlus);
        Sig readData = b.And("read_data", reads, data);
        Sig readErrors = b.And("read_errors", reads, lowPlus, highPlus);
        void Export(string name, Sig value)
        {
            b.Output(name, value, NetRole.Control, true);
        }
        Export("READS", reads);
        Export("TAKE", b.And("take", readData, ready));
        Export("CLEAR", b.And("clear", readErrors, ready));
        Export("WRITE_DATA", b.And("write_data", writes, data));
        Export("WRITE_RATE", b.And("write_rate", writes, rate));
        Export("WRITE_CONTROL", b.And("write_control", writes, control));
        return b.Build();
    }

    private static ModuleDef CreateSettings()
    {
        ModuleBuilder b = new ModuleBuilder("SerialSettings")
        {
            Title = "Rate and switches",
            Summary = "Keeps the length of a trit and the two switches for interrupt and loopback.",
            Doc = "After a reset RATE is 81, a single + in trit 4: 5 MHz divided by 81 makes about 61,700 trits or 5,140 characters per second.\n\n"
                + "A program may set anything from 2 to 9841 cycles. A new RATE counts from the next trit on, so a character that is just coming in is spoiled; change it while the line rests.\n\n"
                + "Slower means a longer cable: a wire has to be charged through the resistance of the driver, and the longer it is, the longer the level takes to arrive.",
        };
        Sig bus = b.Input("D", 9);
        Sig writeRate = b.Input("WRITE_RATE", 1, NetRole.Control, true);
        Sig writeControl = b.Input("WRITE_CONTROL", 1, NetRole.Control, true);
        Sig low = b.Reg("rate_low", bus[0..4], writeRate, resetTo: 0);
        Sig middle = b.Reg("rate_81", bus[4], writeRate, resetTo: 1);
        Sig high = b.Reg("rate_high", bus[5..9], writeRate, resetTo: 0);
        b.Output("RATE", Sig.Concat(low, middle, high), NetRole.Data);
        b.Output("LISTEN", b.Reg("listen", b.Gate(Gates.IsPlus, "listen_on", bus[0]), writeControl, resetTo: -1), NetRole.Control, true);
        b.Output("LOOPBACK", b.Reg("loopback", b.Gate(Gates.IsPlus, "loopback_on", bus[1]), writeControl, resetTo: -1), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateSender()
    {
        ModuleBuilder b = new ModuleBuilder("SerialSender")
        {
            Title = "Sender",
            Summary = "Puts a tryte with start, check and stop on the outgoing wire, one trit after another.",
            Doc = "The processor writes into HOLD. As soon as the wire is free, start, data and check move together into the shift register. Its lowest trit is the wire; every RATE cycles everything moves down one place and a 0 follows from above. "
                + "After eleven moves only zeros are left, and the first of them is the stop trit.\n\n"
                + "HOLD is what lets characters follow each other without a gap. The program has twelve trit times to bring the next tryte, not just the moment in which the last one ends.\n\n"
                + "STATE tells the program in one trit how far things are: - HOLD is full, 0 there is room but the wire is still busy, + everything has been sent. Two bits would be needed for that in binary. Writing while HOLD is full replaces the tryte that waits there.",
        };
        Sig bus = b.Input("D", 9);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig rate = b.Input("RATE", 9);
        Sig full = b.Wire("hold_is_full", 1, NetRole.Control, true);
        Sig load = b.Wire("load", 1, NetRole.Control, true);
        Sig running = b.Wire("running", 1, NetRole.Control, true);

        Sig tick = b.Add(RateCounterModule.Value, "rate_counter", ("RATE", rate), ("START", load), ("RUN", running), ("TWICE", b.Const(-1, 1)))["TICK"];
        ModuleInstance count = b.Add(TritCountModule.Value, "trits_left", ("START", load), ("TICK", tick), ("DROP", b.Const(-1, 1)));
        b.Drive(running, count["RUNNING"]);

        Sig hold = b.Reg("hold", bus, write);
        Sig waits = b.And("still_waits", full, b.Not("not_loaded", load));
        b.Drive(full, b.Reg("hold_full", b.Or("next_full", write, waits), resetTo: -1));
        Sig free = b.Or("wire_is_free", b.Not("at_rest", running), b.And("ends", tick, count["LAST"]));
        b.Drive(load, b.And("loads", full, free));

        Sig check = b.Add(CheckModule.Value, "check", ("A", hold))["CHECK"];
        Sig shift = b.Wire("shift_now", 11);
        Sig moved = Sig.Concat(shift[1..11], b.Const(0, 1));
        Sig next = b.Pick("next", load, moved, Sig.Concat(b.Const(1, 1), hold, check));
        b.Drive(shift, b.Reg("shift", next, b.Or("moves", load, tick), resetTo: 0));

        b.Output("LINE", shift[0], NetRole.Data);
        Sig quiet = b.Pick("room", running, b.Const(1, 1), b.Const(0, 1));
        b.Output("STATE", b.Pick("state", full, quiet, b.Const(-1, 1)), NetRole.Flag, false);
        return b.Build();
    }

    private static ModuleDef CreateReceiver()
    {
        ModuleBuilder b = new ModuleBuilder("SerialReceiver")
        {
            Title = "Receiver",
            Summary = "Finds the beginning of a character on the wire, looks at the middle of each trit and checks the sum.",
            Doc = "The line changes whenever the other computer likes. The first flip-flop brings it in step with the clock of this one; the second remembers how it was a cycle earlier. Now + and before not + means: a start trit has just begun. "
                + "(A real chip puts one more flip-flop in front. One that is hit by a change exactly at its clock edge can hang between two levels for a moment, which is called metastability, and gets a cycle to make up its mind.)\n\n"
                + "From there the receiver only counts. After half a trit time it stands in the middle of the start trit, and then every RATE cycles in the middle of the next one. The middle is the safest place: "
                + "the two clocks are never exactly the same, and over twelve trits the small difference adds up. Looking at the middle, it may grow to half a trit, which allows about 4 percent.\n\n"
                + "If the first look finds no + any more, it was only a disturbance, and the receiver goes back to waiting.\n\n"
                + "**The check** grows along with the character: SUM is one trit and adds up modulo 3 whatever is sampled. It begins at -, so the start trit brings it to 0, and after a character without error it is 0 again. "
                + "Any single wrong trit changes the sum. A tryte with a wrong sum or without a 0 at its end never gets into the queue; it is only counted.",
        };
        Sig line = b.Input("LINE");
        Sig rate = b.Input("RATE", 9);
        Sig now = b.Reg("now", line, resetTo: 0);
        Sig before = b.Reg("before", now, resetTo: 0);
        Sig isPlus = b.Gate(Gates.IsPlus, "now_plus", now);
        Sig running = b.Wire("running", 1, NetRole.Control, true);
        Sig begins = b.And("begins", b.Not("waiting", running), isPlus, b.Not("was_not_plus", b.Gate(Gates.IsPlus, "before_plus", before)));

        Sig half = b.Wire("half_now", 1, NetRole.Control, true);
        Sig tick = b.Add(RateCounterModule.Value, "rate_counter", ("RATE", rate), ("START", begins), ("RUN", running), ("TWICE", half))["TICK"];
        Sig moves = b.Or("moves", begins, tick);
        b.Drive(half, b.Reg("half", begins, moves, resetTo: -1));
        Sig disturbance = b.And("only_a_disturbance", half, b.Not("no_start", isPlus));
        ModuleInstance count = b.Add(TritCountModule.Value, "trits_left", ("START", begins), ("TICK", tick), ("DROP", disturbance));
        b.Drive(running, count["RUNNING"]);

        Sig sampled = b.Wire("sampled_now", 10);
        b.Drive(sampled, b.Reg("sampled", Sig.Concat(sampled[1..10], now), tick));
        Sig sum = b.Wire("sum_now", 1);
        b.Drive(sum, b.Reg("sum", b.Pick("next_sum", begins, b.Gate(Gates.Sum, "add", sum, now), b.Const(-1, 1)), moves, resetTo: 0));

        Sig complete = b.And("complete", tick, count["LAST"]);
        Sig good = b.And("good", b.Gate(Gates.IsZero, "sum_is_0", sum), b.Gate(Gates.IsZero, "stop_is_0", now));
        b.Output("TRYTE", sampled[0..9], NetRole.Data);
        b.Output("GOT", b.And("got", complete, good), NetRole.Control, true);
        b.Output("BAD", b.And("bad", complete, b.Not("not_good", good)), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateRateCounter()
    {
        ModuleBuilder b = new ModuleBuilder("RateCounter")
        {
            Title = "Rate counter",
            Summary = "Gives a TICK every RATE clock cycles.",
            Doc = "It counts down like the interval timer: at the end it loads RATE again, so there is no drift. START loads it at once, so the first trit begins with the character and not with somebody else's beat.\n\n"
                + "The receiver needs half a trit once per character. In binary half of a number is a shift; in ternary a shift gives a third. The way out: while TWICE is + the counter takes 2 away per cycle instead of 1 and gets there in half the time.",
        };
        Sig rate = b.Input("RATE", 9);
        Sig start = b.Input("START", 1, NetRole.Control, true);
        Sig run = b.Input("RUN", 1, NetRole.Control, true);
        Sig twice = b.Input("TWICE", 1, NetRole.Control, true);
        Sig left = b.Wire("left_now", 9);
        Sig less = b.Named("less", b.Add(SubtractModule.Value, "subtract", ("A", left), ("TWICE", twice))["S"]);
        Sig sign = b.Add(Words.Sign(9), "less_sign", ("A", less))["S"];
        Sig tick = b.And("tick", run, b.Not("at_end", b.Gate(Gates.IsPlus, "some_left", sign)));
        Sig next = b.Pick("next", b.Or("load", start, tick), less, rate);
        b.Drive(left, b.Reg("left", next, b.Or("changes", start, run), resetTo: 0));
        b.Output("TICK", tick, NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateSubtract()
    {
        ModuleBuilder b = new ModuleBuilder("SubtractOneOrTwo9")
        {
            Title = "Subtract one or two",
            Summary = "Takes 1 away from a tryte, or 2 while TWICE is +.",
            Doc = "-2 is written -+ in balanced ternary: one 3 down and one 1 up. So for 2 the lowest place gets a + and the next one a -; for 1 the lowest place gets a -. "
                + "A yes-or-no wire already carries exactly these two values, so TWICE itself is what goes into the lowest place.\n\n"
                + "In the second place the - meets the carry from the first. That carry is then 0 or +, so the two together are at most one trit, and one SUM gate joins them without another carry.",
        };
        Sig number = b.Input("A", 9);
        Sig twice = b.Input("TWICE", 1, NetRole.Control, true);
        List<Sig> sums = new List<Sig> { b.Gate(Gates.Sum, "sum0", number[0], twice) };
        Sig carry = b.Gate(Gates.Sum, "carry_and_three", b.Gate(Gates.Cons, "carry0", number[0], twice), b.Gate(Gates.Gate0, "three", twice, b.Const(-1, 1)));
        for (int i = 1; i < 9; i++)
        {
            sums.Add(b.Gate(Gates.Sum, "sum" + i, number[i], carry));
            if (i < 8)
            {
                carry = b.Gate(Gates.Cons, "carry" + i, number[i], carry);
            }
        }
        b.Output("S", Sig.Concat(sums), NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreateTritCount()
    {
        ModuleBuilder b = new ModuleBuilder("SerialTritCount")
        {
            Title = "Trits left",
            Summary = "Counts the twelve trits of a character down to 0.",
            Doc = "START sets it to 12, each TICK takes one away, and at 0 the line rests. The shift register alone could not tell when a character is over: zeros are ordinary data here.\n\n"
                + "DROP sends it straight to 0. The receiver uses that when a start turns out to be a mere disturbance.",
        };
        Sig start = b.Input("START", 1, NetRole.Control, true);
        Sig tick = b.Input("TICK", 1, NetRole.Control, true);
        Sig drop = b.Input("DROP", 1, NetRole.Control, true);
        Sig left = b.Wire("left_now", CounterTrits);
        ModuleInstance less = b.Add(TritCountLessModule.Value, "one_less", ("LEFT", left));
        Sig after = b.Gate(Gates.Gate0, "after_tick", b.Not("goes_on", drop), less["LESS"]);
        Sig next = b.Pick("next", start, after, b.Const(SerialCable.FrameTrits, CounterTrits));
        b.Drive(left, b.Reg("left", next, b.Or("changes", start, tick), resetTo: 0));
        b.Output("RUNNING", less["RUNNING"], NetRole.Control, true);
        b.Output("LAST", less["LAST"], NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateTritCountLess()
    {
        return Logic.Synthesize(
            "SerialTritCountLess",
            [new LogicPort("LEFT", CounterTrits, false, NetRole.Data)],
            [new LogicPort("LESS", CounterTrits, false, NetRole.Data), new LogicPort("RUNNING", 1, true), new LogicPort("LAST", 1, true)],
            (int[] x) => x[0] is < 0 or > SerialCable.FrameTrits ? null : [x[0] == 0 ? null : x[0] - 1, x[0] > 0 ? 1 : -1, x[0] == 1 ? 1 : -1],
            "One trit less",
            "Takes one away from the number of trits left and tells whether any are left and whether this is the last.",
            "The number is never negative and never more than 12, so half of the 27 cases do not matter. That freedom makes the circuit smaller than a general subtractor.");
    }

    private static ModuleDef CreateCheck()
    {
        ModuleBuilder b = new ModuleBuilder("CheckTrit")
        {
            Title = "Check trit",
            Summary = "The trit that brings the sum of ten trits to 0 modulo 3.",
            Doc = "A SUM gate adds two trits and forgets the carry, which is addition modulo 3. Eight of them in a tree add nine trits, and the inverter turns the sum into what is missing.\n\n"
                + "The sender has all nine trits at once and uses a tree. The receiver gets them one after another and does the same with one gate and one flip-flop. Space or time: the result is the same.\n\n"
                + "It finds every single wrong trit, whichever way it went wrong. Of all other damage two thirds are found; the parity bit of a binary line finds half.",
        };
        Sig tryte = b.Input("A", 9);
        List<Sig> level = Enumerable.Range(0, 9).Select((int i) => tryte[i]).ToList();
        for (int row = 0; level.Count > 1; row++)
        {
            List<Sig> next = new List<Sig>();
            for (int i = 0; i < level.Count; i += 2)
            {
                next.Add(i + 1 < level.Count ? b.Gate(Gates.Sum, $"sum{row}_{i / 2}", level[i], level[i + 1]) : level[i]);
            }
            level = next;
        }
        b.Output("CHECK", b.Gate(Gates.Sti, "missing", level[0]), NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreateQueue()
    {
        ModuleBuilder b = new ModuleBuilder("SerialQueue")
        {
            Title = "Queue of three",
            Summary = "Keeps up to three received trytes until the processor takes them.",
            Doc = "Characters come when the other side sends them, not when the program has time. Three places give it three character times of grace, at the usual rate 2,900 clock cycles.\n\n"
                + "The oldest tryte is always in the first place. Taking it moves the others up, and a new one goes into the first place that is free after that. So taking and arriving in the same cycle get along, even when the queue is full.\n\n"
                + "If no place is free, the new tryte is lost and counted. The old ones stay: what a program has seen announced should also be there.",
        };
        Sig tryte = b.Input("NEW", 9);
        Sig push = b.Input("PUSH", 1, NetRole.Control, true);
        Sig take = b.Input("TAKE", 1, NetRole.Control, true);
        Sig[] values = Enumerable.Range(0, 3).Select((int i) => b.Wire("value" + i, 9)).ToArray();
        Sig[] used = Enumerable.Range(0, 3).Select((int i) => b.Wire("used" + i, 1, NetRole.Control, true)).ToArray();
        Sig pop = b.And("pop", take, used[0]);
        Sig nothing = b.Const(0, 9);
        Sig never = b.Const(-1, 1);
        Sig ahead = b.Const(1, 1);
        for (int i = 0; i < 3; i++)
        {
            ModuleInstance place = b.Add(PlaceModule.Value, "place" + (i + 1),
                ("NEW", tryte), ("PUSH", push), ("POP", pop), ("AHEAD", ahead),
                ("BEHIND", i < 2 ? values[i + 1] : nothing), ("BEHIND_USED", i < 2 ? used[i + 1] : never));
            b.Drive(values[i], place["VALUE"]);
            b.Drive(used[i], place["USED"]);
            ahead = place["STAYS"];
        }
        b.Output("FIRST", b.Gate(Gates.Gate0, "first", used[0], values[0]), NetRole.Data);
        b.Output("COUNT", b.Add(QueueCountModule.Value, "count", ("USED", Sig.Concat(used)))["COUNT"], NetRole.Data);
        b.Output("ANY", used[0], NetRole.Control, true);
        b.Output("LOST", b.And("lost", push, ahead), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreatePlace()
    {
        ModuleBuilder b = new ModuleBuilder("SerialQueuePlace")
        {
            Title = "Place in the queue",
            Summary = "Holds one tryte, moves up when the first one is taken, and accepts a new one when it is the first free place.",
            Doc = "STAYS says whether this place is occupied after a possible move. AHEAD is STAYS of the place before. A new tryte belongs here if the place before is occupied and this one is not. "
                + "Each place decides for itself with its neighbours' wires; there is no counter that could disagree with the contents.",
        };
        Sig tryte = b.Input("NEW", 9);
        Sig push = b.Input("PUSH", 1, NetRole.Control, true);
        Sig pop = b.Input("POP", 1, NetRole.Control, true);
        Sig ahead = b.Input("AHEAD", 1, NetRole.Control, true);
        Sig behind = b.Input("BEHIND", 9);
        Sig behindUsed = b.Input("BEHIND_USED", 1, NetRole.Control, true);
        Sig used = b.Wire("used_now", 1, NetRole.Control, true);
        Sig stays = b.Pick("stays", pop, used, behindUsed);
        Sig takes = b.And("takes", push, ahead, b.Not("is_free", stays));
        b.Drive(used, b.Reg("used", b.Or("next_used", stays, takes), resetTo: -1));
        b.Output("VALUE", b.Reg("value", b.Pick("next_value", takes, behind, tryte), b.Or("changes", takes, pop)), NetRole.Data);
        b.Output("USED", used, NetRole.Control, true);
        b.Output("STAYS", stays, NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateQueueCount()
    {
        return Logic.Synthesize(
            "SerialQueueCount",
            [new LogicPort("USED", 3, true)],
            [new LogicPort("COUNT", 2, false, NetRole.Data)],
            (int[] x) => T3.ToTernary(x[0], 3) switch
            {
                "TTT" => [0],
                "TT1" => [1],
                "T11" => [2],
                "111" => [3],
                _ => null,
            },
            "Trytes waiting",
            "Turns the three occupied signals into the number 0 to 3.",
            "The places fill from the front, so only four of the eight combinations can occur. The other four do not matter.");
    }

    private static ModuleDef CreateErrorCounter()
    {
        ModuleBuilder b = new ModuleBuilder("SerialErrorCounter")
        {
            Title = "Error counter",
            Summary = "Counts up to 13 and stays there until it is read.",
            Doc = "A counter that ran over would claim that nothing had happened. This one stops at 13, the largest number of three trits: \"13 or more\".\n\n"
                + "If a new error arrives in the very cycle in which the program reads the counter, it goes into the next count. So no error is ever forgotten.",
        };
        Sig hit = b.Input("HIT", 1, NetRole.Control, true);
        Sig clear = b.Input("CLEAR", 1, NetRole.Control, true);
        Sig count = b.Wire("count_now", CounterTrits);
        Sig kept = b.Gate(Gates.Gate0, "kept", b.Not("not_read", clear), count);
        Sig next = b.Add(ErrorNextModule.Value, "next", ("NOW", kept), ("HIT", hit))["NEXT"];
        b.Drive(count, b.Reg("count", next, resetTo: 0));
        b.Output("COUNT", count, NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreateErrorNext()
    {
        return Logic.Synthesize(
            "SerialErrorNext",
            [new LogicPort("NOW", CounterTrits, false, NetRole.Data), new LogicPort("HIT", 1, true)],
            [new LogicPort("NEXT", CounterTrits, false, NetRole.Data)],
            (int[] x) => x[0] < 0 ? null : [Math.Min(x[0] + (x[1] > 0 ? 1 : 0), SerialPort.MaxErrors)],
            "Next count",
            "Adds one for a new error, but never goes beyond 13.",
            "An ordinary adder would turn 13 + 1 into -13. Written as a truth table, 13 simply stays 13. Negative counts never occur, so their rows do not matter.");
    }
}

/// <summary>Connects the wires of the board to the cable of the computer object, which the fast engine uses too.</summary>
internal sealed class SerialSocketBehavior : IMacroBehavior
{
    private readonly SerialCable _cable;
    private MacroPort _sent = null!;
    private MacroPort _rate = null!;
    private MacroPort _received = null!;
    private MacroPort _sense = null!;

    public SerialSocketBehavior(Computer computer)
    {
        _cable = computer.Serial.Cable;
    }

    public void Bind(MacroPins pins)
    {
        _sent = pins["TX"];
        _rate = pins["RATE"];
        _received = pins["RX"];
        _sense = pins["SENSE"];
    }

    public void Evaluate()
    {
        _received.Drive(_cable.Level);
        _sense.Drive(_cable.Sense);
    }

    public void ClockEdge()
    {
        _cable.Step(_sent.Read(), _rate.Read());
    }
}
