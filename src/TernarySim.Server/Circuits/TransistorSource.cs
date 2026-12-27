using System.Collections.Concurrent;
using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Circuits;

/// <summary>Connects the transistor library with the web protocol.</summary>
public sealed class TransistorSource : ITransistorSource
{
    private readonly ConcurrentDictionary<string, TransistorDto> _drawings = new ConcurrentDictionary<string, TransistorDto>();
    private readonly ConcurrentDictionary<string, StateTable> _states = new ConcurrentDictionary<string, StateTable>();

    public int CountOf(CellDef cell)
    {
        return TransistorLibrary.TryFor(cell, out TransistorCircuit? circuit) ? circuit.Devices.Count : 0;
    }

    public TransistorDto? Describe(CellDef cell)
    {
        return TransistorLibrary.TryFor(cell, out TransistorCircuit? circuit)
            ? _drawings.GetOrAdd(cell.Name, (string _) => Draw(cell, circuit))
            : null;
    }

    public IFetProbe? CreateProbe(CellDef cell)
    {
        return TransistorLibrary.TryFor(cell, out TransistorCircuit? circuit)
            ? _states.GetOrAdd(cell.Name, (string _) => new StateTable(cell, circuit))
            : null;
    }

    private static TransistorDto Draw(CellDef cell, TransistorCircuit circuit)
    {
        Schematic drawing = Schematic.For(cell);
        TransistorDevice[] devices = new TransistorDevice[circuit.Devices.Count];
        foreach (PlacedDevice placed in drawing.Devices)
        {
            Transistor device = circuit.Devices[placed.Device];
            devices[placed.Device] = new TransistorDevice(
                device.Id,
                device.Name,
                device.Type.ToString()[..1].ToLowerInvariant(),
                device.Threshold == ThresholdClass.High ? "high" : "low",
                device.Group,
                device.Gate,
                device.Drain,
                device.Source,
                placed.Center.X,
                placed.Center.Y,
                placed.Facing == DeviceFacing.GateDown,
                placed.Facing != DeviceFacing.GateLeft);
        }
        List<TransistorWire> wires = drawing.Wires
            .Select((SchematicWire w) => new TransistorWire(w.Node, w.Points.SelectMany((GridPoint p) => new double[] { p.X, p.Y }).ToArray()))
            .ToList();
        List<TransistorLabel> labels = drawing.Labels
            .Select((SchematicLabel l) => new TransistorLabel(l.Text, l.At.X, l.At.Y, l.Node, l.Side.ToString().ToLowerInvariant()))
            .ToList();
        foreach (SchematicRail rail in drawing.Rails)
        {
            wires.Add(new TransistorWire(rail.Node, [rail.X1, rail.Y, rail.X2, rail.Y]));
            string name = rail.Node == TransistorCircuit.RailPlus ? "+5 V" : rail.Node == TransistorCircuit.RailMinus ? "-5 V" : "0 V";
            string side = rail.Node == TransistorCircuit.RailMinus ? "below" : "above";
            labels.Add(new TransistorLabel(name, rail.X1 + 1, rail.Y, rail.Node, side));
        }
        return new TransistorDto(
            cell.Name,
            drawing.Width,
            drawing.Height,
            circuit.Nodes.Select((CircuitNode n) => new TransistorNode(n.Id, n.Name, KindOf(n), RailLevel(n.Id), n.Meaning)).ToArray(),
            devices,
            wires.ToArray(),
            drawing.Dots.Select((SchematicDot d) => new TransistorDot(d.Node, d.At.X, d.At.Y)).ToArray(),
            drawing.Pins.Select((SchematicPin p) => new TransistorPin(p.Node, circuit.Nodes[p.Node].Name, p.At.X, p.At.Y, p.IsInput ? "left" : "right")).ToArray(),
            labels.ToArray(),
            drawing.Blocks.Select((SchematicBlock b) => new TransistorBlock(b.Group, b.X1, b.Y1, b.X2, b.Y2)).ToArray(),
            cell is GateDef gate ? SettledStates(gate, circuit) : []);
    }

