using TernarySim.Core;
using TernarySim.Hardware;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Protocol;
using TernarySim.SystemImage;

namespace TernarySim.Server.Machine;

public sealed partial class MachineHost
{
    /// <summary>The clock the kernel is made for, and the pace of time for a sleeping machine without a speed limit.</summary>
    private const double NominalHz = 5_000_000;

    /// <summary>Below this a timer tick would come before the last one is dealt with, so programs are told the nominal clock.</summary>
    private const double LowestToldHz = 1_000_000;

    /// <summary>With a faster clock the circuits run without anybody writing down each instruction.</summary>
    private const double SlowestUntraced = 2000;

    private const double BurstSeconds = 0.003;
    private const double DemoPeriod = 0.1;

    /// <summary>A sleeping machine is looked after at least this often, well before its pacer starts to forget time.</summary>
    private const double LongestRest = 0.02;
    private const long SmallChunk = 2_000;
    private const long LargestChunk = 4_000_000;
    private const long TracedChunk = 3_000;
    private const double TracePeriod = 1.0 / 30;

    private string EndText => IsBare ? BareEnd : NothingWakes;

    private const string NothingWakes = "HLT with interrupts switched off: only a reset can wake the CPU";

    private readonly Pacer _pacer = new Pacer();
    private readonly Pacer _idlePacer = new Pacer();
    private readonly Queue<char> _typed = new Queue<char>();
    private readonly MouseFeed _mouse;
    private bool _powered;
    private bool _running;
    private StopInfo? _stop = new StopInfo("poweroff", "The machine is switched off");
    private double _clockHz = NominalHz;
    private string _mode = "auto";
    private Features _features = new Features();
    private bool _rebuilding;
    private StepGoal? _goal;

    /// <summary>The program in which the present goal began, and whether it has ended before the goal was reached.</summary>
    private int? _goalPid;

    /// <summary>The thread that is being stepped. Others may run through the same lines meanwhile. Null in the kernel and without one.</summary>
    private int? _goalThread;
    private bool _goalIsLost;
    private StepBatch? _batch;
    private Breakpoint? _runTo;
    private bool _onGates;
    private bool _circuitSleeps;

    /// <summary>A watched access ended while a running machine left the circuits. The machine still has to stop for it.</summary>
    private bool _stopDue;
    private long _chunk = 100_000;
    private double _busyUntil;
    private double _nextTraceAt;
    private double _nextDemoStep;

    // Measured speed of the circuit engines in cycles per second. The start values are cautious guesses.
    private double _gateHz;
    private double _transistorHz;

    private long _circuitCycles;

    private int Phase => _onGates ? Circuit!.Phase : 0;

    private ICircuitEngine? Circuit => _circuits.Source as ICircuitEngine;

    /// <summary>Some browser shows circuits or the pipeline.</summary>
    private bool _watched;

    /// <summary>
    /// In auto mode recording comes first: only the fast engine can note what it changes, and its notes are worth nothing
    /// once another engine has moved the state on. A machine that stands still can always be shown in the circuits.
    /// </summary>
    private bool CircuitsWanted => WantsCircuits(_running);

    private double CircuitHz => Circuit?.Transistors == true ? _transistorHz : _gateHz;

    /// <summary>The circuits alone can keep up, or the user asked for nothing else.</summary>
    private bool CircuitsOnly => StaysOnCircuits(_running);

    /// <summary>
    /// The user goes clock cycle by clock cycle, so the circuits stay exactly where they are. Otherwise a machine that stands still shows its next
    /// instruction alone in Execute, and then the registers, the code, the pipeline and the gates all speak of the same instruction.
    /// </summary>
    private bool _keepsCycle;

    private bool WantsCircuits(bool running)
    {
        return Circuit is not null && (_mode is "gates" or "transistors" || (_mode == "auto" && _watched && !(running && _fast.Recording)));
    }

    private bool StaysOnCircuits(bool running)
    {
        return WantsCircuits(running) && (_mode is "gates" or "transistors" || (_clockHz > 0 && _clockHz <= Math.Max(CircuitHz, 1000) * 0.6));
    }

