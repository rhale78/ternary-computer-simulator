using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>U14: three voices, the power switch and the debug channel. The voices themselves are in VoiceChip.cs.</summary>
/// <remarks>2026-12-26: until then a behaviour without gates, and the speaker wire stayed at 0.</remarks>
internal static class SystemChip
{
    public static readonly Lazy<ModuleDef> Module = new(Create);

    /// <summary>What the real computer has to do with it, so a behaviour plays it.</summary>
    public static readonly MacroDef Outside = new MacroDef("SystemOutside",
    [
        new PortDef("REG", PortDirection.In, 2, NetRole.Address),
        new PortDef("D", PortDirection.In, Word),
        new PortDef("WRITES_SOUND", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("WRITES_SYSTEM", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("RANDOM", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("SECRET", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("READY", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("NUMBER", PortDirection.Out, Word),
        new PortDef("SPEED", PortDirection.Out, Word),
    ], ["REG", "D", "WRITES_SOUND", "WRITES_SYSTEM"])
    {
        Title = "Way to the real computer",
        Summary = "Random numbers, the chosen clock speed, and an ear for everything that is written to this chip.",
        Doc = "This is the edge of the simulated machine.\n\n"
            + "**NUMBER** is a random number while RANDOM or SECRET is +. RANDOM asks for the next number of a row that follows from a seed, so that a run can be repeated. SECRET asks for one that nobody can guess: it comes from the noise that the real computer collects. Gates always do the same, so they cannot make one.\n\n"
            + "**SPEED** is the clock that the user has chosen, in kilohertz. The chip cannot measure it, because it has no other clock to compare with.\n\n"
            + "The writes go out as well: characters for the log, the progress codes, the events for the debugger, the power switch, and the registers of the voices, from which the browser makes the sound that you hear.",
    };

    private const int Word = 18;

    private static readonly Lazy<ModuleDef> AccessModule = new(CreateAccess);
    private static readonly Lazy<ModuleDef> PowerModule = new(CreatePower);

    private static ModuleDef Create()
    {
        ModuleBuilder b = new ModuleBuilder("SystemPort")
        {
            PinDocs = PinTexts.Of("SystemPort"),
            Title = "Sound and system port",
            Summary = "Three voices, the power switch and the debug channel.",
            Doc = "Small devices that share a chip.\n\n"
                + "**Sound.** Each of the three voices is a real oscillator of gates. The register VOICE chooses the one that a program talks to; the others go on meanwhile. Two mixers add them up, one for each side, and send the sums over one wire each to the loudspeakers. "
                + "What you hear comes from the browser, which makes the same tones from the same registers.\n\n"
                + "**System.** POST keeps the progress code of the start, so that somebody can see where it stopped. POWER is the switch: 1 means off, 2 a new start. "
                + "The block called outside is no circuit: random numbers and the text for the log come from the real computer or go there.\n\n"
                + "While all voices are silent nothing in this chip moves.",
        };
        b.ShareClock(oneInput: true);
        b.BufferReset();
        Sig number = b.Input("REG", 2, NetRole.Address);
        // The register selectors are a heavy load. The way to a random number begins in the access part, so that has an amplifier of its own.
        Sig register = b.Gate(Gates.Buf, "register_amplifier", number);
        Sig first = b.Gate(Gates.Buf, "access_amplifier", number);
        Sig selectSound = b.Input("SEL_SOUND", 1, NetRole.Control, true);
        Sig selectSystem = b.Input("SEL_SYSTEM", 1, NetRole.Control, true);
        Sig direction = b.Input("RW", 1, NetRole.Control);
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig bus = b.InOut("D", Word);
        Sig written = b.Gate(Gates.Buf, "data_amplifier", bus);
        ModuleInstance access = b.Add(AccessModule.Value, "access", ("REG", first), ("SEL_SOUND", selectSound), ("SEL_SYSTEM", selectSystem), ("RW", direction), ("READY", ready));

        ModuleInstance sound = b.Add(VoiceChip.Sound.Value, "sound",
            ("REG", register), ("D", written), ("WRITE", access["WRITES_SOUND"]));
        Sig post = b.Reg("post", written, access["WRITE_POST"], resetTo: 0);
        Sig power = b.Add(PowerModule.Value, "power", ("D", written), ("WRITE", access["WRITE_POWER"]))["REQUEST"];
        ModuleInstance outside = b.Add(Outside, "outside",
            ("REG", register), ("D", written), ("WRITES_SOUND", access["WRITES_SOUND"]), ("WRITES_SYSTEM", access["WRITES_SYSTEM"]), ("RANDOM", access["READS_RANDOM"]), ("SECRET", access["READS_SECRET"]), ("READY", ready));

        Sig nothing = b.Const(0, Word);
        ModuleInstance ofSystem = b.Add(RegisterSelector.For(Word), "system_register",
        [
            ("REG", register),
            .. new[] { -4, -3, -1, 0 }.Select((int i) => (RegisterSelector.Port(i), nothing)),
            (RegisterSelector.Port(-2), outside["NUMBER"]), (RegisterSelector.Port(1), post), (RegisterSelector.Port(2), outside["NUMBER"]), (RegisterSelector.Port(3), b.Widen(power, Word)),
            (RegisterSelector.Port(4), outside["SPEED"]),
        ]);
        // One driver for both halves: every driver more makes the data wires slower for the whole board. A selector has no strength of its own, so an amplifier follows.
        b.DriveBus("drive_data", bus, b.Or("reads", access["READS_SOUND"], access["READS_SYSTEM"]), b.Gate(Gates.Buf, "amplifier", b.Pick("chosen_half", access["READS_SYSTEM"], sound["Q"], ofSystem["Q"])));
        b.Output("LEFT", sound["LEFT"]);
        b.Output("RIGHT", sound["RIGHT"]);
        return b.Build();
    }

    private static ModuleDef CreateAccess()
    {
        ModuleBuilder b = new ModuleBuilder("SystemAccess")
        {
            Title = "Access to sound and system",
            Summary = "Tells reads from writes and finds the registers of the system part.",
            Doc = "Two select wires come from U2, because sound and system have nine port numbers each. A write counts in the cycle in which READY is +.\n\n"
                + "READS_RANDOM and READS_SECRET are + from the beginning of a read. The part outside waits for READY itself, so that a slow read takes one number and not several.",
        };
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig sound = b.Input("SEL_SOUND", 1, NetRole.Control, true);
        Sig system = b.Input("SEL_SYSTEM", 1, NetRole.Control, true);
        // 2026-12-26: one reader on the wire that all chips share, not two.
        Sig direction = b.Gate(Gates.Buf, "direction_amplifier", b.Input("RW", 1, NetRole.Control));
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig isRead = b.Gate(Gates.IsPlus, "is_read", direction);
        Sig writes = b.And("write_ends", b.Gate(Gates.Nti, "is_write", direction), ready);
        Sig readsSystem = b.And("reads_system", system, isRead);
        Sig writesSystem = b.And("writes_system", system, writes);
        Sig lowMinus = b.Gate(Gates.Nti, "low_minus", register[0]);
        Sig lowZero = b.Gate(Gates.IsZero, "low_zero", register[0]);
        Sig lowPlus = b.Gate(Gates.IsPlus, "low_plus", register[0]);
        Sig highMinus = b.Gate(Gates.Nti, "high_minus", register[1]);
        Sig highZero = b.Gate(Gates.IsZero, "high_zero", register[1]);
        Sig highPlus = b.Gate(Gates.IsPlus, "high_plus", register[1]);
        b.Output("READS_SOUND", b.And("reads_sound", sound, isRead), NetRole.Control, true);
        b.Output("READS_SYSTEM", readsSystem, NetRole.Control, true);
        b.Output("WRITES_SOUND", b.And("writes_sound", sound, writes), NetRole.Control, true);
        b.Output("WRITES_SYSTEM", writesSystem, NetRole.Control, true);
        b.Output("READS_RANDOM", b.And("reads_random", system, isRead, lowMinus, highPlus), NetRole.Control, true);
        b.Output("READS_SECRET", b.And("reads_secret", system, isRead, lowPlus, highMinus), NetRole.Control, true);
        b.Output("WRITE_POST", b.And("write_post", writesSystem, lowPlus, highZero), NetRole.Control, true);
        b.Output("WRITE_POWER", b.And("write_power", writesSystem, lowZero, highPlus), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef CreatePower()
    {
        ModuleBuilder b = new ModuleBuilder("PowerSwitch")
        {
            Title = "Power switch",
            Summary = "Remembers a request to switch off (1) or to start again (2). Every other word is ignored.",
            Doc = "1 is + in the lowest trit, 2 is + - (3 - 1), and all other trits must be 0. The register can only be cleared by a reset, which is what follows anyway.\n\n"
                + "The chip cannot cut off its own supply. The real computer looks at the request and stops the clock, or presses the reset button.",
        };
        b.BufferReset();
        Sig data = b.Input("D", Word);
        Sig write = b.Input("WRITE", 1, NetRole.Control, true);
        Sig small = b.Add(Words.IsZero(Word - 2), "no_more_trits", ("A", data[2..Word]))["Z"];
        Sig isOff = b.And("is_1", b.Gate(Gates.IsPlus, "lowest_plus", data[0]), b.Gate(Gates.IsZero, "second_zero", data[1]));
        Sig isRestart = b.And("is_2", b.Gate(Gates.Nti, "lowest_minus", data[0]), b.Gate(Gates.IsPlus, "second_plus", data[1]));
        b.Output("REQUEST", b.Reg("request", data[0..2], b.And("takes", write, small, b.Or("known", isOff, isRestart)), resetTo: 0));
        return b.Build();
    }
}


/// <summary>
/// Tells the sound and system devices of the computer object what is written to U14, so that both always hold the same. A random number is asked for once,
/// in the cycle in which READY ends the read, although the circuit may settle more than once in a cycle.
/// </summary>
internal sealed class SystemOutsideBehavior : IMacroBehavior
{
    private readonly Computer _computer;
    private MacroPort _register = null!;
    private MacroPort _data = null!;
    private MacroPort _writesSound = null!;
    private MacroPort _writesSystem = null!;
    private MacroPort _random = null!;
    private MacroPort _secret = null!;
    private MacroPort _ready = null!;
    private MacroPort _number = null!;
    private MacroPort _speed = null!;
    private int _answer;

    public SystemOutsideBehavior(Computer computer)
    {
        _computer = computer;
    }

    public bool HasAnswered { get; private set; }

    private bool IsAsked => _random.Read() > 0 || _secret.Read() > 0;

    public void Bind(MacroPins pins)
    {
        _register = pins["REG"];
        _data = pins["D"];
        _writesSound = pins["WRITES_SOUND"];
        _writesSystem = pins["WRITES_SYSTEM"];
        _random = pins["RANDOM"];
        _secret = pins["SECRET"];
        _ready = pins["READY"];
        _number = pins["NUMBER"];
        _speed = pins["SPEED"];
    }

    public void Evaluate()
    {
        if (IsAsked && _ready.Read() > 0 && !HasAnswered)
        {
            _answer = _computer.System.Read(_random.Read() > 0 ? 2 : -2);
            HasAnswered = true;
        }
        _number.Drive(HasAnswered ? _answer : 0);
        _speed.Drive(_computer.System.ClockKilohertz);
    }

    /// <summary>An envelope goes on in the gates alone. Before a program changes a voice, somebody brings the computer object up to date here.</summary>
    internal Action? BeforeSound { get; set; }

    public void ClockEdge()
    {
        // The wait-state switches can be moved in the very cycle that was going to be the last. The answer is then kept for the real last one.
        HasAnswered = HasAnswered && _ready.Read() <= 0 && IsAsked;
        if (_writesSound.Read() > 0)
        {
            BeforeSound?.Invoke();
            _computer.Sound.Write(_register.Read(), _data.Read());
        }
        else if (_writesSystem.Read() > 0)
        {
            _computer.System.Write(_register.Read(), _data.Read());
        }
    }

    public void Forget()
    {
        HasAnswered = false;
    }

    /// <summary>Goes on in the middle of the transaction that the same part of another board is in.</summary>
    public void CopyFrom(SystemOutsideBehavior other)
    {
        HasAnswered = other.HasAnswered;
        _answer = other._answer;
    }
}
