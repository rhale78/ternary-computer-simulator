using System.Diagnostics;
using TernarySim.Circuits.Transistors;

namespace TernarySim.Circuits.Tests.Transistors;

public sealed class PhysicsChallengeTests
{
    [Fact]
    public void EveryLegalStateOfEveryGate_ObeysTheThresholdRules()
    {
        foreach (GateDef gate in Gates.All)
        {
            TransistorCircuit circuit = TransistorLibrary.For(gate);
            for (int index = 0; index < gate.Table.Length; index++)
            {
                byte[] inputs = CellCircuitTests.Inputs(gate, index);
                if (CellCircuitTests.IsLegal(gate, inputs))
                {
                    SwitchSolution state = SwitchSolver.Solve(circuit, inputs);
                    SpecRules.Check(state, $"{gate.Name} {index}");
                    Assert.Equal((gate.Table[index] - 1) * 5.0, state.VoltsOf(circuit.Output));
                }
            }
        }
    }

    [Fact]
    public void AnyHistoryOfInputs_LeavesAStateThatObeysTheThresholdRules()
    {
        Random random = new Random(23);
        foreach (GateDef gate in Gates.All)
        {
            TransistorCircuit circuit = TransistorLibrary.For(gate);
            SwitchSolution? state = null;
            for (int step = 0; step < 400; step++)
            {
                byte[] inputs = gate.InputNames.Select((string n) => gate.Port(n).Binary ? (byte)(2 * random.Next(2)) : (byte)random.Next(3)).ToArray();
                state = SwitchSolver.Solve(circuit, inputs, state);
                Assert.True(state.IsClean, state.Problem);
                SpecRules.Check(state, $"{gate.Name}, step {step}");
            }
        }
    }

    /// <summary>The master must keep what it saw last while the clock was -, whatever the pins do afterwards.</summary>
    [Theory]
    [MemberData(nameof(FlopCircuitTests.Variants), MemberType = typeof(FlopCircuitTests))]
    public void AFlipFlop_WhosePinsChangeInEveryPhase_OnlyListensWhileTheClockIsMinus(bool enable, int? resetTo)
    {
        TransistorCircuit circuit = TransistorLibrary.For(Flops.Get(enable, resetTo));
        Random random = new Random(17);
        SwitchSolution? state = null;
        byte master = Level.Floating;
        byte stored = Level.Floating;
        byte d = Level.Zero;
        byte en = Level.Plus;
        byte rst = Level.Minus;
        for (int step = 0; step < 6000; step++)
        {
            // Two steps per phase, so that pins also move while the clock stands still.
            byte clock = (step / 2 % 4) switch { 0 => Level.Minus, 2 => Level.Plus, _ => Level.Zero };
            // Setup time: the pins may move at any moment except together with the clock as it leaves -.
            if (step % 8 != 2)
            {
                d = (byte)random.Next(3);
                en = step > 8 && random.Next(2) == 0 ? Level.Minus : Level.Plus;
                rst = step > 8 && random.Next(4) == 0 ? Level.Plus : Level.Minus;
            }
            List<byte> inputs = [d];
            if (enable)
            {
                inputs.Add(en);
            }
            if (resetTo.HasValue)
            {
                inputs.Add(rst);
            }
            inputs.Add(clock);
            if (clock == Level.Minus)
            {
                master = resetTo.HasValue && rst == Level.Plus ? Level.FromTrit(resetTo.Value) : enable && en == Level.Minus ? stored : d;
            }
            stored = clock == Level.Plus ? master : stored;
            state = SwitchSolver.Solve(circuit, inputs.ToArray(), state);
            Assert.True(state.IsClean, $"step {step}: {state.Problem}");
            SpecRules.Check(state, $"step {step}");
            if (stored != Level.Floating)
            {
                Assert.Equal(stored, state.LevelOf(circuit.Output));
            }
        }
    }

