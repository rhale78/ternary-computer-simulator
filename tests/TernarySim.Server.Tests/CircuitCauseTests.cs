using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TernarySim.Core;
using TernarySim.Hardware;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Debug;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Server.Tests;

public sealed class CircuitCauseTests
{
    /// <summary>However the circuit is stepped, handed over and taken back, each cycle of the machine turns up once in the statistics.</summary>
    [Fact]
    public void EveryCycleInTheCircuitIsCountedOnceWithItsCause()
    {
        Computer computer = new Computer(new ComputerOptions { Switches = Computer.AllFeatures, WaitStates = 2 });
        computer.Memory.Rom[9841] = 0;
        computer.Memory.ArraysChanged();
        GateCircuit circuit = new GateCircuit(computer, new CpuOptions(), new BreakpointSet());
        circuit.TakeCounters();
        long start = computer.Cpu.Cycles;
        Counters total = new Counters();
        for (int round = 0; round < 6; round++)
        {
            circuit.Load();
            circuit.Run(50);
            circuit.StepCycle();
            circuit.StepInstruction();
            total = total.Plus(circuit.TakeCounters());
            if (round % 2 == 0)
            {
                circuit.Store();
            }
            else
            {
                circuit.Rewind();
            }
        }
        total = total.Plus(circuit.TakeCounters());
        Assert.True(total.Cycles > 300);
        Assert.Equal(computer.Cpu.Cycles - start, total.Cycles);
        Assert.Equal(total.Cycles, total.Causes.Sum());
        Assert.True(total.Causes[(int)CycleCause.Work] > 0);
    }

    /// <summary>
    /// The pipeline is emptied or taken back again and again, at any quarter of the clock. In the end each jump, load and store must have been counted
    /// as often as on the fast engine, which does the program in one go.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void NoWorkIsLostOrCountedTwiceWhenThePipelineIsEmptied(int seed)
    {
        const string program = """
            _start:
                MOV SP, 5000
                MOV X, 3000
                MOV E, 9
            loop:
                LD B, [X]
                ADD A, B
                CMP A, 40
                JGT small
                ADD A, 7
            small:
                ST [X], A
                CALL sub
                ADD X, 2
                DJNZ E, loop
                HLT
            sub:
                MUL A, 3
                DIV A, 2
                RET
            """;
        AssemblyOutput output = Assembler.Assemble([new SourceText("test.asm", program)], new AssemblerOptions { AbsoluteBase = 1000 });
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        Computer Prepare()
        {
            Computer result = new Computer(new ComputerOptions { Switches = Computer.AllFeatures, WaitStates = seed % 3 });
            result.Memory.WriteBlock(1000, output.Program!.Image);
            result.Cpu.Pc = 1000;
            return result;
        }
        Computer whole = Prepare();
        FastEngine fast = new FastEngine(whole);
        Assert.Equal(StopReason.Halted, fast.Run(100_000));

        Computer computer = Prepare();
        GateCircuit circuit = new GateCircuit(computer, new CpuOptions(), new BreakpointSet());
        circuit.TakeCounters();
        Counters total = new Counters();
        Random random = new Random(seed);
        List<string> done = new List<string>();
        for (int i = 0; !computer.Cpu.Halted; i++)
        {
            Assert.True(i < 5000, "The program does not end.");
            circuit.Load();
            int cycles = random.Next(1, 40);
            int phases = random.Next(4);
            int way = random.Next(4);
            done.Add($"{cycles}+{phases} way {way}");
            if (way < 3)
            {
                circuit.Run(cycles);
                for (int phase = 0; phase < phases; phase++)
                {
                    circuit.StepPhase();
                }
            }
            else
            {
                circuit.Approach();
                circuit.StepInstruction();
            }
            if (way == 0)
            {
                circuit.Rewind();
            }
            else if (way == 1)
            {
                circuit.StepInstruction();
                circuit.Store();
            }
            else
            {
                circuit.Store();
            }
            total = total.Plus(circuit.TakeCounters());
        }
        Counters expected = MachineHost.CountersOf(fast.Statistics);
        string where = string.Join(", ", done);
        Assert.Equal(whole.Cpu.Registers, computer.Cpu.Registers);
        Assert.Equal(computer.Cpu.Cycles, total.Cycles);
        Assert.True(expected.Instructions == total.Instructions, $"{expected.Instructions} instructions, counted {total.Instructions}: {where}");
        Assert.True((expected.Branches, expected.BranchesTaken) == (total.Branches, total.BranchesTaken),
            $"{expected.Branches} branches, {expected.BranchesTaken} taken; counted {total.Branches}, {total.BranchesTaken}: {where}");
        Assert.True((expected.MemoryReads, expected.MemoryWrites) == (total.MemoryReads, total.MemoryWrites),
            $"{expected.MemoryReads} loads, {expected.MemoryWrites} stores; counted {total.MemoryReads}, {total.MemoryWrites}: {where}");
    }

    private sealed class StepClock : TimeProvider
    {
        private long _now;

        public override long TimestampFrequency => 1_000_000;

        public override long GetTimestamp()
        {
            return _now += 20;
        }

