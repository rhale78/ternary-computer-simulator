using System.Runtime.InteropServices;
using System.Security.Cryptography;
using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Server.Debug;
using TernarySim.Server.Protocol;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Server.Machine;

public sealed partial class MachineHost
{
    private const double EventPeriod = 0.05;
    private const int MaxBreakpoints = 500;
    private const int MaxDebugText = 100_000;

    /// <summary>
    /// News about loaded and ended programs that a browser gets in one second. A person starts a few, a batch file some dozens;
    /// a program that reports loads in a loop would push the browser off its line.
    /// </summary>
    internal const int MaxProgramEvents = 400;

    /// <summary>A breakpoint as the browser knows it and what the engine made of it.</summary>
    private sealed class Rule
    {
        public required BreakpointDto Definition { get; set; }

        public Breakpoint? Engine { get; set; }

        public string? Error { get; set; }

        /// <summary>Program the address belongs to. Programs are not always loaded to the same place.</summary>
        public string? Program { get; set; }

        public int Offset { get; set; }

        /// <summary>Which one of the addresses of its source line it is on, or -1 when it is not at the start of one.</summary>
        public int Part { get; set; } = -1;

        /// <summary>Its source line has no code in the present version of the program.</summary>
        public bool Lost { get; set; }

        /// <summary>Hits before the engine got its present version of this breakpoint.</summary>
        public long EarlierHits { get; set; }
    }

    private readonly List<Rule> _rules = new List<Rule>();
    private int _nextRuleId = 1;
    private double _nextEventsAt;
    private int _currentPid;
    private int _reportedPid;
    private double _programEventsUntil;

    /// <summary>Seconds between two reports of bad symbols, because a program can load others in a loop and the report goes into a file.</summary>
    private const int SymbolReportEvery = 60;

    /// <summary>When the next one may come, in milliseconds of <see cref="Environment.TickCount64"/>. The symbols are read by several threads.</summary>
    private long _nextSymbolReport;
    private int _programEvents;
    private ProgramEvent? _heldBack;

    /// <summary>One of the latest executions in detail, or null when it is forgotten. Only on the machine thread.</summary>
    internal ExecutedDto? Executed(long id)
    {
        return _trace.Find(id);
    }

    // ---- programs ----

    /// <summary>The kernel reports from inside a running engine, so this must only take notes.</summary>
    private void ProgramReported(ProgramNotice notice)
    {
        if (IsBare)
        {
            // There is no kernel, so this is only a number that the program wrote to a port.
            return;
        }
        switch (notice.Kind)
        {
            case ProgramEventKind.Loaded:
            {
                ProgramImage image = _debug.Load(notice.Pid, notice.LoadBase, notice.ImageSize, notice.Path);
                _parts.Sources.Forget(image.Path);
                bool isFlood = !SendProgramEvent(new ProgramEvent("program", "loaded", Describe(image)));
                if (!isFlood && _rules.Exists((Rule r) => BelongsTo(r, image)))
                {
                    // Its breakpoints need lines and names before the first instruction runs.
                    (string? known, image.Symbols) = ReadSymbols(image, null);
                    MoveRules(image);
                    _symbols.Follow(image, notice.Pid, known, isRead: true);
                }
                else
                {
                    _symbols.Follow(image, notice.Pid, null, isRead: false);
                }
                break;
            }
            case ProgramEventKind.Ended:
            {
                _goalIsLost |= notice.Pid == _goalPid;
                ProgramImage? image = _debug.ByPid(notice.Pid);
                if (image is not null)
                {
                    SendProgramEvent(new ProgramEvent("program", "ended", Describe(image)));
                    _debug.End(notice.Pid);
                }
                break;
            }
            case ProgramEventKind.Running:
                // The idle process and the kernel's own one are not what the user means by the running program.
                if (notice.Pid > 1)
                {
                    _currentPid = notice.Pid;
                }
                break;
        }
    }

    /// <summary>Of too many in one second only the last is kept, for <see cref="FlushEvents"/>: it makes the browser read the list again.</summary>
    /// <returns>False when it was held back.</returns>
    private bool SendProgramEvent(ProgramEvent message)
    {
        double now = Now;
        if (now >= _programEventsUntil)
        {
            _programEventsUntil = now + 1;
            _programEvents = 0;
        }
        if (++_programEvents > MaxProgramEvents)
        {
            _heldBack = message;
            return false;
        }
        _heldBack = null;
        SendAll(message, WireJson.Default.ProgramEvent, toViewers: true);
        return true;
    }

    /// <summary>Reads the symbols and hands them to the machine thread when they are others than the known ones.</summary>
    /// <returns>What marks the text that is known now.</returns>
    private string? UpdateSymbols(ProgramImage image, string? known)
    {
        if (_stopping)
        {
            return known;
        }
        (string? mark, SymbolFile? symbols) = ReadSymbols(image, known);
        if (symbols is null)
        {
            return known;
        }
        // The sources are written back as late as the symbols, so an old text may have been read in the meantime.
        _parts.Sources.Forget(image.Path);
        Post(() =>
        {
            image.Symbols = symbols;
            _statusVersion++;
            if (_debug.Find(image.Id) is not null)
            {
                MoveRules(image);
            }
        });
        return mark;
    }

