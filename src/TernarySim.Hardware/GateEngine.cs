using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Hardware.Cpu;
using TernarySim.Machine;

namespace TernarySim.Hardware;

/// <summary>How deep the circuit is computed.</summary>
public enum CircuitLevel
{
    /// <summary>Every gate by its truth table.</summary>
    Gates,

    /// <summary>Every gate by the state of its transistors. Slower, same results.</summary>
    Transistors,
}

/// <summary>
/// Runs the mainboard on the memory and the devices of a <see cref="Computer"/>. While the engine is live the processor state is in
/// the circuit; <see cref="Store"/> brings it back into <see cref="Computer.Cpu"/>, so that the fast engine can go on, and the next step
/// loads it again. <see cref="Rewind"/> does the same without letting the pipeline finish. Not thread safe.
/// </summary>
public sealed partial class GateEngine
{
    private readonly Computer _computer;
    private readonly CpuState _cpu;
    private readonly ICircuitSimulator _simulator;
    private readonly BoardProbe _probe;
    private readonly SerialTransfer _serial;
    private readonly NetworkTransfer _network;
    private readonly CounterTransfer _counters;
    private readonly PinsTransfer _pins;
    private readonly DmaTransfer _mover;
    private readonly DiskTransfer _disk;
    private readonly ClockTransfer _clock;
    private readonly MathTransfer _math;
    private readonly WatchTransfer _watch;
    private readonly BinaryTransfer _binary;
    private readonly HostTransfer _host;

    // Only where the video controller is made of gates. The usual part works on the computer object itself.
    private readonly VideoTransfer? _video;

    private readonly SystemTransfer _system;
    private readonly KeyboardTransfer _keyboard;
    private readonly MouseTransfer _mouse;

    // The chips that go on by themselves while the processor sleeps, beside the timer.
    private readonly IDeviceTransfer[] _chips;

    // Those and the clock, whose time the engine takes care of itself.
    private readonly IDeviceTransfer[] _askers;

    private readonly bool _hasLargeCache;

    /// <summary>Builds the board. The computer is not touched before the first step or <see cref="Load"/>.</summary>
    /// <param name="computer">Its memory and devices.</param>
    /// <param name="options">How the processor is built.</param>
    /// <param name="level">How deep the circuit is computed.</param>
    /// <param name="leavesOut">False computes every gate in every cycle, also in chips where nothing changes. Slower, same results.</param>
    public GateEngine(Computer computer, CpuOptions options, CircuitLevel level = CircuitLevel.Gates, bool leavesOut = true)
    {
        _computer = computer;
        _hasLargeCache = options.LargeCache;
        _guard = options.LargeGuard ? new GuardSram[3] : null;
        _cpu = computer.Cpu;
        Level = level;
        Design = Board.Elaborate(options);
        IReadOnlyCollection<string>? restful = leavesOut ? Board.RestfulChips : null;
        _simulator = level == CircuitLevel.Gates ? new CircuitSimulator(Design, CreateMacro, restful) : new TransistorSimulator(Design, CreateMacro, restful);
        _probe = new BoardProbe(_simulator);
        _serial = new SerialTransfer(_simulator, computer.Serial);
        _network = new NetworkTransfer(_simulator, computer.Network);
        _counters = new CounterTransfer(_simulator, computer.Counters);
        _pins = new PinsTransfer(_simulator, computer.Pins);
        _mover = new DmaTransfer(_simulator, computer.Dma);
        _disk = new DiskTransfer(_simulator, computer.Disk);
        _clock = new ClockTransfer(_simulator, computer.Clock);
        _math = new MathTransfer(_simulator, computer.MathChip);
        _watch = new WatchTransfer(_simulator, computer.Watcher);
        _binary = new BinaryTransfer(_simulator, computer.Binary);
        _host = new HostTransfer(_simulator, computer);
        _system = new SystemTransfer(_simulator, computer);
        _keyboard = new KeyboardTransfer(_simulator, computer.Keyboard);
        _mouse = new MouseTransfer(_simulator, computer.Mouse);
        _video = options.EveryGate ? new VideoTransfer(_simulator, computer, _frames) : null;
        _chips = [_serial, _network, _counters, _pins, _mover, _disk, _keyboard, _mouse, _math, _watch, _binary, _system];
        _askers = [.. _chips, _clock];
        Pipeline = new PipelineView(_simulator, Board.CpuPath);
        _simulator.Set("CLK", -1);
        SetSwitches();
    }

