using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Hardware.Cpu;
using TernarySim.Machine;

namespace TernarySim.Hardware;

/// <summary>Moves the machine state into the circuit and back, and stops the pipeline cleanly where a breakpoint asks for it.</summary>
public sealed partial class GateEngine
{
    /// <summary>More than the longest instructions in all five stages with the slowest memory can take, and a burst of each chip that can have the bus with them: U12 and U16 at most 244 cycles, U19 541.</summary>
    private const int DrainLimit = 2000;

    private const int NoAddress = int.MinValue;

    private readonly CacheSram[] _instructionBanks = new CacheSram[3];
    private readonly CacheSram[] _dataBanks = new CacheSram[3];

    /// <summary>The tags once more for the bus listener: those of the instruction cache, then those of the data cache.</summary>
    private readonly CacheTagCopy[] _tagCopies = new CacheTagCopy[6];

    /// <summary>The cells of the large page guard, or null when this processor has the usual one.</summary>
    private readonly GuardSram[]? _guard;
    private readonly List<PortBehavior> _portChips = new List<PortBehavior>();
    private SystemOutsideBehavior? _outside;
    private TimeReceiverBehavior? _receiver;
    private KeysAndMouseBehavior? _desk;
    private PictureCountBehavior? _frames;
    private int _epoch = -1;
    private int _flushes;
    private long _header;
    private int _waits = -1;
    private int _switches = int.MinValue;
    private bool _hasMath;
    private int _idleCycles;
    private bool _isLive;
    private bool _isHeld;
    private int _resumedAt = NoAddress;
    private BusAccess? _access;

    /// <summary>Banks -, 0 and + of the instruction cache.</summary>
    public IReadOnlyList<CacheSram> InstructionCache => _instructionBanks;

    /// <summary>Banks -, 0 and + of the data cache.</summary>
    public IReadOnlyList<CacheSram> DataCache => _dataBanks;

    /// <summary>
    /// Puts the state of the computer into the circuit, with an empty pipeline. Branch history and cache tags survive from the last
    /// <see cref="Store"/>; the cached trytes are read from memory again, because another engine may have written there.
    /// Called on a live engine, it drops whatever the circuit was doing.
    /// </summary>
    /// <exception cref="InvalidOperationException">The board was built with other caches than the computer reckons with.</exception>
    public void Load()
    {
        CheckCaches();
        _computer.Network.EndReplay();
        bool replaced = _epoch != _computer.Epoch;
        if (_isLive && !replaced)
        {
            DropUnfinishedWork();
        }
        if (_isLive || replaced || _abandoned || !_probe.IsEmpty)
        {
            // Not by finishing the clock cycle: its end could still write into memory.
            if (replaced)
            {
                _simulator.PowerOn();
            }
            else
            {
                SweepOut();
            }
            Phase = 0;
            _simulator.WriteRegister("u2/reset/first", -1);
            _simulator.WriteRegister("u2/reset/second", -1);
        }
        for (int bank = 0; bank < 3; bank++)
        {
            RefreshCache(_instructionBanks[bank], bank - 1, replaced || _flushes != _computer.CacheFlushes);
            RefreshCache(_dataBanks[bank], bank - 1, replaced || _flushes != _computer.CacheFlushes);
        }
        CopyTags();
        foreach (PortBehavior chip in _portChips)
        {
            chip.Forget();
        }
        SetSwitches();
        _simulator.Set("CLK", -1);
        _simulator.Set("RST", -1);
        T18.Load(_simulator, Board.CpuPath, _cpu, _guard);
        _probe.LoadDevices(_computer);
        foreach (IDeviceTransfer chip in _chips)
        {
            chip.Load();
        }
        LoadClock();
        _desk!.Forget();
        _outside!.Forget();
        _video?.Load();
        _host.Load();
        InterruptTransfer.Withdraw(_computer.Interrupts, InterruptController.HostLine);
        Hold(false);
        Causes.Restart();
        BeginCauses();
        _epoch = _computer.Epoch;
        _idleCycles = 0;
        _access = null;
        _resumedAt = Breakpoints.StandsAtStop(_computer) ? _cpu.Pc : NoAddress;
        ForgetPast();
        _abandoned = false;
        _isLive = true;
        _lookingSince = TakeMark();
    }

