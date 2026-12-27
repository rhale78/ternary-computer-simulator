using System.Collections.Concurrent;
using TernarySim.Core;

namespace TernarySim.Circuits.Transistors;

/// <summary>The four parts of a clock cycle. The clock passes through 0 on its way up and on its way down.</summary>
public enum ClockPhase
{
    /// <summary>Clock at -: logic has settled and the master latches follow their inputs.</summary>
    Low,

    /// <summary>Clock at 0, rising: both latches of every flip-flop are closed.</summary>
    Rising,

    /// <summary>Clock at +: the slave latches pass the new trits on and the logic reacts.</summary>
    High,

    /// <summary>Clock at 0, falling: both latches closed again.</summary>
    Falling,
}

/// <summary>A cell whose transistor network has no proper result for its present inputs.</summary>
public sealed record CellFault(InstanceNode Node, string Problem);

/// <param name="Gates">Gates whose inputs changed when the circuit last settled.</param>
/// <param name="Devices">Transistors in them that turned on or off.</param>
public readonly record struct CircuitActivity(int Gates, int Devices);

/// <summary>Solved states of one gate or bus driver, one for each combination of inputs.</summary>
internal sealed class CellModel
{
    /// <summary>Set in an output entry when the network has no proper result, because a two-level pin is at 0.</summary>
    public const byte Fault = 0x80;

    private static readonly ConcurrentDictionary<string, CellModel> Cache = new();

    private readonly SwitchSolution[] _states;

    private CellModel(CellDef cell, int inputs, Func<int, byte> rule)
    {
        Circuit = TransistorLibrary.For(cell);
        int size = (int)Math.Pow(3, inputs);
        _states = new SwitchSolution[size];
        Outputs = new byte[size];
        for (int i = 0; i < size; i++)
        {
            _states[i] = SwitchSolver.Solve(Circuit, Levels(i, inputs));
            bool floats = _states[i].StatusOf(Circuit.Output) == NodeStatus.Floating;
            Outputs[i] = !_states[i].IsClean ? (byte)(Fault | rule(i)) : floats ? Level.Floating : _states[i].LevelOf(Circuit.Output);
        }
    }

    public TransistorCircuit Circuit { get; }

    /// <summary>Output level for each input index, with <see cref="Fault"/> set where the library table had to be used.</summary>
    public byte[] Outputs { get; }

    public SwitchSolution this[int index] => _states[index];

    public static CellModel For(GateDef gate)
    {
        return Cache.GetOrAdd(gate.Name, (string _) => new CellModel(gate, gate.InputNames.Count, (int i) => gate.Table[i]));
    }

    public static CellModel For(TriStateDef driver)
    {
        return Cache.GetOrAdd(driver.Name, (string _) => new CellModel(driver, 2, (int _) => Level.Floating));
    }

    public static byte[] Levels(int index, int inputs)
    {
        byte[] levels = new byte[inputs];
        for (int i = 0; i < inputs; i++, index /= 3)
        {
            levels[i] = (byte)(index % 3);
        }
        return levels;
    }
}

/// <summary>
/// Runs a design with every gate, bus driver and flip-flop taken from its solved transistor network. Each kind of cell is
/// solved once per combination of inputs; an instance then only remembers which of these states it is in, from which the
/// conduction of each of its transistors and every node voltage can be read back at any time.
/// </summary>
/// <remarks>
/// A two-level pin that sees the middle level has no proper logic result: such cells are listed by <see cref="Faults"/>
/// and continue with the level from the cell library, so that this simulator and the gate simulator stay in step.
/// </remarks>
public sealed class TransistorSimulator : ICircuitSimulator
{
    private readonly byte[] _levels;
    private readonly byte[] _busState;
    private readonly byte[] _tables;

    // One entry for each gate, in the order in which they are computed. _placeOf leads there from the number in the design.
    private readonly byte[] _gateState;
    private readonly byte[] _gateBefore;
    private readonly int[] _placeOf;

    // 2026-12-26: the same plan as in the gate simulator. A chip in which nothing changes keeps its states and costs nothing.
    private readonly CircuitSimulator.Segment[] _segments;
    private readonly CircuitSimulator.Stretch[] _stretches;
    private readonly int[] _wires;
    private readonly bool[] _hasFaults;

    // The wires that lead into the areas, and what was on them when the area was computed last.
    private readonly int[] _checks;
    private readonly byte[] _seen;

