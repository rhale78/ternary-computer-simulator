using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Machine;

namespace TernarySim.Hardware;

/// <summary>For somebody who goes through a program and looks at the circuits: one instruction at a time, and all levels at the same moment.</summary>
/// <remarks>
/// In full flight five instructions share the processor, and the one that the registers wait for is not the one in the ALU. A machine that stands still
/// after an instruction step therefore brings the next instruction as far as Execute, alone, by means of the STOP pin, as a hardware debugger would.
/// Nothing has taken effect then, so <see cref="Rewind"/> can still take all of it back, even the time.
/// </remarks>
public sealed partial class GateEngine
{
    // 2026-12-26: two rounds of bursts with the slowest memory fit in: one of U12, one of U16 and one of U19 each time.
    private const int ApproachLimit = 2500;
    private static readonly BreakpointSet NoRules = new BreakpointSet();

    /// <param name="TimerLeft">Cycles until the timer pulses, or long.MaxValue.</param>
    /// <param name="IsQuiet">Neither disk nor serial port were at work.</param>
    /// <param name="Causes">What the cycles until then were spent on.</param>
    /// <param name="Clock">What U23 held.</param>
    /// <param name="Sound">The voices of U14, whose envelopes run by themselves.</param>
    private readonly record struct Mark(long Cycles, long Instructions, long Interrupts, long TimerLeft, bool IsQuiet, long[] Causes, (ClockDevice.Noted Registers, int Left) Clock, SoundState Sound);

    /// <summary>Instructions are fetched only while the pipeline is empty.</summary>
    private bool _oneAtATime;
    private Mark _lookingSince;

    /// <summary>At most one instruction is under way, and none can have been fetched behind it.</summary>
    public bool IsSingle => !IsLive || _probe.IsPipelineEmpty() || (Phase == 0 && _isHeld && _probe.InstructionsUnderWay() == 1);

    /// <summary>Fetch lets no further instruction in until the pipeline is empty.</summary>
    public bool IsHeld => IsLive && _isHeld;

    /// <summary>
    /// Brings the next instruction to Execute and lets no other one follow. If an interrupt takes its place, the interrupt gets there. Does nothing when
    /// instructions are under way or the processor sleeps.
    /// </summary>
    public void Approach()
    {
        DropReplaced();
        if (!IsLive)
        {
            Load();
        }
        if (Phase != 0 || !_probe.IsPipelineEmpty())
        {
            return;
        }
        _lookingSince = TakeMark();
        BreakpointSet rules = Breakpoints;
        // Nothing takes effect on the way to Execute, so no rule can apply yet.
        Breakpoints = NoRules;
        _oneAtATime = true;
        try
        {
            StopReason reason = StopReason.Budget;
            for (int i = 0; i < ApproachLimit && reason == StopReason.Budget && !_probe.IsAsleep && !_probe.IsExecuteBusy; i++)
            {
                reason = StepCycle();
            }
        }
        finally
        {
            Breakpoints = rules;
            _oneAtATime = false;
        }
    }

    /// <summary>
    /// Runs exactly one instruction to its end, or enters one interrupt, with nothing else in the pipeline. Younger instructions that were already under way
    /// are forgotten. Returns Halted when the processor sleeps and no device on the board will wake it.
    /// </summary>
    public StopReason StepAlone()
    {
        DropReplaced();
        long instructions = _cpu.Instructions;
        if (!IsSingle)
        {
            Rewind();
            // The user has seen the machine stand here.
            Breakpoints.NoteStop(_computer);
            if (_cpu.Instructions != instructions)
            {
                // Memory had noticed the instruction already, so taking the state out has ended it.
                return StopReason.Budget;
            }
        }
        if (!IsLive)
        {
            Load();
        }
        long interrupts = Interrupts;
        _oneAtATime = true;
        try
        {
            for (int i = 0; i < ApproachLimit && !(_probe.IsAsleep && !_probe.HasInterrupt); i++)
            {
                StopReason reason = StepCycle();
                if (reason != StopReason.Budget || _cpu.Instructions != instructions || Interrupts != interrupts)
                {
                    return reason;
                }
            }
            // It sleeps, or waits very long.
            return StepInstruction();
        }
        finally
        {
            _oneAtATime = false;
        }
    }

    /// <summary>
    /// The state that the instruction in Execute works with: what older ones have still to write is already in it, and PC is its address.
    /// False, and <paramref name="target"/> as from <see cref="ObserveOldest"/>, when Execute is empty or an interrupt has taken the place of the instruction.
    /// </summary>
    public bool ObserveExecute(CpuState target)
    {
        return ObserveStage(target, 2) && !_probe.IsInterruptInExecute;
    }

    /// <summary>The same for the instruction in Memory: the state it worked with when it was in Execute.</summary>
    public bool ObserveMemory(CpuState target)
    {
        return ObserveStage(target, 1);
    }

    /// <param name="stage">0 Writeback, 1 Memory, 2 Execute.</param>
    private bool ObserveStage(CpuState target, int stage)
    {
        ObserveOldest(target);
        Tail tail = _tail ??= new Tail(_simulator);
        if (!IsLive || tail.Oldest(stage) != stage)
        {
            return false;
        }
        long instructions = target.Instructions;
        T18.Store(_simulator, Board.CpuPath, target, _guard);
        for (int older = 0; older < stage; older++)
        {
            instructions += tail.Finish(older, target.Registers) ? 1 : 0;
        }
        GoBefore(target, stage);
        target.Instructions = instructions;
        return true;
    }

    private Mark TakeMark()
    {
        bool quiet = !Array.Exists(_chips, (IDeviceTransfer chip) => chip != _system && chip.IsBusy);
        long[] causes = Enum.GetValues<CycleCause>().Select((CycleCause cause) => Causes[cause]).ToArray();
        _clock.Store();
        return new Mark(_cpu.Cycles, _cpu.Instructions, Interrupts, _probe.CyclesUntilTick(), quiet, causes, _computer.Clock.Note, _system.ReadSound());
    }

    /// <summary>To be called when the state has been taken out: looking at an instruction that has not taken effect costs no time either.</summary>
    private void TakeBackTime()
    {
        long passed = _cpu.Cycles - _lookingSince.Cycles;
        bool untouched = _lookingSince.IsQuiet && _cpu.Instructions == _lookingSince.Instructions && Interrupts == _lookingSince.Interrupts;
        // The latch of an alarm that has gone off in between would stay.
        untouched &= _computer.Clock.State.Rang == _lookingSince.Clock.Registers.State.Rang;
        if (!untouched || passed <= 0 || passed >= _lookingSince.TimerLeft)
        {
            return;
        }
        _cpu.Cycles = _lookingSince.Cycles;
        Causes.GoBack(_lookingSince.Causes);
        bool wantsSync = _computer.Clock.IsSyncWanted;
        _computer.Clock.GoBack(_lookingSince.Clock.Registers, _lookingSince.Clock.Left);
        _computer.Sound.State = _lookingSince.Sound;
        if (wantsSync)
        {
            // Somebody has asked for it in the meantime.
            _computer.Clock.SyncNow();
        }
        if (_lookingSince.TimerLeft != long.MaxValue)
        {
            InterruptTransfer.Restore(_computer.Timer, (int)_lookingSince.TimerLeft, _computer.Timer.Reload, true);
        }
    }
}
