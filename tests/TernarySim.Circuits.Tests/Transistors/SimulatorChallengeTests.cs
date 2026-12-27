using TernarySim.Circuits.Transistors;

namespace TernarySim.Circuits.Tests.Transistors;

public sealed class SimulatorChallengeTests
{
    [Fact]
    public void WithAMacroOnASharedBus_ItStillAgreesWithTheGateSimulator()
    {
        Design design = Design.Elaborate(MemoryOnABus());
        CircuitSimulator gates = new CircuitSimulator(design, (InstanceNode _) => new BusMemory());
        TransistorSimulator transistors = new TransistorSimulator(design, (InstanceNode _) => new BusMemory());
        TransistorSimulator phased = new TransistorSimulator(design, (InstanceNode _) => new BusMemory());
        Random random = new Random(8);
        bool conflict = false;
        for (int cycle = 0; cycle < 300; cycle++)
        {
            RandomDesigns.Stimulate(random, design.Top, gates, transistors, phased);
            gates.Step();
            transistors.Step();
            for (int phase = 0; phase < 4; phase++)
            {
                phased.AdvancePhase();
            }
            conflict |= gates.HasConflict;
            Assert.Equal(gates.HasConflict, transistors.HasConflict);
            for (int net = 0; net < design.NetCount; net++)
            {
                Assert.True(gates.LevelOf(net) == transistors.LevelOf(net), $"cycle {cycle}: {design.NamesOf(net)}");
                Assert.True(gates.LevelOf(net) == phased.LevelOf(net), $"cycle {cycle}, by phases: {design.NamesOf(net)}");
            }
        }
        Assert.True(conflict);
    }

    [Fact]
    public void WithIllegalMiddleLevelsOnTwoLevelPins_ItStaysInStep_AndNamesEveryKindOfCell()
    {
        Design design = Design.Elaborate(IllegalPins());
        CircuitSimulator gates = new CircuitSimulator(design);
        TransistorSimulator transistors = new TransistorSimulator(design);
        Random random = new Random(4);
        for (int cycle = 0; cycle < 100; cycle++)
        {
            foreach (string port in new[] { "S", "A" })
            {
                int value = random.Next(-1, 2);
                gates.Set(port, value);
                transistors.Set(port, value);
            }
            gates.Step();
            transistors.Step();
            Assert.Equal(gates.Get("Q"), transistors.Get("Q"));
        }
        transistors.Set("S", 0);
        transistors.Settle();
        IReadOnlyList<CellFault> faults = transistors.Faults();
        Assert.Equal(["driver", "mux", "r"], faults.Select((CellFault f) => f.Node.Path.Split('/')[^1]).Order());
        Assert.All(faults, (CellFault f) => Assert.NotEmpty(f.Problem));
        transistors.Set("S", 1);
        transistors.Settle();
        Assert.Empty(transistors.Faults());
    }

    [Fact]
    public void ASwitchedOffDriver_ShowsTheLevelOfTheBus()
    {
        Design design = Design.Elaborate(TwoDrivers());
        TransistorSimulator sim = new TransistorSimulator(design);
        InstanceNode second = Drivers(design)[1];
        Drive(sim, 1, 1, -1, -1);
        SwitchSolution state = sim.Inspect(second);
        Assert.Equal(NodeStatus.Floating, state.StatusOf(state.Circuit.Output));
        Assert.Equal(Level.Plus, state.LevelOf(state.Circuit.Output));
        Drive(sim, -1, 1, -1, -1);
        Assert.Equal(Level.Zero, sim.Inspect(second).LevelOf(state.Circuit.Output));
    }

    [Fact]
    public void ABusDriver_ShowsOnlyTheChargeThatReallyMoved()
    {
        Design design = Design.Elaborate(TwoDrivers());
        TransistorSimulator sim = new TransistorSimulator(design);
        InstanceNode[] drivers = Drivers(design);
        Drive(sim, 1, 1, -1, -1);
        sim.Settle();
        Assert.All(drivers, (InstanceNode d) => Assert.Empty(ElectronFlow.Of(sim.Inspect(d)).Paths));
        // The bus changes hands: + from the first driver, then - from the second.
        Drive(sim, -1, 1, 1, -1);
        ElectronFlow flow = ElectronFlow.Of(sim.Inspect(drivers[1]));
        FlowPath bus = Assert.Single(flow.Paths, (FlowPath p) => p.Node == flow.After.Circuit.Output);
        Assert.Equal((5.0, -5.0), (bus.FromVolts, bus.ToVolts));
        ElectronFlow released = ElectronFlow.Of(sim.Inspect(drivers[0]));
        Assert.DoesNotContain(released.Paths, (FlowPath p) => p.Node == released.After.Circuit.Output);
    }

    [Fact]
    public void AnInspectedFlipFlop_ShowsWhatMovedInEachClockPhase()
    {
        ModuleBuilder b = new ModuleBuilder("OneFlop");
        b.Output("Q", b.Reg("r", b.Input("D")));
        Design design = Design.Elaborate(b.Build());
        InstanceNode flop = design.FlopNodes[0];
        TransistorSimulator sim = new TransistorSimulator(design);
        sim.Set("D", -1);
        sim.Step();
        sim.Set("D", 1);
        sim.Settle();
        AssertMoves(sim, flop, [Level.Minus, Level.Minus], ["NTI(CLK)", "not NTI(CLK)", "master", "master inv"], ["slave", "Q"]);
        sim.AdvancePhase();
        AssertMoves(sim, flop, [Level.Plus, Level.Minus], ["NTI(CLK)", "not NTI(CLK)"], ["PTI(CLK)", "slave", "Q"]);
        sim.AdvancePhase();
        // The master flickers for a moment here: until the slave's feedback lets go, it pulls against the new trit.
        AssertMoves(sim, flop, [Level.Plus, Level.Plus], ["PTI(CLK)", "not PTI(CLK)", "slave", "Q"], ["NTI(CLK)", "not NTI(CLK)"]);
        sim.AdvancePhase();
        AssertMoves(sim, flop, [Level.Plus, Level.Plus], ["PTI(CLK)", "not PTI(CLK)"], ["NTI(CLK)", "master", "slave", "Q"]);
    }

