using TernarySim.Circuits.Transistors;

namespace TernarySim.Circuits.Tests.Transistors;

public sealed class ElectronFlowTests
{
    [Fact]
    public void ARisingInverterOutput_SendsItsElectronsToThePlusRail()
    {
        TransistorCircuit circuit = TransistorLibrary.For(Gates.Inv);
        SwitchSolution high = SwitchSolver.Solve(circuit, [Level.Plus]);
        FlowPath path = Assert.Single(ElectronFlow.Between(high, [Level.Minus]).Paths);
        Assert.Equal(circuit.Output, path.Node);
        Assert.Equal((-5.0, 5.0), (path.FromVolts, path.ToVolts));
        FlowStep step = Assert.Single(path.Steps);
        Assert.Equal(ChannelType.P, circuit.Devices[step.Device].Type);
        Assert.Equal((circuit.Output, TransistorCircuit.RailPlus), (step.FromNode, step.ToNode));
    }

    [Fact]
    public void AFallingNandOutput_IsFilledThroughBothNDevicesInOrder()
    {
        TransistorCircuit circuit = TransistorLibrary.For(Gates.Nand2);
        SwitchSolution before = SwitchSolver.Solve(circuit, [Level.Minus, Level.Plus]);
        FlowPath path = ElectronFlow.Between(before, [Level.Plus, Level.Plus]).Paths.Last((FlowPath p) => p.Node == circuit.Output);
        Assert.Equal(2, path.Steps.Count);
        Assert.Equal(TransistorCircuit.RailMinus, path.Steps[0].FromNode);
        Assert.Equal(path.Steps[0].ToNode, path.Steps[1].FromNode);
        Assert.Equal(circuit.Output, path.Steps[1].ToNode);
        Assert.Equal([0, 1], path.Steps.Select((FlowStep s) => s.Order));
    }

    [Fact]
    public void ForEveryCellAndChange_EachMovingSignalHasAPath_FromLowToHigh()
    {
        foreach (GateDef gate in Gates.All)
        {
            TransistorCircuit circuit = TransistorLibrary.For(gate);
            int[] legal = Enumerable.Range(0, gate.Table.Length).Where((int i) => CellCircuitTests.IsLegal(gate, CellCircuitTests.Inputs(gate, i))).ToArray();
            foreach (int from in legal)
            {
                SwitchSolution before = SwitchSolver.Solve(circuit, CellCircuitTests.Inputs(gate, from));
                foreach (int to in legal)
                {
                    ElectronFlow flow = ElectronFlow.Between(before, CellCircuitTests.Inputs(gate, to));
                    string where = $"{gate.Name} {from}->{to}";
                    if (gate.Table[from] != gate.Table[to])
                    {
                        Assert.Contains(flow.Paths, (FlowPath p) => p.Node == circuit.Output);
                    }
                    foreach (FlowPath path in flow.Paths)
                    {
                        Assert.True(path.Steps.Count > 0, $"{where}: {circuit.Nodes[path.Node].Name} moves without a path in wave {path.Wave} from {path.FromVolts} to {path.ToVolts}\n{string.Join("\n", circuit.Devices)}");
                        bool rising = path.ToVolts > path.FromVolts;
                        Assert.Contains(path.Steps, (FlowStep s) => (rising ? s.FromNode : s.ToNode) == path.Node);
                        Assert.Contains(path.Steps, (FlowStep s) => circuit.Nodes[rising ? s.ToNode : s.FromNode].Kind is CircuitNodeKind.Rail or CircuitNodeKind.Input
                            || (circuit.Nodes[path.Node].Kind == CircuitNodeKind.Stack && circuit.Nodes[rising ? s.ToNode : s.FromNode].Kind == CircuitNodeKind.Stack));
                    }
                    double[] volts = circuit.Nodes.Select((CircuitNode n) => before.VoltsOf(n.Id)).ToArray();
                    foreach (FlowPath path in flow.Paths)
                    {
                        Assert.Equal(volts[path.Node], path.FromVolts);
                        volts[path.Node] = path.ToVolts;
                    }
                    Assert.Equal(flow.After.VoltsOf(circuit.Output), volts[circuit.Output]);
                }
            }
        }
    }

    [Fact]
    public void AFlipFlop_ShowsTheFourClockPhases()
    {
        FlopDef flop = Flops.Get(true, 0);
        TransistorCircuit circuit = TransistorLibrary.For(flop);
        IReadOnlyList<ClockPhaseFlow> phases = FlopModel.For(flop).Cycle(Level.Plus, Level.Plus, Level.Minus, Level.Minus);
        Assert.Equal([Level.Minus, Level.Zero, Level.Plus, Level.Zero], phases.Select((ClockPhaseFlow p) => p.ClockLevel));
        int master = circuit.Node("master").Id;
        Assert.Equal(Level.Plus, phases[0].State.LevelOf(master));
        Assert.Contains(phases[0].Flow.Paths, (FlowPath p) => p.Node == master);
        Assert.Equal(Level.Minus, phases[1].State.LevelOf(circuit.Output));
        Assert.DoesNotContain(phases[1].Flow.Paths, (FlowPath p) => p.Node == circuit.Output);
        Assert.Equal(Level.Plus, phases[2].State.LevelOf(circuit.Output));
        Assert.Contains(phases[2].Flow.Paths, (FlowPath p) => p.Node == circuit.Output);
        Assert.Equal(Level.Plus, phases[3].State.LevelOf(circuit.Output));
        Assert.All(phases, (ClockPhaseFlow p) => Assert.True(p.State.IsClean, p.State.Problem));
    }
}
