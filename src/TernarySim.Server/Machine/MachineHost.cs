using System.Collections.Concurrent;
using System.Text;
using System.Text.Json.Serialization.Metadata;
using TernarySim.Core;
using TernarySim.Hardware;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Debug;
using TernarySim.Server.Protocol;
using TernarySim.SystemImage;

namespace TernarySim.Server.Machine;

/// <summary>Fixed texts about this server for the browser.</summary>
public sealed record HostText(string ShareFolder, string Build);

/// <summary>What the machine thread is made of. The computer must not be touched by anyone else afterwards.</summary>
/// <param name="Computer">The machine.</param>
/// <param name="Engine">Its fast engine.</param>
/// <param name="Circuits">The circuit to start with.</param>
/// <param name="Transistors">Insides of the gates.</param>
/// <param name="Sources">Source texts and symbols.</param>
/// <param name="Text">Texts for the browser.</param>
/// <param name="Time">The clock on the wall.</param>
/// <param name="Log">Log.</param>
public sealed record HostParts(
    Computer Computer,
    FastEngine Engine,
    CircuitSet Circuits,
    ITransistorSource Transistors,
    SourceStore Sources,
    HostText Text,
    TimeProvider Time,
    ILogger Log)
{
    /// <summary>
    /// Prepares the circuit with this processor on a worker thread. The result finishes it on the machine thread,
    /// because the finished circuit is connected to the computer.
    /// </summary>
    public Func<CpuOptions, Func<CircuitSet>>? PrepareCircuits { get; init; }

    /// <summary>Which adder <see cref="Circuits"/> has. The computer starts with it.</summary>
    public bool FastAdder { get; init; }

    /// <summary>
    /// Saves and closes the files that programs have open in the shared folder. Called on the machine thread when the
    /// programs are gone.
    /// </summary>
    public Action? CloseFiles { get; init; }

    /// <summary>What the battery of the clock chip has kept since the last server.</summary>
    public KeptClock? Clock { get; init; }

    /// <summary>Called when there is something new for the battery to keep, mostly on the machine thread.</summary>
    public Action<KeptClock>? KeepClock { get; init; }
}

/// <summary>
/// The machine thread. It alone touches the computer and the circuits; everybody else posts work and waits for the
/// answer. See docs/spec/06-web.md.
/// </summary>
public sealed partial class MachineHost : IDisposable
{
    private const double SliceSeconds = 0.005;
    private const double MaxFps = 60;

    private readonly ILogger _log;
    private readonly TimeProvider _time;
    private readonly long _startStamp;
    private readonly ConcurrentQueue<Action> _work = new ConcurrentQueue<Action>();
    private readonly AutoResetEvent _wake = new AutoResetEvent(false);
    private readonly List<ClientSession> _clients = new List<ClientSession>();
    private readonly List<NoticeEvent> _announced = new List<NoticeEvent>();
    private readonly HostParts _parts;
    private readonly Computer _computer;
    private readonly CpuState _cpu;
    private readonly FastEngine _fast;
    private readonly DebugInfo _debug;
    private readonly WhereBuilder _where;
    private readonly OsView _os;
    private readonly DeviceReader _devices;
    private readonly TraceRecorder _trace;
    private readonly SymbolWatch _symbols;
    private readonly StringBuilder _debugText = new StringBuilder();
    private volatile CircuitSet _circuits;
    private Thread? _thread;
    private volatile bool _stopping;
    private double _nextErrorNoticeAt;

    public MachineHost(HostParts parts)
    {
        _parts = parts;
        _log = parts.Log;
        _time = parts.Time;
        _startStamp = _time.GetTimestamp();
        _circuits = parts.Circuits;
        _computer = parts.Computer;
        _cpu = _computer.Cpu;
        _fast = parts.Engine;
        _mouse = new MouseFeed(_computer.Mouse);
        _debug = new DebugInfo(_computer);
        _devices = new DeviceReader(_computer);
        _fast.Breakpoints.Symbols = (string name) => _debug.FindSymbol(name);
        _debug.Running = () => _running ? _debug.ByPid(_currentPid) : null;
        _where = new WhereBuilder(_computer, _debug, parts.Sources, SourceLoaded);
        _os = new OsView(_computer, _debug);
        _trace = new TraceRecorder(_computer, _fast, _debug);
        _symbols = new SymbolWatch(UpdateSymbols);
        _computer.System.DebugText += (string text) => _debugText.Append(text);
        _computer.System.ProgramEvent += ProgramReported;
        _computer.Sound.Changed += (int _, VoiceState _) => _statusVersion++;
        _features = new Features { FastAdder = parts.FastAdder };
        ApplyFeatures(_features);
        PutBatteryIn();
    }

