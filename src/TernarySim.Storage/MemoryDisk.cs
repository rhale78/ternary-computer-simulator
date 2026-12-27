using TernarySim.Core;

namespace TernarySim.Storage;

public sealed class MemoryDisk : ISectorStore
{
    private readonly short[] _data;

    public MemoryDisk(int sectors = 19683)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sectors);
        SectorCount = sectors;
        _data = new short[sectors * SectorImage.SectorTrytes];
    }

    public int SectorCount { get; }

    public static MemoryDisk Load(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
        MemoryDisk disk = new(SectorImage.SectorsIn(stream.Length, path));
        byte[] bytes = new byte[SectorImage.SectorBytes];
        for (int sector = 0; sector < disk.SectorCount; sector++)
        {
            stream.ReadExactly(bytes);
            SectorImage.FromBytes(bytes, disk.Sector(sector));
        }
        return disk;
    }

    /// <summary>The content of an image file.</summary>
    public static MemoryDisk FromBytes(ReadOnlySpan<byte> image)
    {
        MemoryDisk disk = new(SectorImage.SectorsIn(image.Length, "This"));
        SectorImage.FromBytes(image, disk._data);
        return disk;
    }

    /// <summary>What an image file of these sectors holds.</summary>
    public static byte[] ToBytes(ReadOnlySpan<short> trytes)
    {
        byte[] image = new byte[2 * trytes.Length];
        SectorImage.ToBytes(trytes, image);
        return image;
    }

    /// <summary>All trytes, one sector after the other.</summary>
    public ReadOnlySpan<short> Trytes => _data;

    public void Save(string path)
    {
        SectorImage.Write(path, this);
    }

    public void ReadSector(int sector, Span<short> destination)
    {
        SectorImage.CheckRequest(sector, SectorCount, destination.Length);
        Sector(sector).CopyTo(destination);
    }

    public void WriteSector(int sector, ReadOnlySpan<short> source)
    {
        SectorImage.CheckRequest(sector, SectorCount, source.Length);
        source.CopyTo(Sector(sector));
    }

    private Span<short> Sector(int sector)
    {
        return _data.AsSpan(sector * SectorImage.SectorTrytes, SectorImage.SectorTrytes);
    }
}
