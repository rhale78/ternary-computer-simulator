using TernarySim.Core;

namespace TernarySim.Circuits;

/// <summary>Behaviour behind a <see cref="MacroDef"/>, such as a memory array.</summary>
public interface IMacroBehavior
{
    /// <summary>Called once. Keep the ports you need; looking them up by name is slow.</summary>
    void Bind(MacroPins pins);

    /// <summary>Recomputes outputs from inputs. Runs whenever the circuit settles and must not change stored state.</summary>
    void Evaluate();

    /// <summary>The clock is about to rise. Inputs still show the values from before the edge.</summary>
    void ClockEdge();
}

public sealed class MacroPins
{
    private readonly Dictionary<string, MacroPort> _ports;

    internal MacroPins(InstanceNode node, Dictionary<string, MacroPort> ports)
    {
        Node = node;
        _ports = ports;
    }

    /// <summary>Where the macro sits in the design.</summary>
    public InstanceNode Node { get; }

    public MacroPort this[string name] => _ports.TryGetValue(name, out MacroPort? port)
        ? port
        : throw new ArgumentException($"{Node.Cell.Name} has no port called {name}.");
}

/// <summary>One port of a macro, read and driven as numbers.</summary>
public sealed class MacroPort
{
    private readonly byte[] _levels;
    private readonly int[] _read;
    private readonly int[] _drive;
    private readonly int _enable;

    internal MacroPort(byte[] levels, Design.MacroPortNets nets)
    {
        _levels = levels;
        _read = nets.ReadNets;
        _drive = nets.DriveNets;
        _enable = nets.EnableNet;
    }

    public int Width => _read.Length;

    /// <summary>The whole port as a number. For ports up to 18 trits.</summary>
    public int Read()
    {
        return Read(0, _read.Length);
    }

    public int Read(int offset, int width)
    {
        int value = 0;
        for (int i = offset + width - 1; i >= offset; i--)
        {
            value = (value * 3) + _levels[_read[i]] - 1;
        }
        return value;
    }

    /// <summary>The number of the lowest wire that is +, for groups of wires of which exactly one is. The middle one if none is.</summary>
    public int FirstPlus()
    {
        for (int i = 0; i < _read.Length; i++)
        {
            if (_levels[_read[i]] == Level.Plus)
            {
                return i;
            }
        }
        return _read.Length / 2;
    }

    public void Drive(int value)
    {
        Drive(0, _drive.Length, value);
        if (_enable >= 0)
        {
            _levels[_enable] = Level.Plus;
        }
    }

    /// <summary>Sets some trits of the port. Tri-state ports also need <see cref="Enable"/>.</summary>
    public void Drive(int offset, int width, int value)
    {
        T3.ToPlanes(value, out uint plus, out uint minus);
        for (int i = 0; i < width; i++)
        {
            _levels[_drive[offset + i]] = (byte)(1 + (int)((plus >> i) & 1) - (int)((minus >> i) & 1));
        }
    }

    /// <summary>Starts driving a tri-state port.</summary>
    public void Enable()
    {
        _levels[_enable] = Level.Plus;
    }

    /// <summary>Lets go of a tri-state port.</summary>
    public void Release()
    {
        _levels[_enable] = Level.Minus;
    }
}

/// <summary>
/// Runs an expanded design one clock cycle at a time. Every gate is looked up in the truth table of its cell, in an
/// order where all of its inputs are already known, so one pass settles the whole circuit.
/// </summary>
public sealed partial class CircuitSimulator : ICircuitSimulator
{
    private readonly byte[] _levels;
    private readonly byte[] _busState;
    private readonly Segment[] _segments;
    private readonly Stretch[] _stretches;
    private readonly int[] _wires;
    private readonly FlopGroup[] _flopGroups;
    private readonly int[] _flopWires;
    private readonly bool[] _groupChanges;
    private readonly byte[] _nextFlops;
    private readonly IMacroBehavior[] _macros;

    // The wires that lead into the areas, and what was on them when the area was computed last.
    private readonly int[] _checks;
    private readonly byte[] _seen;

    /// <summary>Something in the area has changed since. Area 0 is always computed.</summary>
    private readonly bool[] _isAwake;
    private bool _dirty = true;

    /// <summary>Somebody has written wires from outside: nothing may be left out.</summary>
    private bool _allDirty = true;

