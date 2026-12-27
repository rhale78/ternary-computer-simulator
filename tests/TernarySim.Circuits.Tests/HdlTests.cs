using TernarySim.Circuits;
using TernarySim.Core;

namespace TernarySim.Circuits.Tests;

public sealed class HdlTests
{
    [Fact]
    public void EveryLibraryGate_SimulatesItsOwnTruthTable()
    {
        foreach (GateDef gate in Gates.All)
        {
            ModuleBuilder b = new ModuleBuilder("Probe_" + gate.Name);
            Sig[] inputs = gate.InputNames.Select((string n) => b.Input(n)).ToArray();
            b.Output("Y", b.Gate(gate, "dut", inputs));
            CircuitSimulator sim = new CircuitSimulator(Design.Elaborate(b.Build()));
            int combinations = (int)Math.Pow(3, inputs.Length);
            for (int i = 0; i < combinations; i++)
            {
                int[] trits = new int[inputs.Length];
                int rest = i;
                for (int k = 0; k < trits.Length; k++)
                {
                    trits[k] = (rest % 3) - 1;
                    rest /= 3;
                    sim.Set(gate.InputNames[k], trits[k]);
                }
                sim.Settle();
                Assert.Equal(gate.Evaluate(trits), sim.Get("Y"));
            }
        }
    }

    [Fact]
    public void AVectorGate_WorksTritByTrit_AndBroadcastsASharedSelect()
    {
        ModuleBuilder b = new ModuleBuilder("VectorProbe");
        Sig select = b.Input("SEL");
        Sig n = b.Input("N", 18);
        Sig z = b.Input("Z", 18);
        Sig p = b.Input("P", 18);
        b.Output("Y", b.Gate(Gates.Mux3, "mux", select, n, z, p));
        CircuitSimulator sim = new CircuitSimulator(Design.Elaborate(b.Build()));
        sim.Set("N", -12345);
        sim.Set("Z", 777);
        sim.Set("P", 193710244);
        foreach ((int sel, int expected) in new[] { (-1, -12345), (0, 777), (1, 193710244) })
        {
            sim.Set("SEL", sel);
            sim.Settle();
            Assert.Equal(expected, sim.Get("Y"));
        }
    }

    [Fact]
    public void ARippleAdder_BuiltFromNestedModules_AddsLikeTheReference()
    {
        CircuitSimulator sim = new CircuitSimulator(Design.Elaborate(BuildAdder(18)));
        Random random = new Random(7);
        for (int i = 0; i < 500; i++)
        {
            int a = random.Next(-T3.WordMax, T3.WordMax + 1);
            int c = random.Next(-T3.WordMax, T3.WordMax + 1);
            int carryIn = random.Next(-1, 2);
            sim.Set("A", a);
            sim.Set("B", c);
            sim.Set("CIN", carryIn);
            sim.Settle();
            int expected = T3.Add(a, c, carryIn, out int carryOut);
            Assert.Equal(expected, sim.Get("S"));
            Assert.Equal(carryOut, sim.Get("COUT"));
        }
    }

    [Fact]
    public void ACounter_UsesRegistersWithFeedbackEnableAndReset()
    {
        ModuleBuilder b = new ModuleBuilder("Counter");
        Sig enable = b.Input("EN", 1, NetRole.Control, binary: true);
        Sig count = b.Wire("count", 9);
        ModuleInstance adder = b.Add(BuildAdder(9), "inc", ("A", count), ("B", b.Const(1, 9)), ("CIN", b.Const(0, 1)));
        b.Drive(count, b.Reg("countReg", adder["S"], enable, resetTo: 0));
        b.Output("Q", count);
        CircuitSimulator sim = new CircuitSimulator(Design.Elaborate(b.Build()));
        sim.Set("RST", 1);
        sim.Set("EN", 1);
        sim.Step();
        Assert.Equal(0, sim.Get("Q"));
        sim.Set("RST", -1);
        for (int i = 1; i <= 5; i++)
        {
            sim.Step();
            Assert.Equal(i, sim.Get("Q"));
        }
        sim.Set("EN", -1);
        sim.Step();
        Assert.Equal(5, sim.Get("Q"));
        sim.WriteRegister("countReg", 9841);
        sim.Set("EN", 1);
        sim.Step();
        Assert.Equal(-9841, sim.Get("Q"));
    }