    /// <summary>
    /// The simulator falls back to the cell library where a network has no proper result. That is meant for illegal levels
    /// only; here it would hide a flip-flop that does not work.
    /// </summary>
    [Theory]
    [MemberData(nameof(FlopCircuitTests.Variants), MemberType = typeof(FlopCircuitTests))]
    public void ForLegalLevels_EveryFlipFlopResult_ComesFromTheTransistors(bool enable, int? resetTo)
    {
        FlopModel model = FlopModel.For(Flops.Get(enable, resetTo));
        foreach (byte en in enable ? new[] { Level.Minus, Level.Plus } : [Level.Plus])
        {
            foreach (byte rst in resetTo.HasValue ? new[] { Level.Minus, Level.Plus } : [Level.Minus])
            {
                for (byte q = 0; q < 3; q++)
                {
                    for (byte d = 0; d < 3; d++)
                    {
                        int key = FlopModel.Key(d, en, rst, q);
                        Assert.True((model.NextTable[key] & FlopModel.Fault) == 0, $"D {d}, EN {en}, RST {rst}, Q {q}: {model.ProblemOf(key)}");
                    }
                }
            }
        }
    }

    [Fact]
    public void ASwitchedOffBusDriver_HasNoPathWhateverTheBusCarries()
    {
        TransistorCircuit circuit = TransistorLibrary.For(Gates.TriState);
        Transistor[] pass = circuit.Devices.Where((Transistor d) => d.Drain == circuit.Output || d.Source == circuit.Output).ToArray();
        Assert.Equal(2, pass.Length);
        foreach (byte data in new[] { Level.Minus, Level.Zero, Level.Plus })
        {
            foreach (byte bus in new[] { Level.Minus, Level.Zero, Level.Plus })
            {
                SwitchSolution off = SwitchSolver.Solve(circuit, [Level.Minus, data]).WithCharge(circuit.Output, bus);
                Assert.Equal(bus, off.LevelOf(circuit.Output));
                Assert.Equal(NodeStatus.Floating, off.StatusOf(circuit.Output));
                Assert.True(off.IsClean, off.Problem);
                Assert.All(pass, (Transistor d) => Assert.False(off.IsConducting(d.Id)));
                SpecRules.Check(off, $"data {data}, bus {bus}");
            }
        }
    }

    [Fact]
    public void Electrons_ComeFromALowerLevelAndLeaveToAHigherOne_InAnUnbrokenChain()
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
                    foreach (FlowPath path in ElectronFlow.Between(before, CellCircuitTests.Inputs(gate, to)).Paths)
                    {
                        string where = $"{gate.Name} {from}->{to}, {circuit.Nodes[path.Node].Name} {path.FromVolts}->{path.ToVolts}";
                        Assert.Equal(0, path.Steps.Min((FlowStep s) => s.Order));
                        foreach (FlowStep step in path.Steps)
                        {
                            Transistor device = circuit.Devices[step.Device];
                            Assert.True((step.FromNode, step.ToNode) == (device.Drain, device.Source) || (step.FromNode, step.ToNode) == (device.Source, device.Drain), where);
                            Assert.True(IsEnd(circuit, path, step.FromNode) || step.FromNode == path.Node || path.Steps.Any((FlowStep s) => s.ToNode == step.FromNode), where);
                            Assert.True(IsEnd(circuit, path, step.ToNode) || step.ToNode == path.Node || path.Steps.Any((FlowStep s) => s.FromNode == step.ToNode), where);
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void AConstantTable_AndAFourInputTable_AreSynthesisedInReasonableTime()
    {
        Stopwatch watch = Stopwatch.StartNew();
        GateDef always = new GateDef("ALWAYS3", "custom", ["A", "B", "C"], (int[] _) => 1);
        GateDef four = new GateDef("SUM4SIGN", "custom", ["A", "B", "C", "D"], (int[] t) => Math.Sign(t.Sum()));
        foreach (GateDef gate in new[] { always, four })
        {
            TransistorCircuit circuit = TransistorLibrary.For(gate);
            for (int index = 0; index < gate.Table.Length; index++)
            {
                SwitchSolution state = SwitchSolver.Solve(circuit, CellCircuitTests.Inputs(gate, index));
                Assert.True(state.IsClean, state.Problem);
                Assert.Equal(gate.Table[index], state.LevelOf(circuit.Output));
            }
        }
        Assert.True(watch.Elapsed.TotalSeconds < 5, $"{watch.Elapsed.TotalSeconds:F1} s");
    }

    /// <summary>Supplies and inputs; for a joint also another joint, with which it shares charge.</summary>
    private static bool IsEnd(TransistorCircuit circuit, FlowPath path, int node)
    {
        return circuit.Nodes[node].Kind is CircuitNodeKind.Rail or CircuitNodeKind.Input
            || (circuit.Nodes[path.Node].Kind == CircuitNodeKind.Stack && circuit.Nodes[node].Kind == CircuitNodeKind.Stack);
    }
}