    /// <summary>The present circuit. Any thread may read it.</summary>
    public CircuitSet Circuits => _circuits;

    /// <summary>For /api/design. The first call after a rebuild works out the timing, which takes a moment.</summary>
    public DesignDto DescribeDesign()
    {
        return _circuits.Describe(Math.Round(_gateHz), Math.Round(_transistorHz));
    }

    /// <summary>Only for work that runs on the machine thread.</summary>
    internal DebugInfo Debug => _debug;

    /// <summary>Only for work that runs on the machine thread.</summary>
    internal Computer Computer => _computer;

    /// <summary>Also while TernDOS waits behind the bare machine: its drive C must stay as it is.</summary>
    internal bool Powered => _powered || _kept?.Machine is not null;

    /// <summary>Called on the machine thread after each portion of cycles: the cables take away what was sent.</summary>
    internal Action? CyclesRan { get; set; }

    /// <summary>Only for work that runs on the machine thread.</summary>
    internal int ClientCount => _clients.Count;

    public void Start()
    {
        _thread = new Thread(Loop) { Name = "Machine", IsBackground = true, Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <summary>Runs something on the machine thread without waiting for it.</summary>
    public void Post(Action work)
    {
        _work.Enqueue(work);
        _wake.Set();
    }

    /// <summary>Runs something on the machine thread and gives back its result.</summary>
    public Task<T> Ask<T>(Func<T> work)
    {
        TaskCompletionSource<T> answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            try
            {
                answer.SetResult(work());
            }
            catch (Exception e)
            {
                answer.SetException(e);
            }
        });
        return answer.Task;
    }

    /// <summary>Asks the debugger something. While circuits run, it sees the registers as they are in the circuit.</summary>
    internal Task<T> Inspect<T>(Func<DebugInfo, T> question)
    {
        return Ask(() =>
        {
            if (!_onGates)
            {
                return question(_debug);
            }
            CpuState saved = new CpuState();
            _cpu.CopyTo(saved);
            Circuit!.Peek(_circuitState);
            _circuitState.CopyTo(_cpu);
            try
            {
                return question(_debug);
            }
            finally
            {
                saved.CopyTo(_cpu);
            }
        });
    }

    /// <summary>Puts a new system into the machine and switches it on.</summary>
    public void Install(InstalledSystem system, ISectorStore disk)
    {
        Post(() =>
        {
            _computer.Memory.LoadRom(system.Rom);
            _computer.Disk.Insert(disk);
            _debug.SetSystem(new InstalledParts(SystemBuilder.RomBase, system.RomSymbols, SystemBuilder.KernelBase, system.KernelSymbols));
            // A new system has no use for the way back to the old one.
            _bare = null;
            _kept = null;
            RemoveTrapStops();
            MeasureCircuits();
            PowerOn();
        });
    }

    /// <summary>Explains why the machine stays off.</summary>
    public void SetIdleReason(string text)
    {
        Post(() =>
        {
            _stop = new StopInfo("poweroff", text);
            StateChanged();
        });
    }

    public void Connect(ClientSession client)
    {
        Post(() =>
        {
            _clients.Add(client);
            _isHeard = false;
            client.SendEvent(
                new HelloEvent("hello", Block.ProtocolVersion, _circuits.Catalog.Hash, client.IsViewer ? "" : _parts.Text.ShareFolder, _parts.Text.Build, client.IsViewer),
                WireJson.Default.HelloEvent);
            client.SendEvent(new BreakpointsEvent("breakpoints", DescribeBreakpoints()), WireJson.Default.BreakpointsEvent);
            // Messages can name files of this computer.
            foreach (NoticeEvent notice in client.IsViewer ? [] : _announced)
            {
                client.SendEvent(notice, WireJson.Default.NoticeEvent);
            }
        });
    }

