using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Machine;

public sealed partial class MachineHost
{
    private const int MaxWatches = 500;
    private const int MaxWindows = 20;
    private const int MaxWindowTrytes = 6561;
    private const int MaxTyped = 100_000;
    private const int MaxSteps = 100_000;
    private const double HighestHz = 1e9;

    /// <summary>Time for the machine to answer a key before the frame that shows it.</summary>
    private const double ReactionSeconds = 0.008;

    /// <summary>A step of more than one instruction, cycle or phase, done in slices so that others get their turn.</summary>
    private sealed record StepBatch(string Unit, int Count)
    {
        public int Done { get; set; }
    }

    private void Obey(ClientSession client, ClientMessage message)
    {
        switch (message.T)
        {
            case "subscribe":
                client.Blocks.Clear();
                client.Blocks.UnionWith(message.Blocks ?? []);
                client.FramePeriod = 1 / Math.Clamp(message.Fps <= 0 ? 30 : message.Fps, 1, MaxFps);
                client.Frame.ForgetEverything();
                client.FrameWanted = true;
                client.SeenSlow = -1;
                WishesChanged();
                break;
            case "watch":
                Watch(client, (message.Items ?? []).Where((WatchItem i) => i is { Path: not null, Kind: not null }).ToArray());
                WishesChanged();
                break;
            case "memory":
                client.Windows = (message.Windows ?? []).Where((MemoryWindow w) => w is not null).Take(MaxWindows).ToArray();
                client.Frame.ForgetType(Block.Memory);
                client.FrameWanted = true;
                break;
            case "run":
                Run();
                break;
            case "pause":
                if (_running)
                {
                    Pause();
                }
                break;
            case "step":
                Step(message.Unit ?? "instruction", Math.Clamp(message.Count ?? 1, 1, MaxSteps));
                break;
            case "runTo":
                RunTo(message.Address);
                break;
            case "reset":
                if (IsBare)
                {
                    StartBare();
                }
                else if (_powered)
                {
                    _running = true;
                    Reset();
                }
                break;
            case "power":
                SetPower(message.On);
                break;
            case "clock":
                SetClock(message.Hz);
                break;
            case "clockSync":
                SetClockSync(message.Mode);
                break;
            case "syncNow":
                SyncClockNow();
                break;
            case "engine":
                SetMode(message.Mode ?? "auto");
                break;
            case "features":
                ApplyFeatures(message.Features ?? new Features { FastAdder = _parts.FastAdder });
                break;
            case "key":
                Key(client, message);
                break;
            case "text":
                Type(message.Text ?? "");
                break;
            case "mouse":
                if (_powered)
                {
                    _mouse.Move(
                        Math.Clamp(message.Col, 0, 79), Math.Clamp(message.Row, 0, 24), message.Px, message.Py,
                        message.Buttons, message.Wheel, _cpu.Cycles, _clockHz);
                    ExpectChange();
                }
                break;
            case "pins":
                SetPins(client, message.Levels ?? [], message.First, message.Held);
                break;
            case "setRegister":
                ChangeState(() => SetRegister(message.Name ?? "", message.Value));
                break;
            case "setMemory":
                ChangeState(() => SetMemory(message.Address, message.Values ?? []));
                break;
            case "record":
                if (message.On)
                {
                    LeaveCircuit();
                }
                _fast.Recording = message.On;
                _statusVersion++;
                break;
            default:
                client.SendEvent(new NoticeEvent("notice", "warning", $"This server does not know the message '{message.T}'."), WireJson.Default.NoticeEvent);
                break;
        }
    }

    private void Watch(ClientSession client, WatchItem[] items)
    {
        client.WatchItems = items;
        client.Watches.Clear();
        client.Frame.ForgetType(Block.Nets);
        client.Frame.ForgetType(Block.Fets);
        client.Frame.ForgetType(Block.Activity);
        foreach (WatchItem item in items.Take(MaxWatches))
        {
            WatchedPart? part = WatchedPart.Resolve(item, _circuits.Catalog.Design, _parts.Transistors, out string? problem);
            if (part is null)
            {
                client.SendEvent(new NoticeEvent("notice", "warning", problem!), WireJson.Default.NoticeEvent);
                continue;
            }
            client.Watches.Add(part);
        }
        client.FrameWanted = true;
    }

