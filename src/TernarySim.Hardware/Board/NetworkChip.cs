using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>U16: moves whole frames between RAM and a network of up to thirteen computers.</summary>
internal static class NetworkChip
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    /// <summary>J7. The switch and the other computers are not part of the machine, so they are played by a behaviour.</summary>
    public static readonly MacroDef Socket = new MacroDef("NetworkSocket", PinTexts.Describe("NetworkSocket",
    [
        new PortDef("TX", PortDirection.In),
        new PortDef("TX_ON", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("RX", PortDirection.Out),
        new PortDef("RX_ON", PortDirection.Out, 1, NetRole.Control, true),
        new PortDef("STATION", PortDirection.Out, StationTrits, NetRole.Address),
    ]), ["TX", "TX_ON"])
    {
        Title = "Network socket and cable",
        Summary = "One signal wire and one carrier wire in each direction, and three wires that tell the place on the switch.",
        Doc = "TX and RX carry trits. TX_ON and RX_ON are + exactly as long as a frame is on the wire beside them, so nobody has to guess where a frame begins and ends.\n\n"
            + "STATION is the number of the place on the switch that the cable is plugged into, 1 to 13, or 0 without a cable. Every place has another number, so no two computers can have the same.\n\n"
            + "This is the edge of the simulated machine. The block plays the frames that come from the switch, one after another with a short pause, and writes down what it hears. "
            + "A real network needs a clock as well, because two computers never run at exactly the same speed; here the wires carry one trit in every clock cycle of this board.",
    };

    /// <summary>The memory for whole frames.</summary>
    public static readonly MacroDef Memory = new MacroDef("NetworkMemory",
    [
        new PortDef("ROW", PortDirection.In, RowTrits, NetRole.Address),
        new PortDef("WRITE", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("D", PortDirection.In, Lanes),
        new PortDef("Q", PortDirection.Out, Lanes),
        new PortDef("SENT", PortDirection.In, LengthTrits, NetRole.Address),
        new PortDef("OUTGOING", PortDirection.Out, 9),
        new PortDef("PUT", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("KEEP", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("FILL", PortDirection.In, 1, NetRole.Address),
        new PortDef("GOT", PortDirection.In, LengthTrits, NetRole.Address),
        new PortDef("TRYTE", PortDirection.In, 9),
        new PortDef("TAKE", PortDirection.In, 1, NetRole.Address),
        new PortDef("WAITING", PortDirection.Out, LengthTrits),
    ], ["WRITE", "D", "PUT", "KEEP", "FILL", "GOT", "TRYTE"])
    {
        Title = "Frame memory",
        Summary = "Room for one frame on its way out and three that have come in, 364 trytes each.",
        Doc = "This block is simulated as arrays of numbers, not as transistors, like the RAM.\n\n"
            + "OUTGOING is tryte number SENT of the frame that is being sent. PUT stores a received tryte at number GOT of the place FILL, KEEP notes that the frame there is complete, and WAITING is the length of the frame in the place TAKE.\n\n"
            + "**On the side of the bus** it is three trytes wide. WRITE stores D in the row ROW of the frame that will be sent, and Q shows that row of the frame in the place TAKE. "
            + "So it has two sides that work at the same time: while one frame is copied, another one can come in.",
    };

    /// <summary>364 is the largest number of six trits, and so many trytes a frame has at most, with its check.</summary>
    private const int LengthTrits = 6;

    private const int StationTrits = 3;

    private const int Word = 18;
    private const int Lanes = 27;

    /// <summary>122 rows of three trytes, 0 to 121.</summary>
    private const int RowTrits = 5;

    private static readonly Lazy<ModuleDef> AccessModule = new(CreateAccess);
    private static readonly Lazy<ModuleDef> SettingsModule = new(CreateSettings);
    private static readonly Lazy<ModuleDef> OrdersModule = new(CreateOrders);
    private static readonly Lazy<ModuleDef> CopyModule = new(CreateCopy);
    private static readonly Lazy<ModuleDef> LeftModule = new(CreateLeft);
    private static readonly Lazy<ModuleDef> SenderModule = new(CreateSender);
    private static readonly Lazy<ModuleDef> ReceiverModule = new(CreateReceiver);
    private static readonly Lazy<ModuleDef> FilterModule = new(CreateFilter);
    private static readonly Lazy<ModuleDef> PlacesModule = new(CreatePlaces);
    private static readonly Lazy<ModuleDef> PlaceCountModule = new(CreatePlaceCount);
    private static readonly Lazy<ModuleDef> CheckModule = new(CreateCheck);
    private static readonly Lazy<ModuleDef> TritCounterModule = new(CreateTritCounter);
    private static readonly Lazy<ModuleDef> TryteCounterModule = new(CreateTryteCounter);
    private static readonly Lazy<ModuleDef> PickerModule = new(CreatePicker);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("NetworkPort")
        {
            PinDocs = PinTexts.Of("NetworkPort"),
            Title = "Network controller",
            Summary = "Sends and receives whole frames of trytes and interrupts the processor only once for each.",
            Doc = "The serial port asks for attention with every tryte. This chip takes a whole frame off the processor's hands: up to 363 trytes out of RAM, onto the wire and, at the other end, back into RAM.\n\n"
                + "**A frame** is the number of the station it is for, the number of the station it comes from, the data, and a check tryte. Station 0 means everybody. Each tryte goes out lowest trit first, one trit in every clock cycle.\n\n"
                + "**The chip does by itself** what must not depend on a program. It writes its own station number into the second tryte, whatever the program had put there, so nobody can pretend to be somebody else by mistake. "
                + "It works out the check tryte. And of what comes in it keeps only the frames for this station or for all, and only those with a correct check.\n\n"
                + "**Three places** hold received frames until the program fetches them. If all three are taken, the next frame is lost and counted. A network does not promise that everything arrives; programs that need to be sure number their frames and send again what nobody confirms.\n\n"
                + "**The copy** between RAM and the chip goes over the bus, three trytes at a time, in bursts of 27 with a pause between them, like a transfer of the disk controller. "
                + "A frame is sent when all of it is in the chip, and a place is free again when all of it is in RAM.\n\n"
                + "**The registers.** ADDRESS is where in RAM, LENGTH how many trytes to send or, when read, how many the oldest waiting frame has. COMMAND + sends, - fetches. STATUS tells how many frames wait, whether the sender is at rest and whether a copy runs, "
                + "ERRORS counts damaged and lost frames and forgets them when read, STATION is the own number, CONTROL chooses when to interrupt.",
        };
        b.ShareClock(oneInput: true);
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig holdIn = b.Input("HOLD_IN", 1, NetRole.Control, true);
        Sig acknowledged = b.Input("HLDA_IN", 1, NetRole.Control, true);
        Sig lent = b.Input("LENT", 1, NetRole.Control, true);
        Sig direction = b.InOut("RW", 1, NetRole.Control);
        Sig bus = b.InOut("D", Lanes);
        Sig incoming = b.Input("RX");
        Sig carrier = b.Input("RX_ON", 1, NetRole.Control, true);
        Sig plug = b.Input("STATION", StationTrits, NetRole.Address);
        b.BufferReset();

        // 2026-12-26: one reader for each trit of the data bus, which all chips share.
        Sig written = b.Gate(Gates.Buf, "data_amplifier", bus);
        Sig registerNow = b.Gate(Gates.Buf, "register_amplifier", register);
        ModuleInstance access = b.Add(AccessModule.Value, "access", ("REG", registerNow), ("SELECT", select), ("RW", direction), ("READY", ready));
        Sig sending = b.Wire("sending", 1, NetRole.Control, true);
        Sig rests = b.Not("rests", sending);
        Sig copying = b.Wire("copying", 1, NetRole.Control, true);
        Sig moved = b.Wire("move_done", 1, NetRole.Control, true);
        ModuleInstance settings = b.Add(SettingsModule.Value, "settings", ("D", written[0..Word]), ("SENDER_RESTS", rests), ("COPYING", copying), ("MOVED", moved),
            ("WRITE_ADDRESS", access["WRITE_ADDRESS"]), ("WRITE_LENGTH", access["WRITE_LENGTH"]), ("WRITE_CONTROL", access["WRITE_CONTROL"]));
        Sig station = b.Reg("station", plug, resetTo: 0);

        Sig waits = b.Wire("a_frame_waits", 1, NetRole.Control, true);
        Sig waiting = b.Wire("waiting_trytes", LengthTrits);
        ModuleInstance orders = b.Add(OrdersModule.Value, "orders",
            ("D", written[0]), ("WRITE", access["WRITE_COMMAND"]), ("COPYING", copying), ("SENDER_RESTS", rests), ("SOME", settings["SOME"]), ("WAITS", waits), ("LENGTH", settings["LENGTH"]), ("WAITING", waiting));
        // 2026-12-26: both copies go over the bus now. Until then the frame memory did them at one clock edge.
        Sig asks = b.Wire("asks_for_bus", 1, NetRole.Control, true);
        Sig lastMove = b.Wire("last_move", 1, NetRole.Control, true);
        ModuleInstance master = b.Add(BusMasterChip.Master.Value, "master",
            ("START", orders["START"]), ("ASKS", asks), ("BUSY", copying), ("MOVED", moved), ("ALL_DONE", lastMove), ("LENT", lent), ("HOLD_IN", holdIn), ("HLDA_IN", acknowledged));
        ModuleInstance copy = b.Add(CopyModule.Value, "copy",
            ("START", orders["START"]), ("SENDS", orders["SENDS"]), ("TRYTES", orders["TRYTES"]), ("OWNS", master["OWNS"]), ("READY", ready), ("PAUSE_OVER", master["PAUSE_OVER"]));
        b.Drive(asks, copy["ASKS"]);
        b.Drive(copying, copy["COPYING"]);
        b.Drive(moved, copy["MOVED"]);
        b.Drive(lastMove, copy["LAST"]);

        Sig outgoing = b.Wire("outgoing", 9);
        ModuleInstance sender = b.Add(SenderModule.Value, "sender", ("START", copy["LOADED"]), ("LENGTH", settings["LENGTH"]), ("TRYTE", outgoing), ("STATION", station));
        b.Drive(sending, sender["SENDING"]);
        b.Output("TX", sender["LINE"], NetRole.Data);
        b.Output("TX_ON", sending, NetRole.Control, true);

        Sig room = b.Wire("room", 1, NetRole.Control, true);
        ModuleInstance receiver = b.Add(ReceiverModule.Value, "receiver", ("LINE", incoming), ("CARRIER", carrier), ("STATION", station), ("FREE", room));
        ModuleInstance places = b.Add(PlacesModule.Value, "places", ("KEEP", receiver["KEEP"]), ("FETCH", copy["FETCHED"]));
        b.Drive(room, places["FREE"]);
        b.Drive(waits, places["ANY"]);
        ModuleInstance wrong = b.Add(SerialChip.ErrorModule.Value, "damaged_frames", ("HIT", receiver["DAMAGED"]), ("CLEAR", access["CLEAR"]));
        ModuleInstance lost = b.Add(SerialChip.ErrorModule.Value, "lost_frames", ("HIT", receiver["LOST"]), ("CLEAR", access["CLEAR"]));

        ModuleInstance memory = b.Add(Memory, "memory",
            ("ROW", copy["ROW"]), ("WRITE", copy["STORE"]), ("D", written), ("SENT", sender["SENT"]),
            ("PUT", receiver["PUT"]), ("KEEP", receiver["KEEP"]), ("FILL", places["FILL"]), ("GOT", receiver["GOT"]), ("TRYTE", receiver["TRYTE"]), ("TAKE", places["TAKE"]));
        b.Drive(outgoing, memory["OUTGOING"]);
        b.Drive(waiting, memory["WAITING"]);
        ModuleInstance pins = b.Add(BusMasterChip.Pins.Value, "pins",
            ("OWNS", master["OWNS"]), ("INTO_RAM", copy["INTO_RAM"]), ("ADDRESS", settings["ADDRESS"]), ("WIDTH", copy["WIDTH"]), ("BUFFER", memory["Q"]), ("RW", direction), ("D", bus));
        b.Output("A", pins["A"], NetRole.Address, triState: true);
        b.Output("SIZE", pins["SIZE"], NetRole.Control, triState: true);
        b.Output("HOLD_OUT", master["HOLD_OUT"], NetRole.Control, true);
        b.Output("HLDA_OUT", master["HLDA_OUT"], NetRole.Control, true);

        Sig free = b.And("sender_free", rests, b.Not("no_frame_on_the_way", copy["OUT_OF_RAM"]));
        Sig zeros = b.Const(0, 6);
        // 2026-12-26: a driver for every register was a load on the bus of all other chips. The selector needs no decoder.
        ModuleInstance chosen = b.Add(RegisterSelector.For(6), "chosen_register",
        [
            ("REG", registerNow), .. new[] { -4, -3, 0, 1 }.Select((int i) => (RegisterSelector.Port(i), zeros)),
            (RegisterSelector.Port(-2), Sig.Concat(b.Gate(Gates.Max, "control_word", Sig.Concat(settings["LISTEN"], settings["TELL"]), b.Const(0, 1)), zeros[0..4])),
            (RegisterSelector.Port(-1), Sig.Concat(station, zeros[0..3])), (RegisterSelector.Port(2), b.Gate(Gates.Gate0, "waiting_length", waits, waiting)),
            (RegisterSelector.Port(3), Sig.Concat(places["COUNT"], free, b.Gate(Gates.Max, "copy_runs", copying, b.Const(0, 1)), zeros[0..2])),
            (RegisterSelector.Port(4), Sig.Concat(wrong["COUNT"], lost["COUNT"])),
        ]);
        b.DriveBus("drive_data", bus[0..6], access["READS"], chosen["Q"]);
        b.Output("IRQ", b.Or("request", b.And("frame_waits", settings["LISTEN"], waits), b.And("sender_rests", settings["TELL"], free)), NetRole.Control, true);
        b.Output("FLUSH", pins["FLUSH"], NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateAccess()
    {
        ModuleBuilder b = new ModuleBuilder("NetworkAccess")
        {
            Title = "Network register access",
            Summary = "Decodes reads and writes of the seven registers.",
            Doc = "The two lowest address trits name the register: -2 CONTROL, -1 STATION, 0 COMMAND, 1 ADDRESS, 2 LENGTH, 3 STATUS, 4 ERRORS.\n\n"
                + "Reading ERRORS starts the counting again. A read may last several cycles, so that happens only in the one in which READY is +. Writes also wait for READY: that is when the data is sure to be on the bus.",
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
        Sig highMinus = b.Gate(Gates.Nti, "high_minus", register[1]);
        Sig highZero = b.Gate(Gates.IsZero, "high_zero", register[1]);
        Sig highPlus = b.Gate(Gates.IsPlus, "high_plus", register[1]);
        Sig control = b.And("is_control", lowPlus, highMinus);
        Sig length = b.And("is_length", lowMinus, highPlus);
        Sig readErrors = b.And("read_errors", reads, lowPlus, highPlus);
        void Export(string name, Sig value)
        {
            b.Output(name, value, NetRole.Control, true);
        }
        Export("READS", reads);
        Export("CLEAR", b.And("clear", readErrors, ready));
        Export("WRITE_CONTROL", b.And("write_control", writes, control));
        Export("WRITE_COMMAND", b.And("write_command", writes, lowZero, highZero));
        Export("WRITE_ADDRESS", b.And("write_address", writes, lowPlus, highZero));
        Export("WRITE_LENGTH", b.And("write_length", writes, length));
        return b.Build();
    }

    private static ModuleDef CreateSettings()
    {
        ModuleBuilder b = new ModuleBuilder("NetworkSettings")
        {
            Title = "Address, length and switches",
            Summary = "Keeps what the program has written: where the frame is, how long it is, and when to interrupt.",
            Doc = "LENGTH has six trits, so it cannot be larger than 364, and nothing in the chip can count beyond the end of the frame memory. SOME is + when it is more than 0; without that no frame is sent.\n\n"
                + "While a frame is on its way out LENGTH is locked, because the sender compares its count with it all the time. ADDRESS counts along with a copy, three trytes with every move, so both are locked while one runs.\n\n"
                + "LISTEN asks for an interrupt while a received frame waits, TELL for one while the sender has nothing to do.",
        };
        Sig bus = b.Input("D", 18);
        Sig rests = b.Input("SENDER_RESTS", 1, NetRole.Control, true);
        Sig copying = b.Input("COPYING", 1, NetRole.Control, true);
        Sig moved = b.Input("MOVED", 1, NetRole.Control, true);
        Sig writeAddress = b.Input("WRITE_ADDRESS", 1, NetRole.Control, true);
        Sig writeLength = b.Input("WRITE_LENGTH", 1, NetRole.Control, true);
        Sig writeControl = b.Input("WRITE_CONTROL", 1, NetRole.Control, true);
        Sig still = b.Not("no_copy", copying);
        Sig setAddress = b.And("sets_address", writeAddress, still);
        Sig address = b.Wire("address_now", Word, NetRole.Address);
        Sig further = b.Add(Wiring.Incrementer(Word - 1), "three_further", ("A", address[1..Word]))["S"];
        b.Drive(address, b.Reg("address", b.Pick("address_input", setAddress, Sig.Concat(address[0], further), bus), b.Or("address_changes", setAddress, moved), resetTo: 0));
        b.Output("ADDRESS", address, NetRole.Address);
        Sig length = b.Reg("length", bus[0..LengthTrits], b.And("not_locked", writeLength, rests, still), resetTo: 0);
        b.Output("LENGTH", length, NetRole.Data);
        b.Output("SOME", b.Gate(Gates.IsPlus, "some", b.Add(Words.Sign(LengthTrits), "length_sign", ("A", length))["S"]), NetRole.Control, true);
        b.Output("LISTEN", b.Reg("listen", b.Gate(Gates.IsPlus, "listen_on", bus[0]), writeControl, resetTo: -1), NetRole.Control, true);
        b.Output("TELL", b.Reg("tell", b.Gate(Gates.IsPlus, "tell_on", bus[1]), writeControl, resetTo: -1), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateOrders()
    {
        ModuleBuilder b = new ModuleBuilder("NetworkOrders")
        {
            Title = "Orders",
            Summary = "Decides in the cycle of the write whether a copy can begin, and how many trytes it has.",
            Doc = "The lowest trit of COMMAND is the order: + sends, - fetches. A frame is sent only when the last one has left, and when LENGTH is more than 0. A frame is fetched only when one waits. While a copy runs nothing else can begin.\n\n"
                + "TRYTES is LENGTH for a frame that goes out and the length of the waiting frame for one that comes in.",
        };
        Sig order = b.Input("D");
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig copying = b.Input("COPYING", 1, NetRole.Control, true);
        Sig rests = b.Input("SENDER_RESTS", 1, NetRole.Control, true);
        Sig some = b.Input("SOME", 1, NetRole.Control, true);
        Sig waits = b.Input("WAITS", 1, NetRole.Control, true);
        Sig length = b.Input("LENGTH", LengthTrits);
        Sig waiting = b.Input("WAITING", LengthTrits);
        Sig ordered = b.And("ordered", write, b.Not("no_copy", copying));
        Sig send = b.And("send", ordered, b.Gate(Gates.IsPlus, "order_send", order), rests, some);
        Sig fetch = b.And("fetch", ordered, b.Gate(Gates.Nti, "order_fetch", order), waits);
        b.Output("START", b.Or("start", send, fetch), NetRole.Control, true);
        b.Output("SENDS", send, NetRole.Control, true);
        b.Output("TRYTES", b.Pick("trytes", send, waiting, length), NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreateCopy()
    {
        ModuleBuilder b = new ModuleBuilder("NetworkCopy")
        {
            Title = "Copy over the bus",
            Summary = "Counts the rows of a frame while it moves between RAM and the chip.",
            Doc = "WAY is one trit: + out of RAM, - into RAM, 0 for no copy. ROW is the place in the frame memory, three trytes each, and it starts at 0 with every order.\n\n"
                + "A move lasts until READY. With the last one WAY returns to 0, and either LOADED starts the sender or FETCHED frees the place in which the frame has waited.",
        };
        b.BufferReset();
        Sig start = b.Input("START", 1, NetRole.Control, true);
        Sig sends = b.Input("SENDS", 1, NetRole.Control, true);
        Sig trytes = b.Input("TRYTES", LengthTrits);
        Sig owns = b.Input("OWNS", 1, NetRole.Control, true);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig pauseOver = b.Input("PAUSE_OVER", 1, NetRole.Control, true);
        Sig moved = b.And("moved", owns, ready);
        ModuleInstance left = b.Add(LeftModule.Value, "left", ("START", start), ("TRYTES", trytes), ("MOVED", moved));
        Sig over = b.And("over", moved, left["LAST"]);
        Sig way = b.Reg("way", b.Gate(Gates.Gate0, "next_way", start, sends), b.Or("way_changes", start, over), resetTo: 0);
        Sig isOut = b.Gate(Gates.IsPlus, "is_out", way);
        Sig isIn = b.Gate(Gates.Nti, "is_in", way);
        Sig row = b.Wire("row_now", RowTrits, NetRole.Address);
        Sig after = b.Add(Wiring.Incrementer(RowTrits), "next_row", ("A", row))["S"];
        b.Drive(row, b.Reg("row", b.Gate(Gates.Gate0, "row_input", b.Not("no_start", start), after), b.Or("row_changes", start, moved), resetTo: 0));
        b.Output("ASKS", b.Or("asks", start, pauseOver), NetRole.Control, true);
        b.Output("COPYING", b.Or("copying", isOut, isIn), NetRole.Control, true);
        b.Output("OUT_OF_RAM", isOut, NetRole.Control, true);
        b.Output("INTO_RAM", isIn, NetRole.Control, true);
        b.Output("ROW", row, NetRole.Address);
        b.Output("WIDTH", left["WIDTH"], NetRole.Control);
        b.Output("MOVED", moved, NetRole.Control, true);
        b.Output("STORE", b.And("store", moved, isOut), NetRole.Control, true);
        b.Output("LAST", left["LAST"], NetRole.Control, true);
        b.Output("LOADED", b.And("loaded", over, isOut), NetRole.Control, true);
        b.Output("FETCHED", b.And("fetched", over, isIn), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateLeft()
    {
        ModuleBuilder b = new ModuleBuilder("NetworkLeft")
        {
            Title = "What is left of the frame",
            Summary = "Counts down the trytes, three with every move, and says how wide the last move is.",
            Doc = "To take 3 away, the lowest trit stays as it is and the ones above it go down by one. If the result is not positive any more, the present move is the last one.\n\n"
                + "Every move takes three trytes, only the last one takes what is left: 1, 2 or 3, whose lowest trits are +, - and 0. SIZE wants -, 0 and + for that, which is one more, round and round: one SUM gate.",
        };
        b.BufferReset();
        Sig start = b.Input("START", 1, NetRole.Control, true);
        Sig trytes = b.Input("TRYTES", LengthTrits);
        Sig moved = b.Input("MOVED", 1, NetRole.Control, true);
        Sig left = b.Wire("left_now", LengthTrits);
        Sig threes = b.Add(BlockMoverChip.Borrow(LengthTrits - 1), "three_less", ("A", left[1..LengthTrits]), ("CARRY", b.Const(-1, 1)))["S"];
        Sig after = Sig.Concat(left[0], threes);
        Sig more = b.Gate(Gates.IsPlus, "more", b.Add(Words.Sign(LengthTrits), "sign", ("A", after))["S"]);
        b.Drive(left, b.Reg("left", b.Pick("next", start, b.Gate(Gates.Gate0, "or_nothing", more, after), trytes), b.Or("changes", start, moved), resetTo: 0));
        Sig rest = b.Gate(Gates.Sum, "rest", left[0], b.Const(1, 1));
        b.Output("WIDTH", b.Pick("width", more, rest, b.Const(1, 1)), NetRole.Control);
        b.Output("LAST", b.Not("last", more), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateSender()
    {
        ModuleBuilder b = new ModuleBuilder("NetworkSender")
        {
            Title = "Sender",
            Summary = "Puts a frame on the outgoing wire, one trit in every clock cycle, and the check tryte behind it.",
            Doc = "Two counters say where things are: SENT is the number of the tryte, the trit counter the place in it. The frame memory delivers the tryte, and a three-way selector tree picks the trit. There is no shift register, because the tryte stays where it is.\n\n"
                + "Tryte number 1 is not taken from memory. There the chip puts in its own STATION.\n\n"
                + "The check register watches the wire. When SENT reaches LENGTH, all trytes are out, and the wire takes the last trit of the check register, turned round, for nine more cycles. "
                + "Because the register watches that too, its own feedback becomes 0 and it empties itself. The receiver has the same register and must end up empty as well.",
        };
        Sig start = b.Input("START", 1, NetRole.Control, true);
        Sig length = b.Input("LENGTH", LengthTrits);
        Sig tryte = b.Input("TRYTE", 9);
        Sig station = b.Input("STATION", StationTrits, NetRole.Address);
        Sig sending = b.Wire("sending_now", 1, NetRole.Control, true);
        Sig line = b.Wire("line_now", 1);

        ModuleInstance place = b.Add(TritCounterModule.Value, "trit", ("START", start), ("STEP", sending));
        Sig ends = b.And("tryte_ends", sending, place["LAST"]);
        Sig sent = b.Add(TryteCounterModule.Value, "tryte", ("START", start), ("STEP", ends))["COUNT"];

        Sig same = b.Gate(Gates.Same, "same", sent, length);
        Sig checking = b.And("all_out", Enumerable.Range(0, LengthTrits).Select((int i) => same[i]).ToArray());
        Sig zeros = b.Gate(Gates.IsZero, "zero", sent[1..LengthTrits]);
        Sig second = b.And("second_tryte", [b.Gate(Gates.IsPlus, "one", sent[0]), .. Enumerable.Range(0, LengthTrits - 1).Select((int i) => zeros[i])]);
        Sig shown = b.Pick("or_station", second, tryte, b.Widen(station, 9));
        Sig trit = b.Add(PickerModule.Value, "pick_trit", ("TRYTE", shown), ("PLACE", place["PLACE"]))["TRIT"];

        ModuleInstance check = b.Add(CheckModule.Value, "check", ("LINE", line), ("START", start), ("STEP", sending));
        b.Drive(line, b.Gate(Gates.Gate0, "wire", sending, b.Pick("or_check", checking, trit, b.Gate(Gates.Sti, "turned_round", check["LAST"]))));

        Sig goes = b.And("goes_on", sending, b.Not("not_over", b.And("over", place["LAST"], checking)));
        b.Drive(sending, b.Reg("sending", b.Or("next_sending", start, goes), resetTo: -1));
        b.Output("LINE", line, NetRole.Data);
        b.Output("SENDING", sending, NetRole.Control, true);
        b.Output("SENT", sent, NetRole.Address);
        return b.Build();
    }

    private static ModuleDef CreateReceiver()
    {
        ModuleBuilder b = new ModuleBuilder("NetworkReceiver")
        {
            Title = "Receiver",
            Summary = "Collects trits to trytes, decides whether the frame is for this station, and judges it when the carrier ends.",
            Doc = "While the carrier is +, every clock cycle brings a trit. Eight flip-flops keep the last eight; together with the one that is just there they make a tryte, and the ninth trit sends it to the frame memory with PUT.\n\n"
                + "The first tryte is the address. MINE remembers whether it fits, and ROOM whether there was a free place at that moment. A frame for another station is counted through to its end like any other, but nothing is stored and nothing reported.\n\n"
                + "**The end** is the cycle in which the carrier has gone and the counter still shows trytes. A frame is good if its last tryte was complete and the check register is empty. "
                + "Then it is kept, or lost if there was no room. Otherwise it is damaged. In the next cycle all counters are back at their beginning.\n\n"
                + "A damaged address cannot be helped: a frame that seems to be for somebody else is dropped in silence, and the station it was meant for never hears of it.",
        };
        Sig line = b.Input("LINE");
        Sig carrier = b.Input("CARRIER", 1, NetRole.Control, true);
        Sig station = b.Input("STATION", StationTrits, NetRole.Address);
        Sig free = b.Input("FREE", 1, NetRole.Control, true);

        Sig now = b.Reg("now", line, resetTo: 0);
        Sig on = b.Reg("carrier", carrier, resetTo: -1);
        Sig off = b.Not("no_carrier", on);
        ModuleInstance check = b.Add(CheckModule.Value, "check", ("LINE", now), ("START", off), ("STEP", on));
        ModuleInstance place = b.Add(TritCounterModule.Value, "trit", ("START", off), ("STEP", on));
        Sig complete = b.And("complete", on, place["LAST"]);
        Sig got = b.Add(TryteCounterModule.Value, "tryte", ("START", off), ("STEP", complete))["COUNT"];

        Sig collected = b.Wire("collected_now", 8);
        b.Drive(collected, b.Reg("collected", Sig.Concat(collected[1..8], now), on, resetTo: 0));
        Sig tryte = Sig.Concat(collected, now);

        Sig sign = b.Add(Words.Sign(LengthTrits), "count_sign", ("A", got))["S"];
        Sig none = b.Gate(Gates.IsZero, "none_yet", sign);
        Sig first = b.And("first", complete, none);
        Sig fits = b.Add(FilterModule.Value, "filter", ("TRYTE", tryte), ("STATION", station))["FITS"];
        Sig mine = b.Reg("mine", fits, first, resetTo: -1);
        Sig room = b.Reg("room", free, first, resetTo: -1);

        Sig ends = b.And("ends", off, b.Not("some_trytes", none), mine);
        Sig good = b.And("good", check["EMPTY"], place["FIRST"], b.Gate(Gates.IsPlus, "not_too_long", sign));
        Sig whole = b.And("whole", ends, good);
        b.Output("TRYTE", tryte, NetRole.Data);
        b.Output("GOT", got, NetRole.Address);
        b.Output("PUT", b.And("put", complete, b.Pick("may_put", none, room, free)), NetRole.Control, true);
        b.Output("KEEP", b.And("keep", whole, room), NetRole.Control, true);
        b.Output("LOST", b.And("lost", whole, b.Not("no_room", room)), NetRole.Control, true);
        b.Output("DAMAGED", b.And("damaged", ends, b.Not("not_good", good)), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateFilter()
    {
        ModuleBuilder b = new ModuleBuilder("NetworkFilter")
        {
            Title = "Address filter",
            Summary = "+ when a frame is for this station or for everybody.",
            Doc = "The address is one of the numbers 0 to 13, so of its nine trits the upper six must be 0. The lower three are compared with the station number trit by trit, and at the same time with 0, which stands for all stations.\n\n"
                + "Without a cable the station number is 0 too. Then only frames for everybody would fit, and none arrive.",
        };
        Sig tryte = b.Input("TRYTE", 9);
        Sig station = b.Input("STATION", StationTrits, NetRole.Address);
        Sig zero = b.Gate(Gates.IsZero, "zero", tryte);
        Sig same = b.Gate(Gates.Same, "same", tryte[0..StationTrits], station);
        Sig upper = b.And("upper_zero", Enumerable.Range(StationTrits, 9 - StationTrits).Select((int i) => zero[i]).ToArray());
        Sig everybody = b.And("for_all", zero[0], zero[1], zero[2]);
        Sig me = b.And("for_me", same[0], same[1], same[2]);
        b.Output("FITS", b.And("fits", upper, b.Or("all_or_me", everybody, me)), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreatePlaces()
    {
        ModuleBuilder b = new ModuleBuilder("NetworkPlaces")
        {
            Title = "Three places in a ring",
            Summary = "Remembers which places hold a frame, which is filled next and which is the oldest.",
            Doc = "One trit names one of three places, so FILL and TAKE are a single flip-flop each. A SUM gate with + moves them on: from - to 0, from 0 to +, and from + round to - again. In binary a ring of three needs two flip-flops and a circuit that skips the fourth state.\n\n"
                + "KEEP marks the place FILL as taken and moves on, FETCH frees the place TAKE and moves on. Frames therefore leave in the order in which they came. The frames themselves stay where they are; only the names move.",
        };
        Sig keep = b.Input("KEEP", 1, NetRole.Control, true);
        Sig fetch = b.Input("FETCH", 1, NetRole.Control, true);
        Sig fill = b.Wire("fill_now", 1, NetRole.Address);
        Sig take = b.Wire("take_now", 1, NetRole.Address);
        Sig one = b.Const(1, 1);
        b.Drive(fill, b.Reg("fill", b.Gate(Gates.Sum, "fill_moves", fill, one), keep, resetTo: 0));
        b.Drive(take, b.Reg("take", b.Gate(Gates.Sum, "take_moves", take, one), fetch, resetTo: 0));

        GateDef[] detectors = [Gates.Nti, Gates.IsZero, Gates.IsPlus];
        string[] words = ["minus", "zero", "plus"];
        Sig[] used = Enumerable.Range(0, 3).Select((int i) => b.Wire("used_" + words[i], 1, NetRole.Control, true)).ToArray();
        for (int i = 0; i < 3; i++)
        {
            Sig arrives = b.And("arrives_" + words[i], keep, b.Gate(detectors[i], "fills_" + words[i], fill));
            Sig leaves = b.And("leaves_" + words[i], fetch, b.Gate(detectors[i], "takes_" + words[i], take));
            Sig stays = b.And("stays_" + words[i], used[i], b.Not("not_leaving_" + words[i], leaves));
            b.Drive(used[i], b.Reg("place_" + words[i], b.Or("next_" + words[i], arrives, stays), resetTo: -1));
        }
        b.Output("FILL", fill, NetRole.Address);
        b.Output("TAKE", take, NetRole.Address);
        b.Output("FREE", b.Not("free", b.Gate(Gates.Mux3, "used_fill", fill, used[0], used[1], used[2])), NetRole.Control, true);
        b.Output("ANY", b.Gate(Gates.Mux3, "used_take", take, used[0], used[1], used[2]), NetRole.Control, true);
        b.Output("COUNT", b.Add(PlaceCountModule.Value, "count", ("USED", Sig.Concat(used)))["COUNT"], NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreatePlaceCount()
    {
        return Logic.Synthesize(
            "NetworkPlaceCount",
            [new LogicPort("USED", NetworkFrames.Places, true)],
            [new LogicPort("COUNT", 2, false, NetRole.Data)],
            (int[] x) => [T3.ToTernary(x[0], NetworkFrames.Places).Count((char c) => c == '1')],
            "Frames waiting",
            "Counts how many of the three places are taken, 0 to 3.",
            "Unlike the places in the serial port these fill in a ring, so any combination can occur. The result is the lower part of STATUS.");
    }

    private static ModuleDef CreateCheck()
    {
        ModuleBuilder b = new ModuleBuilder("NetworkCheck")
        {
            Title = "Check register",
            Summary = "Nine trits that depend on every trit that has gone over the wire. After a correct frame they are all 0.",
            Doc = "Every cycle the trits move up one place. The one that falls out at the top is added to the trit on the wire, and the sum comes back in at two places: turned round at the bottom, and added between places 3 and 4. All sums are modulo 3, one SUM gate each.\n\n"
                + "**What it finds.** A simple sum would not notice two trytes in the wrong order. Here every trit leaves traces that keep moving, so its position counts as well. Any damage within nine neighbouring trits is found, and any two wrong trits anywhere in a frame. "
                + "Of all other damage one part in 19,683 slips through, the number of values of nine trits.\n\n"
                + "**Why two places are enough.** This is a division of polynomials with coefficients modulo 3, by x⁹ - x⁴ + 1. With this divisor the register runs through all 19,682 states other than 0 before it repeats, the most that is possible, and a frame has at most 3,276 trits. "
                + "The binary circuit of the same kind is called CRC.\n\n"
                + "START sets it to 1 rather than 0. Otherwise a wire that is stuck at 0 would look like a frame full of zeros with a correct check.",
        };
        Sig line = b.Input("LINE");
        Sig start = b.Input("START", 1, NetRole.Control, true);
        Sig step = b.Input("STEP", 1, NetRole.Control, true);
        Sig now = b.Wire("now", 9);
        Sig back = b.Gate(Gates.Sum, "back", now[8], line);
        Sig fourth = b.Gate(Gates.Sum, "add_in_the_middle", now[3], back);
        Sig moved = Sig.Concat(b.Gate(Gates.Sti, "turned_round", back), now[0..3], fourth, now[4..8]);
        Sig next = b.Pick("next", start, moved, b.Const(NetworkPort.CheckStart, 9));
        Sig enable = b.Or("changes", start, step);
        b.Drive(now, Sig.Concat(b.Reg("lowest", next[0], enable, resetTo: 1), b.Reg("others", next[1..9], enable, resetTo: 0)));
        b.Output("LAST", now[8], NetRole.Data);
        Sig zero = b.Gate(Gates.IsZero, "zero", now);
        b.Output("EMPTY", b.And("empty", Enumerable.Range(0, 9).Select((int i) => zero[i]).ToArray()), NetRole.Flag, true);
        return b.Build();
    }

    private static ModuleDef CreateTritCounter()
    {
        ModuleBuilder b = new ModuleBuilder("NetworkTritCounter")
        {
            Title = "Place in the tryte",
            Summary = "Counts nine trits, from -4 to 4, and starts again.",
            Doc = "Two trits have exactly nine values, so the counter never has to be told where to stop: after 4 it overflows to -4 by itself. FIRST is + at -4 and LAST at 4. START brings it back to -4 whenever a new frame begins.",
        };
        Sig start = b.Input("START", 1, NetRole.Control, true);
        Sig step = b.Input("STEP", 1, NetRole.Control, true);
        Sig now = b.Wire("now", 2);
        Sig after = b.Add(Wiring.Incrementer(2), "add_one", ("A", now))["S"];
        Sig next = b.Pick("next", start, after, b.Const(-1, 1));
        b.Drive(now, b.Reg("place", next, b.Or("changes", start, step), resetTo: -1));
        Sig minus = b.Gate(Gates.Nti, "minus", now);
        Sig plus = b.Gate(Gates.IsPlus, "plus", now);
        b.Output("PLACE", now, NetRole.Address);
        b.Output("FIRST", b.And("first", minus[0], minus[1]), NetRole.Flag, true);
        b.Output("LAST", b.And("last", plus[0], plus[1]), NetRole.Flag, true);
        return b.Build();
    }

    private static ModuleDef CreateTryteCounter()
    {
        ModuleBuilder b = new ModuleBuilder("NetworkTryteCounter")
        {
            Title = "Tryte counter",
            Summary = "Counts the trytes of a frame from 0 up.",
            Doc = "START sets it to 0, STEP adds one. Six trits reach 364, the length of the longest frame with its check. A frame that is longer than allowed makes the counter overflow to -364, and the receiver takes a negative count as a sign that something is wrong.",
        };
        Sig start = b.Input("START", 1, NetRole.Control, true);
        Sig step = b.Input("STEP", 1, NetRole.Control, true);
        Sig now = b.Wire("now", LengthTrits);
        Sig after = b.Add(Wiring.Incrementer(LengthTrits), "add_one", ("A", now))["S"];
        Sig next = b.Gate(Gates.Gate0, "next", b.Not("goes_on", start), after);
        b.Drive(now, b.Reg("count", next, b.Or("changes", start, step), resetTo: 0));
        b.Output("COUNT", now, NetRole.Data);
        return b.Build();
    }

    private static ModuleDef CreatePicker()
    {
        ModuleBuilder b = new ModuleBuilder("NetworkTritPicker")
        {
            Title = "One of nine trits",
            Summary = "Picks the trit of a tryte whose place is given, -4 for the lowest and 4 for the highest.",
            Doc = "The low trit of PLACE chooses one trit in each group of three, all three groups at once, and the high trit chooses the group. Four three-way selectors do what takes eight two-way ones in binary for one bit out of nine.",
        };
        Sig tryte = b.Input("TRYTE", 9);
        Sig place = b.Input("PLACE", 2, NetRole.Address);
        Sig[] groups = Enumerable.Range(0, 3)
            .Select((int i) => b.Gate(Gates.Mux3, "group" + i, place[0], tryte[3 * i], tryte[(3 * i) + 1], tryte[(3 * i) + 2]))
            .ToArray();
        b.Output("TRIT", b.Gate(Gates.Mux3, "choose_group", place[1], groups[0], groups[1], groups[2]), NetRole.Data);
        return b.Build();
    }
}

/// <summary>The frame memory of U16. The fast engine uses the same frames.</summary>
internal sealed class NetworkMemoryBehavior : IMacroBehavior
{
    private readonly NetworkFrames _frames;
    private MacroPort _row = null!;
    private MacroPort _write = null!;
    private MacroPort _dataIn = null!;
    private MacroPort _dataOut = null!;
    private MacroPort _sent = null!;
    private MacroPort _outgoing = null!;
    private MacroPort _put = null!;
    private MacroPort _keep = null!;
    private MacroPort _fill = null!;
    private MacroPort _got = null!;
    private MacroPort _tryte = null!;
    private MacroPort _take = null!;
    private MacroPort _waiting = null!;

    public NetworkMemoryBehavior(Computer computer)
    {
        _frames = computer.Network.Frames;
    }

    public void Bind(MacroPins pins)
    {
        _row = pins["ROW"];
        _write = pins["WRITE"];
        _dataIn = pins["D"];
        _dataOut = pins["Q"];
        _sent = pins["SENT"];
        _outgoing = pins["OUTGOING"];
        _put = pins["PUT"];
        _keep = pins["KEEP"];
        _fill = pins["FILL"];
        _got = pins["GOT"];
        _tryte = pins["TRYTE"];
        _take = pins["TAKE"];
        _waiting = pins["WAITING"];
    }

    public void Evaluate()
    {
        _outgoing.Drive(_frames.Outgoing(_sent.Read()));
        ReadOnlySpan<short> place = _frames.PlaceOf(-1, _take.Read());
        int first = 3 * _row.Read();
        for (int lane = 0; lane < 3; lane++)
        {
            _dataOut.Drive(9 * lane, 9, first + lane >= 0 && first + lane < place.Length ? place[first + lane] : 0);
        }
        _waiting.Drive(_frames.LengthOf(_take.Read()));
    }

    public void ClockEdge()
    {
        if (_put.Read() > 0)
        {
            _frames.Put(_fill.Read(), _got.Read(), _tryte.Read());
        }
        if (_keep.Read() > 0)
        {
            _frames.Keep(_fill.Read(), _got.Read());
        }
        if (_write.Read() > 0)
        {
            Span<short> outgoing = _frames.PlaceOf(1, 0);
            int first = 3 * _row.Read();
            for (int lane = 0; lane < 3 && first >= 0 && first + lane < outgoing.Length; lane++)
            {
                outgoing[first + lane] = (short)_dataIn.Read(9 * lane, 9);
            }
        }
    }
}

/// <summary>Connects the wires of the board to the network cable of the computer object, which the fast engine uses too.</summary>
internal sealed class NetworkSocketBehavior : IMacroBehavior
{
    private readonly NetworkCable _cable;
    private MacroPort _sent = null!;
    private MacroPort _sending = null!;
    private MacroPort _received = null!;
    private MacroPort _carrier = null!;
    private MacroPort _station = null!;

    public NetworkSocketBehavior(Computer computer)
    {
        _cable = computer.Network.Cable;
    }

    public void Bind(MacroPins pins)
    {
        _sent = pins["TX"];
        _sending = pins["TX_ON"];
        _received = pins["RX"];
        _carrier = pins["RX_ON"];
        _station = pins["STATION"];
    }

    public void Evaluate()
    {
        _received.Drive(_cable.Level);
        _carrier.Drive(_cable.Carrier ? 1 : -1);
        _station.Drive(_cable.Number);
    }

    public void ClockEdge()
    {
        _cable.Step(_sent.Read(), _sending.Read() > 0);
    }
}
