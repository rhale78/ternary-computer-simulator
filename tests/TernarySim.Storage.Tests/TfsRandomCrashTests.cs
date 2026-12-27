using TernarySim.Core;

namespace TernarySim.Storage.Tests;

/// <summary>Random work on small, nearly full disks. The process dies after every single sector write, and the disk is read again.</summary>
public sealed class TfsRandomCrashTests
{
    private const int SectorSize = 729;

    /// <summary>Remembers every write, so that the disk can be put together as it was after each of them.</summary>
    private sealed class RecordingDisk(MemoryDisk disk) : ISectorStore
    {
        public List<(int Sector, short[] Data)> Writes { get; } = [];

        public int SectorCount => disk.SectorCount;

        public void ReadSector(int sector, Span<short> destination)
        {
            disk.ReadSector(sector, destination);
        }

        public void WriteSector(int sector, ReadOnlySpan<short> source)
        {
            Writes.Add((sector, source[..SectorSize].ToArray()));
            disk.WriteSector(sector, source);
        }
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

    private static void ReadAll(TfsVolume volume, string folder, Dictionary<string, short[]?> found)
    {
        foreach (TfsEntry entry in volume.List(folder))
        {
            string path = folder + "/" + entry.Name;
            Assert.False(found.ContainsKey(path), path + " is there twice");
            found[path] = entry.IsDirectory ? null : volume.ReadFile(path);
            if (entry.IsDirectory)
            {
                ReadAll(volume, path, found);
            }
        }
    }

    private static Dictionary<string, short[]?> ReadAll(TfsVolume volume)
    {
        Dictionary<string, short[]?> found = new(StringComparer.OrdinalIgnoreCase);
        ReadAll(volume, "", found);
        return found;
    }

    private static bool Same(short[]? a, short[]? b)
    {
        return a is null ? b is null : b is not null && a.AsSpan().SequenceEqual(b);
    }

    private static void Compare(Dictionary<string, short[]?> wanted, Dictionary<string, short[]?> found, string story)
    {
        Assert.True(wanted.Count == found.Count, $"{story}: {string.Join(' ', found.Keys)} instead of {string.Join(' ', wanted.Keys)}");
        foreach ((string path, short[]? data) in wanted)
        {
            Assert.True(found.TryGetValue(path, out short[]? present) && Same(data, present), $"{story}: {path} is wrong");
        }
    }