    /// <summary>Works out what the browsers together need, so that nothing is computed for nobody.</summary>
    private void WishesChanged()
    {
        _watched = _clients.Any((ClientSession c) => c.Watches.Count > 0 || c.Blocks.Contains("pipeline") || c.Blocks.Contains("caches"));
        bool trace = _clients.Any((ClientSession c) => c.Blocks.Contains("trace"));
        if (trace != _fast.CountAddresses)
        {
            _fast.CountAddresses = trace;
            _trace.Clear();
        }
        // The slow blocks are made only for those who want them, so the present ones may be old.
        _stateVersion++;
        SyncPausedCircuit();
    }

    private void Step(string unit, int count)
    {
        if (!_powered)
        {
            Notice("info", "The machine is switched off.");
            return;
        }
        if (_running)
        {
            Pause();
        }
        switch (unit)
        {
            case "phase":
            case "cycle":
            case "instruction":
                StartBatch(unit, count);
                break;
            case "back":
                StepBack(count);
                break;
            case "fetch":
                StartAtFetch();
                break;
            case "over":
                LeaveCircuit();
                StartGoal(StepGoal.Over(_computer, _debug));
                break;
            case "line":
                LeaveCircuit();
                StartGoal(StepGoal.Line(_computer, _debug));
                break;
            case "into":
                LeaveCircuit();
                StartGoal(StepGoal.Into(_computer, _debug));
                break;
            case "out":
                LeaveCircuit();
                StartGoal(StepGoal.Out(_computer, _debug));
                break;
            default:
                Notice("warning", $"Unknown step '{unit}'.");
                break;
        }
    }

    /// <summary>Somebody who watches a slow machine in the circuits stops it because of what is to be seen right now.</summary>
    private void Pause()
    {
        Halt("pause", "Paused", CircuitsOnly);
    }

    /// <summary>
    /// Goes back to where nothing has happened yet of the present instruction, not even its fetch. From there clock steps show its whole way through the CPU.
    /// </summary>
    private void StartAtFetch()
    {
        if (Circuit is null)
        {
            Notice("info", "Following an instruction needs the circuits of the computer, which are not available.");
            return;
        }
        LeaveCircuit();
        EnterCircuit();
        Circuit.Follow();
        Halt("step", "Before the fetch of this instruction", true);
    }

    /// <summary>Does the first part of the step at once. That is all of it, unless the count is large.</summary>
    private void StartBatch(string unit, int count)
    {
        if (unit != "instruction" && Circuit is null)
        {
            if (_circuits.Source is DemoCircuit demo)
            {
                demo.Step();
            }
            Notice("info", "Clock steps need the circuits of the computer, which are not available. One instruction was run instead.");
            unit = "instruction";
            count = 1;
        }
        _batch = new StepBatch(unit, count);
        RunBatch(Now + SliceSeconds);
        if (_batch is not null)
        {
            _running = true;
            _stop = null;
            ResetMeasurement();
            StateChanged();
        }
    }

    /// <summary>Goes on with a step of many. Ends with a halt when all are done or something else stops the machine.</summary>
    private void RunBatch(double end)
    {
        StepBatch batch = _batch!;
        // Phases move the clock along -, 0, +, 0. Registers change on the way into +.
        bool clock = batch.Unit != "instruction";
        bool circuits = clock || (CircuitsWanted && !_fast.Recording);
        StopReason reason = StopReason.Budget;
        long before = 0;
        if (circuits)
        {
            EnterCircuit();
            before = Circuit!.SimulatedCycles;
        }
        else
        {
            LeaveCircuit();
        }
        do
        {
            FeedInput();
            reason = clock ? StepClock(batch.Unit == "phase") : circuits ? StepCircuit() : StepFast();
            batch.Done++;
        }
        while (batch.Done < batch.Count && reason == StopReason.Budget && Now < end);
        if (circuits)
        {
            _circuitCycles += Circuit!.SimulatedCycles - before;
            AddCircuitCounters();
        }
        if (batch.Done < batch.Count && reason == StopReason.Budget)
        {
            return;
        }
        if (reason == StopReason.Halted)
        {
            Halt("halt", (circuits ? _circuitState.I : _cpu.I) > 0 ? "The CPU sleeps until a key or the mouse wakes it" : EndText);
            return;
        }
        if (StoppedAtEmptyVector())
        {
            return;
        }
        Halt("step", clock ? $"Clock cycle {_cpu.Cycles}, clock level {"-0+0"[Phase]}" : batch.Done == 1 ? "One instruction" : $"{batch.Done} instructions", clock);
        React(reason);
    }

