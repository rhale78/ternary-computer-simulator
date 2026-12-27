using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Cpu;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>U13: hands requests for files to the real computer.</summary>
internal static class HostChip
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    /// <summary>The folder on the real computer is not part of the machine, so a behaviour plays it.</summary>
    public static readonly MacroDef Folder = new MacroDef("HostFolder",
    [
        new PortDef("REQUEST", PortDirection.In, Word, NetRole.Address),
        new PortDef("RUN", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("DONE", PortDirection.Out, 1, NetRole.Control, true),
    ], ["REQUEST"])
    {
        Title = "Shared folder",
        Summary = "One folder on the real computer, and the way from there into RAM.",
        Doc = "This is the edge of the simulated machine. With RUN the block at REQUEST is read from RAM: operation, handle, two addresses and a number, a word each. "
            + "The operation is carried out in the shared folder, and trytes that were read and the result go back into RAM. Paths that would leave the folder are refused.\n\n"
            + "All of it happens at one clock edge, like the last cycle of a disk transfer, so DONE is + in the same cycle as RUN. "
            + "A real controller would have to borrow the bus from the processor and need a cycle for every three trytes, and the other computer would let it wait.",
    };

    private const int Word = 18;

    private static readonly Lazy<ModuleDef> AccessModule = new(CreateAccess);
    private static readonly Lazy<ModuleDef> OrderModule = new(CreateOrder);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("HostBridge")
        {
            PinDocs = PinTexts.Of("HostBridge"),
            Title = "Host bridge",
            Summary = "Gives programs access to one shared folder on the real computer.",
            Doc = "The program fills in a request block in RAM and writes its address to REQUEST and then 1 to COMMAND. The answer is in the block when the next instruction runs. Drive H of TernDOS works this way.\n\n"
                + "**The gates** find out which register is meant, keep the address, and recognise the one word that is an order. **The folder** behind them is not part of the machine.\n\n"
                + "RUN does two things in the same cycle. It starts the request, and it leaves the chip as FLUSH: the request may write into RAM behind the back of the processor, so the caches must be empty in the next cycle. "
                + "The flip-flop `done` lifts the interrupt line for exactly one cycle after that. The interrupt controller keeps the pulse until somebody has time for it.",
        };
        b.ShareClock(oneInput: true);
        b.BufferReset();
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        Sig direction = b.Input("RW", 1, NetRole.Control);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig bus = b.InOut("D", Word);
        // One gate for each wire of the board, the register and the detector hang behind it.
        Sig written = b.Gate(Gates.Buf, "data_amplifier", bus);

        ModuleInstance access = b.Add(AccessModule.Value, "access", ("REG", register), ("SELECT", select), ("RW", direction), ("READY", ready));
        Sig request = b.Reg("request", written, access["WRITE_REQUEST"], resetTo: 0);
        Sig run = b.Add(OrderModule.Value, "order", ("D", written), ("WRITE", access["WRITE_COMMAND"]))["RUN"];
        ModuleInstance folder = b.Add(Folder, "folder", ("REQUEST", request), ("RUN", run));
        b.DriveBus("drive_request", bus, access["READ_REQUEST"], request);
        b.Output("IRQ", b.Reg("done", folder["DONE"], resetTo: -1), NetRole.Control, true);
        b.Output("FLUSH", run, NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateAccess()
    {
        ModuleBuilder b = new ModuleBuilder("HostAccess")
        {
            Title = "Host register access",
            Summary = "Decodes reads and writes of the two registers.",
            Doc = "The two lowest address trits name the register: 0 is COMMAND, which can only be written, 1 is REQUEST. The upper of the two is 0 for both, so one detector serves them. The seven other numbers mean nothing here: nobody drives the bus, and a resistor on the board holds it at 0.\n\n"
                + "Writes wait for READY: that is when the data is sure to be on the bus, and when the write counts exactly once.",
        };
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig select = b.Input("SELECT", 1, NetRole.Control, true);
        // 2026-12-26: one reader on the wire that all chips share, not two.
        Sig direction = b.Gate(Gates.Buf, "direction_amplifier", b.Input("RW", 1, NetRole.Control));
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig here = b.And("here", select, b.Gate(Gates.IsZero, "high_zero", register[1]));
        Sig writes = b.And("writes", here, b.Gate(Gates.Nti, "is_write", direction), ready);
        Sig isRequest = b.Gate(Gates.IsPlus, "is_request", register[0]);
        Sig isCommand = b.Gate(Gates.IsZero, "is_command", register[0]);
        b.Output("READ_REQUEST", b.And("read_request", here, b.Gate(Gates.IsPlus, "is_read", direction), isRequest), NetRole.Control, true);
        b.Output("WRITE_REQUEST", b.And("write_request", writes, isRequest), NetRole.Control, true);
        b.Output("WRITE_COMMAND", b.And("write_command", writes, isCommand), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateOrder()
    {
        ModuleBuilder b = new ModuleBuilder("HostOrder")
        {
            Title = "Order detector",
            Summary = "+ when the word 1, and no other, is written to COMMAND.",
            Doc = "The number 1 is a + in the lowest trit and 0 in the 17 others. So this is a comparison with a constant: a detector for + at one wire, detectors for 0 at the rest, and an AND over all of them.\n\n"
                + "A chip could be content with the lowest trit. Then 4 or -2 would start a request too, and a program with a mistake in it would do something to real files instead of nothing.",
        };
        Sig word = b.Input("D", Word);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig zeros = b.Gate(Gates.IsZero, "zero", word[1..Word]);
        Sig rest = b.And("rest_is_zero", Enumerable.Range(0, Word - 1).Select((int i) => zeros[i]).ToArray());
        b.Output("RUN", b.And("run", write, b.Gate(Gates.IsPlus, "lowest_is_plus", word[0]), rest), NetRole.Control, true);
        return b.Build();
    }
}

/// <summary>Carries out the requests of U13 with the bridge of the computer object, which the fast engine uses too.</summary>
internal sealed class HostFolderBehavior : IMacroBehavior
{
    private readonly Computer _computer;
    private MacroPort _request = null!;
    private MacroPort _run = null!;
    private MacroPort _done = null!;

    public HostFolderBehavior(Computer computer)
    {
        _computer = computer;
    }

    public void Bind(MacroPins pins)
    {
        _request = pins["REQUEST"];
        _run = pins["RUN"];
        _done = pins["DONE"];
    }

    public void Evaluate()
    {
        _done.Drive(_run.Read() > 0 ? 1 : -1);
    }

    public void ClockEdge()
    {
        if (_run.Read() <= 0)
        {
            return;
        }
        _computer.Host.Request = _request.Read();
        _computer.Host.Write(0, 1);
        // The flip-flop in the chip gives the pulse, not the computer object.
        InterruptTransfer.Withdraw(_computer.Interrupts, InterruptController.HostLine);
    }
}