    /// <returns>Seconds until more cycles are due.</returns>
    private double Advance()
    {
        double now = Now;
        double demoWait = StepDemo(now);
        if (!_powered || !_running)
        {
            return demoWait;
        }
        double end = now + SliceSeconds;
        long before = _cpu.Cycles;
        double wait;
        if (_batch is null && _goal is null)
        {
            SelectEngine();
        }
        if (_stopDue)
        {
            _stopDue = false;
            React(StopReason.Watchpoint);
            return demoWait;
        }
        if (_batch is not null)
        {
            RunBatch(end);
            wait = 0;
        }
        else if (_goal is not null)
        {
            wait = RunGoal(end);
        }
        else
        {
            wait = _clockHz > 0 ? RunPaced(end) : RunFree(end);
        }
        if (_cpu.Cycles != before)
        {
            _lastCycleAt = Now;
        }
        return Math.Min(wait, demoWait);
    }

    private double StepDemo(double now)
    {
        if (_circuits.Source is not DemoCircuit demo)
        {
            return 0.25;
        }
        if (now >= _nextDemoStep)
        {
            _nextDemoStep = now + DemoPeriod;
            demo.Step();
        }
        return _nextDemoStep - now;
    }

    private double RunPaced(double end)
    {
        long due = _pacer.Due(Now);
        while (due > 0 && _running && _goal is null)
        {
            long ran = RunSome(Math.Min(due, HasInput ? SmallChunk : _chunk), end);
            due -= ran;
            _pacer.Used(ran);
            if (Now >= end)
            {
                break;
            }
        }
        return _running ? Rest(_pacer) : 0;
    }

    /// <summary>Typed text or clicks that wait until the machine is done with those before.</summary>
    private bool HasInput => _typed.Count > 0 || _mouse.IsWaiting;

    private bool AsleepOnFast => !_onGates && _cpu.Halted && !_computer.InterruptPending && !HasInput && _computer.Keyboard.Count == 0;

    /// <summary>
    /// How long there is nothing to do. A sleeping CPU needs no attention before the next event of a device; keys and the
    /// mouse wake this thread.
    /// </summary>
    private double Rest(Pacer pacer)
    {
        long cycles = 1;
        if (AsleepOnFast)
        {
            cycles = Math.Max(1, _computer.CyclesUntilNextEvent);
        }
        // Sleeping less than a millisecond costs more than it gives.
        return Math.Max(cycles == 1 ? pacer.UntilNext() : Math.Min(pacer.UntilNext(cycles), LongestRest), 0.001);
    }

    /// <summary>
    /// No speed limit while there is work. In HLT, time passes at the nominal clock, so that a prompt with a blinking
    /// cursor does not keep the real processor busy and a sleep of one second takes about one second.
    /// </summary>
    private double RunFree(double end)
    {
        while (_running && _goal is null)
        {
            double now = Now;
            if (now >= end)
            {
                return 0;
            }
            long due = _idlePacer.Due(now);
            if (_onGates ? _circuitSleeps : _cpu.Halted && !_computer.InterruptPending)
            {
                if (due <= 0 && !HasInput && _computer.Keyboard.Count == 0)
                {
                    return Rest(_idlePacer);
                }
                due = Math.Max(due, 1);
                if (_onGates)
                {
                    FeedInput();
                    _idlePacer.Used(RunCircuit(due, end));
                    continue;
                }
                _idlePacer.Used(RunSome(Math.Min(due, Math.Max(1, _computer.CyclesUntilNextEvent)), end));
                _busyUntil = now + 0.002;
                if (_running && AsleepOnFast)
                {
                    // Not once more round the loop: on a slow computer the next cycle would be due by then, and so on for ever.
                    return Rest(_idlePacer);
                }
                continue;
            }
            // Shortly after a sleep the next one is probably near. Small portions then notice it in time. With a cable to
            // another computer they always must: a large portion would leap over the sleep in which a program waits for an answer.
            bool small = now < _busyUntil || HasInput || _computer.Serial.Cable.Plug == SerialPlug.Cable
                || _computer.Network.Cable.Station != 0;
            // 2026-12-26: the portion also ends with the work. A thread that the host had held up took a large one, which leapt over
            // the sleeps in it, and Forgive() then dropped the time: a sleep of 10 s was over after one.
            _idlePacer.Used(RunSome(small ? SmallChunk : _chunk, end, untilSleep: true));
            _idlePacer.Forgive();
        }
        return 0;
    }