    [Fact]
    public void ATriStateBus_ResolvesDrivers_AndReportsFloatingAndConflict()
    {
        ModuleBuilder b = new ModuleBuilder("BusProbe");
        Sig e1 = b.Input("E1", 1, NetRole.Control, binary: true);
        Sig e2 = b.Input("E2", 1, NetRole.Control, binary: true);
        Sig d1 = b.Input("D1", 9);
        Sig d2 = b.Input("D2", 9);
        Sig bus = b.TriStateBus("bus", 9, ("first", e1, d1), ("second", e2, d2));
        b.Output("Q", bus);
        CircuitSimulator sim = new CircuitSimulator(Design.Elaborate(b.Build()));
        sim.Set("D1", 111);
        sim.Set("D2", -222);
        sim.Set("E1", 1);
        sim.Set("E2", -1);
        sim.Settle();
        Assert.Equal(111, sim.Get("Q"));
        sim.Set("E1", -1);
        sim.Set("E2", 1);
        sim.Settle();
        Assert.Equal(-222, sim.Get("Q"));
        sim.Set("E2", -1);
        sim.Settle();
        Assert.Equal(0, sim.Get("Q"));
        Assert.All(sim.Levels("Q"), (byte level) => Assert.Equal(Level.Floating, level));
        sim.Set("E1", 1);
        sim.Set("E2", 1);
        sim.Settle();
        Assert.Contains(Level.Conflict, sim.Levels("Q"));
    }

    /// <summary>A bus whose drivers are all off stands at 0 V where resistors hold it, and floats where there are none.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnIdleBus_StandsAtZero_WhereResistorsHoldIt(bool transistors)
    {
        PassiveDef strip = new PassiveDef("STRIP", "resistor", "4 × 2.2 kΩ", [new PortDef("LINES", PortDirection.InOut, 4), new PortDef("ZERO", PortDirection.In, 1, NetRole.Power)])
        {
            PullsToZero = "LINES",
        };
        ModuleBuilder b = new ModuleBuilder("IdleProbe");
        Sig enable = b.Input("E", 1, NetRole.Control, binary: true);
        Sig other = b.Input("E2", 1, NetRole.Control, binary: true);
        Sig bus = b.TriStateBus("bus", 9, ("first", enable, b.Input("D", 9)), ("second", other, b.Input("D2", 9)));
        b.Add(strip, "rn", ("LINES", bus[0..4]), ("ZERO", b.Input("GROUND")));
        b.Output("Q", bus);
        Design design = Design.Elaborate(b.Build());
        ICircuitSimulator sim = transistors ? new TernarySim.Circuits.Transistors.TransistorSimulator(design) : new CircuitSimulator(design);
        byte zero = Level.Zero;
        byte open = Level.Floating;
        sim.Set("E", 1);
        sim.Set("E2", -1);
        sim.Set("D", 9841);
        sim.Settle();
        Assert.All(sim.Levels("Q"), (byte level) => Assert.Equal(Level.Plus, level));
        sim.Set("E", -1);
        sim.Settle();
        Assert.Equal([zero, zero, zero, zero, open, open, open, open, open], sim.Levels("Q"));
        sim.Set("E", 1);
        sim.Set("E2", 1);
        sim.Set("D2", 0);
        sim.Settle();
        Assert.All(sim.Levels("Q"), (byte level) => Assert.Equal(Level.Conflict, level));
    }

    [Fact]
    public void AMacro_ReadsCombinationally_AndWritesOnTheClockEdge()
    {
        MacroDef ram = new MacroDef("TestRam",
            [
                new PortDef("A", PortDirection.In, 3, NetRole.Address),
                new PortDef("DI", PortDirection.In, 9),
                new PortDef("WE", PortDirection.In, 1, NetRole.Control, Binary: true),
                new PortDef("DO", PortDirection.Out, 9),
            ],
            sampledInputs: ["DI", "WE"]);
        ModuleBuilder b = new ModuleBuilder("MacroProbe");
        ModuleInstance ramInstance = b.Add(ram, "ram", ("A", b.Input("A", 3)), ("DI", b.Input("DI", 9)), ("WE", b.Input("WE")));
        b.Output("DO", ramInstance["DO"]);
        Design design = Design.Elaborate(b.Build());
        CircuitSimulator sim = new CircuitSimulator(design, (InstanceNode node) => new TestRamBehavior());
        sim.Set("A", 5);
        sim.Set("DI", 1234);
        sim.Set("WE", 1);
        sim.Settle();
        Assert.Equal(0, sim.Get("DO"));
        sim.Step();
        Assert.Equal(1234, sim.Get("DO"));
        sim.Set("A", -5);
        sim.Settle();
        Assert.Equal(0, sim.Get("DO"));
    }

