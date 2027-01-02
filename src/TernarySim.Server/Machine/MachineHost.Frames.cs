using System.Runtime.InteropServices;
using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Machine;

public sealed partial class MachineHost
{
    private const double StatusPeriod = 0.1;

    /// <summary>The status goes out this often even when nothing in it changed, so that a browser knows the server lives.</summary>
    private const double HeartbeatPeriod = 0.5;
    private const double SlowPeriod = 0.2;
    private const double MeasurePeriod = 0.5;

    private static readonly PipelineBlock NoPipeline = new PipelineBlock(false, [], null, [], null, [], []);

    private readonly StatusBlock _status = new StatusBlock();
    private readonly CpuBlock _cpuBlock = new CpuBlock();
    private readonly CpuState _circuitState = new CpuState();
    private long _statusVersion;

    private double _measureStart;
    private long _measureCycles;
    private long _measureInstructions;
    private long _measureCircuitCycles;
    private double _actualHz;
    private double _instructionsPerSecond;
    private double _circuitShare;

    // The slow blocks are made once for all browsers.
    private long _slowVersion;
    private long _slowState = -1;
    private long _slowCycle;
    private long _stateVersion;
    private double _lastCycleAt;
    private Counters _circuitTotals = new Counters();
    private Counters _statsBefore = new Counters();
    private Dictionary<Op, long> _mixBefore = new Dictionary<Op, long>();
    private StatsBlock _stats = new StatsBlock(new Counters(), new Counters(), []);
    private OsBlock _osBlock = OsBlock.NotReady;
    private TraceBlock _traceBlock = new TraceBlock([], [], null);

    /// <summary>What the programmer sees: the state in the circuit while that runs, otherwise the state of the fast engine.</summary>
    private CpuState Shown => _onGates ? _circuitState : _cpu;

    /// <returns>Seconds until the next frame is due.</returns>
    private double SendFrames()
    {
        double now = Now;
        double wait = 0.25;
        FlushEvents(now);
        if (_clients.Exists((ClientSession c) => c.CanTakeFrame && (c.FrameWanted || now >= c.NextFrameAt)))
        {
            PrepareMoment(now);
        }
        foreach (ClientSession client in _clients)
        {
            // The slow blocks belong to this moment only, so everyone who waits for them gets a frame now.
            bool due = client.FrameWanted || now >= client.NextFrameAt || SlowBlocksDue(client, now);
            if (due)
            {
                bool sends = client.CanTakeFrame;
                if (sends)
                {
                    try
                    {
                        BuildFrame(client, now);
                    }
                    catch (Exception e)
                    {
                        // One browser with a strange wish must not keep the others waiting.
                        Fail(e);
                    }
                    client.FrameWanted = false;
                    client.LastFrameAt = now;
                }
                // Keep the rhythm, but do not try to make up for lost frames. A browser that still reads the last one is asked again a period from now.
                client.NextFrameAt = sends ? Math.Max(client.NextFrameAt + client.FramePeriod, now) : now + client.FramePeriod;
                if (client.NextFrameAt <= now)
                {
                    client.NextFrameAt = now + client.FramePeriod;
                }
            }
            wait = Math.Min(wait, client.NextFrameAt - now);
        }
        return Math.Max(wait, 0.001);
    }

    /// <summary>All browsers that are due get the same moment.</summary>
    private void PrepareMoment(double now)
    {
        if (BurstDue)
        {
            BeginBurst();
        }
        if (_onGates)
        {
            Circuit!.Peek(_circuitState);
        }
        Measure(now);
        if (_slowState != _stateVersion || _clients.Exists((ClientSession c) =>
            c.CanTakeFrame && WantsSlowBlocks(c) && now >= c.NextFrameAt && now >= c.NextSlowAt))
        {
            MakeSlowBlocks();
        }
    }

    /// <summary>New ones are there, and they are not older than the rest of the frame.</summary>
    private bool SlowBlocksDue(ClientSession client, double now)
    {
        return WantsSlowBlocks(client) && client.SeenSlow != _slowVersion && _slowCycle == _cpu.Cycles
            && (client.FrameWanted || now >= client.NextSlowAt);
    }

    private static bool WantsSlowBlocks(ClientSession client)
    {
        return client.Blocks.Contains("stats") || client.Blocks.Contains("os") || client.Blocks.Contains("trace");
    }

