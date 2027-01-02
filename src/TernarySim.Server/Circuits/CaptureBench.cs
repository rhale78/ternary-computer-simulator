using System.Diagnostics;
using TernarySim.Circuits;
using TernarySim.Hardware;
using TernarySim.Machine;

namespace TernarySim.Server.Circuits;

/// <summary>How the search for an event ended.</summary>
internal enum CaptureEnd
{
    Found,
    TimeUp,

    /// <summary>The CPU sleeps, and only a key or the mouse can wake it.</summary>
    Asleep,

    /// <summary>The program asked for a file on the real computer, which a copy must not do.</summary>
    AsksForFile,

    /// <summary>The program switched the machine off or reset it.</summary>
    PowerOff,
}

/// <summary>When to stop searching.</summary>
/// <param name="Met">Gets the present cycle and the one before it, which is null at the start.</param>
/// <param name="Signal">The signal it looks at. While that one moves, no idle cycle may be jumped over.</param>
internal sealed record CaptureCondition(Func<CaptureCycle, CaptureCycle?, bool> Met, int? Signal = null);

/// <summary>
/// A second machine next to the real one, for looking closely. It takes over the state of the real machine, which costs that one a few
/// milliseconds, and then runs the same program from there in the circuits, on whatever thread the caller likes. Whatever happens here
/// stays here. Not thread safe.
/// </summary>
internal sealed class CaptureBench
{
    /// <summary>Cycles in the circuits before the part that counts, so that the pipeline has filled up again.</summary>
    public const int WarmUp = 200;

    /// <summary>Portions of the fast engine between two saved moments.</summary>
    public const long Chunk = 200_000;

    private const int DeadlinePeriod = 32;

    private readonly CaptureDisk _disk = new CaptureDisk();
    private readonly CaptureFiles _files = new CaptureFiles();
    private readonly CaptureClock _clock = new CaptureClock();
    private readonly Computer _computer;
    private readonly FastEngine _fast;
    private readonly GateEngine _gates;

    public CaptureBench(CpuOptions options)
    {
        _computer = new Computer(new ComputerOptions { Disk = _disk, HostFiles = _files, Time = _clock, LargeCache = options.LargeCache, LargeGuard = options.LargeGuard });
        _clock.Cycles = () => _computer.Cpu.Cycles;
        _fast = new FastEngine(_computer);
        _gates = new GateEngine(_computer, options);
        Checkpoints = new CaptureCheckpoints(_disk);
    }

    public Design Design => _gates.Design;

    public CaptureCheckpoints Checkpoints { get; }

    /// <summary>The cycles since the search began, or the last ones of them, up to the present one.</summary>
    public List<CaptureCycle> Cycles { get; } = new List<CaptureCycle>();

    /// <summary>Copies a machine whose drive holds the same disk as the target's, or none.</summary>
    public static void Copy(Computer from, Computer to, CaptureDisk disk)
    {
        // A drive without a disk answers differently. Inserting one drops a transfer, so it has to come first.
        if ((from.Disk.Store is null) != (to.Disk.Store is null))
        {
            to.Disk.Insert(from.Disk.Store is null ? null : disk);
        }
        // Somebody may have moved the switch in the meantime. The circuits here stay as they were built, so the computer does, too, and the kernel
        // enters the pages again.
        bool large = to.LargeGuard;
        Snapshot.Copy(from, to);
        to.LargeGuard = large;
    }

    /// <summary>Must run where the source may be touched. The source is only read.</summary>
    /// <param name="source">The real machine.</param>
    /// <param name="engine">Its fast engine, whose caches count when no circuit is live.</param>
    /// <param name="circuit">The circuit that holds the state of the real machine now, or null.</param>
    /// <param name="hz">Its clock.</param>
    /// <param name="local">The time on the wall.</param>
    public void Take(Computer source, FastEngine engine, GateEngine? circuit, double hz, DateTimeOffset local)
    {
        Prepare(source, hz, local);
        Copy(source, _computer, _disk);
        if (circuit is { IsLive: true })
        {
            _gates.CopyFrom(circuit);
            return;
        }
        _gates.Load();
        _fast.LoadCaches(engine.SaveCaches());
        _gates.WarmFrom(_fast);
    }

    /// <summary>The part of <see cref="Take"/> that concerns the surroundings. Enough when the real machine is going to be followed.</summary>
    public void Prepare(Computer source, double hz, DateTimeOffset local)
    {
        _disk.Start(source.Disk);
        _files.Asked = false;
        _clock.Start(hz, local);
        _fast.Breakpoints.Clear();
        Checkpoints.Clear();
        Cycles.Clear();
    }

    /// <summary>Must run where the source may be touched. Call it when nothing more will be computed.</summary>
    public void Release()
    {
        _disk.Release();
    }

