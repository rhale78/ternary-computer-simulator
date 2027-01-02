using TernarySim.Core;
using TernarySim.Hardware;
using TernarySim.Machine;
using TernarySim.Server.Debug;
using TernarySim.Server.Protocol;
using TernarySim.SystemImage;
using TernarySim.SystemImage.Bare;

namespace TernarySim.Server.Machine;

/// <summary>
/// The bare machine: one program in memory that is otherwise empty, without ROM code, kernel and drive C. TernDOS waits meanwhile
/// as a saved moment, and its disk is taken out, so nothing a bare program does can reach it.
/// </summary>
public sealed partial class MachineHost
{
    /// <summary>There is no kernel that gives out numbers, but the debugger wants one for the program that runs.</summary>
    private const int BarePid = 1;

    private const string BareEnd = "The program has ended: HLT with interrupts held off, so nothing can wake the processor";

    /// <param name="Machine">Null when the machine was switched off.</param>
    private sealed record KeptSystem(
        byte[]? Machine, short[] Rom, ISectorStore? Disk, ProgramImage[] Images, CpuOptions Processor, int CurrentPid, bool Running, StopInfo? Stop, char[] Typed);

    private readonly List<Breakpoint> _trapStops = new List<Breakpoint>();
    private readonly List<Rule> _sleepingRules = new List<Rule>();
    private BareProgram? _bare;
    private BareMedia _bareMedia = BareMedia.InMemory;
    private string _barePath = "";
    private KeptSystem? _kept;

    private bool IsBare => _bare is not null;

    /// <summary>
    /// Puts a program into the empty machine and stands before its first instruction. The first time TernDOS is kept for the way back.
    /// Runs on the machine thread.
    /// </summary>
    /// <param name="program">The program.</param>
    /// <param name="path">What the debugger finds its sources by.</param>
    /// <param name="media">Where it starts from.</param>
    internal BareInfo LoadBare(BareProgram program, string path, BareMedia media)
    {
        // Whatever goes wrong here goes wrong before anything has changed.
        _kept ??= KeepSystem();
        if (_bare is null)
        {
            foreach (Rule rule in _rules.Where((Rule r) => r.Engine is { Enabled: true }))
            {
                // It means a program of TernDOS and not whatever stands at the same address now.
                rule.Engine!.Enabled = false;
                _sleepingRules.Add(rule);
            }
        }
        _bare = program;
        _barePath = path;
        _bareMedia = media;
        StartBare();
        return DescribeBare()!;
    }

    /// <summary>Back to TernDOS, exactly as it was left. Runs on the machine thread.</summary>
    internal void LeaveBare()
    {
        if (_kept is not KeptSystem kept)
        {
            return;
        }
        LeaveCircuit(true);
        ClearRunState();
        ProgramImage[] bare = _debug.Images.Where((ProgramImage i) => i.Path == _barePath).ToArray();
        ClearPrograms();
        foreach (Rule rule in _rules.Where((Rule r) => bare.Any((ProgramImage i) => BelongsTo(r, i))).ToArray())
        {
            Disarm(rule);
            _rules.Remove(rule);
        }
        foreach (Rule rule in _sleepingRules)
        {
            if (rule.Engine is not null)
            {
                rule.Engine.Enabled = rule.Definition.Enabled;
            }
        }
        _sleepingRules.Clear();
        RemoveTrapStops();
        _bare = null;
        _kept = null;
        _bareMedia = BareMedia.InMemory;
        _computer.Memory.LoadRom(kept.Rom);
        _computer.Disk.Insert(kept.Disk);
        _debug.Put(kept.Images);
        foreach (ProgramImage image in kept.Images.Where((ProgramImage i) => i.Pid is not null))
        {
            SendAll(new ProgramEvent("program", "loaded", Describe(image)), WireJson.Default.ProgramEvent, toViewers: true);
        }
        _currentPid = kept.CurrentPid;
        _powered = kept.Machine is not null;
        _running = kept.Running;
        _stop = kept.Stop;
        if (kept.Machine is null)
        {
            _computer.Reset();
        }
        else
        {
            Snapshot.Restore(_computer, kept.Machine);
            foreach (char c in kept.Typed)
            {
                _typed.Enqueue(c);
            }
        }
        CpuOptions before = _features.ToCpu();
        _features = Protocol.Features.FromCfg(_computer.Switches) with { WaitStates = _computer.WaitStates, FastAdder = kept.Processor.FastAdder, LargeCache = kept.Processor.LargeCache, LargeGuard = kept.Processor.LargeGuard, EveryGate = kept.Processor.EveryGate, MathChip = _computer.HasMathChip };
        ChangeProcessor(before);
        SendAll(new BreakpointsEvent("breakpoints", DescribeBreakpoints()), WireJson.Default.BreakpointsEvent, toViewers: true);
        StartPacers();
        ResetMeasurement();
        SyncPausedCircuit();
        StateChanged();
    }