    private void BuildFrame(ClientSession client, double now)
    {
        FrameBuffer frame = client.Frame;
        HashSet<string> wanted = client.Blocks;
        CircuitSet circuits = _circuits;
        frame.Begin(_powered ? _cpu.Cycles : circuits.Source.Simulator.Cycle);
        if (wanted.Contains("status") && (client.FrameWanted || client.SeenStatus != _statusVersion || now >= client.NextStatusAt))
        {
            client.SeenStatus = _statusVersion;
            client.NextStatusAt = now + StatusPeriod;
            if (now >= client.NextHeartbeatAt)
            {
                frame.Forget(Block.Status, 0);
            }
            FillStatus();
            if (frame.AddJson(Block.Status, 0, _status, WireJson.Default.StatusBlock))
            {
                client.NextHeartbeatAt = now + HeartbeatPeriod;
            }
        }
        if (wanted.Contains("screen"))
        {
            AddScreen(frame);
        }
        if (wanted.Contains("cpu"))
        {
            FillCpu();
            frame.AddJson(Block.Cpu, 0, _cpuBlock, WireJson.Default.CpuBlock);
        }
        if (wanted.Contains("pipeline"))
        {
            PipelineBlock pipeline = _onGates ? Circuit!.DescribePipeline(_debug.Disassemble) : NoPipeline;
            frame.AddJson(Block.Pipeline, 0, pipeline, WireJson.Default.PipelineBlock);
        }
        if (wanted.Contains("devices"))
        {
            frame.AddJson(Block.Devices, 0, _devices.Read(_onGates ? Circuit : null, _running), WireJson.Default.DevicesBlock);
        }
        if (SlowBlocksDue(client, now))
        {
            client.SeenSlow = _slowVersion;
            client.NextSlowAt = now + SlowPeriod;
            if (wanted.Contains("stats"))
            {
                frame.AddJson(Block.Stats, 0, _stats, WireJson.Default.StatsBlock);
            }
            if (wanted.Contains("os"))
            {
                frame.AddJson(Block.Os, 0, _osBlock, WireJson.Default.OsBlock);
            }
            if (wanted.Contains("trace"))
            {
                frame.AddJson(Block.Trace, 0, _traceBlock, WireJson.Default.TraceBlock);
            }
        }
        foreach (MemoryWindow window in client.Windows)
        {
            AddMemory(frame, window);
        }
        if (wanted.Contains("caches"))
        {
            AddCache(frame, 0);
            AddCache(frame, 1);
        }
        foreach (WatchedPart watch in client.Watches)
        {
            watch.AddTo(frame, circuits.Source.Simulator, Phase);
        }
        frame.End();
        if (frame.BlockCount > 0)
        {
            client.SendFrame();
        }
    }

    private void FillStatus()
    {
        CpuState cpu = Shown;
        CircuitSet circuits = _circuits;
        _status.Powered = _powered;
        _status.Running = _running;
        _status.Stop = _running ? null : _stop;
        _status.ClockHz = _clockHz;
        _status.ActualHz = _running ? Math.Round(_actualHz) : 0;
        _status.InstructionsPerSecond = _running ? Math.Round(_instructionsPerSecond) : 0;
        _status.Engine = _mode;
        _status.EngineNow = EngineNow();
        _status.CircuitShare = _onGates && !BurstOnly ? 1 : Math.Round(_circuitShare, 6);
        _status.Phase = Phase;
        _status.Halted = _powered && cpu.Halted;
        _status.Recording = _fast.Recording;
        bool isGuarded = T3.GetTrit(cpu.Cfg, 5) > 0;
        if (_features.Guard != isGuarded)
        {
            _features = _features with { Guard = isGuarded };
        }
        _status.Features = _features;
        _status.Clock = new ClockSetting(SyncNames[(int)_computer.Clock.Sync], (long)_computer.Clock.Difference.TotalSeconds);
        _status.DesignHash = circuits.Catalog.Hash;
        _status.Cycles = _cpu.Cycles;
        _status.Instructions = cpu.Instructions;
        _status.Program = CurrentProgram();
        _status.Bare = DescribeBare();
        _status.Where = !_powered ? new WhereInfo { Text = "switched off", Unit = circuits.Source.CpuPath }
            : _onGates ? _where.Describe(Circuit!.Moment(), circuits.Catalog.Design, circuits.Source.CpuPath)
            : _where.Describe(cpu, circuits.Catalog.Design, circuits.Source.CpuPath);
        if (_running && !_isHeard)
        {
            _computer.Sound.PlayFrom(_onGates && Circuit is not null ? Circuit.ReadDevices().Sound : _computer.Sound.State);
        }
        _isHeard = _running;
        for (int i = 0; i < _status.Voices.Length; i++)
        {
            (VoiceState voice, int note) = _computer.Sound.Played[i];
            bool silent = !_running;
            _status.Voices[i].Frequency = silent ? 0 : voice.Frequency;
            _status.Voices[i].Volume = silent ? 0 : voice.Volume;
            _status.Voices[i].Wave = voice.Wave;
            _status.Voices[i].Side = voice.Side;
            _status.Voices[i].Envelope = voice.Envelope;
            _status.Voices[i].Note = note;
        }
    }

