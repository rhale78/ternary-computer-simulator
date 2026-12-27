using TernarySim.Hardware;
using TernarySim.Machine;

namespace TernarySim.Cli;

/// <summary>The circuit part of tern bench: the whole board, computed gate by gate and transistor by transistor.</summary>
internal static class CircuitBench
{
    public static void Run(double seconds, TextWriter output)
    {
        Measure("gates, ripple-carry adder", new CpuOptions(), CircuitLevel.Gates, seconds, output);
        Measure("gates, carry-select adder", new CpuOptions(FastAdder: true), CircuitLevel.Gates, seconds, output);
        Measure("gates, video and memory too", new CpuOptions(EveryGate: true), CircuitLevel.Gates, seconds, output);
        Measure("transistors", new CpuOptions(), CircuitLevel.Transistors, seconds, output);
        Measure("transistors, video and memory too", new CpuOptions(EveryGate: true), CircuitLevel.Transistors, seconds, output);
    }

    private static void Measure(string name, CpuOptions options, CircuitLevel level, double seconds, TextWriter output)
    {
        Computer computer = BenchCommand.Prepare();
        GateEngine engine = new(computer, options, level);
        BenchCommand.Measure(name, seconds, computer.Cpu, () =>
        {
            StopReason reason = engine.Run(50);
            if (reason != StopReason.Budget)
            {
                throw new InvalidDataException($"The benchmark stopped: {reason}.");
            }
        }, output);
    }
}
