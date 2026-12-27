using System.Diagnostics;
using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Machine;
using Xunit.Abstractions;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>Measurements, not checks. Only a release build gives useful numbers.</summary>
[Trait("Kind", "Long")]
public sealed class BoardSpeedTests
{
    private readonly ITestOutputHelper _output;

    public BoardSpeedTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private sealed class TimedMacro : IMacroBehavior
    {
        private readonly IMacroBehavior _inner;

        public TimedMacro(IMacroBehavior inner)
        {
            _inner = inner;
        }

        public long Ticks { get; private set; }

        public void Bind(MacroPins pins)
        {
            _inner.Bind(pins);
        }

        public void Evaluate()
        {
            long start = Stopwatch.GetTimestamp();
            _inner.Evaluate();
            Ticks += Stopwatch.GetTimestamp() - start;
        }

        public void ClockEdge()
        {
            long start = Stopwatch.GetTimestamp();
            _inner.ClockEdge();
            Ticks += Stopwatch.GetTimestamp() - start;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cycles_per_second(bool fastAdder)
    {
        CpuOptions options = new CpuOptions(fastAdder);
        Computer computer = Load();
        GateEngine engine = new GateEngine(computer, options);
        double engineRate = Rate(() => Assert.Equal(StopReason.Budget, engine.Run(1000)), 1000);
        _output.WriteLine($"engine: {engineRate:N0} cycles/s");

        engine.Load();
        ICircuitSimulator simulator = engine.Simulator;
        _output.WriteLine($"circuit alone: {Rate(simulator.Step, 1):N0} cycles/s; settling alone: {Rate(simulator.Settle, 1):N0} per second");

        Dictionary<string, List<TimedMacro>> macros = new Dictionary<string, List<TimedMacro>>();
        Computer timed = Load();
        CircuitSimulator split = new CircuitSimulator(engine.Design, (InstanceNode node) =>
        {
            TimedMacro macro = new TimedMacro(Board.CreateMacro(node, timed));
            string chip = node.Path.Split('/')[0];
            if (!macros.TryGetValue(chip, out List<TimedMacro>? list))
            {
                list = new List<TimedMacro>();
                macros.Add(chip, list);
            }
            list.Add(macro);
            return macro;
        });
        const int Cycles = 100_000;
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < Cycles; i++)
        {
            split.Step();
        }
        double total = Stopwatch.GetElapsedTime(start).TotalMicroseconds / Cycles;
        double ownTime = Overhead();
        double inMacros = 0;
        foreach ((string chip, List<TimedMacro> list) in macros.OrderBy((KeyValuePair<string, List<TimedMacro>> m) => int.Parse(m.Key[1..])))
        {
            double time = list.Sum((TimedMacro m) => m.Ticks) * 1e6 / Stopwatch.Frequency / Cycles;
            time = Math.Max(0, time - (list.Count * 2 * ownTime));
            inMacros += time;
            _output.WriteLine($"{chip,-4} macros {time:F2} µs per cycle");
        }
        double inGates = 1e6 / Rate(simulator.Step, 1) - inMacros;
        int gates = engine.Design.GateCount;
        foreach (InstanceNode chip in engine.Design.Root.Children.Where((InstanceNode n) => n.Name[0] == 'u' && char.IsDigit(n.Name[1])).OrderBy((InstanceNode n) => int.Parse(n.Name[1..])))
        {
            int own = engine.Design.Gates.Count((InstanceNode g) => g.Path.StartsWith(chip.Path + "/", StringComparison.Ordinal));
            if (own > 0)
            {
                _output.WriteLine($"{chip.Name,-4} {own} gates, about {inGates * own / gates:F2} µs per cycle");
            }
        }
        _output.WriteLine($"with timers around the macros {total:F2} µs per cycle; {engine.Design.GateCount} gates, {engine.Design.FlopCount} flip-flops, {macros.Sum((KeyValuePair<string, List<TimedMacro>> m) => m.Value.Count)} macros");
        Assert.True(engineRate > 1000);
    }

    private static Computer Load()
    {
        Computer computer = new Computer(new ComputerOptions { Time = new FixedTime(), WaitStates = 2, Disk = new TestDisk(40, 5) });
        Lockstep.Image(DeviceProgram.CreateEndless())(computer.Memory);
        return computer;
    }

    private static double Overhead()
    {
        long sum = 0;
        for (int i = 0; i < 100_000; i++)
        {
            long start = Stopwatch.GetTimestamp();
            sum += Stopwatch.GetTimestamp() - start;
        }
        return sum * 1e6 / Stopwatch.Frequency / 100_000;
    }

    private static double Rate(Action action, int weight)
    {
        for (int i = 0; i < 2000 / weight; i++)
        {
            action();
        }
        long start = Stopwatch.GetTimestamp();
        long count = 0;
        while (Stopwatch.GetElapsedTime(start).TotalSeconds < 1.5)
        {
            for (int i = 0; i < 100; i += Math.Min(weight, 100))
            {
                action();
                count += weight;
            }
        }
        return count / Stopwatch.GetElapsedTime(start).TotalSeconds;
    }
}
