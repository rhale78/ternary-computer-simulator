using Microsoft.Extensions.Logging;
using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Server.Debug;
using TernarySim.Server.Machine;
using TernarySim.Storage;

namespace TernarySim.Server.Tests;

/// <summary>Files that programs or strangers made can be of any size. The server reads only as much as makes sense.</summary>
public sealed class ReadLimitTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("ternarysim-read-").FullName;

    private string Share => Path.Combine(_folder, "share");

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>Counts and keeps what would go into the log file.</summary>
    private sealed class ListLogger : ILogger
    {
        public List<string> Lines { get; } = new List<string>();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Lines)
            {
                Lines.Add(formatter(state, exception) + " " + exception?.Message);
            }
        }
    }

    [Theory]
    [InlineData("C:")]
    [InlineData("H:")]
    public async Task HugeSymbolsAndSourcesAreRefused(string drive)
    {
        MemoryDisk disk = new MemoryDisk(8000);
        TfsVolume volume = TfsVolume.Format(disk, "X");
        SourceStore store = new SourceStore(_folder, new SharedFolder(Share), () => disk);
        void Write(string name, int size)
        {
            string text = new string('x', size);
            volume.WriteText(@"C:\" + name, text);
            File.WriteAllText(Path.Combine(Share, name), text);
        }

        Write("A.SYM", 900_000);
        Write("A.C", 900_000);
        Assert.Equal(900_000, store.ReadSymbols(drive + @"\A.EXE")?.Length);
        Assert.Equal(900_000, (await store.Load(drive + @"\A.EXE", "A.C"))?.Text.Length);
        Write("B.SYM", 1_100_000);
        Write("B.C", 1_100_000);
        Assert.Contains("more than 1 MB", Assert.Throws<InvalidDataException>(() => store.ReadSymbols(drive + @"\B.EXE")).Message);
        await Assert.ThrowsAsync<InvalidDataException>(() => store.Load(drive + @"\B.EXE", "B.C"));
        Assert.Null(store.TryLine(drive + @"\B.EXE", "B.C", 1, () => { }));
    }

    /// <summary>Every program that is looked at brings its sources, and they are kept.</summary>
    [Fact]
    public async Task SourcesOfOldProgramsAreForgotten()
    {
        SourceStore store = new SourceStore(_folder, new SharedFolder(Share), () => null);
        string file = Path.Combine(Share, "PROG.C");
        await File.WriteAllTextAsync(file, "old");
        for (int i = 0; i <= SourceStore.MaxSources; i++)
        {
            Assert.Equal("old", (await store.Load($@"H:\P{i}.EXE", "PROG.C"))?.Text);
        }
        await File.WriteAllTextAsync(file, "new");
        Assert.Equal("old", (await store.Load($@"H:\P{SourceStore.MaxSources}.EXE", "PROG.C"))?.Text);
        Assert.Equal("new", (await store.Load(@"H:\P0.EXE", "PROG.C"))?.Text);
    }

    /// <summary>A program that loads another one with a damaged symbol file in a loop must not fill the log.</summary>
    [Fact]
    public async Task DamagedSymbolsAreReportedOnceInAWhile()
    {
        MemoryDisk disk = new MemoryDisk(500);
        TfsVolume.Format(disk, "X").WriteText(@"C:\Q.SYM", "garbage");
        ListLogger log = new ListLogger();
        int reads = 0;
        ISectorStore Asked()
        {
            Interlocked.Increment(ref reads);
            return disk;
        }
        using HostBench bench = new HostBench(disk: Asked, log: log);
        bench.Run("_start:\n    MOV A, 400\n    MOV B, 50\nloop:\n    OUT 98, A\n    ADD B, 1\n    ST [402], B\n    JMP loop\n");
        MemorySystem memory = bench.Computer.Memory;
        memory.WriteBlock(500, @"C:\Q.EXE".Select((char c) => (short)c).Append((short)0).ToArray());
        foreach ((int offset, int value) in ((int, int)[])[(0, 1), (2, 50), (4, 30_000), (6, 500), (8, 100)])
        {
            memory.WriteWord(400 + offset, value);
        }
        bench.Pass(200);
        // 2026-12-26: 500 ms were waited here, and a busy computer had read nothing by then. The number of reads counts, not the time.
        for (int i = 0; i < 300 && Volatile.Read(ref reads) < 10; i++)
        {
            await Task.Delay(100);
        }
        Assert.True(Volatile.Read(ref reads) >= 10, $"The symbols were read only {reads} times.");
        lock (log.Lines)
        {
            string line = Assert.Single(log.Lines);
            Assert.Contains("garbage", line);
        }
    }
}
