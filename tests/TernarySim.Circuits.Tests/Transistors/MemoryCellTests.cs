using TernarySim.Circuits.Transistors;

namespace TernarySim.Circuits.Tests.Transistors;

/// <summary>The cell of the memory chips: a loop that keeps a trit, a switch to write it and a switch to read it.</summary>
public sealed class MemoryCellTests
{
    private static readonly TransistorCircuit Circuit = TransistorLibrary.For(MemoryCell.Def);

    [Fact]
    public void AnyOrderOfReadsAndWrites_KeepsTheLastTritThatWasWritten()
    {
        Random random = new Random(5);
        SwitchSolution state = MemoryCell.Holding(Level.Zero);
        byte kept = Level.Zero;
        for (int i = 0; i < 2000; i++)
        {
            byte data = (byte)random.Next(3);
            bool stores = random.Next(3) == 0;
            bool open = random.Next(2) == 0;
            state = SwitchSolver.Solve(Circuit, MemoryCell.Inputs(data, stores, open), state);
            kept = stores ? data : kept;
            Assert.True(state.Problem is null, $"step {i}: {state.Problem}");
            Assert.Equal(kept, state.LevelOf(Circuit.Node(MemoryCell.Kept).Id));
            if (open)
            {
                Assert.Equal((NodeStatus.Driven, kept), (state.StatusOf(Circuit.Output), state.LevelOf(Circuit.Output)));
            }
            else
            {
                Assert.Equal(NodeStatus.Floating, state.StatusOf(Circuit.Output));
            }
        }
    }

    /// <summary>All 3 x 3 changes: whatever is in the loop, the new trit wins, and stays when the switch closes.</summary>
    [Fact]
    public void EveryTritCanReplaceEveryOther()
    {
        foreach (byte old in new[] { Level.Minus, Level.Zero, Level.Plus })
        {
            foreach (byte data in new[] { Level.Minus, Level.Zero, Level.Plus })
            {
                SwitchSolution writes = SwitchSolver.Solve(Circuit, MemoryCell.Inputs(data, true, false), MemoryCell.Holding(old));
                SwitchSolution after = SwitchSolver.Solve(Circuit, MemoryCell.Inputs(old, false, true), writes);
                Assert.True(writes.IsClean && after.IsClean, writes.Problem + after.Problem);
                Assert.Equal(data, after.LevelOf(Circuit.Output));
            }
        }
    }

    [Fact]
    public void ItHasTwentyTwoTransistors()
    {
        Assert.Equal(22, Circuit.Devices.Count);
        Assert.Equal("MEMCELL", MemoryCell.Def.Name);
        Assert.Equal(Circuit.Inputs.Select((int i) => Circuit.Nodes[i].Name), MemoryCell.Def.Ports.Take(5).Select((PortDef p) => p.Name));
    }
}