    public Design Design { get; }

    public ICircuitSimulator Simulator => _simulator;

    public CircuitLevel Level { get; }

    /// <summary>Reads what each pipeline stage holds and does in the present cycle.</summary>
    public PipelineView Pipeline { get; }

    /// <summary>
    /// Where to stop. May be shared with the fast engine. Code rules stop before the instruction, data and port rules right after the
    /// one with the access. To make that possible, instructions are fetched one at a time as long as there is a data or port rule.
    /// A new rule counts from the next fetch on: instructions that are already in the pipeline of a live engine run through.
    /// <see cref="Store"/> empties the pipeline first, <see cref="Rewind"/> forgets them.
    /// </summary>
    public BreakpointSet Breakpoints { get; set; } = new BreakpointSet();

    /// <summary>
    /// While the processor sleeps in HLT and only counters move, <see cref="Run"/> and <see cref="StepInstruction"/> set the counters forward to the next
    /// timer event instead of computing each idle cycle. Off: every cycle is computed.
    /// </summary>
    public bool SkipIdleCycles { get; set; } = true;

    /// <summary>True while the circuit holds the processor state; false after <see cref="Store"/> and when the computer was reset or replaced.</summary>
    public bool IsLive => _isLive && _epoch == _computer.Epoch;

    /// <summary>
    /// Watchpoint when the last <see cref="Store"/> or <see cref="Rewind"/> let an access through that a data or port rule asks for. The machine stands
    /// right behind it, and <see cref="BreakpointSet.LastHit"/> is the rule. The next step in the circuit starts afresh and would not mention it.
    /// </summary>
    public StopReason StopOnLeaving { get; private set; }

    /// <summary>Called before each clock cycle that is computed, while the circuit has settled. Also for those in which the pipeline is only emptied.</summary>
    public Action? BeforeCycle { get; set; }

    /// <summary>Clock cycles that were computed in the circuit since this engine was made.</summary>
    public long SimulatedCycles { get; private set; }

    /// <summary>Interrupts accepted since this engine was made.</summary>
    public long Interrupts { get; private set; }

    /// <summary>Quarter of the clock cycle, 0 to 3, for clock levels -, 0, +, 0. Registers change on the way into 2.</summary>
    public int Phase { get; private set; }

    /// <summary>One clock cycle. If the clock stands in the middle of a cycle, finishes that one.</summary>
    public StopReason StepCycle()
    {
        DropReplaced();
        if (Phase == 0)
        {
            StopReason reason = Prepare();
            if (reason != StopReason.Budget)
            {
                return reason;
            }
        }
        if (Phase < 2)
        {
            Tick();
        }
        SetPhase(0);
        return CheckAccess();
    }

    /// <summary>A quarter of a clock cycle.</summary>
    public StopReason StepPhase()
    {
        DropReplaced();
        if (Phase == 0)
        {
            StopReason reason = Prepare();
            if (reason != StopReason.Budget)
            {
                return reason;
            }
        }
        else if (Phase == 1)
        {
            Tick();
        }
        SetPhase((Phase + 1) % 4);
        return StopReason.Budget;
    }

    /// <summary>
    /// Runs until the next instruction or the entry of an interrupt is over, so that <see cref="ObserveOldest"/> shows another place. The instructions
    /// behind it are then already under way. Returns Halted when the processor sleeps and no device on the board will wake it.
    /// </summary>
    public StopReason StepInstruction()
    {
        FinishCycle();
        (long Instructions, long Interrupts) before = Progress;
        while (Progress == before)
        {
            StopReason reason = RunCycle(long.MaxValue);
            if (reason != StopReason.Budget)
            {
                return reason;
            }
            if (_idleCycles > 3 && !MovesMemory && !_probe.CanWake(LinesThatWillAsk()))
            {
                return StopReason.Halted;
            }
        }
        return StopReason.Budget;
    }