    private KeptSystem KeepSystem()
    {
        LeaveCircuit();
        KeptSystem kept = new KeptSystem(
            _powered ? Snapshot.Save(_computer) : null, _computer.Memory.Rom.ToArray(), _computer.Disk.Store, _debug.Images.ToArray(), _features.ToCpu(), _currentPid, _running, _stop,
            _typed.ToArray());
        SyncPausedCircuit();
        return kept;
    }

    /// <summary>From the beginning: also what the reset button and the power switch do while the bare machine is on.</summary>
    private void StartBare()
    {
        BareProgram program = _bare!;
        LeaveCircuit(true);
        ClearRunState();
        ClearPrograms();
        // The names in the ROM are those of the BIOS.
        _debug.Put(_kept!.Images.Where((ProgramImage i) => i.Id == DebugInfo.RomId && _bareMedia.Rom is null));
        _computer.Memory.LoadRom(_bareMedia.Rom ?? _kept.Rom);
        _computer.Disk.Insert(_bareMedia.Disk);
        if (_bareMedia.From == BareStart.Memory)
        {
            BareMachine.Load(_computer, program);
        }
        else
        {
            BareMachine.Clear(_computer);
            _computer.Reset();
        }
        _powered = true;
        _running = false;
        _stop = new StopInfo("step", "Before the first instruction" + _bareMedia.From switch
        {
            BareStart.Disk => " of the BIOS",
            BareStart.Rom => " of the ROM",
            _ => "",
        });
        ProgramImage image = _debug.Load(BarePid, program.Base, program.Size, _barePath);
        image.Symbols = program.Symbols;
        _currentPid = BarePid;
        SendAll(new ProgramEvent("program", "loaded", Describe(image)), WireJson.Default.ProgramEvent, toViewers: true);
        MoveRules(image);
        RemoveTrapStops();
        for (int vector = 1; vector <= BareMachine.TrapVectors; vector++)
        {
            int address = -9 * vector;
            if (!image.Contains(address))
            {
                _trapStops.Add(_fast.Breakpoints.AddCode(address));
            }
        }
        SyncPausedCircuit();
        StateChanged();
    }

    /// <summary>What a reset forgets, apart from the machine itself.</summary>
    private void ClearRunState()
    {
        _onGates = false;
        _circuitSleeps = false;
        _stopDue = false;
        _goal = null;
        _batch = null;
        RemoveRunTo();
        _typed.Clear();
        _mouse.Clear();
        _fast.ClearStatistics();
        if (_fast.Recording)
        {
            _fast.Recording = false;
            _fast.Recording = true;
        }
        Circuit?.TakeCounters();
        _circuitTotals = new Counters();
        _statsBefore = new Counters();
        _circuitCycles = 0;
        _trace.Clear();
        ResetMeasurement();
    }

    private void RemoveTrapStops()
    {
        foreach (Breakpoint stop in _trapStops)
        {
            _fast.Breakpoints.Remove(stop.Id);
        }
        _trapStops.Clear();
    }

    /// <summary>
    /// The program has trapped and brought no handler. The processor stands before an empty vector and would trap there for ever.
    /// </summary>
    /// <returns>True when this was the reason to stop, and the machine has stopped.</returns>
    private bool StoppedAtEmptyVector()
    {
        if (!IsBare)
        {
            return false;
        }
        if (_onGates)
        {
            Circuit!.Peek(_circuitState);
        }
        CpuState cpu = Shown;
        if (!_trapStops.Exists((Breakpoint b) => b.Start == cpu.Pc) || _computer.Memory.ReadTryte(cpu.Pc) != 0 || cpu.Mode >= 0)
        {
            return false;
        }
        // The return address of a trap is the instruction itself, except after INT and an interrupt.
        Halt("trap", BareMachine.ExplainTrap(cpu.Cause, _debug.NameWithOffset(cpu.Epc)));
        return true;
    }

    private BareInfo? DescribeBare()
    {
        return _bare is BareProgram p ? new BareInfo(p.Name, _barePath, p.Base, p.Size, p.Start, p.Stack, _kept?.Machine is not null, _bareMedia.From) : null;
    }
}