    /// <param name="design">The circuit.</param>
    /// <param name="behaviors">Supplies the behaviour of each macro. Needed only if the design has macros.</param>
    /// <param name="restful">Parts of the top module that often have nothing to do. They are computed only when something in them changes.</param>
    public CircuitSimulator(Design design, Func<InstanceNode, IMacroBehavior>? behaviors = null, IReadOnlyCollection<string>? restful = null)
    {
        Design = design;
        _levels = new byte[design.NetCount];
        _busState = new byte[design.NetCount];
        _nextFlops = new byte[design.FlopCount];
        Plan plan = PlanGates(design, restful ?? []);
        (_segments, _stretches, _wires, _checks) = (plan.Segments, plan.Stretches, plan.Wires, plan.Checks);
        _seen = new byte[_checks.Length];
        _isAwake = new bool[plan.Areas];
        (_flopGroups, _flopWires) = PlanFlops(design, plan.AreaOf);
        _groupChanges = new bool[_flopGroups.Length];
        Array.Fill(_levels, Level.Zero);
        _levels[0] = Level.Minus;
        _levels[1] = Level.Zero;
        _levels[2] = Level.Plus;
        foreach (PortDef port in design.Top.Ports.Where((PortDef p) => p.Direction == PortDirection.In && p.Binary))
        {
            Write(design.Root.PortNets(port.Name), -1);
        }
        _macros = new IMacroBehavior[design.Macros.Length];
        for (int i = 0; i < _macros.Length; i++)
        {
            Design.MacroSlot slot = design.Macros[i];
            if (behaviors is null)
            {
                throw new InvalidOperationException($"{slot.Node.Path} is a macro, so the simulator needs its behaviour.");
            }
            _macros[i] = behaviors(slot.Node);
            _macros[i].Bind(new MacroPins(slot.Node, slot.Ports.ToDictionary(
                (KeyValuePair<string, Design.MacroPortNets> p) => p.Key,
                (KeyValuePair<string, Design.MacroPortNets> p) => new MacroPort(_levels, p.Value))));
        }
        PowerOn();
    }

    public Design Design { get; }

    /// <summary>Clock cycles since power on.</summary>
    public long Cycle { get; private set; }

    /// <summary>True if any bus had two drivers fighting when the circuit last settled.</summary>
    public bool HasConflict { get; private set; }

    /// <summary>Puts every flip-flop at its reset value, or 0 when it has none.</summary>
    public void PowerOn()
    {
        int[] flops = Design.FlopWires;
        for (int i = 0; i < flops.Length; i += 5)
        {
            _levels[flops[i + 4]] = (byte)flops[i + 3];
        }
        Cycle = 0;
        _dirty = true;
        _allDirty = true;
    }

    /// <summary>Sets a top-level input.</summary>
    public void Set(string port, int value)
    {
        Write(Design.Root.PortNets(port), value);
    }

    /// <summary>Reads a top-level port of up to 18 trits.</summary>
    public int Get(string port)
    {
        return Read(Design.Root.PortNets(port));
    }

    /// <summary>Level codes of a top-level port, showing floating and conflicting trits.</summary>
    public byte[] Levels(string port)
    {
        ReadOnlySpan<int> nets = Design.Root.PortNets(port);
        byte[] result = new byte[nets.Length];
        CopyLevels(nets, result);
        return result;
    }

    /// <summary>Level code of one global net.</summary>
    public byte LevelOf(int net)
    {
        return _busState[net] != 0 ? _busState[net] : _levels[net];
    }

    public void CopyLevels(ReadOnlySpan<int> nets, Span<byte> destination)
    {
        for (int i = 0; i < nets.Length; i++)
        {
            destination[i] = LevelOf(nets[i]);
        }
    }

    public int Read(ReadOnlySpan<int> nets)
    {
        int value = 0;
        for (int i = nets.Length - 1; i >= 0; i--)
        {
            value = (value * 3) + _levels[nets[i]] - 1;
        }
        return value;
    }

    /// <summary>Overwrites nets that hold state or come from outside. Call <see cref="Settle"/> afterwards.</summary>
    public void Write(ReadOnlySpan<int> nets, int value)
    {
        T3.ToPlanes(value, out uint plus, out uint minus);
        for (int i = 0; i < nets.Length; i++)
        {
            _levels[nets[i]] = (byte)(1 + (int)((plus >> i) & 1) - (int)((minus >> i) & 1));
        }
        _dirty = true;
        _allDirty = true;
    }

    /// <summary>Reads a register by path.</summary>
    public int ReadRegister(string path)
    {
        return Read(Design.Find(path).PortNets("Q"));
    }

    /// <summary>Loads a register by path, for example when the fast engine hands over to this one.</summary>
    public void WriteRegister(string path, int value)
    {
        Write(Design.Find(path).PortNets("Q"), value);
    }

    /// <summary>One full clock cycle: settle, rise, settle.</summary>
    public void Step()
    {
        if (_dirty)
        {
            Settle();
        }
        ClockEdge();
        Settle();
    }

