using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>U23: date, time and one alarm.</summary>
internal static class ClockChip
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    /// <summary>The registers of a date, lowest first. The order is that of the comparison too, only the weekday takes no part in it.</summary>
    public static readonly IReadOnlyList<Field> Fields =
    [
        new Field("second", 1, 5, 0, 59), new Field("minute", 2, 5, 0, 59), new Field("hour", 3, 4, 0, 23), new Field("day", 4, 4, 1, null),
        new Field("weekday", -3, 3, 0, 6), new Field("month", -1, 3, 1, 12), new Field("year", -2, 8, 0, null),
    ];

    /// <summary>The way to the real computer is not part of the machine, so a behaviour plays it.</summary>
    public static readonly MacroDef Receiver = new MacroDef("TimeReceiver",
    [
        new PortDef("HOLD", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("TOUCHED", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("FOLLOW", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("TIME", PortDirection.In, TimeTrits),
        new PortDef("DATE", PortDirection.In, Word),
        new PortDef("LEADS", PortDirection.Out, 1, NetRole.Control, true),
        new PortDef("LOAD", PortDirection.Out, 1, NetRole.Control, true),
        new PortDef("HOST_TIME", PortDirection.Out, TimeTrits),
        new PortDef("HOST_DATE", PortDirection.Out, Word),
        new PortDef("MILLIS", PortDirection.Out, Word),
    ], ["HOLD", "TOUCHED", "FOLLOW", "TIME", "DATE"])
    {
        Title = "Time receiver",
        Summary = "Brings the time of the real computer into the chip, as a radio clock gets the time from its transmitter.",
        Doc = "This is the edge of the simulated machine. How often the time comes in is a setting on the page \"Hardware\".\n\n"
            + "**Every second:** LEADS is +, the counter of cycles rests, and each new second comes in with LOAD. So the clock is right, however slow or fast the simulation runs.\n\n"
            + "**Every five minutes, or never:** LEADS is -, and the chip counts by itself. Now and then, or when somebody presses \"Sync now\", LOAD puts it right.\n\n"
            + "When a program has set the clock and let go (TOUCHED is + and HOLD is -), the receiver notes how far that is from the real time, and from then on adds this difference to all that it hands in. FOLLOW takes the difference away.\n\n"
            + "TIME and HOST_TIME are second, minute and hour side by side, with 5, 5 and 4 trits; DATE and HOST_DATE are day, weekday, month and year, with 4, 3, 3 and 8.\n\n"
            + "MILLIS counts the milliseconds since the start in real time, for programs that measure how long something takes.",
    };

    private const int Word = 18;

    // Second, minute and hour. The other four fields of a date are exactly one word.
    private const int TimeFields = 3;
    private const int TimeTrits = 14;

    private static readonly Lazy<ModuleDef> AccessModule = new(CreateAccess);
    private static readonly Lazy<ModuleDef> ControlModule = new(CreateControl);
    private static readonly Lazy<ModuleDef> TimeModule = new(CreateTime);
    private static readonly Lazy<ModuleDef> AlarmModule = new(CreateAlarm);
    private static readonly Lazy<ModuleDef> LeapModule = new(CreateLeap);
    private static readonly Lazy<ModuleDef> MonthEndModule = new(CreateMonthEnd);

    /// <summary>One register of a date.</summary>
    /// <param name="Last">After this value it begins again at First, or null when something else decides that.</param>
    public sealed record Field(string Name, int Register, int Width, int First, int? Last)
    {
        public string Port => Name.ToUpperInvariant();
    }

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("RealTimeClock")
        {
            PinDocs = PinTexts.Of("RealTimeClock"),
            Title = "Clock and calendar",
            Summary = "Knows the date and the time, and notices when an alarm time has come.",
            Doc = "The timer U10 beats a hundred times a second and does not know what time it is. This chip does: it divides the clock of the board by five million and counts seconds, minutes, hours, days, weekdays, months and years, with real carries from one to the next.\n\n"
                + "All registers can be written. A program sets HOLD first, so that no carry comes in between, writes the fields and lets go; then a whole new second begins. "
                + "ALARM_BANK makes the same ports lead to the alarm. When the time has reached it, the chip notes that and disarms the alarm, so it goes off once. As long as RANG is on, the wire of the same name holds line 9 of the interrupt controllers.\n\n"
                + "**The control word is a word of orders.** Each trit has its own switch: + turns it on, - turns it off, and 0 leaves it alone. A binary chip needs two bits for that, or the program has to read the register before it can change a part of it.\n\n"
                + "A real chip of this kind has a small crystal and a battery of its own, and goes on counting while the computer is off. The registers of the time therefore have no reset. What the battery does, the simulator does: it stores the time.",
        };
        b.ShareClock(oneInput: true);
        b.BufferReset();
        // As in the other chips with ports: one gate for each wire of the board instead of dozens.
        Sig register = b.Gate(Gates.Buf, "register_amplifier", b.Input("REG", 2, NetRole.Address));
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        Sig direction = b.Input("RW", 1, NetRole.Control);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig bus = b.InOut("D", Word);
        Sig written = b.Gate(Gates.Buf, "data_amplifier", bus[0..8]);

        Sig bank = b.Wire("alarm_bank", 1, NetRole.Control, true);
        ModuleInstance access = b.Add(AccessModule.Value, "access", ("REG", register), ("SELECT", select), ("RW", direction), ("READY", ready), ("ALARM_BANK", bank));
        Sig reached = b.Wire("alarm_reached", 1, NetRole.Control, true);
        ModuleInstance control = b.Add(ControlModule.Value, "control",
            ("D", written[0..5]), ("WRITE", access["WRITE_CONTROL"]), ("SETS", access["SETS"]), ("REACHED", reached));
        b.Drive(bank, control["ALARM_BANK"]);

        Sig[] now = Fields.Select((Field f) => b.Wire(f.Name + "_now", f.Width)).ToArray();
        ModuleInstance receiver = b.Add(Receiver, "receiver",
            ("HOLD", control["HOLD"]), ("TOUCHED", control["TOUCHED"]), ("FOLLOW", control["FOLLOW"]),
            ("TIME", Sig.Concat(now.Take(TimeFields))), ("DATE", Sig.Concat(now.Skip(TimeFields))));
        Sig host = Sig.Concat(receiver["HOST_TIME"], receiver["HOST_DATE"]);
        Sig stands = b.Or("stands", control["HOLD"], receiver["LEADS"], receiver["LOAD"]);
        ModuleInstance divider = b.Add(CounterChip.Count, "divider",
            ("COUNTS", b.Not("counts", stands)), ("STARTS", stands), ("PERIOD", b.Const(ClockDevice.CyclesPerSecond, Word)));
        ModuleInstance time = b.Add(TimeModule.Value, "time",
        [
            ("D", written), ("WRITE", access["WRITE_TIME"]), ("LOAD", receiver["LOAD"]), ("STEP", divider["ENDS"]),
            .. Fields.Select((Field f) => ("HOST_" + f.Port, host[PlaceOf(f)..(PlaceOf(f) + f.Width)])),
        ]);
        ModuleInstance alarm = b.Add(AlarmModule.Value, "alarm",
        [
            ("D", written), ("WRITE", access["WRITE_ALARM"]), .. Fields.Select((Field f, int i) => (f.Port, now[i])).Where(((string Port, Sig _) p) => p.Port != "WEEKDAY"),
        ]);
        b.Drive(reached, alarm["REACHED"]);
        List<(string Port, Sig Value)> shown =
        [
            ("REG", register), (RegisterSelector.Port(-4), b.Widen(control["WORD"], Word)), (RegisterSelector.Port(0), receiver["MILLIS"]),
        ];
        for (int i = 0; i < Fields.Count; i++)
        {
            Field field = Fields[i];
            b.Drive(now[i], time[field.Port]);
            Sig value = field.Name == "weekday" ? b.Gate(Gates.Gate0, "shown_weekday", b.Not("time_bank", bank), now[i])
                : b.Pick("shown_" + field.Name, bank, now[i], alarm["ALARM_" + field.Port]);
            shown.Add((RegisterSelector.Port(field.Register), b.Widen(value, Word)));
        }
        b.DriveBus("drive_data", bus, access["READS"], b.Add(RegisterSelector.For(Word), "chosen_register", [.. shown])["Q"]);
        b.Output("RANG", control["RANG"], NetRole.Control, true);
        return b.Build();
    }

    /// <summary>The first trit of a field when all of them stand side by side.</summary>
    private static int PlaceOf(Field field)
    {
        return Fields.TakeWhile((Field f) => f != field).Sum((Field f) => f.Width);
    }

    /// <summary>What a word with some fields side by side says about one of them.</summary>
    public static int Take(int word, int field)
    {
        int first = PlaceOf(Fields[field]) - (field < TimeFields ? 0 : TimeTrits);
        for (int i = 0; i < first; i++)
        {
            word = (word - T3.GetTrit(word, 0)) / 3;
        }
        int value = 0;
        for (int i = Fields[field].Width - 1; i >= 0; i--)
        {
            value = (value * 3) + T3.GetTrit(word, i);
        }
        return value;
    }

    /// <summary>Second, minute and hour side by side, or the other four.</summary>
    public static int Join(in ClockFields time, bool date)
    {
        int word = 0;
        for (int i = date ? Fields.Count - 1 : TimeFields - 1; i >= (date ? TimeFields : 0); i--)
        {
            for (int n = 0; n < Fields[i].Width; n++)
            {
                word *= 3;
            }
            word += ClockTransfer.Get(time, i);
        }
        return word;
    }

    private static ModuleDef CreateAccess()
    {
        ModuleBuilder b = new ModuleBuilder("ClockAccess")
        {
            Title = "Access to the clock",
            Summary = "Tells reads from writes and finds the register that a write is meant for.",
            Doc = "Nine registers fit behind two register wires, and all nine are taken: the control word, seven fields and the milliseconds. The six of the alarm use the same numbers. "
                + "ALARM_BANK decides which of the two sets a write goes to.\n\n"
                + "The wires of WRITE_TIME and WRITE_ALARM belong to second, minute, hour, day, weekday, month and year, in this order. An alarm has no weekday, and nobody can write the milliseconds. SETS is + when the time itself is written.",
        };
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        // 2026-12-26: one reader on the wire that all chips share, not two.
        Sig direction = b.Gate(Gates.Buf, "direction_amplifier", b.Input("RW", 1, NetRole.Control));
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig bank = b.Input("ALARM_BANK", 1, NetRole.Control, true);
        b.Output("READS", b.And("reads", select, b.Gate(Gates.IsPlus, "is_read", direction)), NetRole.Control, true);
        Sig writes = b.And("writes", select, b.Gate(Gates.Nti, "is_write", direction), ready);
        GateDef[] detectors = [Gates.Nti, Gates.IsZero, Gates.IsPlus];
        string[] levels = ["minus", "zero", "plus"];
        Sig[] low = Enumerable.Range(0, 3).Select((int i) => b.Gate(detectors[i], "low_" + levels[i], register[0])).ToArray();
        Sig[] high = Enumerable.Range(0, 3).Select((int i) => b.Gate(detectors[i], "high_" + levels[i], register[1])).ToArray();
        Sig Named(string name, int number)
        {
            return b.And(name, writes, low[T3.GetTrit(number, 0) + 1], high[T3.GetTrit(number, 1) + 1]);
        }
        Sig fields = Sig.Concat(Fields.Select((Field f) => Named("write_" + f.Name, f.Register)));
        Sig toTime = b.Gate(Gates.And2, "to_time", fields, b.Not("time_bank", bank));
        b.Output("WRITE_CONTROL", Named("write_control", -4), NetRole.Control, true);
        b.Output("WRITE_TIME", toTime, NetRole.Control, true);
        b.Output("WRITE_ALARM", b.Gate(Gates.And2, "to_alarm", fields, bank), NetRole.Control, true);
        b.Output("SETS", b.Or("sets", Enumerable.Range(0, Fields.Count).Select((int i) => toTime[i]).ToArray()), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateControl()
    {
        ModuleBuilder b = new ModuleBuilder("ClockControl")
        {
            Title = "Switches of the clock",
            Summary = "The four switches of the control word, and the decision that the alarm goes off.",
            Doc = "An order for a switch is one trit, and a LEAD gate is all it takes: it passes on the order, or, when that is 0, what the switch says already.\n\n"
                + "The alarm goes off (DUE) while it is armed, nobody holds the clock, and the time has reached it. The same clock edge notes RANG and takes ARMED away, so it cannot go off a second time. "
                + "Because the comparison says \"reached\" and not \"equal\", an alarm is not missed when somebody sets the clock past it.\n\n"
                + "TOUCHED remembers that a program has written the time. It stays as long as the clock is held, and one cycle longer: then the receiver has seen it.",
        };
        b.ShareClock();
        b.BufferReset();
        Sig data = b.Input("D", 5);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig sets = b.Input("SETS", 1, NetRole.Control, true);
        Sig reached = b.Input("REACHED", 1, NetRole.Control, true);
        Sig orders = b.Gate(Gates.Gate0, "orders", write, data[0..4]);
        Sig Switch(string name, Sig order, Sig otherwise)
        {
            return b.Reg(name, b.Gate(Gates.Lead, "next_" + name, order, otherwise), resetTo: -1);
        }
        Sig hold = b.Wire("hold_now", 1, NetRole.Control, true);
        Sig bank = b.Wire("bank_now", 1, NetRole.Control, true);
        Sig armed = b.Wire("armed_now", 1, NetRole.Control, true);
        Sig rang = b.Wire("rang_now", 1, NetRole.Control, true);
        Sig touched = b.Wire("touched_now", 1, NetRole.Control, true);
        Sig due = b.And("due", armed, b.Not("runs", hold), reached);
        b.Drive(hold, Switch("hold", orders[0], hold));
        b.Drive(bank, Switch("bank", orders[1], bank));
        b.Drive(armed, Switch("armed", orders[2], b.And("still_armed", armed, b.Not("not_due", due))));
        b.Drive(rang, Switch("rang", orders[3], b.Or("has_rung", rang, due)));
        b.Drive(touched, b.Reg("touched", b.Or("next_touched", sets, b.And("still_setting", touched, hold)), resetTo: -1));
        b.Output("HOLD", hold, NetRole.Control, true);
        b.Output("ALARM_BANK", bank, NetRole.Control, true);
        b.Output("TOUCHED", touched, NetRole.Control, true);
        b.Output("RANG", rang, NetRole.Control, true);
        b.Output("FOLLOW", b.And("follow", write, b.Gate(Gates.IsPlus, "wants_host", data[4])), NetRole.Control, true);
        // Inside the chip yes is + and no is -; a program reads + and 0.
        b.Output("WORD", b.Gate(Gates.Max, "word", Sig.Concat(hold, bank, armed, rang), b.Const(0, 1)), NetRole.Data, false);
        return b.Build();
    }

    private static ModuleDef CreateTime()
    {
        ModuleBuilder b = new ModuleBuilder("ClockTime")
        {
            Title = "Date and time",
            Summary = "Seven counters in a chain. Each one steps when the one before it begins again.",
            Doc = "At midnight on 31 December the pulse runs through all of them in a single clock cycle: second, minute, hour, day, month, year. The weekday hangs on the hour like the day, but nothing hangs on it.\n\n"
                + "Six counters know their last value or have none. The day does not: that depends on the month and, in February, on the year.",
        };
        b.BufferReset();
        Sig data = b.Input("D", 8);
        Sig write = b.Input("WRITE", Fields.Count, NetRole.Control, true);
        Sig load = b.Amplify("load_amplifiers", b.Input("LOAD", 1, NetRole.Control, true), 2);
        Sig step = b.Input("STEP", 1, NetRole.Control, true);
        Sig monthEnds = b.Wire("month_ends", 1, NetRole.Control, true);
        Dictionary<string, ModuleInstance> counters = new Dictionary<string, ModuleInstance>();
        for (int i = 0; i < Fields.Count; i++)
        {
            Field field = Fields[i];
            string? before = field.Name switch { "second" => null, "weekday" => "hour", "month" => "day", _ => Fields[i - 1].Name };
            List<(string Port, Sig Value)> wires =
            [
                ("D", data[0..field.Width]), ("WRITE", write[i]), ("LOAD", load[i / 4]), ("HOST", b.Input("HOST_" + field.Port, field.Width)),
                ("STEP", before is null ? step : counters[before]["CARRY"]),
            ];
            if (field.Name == "day")
            {
                wires.Add(("ENDS", monthEnds));
            }
            counters.Add(field.Name, b.Add(FieldModule(field), field.Name, [.. wires]));
            b.Output(field.Port, counters[field.Name]["VALUE"], NetRole.Data);
        }
        Sig leap = b.Add(LeapModule.Value, "leap", ("YEAR", counters["year"]["VALUE"]))["LEAP"];
        b.Drive(monthEnds, b.Add(MonthEndModule.Value, "month_end", ("DAY", counters["day"]["VALUE"]), ("MONTH", counters["month"]["VALUE"]), ("LEAP", leap))["ENDS"]);
        return b.Build();
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(int Width, int First, int? Last, bool IsDay), ModuleDef> FieldModules = new();

    private static ModuleDef FieldModule(Field field)
    {
        return FieldModules.GetOrAdd((field.Width, field.First, field.Last, field.Name == "day"),
            ((int Width, int First, int? Last, bool IsDay) key) => CreateField(key.Width, key.First, key.Last, key.IsDay));
    }

    private static ModuleDef CreateField(int width, int first, int? last, bool endsFromOutside)
    {
        string range = last is int end ? $"{first} to {end}" : endsFromOutside ? $"{first} to the last day" : "without an end";
        ModuleBuilder b = new ModuleBuilder($"ClockField{width}From{first}" + (last is null ? endsFromOutside ? "Day" : "Free" : $"To{last}"))
        {
            Title = "Counter, " + range,
            Summary = "One register of the time, with the ways in which it can change.",
            Doc = "STEP adds one, or goes back to the first value when the last one stands there; CARRY then steps the next register in the same cycle. LOAD takes over the value from outside, and WRITE what a program has put on the data wires. "
                + "If several come together, WRITE goes first and STEP last.\n\n"
                + "Only the last value itself is recognised, with one detector per trit. If a program writes a larger one, such as second 75, the counter runs on until its trits overflow. The kernel does not write such values.",
        };
        Sig data = b.Input("D", width);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig load = b.Input("LOAD", 1, NetRole.Control, true);
        Sig host = b.Input("HOST", width);
        Sig step = b.Input("STEP", 1, NetRole.Control, true);
        Sig now = b.Wire("now", width);
        Sig next = b.Add(Wiring.Incrementer(width), "add_one", ("A", now))["S"];
        if (last is not null || endsFromOutside)
        {
            Sig ends;
            if (last is int value)
            {
                GateDef[] detectors = [Gates.Nti, Gates.IsZero, Gates.IsPlus];
                ends = b.And("ends", Enumerable.Range(0, width).Select((int i) => b.Gate(detectors[T3.GetTrit(value, i) + 1], "sees_trit" + i, now[i])).ToArray());
            }
            else
            {
                ends = b.Input("ENDS", 1, NetRole.Control, true);
            }
            next = b.Pick("begin_again", ends, next, b.Const(first, width));
            b.Output("CARRY", b.And("carry", step, ends), NetRole.Control, true);
        }
        Sig chosen = b.Pick("written_or_not", write, b.Pick("loaded_or_not", load, next, host), data);
        b.Drive(now, b.Reg("value", chosen, b.Or("changes", write, load, step)));
        b.Output("VALUE", now, NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreateLeap()
    {
        return Logic.Synthesize(
            "ClockLeapYear",
            [new LogicPort("YEAR", 8, false, NetRole.Data)],
            [new LogicPort("LEAP", 1, true)],
            (int[] x) => [x[0] % 4 == 0 ? 1 : -1],
            "Leap year",
            "+ when the number of the year is divisible by four.",
            "In binary that needs only the two lowest bits. In ternary every trit counts: 1, 3, 9, 27 leave the remainders 1, -1, 1, -1 when divided by 4. "
                + "So the circuit goes through the trits, adds and subtracts them by turns and keeps nothing but the remainder. This is the price for the other base.\n\n"
                + "That 1900 and 2100 are no leap years does not matter here: the clock is meant for the years 1980 to 2099, and 2000 was one.");
    }

    private static ModuleDef CreateMonthEnd()
    {
        return Logic.Synthesize(
            "ClockMonthEnd",
            [new LogicPort("DAY", 4, false, NetRole.Data), new LogicPort("MONTH", 3, false, NetRole.Data), new LogicPort("LEAP", 1, true)],
            [new LogicPort("ENDS", 1, true)],
            (int[] x) => [x[0] == ClockFields.LastDay(x[1], x[2] > 0 ? 4 : 1) ? 1 : -1],
            "Last day of the month",
            "+ on the 31st, in April, June, September and November on the 30th, and in February on the 28th or 29th.",
            "A truth table with day, month and leap year as its inputs. It is asked all the time, but the answer only counts at midnight.");
    }

    private static ModuleDef CreateAlarm()
    {
        ModuleBuilder b = new ModuleBuilder("ClockAlarm")
        {
            Title = "Alarm",
            Summary = "Six registers for a date and a time, and the question whether that moment has come.",
            Doc = "Year, month, day, hour, minute and second side by side are one long number of 29 trits, and the later moment is the larger number. So one comparison does it. "
                + "The sign finder for sums gets the time and the alarm with its sign turned round: turning a number round is one inverter per trit and never needs a carry.\n\n"
                + "REACHED is + when the difference is 0 or positive. Whether that rings a bell is for the switches to decide.",
        };
        Sig data = b.Input("D", 8);
        Sig write = b.Input("WRITE", Fields.Count, NetRole.Control, true);
        List<Sig> time = new List<Sig>();
        List<Sig> alarm = new List<Sig>();
        for (int i = 0; i < Fields.Count; i++)
        {
            Field field = Fields[i];
            if (field.Name == "weekday")
            {
                continue;
            }
            time.Add(b.Input(field.Port, field.Width));
            alarm.Add(b.Reg(field.Name, data[0..field.Width], write[i]));
            b.Output("ALARM_" + field.Port, alarm[^1], NetRole.Data);
        }
        Sig all = Sig.Concat(time);
        Sig sign = b.Add(Words.SumSign(all.Width), "difference_sign", ("A", all), ("B", b.Gate(Gates.Sti, "minus_alarm", Sig.Concat(alarm))))["S"];
        b.Output("REACHED", b.Not("reached", b.Gate(Gates.Nti, "still_to_come", sign)), NetRole.Control, true);
        return b.Build();
    }
}

/// <summary>Hands the time of the host to U23. The difference and the setting are in the device of the computer object, for both engines.</summary>
internal sealed class TimeReceiverBehavior : IMacroBehavior
{
    private readonly ClockDevice _device;
    private MacroPort _hold = null!;
    private MacroPort _touched = null!;
    private MacroPort _follow = null!;
    private MacroPort _leads = null!;
    private MacroPort _load = null!;
    private MacroPort _time = null!;
    private MacroPort _date = null!;
    private MacroPort _hostTime = null!;
    private MacroPort _hostDate = null!;
    private MacroPort _millis = null!;
    private bool _isLeading;
    private bool _isLoading;
    private ClockFields _handedIn;
    private int _milliseconds;

    public TimeReceiverBehavior(ClockDevice device)
    {
        _device = device;
    }

    public void Bind(MacroPins pins)
    {
        _time = pins["TIME"];
        _date = pins["DATE"];
        _hostTime = pins["HOST_TIME"];
        _hostDate = pins["HOST_DATE"];
        _hold = pins["HOLD"];
        _touched = pins["TOUCHED"];
        _follow = pins["FOLLOW"];
        _leads = pins["LEADS"];
        _load = pins["LOAD"];
        _millis = pins["MILLIS"];
        Forget();
    }

    /// <summary>The circuit has been loaded with a new state: what was on its way does not count any more.</summary>
    public void Forget()
    {
        _isLeading = _device.FollowsHost;
        _isLoading = false;
        _milliseconds = T3.Wrap18(_device.ElapsedMilliseconds);
    }

    /// <summary>Goes on in the middle of what the receiver of another board is doing.</summary>
    public void CopyFrom(TimeReceiverBehavior other)
    {
        _isLeading = other._isLeading;
        _isLoading = other._isLoading;
        _handedIn = other._handedIn;
        _milliseconds = other._milliseconds;
    }

    public void Evaluate()
    {
        _leads.Drive(_isLeading ? 1 : -1);
        _load.Drive(_isLoading ? 1 : -1);
        _millis.Drive(_milliseconds);
        _hostTime.Drive(ClockChip.Join(_handedIn, date: false));
        _hostDate.Drive(ClockChip.Join(_handedIn, date: true));
    }

    public void ClockEdge()
    {
        bool taken = _isLoading;
        _isLoading = false;
        _isLeading = _device.FollowsHost;
        _milliseconds = T3.Wrap18(_device.ElapsedMilliseconds);
        if (_hold.Read() < 0)
        {
            bool touched = _touched.Read() > 0;
            ClockFields shown = Fields(_time.Read(), _date.Read());
            if (touched)
            {
                _device.TakeOver(shown);
            }
            if (_isLeading)
            {
                ClockFields host = _device.FromHost();
                // In the cycle in which the chip takes a time over, its registers still show the old one.
                HandIn(host, !taken && host != shown);
            }
            else if (!touched && _device.TakeRequest())
            {
                HandIn(_device.FromHost(), true);
            }
        }
        if (_follow.Read() > 0)
        {
            _device.ForgetDifference();
        }
    }

    private static ClockFields Fields(int time, int date)
    {
        return ClockTransfer.Collect((int i) => ClockChip.Take(i < 3 ? time : date, i));
    }

    private void HandIn(in ClockFields time, bool isNew)
    {
        _handedIn = isNew ? time : _handedIn;
        _isLoading = isNew;
    }
}