    /// <summary>
    /// Lets the instructions in the pipeline finish, fetches no new ones, and copies registers, timer and interrupt controller back
    /// into the computer. False if the pipeline would not empty, which would be a fault in the circuit; the engine then stays live.
    /// For a machine that stands still in front of somebody, use <see cref="Rewind"/>.
    /// </summary>
    public bool Store()
    {
        StopOnLeaving = StopReason.Budget;
        if (!IsLive)
        {
            // Also after a reset or a snapshot: what the computer holds is then newer than the circuit.
            return true;
        }
        FinishCycle();
        if (!Drain())
        {
            return false;
        }
        T18.Store(_simulator, Board.CpuPath, _cpu, _guard);
        StoreDevices();
        StopOnLeaving = JudgeAccess();
        _isLive = false;
        return true;
    }

    /// <summary>Brings back what only the chips on the board know: serial port, network, counters, pins, block mover, disk controller, clock, host bridge, timer and interrupt controller.</summary>
    private void StoreDevices()
    {
        // First the levels: a line whose device still holds it stays latched.
        foreach (IDeviceTransfer chip in _chips)
        {
            chip.Store();
        }
        _clock.Store();
        _probe.StoreDevices(_computer);
        _host.Store();
        _flushes = _computer.CacheFlushes;
    }

    /// <summary>Presses the reset button: the computer is reset, and the circuit goes through its own reset sequence.</summary>
    /// <remarks>The few cycles in which the reset line is active are not counted.</remarks>
    public void Reset()
    {
        CheckCaches();
        FinishCycle();
        if (IsLive)
        {
            // The clock has a battery: a reset leaves it alone.
            _clock.Store();
        }
        _computer.Reset();
        _simulator.PowerOn();
        foreach (PortBehavior chip in _portChips)
        {
            chip.Forget();
        }
        SetSwitches();
        _simulator.Set("CLK", -1);
        Hold(false);
        _simulator.Set("RST", 1);
        _simulator.Step();
        _simulator.Set("RST", -1);
        _simulator.Settle();
        for (int i = 0; i < 10 && _probe.IsResetting; i++)
        {
            _simulator.Step();
        }
        // Those steps have not been counted, so the beam on the monitor wires is still in the very first cycle.
        foreach (PortBehavior chip in _portChips)
        {
            chip.Forget();
        }
        LoadClock();
        // The mouse lies where it is, and the registers for its place have no reset.
        _keyboard.Load();
        _mouse.Load();
        _desk!.Forget();
        _outside!.Forget();
        _video?.Load();
        _simulator.Settle();
        _epoch = _computer.Epoch;
        _flushes = _computer.CacheFlushes;
        _idleCycles = 0;
        _access = null;
        _resumedAt = NoAddress;
        Causes.Restart();
        BeginCauses();
        ForgetPast();
        _abandoned = false;
        _isLive = true;
        _lookingSince = TakeMark();
    }

    private void LoadClock()
    {
        _clock.Load();
        _receiver!.Forget();
    }

    private void Hold(bool on)
    {
        _isHeld = on;
        _simulator.Set("STOP", on ? 1 : -1);
        _simulator.Settle();
    }

    /// <summary>Stops fetching and waits until the pipeline is empty.</summary>
    private bool Drain()
    {
        Hold(true);
        for (int i = 0; !_probe.IsEmpty; i++)
        {
            if (i == DrainLimit)
            {
                return false;
            }
            Tick();
        }
        return true;
    }

    /// <summary>
    /// Lets the circuit settle again when somebody has moved a switch of the board or on the header J10. A step does it by itself; call this so that
    /// the wires of a machine that stands still show the new level at once.
    /// </summary>
    public void SeeOutside()
    {
        if (IsLive && (_waits != _computer.WaitStates || _switches != _computer.Switches || _hasMath != _computer.HasMathChip || _header != _computer.Header.Version))
        {
            SetSwitches();
        }
        else if (IsLive && _desk!.IsLate)
        {
            // Somebody has pressed a key or moved the mouse.
            _simulator.Settle();
        }
    }

