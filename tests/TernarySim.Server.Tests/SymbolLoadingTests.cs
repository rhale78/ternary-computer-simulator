using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TernarySim.Hardware;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Debug;
using TernarySim.Server.Machine;
using TernarySim.Storage;
using TernarySim.SystemImage;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Server.Tests;

/// <summary>Symbols and sources are read on worker threads while the machine goes on writing its disk.</summary>
public sealed class SymbolLoadingTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("ternarysim-symbols-").FullName;

    private string Share => Path.Combine(_folder, "share");

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>The symbols of the programs of the system lie beside the disk. Only the same program gets them, whatever its name is.</summary>
    [Fact]
    public void ProgramsOfTheSystemAreKnownByTheirContent()
    {
        short[] calc = [1, -2, 3];
        SymbolFile symbols = new SymbolFile([], [], [new SymbolRecord(0, "main")]);
        SymbolFolder.Write(_folder, [new ProgramNames(@"C:\BIN\CALC.EXE", SymbolFolder.MarkOf(calc), symbols)]);
        MemoryDisk disk = new MemoryDisk(500);
        TfsVolume volume = TfsVolume.Format(disk, "X");
        SourceStore store = new SourceStore(_folder, new SharedFolder(Share), () => disk, _folder);

        volume.WriteFile(@"C:\BIN\CALC.EXE", calc);
        volume.WriteFile(@"C:\COPY.EXE", calc);
        volume.WriteText(@"C:\COPY.SYM", "old names of another version");
        TryteFile.Write(Path.Combine(Share, "C.EXE"), calc);
        Assert.All((string[])[@"C:\BIN\CALC.EXE", @"C:\COPY.EXE", @"H:\C.EXE"], (string path) => Assert.Equal(symbols.ToText(), store.ReadSymbols(path)));

        volume.WriteFile(@"C:\BIN\CALC.EXE", [1, -2, 4]);
        Assert.Null(store.ReadSymbols(@"C:\BIN\CALC.EXE"));
        volume.WriteText(@"C:\BIN\CALC.SYM", "my own names");
        Assert.Equal("my own names", store.ReadSymbols(@"C:\BIN\CALC.EXE"));
        Assert.Null(store.ReadSymbols(@"C:\BIN\NOTHING.EXE"));
    }

    [Fact]
    public async Task AFileThatIsBeingReplacedIsNeverReadHalf()
    {
        string path = Path.Combine(_folder, "disk.tfs");
        string[] versions = [new string('a', 9000), new string('b', 12000)];
        MemoryDisk fresh = new MemoryDisk(500);
        TfsVolume.Format(fresh, "X").WriteText(@"C:\PROG.SYM", versions[0]);
        DiskFile.Create(path, fresh);
        using BufferedDisk disk = new BufferedDisk(path, NullLogger.Instance);
        SourceStore store = new SourceStore(_folder, new SharedFolder(Share), () => disk);
        using CancellationTokenSource stop = new CancellationTokenSource();
        Task writer = Task.Run(() =>
        {
            TfsVolume volume = TfsVolume.Open(disk);
            for (int i = 1; !stop.IsCancellationRequested; i++)
            {
                volume.WriteText(@"C:\PROG.SYM", versions[i % 2]);
            }
        });
        int wrong = 0;
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 1500)
        {
            wrong += versions.Contains(store.ReadSymbols(@"C:\PROG.EXE")) ? 0 : 1;
        }
        await stop.CancelAsync();
        await writer;
        Assert.Equal(0, wrong);
    }

    /// <summary>The file may come from anywhere. The page asks for its data while the machine waits.</summary>
    [Fact]
    public void ManyOverlappingTypesCostNoTime()
    {
        string text = string.Concat(Enumerable.Range(0, 3000).Select((int i) => $"S {2 * i} v{i}\n"))
            + string.Concat(Enumerable.Range(0, 20_000).Select((int i) => $"T {i} 1 word 790000\n"));
        ProgramImage image = new ProgramImage { Id = "p", Name = "P", Path = "P", Base = 0, Size = 1000, Symbols = SymbolFile.Parse(text) };
        Stopwatch watch = Stopwatch.StartNew();
        Assert.Equal(3000, image.DescribeData().Count());
        Assert.InRange(watch.ElapsedMilliseconds, 0, 500);
    }

    /// <summary>Renaming and deleting move entries and give clusters to other files, which is worse than a new content.</summary>
    [Fact]
    public async Task TwoReadersSeeOnlyWholeFilesWhileOthersComeAndGo()
    {
        string path = Path.Combine(_folder, "disk.tfs");
        MemoryDisk fresh = new MemoryDisk(330);
        TfsVolume.Format(fresh, "X").WriteText(@"C:\D\PROG.SYM", new string('p', 3000));
        DiskFile.Create(path, fresh);
        using BufferedDisk disk = new BufferedDisk(path, NullLogger.Instance);
        SourceStore store = new SourceStore(_folder, new SharedFolder(Share), () => disk);
        using CancellationTokenSource stop = new CancellationTokenSource();
        Task writer = Task.Run(() =>
        {
            TfsVolume volume = TfsVolume.Open(disk);
            for (int i = 0; !stop.IsCancellationRequested; i++)
            {
                volume.WriteText(@"C:\D\OTHER.SYM", new string('o', 2000 + (i % 7 * 700)));
                volume.WriteText(@"C:\D\PROG.SYM", new string((char)('a' + (i % 20)), 1000 + (i % 5 * 900)));
                volume.Rename(@"C:\D\OTHER.SYM", @"C:\MOVED.SYM");
                volume.Delete(@"C:\MOVED.SYM");
            }
        });
        int[] reads = new int[2];
        string? wrong = null;
        Task[] readers = Enumerable.Range(0, 2).Select((int n) => Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                string? text = store.ReadSymbols(@"C:\D\PROG.EXE");
                string? other = store.ReadText(@"C:\D\OTHER.SYM");
                if (text is null || text.Length < 1000 || text.Any((char c) => c != text[0]) || (other is not null && other.Any((char c) => c != 'o')))
                {
                    wrong = $"{text?.Length} trytes, {text?.Distinct().Count()} kinds";
                }
                reads[n]++;
            }
        })).ToArray();
        await Task.Delay(1500);
        // 2026-12-26: on a busy computer 1.5 s were sometimes over before the first read. The number of reads counts, not the time.
        for (int i = 0; i < 300 && (Volatile.Read(ref reads[0]) <= 5 || Volatile.Read(ref reads[1]) <= 5); i++)
        {
            await Task.Delay(100);
        }
        await stop.CancelAsync();
        await Task.WhenAll([writer, .. readers]);
        Assert.Null(wrong);
        Assert.All(reads, (int count) => Assert.True(count > 5, $"only {count} reads"));
    }

    [Fact]
    public async Task ASourceThatWasMissingIsFoundLater()
    {
        SourceStore store = new SourceStore(_folder, new SharedFolder(Share), () => null);
        Assert.Null(await store.Load(@"H:\PROG.EXE", "prog.c"));
        await File.WriteAllTextAsync(Path.Combine(Share, "PROG.C"), "int main;");
        Stopwatch watch = Stopwatch.StartNew();
        SourceStore.Source? found = null;
        while (found is null && watch.Elapsed < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(50);
            found = await store.Load(@"H:\PROG.EXE", "prog.c");
        }
        Assert.Equal("int main;", found?.Text);
        // What was found stays, so a listing does not change under the eyes of the reader.
        File.Delete(Path.Combine(Share, "PROG.C"));
        await Task.Delay(2500);
        Assert.NotNull(await store.Load(@"H:\PROG.EXE", "prog.c"));
    }

    /// <summary>The kernel writes its files back half a second late, so the symbols can come after the program.</summary>
    [Fact]
    public async Task SymbolsThatComeLaterThanTheProgramAreStillLoaded()
    {
        Computer computer = new Computer(new ComputerOptions());
        TransistorSource transistors = new TransistorSource();
        DemoCircuit demo = new DemoCircuit();
        SourceStore store = new SourceStore(_folder, new SharedFolder(Share), () => null);
        using MachineHost host = new MachineHost(new HostParts(
            computer, new FastEngine(computer), new CircuitSet(demo, new CellCatalog(demo.Simulator.Design, transistors.CountOf)),
            transistors, store, new HostText("", ""), TimeProvider.System, NullLogger.Instance));
        string file = Path.Combine(Share, "PROG.SYM");
        // An old version is there at first; then half of a new one; then all of it.
        await File.WriteAllTextAsync(file, new SymbolFile([], [], [new SymbolRecord(1, "old")]).ToText());
        computer.Memory.WriteBlock(500, @"H:\PROG.EXE".Select((char c) => (short)c).Append((short)0).ToArray());
        foreach ((int offset, int value) in ((int, int)[])[(0, 1), (2, 5), (4, 30_000), (6, 500), (8, 100)])
        {
            computer.Memory.WriteWord(400 + offset, value);
        }
        computer.Memory.WriteBlock(1000, HostBench.Assemble("_start:\n    MOV A, 400\n    OUT 98, A\nhere:\n    JMP here\n"));
        computer.Cpu.Pc = 1000;
        new FastEngine(computer).Run(100);
        await Expect(host, "old");
        // The sources come as late as the symbols, and an old text must not stay beside new line numbers.
        await File.WriteAllTextAsync(Path.Combine(Share, "prog.c"), "old text");
        Assert.Equal("old text", (await store.Load(@"H:\PROG.EXE", "prog.c"))?.Text);
        await File.WriteAllTextAsync(Path.Combine(Share, "prog.c"), "new text");
        await File.WriteAllTextAsync(file, "garbage");
        await Task.Delay(300);
        await File.WriteAllTextAsync(file, new SymbolFile([], [], [new SymbolRecord(7, "fresh")]).ToText());
        await Expect(host, "fresh");
        Assert.Equal("new text", (await store.Load(@"H:\PROG.EXE", "prog.c"))?.Text);
    }

    private static async Task Expect(MachineHost host, string symbol)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (host.Debug.ByPid(5)?.Symbols?.Find(symbol) is null)
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"No symbol '{symbol}'.");
            await Task.Delay(20);
            host.Tick();
        }
    }
}
