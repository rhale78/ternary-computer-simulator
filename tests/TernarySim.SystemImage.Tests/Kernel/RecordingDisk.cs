using TernarySim.Core;
using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>Remembers every sector that is written, so that the disk can be looked at as it was when the power failed after any of them.</summary>
internal sealed class RecordingDisk : ISectorStore
{
    private readonly MemoryDisk _disk;
    private readonly MemoryDisk _start;
    private readonly List<(int Sector, short[] Data)> _writes = [];

    public RecordingDisk(MemoryDisk disk)
    {
        _disk = disk;
        _start = new MemoryDisk(disk.SectorCount);
        short[] sector = new short[729];
        for (int i = 0; i < disk.SectorCount; i++)
        {
            disk.ReadSector(i, sector);
            _start.WriteSector(i, sector);
        }
    }

    public int SectorCount => _disk.SectorCount;

    public void ReadSector(int sector, Span<short> destination)
    {
        _disk.ReadSector(sector, destination);
    }

    public void WriteSector(int sector, ReadOnlySpan<short> source)
    {
        _writes.Add((sector, source[..729].ToArray()));
        _disk.WriteSector(sector, source);
    }

    /// <summary>Shows the disk before the first write and after each. Once only: the disk from the start is used up.</summary>
    public void AfterEachWrite(Action<TfsVolume, string> look)
    {
        for (int i = 0; i <= _writes.Count; i++)
        {
            if (i > 0)
            {
                _start.WriteSector(_writes[i - 1].Sector, _writes[i - 1].Data);
            }
            look(TfsVolume.Open(_start), $"after {i} of {_writes.Count} writes");
        }
    }
}
