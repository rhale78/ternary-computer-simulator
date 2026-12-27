using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The gate simulator leaves out chips in which nothing changes. Every wire of the board must be as if it had not.</summary>
public sealed class RestingChipsTests
{
    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 2)]
    [InlineData(3, 5)]
    public void Every_wire_is_the_same_as_with_all_gates_computed(int seed, int waits)
    {
        TestMemory image = DeviceProgram.Create(seed, 60);
        GateEngine[] engines = [Create(image, waits, true), Create(image, waits, false)];
        int[] nets = Enumerable.Range(0, engines[0].Design.NetCount).ToArray();
        byte[] one = new byte[nets.Length];
        byte[] two = new byte[nets.Length];
        for (int cycle = 0; cycle < 6000; cycle++)
        {
            foreach (GateEngine engine in engines)
            {
                engine.StepCycle();
            }
            engines[0].Simulator.CopyLevels(nets, one);
            engines[1].Simulator.CopyLevels(nets, two);
            int same = one.AsSpan().CommonPrefixLength(two);
            Assert.True(same == nets.Length, same == nets.Length ? "" : $"seed {seed}, cycle {cycle}: {engines[0].Design.NamesOf(same)} is {one[same]} instead of {two[same]}");
        }
    }

    /// <summary>The same for the transistors: besides the wires, the states of all cells, and what the last settling moved.</summary>
    [Theory]
    [InlineData(4, 0)]
    [InlineData(5, 2)]
    [InlineData(6, 5)]
    public void Every_wire_and_every_state_is_the_same_on_transistors(int seed, int waits)
    {
        TestMemory image = DeviceProgram.Create(seed, 60);
        GateEngine[] engines = [Create(image, waits, true, CircuitLevel.Transistors), Create(image, waits, false, CircuitLevel.Transistors), Create(image, waits, false)];
        TransistorSimulator quick = (TransistorSimulator)engines[0].Simulator;
        TransistorSimulator full = (TransistorSimulator)engines[1].Simulator;
        int[] nets = Enumerable.Range(0, engines[0].Design.NetCount).ToArray();
        byte[][] levels = engines.Select((GateEngine _) => new byte[nets.Length]).ToArray();
        for (int cycle = 0; cycle < 6000; cycle++)
        {
            for (int i = 0; i < engines.Length; i++)
            {
                engines[i].StepCycle();
                engines[i].Simulator.CopyLevels(nets, levels[i]);
            }
            Assert.True(levels[0].AsSpan().SequenceEqual(levels[1]), $"seed {seed}, cycle {cycle}: {Difference(engines[0], levels[0], levels[1])}");
            Assert.True(levels[0].AsSpan().SequenceEqual(levels[2]), $"seed {seed}, cycle {cycle}, gates: {Difference(engines[0], levels[0], levels[2])}");
            if (cycle % 100 == 0)
            {
                Assert.Equal(full.LastActivity(), quick.LastActivity());
                Assert.Equal(full.Faults(), quick.Faults());
            }
        }
        Assert.True(quick.ComputedGates < 0.8 * full.ComputedGates, $"{quick.ComputedGates} of {full.ComputedGates} gates were computed.");
    }

    private static string Difference(GateEngine engine, byte[] one, byte[] two)
    {
        int net = one.AsSpan().CommonPrefixLength(two);
        return net == one.Length ? "" : $"{engine.Design.NamesOf(net)} is {one[net]} instead of {two[net]}";
    }

    private static GateEngine Create(TestMemory image, int waits, bool leavesOut, CircuitLevel level = CircuitLevel.Gates)
    {
        Computer computer = new Computer(new ComputerOptions
        {
            Disk = new TestDisk(40, 5), HostFiles = new TestFiles(), Time = new FixedTime(), WaitStates = waits, RandomSeed = 7,
        });
        Lockstep.Image(image)(computer.Memory);
        return new GateEngine(computer, new CpuOptions(), level, leavesOut);
    }
}
