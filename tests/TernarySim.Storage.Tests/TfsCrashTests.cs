using TernarySim.Core;

namespace TernarySim.Storage.Tests;

/// <summary>What is on the disk when an operation fails, or when the program dies in the middle of one.</summary>
public sealed class TfsCrashTests
{
    private const int SectorSize = 729;

    /// <summary>Stops every write from a certain one on, as a killed process does.</summary>
    private sealed class DyingDisk(MemoryDisk disk, int writesLeft) : ISectorStore
    {
        public int Writes { get; private set; }

        public int SectorCount => disk.SectorCount;

        public void ReadSector(int sector, Span<short> destination)
        {
            disk.ReadSector(sector, destination);
        }

        public void WriteSector(int sector, ReadOnlySpan<short> source)
        {
            if (Writes == writesLeft)
            {
                throw new OperationCanceledException("The process has died.");
            }
            Writes++;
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

    private static short[] Content(MemoryDisk disk)
    {
        short[] all = new short[disk.SectorCount * SectorSize];
        for (int i = 0; i < disk.SectorCount; i++)
        {
            disk.ReadSector(i, all.AsSpan(i * SectorSize, SectorSize));
        }
        return all;
    }

    private static short[] Filled(int sectors, int value)
    {
        return Enumerable.Repeat((short)value, sectors * SectorSize).ToArray();
    }

    /// <summary>A disk with 21 sectors for files, of which so many are free.</summary>
    private static MemoryDisk Small(int free, Action<TfsVolume>? prepare = null)
    {
        MemoryDisk disk = new(320);
        TfsVolume volume = TfsVolume.Format(disk, "X");
        prepare?.Invoke(volume);
        volume.WriteFile("fill", Filled(volume.FreeSectors - free, 99));
        Assert.Equal(free, volume.FreeSectors);
        return disk;
    }

    private static void FillRoot(TfsVolume volume)
    {
        for (int i = 0; i < 26; i++)
        {
            volume.WriteFile("f" + i, []);
        }
    }

    [Theory]
    [InlineData("a/b/c", 2, 1, false)]     // two directories and a file need three
    [InlineData("a/b/c", 1, 1, false)]
    [InlineData("new", 1, 1, true)]        // the root must grow, too
    [InlineData("a/new", 2, 1, true)]
    [InlineData("a/b/", 1, 0, false)]
    [InlineData("a/", 1, 0, true)]
    public void A_write_that_does_not_fit_changes_nothing(string path, int free, int sectors, bool fullRoot)
    {
        MemoryDisk disk = Small(free, fullRoot ? FillRoot : null);
        short[] before = Content(disk);
        TfsVolume volume = TfsVolume.Open(disk);
        Action write = path.EndsWith('/') ? () => volume.MakeDirectory(path) : () => volume.WriteFile(path, Filled(sectors, 5));
        TfsException full = Assert.Throws<TfsException>(write);
        Assert.Equal(TfsException.DiskFull, full.Code);
        Assert.Equal(before, Content(disk));
        // The table in memory must agree with the disk as well.
        Assert.Equal(TfsVolume.Open(disk).FreeSectors, volume.FreeSectors);
    }

    [Fact]
    public void A_write_that_just_fits_works()
    {
        MemoryDisk disk = Small(5, FillRoot);
        TfsVolume volume = TfsVolume.Open(disk);
        volume.WriteFile("a/b/c", Filled(2, 5));
        Assert.Equal(0, volume.FreeSectors);
        Assert.Equal(Filled(2, 5), TfsVolume.Open(disk).ReadFile("a/b/c"));
        Assert.Empty(TfsVolume.Open(disk).Check());
    }

    [Fact]
    public void A_bad_name_on_the_way_changes_nothing()
    {
        MemoryDisk disk = Small(9);
        short[] before = Content(disk);
        TfsVolume volume = TfsVolume.Open(disk);
        Assert.Throws<TfsException>(() => volume.WriteFile("a/b*c/d", Filled(1, 5)));
        Assert.Throws<TfsException>(() => volume.MakeDirectory("a/b*c"));
        Assert.Equal(before, Content(disk));
    }

    /// <summary>Runs an operation again and again, and lets the process die one write later every time.</summary>
    private static void DieEverywhere(MemoryDisk start, Action<TfsVolume> operation, Action<TfsVolume> verify, string allowed = "lost clusters")
    {
        for (int writes = 0; ; writes++)
        {
            MemoryDisk disk = Copy(start);
            bool died = false;
            try
            {
                operation(TfsVolume.Open(new DyingDisk(disk, writes)));
            }
            catch (OperationCanceledException)
            {
                died = true;
            }
            TfsVolume after = TfsVolume.Open(disk);
            Assert.All(after.Check(), problem => Assert.Contains(allowed, problem));
            verify(after);
            if (!died)
            {
                Assert.Empty(after.Check());
                Assert.True(writes > 0);
                return;
            }
        }
    }

    [Theory]
    [InlineData(0, 10)]      // only fits into the old sectors
    [InlineData(4, 12)]      // fits when the old ones are used as well
    public void A_file_that_would_only_fit_over_its_old_self_is_refused_and_the_old_one_stays(int free, int sectors)
    {
        MemoryDisk disk = Small(free, volume => volume.WriteFile("file", Filled(10, 1)));
        short[] before = Content(disk);
        TfsException full = Assert.Throws<TfsException>(() => TfsVolume.Open(disk).WriteFile("file", Filled(sectors, 2)));
        Assert.Equal(TfsException.DiskFull, full.Code);
        Assert.Equal(before, Content(disk));
        // A disk that is only a copy can take the risk.
        TfsVolume.Open(disk).WriteFile("file", Filled(sectors, 2), overOld: true);
        Assert.Equal(Filled(sectors, 2), TfsVolume.Open(disk).ReadFile("file"));
        Assert.Empty(TfsVolume.Open(disk).Check());
    }

    [Theory]
    [InlineData(10, 10)]
    [InlineData(9, 7)]
    public void Replacing_a_file_never_shows_a_mixture(int free, int sectors)
    {
        MemoryDisk start = Small(free, volume => volume.WriteFile("file", Filled(10, 1)));
        DieEverywhere(start, volume => volume.WriteFile("file", Filled(sectors, 2)), volume =>
        {
            short[] now = volume.ReadFile("file");
            bool whole = now.AsSpan().SequenceEqual(Filled(10, 1)) || now.AsSpan().SequenceEqual(Filled(sectors, 2));
            Assert.True(whole, $"The file has {now.Length} trytes, the first is {(now.Length > 0 ? now[0] : 0)}.");
            Assert.Equal(Filled(21 - 10 - free, 99), volume.ReadFile("fill"));
        });
    }

    [Fact]
    public void Creating_moving_and_deleting_survive_a_crash()
    {
        MemoryDisk start = Small(8, FillRoot);
        DieEverywhere(start, volume => volume.WriteFile("a/b/c", Filled(3, 2)), volume =>
        {
            Assert.True(!volume.Exists("a/b/c") || volume.ReadFile("a/b/c").AsSpan().SequenceEqual(Filled(3, 2)));
            Assert.Equal(26 + 1, volume.List("").Count(entry => !entry.IsDirectory));
        });
        MemoryDisk moved = Small(8, volume => volume.WriteFile("a/x", Filled(3, 2)));
        // Between the two entries the file has two names, but it is never gone and never wrong.
        DieEverywhere(moved, volume => volume.Rename("a/x", "y"), volume =>
        {
            Assert.Equal(Filled(3, 2), volume.ReadFile(volume.Exists("y") ? "y" : "a/x"));
        }, "cross linked");
        DieEverywhere(moved, volume => volume.Delete("a/x"), volume =>
        {
            Assert.True(!volume.Exists("a/x") || volume.ReadFile("a/x").AsSpan().SequenceEqual(Filled(3, 2)));
        });
    }

    /// <summary>The table entry of the old last cluster and that of the new one can be in different sectors.</summary>
    [Fact]
    public void A_directory_that_grows_far_away_survives_a_crash()
    {
        MemoryDisk start = new(1200);
        TfsVolume volume = TfsVolume.Format(start, "X");
        FillRoot(volume);
        volume.WriteFile("big", Filled(800, 1));
        DieEverywhere(start, v => v.WriteFile("new", Filled(1, 2)), v => Assert.Equal(27 + (v.Exists("new") ? 1 : 0), v.List("").Count));
    }

    /// <summary>The table entry of cluster 364 lies across two sectors, and a number above 9841 changes both of them.</summary>
    [Fact]
    public void A_directory_never_ends_in_a_cluster_whose_table_entry_takes_two_writes()
    {
        MemoryDisk start = new(10_000);
        TfsVolume volume = TfsVolume.Format(start, "X");
        volume.WriteFile("first", Filled(364 - 299, 1));
        for (int i = 0; i < 27; i++)
        {
            volume.WriteFile("d/f" + i, []);
        }
        volume.WriteFile("big", Filled(9_600, 1));
        DieEverywhere(start, v => v.WriteFile("d/new", Filled(1, 2)), v => Assert.Equal(27 + (v.Exists("d/new") ? 1 : 0), v.List("d").Count));
    }

    [Theory]
    [InlineData("CON")]
    [InlineData("nul")]
    [InlineData("com1")]
    public void Device_names_are_refused_but_old_files_can_be_saved(string name)
    {
        MemoryDisk disk = new(400);
        TfsVolume volume = TfsVolume.Format(disk, "X");
        volume.WriteText("d/one", "1");
        foreach (Action wrong in (Action[])[
            () => volume.WriteText(name, "x"), () => volume.WriteText("d/" + name, "x"),
            () => volume.Rename("d/one", name), () => volume.Rename("d/one", "d/" + name), () => volume.Rename("d", name),
            () => volume.MakeDirectory(name), () => volume.MakeDirectory("d/" + name), () => volume.MakeDirectory(name + "/deeper"), () => volume.WriteText(name + "/a", "x")])
        {
            TfsException error = Assert.Throws<TfsException>(wrong);
            Assert.Equal(TfsException.BadArgument, error.Code);
            Assert.Contains("device", error.Message);
        }
        volume.WriteText("d/CON.TXT", "fine");
        // An older version made such a file: its name is in the first entry of d.
        short[] sector = new short[SectorSize];
        int start = volume.List("").Single().Start;
        disk.ReadSector(start, sector);
        TryteText.Encode(name).CopyTo(sector, 0);
        disk.WriteSector(start, sector);
        Assert.Equal("1", volume.ReadText("d/" + name));
        volume.Rename("d/" + name, "d/saved");
        Assert.Equal("1", volume.ReadText("d/saved"));
        disk.WriteSector(start, sector);
        volume.Delete("d/" + name);
        Assert.False(volume.Exists("d/" + name));
        Assert.Empty(volume.Check());
    }
}
