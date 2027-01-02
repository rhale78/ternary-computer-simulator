using System.Buffers.Binary;
using System.Runtime.InteropServices;
using TernarySim.Core;
using TernarySim.Storage;

namespace TernarySim.Server.Machine;

/// <summary>
/// Drive C as the machine sees it: a copy in memory, so that the machine thread never waits for the real disk.
/// Changed sectors go to the image file from a background thread within a fraction of a second.
/// Safe to use from several threads.
/// </summary>
public sealed class BufferedDisk : ISectorStore, IDisposable
{
    private const int SectorSize = 729;
    private const int SectorEntry = sizeof(int) + (SectorSize * sizeof(short));
    private const int FlushDelayMs = 100;
    private const int RetryDelayMs = 2000;
    private const int MaxReads = 5;

    /// <summary>After so many failures in one round the whole file is out of reach, and the rest waits. Only the last round tries all.</summary>
    private const int MaxRefused = 100;

    private readonly Lock _lock = new Lock();
    private readonly short[] _trytes;
    private readonly int[] _versions;
    private readonly HashSet<int> _changed = new HashSet<int>();
    private readonly DiskFile? _file;
    private readonly ILogger? _log;
    private readonly AutoResetEvent _wake = new AutoResetEvent(false);
    private readonly Thread? _writer;
    private volatile bool _stopping;

    public BufferedDisk(string path, ILogger log)
    {
        _log = log;
        _file = new DiskFile(path);
        SectorCount = _file.SectorCount;
        _trytes = new short[SectorCount * SectorSize];
        _versions = new int[SectorCount];
        for (int i = 0; i < SectorCount; i++)
        {
            _file.ReadSector(i, _trytes.AsSpan(i * SectorSize, SectorSize));
        }
        _writer = new Thread(WriteLoop) { Name = "Disk writer", IsBackground = true };
        _writer.Start();
    }

    /// <summary>A drive without a file and without a thread, for a page that has neither. <see cref="TakeWritten"/> says what has changed.</summary>
    /// <param name="trytes">The whole disk. It belongs to this object from now on.</param>
    public BufferedDisk(short[] trytes)
    {
        if (trytes.Length == 0 || trytes.Length % SectorSize != 0)
        {
            throw new InvalidDataException("A disk has whole sectors of 729 trytes.");
        }
        _trytes = trytes;
        SectorCount = trytes.Length / SectorSize;
        _versions = new int[SectorCount];
    }

    public int SectorCount { get; }

