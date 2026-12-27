using System.Text.Json;
using TernarySim.Hardware;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>Programs that sleep, wake up and switch the machine off while the circuits run them.</summary>
public sealed class SleepAndPowerTests
{
    /// <summary>Sleeps until the timer has counted down, then works for ever. The timer's vector is 9 x -10 from the table in the middle.</summary>
    private static string Sleeper(int cycles)
    {
        return $"""
            _start:
                MOV  SP, 5000
                MOV  A, 2187
                MTS  IVEC, A
                MOV  A, 1
                OUT  10, A
                MOV  A, {cycles}
                OUT  19, A
                MOV  A, 1
                OUT  20, A
                EI
                HLT
            stop:
                JMP  stop
                .org 2097
            handler:
                ADD  B, 1
                JMP  handler
            """;
    }

    private const string KeyReader = """
        _start:
            MOV  SP, 5000
            MOV  A, 2187
            MTS  IVEC, A
            MOV  A, 3
            OUT  10, A
            EI
        sleep:
            HLT
            JMP  sleep
        handler:
            IN   A, 27
            CMP  A, 0
            JLT  over
            ST   [300], A
        over:
            MOV  A, 3
            OUT  9, A
            RETI
            .org 2088
            JMP  handler
        """;

    private static JsonElement Order(HostBench bench, ClientSession client, ClientMessage message, double milliseconds = 60)
    {
        bench.Send(client, message);
        return bench.StatusAfter(client, milliseconds);
    }

    /// <summary>The time slice of the machine is over after some milliseconds. A long nap must not hide thousands of cycles of work in one call.</summary>
    [Fact]
    public void SleepingInTheCircuitsEndsAsSoonAsTheCpuIsAwake()
    {
        Computer computer = new Computer(new ComputerOptions());
        computer.Memory.WriteBlock(HostBench.Start, HostBench.Assemble(Sleeper(60)));
        computer.Cpu.Pc = HostBench.Start;
        GateCircuit circuit = new GateCircuit(computer, new CpuOptions(), new BreakpointSet()) { SkipIdleCycles = true };
        circuit.Load();
        StopReason reason = StopReason.Budget;
        for (int i = 0; i < 500 && reason != StopReason.Halted; i++)
        {
            reason = circuit.Run(8);
        }
        Assert.Equal(StopReason.Halted, reason);
        long before = circuit.SimulatedCycles;
        Assert.Equal(StopReason.Budget, circuit.Sleep(5_000));
        Assert.InRange(circuit.SimulatedCycles - before, 1, 200);
    }

    /// <summary>With a slow clock every idle cycle is computed, but one step of a sleeping CPU is the event that wakes it, not a wait for it.</summary>
    [Fact]
    public void AStepOfASleepingCpuIsQuickAtASlowClock()
    {
        using HostBench bench = new HostBench(true);
        ClientSession client = bench.Connect("status", "cpu", "pipeline");
        bench.Clock.Drift = 20;
        bench.Run(Sleeper(20_000));
        Order(bench, client, new ClientMessage { T = "clock", Hz = 1000 });
        Order(bench, client, new ClientMessage { T = "engine", Mode = "gates" }, 200);
        JsonElement status = Order(bench, client, new ClientMessage { T = "pause" });
        Assert.True(status.GetProperty("halted").GetBoolean());
        long before = bench.Circuit!.SimulatedCycles;
        long cycles = status.GetProperty("cycles").GetInt64();
        status = Order(bench, client, new ClientMessage { T = "step", Unit = "instruction", Count = 1 });
        Assert.False(status.GetProperty("halted").GetBoolean());
        Assert.True(status.GetProperty("cycles").GetInt64() - cycles > 15_000, "the time has passed all the same");
        Assert.InRange(bench.Circuit.SimulatedCycles - before, 1, 2000);
    }

    /// <summary>The instructions behind the one that switches the power off are already in the pipeline. They must not happen.</summary>
    [Theory]
    [InlineData("fast")]
    [InlineData("gates")]
    [InlineData("transistors")]
    public void NothingHappensAfterTheProgramHasSwitchedTheMachineOff(string mode)
    {
        using HostBench bench = new HostBench(true);
        ClientSession client = bench.Connect("status");
        bench.Clock.Drift = 20;
        Order(bench, client, new ClientMessage { T = "engine", Mode = mode });
        bench.Run("""
            _start:
                MOV  B, 77
                MOV  A, 1
                ST   [297], B
                OUT  102, A
                ST   [300], B
                ST   [303], B
                ST   [306], B
            stop:
                JMP  stop
            """);
        JsonElement status = bench.StatusAfter(client, 300);
        Assert.Equal("poweroff", status.GetProperty("stop").GetProperty("kind").GetString());
        int[] stored = new[] { 297, 300, 303, 306 }.Select(bench.Computer.Memory.ReadWord).ToArray();
        Assert.Equal([77, 0, 0, 0], stored);
    }

    /// <summary>Text that was pasted while the machine stands still reaches the program when it is stepped, with and without circuits.</summary>
    [Theory]
    [InlineData("fast")]
    [InlineData("gates")]
    public void TypedTextArrivesWhileStepping(string mode)
    {
        using HostBench bench = new HostBench(true);
        ClientSession client = bench.Connect("status", "cpu", "pipeline");
        bench.Clock.Drift = 20;
        bench.Run(KeyReader);
        Order(bench, client, new ClientMessage { T = "engine", Mode = mode }, 200);
        Order(bench, client, new ClientMessage { T = "pause" });
        JsonElement status = Order(bench, client, new ClientMessage { T = "step", Unit = "instruction", Count = 1 });
        Assert.Equal("halt", status.GetProperty("stop").GetProperty("kind").GetString());
        Assert.Contains("until a key", status.GetProperty("stop").GetProperty("text").GetString());

        bench.Send(client, new ClientMessage { T = "text", Text = "q" });
        List<string> steps = new List<string>();
        for (int i = 0; i < 12 && bench.Computer.Memory.ReadWord(300) == 0; i++)
        {
            status = Order(bench, client, new ClientMessage { T = "step", Unit = "instruction", Count = 1 });
            steps.Add(status.GetProperty("where").GetProperty("text").GetString() ?? "");
        }
        Assert.True('q' == Core.T3.Lo(bench.Computer.Memory.ReadWord(300)), string.Join("; ", steps));
    }
}
