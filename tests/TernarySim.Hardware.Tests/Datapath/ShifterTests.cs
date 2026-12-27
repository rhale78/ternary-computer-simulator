using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Datapath;

namespace TernarySim.Hardware.Tests.Datapath;

public sealed class ShifterTests
{
    [Fact]
    public void EveryCount_ShiftsAndRotatesLikeTheReference()
    {
        CircuitSimulator sim = Probe.Simulate(Shifter.Barrel());
        Random random = new Random(21);
        int[] words = [.. Probe.EdgeWords, .. Enumerable.Range(0, 40).Select((int _) => Probe.RandomWord(random))];
        foreach (int word in words)
        {
            sim.Set("A", word);
            for (int count = -13; count <= 13; count++)
            {
                sim.Set("N", count);
                Assert.Equal(T3.Shl(word, count), Run(sim, -1, -1));
                Assert.Equal(T3.Shr(word, count), Run(sim, 1, -1));
                Assert.Equal(T3.Rol(word, count), Run(sim, -1, 1));
                Assert.Equal(T3.Rol(word, -count), Run(sim, 1, 1));
            }
        }
    }

    private static int Run(CircuitSimulator sim, int right, int rotate)
    {
        sim.Set("RIGHT", right);
        sim.Set("ROT", rotate);
        sim.Settle();
        return sim.Get("Y");
    }
}