    /// <summary>False when a page may not know how far the notes are: the machine stood still, or the page is new.</summary>
    private bool _isHeard;

    /// <summary>The circuits compute only a few cycles per frame, between long stretches of the fast engine.</summary>
    private bool BurstOnly => _running && CircuitsWanted && !CircuitsOnly;

    private string EngineNow()
    {
        if (!_onGates)
        {
            return "fast";
        }
        return BurstOnly ? "mixed" : Circuit!.Transistors ? "transistors" : "gates";
    }

    private void FillCpu()
    {
        CpuState cpu = Shown;
        for (int i = 0; i < RegisterNames.Length; i++)
        {
            _cpuBlock.Registers[RegisterNames[i]] = cpu.Registers[i];
        }
        _cpuBlock.Pc = cpu.Pc;
        _cpuBlock.S = cpu.S;
        _cpuBlock.C = cpu.C;
        _cpuBlock.I = cpu.I;
        _cpuBlock.Mode = cpu.Mode;
        _cpuBlock.Special["EPC"] = cpu.Epc;
        _cpuBlock.Special["EFL"] = cpu.Efl;
        _cpuBlock.Special["IVEC"] = cpu.Ivec;
        _cpuBlock.Special["CFG"] = cpu.Cfg;
        _cpuBlock.Special["CYC"] = T3.Wrap18(cpu.Cycles);
        _cpuBlock.Special["CAUSE"] = cpu.Cause;
        _cpuBlock.Special["SCR0"] = cpu.Scratch0;
        _cpuBlock.Special["SCR1"] = cpu.Scratch1;
    }

    private void AddScreen(FrameBuffer frame)
    {
        VideoDevice video = _computer.Video;
        int mode = _powered ? video.Mode : 0;
        int trytes = VideoDevice.PictureTrytes(mode);
        frame.BeginBlock(Block.Screen, 0);
        Span<short> picture = MemoryMarshal.Cast<byte, short>(frame.Reserve((Block.ScreenHeader + trytes) * sizeof(short)));
        picture[..Block.ScreenHeader].Clear();
        picture[0] = (short)mode;
        picture[1] = (short)Math.Clamp(video.Cursor, -1, T3.TryteMax);
        picture[2] = (short)(_powered ? video.Shape : -1);
        picture[3] = (short)(_powered ? Math.Clamp(video.Border, -13, 13) : -13);
        video.Palette.CopyTo(picture[8..]);
        if (_powered)
        {
            _computer.Memory.ReadBlock(T3.Wrap18((long)MemorySystem.VramCentre + video.Start), picture[Block.ScreenHeader..]);
        }
        else
        {
            picture[Block.ScreenHeader..].Clear();
        }
        if (mode == 2)
        {
            frame.EndPicture(VideoDevice.FineRowTrytes);
        }
        else
        {
            frame.EndBlock();
        }
    }

    private void AddMemory(FrameBuffer frame, MemoryWindow window)
    {
        int count = Math.Clamp(window.Count, 0, MaxWindowTrytes);
        frame.BeginBlock(Block.Memory, window.Id);
        _computer.Memory.ReadBlock(T3.Wrap18(window.Address), MemoryMarshal.Cast<byte, short>(frame.Reserve(count * sizeof(short))));
        frame.EndBlock();
    }

    private void AddCache(FrameBuffer frame, int which)
    {
        if (Circuit is null)
        {
            return;
        }
        frame.BeginBlock(Block.Cache, which);
        if (Circuit.CopyCache(which, MemoryMarshal.Cast<byte, short>(frame.Reserve(3 * Circuit.CacheEntries * 2 * sizeof(short)))))
        {
            frame.EndBlock();
        }
        else
        {
            frame.CancelBlock();
        }
    }

