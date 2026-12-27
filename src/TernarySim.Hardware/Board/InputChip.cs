using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>U11: queues key events and keeps the place of the mouse.</summary>
/// <remarks>2026-12-26: until then a behaviour without gates.</remarks>
internal static class InputChip
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    /// <summary>The keys and the mouse are on the user's desk, so a behaviour plays them.</summary>
    public static readonly MacroDef Desk = new MacroDef("KeysAndMouse",
    [
        new PortDef("CLK", PortDirection.In, 1, NetRole.Clock),
        new PortDef("KEY", PortDirection.Out, 1, NetRole.Control, true),
        new PortDef("WORD", PortDirection.Out, Word),
        new PortDef("MODS", PortDirection.Out, ModifierTrits),
        new PortDef("MOVED", PortDirection.Out, 1, NetRole.Control, true),
        new PortDef("PLACED", PortDirection.Out, 1, NetRole.Control, true),
        new PortDef("COLUMN", PortDirection.Out, ColumnTrits),
        new PortDef("LINE", PortDirection.Out, RowTrits),
        new PortDef("PX", PortDirection.Out, PixelTrits),
        new PortDef("PY", PortDirection.Out, PixelTrits),
        new PortDef("BUTTONS", PortDirection.Out, ButtonTrits),
        new PortDef("WHEEL", PortDirection.Out, Tryte),
    ], ["CLK"])
    {
        Title = "Keyboard and mouse",
        Summary = "The things on the desk: they tell the chip what somebody does with them.",
        Doc = "This is the edge of the simulated machine. Your keyboard and your mouse stand behind it.\n\n"
            + "KEY is + for one cycle with every key that goes down or comes up. WORD says which one, and MODS which of shift, ctrl and alt are held. "
            + "MOVED is + for one cycle with every change of the mouse. PLACED is + whenever PX and PY are new: with MOVED, and also when a program chooses another video mode, because then the same place has other pixel numbers. "
            + "This part works them out, so it knows the video mode.\n\n"
            + "**Simplified.** Real keyboards and mice send their news bit by bit over a thin cable, as the serial port U15 does. Here a whole message arrives in one cycle.",
    };

    /// <summary>A small memory, simulated as numbers.</summary>
    public static readonly MacroDef Cells = new MacroDef("KeyMemory",
    [
        new PortDef("FILL", PortDirection.In, PointerTrits, NetRole.Address),
        new PortDef("WRITE", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("D", PortDirection.In, Word),
        new PortDef("TAKE", PortDirection.In, PointerTrits, NetRole.Address),
        new PortDef("READ", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("Q", PortDirection.Out, Word),
    ], ["FILL", "WRITE", "D", "READ"])
    {
        Title = "Memory for 243 key events",
        Summary = "243 cells of one word, with one pointer for writing and one for reading.",
        Doc = "With WRITE the word D goes into the cell FILL when the clock rises. Q shows the cell TAKE all the time, so the oldest event is there before anybody asks. "
            + "READ says that this word is being fetched now. The cells do not need to know that; the pointers outside them move on.\n\n"
            + "The cells are simulated as an array of numbers, not as transistors, like the RAM. In gates they would be 4,374 flip-flops, more than the rest of the board has.",
    };

    private const int Word = 18;
    private const int Tryte = 9;
    private const int PointerTrits = 5;

    /// <summary>243 is one more than five trits can hold beside 0.</summary>
    private const int CountTrits = 6;
    private const int ModifierTrits = 3;
    private const int ColumnTrits = 5;
    private const int RowTrits = 4;
    private const int PixelTrits = 7;
    private const int ButtonTrits = 3;

    private static readonly Lazy<ModuleDef> AccessModule = new(CreateAccess);
    private static readonly Lazy<ModuleDef> QueueModule = new(CreateQueue);
    private static readonly Lazy<ModuleDef> PlaceModule = new(CreatePlace);
    private static readonly Lazy<ModuleDef> CounterModule = new(CreateCounter);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("InputController")
        {
            PinDocs = PinTexts.Of("InputController"),
            Title = "Keyboard and mouse port",
            Summary = "Queues key events and keeps the position of the mouse.",
            Doc = "**The keyboard.** Up to 243 events wait in the queue, and its interrupt line stays + as long as one does. Reading the DATA port takes the oldest one out, so reading twice gives two different answers. That is why ports are never cached.\n\n"
                + "**The mouse.** A program sees where it is now, not every step on the way. Two counters tell what would get lost: WHEEL adds up the turns of the wheel, EVENTS counts the changes. "
                + "Reading one of them sets it back to 0. The interrupt line of the mouse is + while EVENTS is not 0.\n\n"
                + "All of this is made of gates. The part called desk is your own keyboard and mouse, and the cells of the queue are a memory.",
        };
        b.ShareClock(oneInput: true);
        b.BufferReset();
        Sig register = b.Gate(Gates.Buf, "register_amplifier", b.Input("REG", 2, NetRole.Address));
        Sig selectKeyboard = b.Input("SEL_KEYBOARD", 1, NetRole.Control, true);
        Sig selectMouse = b.Input("SEL_MOUSE", 1, NetRole.Control, true);
        Sig direction = b.Input("RW", 1, NetRole.Control);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig bus = b.InOut("D", Word);
        ModuleInstance access = b.Add(AccessModule.Value, "access", ("REG", register), ("SEL_KEYBOARD", selectKeyboard), ("SEL_MOUSE", selectMouse), ("RW", direction), ("READY", ready));
        ModuleInstance desk = b.Add(Desk, "keys", ("CLK", b.Clock));

        ModuleInstance queue = b.Add(QueueModule.Value, "queue", ("ARRIVES", desk["KEY"]), ("D", desk["WORD"]), ("READ", access["READS_DATA"]));
        Sig held = b.Reg("held_keys", desk["MODS"], desk["KEY"], resetTo: 0);
        ModuleInstance place = b.Add(PlaceModule.Value, "place",
            ("MOVED", desk["MOVED"]), ("PLACED", desk["PLACED"]), ("NEW_COLUMN", desk["COLUMN"]), ("NEW_LINE", desk["LINE"]), ("NEW_PX", desk["PX"]), ("NEW_PY", desk["PY"]), ("NEW_BUTTONS", desk["BUTTONS"]));
        Sig turned = b.Gate(Gates.Gate0, "turned", desk["MOVED"], desk["WHEEL"]);
        ModuleInstance wheel = b.Add(CounterModule.Value, "wheel", ("STEP", turned), ("CLEAR", access["READS_WHEEL"]));
        Sig once = b.Gate(Gates.Gate0, "one_event", desk["MOVED"], b.Const(1, 1));
        ModuleInstance events = b.Add(CounterModule.Value, "events", ("STEP", b.Widen(once, Tryte)), ("CLEAR", access["READS_EVENTS"]));

        Sig nothing = b.Const(0, Word);
        ModuleInstance ofKeyboard = b.Add(RegisterSelector.For(Word), "keyboard_register",
        [
            ("REG", register),
            .. Enumerable.Range(-4, 4).Concat([3, 4]).Select((int i) => (RegisterSelector.Port(i), nothing)),
            (RegisterSelector.Port(0), queue["OLDEST"]), (RegisterSelector.Port(1), b.Widen(queue["COUNT"], Word)), (RegisterSelector.Port(2), b.Widen(held, Word)),
        ]);
        ModuleInstance ofMouse = b.Add(RegisterSelector.For(Word), "mouse_register",
        [
            ("REG", register),
            (RegisterSelector.Port(-4), nothing), (RegisterSelector.Port(-3), nothing), (RegisterSelector.Port(-2), b.Widen(place["PY"], Word)), (RegisterSelector.Port(-1), b.Widen(place["PX"], Word)),
            (RegisterSelector.Port(0), b.Widen(place["COLUMN"], Word)), (RegisterSelector.Port(1), b.Widen(place["LINE"], Word)), (RegisterSelector.Port(2), b.Widen(place["BUTTONS"], Word)),
            (RegisterSelector.Port(3), b.Widen(wheel["TOTAL"], Word)), (RegisterSelector.Port(4), b.Widen(events["TOTAL"], Word)),
        ]);
        // One driver for both halves: every driver more makes the data wires slower for the whole board. A selector has no strength of its own, so an amplifier follows.
        b.DriveBus("drive_data", bus, b.Or("reads", access["READS_KEYBOARD"], access["READS_MOUSE"]), b.Gate(Gates.Buf, "amplifier", b.Pick("chosen_half", access["READS_MOUSE"], ofKeyboard["Q"], ofMouse["Q"])));
        b.Output("IRQ_KEYBOARD", queue["WAITS"], NetRole.Control, true);
        b.Output("IRQ_MOUSE", b.Not("something_new", events["IS_ZERO"]), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateAccess()
    {
        ModuleBuilder b = new ModuleBuilder("InputAccess")
        {
            Title = "Access to keyboard and mouse",
            Summary = "Decides who answers, and finds the three reads that change something.",
            Doc = "No register of this chip can be written. But three of them change when they are read: DATA, register 0 of the keyboard, WHEEL, register 3 of the mouse, and EVENTS, its register 4.\n\n"
                + "For these the chip must know that the read is over. That is so when READY is +. Without it every wait state would take one more key out of the queue. The change itself comes with the next clock edge, when the processor has taken the word.",
        };
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig keyboard = b.Input("SEL_KEYBOARD", 1, NetRole.Control, true);
        Sig mouse = b.Input("SEL_MOUSE", 1, NetRole.Control, true);
        Sig isRead = b.Gate(Gates.IsPlus, "is_read", b.Input("RW", 1, NetRole.Control));
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig ofKeyboard = b.And("reads_keyboard", keyboard, isRead);
        Sig ofMouse = b.And("reads_mouse", mouse, isRead);
        Sig zeros = b.Gate(Gates.IsZero, "is_zero", register);
        Sig ones = b.Gate(Gates.IsPlus, "is_plus", register);
        b.Output("READS_KEYBOARD", ofKeyboard, NetRole.Control, true);
        b.Output("READS_MOUSE", ofMouse, NetRole.Control, true);
        b.Output("READS_DATA", b.And("reads_data", ofKeyboard, ready, zeros[0], zeros[1]), NetRole.Control, true);
        b.Output("READS_WHEEL", b.And("reads_wheel", ofMouse, ready, zeros[0], ones[1]), NetRole.Control, true);
        b.Output("READS_EVENTS", b.And("reads_events", ofMouse, ready, ones[0], ones[1]), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreateQueue()
    {
        ModuleBuilder b = new ModuleBuilder("KeyQueue")
        {
            Title = "Queue of key events",
            Summary = "Who comes first leaves first: two pointers that chase each other around a memory, and a counter.",
            Doc = "FILL points at the next free cell, TAKE at the oldest event. Both only ever move forward by one. Five trits have 243 values, exactly as many as there are cells, so after the last cell comes the first by itself. Nothing in the memory ever moves.\n\n"
                + "When both pointers are equal the queue is either empty or full, and nobody could tell. So COUNT counts: one more for each event that comes, one less for each that goes, and no change when both happen at once. That is a consensus gate: + and + make +, - and - make -, and anything else 0.\n\n"
                + "**Full** is COUNT = 243, a + in the sixth trit and 0 below it. Then further events are dropped, unless one leaves in the same cycle. **Empty** means that DATA answers 0 and that TAKE stays where it is.",
        };
        b.ShareClock();
        b.BufferReset();
        Sig arrives = b.Input("ARRIVES", 1, NetRole.Control, true);
        Sig data = b.Input("D", Word);
        Sig read = b.Input("READ", 1, NetRole.Control, true);
        Sig count = b.Wire("count_now", CountTrits);
        Sig zeros = b.Gate(Gates.IsZero, "is_zero", count);
        Sig lowZero = b.And("low_trits_zero", Enumerable.Range(0, CountTrits - 1).Select((int i) => zeros[i]).ToArray());
        Sig waits = b.Gate(Gates.Nand2, "somebody_waits", lowZero, zeros[CountTrits - 1]);
        Sig room = b.Gate(Gates.Nand2, "has_room", lowZero, b.Gate(Gates.IsPlus, "sixth_plus", count[CountTrits - 1]));
        Sig takes = b.And("takes", read, waits);
        Sig writes = b.And("writes", arrives, b.Or("room_or_leaves", room, takes));
        Sig fill = Pointer(b, "fill", writes);
        Sig take = Pointer(b, "take", takes);
        Sig step = b.Gate(Gates.Cons, "step", writes, b.Not("nobody_leaves", takes));
        Sig next = b.Add(Adders.Ripple(CountTrits), "add_step", ("A", count), ("B", b.Const(0, CountTrits)), ("CIN", step))["S"];
        b.Drive(count, b.Reg("count", next, resetTo: 0));
        Sig oldest = b.Add(Cells, "cells", ("FILL", fill), ("WRITE", writes), ("D", data), ("TAKE", take), ("READ", takes))["Q"];
        b.Output("OLDEST", b.Gate(Gates.Gate0, "if_any", waits, oldest));
        b.Output("COUNT", count);
        b.Output("WAITS", waits, NetRole.Control, true);
        return b.Build();
    }

    private static Sig Pointer(ModuleBuilder b, string name, Sig moves)
    {
        Sig now = b.Wire(name + "_now", PointerTrits, NetRole.Address);
        Sig next = b.Add(Wiring.Incrementer(PointerTrits), name + "_plus_one", ("A", now))["S"];
        b.Drive(now, b.Reg(name, next, moves, resetTo: -1));
        return now;
    }

    private static ModuleDef CreatePlace()
    {
        ModuleBuilder b = new ModuleBuilder("MousePlace")
        {
            Title = "Place and buttons of the mouse",
            Summary = "Five registers that always hold what the mouse said last.",
            Doc = "COLUMN and LINE count letters, PX and PY pixels. In BUTTONS each trit is one button: left, right, middle.\n\n"
                + "**The way past the registers.** When a program changes the video mode, the pixels of the picture get another size, and the mouse tells its place again one cycle later. The very next instruction of the program could ask for PX in that cycle already. "
                + "So while PLACED is + without MOVED the selectors behind the registers show the new number, before the register has it. The processor does the same with results that are still in the pipeline.",
        };
        // 28 flip-flops, so two halves instead of 27 and one.
        b.ShareClock(14);
        Sig moved = b.Input("MOVED", 1, NetRole.Control, true);
        Sig placed = b.Input("PLACED", 1, NetRole.Control, true);
        foreach ((string name, int width) in new[] { ("COLUMN", ColumnTrits), ("LINE", RowTrits), ("BUTTONS", ButtonTrits) })
        {
            b.Output(name, b.Reg(name.ToLowerInvariant(), b.Input("NEW_" + name, width), moved));
        }
        Sig passes = b.And("passes_by", placed, b.Not("not_moved", moved));
        foreach (string name in new[] { "PX", "PY" })
        {
            Sig told = b.Input("NEW_" + name, PixelTrits);
            Sig kept = b.Reg(name.ToLowerInvariant(), told, placed);
            b.Output(name, b.Pick("newest_" + name.ToLowerInvariant(), passes, kept, told));
        }
        return b.Build();
    }

    private static ModuleDef CreateCounter()
    {
        ModuleBuilder b = new ModuleBuilder("MouseCounter")
        {
            Title = "Counter that a read sets back",
            Summary = "Adds up steps until a program looks, and stops at the largest number instead of starting again from below.",
            Doc = "CLEAR puts a 0 in place of the old sum. A step in the same cycle is still added, so nothing gets lost between two reads.\n\n"
                + "Nine trits hold -9841 to 9841. If the sum were larger, the adder would give a carry, and the sum would be wrong. Then all nine trits take the value of the carry: nine times + is 9841, nine times - is -9841. "
                + "A counter that stops at its end is said to saturate.",
        };
        b.BufferReset();
        Sig step = b.Input("STEP", Tryte);
        Sig clear = b.Input("CLEAR", 1, NetRole.Control, true);
        Sig total = b.Wire("total_now", Tryte);
        Sig rest = b.Gate(Gates.Gate0, "unless_read", b.Not("not_read", clear), total);
        ModuleInstance sum = b.Add(Adders.Ripple(Tryte), "add", ("A", rest), ("B", step), ("CIN", b.Const(0, 1)));
        Sig limited = b.Gate(Gates.Lead, "limit", Sig.Repeat(sum["COUT"], Tryte), sum["S"]);
        b.Drive(total, b.Reg("total", limited, resetTo: 0));
        b.Output("TOTAL", total);
        b.Output("IS_ZERO", b.Add(Words.IsZero(Tryte), "zero", ("A", total))["Z"], NetRole.Control, true);
        return b.Build();
    }
}

/// <summary>Hands in what the user does, as the devices of the computer object tell it.</summary>
internal sealed class KeysAndMouseBehavior : IMacroBehavior
{
    private readonly KeyboardDevice _keyboard;
    private readonly MouseDevice _mouse;
    private MacroPort _key = null!;
    private MacroPort _word = null!;
    private MacroPort _held = null!;
    private MacroPort _moved = null!;
    private MacroPort _placed = null!;
    private MacroPort _column = null!;
    private MacroPort _row = null!;
    private MacroPort _x = null!;
    private MacroPort _y = null!;
    private MacroPort _buttons = null!;
    private MacroPort _wheel = null!;

    // What the wires show in this cycle, and which change of the video mode the chip knows of.
    private bool _showsKey;
    private bool _showsMove;
    private int _shown;
    private int _known;

    public KeysAndMouseBehavior(Computer computer)
    {
        _keyboard = computer.Keyboard;
        _mouse = computer.Mouse;
        Forget();
    }

    /// <summary>Something has happened that the wires do not show yet.</summary>
    public bool IsLate => (_keyboard.HasArrivals && !_showsKey) || (_mouse.HasArrivals && !_showsMove);

    public void Bind(MacroPins pins)
    {
        _key = pins["KEY"];
        _word = pins["WORD"];
        _held = pins["MODS"];
        _moved = pins["MOVED"];
        _placed = pins["PLACED"];
        _column = pins["COLUMN"];
        _row = pins["LINE"];
        _x = pins["PX"];
        _y = pins["PY"];
        _buttons = pins["BUTTONS"];
        _wheel = pins["WHEEL"];
    }

    public void Evaluate()
    {
        _showsKey = _keyboard.HasArrivals;
        _key.Drive(_showsKey ? 1 : -1);
        if (_showsKey)
        {
            KeyArrival arrival = _keyboard.Arrival;
            _word.Drive(arrival.Word);
            _held.Drive(arrival.Modifiers);
        }
        _showsMove = _mouse.HasArrivals;
        _shown = _mouse.Rescales;
        _moved.Drive(_showsMove ? 1 : -1);
        _placed.Drive(_showsMove || _shown != _known ? 1 : -1);
        if (_showsMove)
        {
            MouseArrival arrival = _mouse.Arrival;
            _column.Drive(arrival.Column);
            _row.Drive(arrival.Row);
            _x.Drive(arrival.X);
            _y.Drive(arrival.Y);
            _buttons.Drive(arrival.Buttons);
            _wheel.Drive(arrival.Wheel);
        }
        else if (_shown != _known)
        {
            _x.Drive(_mouse.PixelX);
            _y.Drive(_mouse.PixelY);
        }
    }

    public void ClockEdge()
    {
        if (_showsKey)
        {
            _keyboard.Arrived();
        }
        if (_showsMove)
        {
            _mouse.Arrived();
        }
        // A program may change the video mode at this very edge. That is told in the next cycle.
        _known = _shown;
    }

    /// <summary>The registers of the chip hold what the devices say.</summary>
    public void Forget()
    {
        _showsKey = false;
        _showsMove = false;
        _shown = _mouse.Rescales;
        _known = _shown;
    }

    /// <summary>Goes on where another board is. Its devices must have been copied before.</summary>
    public void CopyFrom(KeysAndMouseBehavior other)
    {
        _showsKey = other._showsKey;
        _showsMove = other._showsMove;
        _shown = _mouse.Rescales;
        _known = _shown - (other._shown - other._known);
    }
}

/// <summary>The cells of the queue are those of the computer object.</summary>
internal sealed class KeyMemoryBehavior : IMacroBehavior
{
    private const int Half = KeyboardDevice.Capacity / 2;

    private readonly KeyboardDevice _keyboard;
    private MacroPort _write = null!;
    private MacroPort _data = null!;
    private MacroPort _take = null!;
    private MacroPort _read = null!;
    private MacroPort _oldest = null!;

    public KeyMemoryBehavior(Computer computer)
    {
        _keyboard = computer.Keyboard;
    }

    public void Bind(MacroPins pins)
    {
        _write = pins["WRITE"];
        _data = pins["D"];
        _take = pins["TAKE"];
        _read = pins["READ"];
        _oldest = pins["Q"];
    }

    public void Evaluate()
    {
        _oldest.Drive(_keyboard.Cells[_take.Read() + Half]);
    }

    /// <summary>The computer object counts along, so its pointers stay those of the chip and FILL need not be looked at.</summary>
    public void ClockEdge()
    {
        if (_read.Read() > 0)
        {
            _keyboard.Drop();
        }
        if (_write.Read() > 0)
        {
            _keyboard.Append(_data.Read());
        }
    }
}