    private StopReason StepClock(bool phase)
    {
        ICircuitEngine circuit = Circuit!;
        if (!_fast.CountAddresses)
        {
            return phase ? circuit.StepPhase() : circuit.StepCycle();
        }
        circuit.Peek(_circuitState);
        _trace.Observe(_circuitState);
        StopReason reason = phase ? circuit.StepPhase() : circuit.StepCycle();
        circuit.Peek(_circuitState);
        _trace.Observe(_circuitState);
        return reason;
    }

    private StopReason StepCircuit()
    {
        ICircuitEngine circuit = Circuit!;
        // One step of a sleeping CPU is the event that wakes it. With a slow clock on the way there every idle cycle would be computed.
        circuit.SkipIdleCycles = true;
        circuit.Peek(_circuitState);
        return _trace.StepCircuit(_circuitState, () =>
        {
            StopReason stopped = circuit.StepInstruction();
            circuit.Peek(_circuitState);
            return stopped;
        });
    }

    /// <returns>Halted only when nothing but the user can wake the CPU.</returns>
    private StopReason StepFast()
    {
        if (_cpu.Halted && !_computer.InterruptPending)
        {
            // One step of a sleeping CPU is the interrupt that wakes it.
            long sleep = _computer.CyclesUntilNextEvent;
            if (sleep == long.MaxValue || _cpu.I <= 0)
            {
                return StopReason.Halted;
            }
            _fast.Run(sleep);
        }
        StopReason reason = _fast.CountAddresses ? _trace.Step() : _fast.Step();
        return reason == StopReason.Halted ? StopReason.Budget : reason;
    }

    private void StepBack(int count)
    {
        LeaveCircuit();
        int done = 0;
        while (done < count && _fast.StepBack())
        {
            done++;
        }
        if (done == 0)
        {
            Notice("info", _fast.Recording ? "There is nothing recorded before this point." : "Stepping back needs recording to be switched on first.");
        }
        Halt("step", done == 1 ? "One instruction back" : $"{done} instructions back");
    }

    private void StartGoal(StepGoal? goal)
    {
        if (goal is null)
        {
            StartBatch("instruction", 1);
            return;
        }
        LeaveCircuit();
        _goal = goal;
        _goalPid = _debug.At(_cpu.Pc)?.Pid;
        _goalThread = _goalPid is null ? null : _os.CurrentThread();
        _goalIsLost = false;
        _running = true;
        _stop = null;
        StartPacers();
        ResetMeasurement();
        // A frame that says "running" for a moment would only flicker, so the first slice runs before anything is sent.
    }

    private void RunTo(int address)
    {
        if (!_powered)
        {
            Notice("info", "The machine is switched off.");
            return;
        }
        LeaveCircuit();
        RemoveRunTo();
        _goal = null;
        _runTo = _fast.Breakpoints.AddCode(address);
        Run();
    }

    private void SetPower(bool on)
    {
        if (on == _powered)
        {
            return;
        }
        if (!on)
        {
            PowerOff("Switched off");
        }
        else if (IsBare)
        {
            StartBare();
        }
        else if (_computer.Disk.Store is null)
        {
            Notice("error", _stop?.Text ?? "There is no system to start.");
        }
        else
        {
            PowerOn();
        }
    }

    private void SetClock(double hz)
    {
        _clockHz = double.IsFinite(hz) ? Math.Clamp(hz, 0, HighestHz) : NominalHz;
        _computer.System.ClockKilohertz = (int)((_clockHz < LowestToldHz ? NominalHz : _clockHz) / 1000);
        StartPacers();
        ResetMeasurement();
        _statusVersion++;
    }

    private void SetMode(string mode)
    {
        if (mode is not ("auto" or "fast" or "gates" or "transistors"))
        {
            Notice("warning", $"Unknown engine '{mode}'.");
            return;
        }
        if (Circuit is null && mode is "gates" or "transistors")
        {
            Notice("info", "The circuits of the computer are not available, so programs keep running on the fast engine.");
        }
        LeaveCircuit();
        _mode = mode;
        ResetMeasurement();
        SyncPausedCircuit();
        StateChanged();
    }