    /// <summary>Runs about this many cycles on the engine of the moment and deals with whatever stops it.</summary>
    /// <param name="untilSleep">Return as soon as the CPU sleeps. The time it sleeps is then not among the cycles.</param>
    /// <returns>Cycles that passed.</returns>
    private long RunSome(long cycles, double end, bool untilSleep = false)
    {
        ChangeMathSocket();
        FeedInput();
        if (_onGates)
        {
            return RunCircuit(cycles, end);
        }
        long before = _cpu.Cycles;
        long instructions = _cpu.Instructions;
        double start = Now;
        _fast.StopAtSleep = untilSleep;
        StopReason reason = _captureWatch is null ? RunFast(cycles) : RunWatched(cycles);
        _fast.StopAtSleep = false;
        long ran = _cpu.Cycles - before;
        if (reason == StopReason.Halted && ran < cycles && _cpu.I > 0 && !untilSleep)
        {
            // Nothing inside the machine will happen any more, only a key or the mouse can wake it. Time still passes.
            _computer.SleepOn(cycles - ran);
            ran = cycles;
        }
        if (_cpu.Instructions - instructions > ran / 16 && !(untilSleep && reason == StopReason.Halted))
        {
            // Sleeping goes by in no time at all and says nothing about how much work fits into a slice.
            AdaptChunk(cycles, Now - start);
        }
        React(reason);
        return Math.Max(ran, 1);
    }

    private StopReason RunFast(long cycles)
    {
        if (!_fast.CountAddresses)
        {
            return _fast.Run(cycles);
        }
        long end = _cpu.Cycles + cycles;
        if (cycles > TracedChunk)
        {
            // Too many to write down. Run most of them at full speed and look closely at the last few.
            if (Now < _nextTraceAt)
            {
                return _fast.Run(cycles);
            }
            _nextTraceAt = Now + TracePeriod;
            StopReason reason = _fast.Run(cycles - TracedChunk / 4);
            if (reason != StopReason.Budget)
            {
                return reason;
            }
        }
        while (_cpu.Cycles < end)
        {
            StopReason reason = _cpu.Halted ? _fast.Run(end - _cpu.Cycles) : _trace.Step();
            if (reason != StopReason.Budget)
            {
                return reason;
            }
        }
        return StopReason.Budget;
    }

    private void AdaptChunk(long cycles, double seconds)
    {
        if (cycles < _chunk)
        {
            return;
        }
        if (seconds < 0.001)
        {
            _chunk = Math.Min(_chunk * 2, LargestChunk);
        }
        else if (seconds > 0.003)
        {
            _chunk = Math.Max(_chunk / 2, SmallChunk);
        }
    }

    private void React(StopReason reason)
    {
        switch (reason)
        {
            case StopReason.Budget:
                break;
            case StopReason.Halted:
                if (_onGates)
                {
                    Circuit!.Peek(_circuitState);
                }
                if (Shown.Halted && Shown.I <= 0)
                {
                    Halt("halt", EndText);
                }
                break;
            case StopReason.Breakpoint:
            case StopReason.Watchpoint:
                StoppedByRule(reason);
                break;
            case StopReason.PowerOff:
                PowerOff("The program switched the machine off");
                break;
            case StopReason.Reset:
                if (IsBare)
                {
                    StartBare();
                    break;
                }
                Reset();
                break;
            case StopReason.Trap:
                Halt("trap", $"Trap {_cpu.Cause} at {_debug.NameWithOffset(_cpu.Epc)}");
                break;
        }
    }