    /// <summary>Lets all combinational logic reach its final value.</summary>
    public unsafe void Settle()
    {
        HasConflict = false;
        fixed (byte* levels = _levels)
        fixed (byte* tables = Design.Tables)
        fixed (int* wires = _wires)
        {
            foreach (Segment segment in _segments)
            {
                if (segment.Area > 0 && !Wakes(segment, levels))
                {
                    continue;
                }
                foreach (Stretch stretch in _stretches.AsSpan(segment.Start, segment.Count))
                {
                    int* w = wires + stretch.Start;
                    switch (stretch.Kind)
                    {
                        // One loop per number of inputs: most gates have one or two, and need only half of the work.
                        case StretchKind.OneInput:
                            for (int* end = w + (3L * stretch.Count); w < end; w += 3)
                            {
                                levels[w[2]] = tables[w[1] + levels[w[0]]];
                            }
                            break;
                        case StretchKind.TwoInputs:
                            for (int* end = w + (4L * stretch.Count); w < end; w += 4)
                            {
                                levels[w[3]] = tables[w[2] + levels[w[0]] + (3 * levels[w[1]])];
                            }
                            break;
                        case StretchKind.ThreeInputs:
                            for (int* end = w + (5L * stretch.Count); w < end; w += 5)
                            {
                                levels[w[4]] = tables[w[3] + levels[w[0]] + (3 * levels[w[1]]) + (9 * levels[w[2]])];
                            }
                            break;
                        case StretchKind.FourInputs:
                            for (int* end = w + (6L * stretch.Count); w < end; w += 6)
                            {
                                levels[w[5]] = tables[w[4] + levels[w[0]] + (3 * levels[w[1]]) + (9 * levels[w[2]]) + (27 * levels[w[3]])];
                            }
                            break;
                        case StretchKind.Resolvers:
                            for (int i = stretch.Start; i < stretch.Start + stretch.Count; i++)
                            {
                                Resolve(Design.Resolvers[i]);
                            }
                            break;
                        default:
                            _macros[stretch.Start].Evaluate();
                            break;
                    }
                }
            }
        }
        Array.Clear(_isAwake);
        _allDirty = false;
        _dirty = false;
    }

    /// <summary>The clock rises: registers and macros take their inputs. Outputs follow at the next <see cref="Settle"/>.</summary>
    public unsafe void ClockEdge()
    {
        fixed (byte* levels = _levels)
        fixed (byte* next = _nextFlops)
        fixed (int* wires = _flopWires)
        {
            FlopGroup[] groups = _flopGroups;
            for (int g = 0; g < groups.Length; g++)
            {
                FlopGroup group = groups[g];
                bool resets = group.Reset >= 0 && levels[group.Reset] == Level.Plus;
                _groupChanges[g] = resets || group.Enable < 0 || levels[group.Enable] == Level.Plus;
                if (_groupChanges[g])
                {
                    int* source = wires + (3L * group.Start) + (resets ? 1 : 0);
                    for (int i = group.Start; i < group.Start + group.Count; i++, source += 3)
                    {
                        next[i] = levels[*source];
                    }
                }
            }
            foreach (IMacroBehavior macro in _macros)
            {
                macro.ClockEdge();
            }
            // Only now may outputs change: a flip-flop can be the input of another one.
            for (int g = 0; g < groups.Length; g++)
            {
                if (_groupChanges[g])
                {
                    FlopGroup group = groups[g];
                    int* output = wires + (3L * group.Start) + 2;
                    int changes = 0;
                    for (int i = group.Start; i < group.Start + group.Count; i++, output += 3)
                    {
                        changes |= levels[*output] ^ next[i];
                        levels[*output] = next[i];
                    }
                    _isAwake[group.Area] |= changes != 0;
                }
            }
        }
        Cycle++;
        _dirty = true;
    }

    /// <summary>Whether an area has to be computed, from this segment on. The segments before it have the right values either way.</summary>
    private unsafe bool Wakes(in Segment segment, byte* levels)
    {
        ref bool isAwake = ref _isAwake[segment.Area];
        ReadOnlySpan<int> checks = _checks.AsSpan(segment.Check, segment.CheckCount);
        Span<byte> seen = _seen.AsSpan(segment.Check, segment.CheckCount);
        isAwake |= _allDirty;
        if (!isAwake)
        {
            int i = 0;
            while (i < checks.Length && levels[checks[i]] == seen[i])
            {
                i++;
            }
            if (i == checks.Length)
            {
                return false;
            }
            isAwake = true;
        }
        for (int i = 0; i < checks.Length; i++)
        {
            seen[i] = levels[checks[i]];
        }
        return true;
    }

    private void Resolve(Design.Resolver bus)
    {
        byte result = Level.Floating;
        int[] wires = Design.ResolverWires;
        for (int i = bus.Start * 2; i < (bus.Start + bus.Count) * 2; i += 2)
        {
            if (_levels[wires[i]] != Level.Plus)
            {
                continue;
            }
            byte data = _levels[wires[i + 1]];
            result = result == Level.Floating || result == data ? data : Level.Conflict;
        }
        if (result == Level.Floating)
        {
            result = bus.Idle;
        }
        if (result <= Level.Plus)
        {
            _levels[bus.Net] = result;
            _busState[bus.Net] = 0;
            return;
        }
        _levels[bus.Net] = Level.Zero;
        _busState[bus.Net] = result;
        HasConflict |= result == Level.Conflict;
    }
}
