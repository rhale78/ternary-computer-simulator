using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TernarySim.Hardware;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Storage;

namespace TernarySim.Server.Tests;

/// <summary>The user stops in the circuits, with several instructions in the pipeline, and changes something. Nothing may run because of that.</summary>
public sealed class CircuitEditTests
{
    private const string Loop = "_start:\n    MOV SP, 5000\n    MOV A, 1\ntop:\n    ADD B, A\n    MOV C, B\n    ADD D, 1\n    CMP D, C\n    JMP top\n";

    /// <summary>MOV SP takes two trytes or three, so the place is looked up instead of counted.</summary>
    private static readonly int Top = HostBench.Start + HostBench.Assemble("_start:\n    MOV SP, 5000\n    MOV A, 1\n").Length;

    private sealed class Paused : IDisposable
    {
        public Paused(string program, int cycles)
        {
            Client = Bench.Connect("status", "cpu", "pipeline");
            Bench.Clock.Drift = 20;
            Bench.Send(Client, new ClientMessage { T = "clock", Hz = 100_000 });
            Bench.Run(program);
            Order(new ClientMessage { T = "pause" });
            Order(new ClientMessage { T = "engine", Mode = "fast" });
            Bench.Host.Post(() =>
            {
                Bench.Computer.Cpu.Pc = HostBench.Start;
                Array.Clear(Bench.Computer.Cpu.Registers);
            });
            Order(new ClientMessage { T = "engine", Mode = "gates" });
            // The caches are cold at first, and then every instruction would travel alone.
            Order(new ClientMessage { T = "step", Unit = "cycle", Count = cycles });
        }

        public HostBench Bench { get; } = new HostBench(true);

        public ClientSession Client { get; }

        public JsonElement Cpu { get; private set; }

        public JsonElement Status { get; private set; }

        public JsonElement Pipeline { get; private set; }

        public int Pc => Cpu.GetProperty("pc").GetInt32();

        public long Instructions => Status.GetProperty("instructions").GetInt64();

        public int InFlight => Pipeline.GetProperty("stages").EnumerateArray().Skip(1).Count((JsonElement s) => s.GetProperty("valid").GetBoolean());

        public Dictionary<string, int> Registers => Cpu.GetProperty("registers").EnumerateObject().ToDictionary((JsonProperty p) => p.Name, (JsonProperty p) => p.Value.GetInt32());

        public string Flags => $"{Cpu.GetProperty("s")} {Cpu.GetProperty("c")} {Cpu.GetProperty("i")}";

        public void Order(ClientMessage message)
        {
            Bench.Send(Client, message);
            Look();
        }

        public void Look()
        {
            for (int i = 0; i < 10; i++)
            {
                Bench.Clock.Pass(10);
                Bench.Host.Tick();
                if (Client.TakeFrame() is byte[] bytes)
                {
                    Frame frame = Frame.Parse(bytes);
                    Cpu = HostBench.Json(frame, Block.Cpu) ?? Cpu;
                    Status = HostBench.Json(frame, Block.Status) ?? Status;
                    Pipeline = HostBench.Json(frame, Block.Pipeline) ?? Pipeline;
                }
            }
        }

        public void Dispose()
        {
            Bench.Dispose();
        }
    }

    /// <summary>Stops at the first instruction of the loop while younger ones are in the pipeline.</summary>
    private static Paused AtTop()
    {
        Paused machine = new Paused(Loop, 60);
        for (int i = 0; i < 100 && (machine.Pc != Top || machine.InFlight < 3); i++)
        {
            machine.Order(new ClientMessage { T = "step", Unit = "cycle" });
        }
        Assert.Equal(Top, machine.Pc);
        Assert.InRange(machine.InFlight, 3, 4);
        return machine;
    }

    [Fact]
    public void AnEditedRegisterIsUsedByTheInstructionThatWasShown()
    {
        using Paused machine = AtTop();
        Dictionary<string, int> before = machine.Registers;
        (string flags, long instructions) = (machine.Flags, machine.Instructions);

        machine.Order(new ClientMessage { T = "setRegister", Name = "A", Value = 1000 });
        Assert.Equal((Top, flags, instructions), (machine.Pc, machine.Flags, machine.Instructions));
        before["A"] = 1000;
        Assert.Equal(before, machine.Registers);

        machine.Order(new ClientMessage { T = "step", Unit = "instruction" });
        before["B"] += 1000;
        Assert.Equal(before, machine.Registers);
        Assert.Equal(instructions + 1, machine.Instructions);
        Assert.NotEqual(Top, machine.Pc);
    }