    /// <summary>
    /// Runs for this many clock cycles. Returns early at a breakpoint, when the program switches the power, or when the processor sleeps and nothing
    /// on the board will ever wake it.
    /// </summary>
    public StopReason Run(long maxCycles)
    {
        FinishCycle();
        long end = _cpu.Cycles > long.MaxValue - maxCycles ? long.MaxValue : _cpu.Cycles + maxCycles;
        while (_cpu.Cycles < end)
        {
            StopReason reason = RunCycle(end - _cpu.Cycles);
            if (reason != StopReason.Budget)
            {
                return reason;
            }
        }
        return IsLive && _probe.IsAsleep ? StopReason.Halted : StopReason.Budget;
    }

    /// <summary>
    /// Lets a sleeping processor sleep on for at most this many clock cycles. Returns Budget as soon as it is awake: the cycles that follow are work
    /// and take far longer to compute than the ones that were skipped, so the caller has to look at the time again.
    /// </summary>
    public StopReason Sleep(long maxCycles)
    {
        FinishCycle();
        long end = _cpu.Cycles > long.MaxValue - maxCycles ? long.MaxValue : _cpu.Cycles + maxCycles;
        while (_cpu.Cycles < end && IsLive && _probe.IsAsleep)
        {
            StopReason reason = RunCycle(end - _cpu.Cycles);
            if (reason != StopReason.Budget)
            {
                return reason;
            }
        }
        return IsLive && _probe.IsAsleep ? StopReason.Halted : StopReason.Budget;
    }

    /// <summary>
    /// Shows the registers as they are in the circuit right now, without disturbing it. PC is the oldest instruction that has not finished.
    /// Flags may already be those of a younger one, because Execute sets them before Writeback writes registers; <see cref="ObserveOldest"/> corrects that.
    /// </summary>
    public void Observe(CpuState target)
    {
        _cpu.CopyTo(target);
        if (IsLive)
        {
            T18.Store(_simulator, Board.CpuPath, target, _guard);
            target.Pc = _probe.OldestAddress();
        }
    }

    private StopReason RunCycle(long limit)
    {
        StopReason reason = Prepare();
        if (reason != StopReason.Budget)
        {
            return reason;
        }
        Tick();
        reason = CheckAccess();
        if (reason != StopReason.Budget)
        {
            return reason;
        }
        return _idleCycles > 3 && !SkipIdle(limit - 1) ? StopReason.Halted : StopReason.Budget;
    }

    /// <summary>Everything that must be right before the clock may rise: state, switches, power and breakpoints.</summary>
    private StopReason Prepare()
    {
        if (!IsLive)
        {
            Load();
        }
        if (_computer.System.PowerRequest != PowerRequest.None)
        {
            return _computer.System.PowerRequest == PowerRequest.Off ? StopReason.PowerOff : StopReason.Reset;
        }
        if (_access is not null)
        {
            StopReason watched = CheckAccess();
            if (watched != StopReason.Budget)
            {
                return watched;
            }
        }
        bool hold = (_oneAtATime || Breakpoints.WatchesAccess) && !_probe.IsPipelineEmpty();
        if (_isHeld != hold)
        {
            Hold(hold);
        }
        SeeOutside();
        return Breakpoints.IsEmpty ? StopReason.Budget : CheckCode();
    }

    /// <summary>The clock rises once and the circuit settles. It must have settled before.</summary>
    private void Tick()
    {
        BeforeCycle?.Invoke();
        NotePast();
        _cpu.Instructions += _probe.FinishedInstructions();
        Interrupts += _probe.TakesInterrupt() ? 1 : 0;
        NoteAccess();
        NoteCause();
        _video?.NoteWrite();
        if (_simulator is TransistorSimulator { Phase: ClockPhase.Rising } transistors)
        {
            transistors.AdvancePhase();
        }
        else
        {
            _simulator.Step();
        }
        _video?.PassOn();
        _cpu.Cycles++;
        SimulatedCycles++;
        _idleCycles = _probe.IsAsleep && !_probe.HasInterrupt ? _idleCycles + 1 : 0;
    }

