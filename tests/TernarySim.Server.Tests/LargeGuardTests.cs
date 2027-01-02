using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TernarySim.Hardware;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>The large page guard belongs to the processor, like the size of the caches: off unless somebody asks for it.</summary>
public sealed class LargeGuardTests
{
    private const string Busy = "_start: MOV X, 4000000\nloop: ADD A, 1\n ST [X], A\n JMP loop\n";

    [Fact]
    public void ItComesWithTheCircuitThatHasIt()
    {
        using HostBench bench = new HostBench(true);
        bench.Clock.Drift = 20;
        ClientSession client = bench.Connect("status");
        bench.Run(Busy);
        bench.Pass(50);
        Assert.False(bench.Computer.LargeGuard);
        bench.Send(client, new ClientMessage { T = "features", Features = new Features { LargeGuard = true } });
        WaitFor(bench, "TERN1Guard");
        Assert.True(bench.Computer.LargeGuard);
        bench.Send(client, new ClientMessage { T = "engine", Mode = "gates" });
        JsonElement status = bench.StatusAfter(client, 200);
        Assert.Equal("gates", status.GetProperty("engineNow").GetString());
        Assert.True(status.GetProperty("features").GetProperty("largeGuard").GetBoolean());
        bench.Send(client, new ClientMessage { T = "features", Features = new Features() });
        WaitFor(bench, "TERN1");
        Assert.False(bench.Computer.LargeGuard);
        Assert.Equal("gates", bench.StatusAfter(client, 200).GetProperty("engineNow").GetString());
    }

    /// <summary>Somebody moves the switch while a capture is waiting. Its circuits stay the ones they are, so its computer must, too.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACaptureKeepsItsGuard(bool large)
    {
        CaptureBench bench = new CaptureBench(new CpuOptions(LargeGuard: large));
        Computer machine = new Computer(new ComputerOptions { LargeGuard = !large });
        machine.Cpu.Guard[3] = 729;
        bench.Take(machine, new FastEngine(machine), null, 5_000_000, DateTimeOffset.UnixEpoch);
        bench.Release();
        Assert.Equal(!large, machine.LargeGuard);
    }

    /// <summary>A moment saved before 2027-01-02 does not mention it.</summary>
    [Fact]
    public void ASavedMomentKnowsItsGuard()
    {
        Assert.False(JsonSerializer.Deserialize<SnapshotNotes>("""{"RomSymbols":"","KernelSymbols":"","FastAdder":true,"Programs":[],"CurrentPid":0}""")!.LargeGuard);
        string path = Path.GetTempFileName();
        File.WriteAllBytes(path, new byte[27 * 729 * 2]);
        try
        {
            using BufferedDisk disk = new BufferedDisk(path, NullLogger.Instance);
            foreach (bool large in new[] { false, true })
            {
                using HostBench bench = new HostBench();
                ClientSession client = bench.Connect("status");
                bench.Run(Busy);
                bench.Send(client, new ClientMessage { T = "features", Features = new Features { LargeGuard = large } });
                bench.Pass(20);
                Assert.Equal(large, bench.Computer.LargeGuard);
                MachineSnapshot saved = MachineSnapshot.Unpack(bench.Host.TakeSnapshot(disk).Snapshot.Pack());
                bench.Send(client, new ClientMessage { T = "features", Features = new Features { LargeGuard = !large } });
                bench.Pass(20);
                Assert.Equal(!large, bench.Computer.LargeGuard);
                bench.Host.RestoreSnapshot(saved, disk);
                Assert.Equal(large, bench.Computer.LargeGuard);
                Assert.Equal(large, bench.StatusAfter(client, 50).GetProperty("features").GetProperty("largeGuard").GetBoolean());
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void WaitFor(HostBench bench, string board)
    {
        for (int i = 0; i < 3000 && bench.Host.DescribeDesign().Top != board; i++)
        {
            Thread.Sleep(10);
            bench.Pass(5);
        }
        Assert.Equal(board, bench.Host.DescribeDesign().Top);
    }
}
