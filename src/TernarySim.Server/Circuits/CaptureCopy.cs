using System.Collections.Immutable;
using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.Server.Circuits;

/// <summary>The contents of a copy's disk at one moment.</summary>
/// <param name="Since">How many sectors the real machine had overwritten by then.</param>
/// <param name="Written">What the copy itself has written.</param>
internal sealed record DiskMoment(int Since, ImmutableDictionary<int, short[]> Written)
{
    public static readonly DiskMoment Start = new DiskMoment(0, ImmutableDictionary<int, short[]>.Empty);
}

/// <summary>
/// The disk of a copied machine: reads what was on the real one at the moment of the copy and keeps its own writes to itself. The real
/// machine goes on writing meanwhile, so whatever it overwrites is put aside first.
/// </summary>
internal sealed class CaptureDisk : ISectorStore
{
    private readonly Lock _lock = new Lock();
    private readonly List<(int Sector, short[] Content)> _overwritten = new List<(int Sector, short[] Content)>();
    private DiskController? _real;
    private ISectorStore? _below;

    public int SectorCount => _below?.SectorCount ?? 0;

    /// <summary>What a reader sees. Setting it goes back to an earlier moment.</summary>
    public DiskMoment Now { get; set; } = DiskMoment.Start;

    /// <summary>Machine thread only. From now on this follows the drive of the real machine, until <see cref="Release"/>.</summary>
    public void Start(DiskController real)
    {
        Release();
        _real = real;
        _below = real.Store;
        Now = DiskMoment.Start;
        lock (_lock)
        {
            _overwritten.Clear();
        }
        real.Overwriting = PutAside;
    }

    /// <summary>Machine thread only.</summary>
    public void Release()
    {
        if (_real is not null)
        {
            _real.Overwriting = null;
            _real = null;
        }
    }

    /// <summary>The moment at which this machine is now: the real one, or a copy that has this disk.</summary>
    public DiskMoment MomentOf(Computer computer)
    {
        if (ReferenceEquals(computer.Disk.Store, this))
        {
            return Now;
        }
        lock (_lock)
        {
            return DiskMoment.Start with { Since = _overwritten.Count };
        }
    }

    public void ReadSector(int sector, Span<short> destination)
    {
        if (Now.Written.TryGetValue(sector, out short[]? own))
        {
            own.CopyTo(destination);
            return;
        }
        // In this order nothing can slip through: a sector is put aside before it changes.
        (_below ?? throw new IOException("There is no disk.")).ReadSector(sector, destination);
        lock (_lock)
        {
            int at = _overwritten.FindIndex(Math.Min(Now.Since, _overwritten.Count), ((int Sector, short[] Content) o) => o.Sector == sector);
            if (at >= 0)
            {
                _overwritten[at].Content.CopyTo(destination);
            }
        }
    }

    public void WriteSector(int sector, ReadOnlySpan<short> source)
    {
        Now = Now with { Written = Now.Written.SetItem(sector, source.ToArray()) };
    }

    private void PutAside(int sector)
    {
        short[] content = new short[DiskController.SectorSize];
        _below!.ReadSector(sector, content);
        lock (_lock)
        {
            _overwritten.Add((sector, content));
        }
    }
}

/// <summary>
/// The shared folder of a copied machine. A copy must not touch real files, and not even read them, because reading moves the position in
/// a file that the real program has open. So every request fails, and whoever runs the copy stops there.
/// </summary>
internal sealed class CaptureFiles : IHostFiles
{
    /// <summary>The program has asked for a file since this was last set to false.</summary>
    public bool Asked { get; set; }

    public int Open(string path, int mode, bool binary)
    {
        return Refuse();
    }

    public int Open(string path, int mode, HostForm form)
    {
        return Refuse();
    }

    public int Form(int handle)
    {
        return Refuse();
    }

    public int Close(int handle)
    {
        return Refuse();
    }

    public int Discard(int handle, bool alsoNew)
    {
        return Refuse();
    }

