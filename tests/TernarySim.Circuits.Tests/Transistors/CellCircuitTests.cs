using TernarySim.Circuits.Transistors;

namespace TernarySim.Circuits.Tests.Transistors;

public sealed class CellCircuitTests
{
    public static TheoryData<string> GateNames => new TheoryData<string>(Gates.All.Select((GateDef g) => g.Name));

    [Theory]
    [MemberData(nameof(GateNames))]
    public void EveryLegalInput_GivesTheTableLevel_FullyDriven_WithoutSteadyCurrent(string name)
    {
        GateDef gate = Gate(name);
        TransistorCircuit circuit = TransistorLibrary.For(gate);
        for (int index = 0; index < gate.Table.Length; index++)
        {
            byte[] inputs = Inputs(gate, index);
            if (!IsLegal(gate, inputs))
            {
                continue;
            }
            SwitchSolution solution = SwitchSolver.Solve(circuit, inputs);
            string where = $"{name}({string.Join(",", inputs)})";
            Assert.True(solution.IsClean, $"{where}: {solution.Problem}");
            Assert.True(gate.Table[index] == solution.LevelOf(circuit.Output), $"{where} gives {solution.LevelOf(circuit.Output)}");
        }
    }

    [Theory]
    [MemberData(nameof(GateNames))]
    public void TheResult_DoesNotDependOnWhatCameBefore(string name)
    {
        GateDef gate = Gate(name);
        TransistorCircuit circuit = TransistorLibrary.For(gate);
        int[] legal = Enumerable.Range(0, gate.Table.Length).Where((int i) => IsLegal(gate, Inputs(gate, i))).ToArray();
        foreach (int before in legal)
        {
            SwitchSolution first = SwitchSolver.Solve(circuit, Inputs(gate, before));
            foreach (int after in legal)
            {
                SwitchSolution second = SwitchSolver.Solve(circuit, Inputs(gate, after), first);
                Assert.True(second.IsClean, $"{name} {before}->{after}: {second.Problem}");
                Assert.Equal(gate.Table[after], second.LevelOf(circuit.Output));
            }
        }
    }

    [Theory]
    [InlineData("NTI", 2)]
    [InlineData("PTI", 2)]
    [InlineData("INV", 2)]
    [InlineData("STI", 8)]
    [InlineData("BUF", 8)]
    [InlineData("NAND2", 4)]
    [InlineData("NOR2", 4)]
    [InlineData("AND2", 6)]
    [InlineData("OR3", 8)]
    [InlineData("XOR2", 12)]
    [InlineData("MUX3", 16)]
    [InlineData("MUX2", 6)]
    [InlineData("GATE0", 5)]
    public void KnownCells_HaveTheTextbookNumberOfDevices(string name, int expected)
    {
        Assert.Equal(expected, TransistorLibrary.For(Gate(name)).Devices.Count);
    }

    [Fact]
    public void SynthesisedCells_StaySmall()
    {
        foreach (GateDef gate in Gates.All)
        {
            Assert.InRange(TransistorLibrary.For(gate).Devices.Count, 2, 36);
        }
    }

    [Fact]
    public void ABinaryInverter_WithAnIllegalZero_ShortsTheSupply()
    {
        TransistorCircuit circuit = TransistorLibrary.For(Gates.Inv);
        SwitchSolution solution = SwitchSolver.Solve(circuit, [Level.Zero]);
        Assert.False(solution.IsClean);
        Assert.Equal(2, Assert.Single(solution.SteadyPaths).Devices.Count);
        Assert.Equal(NodeStatus.Fighting, solution.StatusOf(circuit.Output));
        Assert.Equal(0.0, solution.VoltsOf(circuit.Output));
    }