    private void ResetMeasurement()
    {
        _measureStart = Now;
        _measureCycles = _cpu.Cycles;
        _measureInstructions = _cpu.Instructions;
        _measureCircuitCycles = _circuitCycles;
        _actualHz = 0;
        _instructionsPerSecond = 0;
        _circuitShare = 0;
    }

    private void Measure(double now)
    {
        long cycles = _cpu.Cycles - _measureCycles;
        bool waiting = cycles == 0 && _running && _clockHz > 0 && now - _measureStart < 2 / _clockHz;
        if (now - _measureStart < MeasurePeriod || waiting)
        {
            return;
        }
        // From cycle to cycle. With a slow clock anything else would count one too many or too few.
        double end = cycles > 0 ? _lastCycleAt : now;
        double seconds = Math.Max(end - _measureStart, 1e-6);
        double share = cycles <= 0 ? 0 : Math.Clamp((double)(_circuitCycles - _measureCircuitCycles) / cycles, 0, 1);
        double hz = Math.Max(0, cycles / seconds);
        double instructions = Math.Max(0, (_cpu.Instructions - _measureInstructions) / seconds);
        ResetMeasurement();
        _measureStart = end;
        _actualHz = hz;
        _instructionsPerSecond = instructions;
        _circuitShare = share;
    }

    private void AddCircuitCounters()
    {
        _circuitTotals = _circuitTotals.Plus(Circuit!.TakeCounters());
    }

    private void MakeSlowBlocks()
    {
        _slowState = _stateVersion;
        _slowCycle = _cpu.Cycles;
        _slowVersion++;
        bool stats = false;
        bool os = false;
        bool trace = false;
        foreach (ClientSession client in _clients)
        {
            stats |= client.Blocks.Contains("stats");
            os |= client.Blocks.Contains("os");
            trace |= client.Blocks.Contains("trace");
        }
        if (stats)
        {
            Counters total = CountersOf(_fast.Statistics).Plus(_circuitTotals);
            Counters recent = total.Since(_statsBefore);
            // While the machine stands still the last interesting numbers stay on show.
            if (recent.Cycles < 0)
            {
                // The machine has gone back.
                _statsBefore = total;
                RecentMix();
                _stats = _stats with { Total = total };
            }
            else if (recent.Cycles != 0 || recent.Instructions != 0)
            {
                _statsBefore = total;
                _stats = new StatsBlock(total, recent, RecentMix());
            }
        }
        if (os)
        {
            _osBlock = _powered ? _os.Read() : OsBlock.NotReady;
        }
        if (trace)
        {
            _traceBlock = _trace.Take();
        }
    }

    /// <summary>Translates the counters of the fast engine.</summary>
    internal static Counters CountersOf(EngineStatistics s)
    {
        return new Counters
        {
            Cycles = s.Cycles,
            Instructions = s.Instructions,
            Branches = s.ConditionalBranches,
            BranchesTaken = s.TakenBranches,
            Mispredicted = s.Mispredicted,
            LoadUseStalls = s.LoadUseStalls,
            IcacheHits = s.InstructionCacheHits,
            IcacheMisses = s.InstructionCacheMisses,
            DcacheHits = s.DataCacheHits,
            DcacheMisses = s.DataCacheMisses,
            MemoryReads = s.MemoryReads,
            MemoryWrites = s.MemoryWrites,
            Interrupts = s.Interrupts,
            Causes = s.CyclesByCause(),
        };
    }

    private MixEntry[] RecentMix()
    {
        Dictionary<Op, long> now = new Dictionary<Op, long>();
        List<KeyValuePair<Op, long>> added = new List<KeyValuePair<Op, long>>();
        long sum = 0;
        foreach (KeyValuePair<Op, long> entry in _fast.Statistics.InstructionMix())
        {
            now[entry.Key] = entry.Value;
            long difference = entry.Value - _mixBefore.GetValueOrDefault(entry.Key);
            if (difference > 0)
            {
                added.Add(new KeyValuePair<Op, long>(entry.Key, difference));
                sum += difference;
            }
        }
        _mixBefore = now;
        return added.OrderByDescending((KeyValuePair<Op, long> e) => e.Value)
            .Select((KeyValuePair<Op, long> e) => new MixEntry(e.Key.ToString().ToUpperInvariant(), Math.Round((double)e.Value / sum, 5))).ToArray();
    }
}
