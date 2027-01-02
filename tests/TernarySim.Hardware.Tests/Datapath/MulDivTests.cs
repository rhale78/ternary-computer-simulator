using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Datapath;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Datapath;

public sealed class MulDivTests
{
    private static readonly Op[] Operations = [Op.Mul, Op.Mulh, Op.Div, Op.Mod, Op.Mulw, Op.Divm];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryOperation_MatchesTheReference(bool fastAdder)
    {
        CircuitSimulator sim = Probe.Simulate(MulDiv.Build(fastAdder));
        Random random = new Random(41);
        foreach (Op op in Operations)
        {
            foreach (int a in Probe.EdgeWords)
            {
                foreach (int src in Probe.EdgeWords)
                {
                    Check(sim, op, a, src);
                }
            }
            for (int i = 0; i < 400; i++)
            {
                Check(sim, op, Probe.RandomWord(random), Probe.RandomWord(random));
            }
        }
    }

    [Fact]
    public void SmallDivisions_AreRightForEveryPair_IncludingHalfwayCases()
    {
        CircuitSimulator sim = Probe.Simulate(MulDiv.Build());
        for (int a = -28; a <= 28; a++)
        {
            for (int src = -14; src <= 14; src++)
            {
                Check(sim, Op.Div, a, src);
                Check(sim, Op.Mod, a, src);
            }
        }
        // Even divisors of numbers just around half multiples stress the choice between two equally near digits.
        Random random = new Random(43);
        for (int i = 0; i < 1500; i++)
        {
            int half = random.Next(1, T3.Pow3(random.Next(1, 16)));
            int a = (half * random.Next(-13, 14)) + random.Next(-2, 3);
            Check(sim, i % 2 == 0 ? Op.Div : Op.Mod, a, 2 * half * (random.Next(2) == 0 ? 1 : -1));
        }
    }

    [Fact]
    public void Operands_AreOnlyNeededInTheFirstCycle()
    {
        CircuitSimulator sim = Probe.Simulate(MulDiv.Build());
        sim.Set("OP", (int)Op.Mod);
        sim.Set("A", 1000003);
        sim.Set("B", 1234);
        sim.Set("START", 1);
        sim.Step();
        sim.Set("A", 5);
        sim.Set("B", 0);
        sim.Settle();
        while (sim.Get("DONE") < 0)
        {
            Assert.True(sim.Cycle < 30);
            sim.Step();
        }
        Assert.Equal(1000003 % 1234, sim.Get("Y"));
    }

    [Fact]
    public void WithoutStart_ItStaysIdle_AndDroppingStartAbandonsTheWork()
    {
        CircuitSimulator sim = Probe.Simulate(MulDiv.Build());
        for (int i = 0; i < 40; i++)
        {
            sim.Step();
            Assert.Equal(-1, sim.Get("DONE"));
        }
        sim.Set("OP", (int)Op.Mul);
        sim.Set("A", 99);
        sim.Set("B", 98);
        sim.Set("START", 1);
        for (int i = 0; i < 7; i++)
        {
            sim.Step();
        }
        sim.Set("START", -1);
        sim.Step();
        Check(sim, Op.Mul, 12, 13);
    }

    private static void Check(CircuitSimulator sim, Op op, int a, int src)
    {
        AluResult expected = op is Op.Mulw or Op.Divm ? Semantics.Pair(op, a, src).Second : Semantics.Alu(op, a, src, 0, 0);
        sim.Set("OP", (int)op);
        sim.Set("A", a);
        sim.Set("B", src);
        sim.Set("START", 1);
        sim.Settle();
        int cycles = 1;
        while (sim.Get("DONE") < 0)
        {
            Assert.True(cycles < 24, "DONE never came.");
            Assert.Equal(-1, sim.Get("ZERODIV"));
            sim.Step();
            cycles++;
        }
        string what = $"{op} a={a} src={src}";
        Assert.True((expected.DivideByZero ? 1 : -1) == sim.Get("ZERODIV"), $"{what}: ZERODIV={sim.Get("ZERODIV")}");
        if (!expected.DivideByZero)
        {
            Assert.True(expected.Value == sim.Get("Y"), $"{what}: Y={sim.Get("Y")}, expected {expected.Value}");
            Assert.True(expected.S == sim.Get("S"), $"{what}: S={sim.Get("S")}, expected {expected.S}");
            Assert.True(expected.C == sim.Get("C"), $"{what}: C={sim.Get("C")}, expected {expected.C}");
            if (op is Op.Mulw or Op.Divm)
            {
                int half = Semantics.Pair(op, a, src).First;
                Assert.True(half == sim.Get("OTHER"), $"{what}: OTHER={sim.Get("OTHER")}, expected {half}");
            }
        }
        sim.Step();
    }
}
