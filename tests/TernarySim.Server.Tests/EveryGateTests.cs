using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>Video: quick or every gate. The setting builds another board while the machine runs, and the program notices nothing.</summary>
public sealed class EveryGateTests
{
    /// <summary>Writes into the first line of the screen, on and on.</summary>
    private const string Busy = """
        _start:
            MOV A, 1
        next:
            MOV X, 7174453
            MOV C, 40
        loop:
            ADD A, 1
            ST [X], A
            ADD X, 2
            DJNZ C, loop
            JMP next
        """;

    [Fact]
    public void TheBoardChangesWhileTheMachineRuns()
    {
        using HostBench bench = new HostBench(true);
        bench.Clock.Drift = 20;
        ClientSession client = bench.Connect("status");
        bench.Run(Busy);
        bench.Send(client, new ClientMessage { T = "engine", Mode = "gates" });
        bench.Pass(50);
        Switch(bench, client, new Features { EveryGate = true }, "TERN1EveryGate");
        JsonElement status = bench.StatusAfter(client, 200);
        Assert.Equal("gates", status.GetProperty("engineNow").GetString());
        Assert.True(status.GetProperty("features").GetProperty("everyGate").GetBoolean());
        long before = bench.Computer.Cpu.Instructions;
        bench.Pass(50);
        Assert.True(bench.Computer.Cpu.Instructions > before, "The program stands still.");
        Switch(bench, client, new Features { FastAdder = true, LargeCache = false, EveryGate = true }, "TERN1FastSmallEveryGate");
        Switch(bench, client, new Features(), "TERN1");
        Assert.False(bench.StatusAfter(client, 200).GetProperty("features").GetProperty("everyGate").GetBoolean());
    }

    /// <summary>A moment saved before 2026-12-26 does not mention it. Its board was the quick one.</summary>
    [Fact]
    public void ASavedMomentKnowsItsBoard()
    {
        Assert.False(JsonSerializer.Deserialize<SnapshotNotes>("""{"RomSymbols":"","KernelSymbols":"","FastAdder":true,"Programs":[],"CurrentPid":0}""")!.EveryGate);
        string path = Path.GetTempFileName();
        File.WriteAllBytes(path, new byte[27 * 729 * 2]);
        try
        {
            using BufferedDisk disk = new BufferedDisk(path, NullLogger.Instance);
            using HostBench bench = new HostBench();
            ClientSession client = bench.Connect("status");
            bench.Run(Busy);
            bench.Send(client, new ClientMessage { T = "features", Features = new Features { EveryGate = true } });
            bench.Pass(20);
            MachineSnapshot saved = MachineSnapshot.Unpack(bench.Host.TakeSnapshot(disk).Snapshot.Pack());
            Assert.True(saved.Notes.EveryGate);
            bench.Send(client, new ClientMessage { T = "features", Features = new Features() });
            bench.Pass(20);
            bench.Host.RestoreSnapshot(saved, disk);
            Assert.True(bench.StatusAfter(client, 50).GetProperty("features").GetProperty("everyGate").GetBoolean());
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void Switch(HostBench bench, ClientSession client, Features features, string board)
    {
        bench.Send(client, new ClientMessage { T = "features", Features = features });
        for (int i = 0; i < 3000 && bench.Host.DescribeDesign().Top != board; i++)
        {
            Thread.Sleep(10);
            bench.Pass(5);
        }
        Assert.Equal(board, bench.Host.DescribeDesign().Top);
    }
}
