using System.Diagnostics;
using TernarySim.Core;

namespace TernarySim.Storage.Tests;

/// <summary>Disk images that somebody or something has damaged. The host must report them and must not crash on them.</summary>
public sealed class TfsDamageTests
{
    private const int SectorSize = 729;
    private const int Sectors = 400;

    private sealed class CountingDisk(MemoryDisk disk) : ISectorStore
    {
        public int Writes { get; private set; }

        public int SectorCount => disk.SectorCount;

        public void ReadSector(int sector, Span<short> destination)
        {
            disk.ReadSector(sector, destination);
        }

        public void WriteSector(int sector, ReadOnlySpan<short> source)
        {
            Writes++;
            disk.WriteSector(sector, source);
        }
    }

    private static MemoryDisk Prepare()
    {
        MemoryDisk disk = new(Sectors);
        TfsVolume volume = TfsVolume.Format(disk, "X");
        volume.WriteFile("a", new short[SectorSize * 3]);
        volume.WriteFile("b", new short[10]);
        volume.MakeDirectory("d/e");
        volume.WriteFile("d/c", new short[SectorSize * 2]);
        for (int i = 0; i < 27; i++)
        {
            volume.WriteFile("full/f" + i, []);
        }
        return disk;
    }

    private static MemoryDisk Copy(MemoryDisk source)
    {
        MemoryDisk copy = new(source.SectorCount);
        short[] sector = new short[SectorSize];
        for (int i = 0; i < source.SectorCount; i++)
        {
            source.ReadSector(i, sector);
            copy.WriteSector(i, sector);
        }
        return copy;
    }

    private static void PokeWord(MemoryDisk disk, int sector, int offset, int value)
    {
        short[] data = new short[SectorSize];
        disk.ReadSector(sector, data);
        data[offset] = (short)T3.Lo(value);
        if (offset + 1 < SectorSize)
        {
            data[offset + 1] = (short)T3.Hi(value);
        }
        disk.WriteSector(sector, data);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-3)]
    [InlineData(5)]
    [InlineData(298)]
    [InlineData(Sectors)]
    [InlineData(100_000_000)]
    public void An_entry_that_starts_at_no_cluster_is_reported_and_refused(int start)
    {
        MemoryDisk disk = Prepare();
        PokeWord(disk, 298, (2 * TfsEntry.Length) + 17, start);     // the directory d
        PokeWord(disk, 298, TfsEntry.Length + 17, start);           // the file b
        CountingDisk counted = new(disk);
        TfsVolume volume = TfsVolume.Open(counted);
        IReadOnlyList<string> problems = volume.Check();
        Assert.Contains(problems, problem => problem.StartsWith($"\\d: points to cluster {start},", StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.StartsWith($"\\b: points to cluster {start},", StringComparison.Ordinal));
        int free = volume.FreeSectors;
        foreach (Action action in (Action[])[
            () => volume.WriteFile("d/new", new short[5]), () => volume.MakeDirectory("d/sub"), () => volume.Rename("a", "d/a"),
            () => volume.List("d"), () => volume.WriteFile("b", new short[5]), () => volume.ReadFile("b"), () => volume.Delete("b")])
        {
            Assert.Throws<TfsException>(action);
        }
        Assert.Equal(free, volume.FreeSectors);
        Assert.Equal(0, counted.Writes);
    }

    [Fact]
    public void Random_damage_ends_with_a_report_and_never_with_a_crash()
    {
        MemoryDisk good = Prepare();
        int[] directories = [298, .. TfsVolume.Open(good).List("").Where(entry => entry.IsDirectory).Select(entry => entry.Start)];
        int[] likely = [-1, 0, 1, -3, 298, 299, 300, 301, 302, 303, Sectors - 1, Sectors, T3.WordMax, -T3.WordMax];
        int[] fields = [0, 5, 16, 17, 17, 17, 19, 21, 23];
        Random random = new(4);
        int quiet = 0;
        for (int round = 0; round < 1500; round++)
        {
            MemoryDisk disk = Copy(good);
            List<string> story = [];
            for (int i = random.Next(1, 4); i > 0; i--)
            {
                int value = random.Next(3) == 0 ? random.Next(-T3.WordMax, T3.WordMax + 1) : likely[random.Next(likely.Length)];
                bool table = random.Next(3) == 0;
                int place = table ? 299 + random.Next(20) : (random.Next(8) * TfsEntry.Length) + fields[random.Next(fields.Length)];
                if (table)
                {
                    PokeWord(disk, 1, place * 2, value);
                    story.Add($"table[{place}] = {value}");
                }
                else
                {
                    int sector = directories[random.Next(directories.Length)];
                    PokeWord(disk, sector, place, value);
                    story.Add($"{sector}:{place} = {value}");
                }
            }
            string damage = string.Join(", ", story);
            Stopwatch watch = Stopwatch.StartNew();
            CountingDisk counted = new(disk);
            TfsVolume volume = TfsVolume.Open(counted);
            bool sound = volume.Check().Count == 0;
            quiet += sound ? 1 : 0;
            (string Name, Action Run)[] operations = [
                ("list", () => volume.List("")), ("list d", () => volume.List("d")), ("read a", () => volume.ReadFile("a")),
                ("read c", () => volume.ReadFile("d/c")), ("write a", () => volume.WriteFile("a", new short[SectorSize * 2])),
                ("write n", () => volume.WriteFile("n/n/n", new short[800])), ("write full", () => volume.WriteFile("full/new", new short[1])),
                ("write c", () => volume.WriteFile("d/c", new short[SectorSize * 80])), ("write e", () => volume.WriteFile("d/e/x", new short[1])),
                ("attributes", () => volume.SetAttributes("b", 9)), ("rename", () => volume.Rename("b", "d/b")), ("rename d", () => volume.Rename("d", "full/d")),
                ("too large", () => volume.WriteFile("z/z", new short[SectorSize * 300])), ("make", () => volume.MakeDirectory("full/q/r")),
                ("delete a", () => volume.Delete("a")), ("delete c", () => volume.Delete("full/d/c")), ("delete full", () => volume.Delete("full"))];
            foreach ((string name, Action run) in operations.OrderBy(_ => random.Next()))
            {
                int writes = counted.Writes;
                try
                {
                    run();
                }
                catch (TfsException)
                {
                    Assert.True(writes == counted.Writes, $"'{name}' failed and has written, after {damage}");
                }
                catch (Exception e)
                {
                    Assert.Fail($"'{name}' after {damage}: {e}");
                }
                if (sound)
                {
                    Assert.True(volume.Check().Count == 0, $"'{name}' damaged the disk, after {damage}: {string.Join(' ', volume.Check())}");
                }
            }
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"{watch.Elapsed} after {damage}");
        }
        Assert.InRange(quiet, 20, 1000);
    }
}