    /// <summary>Something in the area has changed since. Area 0 is always computed.</summary>
    private readonly bool[] _isAwake;
    private readonly int[] _flopArea;

    /// <summary>For each flip-flop its data, enable and reset wire and its output. A pin that it does not have is tied to the rail that does nothing.</summary>
    private readonly int[] _flopPins;

    /// <summary>The tables of all kinds of flip-flops behind each other, and where the one of each flip-flop begins.</summary>
    private readonly byte[] _flopTables;
    private readonly int[] _flopTable;
    private readonly byte[] _drivers;
    private readonly FlopModel[] _flopModels;
    private readonly byte[] _master;
    private readonly byte[] _slaveBefore;

    /// <summary>Pins and stored trit of each flip-flop at the moment the clock left -, see <see cref="FlopModel.Key"/>.</summary>
    private readonly byte[] _edgeKey;
    private readonly byte[] _driverState;
    private readonly byte[] _driverBefore;
    private readonly byte[] _busBefore;
    private readonly IMacroBehavior[] _macros;
    private readonly Lazy<Dictionary<InstanceNode, int>> _indexOf;
    private readonly Lazy<Dictionary<InstanceNode, (int Driver, int Bus)>> _driverNodes;
    private bool _dirty = true;

    /// <summary>Somebody has written wires from outside: nothing may be left out.</summary>
    private bool _allDirty = true;

