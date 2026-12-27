using TernarySim.Core;

namespace TernarySim.Storage.Tests;

public sealed class TfsVolumeTests
{
    private static readonly DateTime Stamp = new(2026, 12, 24, 13, 5, 9);

    private static short[] Data(int length, int seed = 1)
    {
        short[] data = new short[length];
        for (int i = 0; i < length; i++)
        {
            data[i] = (short)T3.Wrap9((i * 31L) + (seed * 1009));
        }
        return data;
    }

    private static int Word(ISectorStore disk, int sector, int offset)
    {
        short[] pair = new short[1458];
        disk.ReadSector(sector, pair.AsSpan(0, 729));
        disk.ReadSector(sector + 1, pair.AsSpan(729, 729));
        return T3.Join(pair[offset], pair[offset + 1]);
    }

    private static void SetFat(ISectorStore disk, int cluster, int value)
    {
        SetTryte(disk, cluster * 2, T3.Lo(value));
        SetTryte(disk, (cluster * 2) + 1, T3.Hi(value));
    }

    private static void SetTryte(ISectorStore disk, int offsetFromFat, int value)
    {
        Poke(disk, 1 + (offsetFromFat / 729), offsetFromFat % 729, value);
    }

    private static void Poke(ISectorStore disk, int sector, int offset, int value)
    {
        short[] data = new short[729];
        disk.ReadSector(sector, data);
        data[offset] = (short)value;
        disk.WriteSector(sector, data);
    }