    private void SetSwitches()
    {
        _header = _computer.Header.Version;
        _waits = _computer.WaitStates;
        _switches = _computer.Switches;
        _hasMath = _computer.HasMathChip;
        _simulator.Set("WAITS", Math.Min(_waits, MemoryController.MaxWaitStates) - 4);
        _simulator.Set("MATH", _hasMath ? 1 : -1);
        _simulator.Set("CFG", T3.Mask(_switches, Computer.AllFeatures));
        _simulator.Settle();
    }

    /// <summary>Two engines that take turns must have the same caches and the same page guard, or the cycles would depend on who ran.</summary>
    private void CheckCaches()
    {
        if (_computer.LargeCache != _hasLargeCache)
        {
            throw new InvalidOperationException($"The board has the {(_hasLargeCache ? "large" : "small")} caches, the computer reckons with the other ones.");
        }
        if (_computer.LargeGuard != _guard is not null)
        {
            throw new InvalidOperationException($"The board has the {(_guard is null ? "usual" : "large")} page guard, the computer reckons with the other one.");
        }
    }

    /// <summary>After the caches were changed without the circuit.</summary>
    private void CopyTags()
    {
        for (int bank = 0; bank < 3; bank++)
        {
            _tagCopies[bank].CopyFrom(_instructionBanks[bank]);
            _tagCopies[bank + 3].CopyFrom(_dataBanks[bank]);
        }
    }

    private void RefreshCache(CacheSram cache, int bank, bool clear)
    {
        if (clear)
        {
            cache.Clear();
            return;
        }
        int entries = cache.Data.Length;
        cache.Refresh((int row, int tag) => _computer.Memory.ReadTryte((3 * (row + (entries * tag))) + bank));
    }

    /// <summary>
    /// The PC runs ahead of the program, so a match may be a wrong guess. The pipeline is emptied, and only if the PC still
    /// stands there is the instruction really the next one. Otherwise the place where the program went instead is looked at in the same way.
    /// </summary>
    private StopReason CheckCode()
    {
        bool drained = false;
        while (true)
        {
            int pc = _probe.FetchAddress();
            if (pc != _resumedAt)
            {
                _resumedAt = NoAddress;
            }
            if (pc == _resumedAt || _probe.IsAsleep || !Breakpoints.WatchesCode(pc))
            {
                break;
            }
            drained = true;
            bool isEmpty = Drain();
            if (_access is not null)
            {
                StopReason watched = CheckAccess();
                if (watched != StopReason.Budget)
                {
                    return watched;
                }
            }
            if (!isEmpty)
            {
                break;
            }
            if (_probe.FetchAddress() != pc || _probe.IsAsleep)
            {
                continue;
            }
            T18.Store(_simulator, Board.CpuPath, _cpu, _guard);
            // A missing page means that the kernel comes next and not this instruction. The rule asks again when it comes back.
            Breakpoint? hit = Map.CanFetch(_cpu, _computer.Memory) ? Breakpoints.HitCode(pc, _computer) : null;
            _resumedAt = pc;
            if (hit is not null)
            {
                Breakpoints.LastHit = hit;
                Breakpoints.NoteStop(_computer);
                return StopReason.Breakpoint;
            }
        }
        if (drained)
        {
            Hold(false);
        }
        return StopReason.Budget;
    }

