using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Datapath;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Datapath;

public sealed class AluTests
{
    private static readonly Op[] Operations = Enumerable.Range((int)Op.Mov, Op.Pti - Op.Mov + 1).Select((int i) => (Op)i).Append(Op.Cns).Append(Op.Daa).Append(Op.Das).ToArray();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryOperation_MatchesTheReference(bool fastAdder)
    {
        CircuitSimulator sim = Probe.Simulate(Alu.Build(new AluOptions(fastAdder)));
        Random random = new Random(31);
        foreach (Op op in Operations)
        {
            foreach (int a in Probe.EdgeWords)
            {
                foreach (int src in Probe.EdgeWords)
                {
                    Check(sim, op, a, src, random.Next(-1, 2), random.Next(-1, 2));
                }
            }
            for (int i = 0; i < 500; i++)
            {
                Check(sim, op, Probe.RandomWord(random), Probe.RandomWord(random), random.Next(-1, 2), random.Next(-1, 2));
            }
        }
    }

    [Fact]
    public void AnAddition_LeavesTheLogicUnitAndTheShifterStill()
    {
        CircuitSimulator sim = Probe.Simulate(Alu.Build());
        sim.Set("OP", (int)Op.Add);
        sim.Set("A", 12345);
        sim.Set("B", -777);
        sim.Settle();
        byte[] before = Snapshot(sim);
        sim.Set("A", -9999999);
        sim.Set("B", 123456789);
        sim.Settle();
        Assert.Equal(before, Snapshot(sim));
    }

    private static byte[] Snapshot(CircuitSimulator sim)
    {
        List<byte> levels = new List<byte>();
        foreach (InstanceNode gate in sim.Design.Gates.Where((InstanceNode g) => g.Path.StartsWith("logic/") || g.Path.StartsWith("shifter/")))
        {
            levels.Add(sim.LevelOf(gate.PortNets("Y")[0]));
        }
        Assert.NotEmpty(levels);
        return levels.ToArray();
    }

    private static void Check(CircuitSimulator sim, Op op, int a, int src, int sign, int carry)
    {
        AluResult expected = Semantics.Alu(op, a, src, sign, carry);
        sim.Set("OP", (int)op);
        sim.Set("A", a);
        sim.Set("B", src);
        sim.Set("SIN", sign);
        sim.Set("CIN", carry);
        sim.Settle();
        string what = $"{op} a={a} src={src} sign={sign} carry={carry}";
        Assert.True(expected.Value == sim.Get("Y"), $"{what}: Y={sim.Get("Y")}, expected {expected.Value}");
        Assert.True(expected.S == sim.Get("S"), $"{what}: S={sim.Get("S")}, expected {expected.S}");
        Assert.True(expected.C == sim.Get("C"), $"{what}: C={sim.Get("C")}, expected {expected.C}");
    }
}