    [Fact]
    public void Format_writes_the_parameter_block_and_the_fat()
    {
        MemoryDisk disk = new();
        TfsVolume volume = TfsVolume.Format(disk, "TERNDOS");
        short[] boot = new short[729];
        disk.ReadSector(0, boot);
        Assert.Equal((short)'T', boot[9]);
        Assert.Equal((short)'F', boot[10]);
        int[] expected = [1, 19683, 1, 54, 298, 299, 55, 0];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], T3.Join(boot[11 + (2 * i)], boot[12 + (2 * i)]));
        }
        Assert.Equal("TERNDOS", TryteText.Decode(boot.AsSpan(31, 7)));
        Assert.Equal(0, boot[38]);
        Assert.Equal(-3, Word(disk, 1, 0));
        Assert.Equal(-3, Word(disk, 1, 297 * 2));
        Assert.Equal(-1, Word(disk, 1, 298 * 2));
        Assert.Equal(0, Word(disk, 1, 299 * 2));
        Assert.Equal(19683 - 299, volume.FreeSectors);
        Assert.Equal("TERNDOS", volume.Label);
        Assert.Empty(volume.Check());
        Assert.Empty(volume.List("\\"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(728)]
    [InlineData(729)]
    [InlineData(730)]
    [InlineData(200000)]
    public void Files_come_back_after_reopening(int length)
    {
        MemoryDisk disk = new();
        TfsVolume.Format(disk, "X").WriteFile("C:\\Bin/Sub\\Hello.exe", Data(length), Stamp);
        TfsVolume volume = TfsVolume.Open(disk);
        Assert.Equal(Data(length), volume.ReadFile("/BIN/sub/HELLO.EXE"));
        TfsEntry entry = Assert.Single(volume.List("bin\\sub"));
        Assert.Equal("Hello.exe", entry.Name);
        Assert.Equal(length, entry.Size);
        Assert.Equal(Stamp, entry.Stamp);
        Assert.False(entry.IsDirectory);
        Assert.Equal(length == 0, entry.Start == 0);
        Assert.True(Assert.Single(volume.List("")).IsDirectory);
        Assert.Empty(volume.Check());
    }

    [Fact]
    public void The_entry_has_the_documented_layout()
    {
        MemoryDisk disk = new();
        TfsVolume.Format(disk, "X").WriteFile("a.b", Data(5), Stamp);
        short[] root = new short[729];
        disk.ReadSector(298, root);
        Assert.Equal(new short[] { 97, 46, 98, 0 }, root[..4]);
        Assert.Equal(0, root[16]);
        Assert.Equal(299, T3.Join(root[17], root[18]));
        Assert.Equal(5, T3.Join(root[19], root[20]));
        Assert.Equal(20261224, T3.Join(root[21], root[22]));
        Assert.Equal(130509, T3.Join(root[23], root[24]));
    }

    [Fact]
    public void Fat_words_cross_sector_borders()
    {
        MemoryDisk disk = new();
        TfsVolume volume = TfsVolume.Format(disk, "X");
        volume.WriteFile("big", Data(729 * 200));
        // Cluster 364 has its low tryte in the first FAT sector and its high tryte in the second.
        Assert.Equal(365, Word(disk, 1, 728));
        Assert.Equal(Data(729 * 200), TfsVolume.Open(disk).ReadFile("big"));
    }

    [Fact]
    public void Files_are_contiguous_when_a_gap_is_large_enough()
    {
        MemoryDisk disk = new();
        TfsVolume volume = TfsVolume.Format(disk, "X");
        volume.WriteFile("a", Data(729 * 2));
        volume.WriteFile("b", Data(729));
        volume.Delete("a");
        volume.WriteFile("c", Data(729 * 5));
        TfsEntry entry = volume.List("").Single(e => e.Name == "c");
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(entry.Start + i + 1, Word(disk, 1, (entry.Start + i) * 2));
        }
        volume.WriteFile("d", Data(729 * 2));
        Assert.Equal(299, volume.List("").Single(e => e.Name == "d").Start);
        Assert.Empty(volume.Check());
    }

    [Fact]
    public void Rewriting_deleting_and_a_full_disk_never_lose_sectors()
    {
        MemoryDisk disk = new(320);
        TfsVolume volume = TfsVolume.Format(disk, "X");
        Assert.Equal(21, volume.FreeSectors);
        volume.WriteFile("a", Data(729 * 12));
        volume.WriteFile("A", Data(729 * 15, 2), overOld: true);   // only fits when the old copy is given up
        Assert.Equal(Data(729 * 15, 2), volume.ReadFile("a"));
        TfsException full = Assert.Throws<TfsException>(() => volume.WriteFile("b", Data(729 * 7)));
        Assert.Equal(TfsException.DiskFull, full.Code);
        Assert.Throws<TfsException>(() => volume.WriteFile("a", Data(729 * 22)));
        Assert.Equal(Data(729 * 15, 2), volume.ReadFile("a"));
        Assert.Empty(volume.Check());
        volume.Delete("a");
        Assert.Equal(21, volume.FreeSectors);
        Assert.Empty(TfsVolume.Open(disk).Check());
    }

    [Fact]
    public void Fragmented_space_is_still_used()
    {
        MemoryDisk disk = new(320);
        TfsVolume volume = TfsVolume.Format(disk, "X");
        for (int i = 0; i < 21; i++)
        {
            volume.WriteFile("f" + i, Data(1));
        }
        for (int i = 0; i < 21; i += 2)
        {
            volume.Delete("f" + i);
        }
        volume.WriteFile("big", Data(729 * 11));
        Assert.Equal(0, volume.FreeSectors);
        Assert.Equal(Data(729 * 11), volume.ReadFile("big"));
        Assert.Empty(volume.Check());
    }

    [Fact]
    public void Directories_grow_past_one_sector_and_reuse_deleted_entries()
    {
        MemoryDisk disk = new();
        TfsVolume volume = TfsVolume.Format(disk, "X");
        for (int i = 0; i < 100; i++)
        {
            volume.WriteText("d/file" + i, "n" + i);
            volume.WriteText("root" + i, "r" + i);
        }
        int free = volume.FreeSectors;
        volume.Delete("d/file5");
        volume.WriteText("d/new", "x");
        Assert.Equal(free, volume.FreeSectors);
        volume = TfsVolume.Open(disk);
        Assert.Equal(100, volume.List("d").Count);
        Assert.Equal("new", volume.List("d")[5].Name);
        Assert.Equal("n99", volume.ReadText("D/FILE99"));
        Assert.Equal("r77", volume.ReadText("root77"));
        Assert.Empty(volume.Check());
    }

    [Fact]
    public void Errors_have_the_codes_of_the_operating_system()
    {
        TfsVolume volume = TfsVolume.Format(new MemoryDisk(400), "X");
        volume.WriteText("dir/file", "x");
        Assert.Equal(-2, Code(() => volume.ReadFile("nope")));
        Assert.Equal(-2, Code(() => volume.ReadFile("no/pe")));
        Assert.Equal(-2, Code(() => volume.List("nope")));
        Assert.Equal(-8, Code(() => volume.ReadFile("dir")));
        Assert.Equal(-8, Code(() => volume.WriteText("dir", "x")));
        Assert.Equal(-7, Code(() => volume.List("dir/file")));
        Assert.Equal(-7, Code(() => volume.WriteText("dir/file/x", "x")));
        Assert.Equal(-14, Code(() => volume.Delete("dir")));
        Assert.Equal(-3, Code(() => volume.MakeDirectory("dir/file")));
        Assert.Equal(-13, Code(() => volume.WriteText("seventeen-letters", "x")));
        Assert.Equal(-13, Code(() => volume.WriteText("a*b", "x")));
        Assert.Equal(-13, Code(() => volume.WriteText("a b", "x")));
        Assert.Equal(-13, Code(() => volume.WriteText("H:\\x", "x")));
        Assert.Equal(-5, Code(() => volume.Delete("\\")));
        volume.SetAttributes("dir/file", TfsEntry.ReadOnlyAttribute);
        Assert.Equal(-5, Code(() => volume.WriteText("dir/file", "x")));
        Assert.Equal(-5, Code(() => volume.Delete("dir/file")));
        Assert.True(volume.Exists("DIR/./x/../FILE"));
        Assert.True(volume.Exists("\\"));
        Assert.False(volume.Exists("dir/file/x"));
        Assert.Empty(volume.Check());
    }

    private static int Code(Action action)
    {
        return Assert.Throws<TfsException>(action).Code;
    }

    [Fact]
    public void Rename_changes_case_moves_and_protects()
    {
        TfsVolume volume = TfsVolume.Format(new MemoryDisk(400), "X");
        volume.WriteText("a/one", "1");
        volume.WriteText("two", "2");
        volume.Rename("a/one", "a/ONE");
        Assert.Equal("ONE", volume.List("a")[0].Name);
        volume.Rename("a/one", "three");
        Assert.Equal("1", volume.ReadText("three"));
        Assert.Empty(volume.List("a"));
        Assert.Equal(-3, Code(() => volume.Rename("two", "THREE")));
        volume.MakeDirectory("a/b/c");
        volume.MakeDirectory("a/b/c");
        Assert.Equal(-13, Code(() => volume.Rename("a", "a/b/c/d")));
        volume.Rename("a/b", "z");
        Assert.True(volume.Exists("z/c"));
        Assert.Empty(volume.Check());
    }

    [Fact]
    public void Boot_code_keeps_the_parameter_block()
    {
        MemoryDisk disk = new();
        TfsVolume volume = TfsVolume.Format(disk, "LABEL");
        volume.InstallKernel(Data(1000), -729360, -729000);
        volume.InstallBoot(Enumerable.Repeat((short)7, 700).ToArray());
        short[] boot = new short[729];
        disk.ReadSector(0, boot);
        Assert.Equal(7, boot[8]);
        Assert.Equal((short)'T', boot[9]);
        Assert.Equal(2, T3.Join(boot[25], boot[26]));
        Assert.Equal(-729360, T3.Join(boot[27], boot[28]));
        Assert.Equal(-729000, T3.Join(boot[29], boot[30]));
        Assert.Equal(0, boot[46]);
        Assert.Equal(7, boot[47]);
        Assert.Equal(0, boot[700]);
        short[] kernel = new short[1458];
        disk.ReadSector(55, kernel.AsSpan(0, 729));
        disk.ReadSector(56, kernel.AsSpan(729));
        Assert.Equal(Data(1000), kernel[..1000]);
        Assert.All(kernel[1000..], value => Assert.Equal(0, value));
        Assert.Throws<ArgumentException>(() => volume.InstallBoot(new short[730]));
        Assert.Throws<ArgumentException>(() => volume.InstallKernel(new short[(243 * 729) + 1], 0, 0));
        Assert.Empty(TfsVolume.Open(disk).Check());
    }

    [Fact]
    public void Open_refuses_a_disk_that_is_not_tfs()
    {
        Assert.Throws<TfsException>(() => TfsVolume.Open(new MemoryDisk()));
        Assert.Throws<ArgumentException>(() => TfsVolume.Format(new MemoryDisk(299), "X"));
    }

    [Fact]
    public void Check_finds_damage()
    {
        MemoryDisk disk = new();
        TfsVolume volume = TfsVolume.Format(disk, "X");
        volume.WriteFile("a", Data(729 * 3), Stamp);     // 299, 300, 301
        volume.WriteFile("b", Data(729 * 2), Stamp);     // 302, 303
        volume.MakeDirectory("d");                        // 304
        Assert.Empty(volume.Check());

        Assert.Contains("lost", Damage(disk, copy => SetFat(copy, 500, -1)));
        Assert.Contains("cross", Damage(disk, copy => SetFat(copy, 302, 300)));
        Assert.Contains("size", Damage(disk, copy => SetFat(copy, 300, -1)));
        Assert.Contains("size", Damage(disk, copy => Poke(copy, 298, 19, 5)));
        Assert.Contains("loop", Damage(disk, copy => SetFat(copy, 301, 299)));
        Assert.Contains("cluster", Damage(disk, copy => SetFat(copy, 299, 9_999_999)));
        Assert.Contains("free", Damage(disk, copy => SetFat(copy, 300, 0)));
        Assert.Contains("reserved", Damage(disk, copy => SetFat(copy, 10, 0)));
        Assert.Contains("name", Damage(disk, copy => Poke(copy, 298, 0, '*')));
        Assert.Contains("twice", Damage(disk, copy => Poke(copy, 298, 27, 'A')));
        Assert.Contains("directory", Damage(disk, copy => Poke(copy, 298, 54 + 17, 0)));
        Assert.Contains("attributes", Damage(disk, copy => Poke(copy, 298, 16, 200)));
    }

    private static string Damage(MemoryDisk disk, Action<ISectorStore> damage)
    {
        MemoryDisk copy = new(disk.SectorCount);
        short[] sector = new short[729];
        for (int i = 0; i < 600; i++)
        {
            disk.ReadSector(i, sector);
            copy.WriteSector(i, sector);
        }
        damage(copy);
        IReadOnlyList<string> problems = TfsVolume.Open(copy).Check();
        Assert.NotEmpty(problems);
        return string.Join('\n', problems).ToLowerInvariant();
    }

    [Fact]
    public void Random_work_matches_a_dictionary()
    {
        Random random = new(12345);
        MemoryDisk disk = new(700);
        TfsVolume volume = TfsVolume.Format(disk, "X");
        Dictionary<string, short[]> model = new(StringComparer.OrdinalIgnoreCase);
        for (int step = 0; step < 1500; step++)
        {
            string name = $"d{random.Next(4)}/{(random.Next(2) == 0 ? "f" : "F")}{random.Next(20)}";
            if (random.Next(3) > 0)
            {
                short[] data = Data(random.Next(8000), step);
                try
                {
                    volume.WriteFile(name, data);
                    model[name] = data;
                }
                catch (TfsException error) when (error.Code == TfsException.DiskFull)
                {
                }
            }
            else if (model.Remove(name))
            {
                volume.Delete(name);
            }
        }
        volume = TfsVolume.Open(disk);
        Assert.Empty(volume.Check());
        Assert.Equal(model.Count, Enumerable.Range(0, 4).Sum(d => volume.List("d" + d).Count));
        foreach (KeyValuePair<string, short[]> pair in model)
        {
            Assert.Equal(pair.Value, volume.ReadFile(pair.Key));
        }
    }
}
