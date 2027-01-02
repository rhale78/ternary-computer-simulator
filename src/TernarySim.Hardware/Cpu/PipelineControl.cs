using TernarySim.Circuits;

namespace TernarySim.Hardware.Cpu;

/// <summary>Decides every cycle which stages move on, which wait and which are emptied.</summary>
internal static class PipelineControl
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    private static readonly Lazy<ModuleDef> InterruptModule = new(CreateInterrupt);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("PipelineControl")
        {
            PinDocs = PinTexts.Of("PipelineControl"),
            Title = "Pipeline control",
            Summary = "The traffic lights: go, wait or make way for each stage.",
            Doc = "A stage may hand its work on only if the stage after it has room, so waiting spreads backwards. If Memory waits for the bus, everything behind it waits too, and Writeback holds its value so that forwarding still finds it. "
                + "If only the multiplier is busy, Memory and Writeback carry on and a bubble follows them.\n\n"
                + "ISSUE lets an instruction go from Decode to Execute. A waiting instruction, or one that turned out to be on the wrong path, leaves a bubble instead.\n\n"
                + "With STOP at + no new instruction is fetched. Once the last one has left, STOPPED answers +, and the registers can be read or replaced from outside.",
        };
        Sig decodeValid = b.Input("D_VALID", 1, NetRole.Control, true);
        Sig executeValid = b.Input("X_VALID", 1, NetRole.Control, true);
        Sig memoryValid = b.Input("M_VALID", 1, NetRole.Control, true);
        Sig writebackValid = b.Input("W_VALID", 1, NetRole.Control, true);
        Sig hazard = b.Input("HAZARD", 1, NetRole.Control, true);
        Sig busy = b.Input("X_BUSY", 1, NetRole.Control, true);
        Sig memoryWaits = b.Input("M_WAITS", 1, NetRole.Control, true);
        Sig leaves = b.Input("X_LEAVES", 1, NetRole.Control, true);
        Sig returning = b.Input("M_RET", 1, NetRole.Control, true);

        Sig guess = b.Input("GUESS", 1, NetRole.Control, true);
        Sig inFlight = b.Input("IN_FLIGHT", 1, NetRole.Control, true);
        Sig pipelined = b.Input("PIPE", 1, NetRole.Control, true);
        Sig asleep = b.Input("ASLEEP", 1, NetRole.Control, true);
        Sig stop = b.Input("STOP", 1, NetRole.Control, true);
        ModuleInstance interrupt = b.Add(InterruptModule.Value, "interrupt",
            ("IRQ", b.Input("IRQ", 1, NetRole.Control, true)), ("I", b.Input("I", 1, NetRole.Flag)),
            ("D_VALID", decodeValid), ("D_HALT", b.Input("D_HALT", 1, NetRole.Control, true)), ("ASLEEP", asleep), ("STOP", stop),
            ("X_LIVE", b.Input("X_LIVE", 1, NetRole.Control, true)), ("X_SEI", b.Input("X_SEI", 1, NetRole.Control, true)), ("X_MTS", b.Input("X_MTS", 1, NetRole.Control, true)),
            ("X_ACCESS", b.Input("X_ACCESS", 1, NetRole.Control)), ("X_MEMORY", b.Input("X_MEMORY", 1, NetRole.Control, true)),
            ("M_ACCESS", b.Input("M_ACCESS", 1, NetRole.Control)), ("M_MEMORY", b.Input("M_MEMORY", 1, NetRole.Control, true)));
        Sig take = interrupt["TAKE"];

        Sig moveMemory = b.Not("move_memory", memoryWaits);
        Sig moveExecute = b.And("move_execute", moveMemory, b.Not("execute_done", busy));
        Sig redirect = b.And("redirect", moveExecute, leaves);
        Sig ready = b.And("ready", decodeValid, b.Not("no_hazard", hazard), b.Not("no_doubt", interrupt["WAIT"]));
        Sig issue = b.And("issue", b.Or("something_to_do", take, ready), b.Not("right_path", redirect));
        Sig leavesDecode = b.And("leaves_decode", decodeValid, issue, moveExecute);
        Sig accept = b.Or("accept", b.Not("decode_empty", decodeValid), leavesDecode);
        Sig anyValid = b.Or("any_valid", decodeValid, executeValid, memoryValid, writebackValid);
        Sig empty = b.Not("empty", anyValid);

        // 2026-12-26: does not ask any longer whether the page guard refuses an access. The bus stays with Memory in that cycle, and what a cache answers is thrown away.
        // A mapped program looks up the frame first. Once such a fetch has begun, STOP waits until the instruction is there.
        Sig mapped = b.Input("MAPPED", 1, NetRole.Control, true);
        Sig started = b.Input("STARTED", 1, NetRole.Control, true);
        Sig notHeld = b.Or("not_held", b.Not("no_hold", stop), started);
        Sig awake = b.Not("awake", asleep);
        Sig noReset = b.Not("no_reset", b.Reset);
        Sig noRead = b.Not("bus_quiet", inFlight);
        b.Output("QUIET", b.And("quiet", mapped, empty, notHeld, awake, noReset, noRead));
        Sig mayFetch = b.And("run", notHeld, awake, b.Not("no_return", returning),
            b.Or("room", pipelined, empty), noReset, b.Input("MAY_READ", 1, NetRole.Control, true));
        b.Output("RUN", mayFetch);
        b.Output("ACCEPT", accept);
        b.Output("LOAD_DECODE", b.Or("load_decode", accept, redirect));
        b.Output("ISSUE", issue);
        b.Output("TAKE_IRQ", take);
        b.Output("MOVE_EXECUTE", moveExecute);
        b.Output("MOVE_MEMORY", moveMemory);
        b.Output("REDIRECT", redirect);
        b.Output("PREDICT", b.And("predict", guess, leavesDecode, b.Not("not_replaced", take)));
        b.Output("STOPPED", b.And("stopped", stop, empty, noRead, b.Not("not_lent", b.Input("LENT", 1, NetRole.Control, true)), b.Not("between_fetches", started)));
        return b.Build();
    }

    private static ModuleDef CreateInterrupt()
    {
        ModuleBuilder b = new ModuleBuilder("InterruptGate")
        {
            Title = "Interrupt gate",
            Summary = "Decides whether the instruction in Decode is replaced by an interrupt.",
            Doc = "An interrupt slips in between two instructions. The one in Decode has not done anything yet, so it is the easiest to replace; its address becomes the return address. "
                + "When the processor sleeps in HLT there is nothing in Decode, and the interrupt goes in alone.\n\n"
                + "HLT itself is never replaced. It goes to sleep and is woken at once, because the interrupt it finds is the one it was waiting for. Otherwise the handler would return to HLT, which would then sleep for ever.\n\n"
                + "Two kinds of older instructions must finish first: one that may be changing the I flag, and one that is writing to a port, because that could be the interrupt controller being told to be quiet. "
                + "While a request is pending and such an instruction is still at work, WAIT keeps the one in Decode where it is. Otherwise it would slip through, and an interrupt could never be taken between EI and a DI right behind it.",
        };
        Sig request = b.Input("IRQ", 1, NetRole.Control, true);
        Sig enabled = b.Input("I", 1, NetRole.Flag);
        Sig decodeValid = b.Input("D_VALID", 1, NetRole.Control, true);
        Sig halts = b.Input("D_HALT", 1, NetRole.Control, true);
        Sig asleep = b.Input("ASLEEP", 1, NetRole.Control, true);
        Sig stop = b.Input("STOP", 1, NetRole.Control, true);
        Sig live = b.Input("X_LIVE", 1, NetRole.Control, true);
        Sig switches = b.Input("X_SEI", 1, NetRole.Control, true);
        Sig writesSpecial = b.Input("X_MTS", 1, NetRole.Control, true);
        Sig executeAccess = b.Input("X_ACCESS", 1, NetRole.Control);
        Sig executeMemory = b.Input("X_MEMORY", 1, NetRole.Control, true);
        Sig memoryAccess = b.Input("M_ACCESS", 1, NetRole.Control);
        Sig memoryMemory = b.Input("M_MEMORY", 1, NetRole.Control, true);

        Sig outInExecute = b.And("out_in_execute", b.Gate(Gates.Nti, "execute_writes", executeAccess), b.Not("execute_port", executeMemory));
        Sig executeBlocks = b.And("execute_blocks", live, b.Or("may_matter", switches, writesSpecial, outInExecute));
        Sig outInMemory = b.And("out_in_memory", b.Gate(Gates.Nti, "memory_writes", memoryAccess), b.Not("memory_port", memoryMemory));
        Sig clear = b.Gate(Gates.Nor2, "nothing_pending", executeBlocks, outInMemory);
        Sig wake = b.And("wake", asleep, b.Not("not_held", stop));
        Sig replaceable = b.And("replaceable", decodeValid, b.Not("not_halt", halts));
        Sig place = b.Or("place", replaceable, wake);
        b.Output("TAKE", b.And("take", request, b.Gate(Gates.IsPlus, "enabled", enabled), place, clear), NetRole.Control, true);
        b.Output("WAIT", b.And("wait", request, b.Not("something_pending", clear)), NetRole.Control, true);
        return b.Build();
    }
}