    [Theory]
    [InlineData(1, 316, 0)]
    [InlineData(2, 330, 0)]
    [InlineData(3, 345, 0)]
    [InlineData(4, 380, 60)]        // cluster 364, whose table entry lies across two sectors, is in use
    [InlineData(5, 10_300, 9_960)]  // clusters above 9841, whose numbers need their second tryte
    public void Files_have_old_or_new_contents_after_every_write(int seed, int sectors, int ballast)
    {
        Random random = new(seed);
        MemoryDisk disk = new(sectors);
        RecordingDisk recorded = new(disk);
        TfsVolume volume = TfsVolume.Format(recorded, "X");
        if (ballast > 0)
        {
            volume.WriteFile("/ballast", Enumerable.Repeat((short)-5, ballast * SectorSize).ToArray());
        }
        Dictionary<string, short[]?> model = ReadAll(volume);
        string[] folders = ["", "/a", "/a/b", "/c", "/n1", "/n1/n2"];
        int full = 0;
        int rounds = ballast > 1000 ? 60 : 350;
        for (int round = 0; round < rounds; round++)
        {
            string Any()
            {
                return folders[random.Next(folders.Length)] + "/f" + random.Next(random.Next(3) == 0 ? 60 : 6);
            }
            string from = Any();
            string to = Any();
            // Every write has contents of its own, so that a mixture cannot hide.
            short[] data = new short[random.Next(6) == 0 ? 0 : random.Next(1, random.Next(4) == 0 ? 16 * SectorSize : 3 * SectorSize)];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = (short)(((round * 37) + (i / SectorSize) + 1) % 9000);
            }
            int kind = random.Next(10);
            string story = $"seed {seed}, round {round}: " + (kind < 6 ? $"write {from} ({data.Length})" : kind < 8 ? $"rename {from} {to}" : $"delete {from}");
            MemoryDisk start = Copy(disk);
            recorded.Writes.Clear();
            Dictionary<string, short[]?> before = new(model, StringComparer.OrdinalIgnoreCase);
            try
            {
                if (kind < 6)
                {
                    volume.WriteFile(from, data);
                    for (int slash = from.IndexOf('/', 1); slash > 0; slash = from.IndexOf('/', slash + 1))
                    {
                        model[from[..slash]] = null;
                    }
                    model[from] = data;
                }
                else if (kind < 8)
                {
                    volume.Rename(from, to);
                    model.Remove(from, out short[]? moved);
                    model[to] = moved;
                }
                else
                {
                    volume.Delete(from);
                    model.Remove(from);
                }
            }
            catch (TfsException error)
            {
                Assert.True(recorded.Writes.Count == 0, $"{story} has failed and written: {error.Message}");
                full += error.Code == TfsException.DiskFull ? 1 : 0;
                continue;
            }
            Assert.True(volume.Check().Count == 0, $"{story}: {string.Join(' ', volume.Check())}");
            Compare(model, ReadAll(volume), story);
            Assert.Equal(TfsVolume.Open(disk).FreeSectors, volume.FreeSectors);

            for (int i = 0; i < recorded.Writes.Count; i++)
            {
                string when = $"{story}, dead after {i} writes";
                TfsVolume after = TfsVolume.Open(start);
                foreach (string problem in after.Check())
                {
                    Assert.True(problem.Contains("lost clusters") || (kind is 6 or 7 && problem.Contains("cross linked")), $"{when}: {problem}");
                }
                Dictionary<string, short[]?> found = ReadAll(after);
                foreach ((string path, short[]? content) in found)
                {
                    bool known = (before.TryGetValue(path, out short[]? old) && Same(old, content))
                        || (model.TryGetValue(path, out short[]? now) && Same(now, content));
                    Assert.True(known, $"{when}: {path} is neither old nor new");
                }
                foreach (string path in before.Keys)
                {
                    bool leaves = kind >= 6 && path.Equals(from, StringComparison.OrdinalIgnoreCase);
                    Assert.True(found.ContainsKey(path) || (leaves && (kind >= 8 || found.ContainsKey(to))), $"{when}: {path} is gone");
                }
                start.WriteSector(recorded.Writes[i].Sector, recorded.Writes[i].Data);
            }
        }
        Assert.True(full > 0, "The disk was never full.");
    }

    /// <summary>What a crash leaves behind must not be in the way of the work that follows.</summary>
    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    public void Work_goes_on_after_a_crash(int seed)
    {
        Random random = new(seed);
        MemoryDisk disk = new(340);
        TfsVolume.Format(disk, "X");
        for (int round = 0; round < 300; round++)
        {
            MemoryDisk next = Copy(disk);
            RecordingDisk recorded = new(next);
            TfsVolume volume = TfsVolume.Open(recorded);
            string path = (random.Next(2) == 0 ? "" : "d" + random.Next(3) + "/") + "f" + random.Next(40);
            short[] data = new short[random.Next(4 * SectorSize)];
            Array.Fill(data, (short)(round + 1));
            try
            {
                if (random.Next(3) == 0)
                {
                    volume.Delete(path);
                }
                else
                {
                    volume.WriteFile(path, data);
                    Assert.Equal(data, volume.ReadFile(path));
                }
            }
            catch (TfsException)
            {
                Assert.Empty(recorded.Writes);
                continue;
            }
            foreach ((int sector, short[] written) in recorded.Writes.Take(random.Next(recorded.Writes.Count + 1)))
            {
                disk.WriteSector(sector, written);
            }
            TfsVolume after = TfsVolume.Open(disk);
            Assert.All(after.Check(), problem => Assert.Contains("lost clusters", problem));
            foreach (short[]? content in ReadAll(after).Values)
            {
                Assert.True(content is null || content.Distinct().Count() <= 1, $"seed {seed}, round {round}: a mixture");
            }
        }
    }