    [Fact]
    public void ACombinationalLoop_IsReportedWithThePathInvolved()
    {
        ModuleBuilder b = new ModuleBuilder("Loop");
        Sig loop = b.Wire("loop", 1);
        b.Drive(loop, b.Gate(Gates.Sti, "inverter", loop));
        b.Output("Y", loop);
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Design.Elaborate(b.Build()));
        Assert.Contains("inverter", error.Message);
    }

    [Fact]
    public void AnUndrivenInput_IsReportedByName()
    {
        ModuleBuilder b = new ModuleBuilder("Undriven");
        Sig floating = b.Wire("nobodyDrivesMe", 1);
        b.Output("Y", b.Gate(Gates.Sti, "inverter", floating));
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Design.Elaborate(b.Build()));
        Assert.Contains("nobodyDrivesMe", error.Message);
    }

    [Fact]
    public void TheInstanceTree_IsAddressableByPath()
    {
        Design design = Design.Elaborate(BuildAdder(18));
        InstanceNode slice = design.Find("fa3");
        Assert.Equal("FullAdder", slice.Cell.Name);
        Assert.NotEmpty(slice.Children);
        Assert.Equal("fa3/" + slice.Children[0].Name, slice.Children[0].Path);
        Assert.True(design.GateCount >= 18 * 5);
    }

    [Fact]
    public void LogicDepth_IsTheLongestGateChain()
    {
        Assert.True(Design.Elaborate(BuildAdder(18)).Depth > Design.Elaborate(BuildAdder(9)).Depth);
    }

    internal static ModuleDef BuildFullAdder()
    {
        ModuleBuilder b = new ModuleBuilder("FullAdder");
        Sig a = b.Input("A");
        Sig c = b.Input("B");
        Sig carryIn = b.Input("CIN");
        Sig half = b.Gate(Gates.Sum, "sum1", a, c);
        Sig carry1 = b.Gate(Gates.Cons, "carry1", a, c);
        Sig sum = b.Gate(Gates.Sum, "sum2", half, carryIn);
        Sig carry2 = b.Gate(Gates.Cons, "carry2", half, carryIn);
        b.Output("S", sum);
        b.Output("COUT", b.Gate(Gates.Any, "merge", carry1, carry2));
        return b.Build();
    }

    internal static ModuleDef BuildAdder(int width)
    {
        ModuleDef fullAdder = BuildFullAdder();
        ModuleBuilder b = new ModuleBuilder("RippleAdder" + width);
        Sig a = b.Input("A", width);
        Sig c = b.Input("B", width);
        Sig carry = b.Input("CIN");
        List<Sig> sums = new List<Sig>();
        for (int i = 0; i < width; i++)
        {
            ModuleInstance fa = b.Add(fullAdder, "fa" + i, ("A", a[i]), ("B", c[i]), ("CIN", carry));
            sums.Add(fa["S"]);
            carry = fa["COUT"];
        }
        b.Output("S", Sig.Concat(sums));
        b.Output("COUT", carry);
        return b.Build();
    }

    private sealed class TestRamBehavior : IMacroBehavior
    {
        private readonly int[] _cells = new int[27];
        private MacroPort _address = null!;
        private MacroPort _dataIn = null!;
        private MacroPort _writeEnable = null!;
        private MacroPort _dataOut = null!;

        public void Bind(MacroPins pins)
        {
            _address = pins["A"];
            _dataIn = pins["DI"];
            _writeEnable = pins["WE"];
            _dataOut = pins["DO"];
        }

        public void Evaluate()
        {
            _dataOut.Drive(_cells[_address.Read() + 13]);
        }

        public void ClockEdge()
        {
            if (_writeEnable.Read() > 0)
            {
                _cells[_address.Read() + 13] = _dataIn.Read();
            }
        }
    }
}
