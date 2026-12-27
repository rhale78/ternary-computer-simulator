using System.Diagnostics;
using TernarySim.Circuits.Transistors;

namespace TernarySim.Circuits.Tests.Transistors;

public sealed class TransistorSimulatorTests
{
    [Theory]
    [InlineData(1, 60)]
    [InlineData(2, 300)]
    [InlineData(3, 300)]
    [InlineData(4, 1500)]
    public void ItAgreesWithTheGateSimulator_OnEveryNet_CycleByCycle(int seed, int gates)
    {
        Design design = Design.Elaborate(RandomDesigns.Build(seed, gates));
        ICircuitSimulator reference = new CircuitSimulator(design);
        TransistorSimulator transistors = new TransistorSimulator(design);
        Random random = new Random(seed);
        for (int cycle = 0; cycle < 60; cycle++)
        {
            RandomDesigns.Stimulate(random, design.Top, reference, transistors);
            reference.Step();
            transistors.Step();
            Assert.Equal(reference.Cycle, transistors.Cycle);
            Assert.Equal(reference.HasConflict, transistors.HasConflict);
            for (int net = 0; net < design.NetCount; net++)
            {
                if (reference.LevelOf(net) != transistors.LevelOf(net))
                {
                    Assert.Fail($"cycle {cycle}, {design.NamesOf(net)}: {reference.LevelOf(net)} and {transistors.LevelOf(net)}");
                }
            }
        }
    }

    [Fact]
    public void SteppingPhaseByPhase_GivesTheSameAsWholeCycles()
    {
        Design design = Design.Elaborate(RandomDesigns.Build(9, 200));
        TransistorSimulator whole = new TransistorSimulator(design);
        TransistorSimulator phased = new TransistorSimulator(design);
        Random random = new Random(5);
        for (int cycle = 0; cycle < 30; cycle++)
        {
            RandomDesigns.Stimulate(random, design.Top, whole, phased);
            whole.Step();
            List<ClockPhase> seen = new List<ClockPhase>();
            do
            {
                phased.AdvancePhase();
                seen.Add(phased.Phase);
            }
            while (phased.Phase != ClockPhase.Low);
            Assert.Equal([ClockPhase.Rising, ClockPhase.High, ClockPhase.Falling, ClockPhase.Low], seen);
            Assert.Equal(whole.Cycle, phased.Cycle);
            Assert.Equal(whole.Levels("Q"), phased.Levels("Q"));
        }
    }

    [Fact]
    public void AnyInstance_CanBeInspected_AndItsNodesMatchTheNets()
    {
        Design design = Design.Elaborate(RandomDesigns.Build(6, 150));
        TransistorSimulator sim = new TransistorSimulator(design);
        Random random = new Random(1);
        for (int cycle = 0; cycle < 4; cycle++)
        {
            RandomDesigns.Stimulate(random, design.Top, sim);
            for (int phase = 0; phase < 4; phase++)
            {
                sim.AdvancePhase();
                foreach (InstanceNode node in Leaves(design.Root))
                {
                    SwitchSolution state = sim.Inspect(node);
                    Assert.True(state.IsClean, $"{node.Path}: {state.Problem}");
                    foreach (PortDef port in node.Cell.Ports.Where((PortDef p) => p.Name != "CLK"))
                    {
                        byte net = sim.LevelOf(node.PortNets(port.Name)[0]);
                        if (net <= Level.Plus && !(node.Cell is TriStateDef && port.Name == "Y"))
                        {
                            Assert.Equal(net, state.LevelOf(state.Circuit.Node(port.Name).Id));
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void AnIllegalLevelOnABinaryPin_IsReportedAsAFault()
    {
        ModuleBuilder b = new ModuleBuilder("Illegal");
        b.Output("Y", b.Gate(Gates.Mux2, "mux", b.Input("S"), b.Input("A"), b.Input("B")));
        TransistorSimulator sim = new TransistorSimulator(Design.Elaborate(b.Build()));
        sim.Set("S", -1);
        sim.Set("A", 1);
        sim.Settle();
        Assert.Empty(sim.Faults());
        sim.Set("S", 0);
        sim.Settle();
        Assert.Equal("mux", Assert.Single(sim.Faults()).Node.Path);
    }

    [Fact]
    public void Activity_CountsDevicesThatSwitch()
    {
        ModuleBuilder b = new ModuleBuilder("Lively");
        b.Output("Y", b.Gate(Gates.Inv, "inv", b.Input("A", 1, NetRole.Control, true)));
        TransistorSimulator sim = new TransistorSimulator(Design.Elaborate(b.Build()));
        sim.Set("A", -1);
        sim.Settle();
        sim.Set("A", 1);
        sim.Settle();
        Assert.Equal(new CircuitActivity(1, 2), sim.LastActivity());
        sim.Settle();
        Assert.Equal(new CircuitActivity(0, 0), sim.LastActivity());
    }

    [Fact]
    public void TenThousandGates_RunAThousandCyclesPerSecond()
    {
        Design design = Design.Elaborate(RandomDesigns.Build(21, 10_000));
        TransistorSimulator sim = new TransistorSimulator(design);
        RandomDesigns.Stimulate(new Random(2), design.Top, sim);
        for (int i = 0; i < 200; i++)
        {
            sim.Step();
        }
        // Best of several short runs, because other work shares the machine.
        double best = 0;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            Stopwatch watch = Stopwatch.StartNew();
            for (int i = 0; i < 300; i++)
            {
                sim.Step();
            }
            best = Math.Max(best, 300 / watch.Elapsed.TotalSeconds);
        }
        Assert.True(best > 1000, $"{best:F0} cycles per second");
    }

    internal static IEnumerable<InstanceNode> Leaves(InstanceNode node)
    {
        return node.Cell is ModuleDef ? node.Children.SelectMany(Leaves) : TransistorLibrary.TryFor(node.Cell, out TransistorCircuit? _) ? [node] : [];
    }
}
