using TernarySim.Core;

namespace TernarySim.Storage.Tests;

public sealed class DiskTests
{
    private static short[] Pattern(int seed)
    {
        short[] sector = new short[729];
        for (int i = 0; i < sector.Length; i++)
        {
            sector[i] = (short)T3.Wrap9((i * 977) + (seed * 31));
        }
        return sector;
    }

    [Fact]
    public void Memory_disk_saves_two_little_endian_bytes_per_tryte()
    {
        using TempFolder folder = new();
        MemoryDisk disk = new(400);
        disk.WriteSector(399, Pattern(3));
        disk.WriteSector(0, Enumerable.Repeat((short)-2, 729).ToArray());
        disk.Save(folder.File("a.img"));

        byte[] bytes = File.ReadAllBytes(folder.File("a.img"));
        Assert.Equal(400 * 1458, bytes.Length);
        Assert.Equal(new byte[] { 0xFE, 0xFF }, bytes[..2]);

        MemoryDisk loaded = MemoryDisk.Load(folder.File("a.img"));
        short[] sector = new short[729];
        loaded.ReadSector(399, sector);
        Assert.Equal(400, loaded.SectorCount);
        Assert.Equal(Pattern(3), sector);
    }

    [Fact]
    public void Disk_file_keeps_what_was_written_and_is_readable_while_open()
    {
        using TempFolder folder = new();
        string path = folder.File("c.img");
        DiskFile.Create(path, new MemoryDisk(400));
        short[] sector = new short[729];
        using (DiskFile disk = new(path))
        {
            disk.WriteSector(7, Pattern(1));
            using DiskFile reader = new(path, readOnly: true);
            reader.ReadSector(7, sector);
            Assert.Equal(Pattern(1), sector);
            Assert.Throws<UnauthorizedAccessException>(() => reader.WriteSector(7, Pattern(2)));
            Assert.ThrowsAny<IOException>(() => new DiskFile(path));
        }
        Assert.Equal(400 * 1458, new FileInfo(path).Length);
        MemoryDisk.Load(path).ReadSector(7, sector);
        Assert.Equal(Pattern(1), sector);
    }

    [Fact]
    public void Create_replaces_an_older_image()
    {
        using TempFolder folder = new();
        string path = folder.File("c.img");
        DiskFile.Create(path, new MemoryDisk(500));
        DiskFile.Create(path, new MemoryDisk(400));
        Assert.Single(Directory.GetFiles(folder.Path));
        using DiskFile disk = new(path);
        Assert.Equal(400, disk.SectorCount);
    }

    [Fact]
    public void Bad_requests_and_bad_files_are_refused()
    {
        using TempFolder folder = new();
        MemoryDisk memory = new(400);
        Assert.Throws<ArgumentOutOfRangeException>(() => memory.WriteSector(400, new short[729]));
        Assert.Throws<ArgumentOutOfRangeException>(() => memory.ReadSector(-1, new short[729]));
        Assert.Throws<ArgumentException>(() => memory.WriteSector(0, new short[728]));
        File.WriteAllBytes(folder.File("bad.img"), new byte[1000]);
        Assert.Throws<InvalidDataException>(() => new DiskFile(folder.File("bad.img")));
        Assert.Throws<InvalidDataException>(() => MemoryDisk.Load(folder.File("bad.img")));
    }

    [Fact]
    public void Values_that_are_not_trytes_never_reach_the_machine()
    {
        using TempFolder folder = new();
        byte[] bytes = new byte[1458];
        Array.Fill(bytes, (byte)0x7F);
        File.WriteAllBytes(folder.File("x.img"), bytes);
        short[] sector = new short[729];
        using DiskFile disk = new(folder.File("x.img"));
        disk.ReadSector(0, sector);
        Assert.All(sector, value => Assert.InRange(value, (short)-9841, (short)9841));
    }
}