        public void Pass(int milliseconds)
        {
            _now += milliseconds * 1000L;
        }
    }

    /// <summary>What the page shows has to add up, whatever a student clicks on.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void TheStatisticsAddUpWhateverIsClicked(int seed)
    {
        const string program = """
            _start:
                MOV X, 3000
                MOV E, 5
            loop:
                LD B, [X]
                ADD A, B
                MUL A, 7
                ST [X], A
                CALL sub
                DJNZ E, loop
                MOV E, 5
                JMP loop
            sub:
                MFS C, FLAGS
                RET
            """;
        string folder = Directory.CreateTempSubdirectory("ternarysim-cause-").FullName;
        StepClock clock = new StepClock();
        Computer computer = new Computer(new ComputerOptions { Time = clock });
        FastEngine fast = new FastEngine(computer);
        TransistorSource transistors = new TransistorSource();
        CpuOptions cpu = new CpuOptions(false);
        CircuitSet board = new CircuitSet(new GateCircuit(computer, cpu, fast.Breakpoints), new CellCatalog(Board.Elaborate(cpu), transistors.CountOf));
        using MachineHost host = new MachineHost(new HostParts(
            computer, fast, board, transistors, new SourceStore(folder, new SharedFolder(Path.Combine(folder, "share")), () => null), new HostText("", ""), clock, NullLogger.Instance));
        ClientSession client = new ClientSession(null, () => { });
        host.Connect(client);
        AssemblyOutput output = Assembler.Assemble([new SourceText("test.asm", program)], new AssemblerOptions { AbsoluteBase = 1000 });
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        SymbolFile none = new SymbolFile([], [], []);
        void Send(ClientMessage message)
        {
            host.Receive(client, message);
        }
        void Place()
        {
            host.Post(() =>
            {
                computer.Memory.WriteBlock(1000, output.Program!.Image);
                computer.Cpu.Pc = 1000;
                computer.Cpu.Registers[0] = 5000;
            });
        }
        Send(new ClientMessage { T = "subscribe", Blocks = ["stats", "status"], Fps = 60 });
        Send(new ClientMessage { T = "clock", Hz = 100_000 });
        host.Install(new InstalledSystem(new short[MemorySystem.RomSize], none, none, "", false, null), new Storage.MemoryDisk());
        Place();
        Random random = new Random(seed);
        List<string> done = new List<string>();
        int seen = 0;
        long most = 0;
        for (int i = 0; i < 150; i++)
        {
            int what = random.Next(12);
            ClientMessage? message = what switch
            {
                0 => new ClientMessage { T = "engine", Mode = "gates" },
                1 => new ClientMessage { T = "engine", Mode = "fast" },
                2 => new ClientMessage { T = "engine", Mode = "auto" },
                3 => new ClientMessage { T = "clock", Hz = random.Next(3) switch { 0 => 200, 1 => 20_000, _ => 1_000_000 } },
                4 => new ClientMessage { T = "features", Features = Features.FromCfg(T3.FromPlanes((uint)random.Next(32), 0)) with { WaitStates = random.Next(5) } },
                5 => new ClientMessage { T = "step", Unit = "cycle", Count = random.Next(1, 9) },
                6 => new ClientMessage { T = "step", Unit = "instruction", Count = random.Next(1, 9) },
                7 => new ClientMessage { T = "step", Unit = "back" },
                8 => new ClientMessage { T = "record", On = random.Next(2) == 0 },
                9 => new ClientMessage { T = "pause" },
                10 when random.Next(3) == 0 => new ClientMessage { T = "reset" },
                _ => new ClientMessage { T = "run" },
            };
            done.Add(message.T + " " + (message.Mode ?? message.Unit));
            Send(message);
            if (message.T == "reset")
            {
                done.Clear();
                Place();
            }
            for (int tick = 0; tick < 6; tick++)
            {
                clock.Pass(20);
                host.Tick();
                if (client.TakeFrame() is byte[] bytes && Frame.Parse(bytes).Find(Block.Stats) is byte[] stats)
                {
                    JsonElement total = JsonDocument.Parse(stats).RootElement.GetProperty("total");
                    long cycles = total.GetProperty("cycles").GetInt64();
                    long[] causes = total.GetProperty("causes").EnumerateArray().Select((JsonElement e) => e.GetInt64()).ToArray();
                    string where = $"{string.Join(", ", done.TakeLast(9))}: {string.Join(' ', causes)}, {cycles} cycles, {total.GetProperty("instructions").GetInt64()} instructions";
                    Assert.True(cycles == causes.Sum(), where);
                    Assert.True(causes.All((long c) => c >= 0), where);
                    Assert.True(cycles == computer.Cpu.Cycles, $"{where}, but the CPU counts {computer.Cpu.Cycles}");
                    // Those in the pipeline of the circuit have begun and not finished.
                    Assert.True(causes[0] - total.GetProperty("instructions").GetInt64() is >= 0 and <= 4, where);
                    seen++;
                    most = Math.Max(most, cycles);
                }
            }
        }
        Assert.True(seen > 60, $"Only {seen} readings.");
        Assert.True(most > 10_000, $"Only {most} cycles.");
    }
}
