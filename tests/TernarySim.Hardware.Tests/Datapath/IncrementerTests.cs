using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Hardware.Cpu;

namespace TernarySim.Hardware.Tests.Datapath;

public sealed class IncrementerTests
{
    private static int Largest(int width)
    {
        return ((int)Math.Pow(3, width) - 1) / 2;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(7)]
    [InlineData(8)]
    public void EveryNumber_GoesUpByOne(int width)
    {
        CircuitSimulator sim = new CircuitSimulator(Design.Elaborate(Wiring.Incrementer(width)));
        for (int number = -Largest(width); number <= Largest(width); number++)
        {
            Check(sim, width, number);
        }
    }

    [Theory]
    [InlineData(13)]
    [InlineData(17)]
    [InlineData(18)]
    public void WideNumbers_GoUpByOne_HoweverFarTheCarryRuns(int width)
    {
        CircuitSimulator sim = new CircuitSimulator(Design.Elaborate(Wiring.Incrementer(width)));
        Random random = new Random(3);
        for (int plus = 0; plus <= width; plus++)
        {
            // The lowest trits are all +, the ones above are anything.
            int unit = (int)Math.Pow(3, plus);
            for (int i = 0; i < 40; i++)
            {
                int above = plus == width ? 0 : random.Next(-Largest(width - plus), Largest(width - plus) + 1);
                Check(sim, width, Largest(plus) + (unit * above));
            }
        }
    }

    [Theory]
    [InlineData(13, 7)]
    [InlineData(17, 8)]
    public void TheCarry_SkipsWholeBlocks(int width, int gates)
    {
        TimingReport report = TimingAnalysis.Run(Design.Elaborate(Wiring.Incrementer(width)));
        Assert.True(report.CriticalPath.Count <= gates, string.Join(" ", report.CriticalPath.Select((TimingStep s) => s.Node.Path)));
    }

    private static void Check(CircuitSimulator sim, int width, int number)
    {
        sim.Set("A", number);
        sim.Settle();
        Assert.Equal(number == Largest(width) ? -Largest(width) : number + 1, sim.Get("S"));
    }
}
