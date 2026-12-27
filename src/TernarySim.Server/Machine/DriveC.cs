using TernarySim.Core;

namespace TernarySim.Server.Machine;

/// <summary>The hard disk, once there is one. It appears when the system has been built.</summary>
public sealed class DriveC : IDisposable
{
    private volatile BufferedDisk? _disk;

    public BufferedDisk? Disk => _disk;

    public ISectorStore? Store => _disk;

    public void Insert(BufferedDisk disk)
    {
        _disk = disk;
    }

    public void Dispose()
    {
        _disk?.Dispose();
    }
}