    [Fact]
    public void ABinaryGate_WithAnIllegalZero_StillSettlesAtItsTableLevel()
    {
        foreach (GateDef gate in Gates.All.Where((GateDef g) => g.Binary))
        {
            TransistorCircuit circuit = TransistorLibrary.For(gate);
            for (int index = 0; index < gate.Table.Length; index++)
            {
                SwitchSolution solution = SwitchSolver.Solve(circuit, Inputs(gate, index));
                Assert.True(solution.Settled);
                Assert.True(gate.Table[index] == solution.LevelOf(circuit.Output), $"{gate.Name} {index}");
            }
        }
    }

    [Fact]
    public void ASingleNDevice_CannotPassAFullPlus_AndThatIsAFault()
    {
        CircuitBuilder b = new CircuitBuilder();
        int gate = b.Input("G");
        int data = b.Input("A");
        int output = b.Output("Y");
        b.PassSingle(output, data, SwitchSpec.N(gate, "G is +"));
        TransistorCircuit circuit = b.Build("BadPass");
        SwitchSolution plus = SwitchSolver.Solve(circuit, [Level.Plus, Level.Plus]);
        Assert.Equal(NodeStatus.Weak, plus.StatusOf(output));
        Assert.Equal(2.5, plus.VoltsOf(output));
        Assert.False(plus.IsClean);
        SwitchSolution minus = SwitchSolver.Solve(circuit, [Level.Plus, Level.Minus]);
        Assert.True(minus.IsClean, minus.Problem);
    }

    [Fact]
    public void TheBusDriver_LetsGo_AndTheWireKeepsItsCharge()
    {
        TransistorCircuit circuit = TransistorLibrary.For(Gates.TriState);
        foreach (byte data in new[] { Level.Minus, Level.Zero, Level.Plus })
        {
            SwitchSolution on = SwitchSolver.Solve(circuit, [Level.Plus, data]);
            Assert.True(on.IsClean, on.Problem);
            Assert.Equal(data, on.LevelOf(circuit.Output));
            SwitchSolution off = SwitchSolver.Solve(circuit, [Level.Minus, data], on);
            Assert.Equal(NodeStatus.Floating, off.StatusOf(circuit.Output));
            Assert.Equal(data, off.LevelOf(circuit.Output));
            SwitchSolution later = SwitchSolver.Solve(circuit, [Level.Minus, Level.Zero], off);
            Assert.Equal(data, later.LevelOf(circuit.Output));
        }
    }

    [Fact]
    public void AnyThreeInputTable_CanBeSynthesised()
    {
        Random random = new Random(11);
        for (int n = 0; n < 40; n++)
        {
            int[] table = Enumerable.Range(0, 27).Select((int _) => random.Next(-1, 2)).ToArray();
            GateDef gate = new GateDef("RND" + n, "custom", ["A", "B", "C"], (int[] t) => table[t[0] + 1 + (3 * (t[1] + 1)) + (9 * (t[2] + 1))]);
            TransistorCircuit circuit = NetworkSynthesizer.Build(gate);
            for (int index = 0; index < 27; index++)
            {
                SwitchSolution solution = SwitchSolver.Solve(circuit, Inputs(gate, index));
                Assert.True(solution.IsClean, solution.Problem);
                Assert.Equal(gate.Table[index], solution.LevelOf(circuit.Output));
            }
        }
    }

    [Fact]
    public void Constants_HaveNoCircuit()
    {
        Assert.False(TransistorLibrary.TryFor(new ConstDef(1, 3), out TransistorCircuit? _));
    }

    internal static GateDef Gate(string name)
    {
        return Gates.All.First((GateDef g) => g.Name == name);
    }

    internal static byte[] Inputs(GateDef gate, int index)
    {
        byte[] levels = new byte[gate.InputNames.Count];
        for (int i = 0; i < levels.Length; i++)
        {
            levels[i] = (byte)(index % 3);
            index /= 3;
        }
        return levels;
    }

    internal static bool IsLegal(GateDef gate, byte[] inputs)
    {
        return !inputs.Where((byte level, int i) => gate.Port(gate.InputNames[i]).Binary && level == Level.Zero).Any();
    }
}