    /// <summary>U12, U16 or U19 has something to move, so memory changes without the processor.</summary>
    private bool MovesMemory => Array.Exists(_chips, (IDeviceTransfer chip) => chip.MovesMemory);

    /// <summary>A chip has raised its wire, and the latch of the interrupt controller sees it with the next clock edge.</summary>
    private bool HasJustAsked => Array.Exists(_askers, JustAsked);

    private bool JustAsked(IDeviceTransfer chip)
    {
        return chip.Asks && !_probe.HasRequest(chip.Line);
    }

    /// <summary>Bit i for line i.</summary>
    private int LinesThatWillAsk()
    {
        int lines = 0;
        foreach (IDeviceTransfer chip in _askers)
        {
            lines |= JustAsked(chip) || chip.WillAsk ? 1 << chip.Line : 0;
        }
        return lines;
    }

    /// <summary>Lets time pass for a sleeping processor. False when nothing will ever happen by itself.</summary>
    private bool SkipIdle(long limit)
    {
        if (HasJustAsked || MovesMemory)
        {
            // Such a chip works on while the processor sleeps, and all of it happens in the circuit.
            return true;
        }
        long untilEvent = _probe.CyclesUntilTick();
        int busy = 0;
        for (int i = 0; i < _chips.Length; i++)
        {
            if (_chips[i].IsBusy)
            {
                // The chip counts too. The device of the fast engine does the same in one go, and the chip takes over the result.
                _chips[i].Store();
                untilEvent = Math.Min(untilEvent, _chips[i].CyclesUntilEvent);
                busy |= 1 << i;
            }
        }
        if (_clock.IsBusy)
        {
            _clock.Store();
            untilEvent = Math.Min(untilEvent, _clock.CyclesUntilEvent);
        }
        if (untilEvent == long.MaxValue || !_probe.InterruptsEnabled)
        {
            return false;
        }

        // The last cycles before the event are computed, so the event itself happens in the circuit.
        long skip = Math.Min(untilEvent - 2, limit);
        if (!SkipIdleCycles || skip <= 0)
        {
            return true;
        }
        _clock.Skip(skip);
        for (int i = 0; i < _chips.Length; i++)
        {
            if ((busy & (1 << i)) != 0)
            {
                _chips[i].Skip(skip);
            }
        }
        _cpu.Cycles += skip;
        Causes.Sleep(skip);
        _probe.PassTime(skip, T3.Wrap18(_cpu.Cycles));
        _video?.LoadBeam();
        _simulator.Settle();
        return true;
    }

    /// <summary>
    /// After a reset or a snapshot the computer is newer than the circuit. The cycle that was under way belongs to the past and must not
    /// write into the new machine.
    /// </summary>
    private void DropReplaced()
    {
        if (_isLive && !IsLive)
        {
            Phase = 0;
            _abandoned = true;
            _isLive = false;
        }
    }

    private void FinishCycle()
    {
        DropReplaced();
        if (Phase == 1)
        {
            Tick();
        }
        SetPhase(0);

        // The host may have pressed a key since the last call. It takes a few cycles until an interrupt has come through.
        _idleCycles = 0;
    }

    /// <summary>Moves the clock wire without a rising edge: that one belongs to <see cref="Tick"/>.</summary>
    private void SetPhase(int phase)
    {
        if (phase == Phase)
        {
            return;
        }
        if (_simulator is TransistorSimulator transistors)
        {
            while ((int)transistors.Phase != phase)
            {
                transistors.AdvancePhase();
            }
        }
        Phase = phase;
        _simulator.Set("CLK", phase switch { 0 => -1, 2 => 1, _ => 0 });
        _simulator.Settle();
    }
}
