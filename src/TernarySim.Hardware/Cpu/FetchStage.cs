using System.Collections.Concurrent;
using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Datapath;

namespace TernarySim.Hardware.Cpu;

/// <summary>Stage 1: where the next instruction comes from.</summary>
internal static class FetchStage
{
    public const int ResetAddress = -1594323;

    private static readonly ConcurrentDictionary<bool, ModuleDef> Cache = new();
    private static readonly Lazy<ModuleDef> ProgramCounterModule = new(CreateProgramCounter);

    public static ModuleDef Build(bool fast)
    {
        return Cache.GetOrAdd(fast, Create);
    }

    private static ModuleDef Create(bool fast)
    {
        ModuleBuilder b = new ModuleBuilder(fast ? "FetchStageFast" : "FetchStage")
        {
            PinDocs = PinTexts.Of("FetchStage"),
            Title = "Fetch",
            Summary = "Reads the instruction at PC and works out the address of the next one.",
            Doc = "All 27 trits an instruction can have are read at once. How long it really is follows from the top trit of its first tryte: length = 2 + form. "
                + "That trit goes straight into the carry input of the PC adder, so PC + 2 + form costs no more than PC + 2.\n\n"
                + "Three places can send the PC elsewhere. RET knows its target only when Memory has read the stack, a jump is settled in Execute, and the predictor in Decode makes a guess. "
                + "The instruction furthest along is the oldest, so it wins.\n\n"
                + "A bus read takes several cycles and cannot be called back. If the PC moves on meanwhile, `held` keeps the old address on the bus until the read ends, and `stale` makes sure the answer is thrown away.\n\n"
                + "With MAPPED the PC is a virtual address. Then `held` gets the address in memory from the translation, and the read uses that one.",
        };
        b.ShareClock();
        Sig instruction = b.Input("INSTR", 27);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig inFlight = b.Input("IN_FLIGHT", 1, NetRole.Control, true);
        Sig run = b.Input("RUN", 1, NetRole.Control, true);
        Sig accept = b.Input("ACCEPT", 1, NetRole.Control, true);
        Sig returns = b.Input("RETURN", 1, NetRole.Control, true);
        Sig returnTo = b.Input("RETURN_TO", 18, NetRole.Address);
        Sig redirect = b.Input("REDIRECT", 1, NetRole.Control, true);
        Sig target = b.Input("TARGET", 18, NetRole.Address);
        Sig predict = b.Input("PREDICT", 1, NetRole.Control, true);
        Sig predicted = b.Input("PREDICTED", 18, NetRole.Address);

        Sig pc = b.Wire("pc_now", 18, NetRole.Address);
        Sig moved = b.Or("pc_moves", returns, redirect, predict);

        // 2026-12-26: `held` also keeps the address in memory that belongs to a virtual PC.
        // Sig held = b.Reg("held", pc, b.Not("may_change", inFlight));
        // Sig address = b.Pick("address", inFlight, pc, held);
        Sig mapped = b.Input("MAPPED", 1, NetRole.Control, true);
        Sig second = b.Input("SECOND", 1, NetRole.Control, true);
        Sig crossed = b.Input("CROSSED", 18, NetRole.Address);
        Sig held = b.Reg("held", b.Pick("to_hold", mapped, pc, b.Input("PHYSICAL", 18, NetRole.Address)),
            b.Pick("may_change", mapped, b.Not("no_read", inFlight), b.Input("LOOKS", 1, NetRole.Control, true)));
        Sig useHeld = b.Amplify("held_amplifiers", b.Or("use_held", inFlight, b.Input("TRANSLATED", 1, NetRole.Control, true)), 3);
        Sig address = b.Pick("address", Sig.Concat(Sig.Repeat(useHeld[0], 6), Sig.Repeat(useHeld[1], 6), Sig.Repeat(useHeld[2], 6)), pc, held);
        Sig stale = b.Wire("is_stale", 1, NetRole.Control, true);
        Sig unwanted = b.And("unwanted", stale, inFlight);
        b.Drive(stale, b.Reg("stale", b.Or("becomes_stale", moved, unwanted), resetTo: -1));
        Sig usable = b.Gate(Gates.And3, "usable", ready, b.Not("wanted", unwanted), b.Not("pc_stays", moved));

        Sig step = b.Add(Adders.Get(18, fast), "adder", ("A", pc), ("B", b.Const(2, 18)), ("CIN", instruction[8]))["S"];
        // The adder does not know the length of an instruction whose second piece arrives now. The address behind it is easy: it lies at the start of the next page.
        Sig next = b.Pick("next", second, step, crossed);
        // 2026-12-26: the usual next address used to pass three selectors, one for each way to go elsewhere. It comes from an adder and is the last to arrive,
        // so now the others are sorted out among themselves and it passes only one.
        // Sig afterPredict = b.Pick("or_predicted", predict, next, predicted);
        // Sig afterJump = b.Gate(Gates.Buf, "or_jump_amplifier", b.Pick("or_jump", redirect, afterPredict, target));
        // Sig afterReturn = b.Pick("or_return", returns, afterJump, returnTo);
        Sig guess = b.Pick("or_crossed", second, predicted, crossed);
        // An amplifier after the second selector in a row gives the last ones full strength.
        Sig jump = b.Gate(Gates.Buf, "or_jump_amplifier", b.Pick("or_jump", redirect, guess, target));
        Sig elsewhere = b.Pick("or_return", returns, jump, returnTo);
        Sig following = b.Pick("pc_next", b.Amplify("elsewhere_amplifier", b.Or("goes_elsewhere", moved, second), 1), step, elsewhere);
        Sig load = b.Or("load_pc", moved, b.And("steps", usable, accept));
        b.Drive(pc, b.Add(ProgramCounterModule.Value, "pc", ("D", following), ("EN", load))["Q"]);

        b.Output("READ", b.Or("read", run, inFlight), NetRole.Control, true);
        b.Output("ADDRESS", address, NetRole.Address);
        b.Output("PC", pc, NetRole.Address);
        b.Output("NEXT", next, NetRole.Address);
        b.Output("VALID", usable, NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateProgramCounter()
    {
        ModuleBuilder b = new ModuleBuilder("ProgramCounter")
        {
            Title = "Program counter",
            Summary = "The address of the instruction being fetched.",
            Doc = "After a reset the PC is -1,594,323, the centre of the ROM. That number is -3 to the power 13, so only one trit resets to - and all others to 0. "
                + "This is why the register is drawn in three pieces.",
        };
        Sig next = b.Input("D", 18, NetRole.Address);
        Sig load = b.Input("EN", 1, NetRole.Control, true);
        int region = Enumerable.Range(0, 18).Single((int i) => T3.GetTrit(ResetAddress, i) != 0);
        b.BufferReset();
        Sig low = b.Reg("low", next[0..region], load, resetTo: 0);
        Sig middle = b.Reg("region", next[region], load, resetTo: T3.GetTrit(ResetAddress, region));
        Sig high = b.Reg("high", next[(region + 1)..18], load, resetTo: 0);
        b.Output("Q", Sig.Concat(low, middle, high), NetRole.Address);
        return b.Build();
    }
}