    public int Read(int handle, Span<short> destination)
    {
        return Refuse();
    }

    public int Write(int handle, ReadOnlySpan<short> source)
    {
        return Refuse();
    }

    public int Seek(int handle, int position)
    {
        return Refuse();
    }

    public int Stat(string path, Span<short> entry)
    {
        return Refuse();
    }

    public int List(string path, int index, Span<short> entry)
    {
        return Refuse();
    }

    public int Delete(string path)
    {
        return Refuse();
    }

    public int MakeDirectory(string path)
    {
        return Refuse();
    }

    public int RemoveDirectory(string path)
    {
        return Refuse();
    }

    public int Rename(string from, string to)
    {
        return Refuse();
    }

    public int Replace(string from, string to)
    {
        return Refuse();
    }

    public int SetAttributes(string path, int attributes)
    {
        return Refuse();
    }

    private int Refuse()
    {
        Asked = true;
        return HostError.Failed;
    }
}

/// <summary>The time in a copied machine: it passes with the copy's own cycles, however fast or slowly those are computed.</summary>
internal sealed class CaptureClock : TimeProvider
{
    private double _hz = 1;
    private DateTimeOffset _local;

    public Func<long> Cycles { get; set; } = () => 0;

    public override long TimestampFrequency => 1_000_000;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public void Start(double hz, DateTimeOffset local)
    {
        _hz = hz;
        // The device asks for the local time. This provider lives in UTC, so the local digits are passed on as they are.
        _local = new DateTimeOffset(local.DateTime, TimeSpan.Zero);
    }

    public override long GetTimestamp()
    {
        return (long)(Cycles() * (1_000_000 / _hz));
    }

    public override DateTimeOffset GetUtcNow()
    {
        return _local;
    }
}

/// <summary>A saved moment of a machine.</summary>
/// <param name="state">Nothing ever runs in here, so its time stands still.</param>
internal sealed class CaptureCheckpoint(Computer state)
{
    public Computer State { get; } = state;

    /// <summary>A machine that sleeps most of the time would not fill its caches again on the way to the event.</summary>
    public CacheContents Caches { get; set; } = new CacheContents([], [], []);

    public DiskMoment Disk { get; set; } = DiskMoment.Start;
}

/// <summary>
/// The last two saved moments of a running machine. An event is noticed after it has happened; from here it can be run again, up to
/// shortly before the event.
/// </summary>
internal sealed class CaptureCheckpoints
{
    private readonly CaptureDisk _disk;
    private CaptureCheckpoint _newer;
    private CaptureCheckpoint _older;
    private int _count;

    public CaptureCheckpoints(CaptureDisk disk)
    {
        _disk = disk;
        _newer = Create();
        _older = Create();
    }

    /// <summary>Cycle of the last saved moment, or null.</summary>
    public long? LastCycle => _count == 0 ? null : _newer.State.Cpu.Cycles;

    /// <summary>The older one when there is one: then the event is never too close to leave room for a full pipeline and the cycles before it.</summary>
    public CaptureCheckpoint Best => _count == 2 ? _older : _newer;

    public void Clear()
    {
        _count = 0;
    }

    /// <param name="from">The machine to save.</param>
    /// <param name="engine">The engine that runs it.</param>
    /// <param name="continues">False when something came from outside since the last moment, so that running on from there leads elsewhere.</param>
    public void Take(Computer from, FastEngine engine, bool continues = true)
    {
        (_newer, _older) = (_older, _newer);
        CaptureBench.Copy(from, _newer.State, _disk);
        _newer.Caches = engine.SaveCaches();
        _newer.Disk = _disk.MomentOf(from);
        _count = continues ? Math.Min(_count + 1, 2) : 1;
    }

    private CaptureCheckpoint Create()
    {
        return new CaptureCheckpoint(new Computer(new ComputerOptions { Disk = _disk, Time = new CaptureClock() }));
    }
}
