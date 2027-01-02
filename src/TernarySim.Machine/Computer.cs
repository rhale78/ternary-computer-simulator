using TernarySim.Core;

namespace TernarySim.Machine;

public sealed record ComputerOptions
{
    /// <summary>19,683 trytes, or shorter and padded.</summary>
    public short[]? Rom { get; init; }

    public ISectorStore? Disk { get; init; }

    public IHostFiles? HostFiles { get; init; }

    public TimeProvider Time { get; init; } = TimeProvider.System;

    public int WaitStates { get; init; } = 2;

    /// <summary>The board's switches: the value CFG takes at reset. The default turns all five features on.</summary>
    public int Switches { get; init; } = Computer.AllFeatures;

    /// <summary>False builds a machine without the 4,782,969 trytes of upper RAM.</summary>
    public bool UpperRam { get; init; } = true;

    /// <summary>Which caches the processor was built with, see <see cref="Computer.LargeCache"/>. Null: the large ones, unless there is no upper RAM.</summary>
    public bool? LargeCache { get; init; }

    /// <summary>See <see cref="Computer.LargeGuard"/>.</summary>
    public bool LargeGuard { get; init; }

    /// <summary>False builds a machine with an empty socket U25, see <see cref="Computer.HasMathChip"/>.</summary>
    public bool MathChip { get; init; } = true;

    /// <summary>Makes the random port repeatable.</summary>
    public int? RandomSeed { get; init; }
}

/// <summary>
/// Everything on the board except the CPU logic: memory, devices and the CPU state that the engines pass between them.
/// Not thread safe. The host feeds keys and mouse between two calls of an engine's Run.
/// </summary>
public sealed class Computer
{
    public const int PipeSwitch = 1;
    public const int ForwardSwitch = 3;
    public const int PredictSwitch = 9;
    public const int InstructionCacheSwitch = 27;
    public const int DataCacheSwitch = 81;

    /// <summary>Not on the board: the kernel turns the page guard on, because it alone can fill it.</summary>
    public const int GuardSwitch = 243;

    /// <summary>Not on the board either: the page guard gives each page a frame, see <see cref="Map"/>.</summary>
    public const int MapSwitch = 729;

    /// <summary>The five switches on the board.</summary>
    public const int AllFeatures = PipeSwitch + ForwardSwitch + PredictSwitch + InstructionCacheSwitch + DataCacheSwitch;

    /// <summary>All seven trits of CFG at +.</summary>
    public const int AllOfCfg = AllFeatures + GuardSwitch + MapSwitch;

    public const int ResetAddress = MemorySystem.RomCentre;

    // Device k is at k - FirstDevice.
    private const int FirstDevice = -1;

    private const int ClockedLines = (1 << InterruptController.DiskLine) | (1 << InterruptController.TimerLine) | (1 << InterruptController.CountersLine) | (1 << InterruptController.PinsLine);

    // Bit i for the line i of U24.
    private const int ClockedMoreLines = (1 << (InterruptController.AlarmLine - InterruptController.Lines)) | (1 << (InterruptController.BlocksLine - InterruptController.Lines))
        | (1 << (InterruptController.MathLine - InterruptController.Lines)) | (1 << (InterruptController.WatchLine - InterruptController.Lines));

    // 2026-12-26: up to device 16, U25. It was 14.
    private readonly IPortDevice?[] _devices = new IPortDevice?[19];

    // The chips that can take the bus, the one that goes first in front.
    private readonly IBusMaster[] _masters;

    // How far all devices but the timer are ahead of the CPU, see Delay.
    private long _ahead;

