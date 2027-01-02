using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Hardware.Cpu;
using TernarySim.Machine;

namespace TernarySim.Hardware;

/// <summary>Lets a second board go on from the exact moment of another machine, so that somebody can look ahead without moving that machine.</summary>
public sealed partial class GateEngine
{
    private int[]? _stateNets;

    /// <summary>The processor sleeps, and no interrupt is on its way to it.</summary>
    public bool IsIdle => IsLive && _idleCycles > 3 && !HasJustAsked;

    /// <summary>Clock cycles until the timer or one of the other chips does something that can wake a sleeping processor, or long.MaxValue. 0 while a chip moves memory.</summary>
    public long CyclesUntilEvent
    {
        get
        {
            if (MovesMemory)
            {
                return 0;
            }
            if (!_probe.InterruptsEnabled)
            {
                return long.MaxValue;
            }
            long result = _probe.CyclesUntilTick();
            foreach (IDeviceTransfer chip in _askers)
            {
                if (chip.IsBusy)
                {
                    chip.Store();
                    result = Math.Min(result, chip.CyclesUntilEvent);
                }
            }
            return result;
        }
    }

    /// <summary>
    /// Takes over the state of another board of the same design: every flip-flop, the caches, the input pins and transactions that are
    /// under way. This engine's computer must already be a copy of the other one (<see cref="Snapshot.Copy"/>). The other engine is only
    /// read, and it may compute transistors while this one computes gates. The clock of the copy stands at phase 0 of the same cycle.
    /// </summary>
    public void CopyFrom(GateEngine other)
    {
        if (!ReferenceEquals(Design, other.Design))
        {
            throw new ArgumentException("The two boards have different circuits.", nameof(other));
        }
        SetPhase(0);
        foreach (int net in _stateNets ??= FindState(Design))
        {
            int[] one = [net];
            _simulator.Write(one, other._simulator.Read(one));
        }
        foreach (PortDef port in Design.Top.Ports.Where((PortDef p) => p.Direction == PortDirection.In && p.Name != "CLK"))
        {
            ReadOnlySpan<int> nets = Design.Root.PortNets(port.Name);
            _simulator.Write(nets, other._simulator.Read(nets));
        }
        for (int bank = 0; bank < 3; bank++)
        {
            _instructionBanks[bank].CopyFrom(other._instructionBanks[bank]);
            _dataBanks[bank].CopyFrom(other._dataBanks[bank]);
        }
        CopyTags();
        for (int i = 0; i < _guard?.Length; i++)
        {
            _guard[i].CopyFrom(other._guard![i]);
        }
        for (int i = 0; i < _portChips.Count; i++)
        {
            _portChips[i].CopyFrom(other._portChips[i]);
        }
        _receiver?.CopyFrom(other._receiver!);
        _outside?.CopyFrom(other._outside!);
        _computer.Keyboard.CopyFrom(other._computer.Keyboard);
        _computer.Mouse.CopyFrom(other._computer.Mouse);
        _desk?.CopyFrom(other._desk!);
        _frames?.CopyFrom(other._frames!);
        _isLive = other.IsLive;
        // Counters of the two computers differ; what matters is whether the circuit is up to date with its own.
        _epoch = other._epoch == other._computer.Epoch ? _computer.Epoch : _computer.Epoch - 1;
        _flushes = other._flushes == other._computer.CacheFlushes ? _computer.CacheFlushes : _computer.CacheFlushes - 1;
        _waits = other._waits;
        _switches = other._switches;
        _hasMath = other._hasMath;
        _isHeld = other._isHeld;
        _idleCycles = other._idleCycles;
        _access = null;
        _resumedAt = NoAddress;
        _simulator.Settle();
    }

    /// <summary>
    /// Fills the caches and the branch history of a freshly loaded circuit with what the fast engine has in its own, so that the
    /// circuit meets the same hits, misses and guesses as the program that has been running there.
    /// </summary>
    public void WarmFrom(FastEngine engine)
    {
        CacheContents contents = engine.SaveCaches();
        Fill(_instructionBanks, contents.Instructions);
        Fill(_dataBanks, contents.Data);
        CopyTags();
        sbyte[] counters = contents.Branches;
        string[] groups = ["minus", "zero", "plus"];
        for (int i = 0; i < counters.Length; i++)
        {
            _simulator.WriteRegister($"{Board.CpuPath}/core/predictor/history/group_{groups[i / 9]}/counter{i % 9}", counters[i]);
        }
        _simulator.Settle();
    }

    private void Fill(CacheSram[] banks, IEnumerable<int> addresses)
    {
        foreach (CacheSram bank in banks)
        {
            bank.Clear();
        }
        int half = banks[0].Data.Length / 2;
        foreach (int address in addresses)
        {
            int bank = T3.GetTrit(address, 0);
            int line = T3.Shr(address, 1);
            int row = T3.Mask(line, half);
            banks[bank + 1].Put(row, (line - row) / banks[0].Data.Length, _computer.Memory.ReadTryte(address));
        }
    }

    private static int[] FindState(Design design)
    {
        List<int> nets = new List<int>();
        Stack<InstanceNode> pending = new Stack<InstanceNode>([design.Root]);
        while (pending.TryPop(out InstanceNode? node))
        {
            if (node.Cell is FlopDef)
            {
                nets.AddRange(node.PortNets("Q"));
            }
            foreach (InstanceNode child in node.Children)
            {
                pending.Push(child);
            }
        }
        return nets.ToArray();
    }
}