    /// <returns>Null for both when there is no good symbol file, or when it is still the known one. The text itself is not kept, only its hash.</returns>
    private (string? Mark, SymbolFile? Symbols) ReadSymbols(ProgramImage image, string? known)
    {
        try
        {
            string? text = _parts.Sources.ReadSymbols(image.Path);
            string? mark = text is null ? null : Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(text.AsSpan())));
            return text is null || mark == known ? (null, null) : (mark, SymbolFile.Parse(text));
        }
        catch (Exception e)
        {
            // The file may come from anywhere. A program without symbols still runs.
            long now = Environment.TickCount64;
            long next = Interlocked.Read(ref _nextSymbolReport);
            if (now >= next && Interlocked.CompareExchange(ref _nextSymbolReport, now + (SymbolReportEvery * 1000), next) == next)
            {
                _log.LogWarning(e, "The symbols of {Program} could not be read. Others are not reported for a minute", image.Path);
            }
            return (null, null);
        }
    }

    private void ClearPrograms()
    {
        foreach (ProgramImage image in _debug.Images.Where((ProgramImage i) => i.Pid is not null))
        {
            SendAll(new ProgramEvent("program", "ended", Describe(image)), WireJson.Default.ProgramEvent, toViewers: true);
        }
        _debug.Clear();
        _currentPid = 0;
        _reportedPid = 0;
    }

    private ProgramInfo? CurrentProgram()
    {
        ProgramImage? image = _currentPid == 0 ? null : _debug.ByPid(_currentPid);
        return image is null ? null : Describe(image);
    }

    private ProgramInfo Describe(ProgramImage image)
    {
        int pid = image.Pid ?? 0;
        return new ProgramInfo(pid, image.Name, image.Path, _os.ConsoleOf(pid));
    }

    /// <summary>Log text arrives letter by letter and task switches by the hundred, so both are gathered for a moment.</summary>
    private void FlushEvents(double now)
    {
        if (now < _nextEventsAt)
        {
            return;
        }
        _nextEventsAt = now + EventPeriod;
        if (_debugText.Length > 0)
        {
            string text = _debugText.Length <= MaxDebugText ? _debugText.ToString() : _debugText.ToString(0, MaxDebugText) + "\n(more text was left out)\n";
            _debugText.Clear();
            SendAll(new TextEvent("debugText", text), WireJson.Default.TextEvent, toViewers: true);
        }
        if (_heldBack is ProgramEvent last && now >= _programEventsUntil)
        {
            SendProgramEvent(last);
        }
        if (_currentPid != _reportedPid && _debug.ByPid(_currentPid) is ProgramImage current)
        {
            _reportedPid = _currentPid;
            SendAll(new ProgramEvent("program", "current", Describe(current)), WireJson.Default.ProgramEvent, toViewers: true);
        }
    }

    // ---- breakpoints ----

    /// <summary>Replaces the list. Entries that did not change keep their id and their count.</summary>
    internal BreakpointDto[] SetBreakpoints(BreakpointDto[] wanted)
    {
        List<Rule> before = _rules.ToList();
        bool isNew = false;
        _rules.Clear();
        foreach (BreakpointDto item in wanted.Take(MaxBreakpoints))
        {
            Rule? known = before.Find((Rule r) => r.Definition.Id == item.Id && item.Id > 0);
            if (known is not null && known.Definition is BreakpointDto old
                && old.Kind == item.Kind && old.Address == item.Address && old.Length == item.Length && old.Condition == item.Condition)
            {
                before.Remove(known);
                known.Part = item.File == old.File && item.Line == old.Line ? known.Part : PartOf(item, _debug.At(item.Address));
                known.Definition = item;
                if (known.Engine is not null)
                {
                    isNew |= item.Enabled && !known.Engine.Enabled;
                    known.Engine.Enabled = item.Enabled;
                }
                _rules.Add(known);
                continue;
            }
            if (known is not null)
            {
                before.Remove(known);
                Disarm(known);
            }
            ProgramImage? image = item.Kind == "port" ? null : _debug.At(item.Address);
            Rule rule = new Rule
            {
                Definition = item with { Id = known is not null ? item.Id : _nextRuleId++ },
                Program = image?.Path,
                Offset = image is null ? 0 : item.Address - image.Base,
                Part = PartOf(item, image),
            };
            if (image is null && known is not null && known.Definition.Address == item.Address)
            {
                // The program is not in memory now, but it is still its breakpoint.
                rule.Program = known.Program;
                rule.Offset = known.Offset;
                rule.Part = known.Part;
            }
            Arm(rule);
            isNew |= item.Enabled;
            _rules.Add(rule);
        }
        foreach (Rule gone in before)
        {
            Disarm(gone);
        }
        if (isNew)
        {
            FetchAgain();
        }
        BreakpointDto[] result = DescribeBreakpoints();
        SendAll(new BreakpointsEvent("breakpoints", result), WireJson.Default.BreakpointsEvent, toViewers: true);
        return result;
    }

    /// <summary>The next instructions may be in the pipeline already and would pass a new rule, because it is noticed when they are fetched.</summary>
    private void FetchAgain()
    {
        if (_onGates)
        {
            LeaveCircuit(exact: true);
            SyncPausedCircuit();
            StateChanged();
        }
    }

    internal BreakpointDto[] DescribeBreakpoints()
    {
        return _rules.Select((Rule r) => r.Definition with
        {
            Hits = (int)Math.Min(r.EarlierHits + (r.Engine?.HitCount ?? 0), int.MaxValue),
            Error = r.Error,
        }).ToArray();
    }

    private void Arm(Rule rule)
    {
        BreakpointDto item = rule.Definition;
        rule.Error = null;
        try
        {
            if (Math.Abs((long)item.Address) > T3.WordMax)
            {
                throw new FormatException($"There is no address {item.Address}. The highest is {T3.WordMax}.");
            }
            BreakpointSet set = _fast.Breakpoints;
            // Names in the condition belong to the program that the breakpoint is in, not to the one that runs at the moment.
            ProgramImage? home = item.Kind == "port" ? null : _debug.At(item.Address);
            set.Symbols = (string name) => _debug.FindSymbol(name, home);
            int length = Math.Clamp(item.Length, 1, MemorySystem.UpperSize);
            rule.Engine = item.Kind switch
            {
                "code" => set.AddCode(item.Address, item.Condition),
                "read" => set.AddData(item.Address, length, DataAccess.Read, item.Condition),
                "write" => set.AddData(item.Address, length, DataAccess.Write, item.Condition),
                "change" => set.AddData(item.Address, length, DataAccess.Change, item.Condition),
                "port" => set.AddPort(item.Address, DataAccess.Any, item.Condition),
                _ => throw new FormatException($"There is no breakpoint of the kind '{item.Kind}'."),
            };
            rule.Engine.Enabled = item.Enabled;
        }
        catch (FormatException e)
        {
            rule.Error = e.Message;
        }
    }

    private void Disarm(Rule rule)
    {
        if (rule.Engine is not null)
        {
            _fast.Breakpoints.Remove(rule.Engine.Id);
            rule.EarlierHits += rule.Engine.HitCount;
            rule.Engine = null;
        }
    }

    private static bool BelongsTo(Rule rule, ProgramImage image)
    {
        return rule.Program is not null && rule.Program.Equals(image.Path, StringComparison.OrdinalIgnoreCase);
    }

    private static int[] AddressesOf(BreakpointDto item, ProgramImage? image)
    {
        return image is null || item.File is null || item.Line is null
            ? []
            : DebugInfo.LinesOf(image, item.File).FirstOrDefault((SourceLineDto l) => l.Line == item.Line)?.Addresses ?? [];
    }

    private static int PartOf(BreakpointDto item, ProgramImage? image)
    {
        return Array.IndexOf(AddressesOf(item, image), item.Address);
    }

    /// <summary>
    /// A program is in memory, perhaps at another place than last time and perhaps compiled again: its breakpoints follow
    /// their source lines, or keep their distance from the start when they have none. Conditions are read again, because
    /// the names in them may mean other addresses now.
    /// </summary>
    /// <returns>True when a rule has changed.</returns>
    private bool MoveRules(ProgramImage image)
    {
        bool changed = false;
        foreach (Rule rule in _rules)
        {
            bool own = BelongsTo(rule, image);
            if (!own && (rule.Error is null || rule.Lost))
            {
                continue;
            }
            int address = rule.Definition.Address;
            string? lost = null;
            if (own)
            {
                address = T3.Wrap18((long)image.Base + rule.Offset);
                if (rule.Part >= 0 && image.Symbols is not null)
                {
                    int[] places = AddressesOf(rule.Definition, image);
                    address = places.Length > 0 ? places[Math.Min(rule.Part, places.Length - 1)] : address;
                    lost = places.Length > 0 ? null : $"There is no code for line {rule.Definition.Line} of {rule.Definition.File} any more.";
                }
            }
            if (address == rule.Definition.Address && lost == rule.Error && rule.Definition.Condition.Length == 0)
            {
                continue;
            }
            changed = true;
            Disarm(rule);
            rule.Error = lost;
            rule.Lost = lost is not null;
            if (lost is null)
            {
                rule.Offset = own ? address - image.Base : rule.Offset;
                rule.Definition = rule.Definition with { Address = address };
                Arm(rule);
            }
        }
        if (changed)
        {
            SendAll(new BreakpointsEvent("breakpoints", DescribeBreakpoints()), WireJson.Default.BreakpointsEvent, toViewers: true);
        }
        return changed;
    }

    /// <summary>For symbols that come later than the programs that they belong to, in a page that loads them last.</summary>
    internal void FollowSymbolsAgain()
    {
        Post(() =>
        {
            foreach (ProgramImage image in _debug.Images.Where((ProgramImage i) => i.Pid is not null && i.Symbols is null).ToArray())
            {
                _symbols.Follow(image, image.Pid!.Value, null, isRead: false);
            }
        });
    }
}