    /// <summary>Whole sectors of rubbish, table words that link files with directories, and every operation on what is left.</summary>
    [Fact]
    public void Every_operation_ends_on_a_disk_full_of_rubbish()
    {
        MemoryDisk good = new(360);
        TfsVolume prepared = TfsVolume.Format(good, "X");
        prepared.WriteFile("a", new short[SectorSize * 4]);
        prepared.WriteFile("d/e/b", new short[SectorSize * 2]);
        for (int i = 0; i < 40; i++)
        {
            prepared.WriteFile("d/many" + i, new short[i % 3]);
        }
        int used = 61 - prepared.FreeSectors;
        Random random = new(8);
        for (int round = 0; round < 3000; round++)
        {
            MemoryDisk disk = Copy(good);
            short[] sector = new short[SectorSize];
            string damage = "";
            for (int i = random.Next(1, 5); i > 0; i--)
            {
                int kind = random.Next(4);
                int target = kind == 0 ? 0 : kind == 1 ? 1 : 298 + random.Next(used);
                disk.ReadSector(target, sector);
                int from = kind == 0 ? 9 + random.Next(20) : kind == 1 ? 596 + random.Next(2 * used) : random.Next(3) * random.Next(243);
                int count = kind == 0 ? 1 : kind == 1 ? random.Next(1, 4) : random.Next(3) == 0 ? SectorSize - from : random.Next(1, 30);
                for (int at = from; at < Math.Min(from + count, SectorSize); at++)
                {
                    sector[at] = (short)(random.Next(2) == 0 ? 298 + random.Next(62) : random.Next(3) == 0 ? random.Next(-1, 2) : random.Next(-9841, 9842));
                }
                disk.WriteSector(target, sector);
                damage += $" {target}:{from}+{count}";
            }
            RecordingDisk recorded = new(disk);
            TfsVolume volume;
            try
            {
                volume = TfsVolume.Open(recorded);
            }
            catch (TfsException)
            {
                continue;
            }
            string[] names = ["a", "d", "d/e", "d/e/b", "d/many3", "d/many39", "new", "d/new", "d/e/new/new", .. Names(volume)];
            for (int step = 0; step < 12; step++)
            {
                string one = names[random.Next(names.Length)];
                string two = names[random.Next(names.Length)];
                int what = random.Next(9);
                int free = volume.FreeSectors;
                recorded.Writes.Clear();
                try
                {
                    switch (what)
                    {
                        case 0: volume.Check(); break;
                        case 1: volume.List(one); break;
                        case 2: volume.ReadFile(one); break;
                        case 3: volume.WriteFile(one, new short[random.Next(SectorSize * 70)]); break;
                        case 4: volume.Rename(one, two); break;
                        case 5: volume.Delete(one); break;
                        case 6: volume.MakeDirectory(one); break;
                        case 7: volume.SetAttributes(one, random.Next(41)); break;
                        case 8: volume.Exists(one); break;
                    }
                }
                catch (TfsException)
                {
                    Assert.True(recorded.Writes.Count == 0 && volume.FreeSectors == free, $"round {round}: {what} {one} {two} failed and has written, after{damage}");
                }
                catch (Exception e)
                {
                    Assert.Fail($"round {round}: {what} {one} {two} after{damage}: {e}");
                }
                Assert.All(recorded.Writes, write => Assert.True(write.Sector is > 0 and < 360 and not (>= 55 and < 298),
                    $"round {round}: {what} {one} {two} wrote sector {write.Sector} of the system, after{damage}"));
            }
        }
    }

    private static IEnumerable<string> Names(TfsVolume volume)
    {
        try
        {
            return volume.List("").Select(entry => entry.Name).ToList();
        }
        catch (TfsException)
        {
            return [];
        }
    }
}