    public Computer(ComputerOptions options)
    {
        Memory = new MemorySystem(options.UpperRam);
        if (options.Rom is not null)
        {
            Memory.LoadRom(options.Rom);
        }
        WaitStates = options.WaitStates;
        Switches = options.Switches;
        LargeCache = options.LargeCache ?? options.UpperRam;
        LargeGuard = options.LargeGuard;
        Interrupts = new InterruptController();
        MoreInterrupts = new InterruptController(InterruptController.Lines);
        Timer = new TimerDevice(Interrupts);
        Keyboard = new KeyboardDevice(Interrupts);
        Clock = new ClockDevice(options.Time, MoreInterrupts);
        Video = new VideoDevice(Clock);
        Mouse = new MouseDevice(Interrupts, Video);
        // 2026-12-31: U12, U16 and U19 emptied both caches with every write, like the host bridge. Now MemorySystem.ChangedByChip names the trytes.
        Disk = new DiskController(Memory, Interrupts, options.Disk, () => WaitStates);
        Disk.Sleeps = (long left) => Sleeps is null ? Cpu.Halted : Sleeps(left);
        Host = new HostBridge(Memory, Interrupts, options.HostFiles, FlushCaches);
        Sound = new SoundDevice();
        Serial = new SerialPort(Interrupts);
        System = new SystemPort(Memory, Cpu, options.RandomSeed);
        Network = new NetworkPort(Memory, Interrupts, () => WaitStates);
        Pins = new PinsDevice(Interrupts, Header);
        Counters = new CounterDevice(Interrupts, Header);
        Dma = new DmaDevice(Memory, () => WaitStates, MoreInterrupts);
        MathChip = new MathDevice(MoreInterrupts) { IsThere = options.MathChip };
        Watcher = new WatchDevice(MoreInterrupts);
        Binary = new BinaryDevice();
        Memory.Moves = Watcher.See;
        _masters = [Disk.Master, Network.Master, Dma];
        _devices[(InterruptController.Base / 9) - FirstDevice] = Interrupts;
        _devices[(InterruptController.SecondBase / 9) - FirstDevice] = MoreInterrupts;
        _devices[(TimerDevice.Base / 9) - FirstDevice] = Timer;
        _devices[(KeyboardDevice.Base / 9) - FirstDevice] = Keyboard;
        _devices[(MouseDevice.Base / 9) - FirstDevice] = Mouse;
        _devices[(VideoDevice.Base / 9) - FirstDevice] = Video;
        _devices[(DiskController.Base / 9) - FirstDevice] = Disk;
        _devices[(HostBridge.Base / 9) - FirstDevice] = Host;
        _devices[(ClockDevice.Base / 9) - FirstDevice] = Clock;
        _devices[(SoundDevice.Base / 9) - FirstDevice] = Sound;
        _devices[(SerialPort.Base / 9) - FirstDevice] = Serial;
        _devices[(SystemPort.Base / 9) - FirstDevice] = System;
        _devices[(NetworkPort.Base / 9) - FirstDevice] = Network;
        _devices[(PinsDevice.Base / 9) - FirstDevice] = Pins;
        _devices[(CounterDevice.Base / 9) - FirstDevice] = Counters;
        _devices[(DmaDevice.Base / 9) - FirstDevice] = Dma;
        _devices[(MathDevice.Base / 9) - FirstDevice] = MathChip;
        _devices[(WatchDevice.Base / 9) - FirstDevice] = Watcher;
        _devices[(BinaryDevice.Base / 9) - FirstDevice] = Binary;
        Reset();
    }

    public MemorySystem Memory { get; }

    public CpuState Cpu { get; } = new();

    /// <summary>U9, the lines 0 to 8.</summary>
    public InterruptController Interrupts { get; }

    /// <summary>U24, the lines 9 to 17. It is heard only when U9 has nothing to say.</summary>
    public InterruptController MoreInterrupts { get; }

    public TimerDevice Timer { get; }

    public KeyboardDevice Keyboard { get; }

    public MouseDevice Mouse { get; }

    public VideoDevice Video { get; }

    public DiskController Disk { get; }

    public HostBridge Host { get; }

    public ClockDevice Clock { get; }

    public SoundDevice Sound { get; }

    public SerialPort Serial { get; }

    public SystemPort System { get; }

    public NetworkPort Network { get; }

    public PinsDevice Pins { get; }

    public CounterDevice Counters { get; }

    /// <summary>Copies and fills memory while the CPU has let go of the bus.</summary>
    public DmaDevice Dma { get; }

    /// <summary>U25 calculates with floating point numbers.</summary>
    public MathDevice MathChip { get; }

    /// <summary>U26 looks at the bus: it counts, and it asks for an interrupt when somebody touches a certain place in memory.</summary>
    public WatchDevice Watcher { get; }

    /// <summary>U27 calculates with binary numbers of 32 bits.</summary>
    public BinaryDevice Binary { get; }

    /// <summary>
    /// The math chip is in its socket. Without it its ports read 0, and programs calculate by software. The chip loses what it holds when it is taken out.
    /// </summary>
    public bool HasMathChip
    {
        get => MathChip.IsThere;
        set => MathChip.IsThere = value;
    }

