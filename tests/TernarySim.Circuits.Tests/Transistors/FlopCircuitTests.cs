using TernarySim.Circuits.Transistors;

namespace TernarySim.Circuits.Tests.Transistors;

public sealed class FlopCircuitTests
{
    public static TheoryData<bool, int?> Variants
    {
        get
        {
            TheoryData<bool, int?> data = new TheoryData<bool, int?>();
            foreach (bool enable in new[] { false, true })
            {
                foreach (int? reset in new int?[] { null, -1, 0, 1 })
                {
                    data.Add(enable, reset);
                }
            }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void ThroughRandomCycles_ItStoresOnTheRisingClock_AndEveryPhaseIsClean(bool enable, int? resetTo)
    {
        FlopDef flop = Flops.Get(enable, resetTo);
        TransistorCircuit circuit = TransistorLibrary.For(flop);
        Random random = new Random(3);
        SwitchSolution? state = null;
        byte expected = Level.Floating;
        for (int cycle = 0; cycle < 200; cycle++)
        {
            byte d = (byte)random.Next(3);
            byte en = cycle > 0 && random.Next(2) == 0 ? Level.Minus : Level.Plus;
            byte rst = cycle > 0 && random.Next(4) == 0 ? Level.Plus : Level.Minus;
            byte before = expected;
            expected = resetTo.HasValue && rst == Level.Plus
                ? Level.FromTrit(resetTo.Value)
                : enable && en != Level.Plus ? expected : d;
            foreach ((byte clock, byte wanted) in new[] { (Level.Minus, before), (Level.Zero, before), (Level.Plus, expected), (Level.Zero, expected) })
            {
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
                state = SwitchSolver.Solve(circuit, inputs.ToArray(), state);
                Assert.True(state.IsClean, $"cycle {cycle}, clock {clock}: {state.Problem}");
                if (wanted != Level.Floating)
                {
                    Assert.Equal(wanted, state.LevelOf(circuit.Output));
                }
            }
        }
    }

    [Fact]
    public void WhileTheClockIsPlusOrZero_ANewInputDoesNotGetThrough()
    {
        TransistorCircuit circuit = TransistorLibrary.For(Flops.Get(false, null));
        SwitchSolution state = SwitchSolver.Solve(circuit, [Level.Plus, Level.Minus]);
        state = SwitchSolver.Solve(circuit, [Level.Plus, Level.Zero], state);
        state = SwitchSolver.Solve(circuit, [Level.Minus, Level.Zero], state);
        Assert.Equal(Level.Plus, state.LevelOf(circuit.Node("master").Id));
        state = SwitchSolver.Solve(circuit, [Level.Minus, Level.Plus], state);
        Assert.Equal(Level.Plus, state.LevelOf(circuit.Output));
        state = SwitchSolver.Solve(circuit, [Level.Zero, Level.Plus], state);
        Assert.Equal(Level.Plus, state.LevelOf(circuit.Output));
    }

    [Theory]
    [InlineData(false, null, 48)]
    [InlineData(true, null, 58)]
    [InlineData(true, 0, 63)]
    public void DeviceCounts_FollowFromTheParts(bool enable, int? resetTo, int expected)
    {
        Assert.Equal(expected, TransistorLibrary.For(Flops.Get(enable, resetTo)).Devices.Count);
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void TheEdgeModel_AgreesWithTheRules(bool enable, int? resetTo)
    {
        FlopDef flop = Flops.Get(enable, resetTo);
        FlopModel model = FlopModel.For(flop);
        for (byte d = 0; d < 3; d++)
        {
            for (byte q = 0; q < 3; q++)
            {
                foreach (byte en in new[] { Level.Minus, Level.Plus })
                {
                    foreach (byte rst in new[] { Level.Minus, Level.Plus })
                    {
                        int wanted = resetTo.HasValue && rst == Level.Plus ? resetTo.Value + 1 : enable && en != Level.Plus ? q : d;
                        Assert.Equal(wanted, model.Next(FlopModel.Key(d, en, rst, q)));
                    }
                }
            }
        }
    }
}