    private static TransistorState[] SettledStates(GateDef gate, TransistorCircuit circuit)
    {
        TransistorState[] states = new TransistorState[gate.Table.Length];
        for (int index = 0; index < states.Length; index++)
        {
            byte[] inputs = new byte[gate.InputNames.Count];
            int rest = index;
            for (int i = 0; i < inputs.Length; i++)
            {
                inputs[i] = (byte)(rest % 3);
                rest /= 3;
            }
            SwitchSolution solution = SwitchSolver.Solve(circuit, inputs);
            states[index] = new TransistorState(
                Enumerable.Range(0, circuit.Nodes.Count).Select((int n) => (int)solution.LevelOf(n)).ToArray(),
                Enumerable.Range(0, circuit.Devices.Count).Where(solution.IsConducting).ToArray());
        }
        return states;
    }

    private static string KindOf(CircuitNode node)
    {
        return node.Kind switch
        {
            CircuitNodeKind.Rail => "rail",
            CircuitNodeKind.Input => "input",
            CircuitNodeKind.Output => "output",
            _ => "internal",
        };
    }

    private static int? RailLevel(int node)
    {
        return node <= TransistorCircuit.RailPlus ? node : null;
    }

    /// <summary>
    /// Between clock phases the inside of a cell follows from its pins alone (a flip-flop shows its stored trit on Q, a memory cell on KEPT), so
    /// every combination is solved once and shared by all parts of the same kind.
    /// </summary>
    private sealed class StateTable : IFetProbe
    {
        private readonly CellDef _cell;
        private readonly TransistorCircuit _circuit;
        private readonly byte[]?[] _payloads;

        public StateTable(CellDef cell, TransistorCircuit circuit)
        {
            _cell = cell;
            _circuit = circuit;
            int size = 4;
            for (int i = 0; i < cell.Ports.Count; i++)
            {
                size *= 3;
            }
            _payloads = new byte[]?[size];
            PayloadLength = circuit.Nodes.Count + circuit.Devices.Count;
        }

        public int PayloadLength { get; }

        public void Fill(ReadOnlySpan<byte> portLevels, int phase, Span<byte> destination)
        {
            int key = phase;
            foreach (byte level in portLevels)
            {
                // Floating and conflicting wires are held near 0 V by the bus resistors.
                key = (key * 3) + (level > Level.Plus ? Level.Zero : level);
            }
            byte[] payload = _payloads[key] ??= Solve(portLevels, phase);
            payload.CopyTo(destination);
        }

        private byte[] Solve(ReadOnlySpan<byte> portLevels, int phase)
        {
            byte[] levels = new byte[portLevels.Length];
            for (int i = 0; i < levels.Length; i++)
            {
                levels[i] = portLevels[i] > Level.Plus ? Level.Zero : portLevels[i];
            }
            SwitchSolution solution;
            if (_cell is FlopDef flop)
            {
                byte data = levels[flop.PortOffset("D")];
                byte enable = flop.HasEnable ? levels[flop.PortOffset("EN")] : Level.Plus;
                byte reset = flop.ResetTo.HasValue ? levels[flop.PortOffset("RST")] : Level.Minus;
                byte stored = levels[flop.PortOffset("Q")];
                // On the way up the master latch already holds the new trit; after the edge both latches hold the same.
                byte master = phase == 1 ? NextTrit(flop, data, enable, reset, stored) : stored;
                byte clock = phase switch { 0 => Level.Minus, 2 => Level.Plus, _ => Level.Zero };
                solution = FlopModel.For(flop).Solve(clock, data, enable, reset, master, stored);
            }
            else if (_cell == MemoryCell.Def)
            {
                solution = SwitchSolver.Solve(_circuit, levels.AsSpan(0, _circuit.Inputs.Count), MemoryCell.Holding(levels[_cell.PortOffset(MemoryCell.Kept)]));
            }
            else
            {
                solution = SwitchSolver.Solve(_circuit, levels.AsSpan(0, _circuit.Inputs.Count));
            }
            byte[] payload = new byte[PayloadLength];
            for (int node = 0; node < _circuit.Nodes.Count; node++)
            {
                bool letsGo = _circuit.IsTriState && node == _circuit.Output && solution.StatusOf(node) == NodeStatus.Floating;
                payload[node] = letsGo ? Level.Floating : solution.LevelOf(node);
            }
            for (int device = 0; device < _circuit.Devices.Count; device++)
            {
                payload[_circuit.Nodes.Count + device] = solution.IsConducting(device) ? (byte)1 : (byte)0;
            }
            return payload;
        }

        private static byte NextTrit(FlopDef flop, byte data, byte enable, byte reset, byte stored)
        {
            if (flop.ResetTo is int resetTo && reset == Level.Plus)
            {
                return Level.FromTrit(resetTo);
            }
            return enable == Level.Plus ? data : stored;
        }
    }
}