    /// <summary>What the outside world puts on the header J10.</summary>
    public PinHeader Header { get; } = new();

    /// <summary>Extra cycles in every bus transaction, 0 or more.</summary>
    public int WaitStates
    {
        get => field;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    }

    /// <summary>
    /// The processor has caches of 3 times 729 trytes, which keep the upper RAM too (the standard since 2027-01-01), instead of 3 times 243. Not a switch that a program can see but a
    /// different chip: a board of gates must have been built for the same (CpuOptions.LargeCache). New caches are empty.
    /// </summary>
    /// <exception cref="InvalidOperationException">There is no upper RAM. The large cache would keep stores that memory ignores.</exception>
    public bool LargeCache
    {
        get => field;
        set
        {
            if (value && !Memory.HasUpper)
            {
                throw new InvalidOperationException("The large cache needs a machine with upper RAM.");
            }
            if (value != field)
            {
                field = value;
                FlushCaches();
            }
        }
    }

    /// <summary>
    /// The page guard has 81 entries in memory cells, 27 sets of three, instead of 27 in flip-flops (wish of the owner, 2027-01-02). Like the size of the
    /// caches a different chip and not a switch: a board of gates must have been built for the same (CpuOptions.LargeGuard). A new guard is empty, and the
    /// kernel fills it again as programs ask for their pages.
    /// </summary>
    public bool LargeGuard
    {
        get => Cpu.GuardSets == 27;
        set
        {
            if (value != LargeGuard)
            {
                Cpu.BuildGuard(value);
                // Nobody can step back into it: the entries of the old guard would mean other pages in this one.
                Epoch++;
            }
        }
    }

    /// <summary>The value CFG takes at the next reset.</summary>
    public int Switches { get; set; }

    /// <summary>
    /// Counts the times a device has written RAM behind the CPU's back. An engine whose caches hold data empties them
    /// when the number changes (the CFLUSH wire).
    /// </summary>
    public int CacheFlushes { get; private set; }

    /// <summary>Latched lines of both interrupt controllers, bit i for line i.</summary>
    public int PendingLines => Interrupts.Pending | (MoreInterrupts.Pending << InterruptController.Lines);

    /// <summary>Enabled lines of both interrupt controllers, bit i for line i.</summary>
    public int EnabledLines => Interrupts.Enabled | (MoreInterrupts.Enabled << InterruptController.Lines);

    public bool InterruptPending => Interrupts.Irq || MoreInterrupts.Irq;

    /// <summary>-10 - line. Only meaningful while <see cref="InterruptPending"/> is true.</summary>
    public int InterruptVector => Interrupts.Irq ? Interrupts.Vector : MoreInterrupts.Vector;

    /// <summary>Cycles until a device will act by itself, or long.MaxValue.</summary>
    public long CyclesUntilNextEvent
    {
        get
        {
            long lines = Math.Min(
                Math.Min(Disk.CyclesUntilEvent, Math.Min(Serial.CyclesUntilEvent, Network.CyclesUntilEvent)),
                Math.Min(Pins.CyclesUntilEvent, Counters.CyclesUntilEvent));
            // 2026-12-26: the alarm of the clock has a line now.
            lines = Math.Min(lines, Math.Min(Clock.CyclesUntilEvent, Math.Min(MathChip.CyclesUntilEvent, Watcher.CyclesUntilEvent)));
            return Math.Min(Timer.CyclesUntilEvent, lines == long.MaxValue ? lines : lines + _ahead);
        }
    }

    /// <summary>
    /// Cycles from the time of the devices until one of the chips U12, U16 and U19 asks for the bus. Negative when it has been asking for that long,
    /// long.MaxValue when none will ask. It does nothing before the engine has lent it the bus, so this is no event of the kind above.
    /// </summary>
    internal long CyclesUntilHold
    {
        get
        {
            long result = long.MaxValue;
            foreach (IBusMaster master in _masters)
            {
                result = Math.Min(result, master.CyclesUntilHold);
            }
            return result == long.MaxValue ? result : result + _ahead;
        }
    }

    /// <summary>One of these chips is at work, so every moment something moves.</summary>
    public bool IsMasterBusy => Array.Exists(_masters, (IBusMaster master) => master.IsBusy);

    /// <summary>An engine knows better than the processor state since when it sleeps and until when. See <see cref="DiskController.Sleeps"/>.</summary>
    internal Func<long, bool>? Sleeps { get; set; }