    /// <summary>Runs in the circuits until the condition is met.</summary>
    /// <param name="probe">What to write down.</param>
    /// <param name="condition">The event.</param>
    /// <param name="before">Cycles before the event to keep.</param>
    /// <param name="full">The event counts only once that many cycles have been written down.</param>
    /// <param name="limit">Most cycles to compute.</param>
    /// <param name="deadline">Timestamp of <see cref="Stopwatch"/> after which to give up.</param>
    /// <param name="stop">Nobody waits for the answer any more.</param>
    public CaptureEnd Search(CaptureProbe probe, CaptureCondition condition, int before, bool full, long limit, long deadline, CancellationToken stop)
    {
        Cycles.Clear();
        CaptureCycle? last = null;
        int asleep = 0;
        for (long i = 0; i < limit; i++)
        {
            CaptureCycle now = Read(probe);
            if (Cycles.Count > 2 * (before + 1))
            {
                Cycles.RemoveRange(0, Cycles.Count - before);
            }
            Cycles.Add(now);
            if ((!full || Cycles.Count > before) && condition.Met(now, last))
            {
                Cycles.RemoveRange(0, Math.Max(0, Cycles.Count - before - 1));
                return CaptureEnd.Found;
            }
            bool still = condition.Signal is not int signal || last is null || probe.LevelsOf(now, signal).SequenceEqual(probe.LevelsOf(last, signal));
            asleep = _gates.IsIdle && still ? asleep + 1 : 0;
            if (asleep > 9)
            {
                long untilEvent = _gates.CyclesUntilEvent;
                if (untilEvent == long.MaxValue)
                {
                    return CaptureEnd.Asleep;
                }
                // The cycles just before the event are computed one by one, because the capture may want them.
                long skip = untilEvent - before - WarmUp;
                if (skip > 0)
                {
                    _gates.Run(skip);
                    Cycles.Clear();
                    last = null;
                    asleep = 0;
                    continue;
                }
            }
            last = now;
            if (Step() is CaptureEnd end)
            {
                return end;
            }
            if (i % DeadlinePeriod == 0)
            {
                stop.ThrowIfCancellationRequested();
                if (Stopwatch.GetTimestamp() > deadline)
                {
                    return CaptureEnd.TimeUp;
                }
            }
        }
        return CaptureEnd.TimeUp;
    }

    /// <summary>Goes on until so many cycles are written down.</summary>
    /// <returns>Null, or why there will be no more.</returns>
    public CaptureEnd? Record(CaptureProbe probe, int cycles, CancellationToken stop)
    {
        while (Cycles.Count < cycles)
        {
            stop.ThrowIfCancellationRequested();
            if (Step() is CaptureEnd end)
            {
                return end;
            }
            Cycles.Add(Read(probe));
        }
        return null;
    }

    /// <summary>Runs on the fast engine until one of these addresses is reached. Leaves saved moments behind for <see cref="Return"/>.</summary>
    /// <param name="addresses">Gives the addresses. Gets the vector base, which is known when the state has left the circuit.</param>
    /// <param name="deadline">Timestamp of <see cref="Stopwatch"/> after which to give up.</param>
    /// <param name="stop">Nobody waits for the answer any more.</param>
    public CaptureEnd RunTo(Func<int, int[]> addresses, long deadline, CancellationToken stop)
    {
        Leave();
        Checkpoints.Clear();
        SetStops(addresses(_computer.Cpu.Ivec));
        try
        {
            while (Stopwatch.GetTimestamp() <= deadline)
            {
                stop.ThrowIfCancellationRequested();
                Checkpoints.Take(_computer, _fast);
                CaptureEnd? end = Judge(_fast.Run(Chunk));
                if (end is not null)
                {
                    return end.Value;
                }
            }
            return CaptureEnd.TimeUp;
        }
        finally
        {
            _fast.Breakpoints.Clear();
        }
    }

    /// <summary>
    /// Goes back to a saved moment and stops shortly before one of the addresses is reached, in the circuits. The way there is run
    /// twice: once to see how long it is, and once for real.
    /// </summary>
    public CaptureEnd Return(int[] addresses, int before)
    {
        CaptureCheckpoint start = Checkpoints.Best;
        Restart(start);
        SetStops(addresses);
        CaptureEnd? end = null;
        for (int i = 0; i < 20 && end is null; i++)
        {
            end = Judge(_fast.Run(Chunk));
        }
        _fast.Breakpoints.Clear();
        if (end != CaptureEnd.Found)
        {
            return end ?? CaptureEnd.TimeUp;
        }
        long lead = _computer.Cpu.Cycles - before - WarmUp - start.State.Cpu.Cycles;
        Restart(start);
        if (lead > 0)
        {
            _fast.Run(lead);
        }
        _gates.Load();
        _gates.WarmFrom(_fast);
        return CaptureEnd.Found;
    }

    private void Restart(CaptureCheckpoint start)
    {
        _disk.Now = start.Disk;
        Copy(start.State, _computer, _disk);
        _fast.LoadCaches(start.Caches);
        _files.Asked = false;
    }

    private void Leave()
    {
        if (_gates.IsLive && !_gates.Store())
        {
            throw new InvalidOperationException("The pipeline of the copied circuit did not become empty.");
        }
    }

    private void SetStops(int[] addresses)
    {
        _fast.Breakpoints.Clear();
        foreach (int address in addresses)
        {
            _fast.Breakpoints.AddCode(address);
        }
    }

    private CaptureEnd? Judge(StopReason reason)
    {
        if (_files.Asked)
        {
            return CaptureEnd.AsksForFile;
        }
        return reason switch
        {
            StopReason.Breakpoint => CaptureEnd.Found,
            StopReason.PowerOff or StopReason.Reset => CaptureEnd.PowerOff,
            StopReason.Halted when _computer.Cpu.I <= 0 || _fast.CyclesUntilNextEvent == long.MaxValue => CaptureEnd.Asleep,
            _ => null,
        };
    }

    private CaptureEnd? Step()
    {
        StopReason reason = _gates.StepCycle();
        return _files.Asked ? CaptureEnd.AsksForFile : reason is StopReason.PowerOff or StopReason.Reset ? CaptureEnd.PowerOff : null;
    }

    private CaptureCycle Read(CaptureProbe probe)
    {
        return probe.Read(_gates, _computer.Cpu.Cycles);
    }
}