    /// <summary>
    /// Sectors that were written since the last call: for each its number in four bytes and its trytes in two bytes each, low byte first.
    /// Only for a drive without a file.
    /// </summary>
    /// <param name="most">So many sectors at a time.</param>
    public byte[] TakeWritten(int most)
    {
        using MemoryStream written = new MemoryStream();
        short[] sector = new short[SectorSize];
        byte[] bytes = new byte[SectorEntry];
        for (int i = 0; i < most && TakeChanged(sector, out int number); i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes, number);
            MemoryMarshal.AsBytes(sector.AsSpan()).CopyTo(bytes.AsSpan(sizeof(int)));
            written.Write(bytes);
        }
        return written.ToArray();
    }

    /// <summary>Puts sectors back that <see cref="TakeWritten"/> gave. They do not count as changed.</summary>
    /// <exception cref="InvalidDataException">The bytes are none of these.</exception>
    public void PutWritten(ReadOnlySpan<byte> written)
    {
        if (written.Length % SectorEntry != 0)
        {
            throw new InvalidDataException("These are no sectors of a disk.");
        }
        for (; written.Length > 0; written = written[SectorEntry..])
        {
            int number = BinaryPrimitives.ReadInt32LittleEndian(written);
            if (number < 0 || number >= SectorCount)
            {
                throw new InvalidDataException($"This disk has no sector {number}.");
            }
            lock (_lock)
            {
                written.Slice(sizeof(int), SectorSize * sizeof(short)).CopyTo(MemoryMarshal.AsBytes(_trytes.AsSpan(number * SectorSize, SectorSize)));
                _versions[number]++;
            }
        }
    }

    /// <summary>Raised from the writer thread when the image file cannot be written; once, however often it is tried again.</summary>
    public event Action<string>? Failed;

    public void ReadSector(int sector, Span<short> destination)
    {
        lock (_lock)
        {
            _trytes.AsSpan(sector * SectorSize, SectorSize).CopyTo(destination);
        }
    }

    public void WriteSector(int sector, ReadOnlySpan<short> source)
    {
        lock (_lock)
        {
            source[..SectorSize].CopyTo(_trytes.AsSpan(sector * SectorSize, SectorSize));
            _versions[sector]++;
            _changed.Add(sector);
        }
        _wake.Set();
    }

    /// <summary>
    /// Reads several sectors as they were at one moment, although the machine goes on writing. When it changes one of them in
    /// between, everything is read again, and in the end from a copy of the whole disk. So <paramref name="read"/> can run
    /// more than once and must have no other effect.
    /// </summary>
    public T ReadTogether<T>(Func<ISectorStore, T> read)
    {
        for (int i = 0; i < MaxReads; i++)
        {
            View view = new View(this);
            try
            {
                T result = read(view);
                if (view.IsCurrent())
                {
                    return result;
                }
            }
            catch (Exception) when (!view.IsCurrent())
            {
                // Halves that do not fit together can look like a damaged disk.
            }
        }
        return read(new Picture(Copy()));
    }

    /// <summary>A copy of the whole disk at one moment.</summary>
    public short[] Copy()
    {
        lock (_lock)
        {
            return (short[])_trytes.Clone();
        }
    }

    /// <summary>Replaces the whole content.</summary>
    public void Restore(ReadOnlySpan<short> trytes)
    {
        if (trytes.Length != _trytes.Length)
        {
            throw new ArgumentException("The disk in the snapshot has a different size.");
        }
        lock (_lock)
        {
            for (int i = 0; i < SectorCount; i++)
            {
                ReadOnlySpan<short> wanted = trytes.Slice(i * SectorSize, SectorSize);
                Span<short> present = _trytes.AsSpan(i * SectorSize, SectorSize);
                if (!wanted.SequenceEqual(present))
                {
                    wanted.CopyTo(present);
                    _versions[i]++;
                    _changed.Add(i);
                }
            }
        }
        _wake.Set();
    }

    public void Dispose()
    {
        _stopping = true;
        _wake.Set();
        _writer?.Join();
        _file?.Dispose();
    }

    private void WriteLoop()
    {
        short[] sector = new short[SectorSize];
        bool failing = false;
        while (true)
        {
            // What could not be saved is tried again and again, because the machine may not write anything more for hours.
            _wake.WaitOne(failing ? RetryDelayMs : Timeout.Infinite);
            if (!_stopping)
            {
                // Programs write sectors in bursts; waiting a moment saves writing the same one many times.
                Thread.Sleep(FlushDelayMs);
            }
            Exception? problem = SaveChanged(sector);
            if (problem is null)
            {
                if (failing)
                {
                    _log?.LogInformation("Drive C is saved again");
                }
            }
            else if (!failing || _stopping)
            {
                _log?.LogError(problem, "Drive C could not be saved");
                Failed?.Invoke("Drive C could not be saved to the real disk: " + problem.Message);
            }
            failing = problem is not null;
            if (_stopping)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Writes what has changed. A sector that cannot be written goes back on the list at the end, for the next try, so that
    /// one bad place on the real disk does not hold up all the others.
    /// </summary>
    /// <returns>The first problem, or null when everything is saved.</returns>
    private Exception? SaveChanged(short[] sector)
    {
        Exception? problem = null;
        List<int> refused = [];
        while ((refused.Count < MaxRefused || _stopping) && TakeChanged(sector, out int number))
        {
            try
            {
                _file!.WriteSector(number, sector);
            }
            catch (Exception e)
            {
                problem ??= e;
                refused.Add(number);
            }
        }
        lock (_lock)
        {
            _changed.UnionWith(refused);
        }
        return problem;
    }

    private bool TakeChanged(short[] sector, out int number)
    {
        lock (_lock)
        {
            foreach (int first in _changed)
            {
                number = first;
                _changed.Remove(first);
                _trytes.AsSpan(first * SectorSize, SectorSize).CopyTo(sector);
                return true;
            }
        }
        number = -1;
        return false;
    }

    /// <summary>The disk as it is now. Remembers what was read, to find out whether it is still the same.</summary>
    private sealed class View(BufferedDisk disk) : ISectorStore
    {
        private readonly Dictionary<int, int> _seen = new Dictionary<int, int>();

        public int SectorCount => disk.SectorCount;

        public void ReadSector(int sector, Span<short> destination)
        {
            lock (disk._lock)
            {
                disk.ReadSector(sector, destination);
                // The first version counts: reading a sector twice with a change in between is no picture of one moment.
                _seen.TryAdd(sector, disk._versions[sector]);
            }
        }

        public void WriteSector(int sector, ReadOnlySpan<short> source)
        {
            throw new NotSupportedException("This view of the disk is for reading.");
        }

        public bool IsCurrent()
        {
            lock (disk._lock)
            {
                return _seen.All((KeyValuePair<int, int> seen) => disk._versions[seen.Key] == seen.Value);
            }
        }
    }

    private sealed class Picture(short[] trytes) : ISectorStore
    {
        public int SectorCount => trytes.Length / SectorSize;

        public void ReadSector(int sector, Span<short> destination)
        {
            trytes.AsSpan(sector * SectorSize, SectorSize).CopyTo(destination);
        }

        public void WriteSector(int sector, ReadOnlySpan<short> source)
        {
            throw new NotSupportedException("This view of the disk is for reading.");
        }
    }
}