    private void Key(ClientSession client, ClientMessage m)
    {
        if (!_powered || m.Code is < 0 or > 121)
        {
            return;
        }
        if (m.Down)
        {
            client.KeysDown.Add(m.Code);
        }
        else
        {
            client.KeysDown.Remove(m.Code);
        }
        int character = m.Char is > 0 and <= T3.TryteMax ? m.Char : 0;
        if (m.Down)
        {
            _computer.Keyboard.Press(m.Code, character, m.Shift, m.Ctrl, m.Alt);
        }
        else
        {
            _computer.Keyboard.Release(m.Code, character, m.Shift, m.Ctrl, m.Alt);
        }
        ExpectChange();
    }

    /// <summary>The browser is gone and cannot say any more that its keys came up.</summary>
    private void ReleaseKeys(ClientSession client)
    {
        foreach (int code in _powered ? client.KeysDown : [])
        {
            _computer.Keyboard.Release(code);
        }
        client.KeysDown.Clear();
    }

    /// <summary>
    /// Moves the switches outside, at the header J10. That works without power too: the switches are not part of the machine.
    /// What is not named stays as it is.
    /// </summary>
    private void SetPins(ClientSession client, int?[] levels, int first, bool held)
    {
        for (int i = 0; first >= 0 && first < PinHeader.Contacts && i < Math.Min(levels.Length, PinHeader.Contacts - first); i++)
        {
            _computer.Header[first + i] = levels[i] is int level ? Math.Clamp(level, -1, 1) : null;
            foreach (ClientSession other in _clients)
            {
                other.PinsHeld.Remove(first + i);
            }
            if (held && levels[i] is not null)
            {
                client.PinsHeld.Add(first + i);
            }
            else
            {
                client.PinsHeld.Remove(first + i);
            }
        }
        // While the machine stands still nothing else would let the circuit look at its wires again.
        Circuit?.SeeOutside();
        _stateVersion++;
        ExpectChange();
    }

    /// <summary>The next frame comes early, so that a key shows its effect at once and not only when the next frame is due.</summary>
    private void ExpectChange()
    {
        double soon = Now + ReactionSeconds;
        foreach (ClientSession client in _clients)
        {
            client.NextFrameAt = Math.Min(client.NextFrameAt, Math.Max(soon, client.LastFrameAt + (1 / MaxFps)));
        }
    }

    private void Type(string text)
    {
        if (!_powered)
        {
            return;
        }
        foreach (char c in text.ReplaceLineEndings("\n"))
        {
            if (_typed.Count >= MaxTyped)
            {
                Notice("warning", "That is too much text to type at once. The rest was left out.");
                return;
            }
            _typed.Enqueue(c);
        }
        ExpectChange();
    }

    /// <summary>Changes from the debugger go into the CpuState, so a circuit has to give it back first.</summary>
    private void ChangeState(Action change)
    {
        LeaveCircuit();
        change();
        SyncPausedCircuit();
        StateChanged();
    }

    private void SetRegister(string name, int value)
    {
        value = T3.Wrap18(value);
        string upper = name.ToUpperInvariant();
        int index = Array.IndexOf(RegisterNames, upper);
        if (index >= 0)
        {
            _cpu.Registers[index] = value;
            return;
        }
        switch (upper)
        {
            case "PC": _cpu.Pc = value; _cpu.Halted = false; break;
            case "S": _cpu.S = Math.Sign(value); break;
            case "C.": case "CARRY": _cpu.C = Math.Sign(value); break;
            case "I": _cpu.I = Math.Sign(value); break;
            case "MODE": _cpu.Mode = Math.Sign(value); break;
            case "EPC": _cpu.Epc = value; break;
            case "EFL": _cpu.Efl = value; break;
            case "IVEC": _cpu.Ivec = value; break;
            case "CFG": _cpu.Cfg = T3.Mask(value, Computer.AllOfCfg); break;
            case "CAUSE": _cpu.Cause = value; break;
            case "SCR0": _cpu.Scratch0 = value; break;
            case "SCR1": _cpu.Scratch1 = value; break;
            default: Notice("warning", $"There is no register '{name}' that can be changed."); break;
        }
    }

    private void SetMemory(int address, int[] values)
    {
        for (int i = 0; i < Math.Min(values.Length, MaxWindowTrytes); i++)
        {
            _computer.Memory.WriteTryte(T3.Wrap18((long)address + i), T3.Wrap9(values[i]));
        }
    }

    /// <summary>In the order of CpuState.Registers.</summary>
    private static readonly string[] RegisterNames = Enumerable.Range(-4, 9).Select((int r) => ((Reg)r).ToString()).ToArray();
}
