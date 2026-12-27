using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Datapath;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Datapath;

public sealed class AdderTests
{
    public static TheoryData<bool, int> Shapes => new TheoryData<bool, int>
    {
        { false, 1 }, { false, 3 }, { true, 1 }, { true, 2 }, { true, 3 }, { true, 4 },
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void NarrowAdders_AreRightForEveryInput(bool select, int width)
    {
        CircuitSimulator sim = Probe.Simulate(select ? Adders.Select(width) : Adders.Ripple(width));
        int mod = T3.Pow3(width);
        int max = (mod - 1) / 2;
        for (int a = -max; a <= max; a++)
        {
            for (int c = -max; c <= max; c++)
            {
                for (int carry = -1; carry <= 1; carry++)
                {
                    CheckSum(sim, a, c, carry, mod, max);
                }
            }
        }
    }

    [Theory]
    [InlineData(false, 9)]
    [InlineData(true, 9)]
    [InlineData(false, 18)]
    [InlineData(true, 18)]
    public void WideAdders_AreRightForEdgeAndRandomInputs(bool select, int width)
    {
        CircuitSimulator sim = Probe.Simulate(select ? Adders.Select(width) : Adders.Ripple(width));
        int mod = T3.Pow3(width);
        int max = (mod - 1) / 2;
        foreach (int a in Probe.EdgeWords.Where((int w) => Math.Abs(w) <= max))
        {
            foreach (int c in Probe.EdgeWords.Where((int w) => Math.Abs(w) <= max))
            {
                CheckSum(sim, a, c, 0, mod, max);
                CheckSum(sim, a, c, 1, mod, max);
                CheckSum(sim, a, c, -1, mod, max);
            }
        }
        Random random = new Random(5);
        for (int i = 0; i < 1000; i++)
        {
            CheckSum(sim, random.Next(-max, max + 1), random.Next(-max, max + 1), random.Next(-1, 2), mod, max);
        }
    }

    [Fact]
    public void TheSelectAdder_HasAMuchShorterLongestPath()
    {
        Assert.True(Design.Elaborate(Adders.Select(18)).Depth * 2 < Design.Elaborate(Adders.Ripple(18)).Depth);
    }

    [Fact]
    public void Words_FindSignZeroAndTheSignOfASum()
    {
        CircuitSimulator sign = Probe.Simulate(Words.Sign());
        CircuitSimulator zero = Probe.Simulate(Words.IsZero());
        CircuitSimulator sumSign = Probe.Simulate(Words.SumSign());
        Random random = new Random(9);
        List<int> words = [.. Probe.EdgeWords, .. Enumerable.Range(0, 60).Select((int _) => Probe.RandomWord(random))];
        for (int i = 0; i < 18; i++)
        {
            words.Add(T3.Pow3(i));
            words.Add(-T3.Pow3(i));
        }
        foreach (int a in words)
        {
            sign.Set("A", a);
            sign.Settle();
            Assert.Equal(Math.Sign(a), sign.Get("S"));
            zero.Set("A", a);
            zero.Settle();
            Assert.Equal(a == 0 ? 1 : -1, zero.Get("Z"));
            sumSign.Set("A", a);
            foreach (int c in words)
            {
                sumSign.Set("B", c);
                sumSign.Settle();
                Assert.Equal(Math.Sign(a + c), sumSign.Get("S"));
            }
        }
    }

    [Fact]
    public void Conditions_MatchTheReference_ForEveryInput()
    {
        CircuitSimulator sim = Probe.Simulate(Conditions.Build());
        for (int cc = -4; cc <= 4; cc++)
        {
            for (int s = -1; s <= 1; s++)
            {
                for (int c = -1; c <= 1; c++)
                {
                    sim.Set("CC", cc);
                    sim.Set("S", s);
                    sim.Set("C", c);
                    sim.Settle();
                    Assert.Equal(Semantics.Holds((Cond)cc, s, c) ? 1 : -1, sim.Get("YES"));
                }
            }
        }
    }

    private static void CheckSum(CircuitSimulator sim, int a, int c, int carry, int mod, int max)
    {
        sim.Set("A", a);
        sim.Set("B", c);
        sim.Set("CIN", carry);
        sim.Settle();
        int sum = a + c + carry;
        int carryOut = sum > max ? 1 : sum < -max ? -1 : 0;
        Assert.Equal(carryOut, sim.Get("COUT"));
        Assert.Equal(sum - (carryOut * mod), sim.Get("S"));
    }
}