    private void StoppedByRule(StopReason reason)
    {
        Breakpoint? hit = _fast.Breakpoints.LastHit;
        if (_runTo is not null && ReferenceEquals(hit, _runTo))
        {
            Halt("step", "Reached " + _debug.NameWithOffset(_cpu.Pc));
            return;
        }
        if (_trapStops.Exists((Breakpoint b) => ReferenceEquals(b, hit)))
        {
            // With something else than empty memory at the vector the program has a handler, and goes on.
            if (!StoppedAtEmptyVector())
            {
                _fast.Breakpoints.Remove(hit!.Id);
                _trapStops.Remove(hit);
            }
            return;
        }
        string place = _debug.NameWithOffset(_cpu.Pc);
        string text = reason == StopReason.Breakpoint
            ? "Breakpoint at " + place
            : hit?.Kind == BreakpointKind.Port
                ? $"Port {hit.Start} was used just before {place}"
                : $"Address {hit?.Start} was {(hit?.Access == DataAccess.Read ? "read" : "written")} just before {place}";
        Halt(reason == StopReason.Breakpoint ? "breakpoint" : "watchpoint", text);
        SendAll(new BreakpointsEvent("breakpoints", DescribeBreakpoints()), WireJson.Default.BreakpointsEvent, toViewers: true);
    }

    /// <summary>
    /// Steps over calls and lines run without the speed limit, always on the fast engine. While the CPU sleeps, for
    /// example because the program waits for a key, time passes at the nominal clock.
    /// </summary>
    /// <returns>Seconds until there is something to do again.</returns>
    private double RunGoal(double end)
    {
        LeaveCircuit();
        StepGoal goal = _goal!;
        while (Now < end)
        {
            if (_goalThread is int thread && !_os.HasThread(thread))
            {
                Halt("step", _goalThread == _goalPid ? "The program ended" : "The thread ended");
                return 0;
            }
            for (int i = 0; i < 1000; i++)
            {
                FeedInput();
                if (_cpu.Halted && !_computer.InterruptPending)
                {
                    long due = _idlePacer.Due(Now);
                    if (due <= 0)
                    {
                        return Rest(_idlePacer);
                    }
                    _idlePacer.Used(RunSome(Math.Min(due, Math.Max(1, _computer.CyclesUntilNextEvent)), end));
                    if (_running && AsleepOnFast)
                    {
                        return Rest(_idlePacer);
                    }
                }
                else
                {
                    React(_fast.CountAddresses ? _trace.Step() : _fast.Step());
                }
                if (!_running || !ReferenceEquals(_goal, goal))
                {
                    return 0;
                }
                if (goal.Reached && (_goalThread is null || _os.CurrentThread() == _goalThread))
                {
                    Halt("step", goal.Text);
                    return 0;
                }
                if (_goalIsLost)
                {
                    Halt("step", "The program ended");
                    return 0;
                }
            }
        }
        return 0;
    }

    // ---- circuits ----

    /// <summary>Moves the state of the CPU to the engine that should run now.</summary>
    private void SelectEngine()
    {
        if (CircuitsOnly)
        {
            EnterCircuit();
        }
        else
        {
            LeaveCircuit();
        }
    }

    private void EnterCircuit()
    {
        if (_onGates || Circuit is not ICircuitEngine engine)
        {
            return;
        }
        bool transistors = _mode == "transistors";
        if (engine.Transistors != transistors)
        {
            engine.Transistors = transistors;
        }
        engine.Load();
        _onGates = true;
        _circuitSleeps = false;
    }

    /// <summary>
    /// A machine that runs may finish what is in the pipeline. One that stands still, or counts its steps, may not: the user would see instructions
    /// run that nobody asked for. So the circuit then goes back to the instruction that is shown as the present one.
    /// </summary>
    /// <param name="exact">Forget what is in the pipeline even if the machine runs.</param>
    private void LeaveCircuit(bool exact = false)
    {
        _keepsCycle = false;
        if (!_onGates)
        {
            return;
        }
        if (exact || !_running || _batch is not null)
        {
            _onGates = false;
            Circuit!.Rewind();
            // A machine that stands still has nothing to stop. The hit is counted all the same.
            _stopDue |= _running && Circuit.StopOnLeaving == StopReason.Watchpoint;
            AddCircuitCounters();
            if (!_running)
            {
                // The user has seen the machine stand here, so a breakpoint on this instruction must not hold the next step.
                _fast.Breakpoints.NoteStop(_computer);
            }
            return;
        }
        long before = Circuit!.SimulatedCycles;
        long cycles = _cpu.Cycles;
        _onGates = false;
        Circuit.Store();
        _stopDue |= Circuit.StopOnLeaving == StopReason.Watchpoint;
        _circuitCycles += Circuit.SimulatedCycles - before;
        // Emptying the pipeline took time as well.
        _pacer.Used(_cpu.Cycles - cycles);
        _idlePacer.Used(_cpu.Cycles - cycles);
        AddCircuitCounters();
    }

