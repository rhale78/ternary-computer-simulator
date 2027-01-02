using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>U12: moves whole sectors between the disk and RAM, over the bus that it borrows from the processor.</summary>
/// <remarks>2026-12-26: until then a behaviour without gates, which moved all trytes at one clock edge.</remarks>
internal static class DiskChip
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    /// <summary>The disk itself is a file on the real computer, so a behaviour plays it.</summary>
    public static readonly MacroDef Platter = new MacroDef("DiskPlatter",
    [
        new PortDef("SECTOR", PortDirection.In, Word, NetRole.Address),
        new PortDef("LOAD", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("STORE", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("ROW", PortDirection.In, RowTrits, NetRole.Address),
        new PortDef("WRITE", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("D", PortDirection.In, Lanes),
        new PortDef("Q", PortDirection.Out, Lanes),
        new PortDef("PRESENT", PortDirection.Out, 1, NetRole.Control, true),
        new PortDef("SIZE", PortDirection.Out, Word),
        new PortDef("FAILED", PortDirection.Out, 1, NetRole.Control, true),
    ], ["SECTOR", "LOAD", "STORE", "WRITE", "D"])
    {
        Title = "Disk and sector buffer",
        Summary = "The disk itself, and room for the one sector that is on its way.",
        Doc = "This is the edge of the simulated machine: the disk is a file on the real computer.\n\n"
            + "The buffer has 243 rows of three trytes. LOAD reads the sector SECTOR into it, STORE writes it to the disk. Q shows the row ROW, and WRITE puts D there. "
            + "FAILED is + in the cycle after a LOAD or a STORE that did not work. PRESENT and SIZE tell whether there is a disk and how many sectors it has.\n\n"
            + "**Simplified.** A real disk turns, and a head has to travel to the track. Here a sector is read or written as a whole at one clock edge, and the 81 cycles that the controller prepares stand for all of the waiting. "
            + "There is no error correction either, because nothing gets damaged on the way.",
    };

    private const int Word = 18;
    private const int Lanes = 27;

    /// <summary>Two trits for the burst, three for the move in it.</summary>
    private const int RowTrits = 5;

    /// <summary>An address counts trytes in its lower six trits, and sectors in the others: a sector has 3^6 trytes.</summary>
    private const int TryteTrits = 6;

    private static readonly Lazy<ModuleDef> AccessModule = new(CreateAccess);
    private static readonly Lazy<ModuleDef> OrderModule = new(CreateOrder);
    private static readonly Lazy<ModuleDef> OnDiskModule = new(CreateOnDisk);
    private static readonly Lazy<ModuleDef> RoomModule = new(CreateRoom);
    private static readonly Lazy<ModuleDef> InMemoryModule = new(CreateInMemory);
    private static readonly Lazy<ModuleDef> BlockModule = new(CreateBlock);
    private static readonly Lazy<ModuleDef> ProgressModule = new(CreateProgress);
    private static readonly Lazy<ModuleDef> RoundModule = new(CreateRound);
    private static readonly Lazy<ModuleDef> PlacesModule = new(CreatePlaces);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("DiskController")
        {
            PinDocs = PinTexts.Of("DiskController"),
            Title = "Disk controller",
            Summary = "Moves whole sectors of 729 trytes between the disk and RAM while the processor does something else.",
            Doc = "The program writes the sector, the RAM address and the count, then the command. The part called order looks at them. What cannot work is refused at once.\n\n"
                + "**A copy on the disk** needs no RAM and no bus. ADDRESS is the first sector of the target then, and every sector goes from the disk into the buffer and from there to its new place.\n\n"
                + "**A sector** has 243 rows of three trytes. The chip borrows the bus nine times and moves 27 rows each time. In between the processor has the bus for 81 cycles, so programs go on and its interrupts never wait long. "
                + "Only when the processor sleeps, nobody needs a pause, and the nine bursts of a sector follow each other at once. That takes little more than half of the time.\n\n"
                + "The part called master is the one of the block mover U19 and the network controller U16, with a flip-flop more that notes whether the processor sleeps.\n\n"
                + "**The registers go on with the transfer.** SECTOR and ADDRESS always say what comes next, and COUNT how many sectors are left. So no second set of counters is needed.\n\n"
                + "The chip writes RAM behind the back of the processor. DROP is + with every write, and the caches drop what has changed. When all is done, the interrupt line gets a pulse of one cycle.\n\n"
                + "Only the disk with its sector buffer is a block without gates.",
        };
        b.ShareClock(oneInput: true);
        b.BufferReset();
        Sig register = b.Gate(Gates.Buf, "register_amplifier", b.Input("REG", 2, NetRole.Address));
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig holdIn = b.Input("HOLD_IN", 1, NetRole.Control, true);
        Sig acknowledged = b.Input("HLDA_IN", 1, NetRole.Control, true);
        Sig lent = b.Input("LENT", 1, NetRole.Control, true);
        Sig direction = b.InOut("RW", 1, NetRole.Control);
        Sig bus = b.InOut("D", Lanes);
        Sig written = b.Gate(Gates.Buf, "data_amplifier", bus);
        Sig value = written[0..Word];

        Sig busy = b.Wire("busy", 1, NetRole.Control, true);
        Sig present = b.Wire("disk_present", 1, NetRole.Control, true);
        Sig size = b.Wire("disk_size", Word);
        Sig failed = b.Wire("disk_failed", 1, NetRole.Control, true);
        Sig moved = b.Wire("move_done", 1, NetRole.Control, true);
        Sig sectorOver = b.Wire("sector_over", 1, NetRole.Control, true);
        Sig asks = b.Wire("asks_for_bus", 1, NetRole.Control, true);
        Sig copies = b.Wire("copy_on_disk", 1, NetRole.Control, true);

        ModuleInstance access = b.Add(AccessModule.Value, "access", ("REG", register), ("SELECT", select), ("RW", direction), ("READY", ready), ("BUSY", busy));
        ModuleInstance places = b.Add(PlacesModule.Value, "places",
            ("D", value), ("WRITE_SECTOR", access["WRITE_SECTOR"]), ("WRITE_ADDRESS", access["WRITE_ADDRESS"]), ("WRITE_COUNT", access["WRITE_COUNT"]), ("MOVED", moved), ("SECTOR_OVER", sectorOver), ("COPIES", copies));
        ModuleInstance order = b.Add(OrderModule.Value, "order",
            ("D", value), ("WRITE", access["WRITE_COMMAND"]), ("SECTOR", places["SECTOR"]), ("ADDRESS", places["ADDRESS"]), ("COUNT", places["COUNT"]), ("PRESENT", present), ("SIZE", size));

        Sig lastBurst = b.Wire("last_burst", 1, NetRole.Control, true);
        ModuleInstance master = b.Add(BusMasterChip.StayingMaster.Value, "master",
            ("START", order["START"]), ("ASKS", asks), ("BUSY", busy), ("MOVED", moved), ("LAST_BURST", lastBurst), ("HALTED", b.Input("HALTED", 1, NetRole.Control, true)), ("LENT", lent), ("HOLD_IN", holdIn), ("HLDA_IN", acknowledged));
        b.Drive(moved, b.And("moved", master["OWNS"], ready));
        ModuleInstance round = b.Add(RoundModule.Value, "round",
            ("PAUSE_OVER", master["PAUSE_OVER"]), ("BURST_OVER", b.And("burst_over", moved, master["LAST_BEAT"])), ("COPIES", copies));
        b.Drive(copies, order["COPIES"]);
        b.Drive(asks, round["ASKS"]);
        b.Drive(lastBurst, round["LAST_BURST"]);
        b.Drive(sectorOver, round["SECTOR_OVER"]);

        ModuleInstance progress = b.Add(ProgressModule.Value, "progress",
            ("START", order["START"]), ("REFUSED", order["REFUSED"]), ("STARTS_LOADING", order["STARTS_LOADING"]), ("LOADS", order["LOADS"]), ("PRESENT", present), ("FAILED", failed), ("SECTOR_OVER", sectorOver),
            ("COUNT", places["COUNT"]));
        b.Drive(busy, progress["BUSY"]);

        ModuleInstance platter = b.Add(Platter, "platter",
            ("SECTOR", b.Pick("chosen_sector", b.And("to_target", sectorOver, copies), places["SECTOR"], places["ADDRESS"])), ("LOAD", progress["LOAD"]), ("STORE", b.And("store", sectorOver, order["WRITES"])), ("ROW", Sig.Concat(master["BEAT"], round["BURST"])),
            ("WRITE", b.And("fill_buffer", moved, order["WRITES"])), ("D", written));
        b.Drive(present, platter["PRESENT"]);
        b.Drive(size, platter["SIZE"]);
        b.Drive(failed, platter["FAILED"]);

        ModuleInstance pins = b.Add(BusMasterChip.Pins.Value, "pins",
            ("OWNS", master["OWNS"]), ("INTO_RAM", order["READS"]), ("ADDRESS", places["ADDRESS"]), ("WIDTH", b.Const(1, 1)), ("BUFFER", platter["Q"]), ("RW", direction), ("D", bus));
        Sig nothing = b.Const(0, Word);
        ModuleInstance word = b.Add(RegisterSelector.For(Word), "chosen_register", ("REG", register),
            (RegisterSelector.Port(-4), nothing), (RegisterSelector.Port(-3), nothing), (RegisterSelector.Port(-2), nothing),
            (RegisterSelector.Port(-1), size), (RegisterSelector.Port(0), b.Widen(order["COMMAND"], Word)), (RegisterSelector.Port(1), places["SECTOR"]),
            (RegisterSelector.Port(2), places["ADDRESS"]), (RegisterSelector.Port(3), places["COUNT"]), (RegisterSelector.Port(4), b.Widen(progress["STATUS"], Word)));
        b.DriveBus("drive_data", bus[0..Word], access["READS"], word["Q"]);
        b.Output("A", pins["A"], NetRole.Address, triState: true);
        b.Output("SIZE", pins["SIZE"], NetRole.Control, triState: true);
        b.Output("HOLD_OUT", master["HOLD_OUT"], NetRole.Control, true);
        b.Output("HLDA_OUT", master["HLDA_OUT"], NetRole.Control, true);
        b.Output("IRQ", progress["IRQ"], NetRole.Control, true);
        b.Output("DROP", pins["DROP"], NetRole.Control, true);
        b.Output("ACTIVE", busy, NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateAccess()
    {
        ModuleBuilder b = new ModuleBuilder("DiskAccess")
        {
            Title = "Access to the disk controller",
            Summary = "Tells reads from writes and finds the register that a write is meant for.",
            Doc = "The registers are COMMAND 0, SECTOR 1, ADDRESS 2, COUNT 3, and two that can only be read: STATUS 4 and SIZE -1.\n\n"
                + "While a transfer runs BUSY is + and every write is ignored, because the registers are what the transfer counts with. Reading is always possible, and a program can watch the transfer go on.",
        };
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        // 2026-12-26: one reader on the wire that all chips share, not two.
        Sig direction = b.Gate(Gates.Buf, "direction_amplifier", b.Input("RW", 1, NetRole.Control));
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig busy = b.Input("BUSY", 1, NetRole.Control, true);
        b.Output("READS", b.And("reads", select, b.Gate(Gates.IsPlus, "is_read", direction)), NetRole.Control, true);
        Sig writes = b.And("writes", b.And("write_ends", select, b.Gate(Gates.Nti, "is_write", direction), ready), b.Not("at_rest", busy));
        Sig lowMinus = b.Gate(Gates.Nti, "low_minus", register[0]);
        Sig lowZero = b.Gate(Gates.IsZero, "low_zero", register[0]);
        Sig lowPlus = b.Gate(Gates.IsPlus, "low_plus", register[0]);
        Sig highZero = b.Gate(Gates.IsZero, "high_zero", register[1]);
        Sig highPlus = b.Gate(Gates.IsPlus, "high_plus", register[1]);
        foreach ((string name, Sig low, Sig high) in new[] { ("COMMAND", lowZero, highZero), ("SECTOR", lowPlus, highZero), ("ADDRESS", lowMinus, highPlus), ("COUNT", lowZero, highPlus) })
        {
            b.Output("WRITE_" + name, b.And("write_" + name.ToLowerInvariant(), writes, low, high), NetRole.Control, true);
        }
        return b.Build();
    }

    private static ModuleDef CreateOrder()
    {
        ModuleBuilder b = new ModuleBuilder("DiskOrder")
        {
            Title = "Order",
            Summary = "Decides in the cycle of the write whether a transfer can run, and remembers what it does.",
            Doc = "COMMAND must be exactly 1 (read, trits 0+), 2 (write, trits +-) or 3 (copy on the disk, trits +0). All 18 trits of the word count, so that a slip in a program does not write to the disk. The register keeps two of them.\n\n"
                + "The parts below look at the other registers: do the sectors exist, and is there RAM for them? For a copy ADDRESS is a sector as well. The target must exist, and one of the two places must begin where the other one ends, or later. Only if all of it is right START is +. Otherwise REFUSED is, and nothing is touched.\n\n"
                + "All of this is done before the clock rises, although nobody would mind a cycle more. But then the chip would have to remember that it is still thinking.",
        };
        b.BufferReset();
        Sig data = b.Input("D", Word);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig sector = b.Input("SECTOR", Word);
        Sig address = b.Input("ADDRESS", Word, NetRole.Address);
        Sig count = b.Input("COUNT", Word);
        Sig present = b.Input("PRESENT", 1, NetRole.Control, true);
        Sig size = b.Input("SIZE", Word);
        Sig second = b.Gate(Gates.IsZero, "second_is_zero", data[1]);
        Sig reads = b.And("is_1", b.Gate(Gates.IsPlus, "lowest_plus", data[0]), second);
        Sig writes = b.And("is_2", b.Gate(Gates.Nti, "lowest_minus", data[0]), b.Gate(Gates.IsPlus, "second_plus", data[1]));
        Sig small = b.Add(Words.IsZero(Word - 2), "no_more_trits", ("A", data[2..Word]))["Z"];
        Sig copies = b.And("is_3", b.Gate(Gates.IsZero, "lowest_zero", data[0]), b.Gate(Gates.IsPlus, "second_is_plus", data[1]));
        Sig exists = b.Add(OnDiskModule.Value, "on_disk", ("SECTOR", sector), ("COUNT", count), ("SIZE", size))["FITS"];
        Sig room = b.Add(InMemoryModule.Value, "in_memory", ("ADDRESS", address), ("COUNT", count))["FITS"];
        Sig target = b.Add(OnDiskModule.Value, "target_on_disk", ("SECTOR", address), ("COUNT", count), ("SIZE", size))["FITS"];
        Sig behind = b.Add(RoomModule.Value, "target_behind", ("SIZE", address), ("SECTOR", sector), ("COUNT", count))["ENOUGH"];
        Sig before = b.Add(RoomModule.Value, "target_before", ("SIZE", sector), ("SECTOR", address), ("COUNT", count))["ENOUGH"];
        Sig apart = b.Or("apart", behind, before);
        Sig place = b.Or("place_is_right", b.And("moves", b.Or("reads_or_writes", reads, writes), room), b.And("copy_fits", copies, target, apart));
        Sig possible = b.And("possible", b.And("asked_well", present, small), exists, place);
        Sig start = b.And("start", write, possible);
        Sig command = b.Reg("command", data[0..2], write, resetTo: 0);
        Sig isRead = b.Gate(Gates.IsPlus, "is_read", command[0]);
        b.Output("COMMAND", command, NetRole.Data);
        b.Output("READS", isRead, NetRole.Control, true);
        b.Output("WRITES", b.Not("is_write", isRead), NetRole.Control, true);
        b.Output("START", start, NetRole.Control, true);
        b.Output("LOADS", b.Not("not_a_write", b.Gate(Gates.Nti, "is_a_write", command[0])), NetRole.Control, true);
        b.Output("COPIES", b.Gate(Gates.IsZero, "is_copy", command[0]), NetRole.Control, true);
        b.Output("STARTS_LOADING", b.And("starts_loading", start, b.Not("no_write", writes)), NetRole.Control, true);
        b.Output("REFUSED", b.And("refused", write, b.Not("impossible", possible)), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateOnDisk()
    {
        ModuleBuilder b = new ModuleBuilder("DiskSectorCheck")
        {
            Title = "Do the sectors exist?",
            Summary = "+ when COUNT is positive, SECTOR is not negative and the last sector is on the disk.",
            Doc = "Two trees look at the signs of COUNT and SECTOR. The part below asks whether there is room for COUNT sectors from SECTOR on.",
        };
        Sig sector = b.Input("SECTOR", Word);
        Sig count = b.Input("COUNT", Word);
        Sig size = b.Input("SIZE", Word);
        Sig some = b.Gate(Gates.IsPlus, "some", b.Add(Words.Sign(Word), "count_sign", ("A", count))["S"]);
        Sig notBefore = b.Not("not_before_the_first", b.Gate(Gates.Nti, "is_negative", b.Add(Words.Sign(Word), "sector_sign", ("A", sector))["S"]));
        Sig enough = b.Add(RoomModule.Value, "enough_room", ("SIZE", size), ("SECTOR", sector), ("COUNT", count))["ENOUGH"];
        b.Output("FITS", b.And("fits", some, notBefore, enough), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateRoom()
    {
        ModuleBuilder b = new ModuleBuilder("DiskRoomCheck")
        {
            Title = "Is there room before SIZE?",
            Summary = "+ when SECTOR + COUNT is not more than SIZE.",
            Doc = "The question is whether SIZE - SECTOR - COUNT is less than 0. To subtract a number its trits are turned round, and that is all.\n\n"
                + "The first row of full adders makes two numbers out of three without any carry that walks: each adder gives its sum to one number and its carry to the other, one place higher. "
                + "Then only the sign of the sum of these two is needed, and a small tree finds it. One trit more than a word is enough for the largest numbers, so nothing can overflow and look right by accident.\n\n"
                + "For a copy the same part compares the two places on the disk: with the first sector of the target at SIZE it is + when the source ends before the target begins.",
        };
        Sig sector = b.Input("SECTOR", Word);
        Sig count = b.Input("COUNT", Word);
        Sig size = b.Input("SIZE", Word);
        Sig minusSector = b.Gate(Gates.Sti, "minus_sector", sector);
        Sig minusCount = b.Gate(Gates.Sti, "minus_count", count);
        ModuleInstance row = b.Add(CarrySaveRow.Value, "two_of_three", ("A", size), ("B", minusSector), ("C", minusCount));
        Sig zero = b.Const(0, 1);
        Sig sign = b.Add(Words.SumSign(Word + 1), "sign_of_rest", ("A", Sig.Concat(row["SUMS"], zero)), ("B", Sig.Concat(zero, row["CARRIES"])))["S"];
        b.Output("ENOUGH", b.Not("enough", b.Gate(Gates.Nti, "too_far", sign)), NetRole.Control, true);
        return b.Build();
    }

    private static readonly Lazy<ModuleDef> CarrySaveRow = new(CreateCarrySaveRow);

    private static ModuleDef CreateCarrySaveRow()
    {
        ModuleBuilder b = new ModuleBuilder("CarrySaveRow" + Word)
        {
            Title = "Two numbers out of three",
            Summary = "One full adder per trit, with no wire between neighbours.",
            Doc = "A full adder adds three trits. So a row of them can take three numbers at once. The sums are one number and the carries, moved up one place, another one, and the two together are as much as the three were. "
                + "It takes no longer than a single full adder, however wide the numbers are. The method is called carry-save, and the multiplier uses it as well.",
        };
        Sig first = b.Input("A", Word);
        Sig second = b.Input("B", Word);
        Sig third = b.Input("C", Word);
        List<Sig> sums = new List<Sig>();
        List<Sig> carries = new List<Sig>();
        for (int i = 0; i < Word; i++)
        {
            ModuleInstance adder = b.Add(Adders.FullAdder, "trit" + i, ("A", first[i]), ("B", second[i]), ("CIN", third[i]));
            sums.Add(adder["S"]);
            carries.Add(adder["COUT"]);
        }
        b.Output("SUMS", Sig.Concat(sums));
        b.Output("CARRIES", Sig.Concat(carries));
        return b.Build();
    }

    private static ModuleDef CreateInMemory()
    {
        ModuleBuilder b = new ModuleBuilder("DiskMemoryCheck")
        {
            Title = "Is there RAM for it?",
            Summary = "+ when the first and the last address of the transfer lie in the same block of RAM.",
            Doc = "A sector has 729 = 3⁶ trytes. So the lower six trits of an address stay the same from sector to sector, and COUNT is simply added to the upper twelve.\n\n"
                + "The last tryte is one before the end. That matters only when all six lower trits are -: then the tryte before is in the sector below, and the adder gets - as its carry.\n\n"
                + "COUNT has more trits than fit there. If one of them is not 0, or a carry falls out at the top, the transfer is far too long.\n\n"
                + "The blocks are found in the uppermost trits: 0 0 0 0 0 for the RAM, 0 0 0 + and anything for the upper RAM. The chip does not know whether the machine has the upper RAM.",
        };
        Sig address = b.Input("ADDRESS", Word, NetRole.Address);
        Sig count = b.Input("COUNT", Word);
        const int sectors = Word - TryteTrits;
        Sig minus = b.Gate(Gates.Nti, "is_minus", address[0..TryteTrits]);
        Sig lowest = b.And("lowest_place", Enumerable.Range(0, TryteTrits).Select((int i) => minus[i]).ToArray());
        Sig carry = b.Gate(Gates.Min, "borrow", b.Not("not_lowest", lowest), b.Const(0, 1));
        ModuleInstance last = b.Add(Adders.Ripple(sectors), "last_sector", ("A", address[TryteTrits..Word]), ("B", count[0..sectors]), ("CIN", carry));
        Sig small = b.Add(Words.IsZero(Word - sectors + 1), "not_too_long", ("A", Sig.Concat(count[sectors..Word], last["COUT"])))["Z"];
        ModuleInstance from = b.Add(BlockModule.Value, "first_block", ("TOP", address[13..Word]));
        ModuleInstance to = b.Add(BlockModule.Value, "last_block", ("TOP", last["S"][7..sectors]));
        Sig both = b.Or("same_block", b.And("both_in_ram", from["RAM"], to["RAM"]), b.And("both_in_upper", from["UPPER"], to["UPPER"]));
        b.Output("FITS", b.And("fits", small, both), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateBlock()
    {
        ModuleBuilder b = new ModuleBuilder("DiskMemoryBlock")
        {
            Title = "Which block of RAM?",
            Summary = "Finds out from the five upper trits of an address whether it lies in the RAM or in the upper RAM.",
            Doc = "The RAM has 3¹³ trytes around address 0, so all trits from number 13 on are 0 there. The upper RAM has 3¹⁴ trytes around 3¹⁴: trit 14 is + and the three above it are 0. No comparison of numbers is needed, because both blocks begin and end where a power of three does.",
        };
        Sig top = b.Input("TOP", 5, NetRole.Address);
        Sig zeros = b.Gate(Gates.IsZero, "is_zero", top);
        Sig three = b.And("upper_three", zeros[2], zeros[3], zeros[4]);
        b.Output("RAM", b.And("ram", three, zeros[0], zeros[1]), NetRole.Control, true);
        b.Output("UPPER", b.And("upper", three, b.Gate(Gates.IsPlus, "is_plus", top[1])), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateRound()
    {
        ModuleBuilder b = new ModuleBuilder("DiskRound")
        {
            Title = "Bursts and pauses",
            Summary = "Counts the nine bursts of a sector, and the pauses before each of them.",
            Doc = "BURST is two trits, -4 to 4, and together with the counter in the bus master it is the row in the sector buffer. The sector is over with the ninth burst.\n\n"
                + "ROUND is one trit and counts pauses. One pause of the bus master takes 27 cycles, and the chip asks for the bus when the third is over, the one with +. Then ROUND is - again by itself, because after + comes -. "
                + "So 81 cycles go by after an order, while the disk gets ready, and 81 after every burst, in which the processor has the bus. (While it sleeps the part `master` keeps the bus, and no pause begins before the sector is over.) "
                + "A program that needs the bus all the time keeps half of its speed while the disk works. A single pause of 27 cycles would leave it a quarter. A program that runs from the caches does not notice the disk.\n\n"
                + "A copy on the disk does not need the bus. COPIES is +, nobody is asked, and each of the nine parts of a sector is three pauses long. That makes 729 cycles for a sector.",
        };
        b.BufferReset();
        Sig pauseOver = b.Input("PAUSE_OVER", 1, NetRole.Control, true);
        Sig burstOver = b.Input("BURST_OVER", 1, NetRole.Control, true);
        // 2026-12-26: two trits and six pauses after a burst. It was one trit that stayed at +, and one pause.
        // 2027-01-01: one trit that goes round, and three pauses before everything. START is not needed for that: at rest it is -.
        Sig copies = b.Input("COPIES", 1, NetRole.Control, true);
        Sig round = b.Wire("round_now", 1, NetRole.Control);
        b.Drive(round, b.Reg("round", b.Gate(Gates.Sum, "one_more", round, b.Const(1, 1)), pauseOver, resetTo: -1));
        Sig waited = b.And("waited", pauseOver, b.Gate(Gates.IsPlus, "is_last", round));
        Sig partOver = b.Or("part_over", burstOver, b.And("copied", waited, copies));
        Sig burst = b.Wire("burst_now", 2, NetRole.Address);
        Sig after = b.Add(Wiring.Incrementer(2), "add_one", ("A", burst))["S"];
        b.Drive(burst, b.Reg("burst", after, partOver, resetTo: -1));
        Sig plus = b.Gate(Gates.IsPlus, "is_plus", burst);
        b.Output("ASKS", b.And("asks", waited, b.Not("needs_the_bus", copies)), NetRole.Control, true);
        b.Output("BURST", burst, NetRole.Address);
        Sig ninth = b.And("ninth", plus[0], plus[1]);
        b.Output("LAST_BURST", ninth, NetRole.Control, true);
        b.Output("SECTOR_OVER", b.And("sector_over", partOver, ninth), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateProgress()
    {
        ModuleBuilder b = new ModuleBuilder("DiskProgress")
        {
            Title = "Status",
            Summary = "Knows whether a transfer runs, asks for the next sector and notices the end.",
            Doc = "The register STATUS is one trit: + busy, 0 ready, - refused or failed. Without a disk a program reads -2 instead.\n\n"
                + "**The look back.** VERDICT is - in the cycle after an order or after a sector was asked for, and + in the cycle after a sector was moved. In both cases FAILED tells now whether the disk has done it. "
                + "After a moved sector COUNT also stands at its new value, and with 0 the transfer is over. If more is to come and the drive has to read it, LOAD asks for the next sector.\n\n"
                + "IRQ is + for the one cycle in which the end is noticed, and also in the cycle of an order that is refused. The interrupt controller keeps the pulse.",
        };
        b.BufferReset();
        Sig start = b.Input("START", 1, NetRole.Control, true);
        Sig refused = b.Input("REFUSED", 1, NetRole.Control, true);
        Sig startsLoading = b.Input("STARTS_LOADING", 1, NetRole.Control, true);
        Sig loads = b.Input("LOADS", 1, NetRole.Control, true);
        Sig present = b.Input("PRESENT", 1, NetRole.Control, true);
        Sig failed = b.Input("FAILED", 1, NetRole.Control, true);
        Sig sectorOver = b.Input("SECTOR_OVER", 1, NetRole.Control, true);
        Sig count = b.Input("COUNT", Word);
        Sig verdict = b.Wire("verdict_now", 1, NetRole.Control);
        Sig moved = b.Gate(Gates.IsPlus, "after_a_sector", verdict);
        Sig looks = b.Not("looks", b.Gate(Gates.IsZero, "nothing_new", verdict));
        Sig none = b.Add(Words.IsZero(Word), "no_more_sectors", ("A", count))["Z"];
        Sig fails = b.And("fails", looks, failed);
        Sig ends = b.Or("ends", fails, b.And("all_moved", moved, none));
        Sig next = b.And("next_sector", moved, loads, b.Not("goes_on", ends));
        // An order, or a sector that was asked for: -. A sector that is over: +. Nothing: 0.
        Sig loaded = b.Gate(Gates.Min, "or_loaded", b.Gate(Gates.Nor2, "nothing_asked", start, next), b.Const(0, 1));
        b.Drive(verdict, b.Reg("verdict", b.Gate(Gates.Lead, "next_verdict", loaded, b.Gate(Gates.Max, "or_moved", sectorOver, b.Const(0, 1))), resetTo: 0));
        Sig bad = b.Or("bad", fails, b.And("bad_order", refused, present));
        Sig ended = b.Gate(Gates.Min, "ready_or_bad", b.Not("not_bad", bad), b.Const(0, 1));
        Sig over = b.Or("over", ends, refused);
        Sig status = b.Reg("status", b.Pick("next_status", start, ended, b.Const(1, 1)), b.Or("status_changes", start, over), resetTo: 0);
        // -2 is the trits + and -, the lower one first.
        b.Output("STATUS", b.Pick("or_no_disk", present, b.Const(DiskController.NoDisk, 2), Sig.Concat(status, b.Const(0, 1))), NetRole.Data);
        b.Output("BUSY", b.Gate(Gates.IsPlus, "is_busy", status), NetRole.Control, true);
        b.Output("LOAD", b.Or("load", startsLoading, next), NetRole.Control, true);
        b.Output("IRQ", over, NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreatePlaces()
    {
        ModuleBuilder b = new ModuleBuilder("DiskPlaces")
        {
            Title = "Sector, address and count",
            Summary = "The three registers that a program fills in, and that count while the transfer runs.",
            Doc = "ADDRESS goes on by 3 with every move. Its lowest trit stays as it is, and the 17 above it count by one. "
                + "In a copy on the disk ADDRESS is the next sector of the target, and goes on by 1 with every sector: then the lowest trit counts, and its carry goes on to the others.\n\n"
                + "At the end of a sector SECTOR goes up by one and COUNT goes down by one. A chain of half adders does either; it has a whole cycle of the bus to do so.",
        };
        b.ShareClock();
        b.BufferReset();
        Sig data = b.Input("D", Word);
        Sig writeSector = b.Input("WRITE_SECTOR", 1, NetRole.Control, true);
        Sig writeAddress = b.Input("WRITE_ADDRESS", 1, NetRole.Control, true);
        Sig writeCount = b.Input("WRITE_COUNT", 1, NetRole.Control, true);
        Sig moved = b.Input("MOVED", 1, NetRole.Control, true);
        Sig sectorOver = b.Input("SECTOR_OVER", 1, NetRole.Control, true);
        Sig copies = b.Input("COPIES", 1, NetRole.Control, true);
        Sig sector = b.Wire("sector_now", Word);
        Sig address = b.Wire("address_now", Word, NetRole.Address);
        Sig count = b.Wire("count_now", Word);
        Sig following = b.Add(Wiring.Incrementer(Word), "next_sector", ("A", sector))["S"];
        // 2026-12-26: a carry from outside instead of a fixed one, for the steps of one sector.
        Sig one = b.Const(1, 1);
        Sig lowest = b.Pick("lowest_trit", copies, address[0], b.Gate(Gates.Sum, "one_further", address[0], one));
        Sig carry = b.Pick("carry_into_the_next", copies, one, b.Gate(Gates.Cons, "carry_of_one", address[0], one));
        Sig further = b.Add(BlockMoverChip.Borrow(Word - 1), "three_further", ("A", address[1..Word]), ("CARRY", carry))["S"];
        Sig fewer = b.Add(BlockMoverChip.Borrow(Word), "one_less", ("A", count), ("CARRY", b.Const(-1, 1)))["S"];
        b.Drive(sector, b.Reg("sector", b.Pick("sector_input", writeSector, following, data), b.Or("sector_changes", writeSector, sectorOver), resetTo: 0));
        b.Drive(address, b.Reg("address", b.Pick("address_input", writeAddress, Sig.Concat(lowest, further), data), b.Or("address_changes", writeAddress, moved, b.And("next_target", sectorOver, copies)), resetTo: 0));
        b.Drive(count, b.Reg("count", b.Pick("count_input", writeCount, fewer, data), b.Or("count_changes", writeCount, sectorOver), resetTo: 0));
        b.Output("SECTOR", sector, NetRole.Data);
        b.Output("ADDRESS", address, NetRole.Address);
        b.Output("COUNT", count, NetRole.Data);
        return b.Build();
    }
}

/// <summary>The disk of the computer object behind U12. The fast engine uses the same disk and the same buffer.</summary>
internal sealed class DiskPlatterBehavior : IMacroBehavior
{
    private readonly DiskController _disk;
    private MacroPort _sector = null!;
    private MacroPort _load = null!;
    private MacroPort _store = null!;
    private MacroPort _row = null!;
    private MacroPort _write = null!;
    private MacroPort _dataIn = null!;
    private MacroPort _dataOut = null!;
    private MacroPort _present = null!;
    private MacroPort _size = null!;
    private MacroPort _failed = null!;

    public DiskPlatterBehavior(Computer computer)
    {
        _disk = computer.Disk;
    }

    public void Bind(MacroPins pins)
    {
        _sector = pins["SECTOR"];
        _load = pins["LOAD"];
        _store = pins["STORE"];
        _row = pins["ROW"];
        _write = pins["WRITE"];
        _dataIn = pins["D"];
        _dataOut = pins["Q"];
        _present = pins["PRESENT"];
        _size = pins["SIZE"];
        _failed = pins["FAILED"];
    }

    public void Evaluate()
    {
        int place = Place();
        for (int lane = 0; lane < 3; lane++)
        {
            _dataOut.Drive(9 * lane, 9, _disk.Buffer[place + lane]);
        }
        _present.Drive(_disk.Store is null ? -1 : 1);
        _size.Drive(_disk.Store?.SectorCount ?? 0);
        _failed.Drive(_disk.HasFailed ? 1 : -1);
    }

    public void ClockEdge()
    {
        if (_write.Read() > 0)
        {
            int place = Place();
            for (int lane = 0; lane < 3; lane++)
            {
                _disk.Buffer[place + lane] = (short)_dataIn.Read(9 * lane, 9);
            }
        }
        if (_store.Read() > 0)
        {
            _disk.StoreBuffer(_sector.Read());
        }
        else if (_load.Read() > 0)
        {
            _disk.LoadBuffer(_sector.Read());
        }
        else
        {
            _disk.ForgetFailure();
        }
    }

    private int Place()
    {
        return 3 * (_row.Read() + (DiskController.SectorSize / 6));
    }
}