    /// <param name="design">The circuit.</param>
    /// <param name="behaviors">Supplies the behaviour of each macro. Needed only if the design has macros.</param>
    /// <param name="restful">Parts of the top module that often have nothing to do. They are computed only when something in them changes.</param>
    public TransistorSimulator(Design design, Func<InstanceNode, IMacroBehavior>? behaviors = null, IReadOnlyCollection<string>? restful = null)
    {
        Design = design;
        _levels = new byte[design.NetCount];
        _busState = new byte[design.NetCount];
        _gateState = new byte[design.GateCount];
        _gateBefore = new byte[design.GateCount];
        _master = new byte[design.FlopCount];
        _slaveBefore = new byte[design.FlopCount];
        _edgeKey = new byte[design.FlopCount];
        _driverState = new byte[design.ResolverWires.Length / 2];
        _driverBefore = new byte[design.ResolverWires.Length / 2];
        _busBefore = new byte[design.Resolvers.Length];
        _flopModels = design.FlopNodes.Select((InstanceNode f) => FlopModel.For((FlopDef)f.Cell)).ToArray();
        _drivers = CellModel.For(Circuits.Gates.TriState).Outputs;
        CircuitSimulator.Plan plan = CircuitSimulator.PlanGates(design, restful ?? []);
        (_segments, _stretches, _wires, _checks) = (plan.Segments, plan.Stretches, plan.Wires, plan.Checks);
        _seen = new byte[_checks.Length];
        _isAwake = new bool[plan.Areas];
        _hasFaults = new bool[_segments.Length];
        _placeOf = new int[design.GateCount];
        for (int i = 0; i < plan.Order.Length; i++)
        {
            _placeOf[plan.Order[i]] = i;
        }
        _flopArea = design.FlopNodes.Select((InstanceNode f) => CircuitSimulator.AreaOf(f, plan.AreaOf)).ToArray();
        _flopPins = new int[design.FlopCount * 4];
        for (int i = 0; i < design.FlopCount; i++)
        {
            ReadOnlySpan<int> pins = design.FlopWires.AsSpan(i * 5, 5);
            _flopPins[i * 4] = pins[0];
            _flopPins[(i * 4) + 1] = pins[1] >= 0 ? pins[1] : Design.RailMinus + Level.Plus;
            _flopPins[(i * 4) + 2] = pins[2] >= 0 ? pins[2] : Design.RailMinus;
            _flopPins[(i * 4) + 3] = pins[4];
        }
        FlopModel[] kinds = _flopModels.Distinct().ToArray();
        _flopTables = kinds.SelectMany((FlopModel m) => m.NextTable.ToArray()).ToArray();
        _flopTable = _flopModels.Select((FlopModel m) => 81 * Array.IndexOf(kinds, m)).ToArray();
        _tables = new byte[design.Tables.Length];
        for (int i = 0; i < design.GateCount; i++)
        {
            GateDef gate = (GateDef)design.GateNodes[i].Cell;
            CellModel.For(gate).Outputs.CopyTo(_tables, design.GateWires[(i * Design.WiresPerGate) + 4]);
        }
        _indexOf = new Lazy<Dictionary<InstanceNode, int>>(() =>
        {
            Dictionary<InstanceNode, int> index = new Dictionary<InstanceNode, int>();
            for (int i = 0; i < design.GateNodes.Length; i++)
            {
                index.Add(design.GateNodes[i], i);
            }
            for (int i = 0; i < design.FlopNodes.Length; i++)
            {
                index.Add(design.FlopNodes[i], i);
            }
            return index;
        });
        _driverNodes = new Lazy<Dictionary<InstanceNode, (int Driver, int Bus)>>(FindDrivers);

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

    public long Cycle { get; private set; }

    public bool HasConflict { get; private set; }

    /// <summary>Where in the clock cycle the circuit is. <see cref="Step"/> always ends at <see cref="ClockPhase.Low"/>.</summary>
    public ClockPhase Phase { get; private set; }

    /// <summary>Level of the clock wire in the present phase.</summary>
    public byte ClockLevel => ClockLevelOf(Phase);

    public void PowerOn()
    {
        int[] flops = Design.FlopWires;
        for (int i = 0, k = 0; k < flops.Length; i++, k += 5)
        {
            _levels[flops[k + 4]] = _master[i] = _slaveBefore[i] = (byte)flops[k + 3];
            _edgeKey[i] = (byte)KeyOf(k);
        }
        Cycle = 0;
        Phase = ClockPhase.Low;
        _dirty = true;
        _allDirty = true;
    }

    public void Set(string port, int value)
    {
        Write(Design.Root.PortNets(port), value);
    }

    public int Get(string port)
    {
        return Read(Design.Root.PortNets(port));
    }

    public byte[] Levels(string port)
    {
        ReadOnlySpan<int> nets = Design.Root.PortNets(port);
        byte[] result = new byte[nets.Length];
        CopyLevels(nets, result);
        return result;
    }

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

    public int ReadRegister(string path)
    {
        return Read(Design.Find(path).PortNets("Q"));
    }

    public void WriteRegister(string path, int value)
    {
        Write(Design.Find(path).PortNets("Q"), value);
    }

    /// <summary>One full clock cycle. When the clock was left in the middle of a cycle, finishes that one instead.</summary>
    public void Step()
    {
        if (Phase != ClockPhase.Low)
        {
            while (Phase != ClockPhase.Low)
            {
                AdvancePhase();
            }
            return;
        }
        if (_dirty)
        {
            Settle();
        }
        CloseMasters();
        OpenSlaves();
        Settle();
    }

    /// <summary>Moves the clock one step along -, 0, +, 0. Registers change on the way from the second to the third.</summary>
    public void AdvancePhase()
    {
        if (_dirty)
        {
            Settle();
        }
        switch (Phase)
        {
            case ClockPhase.Low:
                CloseMasters();
                Phase = ClockPhase.Rising;
                break;
            case ClockPhase.Rising:
                OpenSlaves();
                Settle();
                Phase = ClockPhase.High;
                break;
            case ClockPhase.High:
                Phase = ClockPhase.Falling;
                break;
            default:
                Phase = ClockPhase.Low;
                break;
        }
    }

    /// <summary>Runs the clock through its phases without letting the logic react yet; <see cref="Settle"/> does that.</summary>
    public void ClockEdge()
    {
        if (Phase != ClockPhase.Rising)
        {
            CloseMasters();
        }
        OpenSlaves();
        Phase = ClockPhase.Low;
    }

    /// <summary>How many gates have been computed since the simulator was made. Those that were left out do not count.</summary>
    public long ComputedGates { get; private set; }

    public unsafe void Settle()
    {
        HasConflict = false;
        // What is left out below did not move, so its state before is its state now.
        _gateState.CopyTo(_gateBefore, 0);
        _driverState.CopyTo(_driverBefore, 0);
        int place = 0;
        fixed (byte* levels = _levels)
        fixed (byte* tables = _tables)
        fixed (byte* states = _gateState)
        fixed (int* wires = _wires)
        {
            for (int s = 0; s < _segments.Length; s++)
            {
                CircuitSimulator.Segment segment = _segments[s];
                if (segment.Area > 0 && !Wakes(segment, levels))
                {
                    place += segment.Gates;
                    continue;
                }
                ComputedGates += segment.Gates;
                int seen = 0;
                foreach (CircuitSimulator.Stretch stretch in _stretches.AsSpan(segment.Start, segment.Count))
                {
                    int* w = wires + stretch.Start;
                    byte* state = states + place;
                    switch (stretch.Kind)
                    {
                        // One loop per number of inputs, as in the gate simulator. An input that is not there counts as 0 in the state.
                        case CircuitSimulator.StretchKind.OneInput:
                            for (int* end = w + (3L * stretch.Count); w < end; w += 3, state++)
                            {
                                int number = levels[w[0]];
                                byte output = tables[w[1] + number];
                                *state = (byte)number;
                                levels[w[2]] = (byte)(output & 3);
                                seen |= output;
                            }
                            place += stretch.Count;
                            break;
                        case CircuitSimulator.StretchKind.TwoInputs:
                            for (int* end = w + (4L * stretch.Count); w < end; w += 4, state++)
                            {
                                int number = levels[w[0]] + (3 * levels[w[1]]);
                                byte output = tables[w[2] + number];
                                *state = (byte)number;
                                levels[w[3]] = (byte)(output & 3);
                                seen |= output;
                            }
                            place += stretch.Count;
                            break;
                        case CircuitSimulator.StretchKind.ThreeInputs:
                            for (int* end = w + (5L * stretch.Count); w < end; w += 5, state++)
                            {
                                int number = levels[w[0]] + (3 * levels[w[1]]) + (9 * levels[w[2]]);
                                byte output = tables[w[3] + number];
                                *state = (byte)number;
                                levels[w[4]] = (byte)(output & 3);
                                seen |= output;
                            }
                            place += stretch.Count;
                            break;
                        case CircuitSimulator.StretchKind.FourInputs:
                            for (int* end = w + (6L * stretch.Count); w < end; w += 6, state++)
                            {
                                int number = levels[w[0]] + (3 * levels[w[1]]) + (9 * levels[w[2]]) + (27 * levels[w[3]]);
                                byte output = tables[w[4] + number];
                                *state = (byte)number;
                                levels[w[5]] = (byte)(output & 3);
                                seen |= output;
                            }
                            place += stretch.Count;
                            break;
                        case CircuitSimulator.StretchKind.Resolvers:
                            for (int i = stretch.Start; i < stretch.Start + stretch.Count; i++)
                            {
                                Resolve(i);
                            }
                            break;
                        default:
                            _macros[stretch.Start].Evaluate();
                            break;
                    }
                }
                _hasFaults[s] = (seen & CellModel.Fault) != 0;
            }
        }
        Array.Clear(_isAwake);
        _allDirty = false;
        _dirty = false;
    }

    /// <summary>Whether an area has to be computed, from this segment on. The segments before it have the right values either way.</summary>
    private unsafe bool Wakes(in CircuitSimulator.Segment segment, byte* levels)
    {
        ref bool isAwake = ref _isAwake[segment.Area];
        ReadOnlySpan<int> checks = _checks.AsSpan(segment.Check, segment.CheckCount);
        Span<byte> seen = _seen.AsSpan(segment.Check, segment.CheckCount);
        isAwake |= _allDirty;
        for (int i = 0; i < checks.Length; i++)
        {
            byte level = levels[checks[i]];
            isAwake |= level != seen[i];
            seen[i] = level;
        }
        return isAwake;
    }

    /// <summary>
    /// The solved state of one gate, bus driver or flip-flop as it is now. The state it was in before the last change is
    /// the starting point, so <see cref="ElectronFlow.Of"/> of the result shows the charge that moved.
    /// </summary>
    public SwitchSolution Inspect(InstanceNode node)
    {
        switch (node.Cell)
        {
            case GateDef gate:
            {
                int index = _placeOf[_indexOf.Value[node]];
                CellModel model = CellModel.For(gate);
                return SwitchSolver.Solve(model.Circuit, CellModel.Levels(_gateState[index], gate.InputNames.Count), model[_gateBefore[index]]);
            }
            case TriStateDef driver:
            {
                CellModel model = CellModel.For(driver);
                (int index, int bus) = _driverNodes.Value[node];
                SwitchSolution before = OnBus(model[_driverBefore[index]], _busBefore[bus]);
                SwitchSolution now = SwitchSolver.Solve(model.Circuit, CellModel.Levels(_driverState[index], 2), before);
                return OnBus(now, _levels[Design.Resolvers[bus].Net]);
            }
            case FlopDef:
                return InspectFlop(_indexOf.Value[node]);
            default:
                throw new ArgumentException($"{node.Path} ({node.Cell.Name}) has no transistors.");
        }
    }

    /// <summary>A driver that has let go shows the level that the rest of the bus gives its output.</summary>
    private static SwitchSolution OnBus(SwitchSolution state, byte level)
    {
        int output = state.Circuit.Output;
        return state.StatusOf(output) == NodeStatus.Floating ? state.WithCharge(output, level) : state;
    }

    private SwitchSolution InspectFlop(int index)
    {
        FlopModel model = _flopModels[index];
        int now = KeyOf(index * 5);
        int edge = _edgeKey[index];
        byte q = (byte)(now / 27);
        SwitchSolution Hold(byte clock, int key, byte master, byte slave)
        {
            return model.Solve(clock, (byte)(key % 3), (byte)(key / 3 % 3), (byte)(key / 9 % 3), master, slave);
        }

        // Start from the phase before, so that the flow of the result is what this phase moved.
        SwitchSolution state;
        switch (Phase)
        {
            case ClockPhase.Rising:
                state = model.Follow(Hold(Level.Minus, edge, _master[index], (byte)(edge / 27)), Level.Zero, edge);
                state = now % 27 == edge % 27 ? state : model.Follow(state, Level.Zero, now);
                break;
            case ClockPhase.High:
                state = model.Follow(Hold(Level.Zero, edge, _master[index], _slaveBefore[index]), Level.Plus, now);
                break;
            case ClockPhase.Falling:
                state = model.Follow(Hold(Level.Plus, now, q, q), Level.Zero, now);
                break;
            default:
                state = model.Follow(Hold(Level.Zero, now, q, q), Level.Minus, now);
                break;
        }
        // A register that was loaded from outside, or has an illegal level on a pin, did not get here by its own clock.
        return state.IsClean && state.LevelOf(model.Circuit.Output) == q
            ? state
            : Hold(ClockLevel, now, Phase == ClockPhase.Rising ? _master[index] : q, q);
    }

    /// <summary>Cells that have no proper result because a two-level pin is at the middle level. Usually empty.</summary>
    public IReadOnlyList<CellFault> Faults()
    {
        List<CellFault> faults = new List<CellFault>();
        bool hasFault = Array.Exists(_hasFaults, (bool has) => has);
        for (int i = 0; hasFault && i < _gateState.Length; i++)
        {
            CellModel model = CellModel.For((GateDef)Design.GateNodes[i].Cell);
            byte state = _gateState[_placeOf[i]];
            if ((model.Outputs[state] & CellModel.Fault) != 0)
            {
                faults.Add(new CellFault(Design.GateNodes[i], model[state].Problem!));
            }
        }
        for (int i = 0; i < _flopModels.Length; i++)
        {
            int key = KeyOf(i * 5);
            if ((_flopModels[i].NextTable[key] & FlopModel.Fault) != 0)
            {
                faults.Add(new CellFault(Design.FlopNodes[i], _flopModels[i].ProblemOf(key)!));
            }
        }
        CellModel driver = CellModel.For(Circuits.Gates.TriState);
        if (_driverState.Any((byte state) => (_drivers[state] & CellModel.Fault) != 0))
        {
            foreach ((InstanceNode node, (int index, int _)) in _driverNodes.Value)
            {
                if ((_drivers[_driverState[index]] & CellModel.Fault) != 0)
                {
                    faults.Add(new CellFault(node, driver[_driverState[index]].Problem!));
                }
            }
        }
        return faults;
    }

    /// <summary>How much of the combinational logic moved when the circuit last settled.</summary>
    public CircuitActivity LastActivity()
    {
        int gates = 0;
        int devices = 0;
        for (int i = 0; i < _gateState.Length; i++)
        {
            byte now = _gateState[_placeOf[i]];
            byte before = _gateBefore[_placeOf[i]];
            if (now == before)
            {
                continue;
            }
            gates++;
            CellModel model = CellModel.For((GateDef)Design.GateNodes[i].Cell);
            for (int d = 0; d < model.Circuit.Devices.Count; d++)
            {
                devices += model[now].IsConducting(d) != model[before].IsConducting(d) ? 1 : 0;
            }
        }
        return new CircuitActivity(gates, devices);
    }

    private static byte ClockLevelOf(ClockPhase phase)
    {
        return phase switch
        {
            ClockPhase.Low => Level.Minus,
            ClockPhase.High => Level.Plus,
            _ => Level.Zero,
        };
    }

    /// <summary>From - to 0: every master latch keeps the trit it was following.</summary>
    private unsafe void CloseMasters()
    {
        fixed (byte* levels = _levels)
        fixed (byte* tables = _flopTables)
        fixed (int* pins = _flopPins)
        {
            int* pin = pins;
            for (int i = 0; i < _master.Length; i++, pin += 4)
            {
                int key = levels[pin[0]] + (3 * levels[pin[1]]) + (9 * levels[pin[2]]) + (27 * levels[pin[3]]);
                _edgeKey[i] = (byte)key;
                _master[i] = (byte)(tables[_flopTable[i] + key] & 3);
            }
        }
    }

    /// <param name="wire">Where the flip-flop starts in <see cref="Design.FlopWires"/>.</param>
    private int KeyOf(int wire)
    {
        int[] flops = Design.FlopWires;
        return FlopModel.Key(
            _levels[flops[wire]],
            flops[wire + 1] >= 0 ? _levels[flops[wire + 1]] : Level.Plus,
            flops[wire + 2] >= 0 ? _levels[flops[wire + 2]] : Level.Minus,
            _levels[flops[wire + 4]]);
    }

    /// <summary>Finds for every bus driver its place in the lists that <see cref="Resolve"/> works through.</summary>
    private Dictionary<InstanceNode, (int Driver, int Bus)> FindDrivers()
    {
        Dictionary<(int Net, int Enable, int Data), (int Driver, int Bus)> places = new Dictionary<(int Net, int Enable, int Data), (int Driver, int Bus)>();
        for (int bus = 0; bus < Design.Resolvers.Length; bus++)
        {
            Design.Resolver resolver = Design.Resolvers[bus];
            for (int i = resolver.Start; i < resolver.Start + resolver.Count; i++)
            {
                places[(resolver.Net, Design.ResolverWires[i * 2], Design.ResolverWires[(i * 2) + 1])] = (i, bus);
            }
        }
        Dictionary<InstanceNode, (int Driver, int Bus)> found = new Dictionary<InstanceNode, (int Driver, int Bus)>();
        Stack<InstanceNode> pending = new Stack<InstanceNode>([Design.Root]);
        while (pending.TryPop(out InstanceNode? node))
        {
            if (node.Cell is TriStateDef)
            {
                found.Add(node, places[(node.PortNets("Y")[0], node.PortNets("EN")[0], node.PortNets("A")[0])]);
            }
            foreach (InstanceNode child in node.Children)
            {
                pending.Push(child);
            }
        }
        return found;
    }

    /// <summary>From 0 to +: every slave latch takes over what its master holds. Macros act at the same moment.</summary>
    private void OpenSlaves()
    {
        foreach (IMacroBehavior macro in _macros)
        {
            macro.ClockEdge();
        }
        int[] flops = Design.FlopWires;
        for (int i = 0, k = 4; k < flops.Length; i++, k += 5)
        {
            byte before = _levels[flops[k]];
            _slaveBefore[i] = before;
            if (before != _master[i])
            {
                _levels[flops[k]] = _master[i];
                _isAwake[_flopArea[i]] = true;
            }
        }
        Cycle++;
        _dirty = true;
    }

    private void Resolve(int index)
    {
        Design.Resolver bus = Design.Resolvers[index];
        _busBefore[index] = _levels[bus.Net];
        byte result = Level.Floating;
        int[] wires = Design.ResolverWires;
        for (int i = bus.Start; i < bus.Start + bus.Count; i++)
        {
            byte state = (byte)(_levels[wires[i * 2]] + (3 * _levels[wires[(i * 2) + 1]]));
            _driverState[i] = state;
            byte driven = (byte)(_drivers[state] & 3);
            if (driven != Level.Floating)
            {
                result = result == Level.Floating || result == driven ? driven : Level.Conflict;
            }
        }
        if (result == Level.Floating)
        {
            result = bus.Idle;
        }
        _levels[bus.Net] = result <= Level.Plus ? result : Level.Zero;
        _busState[bus.Net] = result <= Level.Plus ? (byte)0 : result;
        HasConflict |= result == Level.Conflict;
    }
}