    private long RunCircuit(long cycles, double end)
    {
        ICircuitEngine engine = Circuit!;
        // With a slow clock every idle cycle is worth seeing. With a fast one they would only heat the room.
        engine.SkipIdleCycles = _clockHz is 0 or > 2000;
        long firstCycle = _cpu.Cycles;
        long firstSimulated = engine.SimulatedCycles;
        double start = Now;
        StopReason reason = StopReason.Budget;
        while (_cpu.Cycles - firstCycle < cycles)
        {
            long left = cycles - (_cpu.Cycles - firstCycle);
            // With a clock that a person can follow, each cycle is looked at, so that the trace has every instruction.
            bool isTraced = _fast.CountAddresses && _clockHz is > 0 and <= SlowestUntraced;
            reason = _circuitSleeps ? engine.Sleep(left) : engine.Run(isTraced ? 1 : Math.Min(left, 8));
            if (isTraced)
            {
                engine.Peek(_circuitState);
                _trace.Observe(_circuitState);
            }
            _circuitSleeps = reason == StopReason.Halted;
            if (reason != StopReason.Budget || Now >= end)
            {
                break;
            }
        }
        long simulated = engine.SimulatedCycles - firstSimulated;
        double seconds = Now - start;
        if (seconds > 0.0005 && simulated > 0)
        {
            double speed = simulated / seconds;
            ref double measured = ref engine.Transistors ? ref _transistorHz : ref _gateHz;
            measured = measured == 0 ? speed : (measured * 0.9) + (speed * 0.1);
        }
        _circuitCycles += simulated;
        AddCircuitCounters();
        React(reason);
        // A CPU that sleeps without any timer lets no time pass. The time is over all the same.
        return reason == StopReason.Halted ? Math.Max(1, Math.Max(_cpu.Cycles - firstCycle, Math.Min(cycles, SmallChunk))) : Math.Max(1, _cpu.Cycles - firstCycle);
    }

    /// <summary>
    /// Finds out how fast the circuits are on this computer, while the machine is still off and its memory empty. What the
    /// CPU does meanwhile is forgotten by the reset that follows.
    /// </summary>
    private void MeasureCircuits()
    {
        if (Circuit is not ICircuitEngine engine)
        {
            return;
        }
        _computer.Reset();
        foreach (bool transistors in (bool[])[true, false])
        {
            engine.Transistors = transistors;
            engine.Load();
            _onGates = true;
            // The first cycles are slow because the code for them is still being compiled.
            engine.Run(20);
            _circuitSleeps = false;
            RunCircuit(long.MaxValue / 2, Now + 0.03);
            _onGates = false;
            engine.Store();
        }
    }

    /// <summary>In auto mode with a fast clock: a few real cycles in the circuits, so that the picture is a real moment.</summary>
    private bool BurstDue => _powered && _running && _goal is null && _batch is null && !_onGates && CircuitsWanted && !CircuitsOnly;

    private void BeginBurst()
    {
        EnterCircuit();
        long before = _cpu.Cycles;
        RunCircuit(long.MaxValue, Now + BurstSeconds);
        // Not what RunCircuit returns: that counts the time a sleeping CPU was given, and this one was given none.
        long ran = _cpu.Cycles - before;
        _pacer.Used(ran);
        _idlePacer.Used(ran);
        if (ran > 0)
        {
            _lastCycleAt = Now;
        }
    }

    // ---- state changes ----