    /// <summary>One of these chips has the bus.</summary>
    internal bool IsBusTaken => Array.Exists(_masters, (IBusMaster master) => master.Owns);

    /// <summary>One of these chips asks for the bus or has it.</summary>
    internal bool IsBusWanted => Array.Exists(_masters, (IBusMaster master) => master.Wants);

    /// <summary>The CPU does not have the bus. The pauses of the other chips stand still meanwhile.</summary>
    internal bool IsLent { get; set; }

    public int ReadPort(int port)
    {
        IPortDevice? device = Find(port, out int register);
        return device is null ? 0 : device.Read(register);
    }

    public void WritePort(int port, int value)
    {
        Find(port, out int register)?.Write(register, value);
    }

    /// <summary>Lets the devices that count time see that CPU cycles have passed.</summary>
    public void Advance(long cycles)
    {
        if (cycles <= 0)
        {
            return;
        }
        Timer.Advance(cycles);
        long waited = Math.Min(_ahead, cycles);
        _ahead -= waited;
        cycles -= waited;
        Watcher.PassingUntil = Watcher.Now + cycles;
        Disk.Master.Advance(cycles, IsLent);
        Dma.Advance(cycles, IsLent);
        Serial.Advance(cycles);
        Network.Advance(cycles, IsLent);
        Pins.Advance(cycles);
        Counters.Advance(cycles);
        Clock.Advance(cycles);
        MathChip.Advance(cycles);
        Binary.Advance(cycles);
        Watcher.Advance(cycles, IsLent);
        Sound.Advance(cycles);
    }

    /// <summary>A sleeping processor sleeps on for these cycles, because nothing inside the machine will wake it.</summary>
    public void SleepOn(long cycles)
    {
        if (Watcher.IsCurious)
        {
            Watcher.Tell(WatchCount.Asleep, Watcher.Now + _ahead, Watcher.Now + _ahead + cycles);
        }
        Cpu.Cycles += cycles;
        Advance(cycles);
    }

    /// <summary>The processor has let go a cycle ago: the first of the chips that ask takes the wires.</summary>
    /// <returns>Cycles until it gives them back.</returns>
    internal long GrantBus()
    {
        return Array.Find(_masters, (IBusMaster master) => master.Wants)!.Grant();
    }

    /// <summary>How long the bus is away when it is lent after these cycles, counted from the time of the devices. Changes nothing.</summary>
    internal long PeekLoan(long within)
    {
        long result = 0;
        foreach (IBusMaster master in _masters)
        {
            long hold = master.CyclesUntilHold;
            result += hold != long.MaxValue && hold + _ahead <= within ? 1 + master.LoanLength : 0;
        }
        return result;
    }

    /// <summary>Cycles until the chip that has the bus gives it back.</summary>
    internal long CyclesUntilRelease()
    {
        return Array.Find(_masters, (IBusMaster master) => master.Owns)!.CyclesUntilRelease();
    }

    /// <summary>
    /// The devices have been advanced this much further than the CPU's cycle counter, because a port access ended later than the fetch that the
    /// counter shows. They wait until it has caught up.
    /// </summary>
    internal void Delay(int cycles)
    {
        Timer.Delay(cycles);
        _ahead += cycles;
    }

    /// <summary>
    /// The state came from the gates in the middle of a burst. A chip that has the bus cannot stand still for some cycles, even if its registers were
    /// ahead of the CPU before the gates took over.
    /// </summary>
    internal void CatchUp()
    {
        _ahead = 0;
    }

    /// <summary>The registers of the parts that count and latch, and of those that move memory: what they have moved is taken back, so they have to do it again.</summary>
    internal ClockedNote NoteClocked()
    {
        return new ClockedNote(Timer.Note, Interrupts.Pending, Interrupts.Enabled, Interrupts.Levels, Pins.Note, Counters.Note, Clock.Note, Dma.State, Disk.State, Network.Copy, _ahead,
            (MoreInterrupts.Pending, MoreInterrupts.Enabled, MoreInterrupts.Levels), MathChip.State, Sound.State, Watcher.Note, Binary.State);
    }