    [Theory]
    [InlineData("memory")]
    [InlineData("engine")]
    [InlineData("switches")]
    [InlineData("breakpoint")]
    [InlineData("record")]
    [InlineData("snapshot")]
    public void NothingRunsWhenTheCircuitsAreLeft(string reason)
    {
        using Paused machine = AtTop();
        Dictionary<string, int> before = machine.Registers;
        (string flags, long instructions, long cycles) = (machine.Flags, machine.Instructions, machine.Bench.Computer.Cpu.Cycles);
        switch (reason)
        {
            case "memory":
                machine.Order(new ClientMessage { T = "setMemory", Address = 20_000, Values = [5] });
                break;
            case "engine":
                machine.Order(new ClientMessage { T = "engine", Mode = "fast" });
                break;
            case "switches":
                machine.Order(new ClientMessage { T = "features", Features = new Features { WaitStates = 4 } });
                break;
            case "breakpoint":
                machine.Bench.Host.SetBreakpoints([new BreakpointDto { Kind = "code", Address = 30_000 }]);
                machine.Look();
                break;
            case "record":
                machine.Order(new ClientMessage { T = "record", On = true });
                break;
            case "snapshot":
            {
                string path = Path.GetTempFileName();
                DiskFile.Create(path, new MemoryDisk());
                using (BufferedDisk disk = new BufferedDisk(path, NullLogger.Instance))
                {
                    machine.Bench.Host.TakeSnapshot(disk);
                }
                File.Delete(path);
                machine.Look();
                break;
            }
        }
        Assert.Equal((Top, flags, instructions), (machine.Pc, machine.Flags, machine.Instructions));
        Assert.Equal(before, machine.Registers);

        // The circuits have brought the instruction to Execute again to show it there. Without them no time has passed.
        machine.Order(new ClientMessage { T = "engine", Mode = "fast" });
        Assert.Equal((Top, flags, instructions, cycles), (machine.Pc, machine.Flags, machine.Instructions, machine.Bench.Computer.Cpu.Cycles));
        Assert.Equal(before, machine.Registers);
    }

    /// <summary>The instruction with the new breakpoint was in the pipeline already.</summary>
    [Fact]
    public void ABreakpointOnTheNextInstructionHolds()
    {
        using Paused machine = AtTop();
        long instructions = machine.Instructions;
        int next = Top + HostBench.Assemble("ADD B, A\n").Length;
        machine.Bench.Host.SetBreakpoints([new BreakpointDto { Kind = "code", Address = next }]);
        machine.Order(new ClientMessage { T = "run" });
        Assert.Equal("breakpoint", machine.Status.GetProperty("stop").GetProperty("kind").GetString());
        Assert.Equal((next, instructions + 1), (machine.Pc, machine.Instructions));
    }

    /// <summary>The machine runs, the engine changes every few cycles, and a store may be in the pipeline each time.</summary>
    [Fact]
    public void AWatchpointIsNotLostWhenTheEngineChangesWhileTheMachineRuns()
    {
        using Paused machine = new Paused("_start:\ntop:\n    ADD A, 1\n    ST [500], A\n    ADD B, 1\n    MUL C, B, 3\n    JMP top\n", 1);
        HostBench bench = machine.Bench;
        machine.Order(new ClientMessage { T = "engine", Mode = "fast" });
        int before = bench.Computer.Cpu.Registers[4];
        bench.Host.SetBreakpoints([new BreakpointDto { Kind = "write", Address = 500 }]);
        Random random = new Random(1);
        int stops = 0;
        bench.Send(machine.Client, new ClientMessage { T = "run" });
        for (int turn = 0; turn < 600; turn++)
        {
            bench.Send(machine.Client, new ClientMessage { T = "engine", Mode = turn % 2 == 0 ? "gates" : "fast" });
            bench.Clock.Pass(random.Next(1, 12) / 100.0);
            bench.Host.Tick();
            if (bench.Host.DescribeBreakpoints()[0].Hits > stops)
            {
                stops++;
                bench.Host.Tick();
                machine.Look();
                Assert.Equal("watchpoint", machine.Status.GetProperty("stop").GetProperty("kind").GetString());
                Assert.Equal((before + stops, stops), (machine.Registers["A"], bench.Host.DescribeBreakpoints()[0].Hits));
                bench.Send(machine.Client, new ClientMessage { T = "run" });
            }
        }
        Assert.InRange(stops, 30, 600);
    }

    /// <summary>With a slow clock there is time to see the next instruction in the pipeline and to put a breakpoint on it.</summary>
    [Fact]
    public void ABreakpointOnTheNextInstructionHoldsInARunningMachine()
    {
        using Paused machine = AtTop();
        long instructions = machine.Instructions;
        int next = Top + HostBench.Assemble("ADD B, A\n").Length;
        machine.Order(new ClientMessage { T = "clock", Hz = 1 });
        machine.Order(new ClientMessage { T = "run" });
        Assert.True(machine.Status.GetProperty("running").GetBoolean());
        Assert.Equal((Top, instructions), (machine.Pc, machine.Instructions));
        machine.Bench.Host.SetBreakpoints([new BreakpointDto { Kind = "code", Address = next }]);
        machine.Order(new ClientMessage { T = "clock", Hz = 100_000 });
        machine.Look();
        Assert.Equal("breakpoint", machine.Status.GetProperty("stop").GetProperty("kind").GetString());
        Assert.Equal((next, instructions + 1), (machine.Pc, machine.Instructions));
    }

    /// <summary>What the statistics count must be what has run, also when a fault is undone.</summary>
    [Fact]
    public void CountersAgreeWithTheInstructionCount()
    {
        Computer computer = new Computer(new ComputerOptions());
        short[] image = HostBench.Assemble("_start:\n    MOV A, 7290\n    MTS IVEC, A\ntop:\n    ADD B, 1\n    DIV C, D\n    JMP top\n    .org 7272\n    MFS Y, EPC\n    ADD Y, 1\n    MTS EPC, Y\n    RETI\n");
        computer.Memory.WriteBlock(HostBench.Start, image);
        computer.Cpu.Pc = HostBench.Start;
        GateCircuit circuit = new GateCircuit(computer, new CpuOptions(), new BreakpointSet());
        for (int turn = 1; turn < 200; turn++)
        {
            circuit.Load();
            circuit.Run((turn % 40) + 1);
            circuit.Rewind();
        }
        Assert.Equal(computer.Cpu.Instructions, circuit.TakeCounters().Instructions);
    }
}