    private void PowerOn()
    {
        _onGates = false;
        Array.Clear(_computer.Memory.Ram);
        Array.Clear(_computer.Memory.Vram);
        _computer.Memory.ClearUpper();
        _computer.Memory.ArraysChanged();
        StartClock();
        _powered = true;
        _running = true;
        Reset();
    }

    private void PowerOff(string reason)
    {
        // What stands behind the instruction that switched the power off is in the pipeline already, and must not happen any more.
        LeaveCircuit(true);
        StopClock();
        _powered = false;
        _typed.Clear();
        _mouse.Clear();
        _parts.CloseFiles?.Invoke();
        Halt("poweroff", reason);
        ClearPrograms();
    }

    /// <summary>The reset button. The machine keeps running if it ran.</summary>
    private void Reset()
    {
        ReadClock();
        _onGates = false;
        _circuitSleeps = false;
        _stopDue = false;
        _goal = null;
        _batch = null;
        RemoveRunTo();
        _typed.Clear();
        _mouse.Clear();
        _parts.CloseFiles?.Invoke();
        _computer.Reset();
        _fast.ClearStatistics();
        if (_fast.Recording)
        {
            _fast.Recording = false;
            _fast.Recording = true;
        }
        // What the circuit has counted and not yet handed over, for example while its speed was measured, belongs to the time before.
        Circuit?.TakeCounters();
        _circuitTotals = new Counters();
        _statsBefore = new Counters();
        _trace.Clear();
        _circuitCycles = 0;
        ClearPrograms();
        ResetMeasurement();
        if (_running)
        {
            _stop = null;
            StartPacers();
        }
        StateChanged();
        SyncPausedCircuit();
    }

    private void Run()
    {
        if (!_powered)
        {
            Notice("info", "The machine is switched off.");
            return;
        }
        if (!StaysOnCircuits(true))
        {
            // While it still stands: then what the circuits have not finished is given back, and not run by them without anybody asking for it.
            LeaveCircuit();
        }
        _running = true;
        _batch = null;
        // A step that never arrives, for example out of an endless loop, would go on without any speed limit.
        _goal = null;
        _stop = null;
        ResetMeasurement();
        StartPacers();
        StateChanged();
    }

    /// <summary>Stops running, for whatever reason, and shows the state at once.</summary>
    /// <param name="keepCycle">Show the circuits in exactly this clock cycle, with everything that is under way.</param>
    private void Halt(string kind, string text, bool keepCycle = false)
    {
        _running = false;
        _keepsCycle = keepCycle && _onGates;
        _stopDue = false;
        _goal = null;
        _batch = null;
        RemoveRunTo();
        _stop = new StopInfo(kind, text);
        if (!_onGates)
        {
            // Where the machine stands now the user has seen it stop. A breakpoint there must not hold the next step.
            _fast.Breakpoints.NoteStop(_computer);
        }
        SyncPausedCircuit();
        StateChanged();
    }

    /// <summary>
    /// While the machine stands still and circuits are on show, they hold its state. When nobody looks any more it stays
    /// there, so that somebody who looks again finds the same picture.
    /// </summary>
    private void SyncPausedCircuit()
    {
        if (!_powered || _running || !CircuitsWanted)
        {
            return;
        }
        EnterCircuit();
        if (!_keepsCycle)
        {
            long before = Circuit!.SimulatedCycles;
            Circuit.Approach();
            _circuitCycles += Circuit.SimulatedCycles - before;
            AddCircuitCounters();
        }
    }

    /// <summary>So many portions of work, and until this time, the change of the math chip may wait, see <see cref="ChangeMathSocket"/>.</summary>
    private int _socketWaits;
    private double _socketUntil;

    private void StartPacers()
    {
        double now = Now;
        _pacer.Start(_clockHz > 0 ? _clockHz : NominalHz, now);
        _idlePacer.Start(NominalHz, now);
    }

    private void RemoveRunTo()
    {
        if (_runTo is not null)
        {
            _fast.Breakpoints.Remove(_runTo.Id);
            _runTo = null;
        }
    }