    /// <summary>These parts go back to a note.</summary>
    /// <param name="note">What they held.</param>
    /// <param name="behind">Cycles by which they were behind the CPU at that moment. Negative when they were ahead.</param>
    internal void GoBack(in ClockedNote note, long behind)
    {
        Timer.GoBack(note.Timer);
        Pins.GoBack(note.Pins);
        Counters.GoBack(note.Counters);
        Clock.GoBack(note.Clock.Registers, note.Clock.Left);
        Interrupts.GoBack(ClockedLines, note.Pending, note.Enabled, note.Levels);
        MoreInterrupts.GoBack(ClockedMoreLines, note.More.Pending, note.More.Enabled, note.More.Levels);
        if (!ReferenceEquals(Dma.State, note.Mover))
        {
            Dma.State = note.Mover;
        }
        if (!ReferenceEquals(Disk.State, note.Disk))
        {
            Disk.State = note.Disk;
        }
        Network.GoBack(note.Copy);
        MathChip.State = note.Math;
        Binary.State = note.Binary;
        Watcher.GoBack(note.Watch);
        if (!ReferenceEquals(Sound.State, note.Sound))
        {
            Sound.GoBack(note.Sound);
        }
        _ahead = note.Ahead;
        if (behind < 0)
        {
            Timer.Delay((int)-behind);
            _ahead -= behind;
            return;
        }
        Timer.Advance(behind);
        long waited = Math.Min(_ahead, behind);
        _ahead -= waited;
        Watcher.PassingUntil = Watcher.Now + behind - waited;
        Disk.Master.Advance(behind - waited, lent: false);
        Dma.Advance(behind - waited);
        Pins.Advance(behind - waited);
        Counters.Advance(behind - waited);
        Clock.Advance(behind - waited);
        MathChip.Advance(behind - waited);
        Binary.Advance(behind - waited);
        Watcher.Advance(behind - waited, lent: false);
        Sound.Advance(behind - waited);
    }

    /// <summary>False when the last instruction of the fast engine was a port access and its devices are ahead of the CPU, see <see cref="Delay"/>.</summary>
    internal bool DevicesAreLevel => _ahead == 0;

    /// <summary>Cycles by which the devices are ahead of the cycle that the engine has told them.</summary>
    internal long Ahead => _ahead;

    /// <summary>The reset button. RAM and VRAM keep their contents; the cycle and instruction counters restart.</summary>
    public void Reset()
    {
        Interrupts.Reset();
        MoreInterrupts.Reset();
        Timer.Reset();
        Keyboard.Reset();
        Mouse.Reset();
        Clock.Reset();
        Video.Reset();
        Disk.Reset();
        Host.Reset();
        Sound.Reset();
        Serial.Reset();
        System.Reset();
        Network.Reset();
        Pins.Reset();
        Counters.Reset();
        Dma.Reset();
        MathChip.Reset();
        Binary.Reset();
        Watcher.Reset();
        _ahead = 0;
        CpuState start = new() { Pc = ResetAddress, Cfg = Switches };
        start.BuildGuard(LargeGuard);
        start.CopyTo(Cpu);
        Epoch++;
        FlushCaches();
    }

    /// <summary>Goes up when the CPU state is replaced from outside, so engines can drop what they know about the past.</summary>
    internal int Epoch { get; private set; }

    /// <summary>After a snapshot was loaded over everything.</summary>
    internal void StateReplaced()
    {
        Memory.ArraysChanged();
        _ahead = 0;
        Epoch++;
        FlushCaches();
    }

    private void FlushCaches()
    {
        CacheFlushes++;
    }

    private IPortDevice? Find(int port, out int register)
    {
        int number = port + 4 - (9 * FirstDevice);
        if (number < 0 || number >= 9 * _devices.Length)
        {
            register = 0;
            return null;
        }
        register = (number % 9) - 4;
        return _devices[number / 9];
    }
}

/// <summary>Timer, counters, pins, clock chip, voices and the three chips that move memory, with the lines at the interrupt controller, for the undo log.</summary>
internal readonly record struct ClockedNote(
    (int Count, int Reload, bool Running) Timer,
    int Pending,
    int Enabled,
    int Levels,
    PinsDevice.Noted Pins,
    CounterDevice.Noted Counters,
    (ClockDevice.Noted Registers, int Left) Clock,
    DmaState Mover,
    DiskState Disk,
    NetworkCopy Copy,
    long Ahead,
    (int Pending, int Enabled, int Levels) More,
    MathState Math,
    SoundState Sound,
    WatchDevice.Noted Watch,
    BinaryState Binary);