    /// <summary>Remembers a memory or port access that ends with this clock cycle and touches a watched place.</summary>
    private void NoteAccess()
    {
        if (!Breakpoints.WatchesAccess || !_probe.EndsAccess(out BusAccess access))
        {
            return;
        }
        BreakpointKind kind = access.IsPort ? BreakpointKind.Port : BreakpointKind.Data;
        bool inTwoPages = access.Size == 2 && access.Second != access.Address + 1;
        if (!Breakpoints.All.Any((Breakpoint b) => b.Kind == kind && b.Enabled && (b.Touches(access.Address, inTwoPages ? 1 : access.Size) || (inTwoPages && b.Touches(access.Second, 1)))))
        {
            return;
        }
        if (!access.IsPort && (access.Kind & DataAccess.Write) != 0)
        {
            // In two pages the first tryte has been written some cycles ago.
            bool first = _computer.Memory.Keeps(access.Address) && (inTwoPages ? _firstPiece.Old : _computer.Memory.ReadTryte(access.Address)) != T3.Lo(access.Value);
            bool second = access.Size == 2 && _computer.Memory.Keeps(access.Second) && _computer.Memory.ReadTryte(access.Second) != T3.Hi(access.Value);
            access = access with { ChangedAddress = first ? access.Address : access.Second, ChangedSize = (first ? 1 : 0) + (second ? 1 : 0) };
        }
        _access ??= access;
    }

    private StopReason CheckAccess()
    {
        if (_access is null || !Drain())
        {
            return StopReason.Budget;
        }
        T18.Store(_simulator, Board.CpuPath, _cpu, _guard);
        return JudgeAccess();
    }

    /// <summary>Asks the rules about the access that was noted, with the state right behind it in the computer.</summary>
    private StopReason JudgeAccess()
    {
        if (_access is not BusAccess access)
        {
            return StopReason.Budget;
        }
        _access = null;
        Breakpoint? hit = access.IsPort
            ? Breakpoints.HitPort(access.Address, access.Kind, _computer)
            : access.Size == 2 && access.Second != access.Address + 1 ? HitInTwoPages(access)
            : Breakpoints.HitData(access.Address, access.Size, access.Kind, access.ChangedAddress, access.ChangedSize, _computer);
        if (hit is not null)
        {
            Breakpoints.LastHit = hit;
            return StopReason.Watchpoint;
        }
        return StopReason.Budget;
    }

    private Breakpoint? HitInTwoPages(BusAccess access)
    {
        // ChangedSize is 2 when both trytes changed, and otherwise ChangedAddress says which one.
        bool first = access.ChangedSize > 0 && access.ChangedAddress == access.Address;
        bool second = access.ChangedSize == 2 || (access.ChangedSize == 1 && !first);
        return Breakpoints.HitData(access.Address, 1, access.Kind, access.Address, first ? 1 : 0, _computer)
            ?? Breakpoints.HitData(access.Second, 1, access.Kind, access.Second, second ? 1 : 0, _computer);
    }

    private IMacroBehavior CreateMacro(InstanceNode node)
    {
        IMacroBehavior behavior = Board.CreateMacro(node, _computer);
        if (behavior is CacheSram or CacheTagCopy)
        {
            bool isCode = node.Path.Contains("/icache/", StringComparison.Ordinal);
            int bank = node.Path.Contains("bank_minus", StringComparison.Ordinal) ? 0 : node.Path.Contains("bank_zero", StringComparison.Ordinal) ? 1 : 2;
            if (behavior is CacheSram cache)
            {
                (isCode ? _instructionBanks : _dataBanks)[bank] = cache;
            }
            else
            {
                _tagCopies[isCode ? bank : bank + 3] = (CacheTagCopy)behavior;
            }
        }
        else if (behavior is GuardSram guard)
        {
            _guard![PageGuard.GroupOf(node.Path)] = guard;
        }
        else if (behavior is TimeReceiverBehavior receiver)
        {
            _receiver = receiver;
        }
        else if (behavior is SystemOutsideBehavior outside)
        {
            _outside = outside;
            outside.BeforeSound = () =>
            {
                // The wires still show the voices from before this clock edge, and the write comes after it.
                _system?.Store();
                _computer.Sound.Advance(1);
            };
        }
        else if (behavior is KeysAndMouseBehavior desk)
        {
            _desk = desk;
        }
        else if (behavior is PictureCountBehavior frames)
        {
            _frames = frames;
        }
        else if (behavior is PortBehavior chip)
        {
            _portChips.Add(chip);
        }
        return behavior;
    }
}