    private void ApplyFeatures(Features features)
    {
        CpuOptions before = _features.ToCpu();
        _features = features with { WaitStates = Math.Clamp(features.WaitStates, 0, 8) };
        LeaveCircuit();
        int switches = _features.ToCfg();
        _computer.Switches = switches;
        // 2026-12-26: CFG was built anew here, which lost MAP. Now the five trits of the page are exchanged, and the one of the guard only when the page wants another state.
        _cpu.Cfg += switches - T3.Mask(_cpu.Cfg, Computer.AllFeatures);
        int guard = T3.GetTrit(_cpu.Cfg, 5);
        if (features.Guard is bool wanted && wanted != guard > 0)
        {
            _cpu.Cfg += Computer.GuardSwitch * ((wanted ? 1 : 0) - guard);
        }
        _computer.WaitStates = _features.WaitStates;
        _socketWaits = _running ? 10 : 0;
        _socketUntil = _running ? Now + 0.05 : 0;
        ChangeMathSocket();
        ChangeProcessor(before);
        SyncPausedCircuit();
        StateChanged();
    }

    /// <summary>
    /// Takes the math chip out of its socket or puts it in. An order to it is two numbers, the order and the result, and between these steps the chip
    /// must stay as it is, or a program would get a wrong number. Interrupts are off meanwhile, so the change waits until they are on. A program
    /// without a system may have them off for ever: after ten portions of work and 50 ms the change is made in any case.
    /// </summary>
    private void ChangeMathSocket()
    {
        if (_computer.HasMathChip == _features.MathChip || (_cpu.I <= 0 && (_socketWaits-- > 0 || Now < _socketUntil)))
        {
            return;
        }
        _computer.HasMathChip = _features.MathChip;
    }

    /// <summary>
    /// Builds the processor that the settings ask for, if it is another one than before. The caches and the page guard of the computer change together with the circuits
    /// in <see cref="ReplaceCircuits"/>, because until then the present circuit may still take over the machine.
    /// </summary>
    private void ChangeProcessor(CpuOptions before)
    {
        if (_features.ToCpu() == before)
        {
            return;
        }
        if (_parts.PrepareCircuits is null)
        {
            _computer.LargeCache = _features.LargeCache;
            _computer.LargeGuard = _features.LargeGuard;
            return;
        }
        Rebuild();
    }

    private void Rebuild()
    {
        if (_parts.PrepareCircuits is null || _rebuilding)
        {
            return;
        }
        _rebuilding = true;
        CpuOptions cpu = _features.ToCpu();
        Task.Run(() => _parts.PrepareCircuits(cpu)).ContinueWith((Task<Func<CircuitSet>> done) => Post(() =>
        {
            _rebuilding = false;
            if (done.IsFaulted)
            {
                Fail(done.Exception!.InnerException!);
                return;
            }
            LeaveCircuit();
            ReplaceCircuits(done.Result());
            if (_features.ToCpu() != cpu)
            {
                Rebuild();
            }
        }), TaskScheduler.Default);
    }

    /// <summary>Takes a newly built circuit into use. The browsers notice through the design hash.</summary>
    public void ReplaceCircuits(CircuitSet circuits)
    {
        LeaveCircuit();
        // The measured speeds stay as a good guess until the new circuit has run for a moment.
        _circuits = circuits;
        if (circuits.Source is ICircuitEngine engine)
        {
            _computer.LargeCache = engine.Options.LargeCache;
            _computer.LargeGuard = engine.Options.LargeGuard;
        }
        foreach (ClientSession client in _clients)
        {
            Watch(client, client.WatchItems);
        }
        SyncPausedCircuit();
        StateChanged();
    }

    /// <summary>Text is typed one key at a time and only when the last one was taken, and so are clicks, so that nothing gets lost.</summary>
    private void FeedInput()
    {
        _mouse.Feed(_cpu.Cycles, _clockHz);
        if (_typed.Count > 0 && _computer.Keyboard.Count == 0)
        {
            (int code, int character, bool shift) = KeyMap.For(_typed.Dequeue());
            _computer.Keyboard.Press(code, character, shift);
            _computer.Keyboard.Release(code, character);
        }
    }

    private void StateChanged()
    {
        _statusVersion++;
        _stateVersion++;
        foreach (ClientSession client in _clients)
        {
            client.FrameWanted = true;
        }
    }
}
