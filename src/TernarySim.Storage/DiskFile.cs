using Microsoft.Win32.SafeHandles;
using TernarySim.Core;

namespace TernarySim.Storage;

/// <summary>
/// A disk image used in place. Every sector goes to the operating system in one write as soon as it is
/// written, so stopping this process loses nothing; <see cref="Flush"/> also covers a power cut.
/// One writer at a time; read-only openers may look on.
/// </summary>
public sealed class DiskFile : ISectorStore, IDisposable
{
    private readonly SafeFileHandle _file;
    private readonly bool _readOnly;

    /// <summary>Null on Windows and for readers, see <see cref="LockForWriting"/>.</summary>
    private readonly FileStream? _lock;

    public DiskFile(string path)
        : this(path, false)
    {
    }

    public DiskFile(string path, bool readOnly)
    {
        _readOnly = readOnly;
        _lock = readOnly || OperatingSystem.IsWindows() ? null : LockForWriting(path);
        try
        {
            _file = readOnly
                ? File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                : File.OpenHandle(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        }
        catch
        {
            _lock?.Dispose();
            throw;
        }
        try
        {
            SectorCount = SectorImage.SectorsIn(RandomAccess.GetLength(_file), path);
        }
        catch
        {
            _file.Dispose();
            _lock?.Dispose();
            throw;
        }
    }

    public int SectorCount { get; }

    /// <summary>
    /// Windows lets nobody else write to a file that was opened with FileShare.Read. Linux and macOS know only "all" or "nobody", which
    /// would shut out the readers, too. So the writer there locks a small file beside the image. (Added 2026-12-26: two servers with one data
    /// folder would have written to one disk.) The system gives the lock back when the program ends in any way.
    /// </summary>
    /// <exception cref="IOException">Somebody else writes to this disk.</exception>
    private static FileStream LockForWriting(string path)
    {
        return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
    }

    /// <summary>Copies a disk into an image file, replacing an older one only when the copy is complete.</summary>
    public static void Create(string path, ISectorStore source)
    {
        SectorImage.Write(path, source);
    }

    public void ReadSector(int sector, Span<short> destination)
    {
        SectorImage.CheckRequest(sector, SectorCount, destination.Length);
        Span<byte> bytes = stackalloc byte[SectorImage.SectorBytes];
        int done = 0;
        while (done < bytes.Length)
        {
            int read = RandomAccess.Read(_file, bytes[done..], ((long)sector * SectorImage.SectorBytes) + done);
            if (read == 0)
            {
                throw new EndOfStreamException("The disk image became shorter while in use.");
            }
            done += read;
        }
        SectorImage.FromBytes(bytes, destination);
    }

    public void WriteSector(int sector, ReadOnlySpan<short> source)
    {
        SectorImage.CheckRequest(sector, SectorCount, source.Length);
        if (_readOnly)
        {
            throw new UnauthorizedAccessException("The disk image was opened read-only.");
        }
        Span<byte> bytes = stackalloc byte[SectorImage.SectorBytes];
        SectorImage.ToBytes(source, bytes);
        RandomAccess.Write(_file, bytes, (long)sector * SectorImage.SectorBytes);
    }

    public void Flush()
    {
        if (!_readOnly)
        {
            RandomAccess.FlushToDisk(_file);
        }
    }

    public void Dispose()
    {
        if (!_file.IsClosed)
        {
            Flush();
            _file.Dispose();
            _lock?.Dispose();
        }
    }
}
