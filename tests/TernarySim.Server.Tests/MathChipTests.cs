using System.Text.Json;
using TernarySim.Machine;
using Microsoft.Extensions.Logging.Abstractions;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>The switch "Math chip" takes U25 out of its socket and puts it back, while the machine runs and with every engine.</summary>
public sealed class MathChipTests
{
    /// <summary>Divides 1 by 3 again and again. B counts the answers of a chip, D those of an empty socket.</summary>
    private const string Busy = """
        _start:
            MOV A, 1594323
            MOV E, 6377292
            MOV B, 0
            MOV D, 0
        loop:
            OUT 145, A
            OUT 146, E
            MOV C, -3
            OUT 144, C
        wait:
            IN  C, 144
            TST C
            JGT wait
            JEQ none
            ADD B, 1
            JMP loop
        none:
            ADD D, 1
            JMP loop
        """;

    [Theory]
    [InlineData("fast")]
    [InlineData("gates")]
    public void TheSwitchWorksWhileAProgramRuns(string engine)
    {
        using HostBench bench = new HostBench(engine == "gates");
        bench.Clock.Drift = 20;
        ClientSession client = bench.Connect("status", "devices");
        bench.Run(Busy);
        bench.Send(client, new ClientMessage { T = "engine", Mode = engine });
        JsonElement status = bench.StatusAfter(client, 200);
        Assert.Equal(engine, status.GetProperty("engineNow").GetString());
        Assert.True(status.GetProperty("features").GetProperty("mathChip").GetBoolean());
        Assert.True(Answers(bench, client, engine) is { With: > 0, Without: 0 });
        bench.Send(client, new ClientMessage { T = "features", Features = new Features { MathChip = false } });
        status = bench.StatusAfter(client, 200);
        Assert.False(status.GetProperty("features").GetProperty("mathChip").GetBoolean());
        bench.Pass(400);
        (int with, int without) = Answers(bench, client, engine);
        Assert.True(without > 0, $"{with} answers with, {without} without the chip after {bench.Computer.Cpu.Cycles} cycles.");
        bench.Pass(100);
        Assert.Equal(with, Answers(bench, client, engine).With);
        bench.Send(client, new ClientMessage { T = "features", Features = new Features() });
        bench.Pass(400);
        Assert.True(Answers(bench, client, engine).With > with);
    }

    /// <summary>An order and its result belong together. Whoever gives an order has the interrupts off, and the switch waits for that. B counts wrong answers, D all.</summary>
    [Fact]
    public void TheSwitchWaitsForTheEndOfAnOrder()
    {
        string pause = string.Concat(Enumerable.Repeat("    NOP\n", 20));
        using HostBench bench = new HostBench();
        ClientSession client = bench.Connect("status");
        bench.Run($"""
            _start:
                MOV B, 0
                MOV D, 0
            loop:
                DI
                MOV A, 1594323
                OUT 145, A
                MOV A, 6377292
                OUT 146, A
            {pause}
                MOV C, -3
                OUT 144, C
            wait:
                IN  C, 144
                TST C
                JGT wait
                JEQ none
            {pause}
                IN  A, 147
                CMP A, -3188646
                JEQ right
                ADD B, 1
            right:
                ADD D, 1
            none:
                EI
            {pause}{pause}{pause}
                JMP loop
            """);
        for (int i = 0; i < 300; i++)
        {
            bench.Send(client, new ClientMessage { T = "features", Features = new Features { MathChip = i % 2 == 1 } });
            bench.Pass(1.037, 0.173);
            for (int k = 0; k < 90 && bench.Computer.HasMathChip != (i % 2 == 1); k++)
            {
                bench.Pass(0.173, 0.173);
            }
            Assert.Equal(i % 2 == 1, bench.Computer.HasMathChip);
        }
        Assert.True(bench.Computer.Cpu.Registers[7] > 100, $"{bench.Computer.Cpu.Registers[7]} answers");
        Assert.Equal(0, bench.Computer.Cpu.Registers[5]);
    }

    /// <summary>A program that never has the interrupts on must not keep the switch from working.</summary>
    [Fact]
    public void TheSwitchDoesNotWaitForEver()
    {
        using HostBench bench = new HostBench();
        ClientSession client = bench.Connect("status");
        bench.Run("_start: DI\nloop: JMP loop\n");
        bench.Send(client, new ClientMessage { T = "features", Features = new Features { MathChip = false } });
        bench.Pass(200);
        Assert.False(bench.Computer.HasMathChip);
    }

    [Fact]
    public void ThePageSeesTheRegisters()
    {
        Computer computer = new Computer(new ComputerOptions());
        computer.MathChip.Write(1, 1594323);
        computer.MathChip.Write(2, 6377292);
        computer.MathChip.Write(0, MathDevice.Divide);
        DeviceReader reader = new DeviceReader(computer);
        Assert.Equal(new MathRegisters(1594323, 6377292, 0, -3, 27), reader.Read(null, true).Math);
        computer.MathChip.Advance(40);
        Assert.Equal(new MathRegisters(1594323, 6377292, 1594323 - 4782969, -3, -26), reader.Read(null, true).Math);
        computer.HasMathChip = false;
        Assert.Null(reader.Read(null, true).Math);
    }

    [Fact]
    public void ASavedMomentKnowsWhetherTheSocketWasEmpty()
    {
        Assert.True(JsonSerializer.Deserialize<SnapshotNotes>("""{"RomSymbols":"","KernelSymbols":"","FastAdder":true,"Programs":[],"CurrentPid":0}""")!.MathChip);
        Assert.True(JsonSerializer.Deserialize<Features>("""{"waitStates":2}""", JsonSerializerOptions.Web)!.MathChip);
        string path = Path.GetTempFileName();
        File.WriteAllBytes(path, new byte[27 * 729 * 2]);
        try
        {
            using BufferedDisk disk = new BufferedDisk(path, NullLogger.Instance);
            using HostBench bench = new HostBench();
            ClientSession client = bench.Connect("status");
            bench.Run(Busy);
            bench.Send(client, new ClientMessage { T = "features", Features = new Features { MathChip = false } });
            bench.Pass(20);
            MachineSnapshot without = MachineSnapshot.Unpack(bench.Host.TakeSnapshot(disk).Snapshot.Pack());
            bench.Send(client, new ClientMessage { T = "features", Features = new Features() });
            bench.Pass(20);
            MachineSnapshot with = MachineSnapshot.Unpack(bench.Host.TakeSnapshot(disk).Snapshot.Pack());
            int state = bench.Computer.MathChip.State.A;
            bench.Host.RestoreSnapshot(without, disk);
            Assert.False(bench.Computer.HasMathChip);
            bench.Host.RestoreSnapshot(with, disk);
            Assert.True(bench.Computer.HasMathChip);
            Assert.Equal(state, bench.Computer.MathChip.State.A);
            Assert.True(bench.StatusAfter(client, 50).GetProperty("features").GetProperty("mathChip").GetBoolean());
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>The registers of a circuit come back into the computer when the fast engine takes over.</summary>
    private static (int With, int Without) Answers(HostBench bench, ClientSession client, string engine)
    {
        bench.Send(client, new ClientMessage { T = "engine", Mode = "fast" });
        bench.Host.Tick();
        (int, int) answers = (bench.Computer.Cpu.Registers[5], bench.Computer.Cpu.Registers[7]);
        bench.Send(client, new ClientMessage { T = "engine", Mode = engine });
        return answers;
    }
}
