using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>The size of the caches belongs to the processor, like its adder: a setting builds another one, and both engines change at the same moment.</summary>
public sealed class LargeCacheTests
{
    /// <summary>Adds up numbers in the upper RAM.</summary>
    private const string Busy = """
        _start:
            MOV X, 4000000
        loop:
            LD A, [X]
            ADD A, X
            ST [X], A
            LD B, [X]
            ADD X, 2
            CMP X, 4003000
            JNE loop
            JMP _start
        """;

    [Fact]
    public void AnotherCacheComesWithTheCircuitThatHasIt()
    {
        using HostBench bench = new HostBench(true);
        bench.Clock.Drift = 20;
        ClientSession client = bench.Connect("status");
        bench.Run(Busy);
        bench.Pass(50);
        Assert.Equal(3 * 729 * 2 * 2, CacheBlock(bench).Length);
        Assert.Equal("TERN1", bench.Host.DescribeDesign().Top);
        Switch(bench, client, new Features { LargeCache = false });
        Assert.Equal("TERN1Small", bench.Host.DescribeDesign().Top);
        bench.Send(client, new ClientMessage { T = "engine", Mode = "gates" });
        JsonElement status = bench.StatusAfter(client, 200);
        Assert.Equal("gates", status.GetProperty("engineNow").GetString());
        Assert.False(status.GetProperty("features").GetProperty("largeCache").GetBoolean());
        byte[] data = CacheBlock(bench);
        Assert.Equal(3 * 243 * 2 * 2, data.Length);
        // The numbers lie in the upper RAM, and only the large cache keeps something of them.
        Assert.DoesNotContain(Enumerable.Range(0, data.Length / 4), (int i) => BitConverter.ToInt16(data, i * 4) != 0);
        Switch(bench, client, new Features { FastAdder = true, LargeCache = false });
        Assert.Equal("TERN1FastSmall", bench.Host.DescribeDesign().Top);
        Switch(bench, client, new Features());
        Assert.True(bench.Computer.LargeCache);
        data = CacheBlock(bench);
        Assert.Equal(3 * 729 * 2 * 2, data.Length);
        bench.Pass(50);
        data = CacheBlock(bench);
        Assert.Contains(Enumerable.Range(0, data.Length / 4), (int i) => BitConverter.ToInt16(data, i * 4) != 0);
        Assert.Equal("gates", bench.StatusAfter(client, 200).GetProperty("engineNow").GetString());
    }

    /// <summary>While the other circuit is being built, the present one goes on, and the caches must be those that it has.</summary>
    [Fact]
    public void WhileTheCircuitIsBuiltNothingChanges()
    {
        using HostBench bench = new HostBench(true);
        bench.Clock.Drift = 20;
        ClientSession client = bench.Connect("status");
        bench.Run(Busy);
        bench.Send(client, new ClientMessage { T = "pause" });
        bench.Host.Tick();
        string hash = bench.Host.Circuits.Catalog.Hash;
        bench.Send(client, new ClientMessage { T = "features", Features = new Features { LargeCache = false } });
        bench.Host.Tick();
        Assert.Equal(bench.Host.Circuits.Catalog.Hash == hash, bench.Computer.LargeCache);
        // Two changes at once: the last one counts.
        bench.Send(client, new ClientMessage { T = "features", Features = new Features { FastAdder = true } });
        WaitFor(bench, () => bench.Host.DescribeDesign().Top == "TERN1Fast");
        Assert.True(bench.Computer.LargeCache);
    }

    [Fact]
    public void WithoutABoardItChangesAtOnce()
    {
        using HostBench bench = new HostBench();
        ClientSession client = bench.Connect("status");
        bench.Run(Busy);
        bench.Send(client, new ClientMessage { T = "features", Features = new Features { LargeCache = false } });
        bench.Pass(20);
        Assert.False(bench.Computer.LargeCache);
        // A page that knows nothing of it asks for the standard.
        bench.Send(client, new ClientMessage { T = "features", Features = new Features() });
        bench.Pass(20);
        Assert.True(bench.Computer.LargeCache);
    }

    /// <summary>A moment saved before 2026-12-26 does not mention the caches. They were the small ones.</summary>
    [Fact]
    public void ASavedMomentKnowsItsCaches()
    {
        Assert.False(JsonSerializer.Deserialize<SnapshotNotes>("""{"RomSymbols":"","KernelSymbols":"","FastAdder":true,"Programs":[],"CurrentPid":0}""")!.LargeCache);
        string path = Path.GetTempFileName();
        File.WriteAllBytes(path, new byte[27 * 729 * 2]);
        try
        {
            using BufferedDisk disk = new BufferedDisk(path, NullLogger.Instance);
            SaveAndLoad(disk, false);
            SaveAndLoad(disk, true);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void SaveAndLoad(BufferedDisk disk, bool large)
    {
        using HostBench bench = new HostBench();
        ClientSession client = bench.Connect("status");
        bench.Run(Busy);
        bench.Send(client, new ClientMessage { T = "features", Features = new Features { LargeCache = large } });
        bench.Pass(20);
        MachineSnapshot saved = MachineSnapshot.Unpack(bench.Host.TakeSnapshot(disk).Snapshot.Pack());
        Assert.Equal(large, saved.Notes.LargeCache);
        bench.Send(client, new ClientMessage { T = "features", Features = new Features { LargeCache = !large } });
        bench.Pass(20);
        Assert.Equal(!large, bench.Computer.LargeCache);
        bench.Host.RestoreSnapshot(saved, disk);
        Assert.Equal(large, bench.Computer.LargeCache);
        Assert.Equal(large, bench.StatusAfter(client, 50).GetProperty("features").GetProperty("largeCache").GetBoolean());
    }

    private static void Switch(HostBench bench, ClientSession client, Features features)
    {
        string hash = bench.Host.Circuits.Catalog.Hash;
        bench.Send(client, new ClientMessage { T = "features", Features = features });
        WaitFor(bench, () => bench.Host.Circuits.Catalog.Hash != hash);
        Assert.Equal(features.LargeCache, bench.Computer.LargeCache);
    }

    private static void WaitFor(HostBench bench, Func<bool> done)
    {
        for (int i = 0; i < 3000 && !done(); i++)
        {
            Thread.Sleep(10);
            bench.Pass(5);
        }
        Assert.True(done());
    }

    /// <summary>What a browser gets that has just come. The others only get what has changed.</summary>
    private static byte[] CacheBlock(HostBench bench)
    {
        ClientSession client = bench.Connect("caches");
        for (int i = 0; i < 400; i++)
        {
            bench.Pass(5);
            if (client.TakeFrame() is byte[] frame && Frame.Parse(frame).Find(Block.Cache, 1) is byte[] block)
            {
                return block;
            }
        }
        throw new TimeoutException("No block with the data cache arrived.");
    }
}