    [Fact]
    public void ALoadedRegister_IsShownWithTheLoadedTrit_InEveryPhase()
    {
        ModuleBuilder b = new ModuleBuilder("LoadedFlop");
        b.Output("Q", b.Reg("r", b.Input("D"), b.Input("EN", 1, NetRole.Control, true)));
        Design design = Design.Elaborate(b.Build());
        TransistorSimulator sim = new TransistorSimulator(design);
        sim.Set("EN", -1);
        sim.Step();
        for (int phase = 0; phase < 8; phase++)
        {
            int value = (phase % 3) - 1;
            sim.WriteRegister("r", value);
            sim.Settle();
            SwitchSolution state = sim.Inspect(design.FlopNodes[0]);
            Assert.True(state.IsClean, state.Problem);
            Assert.Equal(Level.FromTrit(value), state.LevelOf(state.Circuit.Output));
            sim.AdvancePhase();
        }
    }

    private static void AssertMoves(TransistorSimulator sim, InstanceNode flop, byte[] masterAndQ, string[] moving, string[] still)
    {
        SwitchSolution state = sim.Inspect(flop);
        Assert.True(state.IsClean, state.Problem);
        Assert.Equal(masterAndQ[1], state.LevelOf(state.Circuit.Output));
        if (sim.Phase != ClockPhase.Low)
        {
            Assert.Equal(masterAndQ[0], state.LevelOf(state.Circuit.Node("master").Id));
        }
        HashSet<string> moved = ElectronFlow.Of(state).Paths.Select((FlowPath p) => state.Circuit.Nodes[p.Node].Name).ToHashSet();
        Assert.All(moving, (string name) => Assert.True(moved.Contains(name), $"{sim.Phase}: {name} should move, only {string.Join(", ", moved)} do"));
        Assert.All(still, (string name) => Assert.False(moved.Contains(name), $"{sim.Phase}: {name} should not move"));
    }

    private static void Drive(TransistorSimulator sim, int e1, int d1, int e2, int d2)
    {
        sim.Set("E1", e1);
        sim.Set("D1", d1);
        sim.Set("E2", e2);
        sim.Set("D2", d2);
        sim.Settle();
    }

    private static InstanceNode[] Drivers(Design design)
    {
        return TransistorSimulatorTests.Leaves(design.Root).Where((InstanceNode n) => n.Cell is TriStateDef).ToArray();
    }

    private static ModuleDef TwoDrivers()
    {
        ModuleBuilder b = new ModuleBuilder("TwoDrivers");
        b.Output("Q", b.TriStateBus("bus", 1,
            ("first", b.Input("E1", 1, NetRole.Control, true), b.Input("D1")),
            ("second", b.Input("E2", 1, NetRole.Control, true), b.Input("D2"))));
        return b.Build();
    }

    private static ModuleDef IllegalPins()
    {
        ModuleBuilder b = new ModuleBuilder("IllegalPins");
        Sig select = b.Input("S");
        Sig a = b.Input("A");
        Sig kept = b.Reg("r", a, select);
        Sig chosen = b.Gate(Gates.Mux2, "mux", select, a, kept);
        Sig bus = b.TriStateBus("bus", 1, ("driver", select, a));
        b.Output("Q", Sig.Concat(kept, chosen, bus));
        return b.Build();
    }

    private static ModuleDef MemoryOnABus()
    {
        MacroDef memory = new MacroDef("BusMemory",
            [
                new PortDef("A", PortDirection.In, 2),
                new PortDef("OE", PortDirection.In, 1, NetRole.Control, true),
                new PortDef("WE", PortDirection.In, 1, NetRole.Control, true),
                new PortDef("D", PortDirection.InOut, 3),
            ],
            ["WE", "D"]);
        ModuleBuilder b = new ModuleBuilder("MemoryOnABus");
        Sig bus = b.TriStateBus("bus", 3, ("cpu", b.Input("CE", 1, NetRole.Control, true), b.Input("X", 3)));
        b.Add(memory, "ram", ("A", b.Input("A", 2)), ("OE", b.Input("OE", 1, NetRole.Control, true)), ("WE", b.Input("WE", 1, NetRole.Control, true)), ("D", bus));
        b.Output("Q", b.Reg("r", b.Gate(Gates.Sti, "inv", bus)));
        return b.Build();
    }

    private sealed class BusMemory : IMacroBehavior
    {
        private readonly int[] _cells = new int[9];
        private MacroPins _pins = null!;

        public void Bind(MacroPins pins)
        {
            _pins = pins;
        }

        public void Evaluate()
        {
            if (_pins["OE"].Read() > 0)
            {
                _pins["D"].Drive(_cells[_pins["A"].Read() + 4]);
            }
            else
            {
                _pins["D"].Release();
            }
        }

        public void ClockEdge()
        {
            if (_pins["WE"].Read() > 0)
            {
                _cells[_pins["A"].Read() + 4] = _pins["D"].Read();
            }
        }
    }
}
