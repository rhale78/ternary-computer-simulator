using TernarySim.Circuits;
using TernarySim.Hardware.Datapath;

namespace TernarySim.Hardware.Tests.Datapath;

public sealed class RegisterFileTests
{
    [Fact]
    public void RandomTraffic_MatchesAPlainArray_IncludingBypassAndPriority()
    {
        CircuitSimulator sim = Probe.Simulate(RegisterFile.Build());
        int[] expected = new int[9];
        Random random = new Random(11);
        for (int cycle = 0; cycle < 3000; cycle++)
        {
            int write1 = (random.Next(2) * 2) - 1;
            int write2 = (random.Next(2) * 2) - 1;
            int target1 = random.Next(-4, 5);
            int target2 = random.Next(3) == 0 ? target1 : random.Next(-4, 5);
            int data1 = Probe.RandomWord(random);
            int data2 = Probe.RandomWord(random);
            int read1 = random.Next(2) == 0 ? target1 : random.Next(-4, 5);
            int read2 = random.Next(2) == 0 ? target2 : random.Next(-4, 5);
            sim.Set("WE1", write1);
            sim.Set("WA1", target1);
            sim.Set("WD1", data1);
            sim.Set("WE2", write2);
            sim.Set("WA2", target2);
            sim.Set("WD2", data2);
            sim.Set("RA1", read1);
            sim.Set("RA2", read2);
            sim.Settle();
            if (write2 > 0)
            {
                expected[target2 + 4] = data2;
            }
            if (write1 > 0)
            {
                expected[target1 + 4] = data1;
            }
            Assert.Equal(expected[read1 + 4], sim.Get("RD1"));
            Assert.Equal(expected[read2 + 4], sim.Get("RD2"));
            sim.Step();
        }
    }

    [Fact]
    public void Registers_AreReachableByName_AndResetToZero()
    {
        CircuitSimulator sim = Probe.Simulate(RegisterFile.Build());
        for (int i = 0; i < 9; i++)
        {
            sim.WriteRegister(RegisterFile.RegisterNames[i], 1000 + i);
        }
        for (int i = 0; i < 9; i++)
        {
            sim.Set("RA1", i - 4);
            sim.Set("RA2", 4 - i);
            sim.Settle();
            Assert.Equal(1000 + i, sim.Get("RD1"));
            Assert.Equal(1008 - i, sim.Get("RD2"));
            Assert.Equal(1000 + i, sim.ReadRegister(RegisterFile.RegisterNames[i]));
        }
        sim.Set("RST", 1);
        sim.Step();
        Assert.All(RegisterFile.RegisterNames, (string name) => Assert.Equal(0, sim.ReadRegister(name)));
    }
}