    public void Disconnect(ClientSession client)
    {
        Post(() =>
        {
            _clients.Remove(client);
            ReleaseKeys(client);
            foreach (int contact in client.PinsHeld.ToArray())
            {
                SetPins(client, [null], contact, false);
            }
            WishesChanged();
        });
    }

    public void Receive(ClientSession client, ClientMessage message)
    {
        if (client.IsViewer && message.T is not ("subscribe" or "watch" or "memory"))
        {
            return;
        }
        Post(() => Obey(client, message));
    }

    /// <summary>Wakes the thread, for example because a browser can take another frame.</summary>
    public void Wake()
    {
        _wake.Set();
    }

    public void Broadcast<T>(T message, JsonTypeInfo<T> typeInfo)
    {
        Post(() => SendAll(message, typeInfo));
    }

    public void BroadcastNotice(string level, string text)
    {
        Post(() => Notice(level, text));
    }

    /// <summary>A notice about the start, when usually no browser is there yet. Those that connect later get it as well.</summary>
    public void Announce(string level, string text)
    {
        Post(() =>
        {
            _announced.Add(new NoticeEvent("notice", level, text));
            Notice(level, text);
        });
    }

    public void Dispose()
    {
        if (_stopping)
        {
            // The data folder may be gone by now.
            return;
        }
        _stopping = true;
        _symbols.Dispose();
        _wake.Set();
        if (_thread is not null && _thread != Thread.CurrentThread)
        {
            if (!_thread.Join(5000))
            {
                return;
            }
        }
        // Nobody else touches the computer any more.
        KeepClock();
    }

    private double Now => _time.GetElapsedTime(_startStamp).TotalSeconds;

    private void Loop()
    {
        using FineTimer timer = new FineTimer();
        while (!_stopping)
        {
            double wait;
            try
            {
                wait = Tick();
            }
            catch (Exception e)
            {
                Fail(e);
                wait = 0.05;
            }
            if (wait > 0)
            {
                _wake.WaitOne((int)Math.Ceiling(Math.Min(wait, 0.25) * 1000));
            }
        }
    }

    /// <summary>One round: queued work, due cycles, due frames.</summary>
    /// <returns>Seconds until there is something to do again.</returns>
    internal double Tick()
    {
        while (_work.TryDequeue(out Action? work))
        {
            try
            {
                work();
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }
        double untilCycles;
        try
        {
            untilCycles = Advance();
            CyclesRan?.Invoke();
            LookAfterClock();
        }
        catch (Exception e)
        {
            // Whatever broke would break again in the next round, so the machine stands still until the user decides.
            Fail(e);
            Halt("trap", "Stopped by an internal problem: " + e.Message);
            untilCycles = 0;
        }
        double untilFrames = SendFrames();
        return _work.IsEmpty ? Math.Min(untilCycles, untilFrames) : 0;
    }

    private void Fail(Exception e)
    {
        _log.LogError(e, "The machine thread met a problem");
        double now = Now;
        if (now >= _nextErrorNoticeAt)
        {
            _nextErrorNoticeAt = now + 2;
            Notice("error", "Internal problem, details are in the log: " + e.Message);
        }
    }

    private void Notice(string level, string text)
    {
        SendAll(new NoticeEvent("notice", level, text), WireJson.Default.NoticeEvent);
    }

    /// <param name="toViewers">
    /// Other computers get it, too. Only for what shows the machine; names of files and messages stay on this one, and so does whatever does not say.
    /// </param>
    private void SendAll<T>(T message, JsonTypeInfo<T> typeInfo, bool toViewers = false)
    {
        foreach (ClientSession client in _clients)
        {
            if (toViewers || !client.IsViewer)
            {
                client.SendEvent(message, typeInfo);
            }
        }
    }

    private void SourceLoaded()
    {
        Post(() => _statusVersion++);
    }
}
