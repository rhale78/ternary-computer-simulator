namespace TernarySim.Machine;

public enum BreakpointKind
{
    Code,
    Data,
    Port,
}

[Flags]
public enum DataAccess
{
    Read = 1,
    Write = 2,

    /// <summary>A write that stores a different value.</summary>
    Change = 4,
    Any = Read | Write,
}

/// <summary>One stopping rule. Code rules stop before the instruction, data and port rules right after it.</summary>
public sealed class Breakpoint
{
    internal Breakpoint(int id, BreakpointKind kind, int start, int length, DataAccess access, ConditionExpression? condition)
    {
        Id = id;
        Kind = kind;
        Start = start;
        Length = length;
        Access = access;
        Condition = condition;
    }

    public int Id { get; }

    public BreakpointKind Kind { get; }

    /// <summary>Address or port number.</summary>
    public int Start { get; }

    public int Length { get; }

    public DataAccess Access { get; }

    public ConditionExpression? Condition { get; }

    public bool Enabled { get; set; } = true;

    /// <summary>How often the place was reached with the condition true.</summary>
    public long HitCount { get; internal set; }

    /// <summary>Lets this many hits pass before the first stop.</summary>
    public long SkipCount { get; set; }

    internal bool Touches(int address, int size)
    {
        return address < Start + Length && address + size > Start;
    }
}

/// <summary>Where the fast engine should stop. While it is empty the engine runs a loop without any checks.</summary>
public sealed class BreakpointSet
{
    private readonly List<Breakpoint> _all = [];
    private readonly Dictionary<int, List<Breakpoint>> _code = [];
    private readonly List<Breakpoint> _data = [];
    private readonly List<Breakpoint> _ports = [];
    private int _nextId = 1;
    private (int Epoch, long Instructions, int Pc)? _stop;

    /// <summary>Resolves names in condition texts, for example through a symbol file.</summary>
    public Func<string, int?>? Symbols { get; set; }

    public IReadOnlyList<Breakpoint> All => _all;

    /// <summary>The rule behind the last stop, or null.</summary>
    public Breakpoint? LastHit { get; internal set; }

    public bool IsEmpty => _all.Count == 0;

    internal bool WatchesAccess => _data.Count + _ports.Count > 0;

    /// <exception cref="FormatException">The condition is not valid.</exception>
    public Breakpoint AddCode(int address, string? condition = null)
    {
        return Add(BreakpointKind.Code, address, 1, DataAccess.Read, condition);
    }

    /// <exception cref="FormatException">The condition is not valid.</exception>
    public Breakpoint AddData(int start, int length, DataAccess access, string? condition = null)
    {
        return Add(BreakpointKind.Data, start, length, access, condition);
    }

    /// <summary>Stops on IN (Read) or OUT (Write) with this port. Change is treated as Write.</summary>
    /// <exception cref="FormatException">The condition is not valid.</exception>
    public Breakpoint AddPort(int port, DataAccess access = DataAccess.Any, string? condition = null)
    {
        return Add(BreakpointKind.Port, port, 1, access, condition);
    }

    public bool Remove(int id)
    {
        Breakpoint? found = _all.Find((Breakpoint b) => b.Id == id);
        if (found is null)
        {
            return false;
        }
        _all.Remove(found);
        _data.Remove(found);
        _ports.Remove(found);
        if (found.Kind == BreakpointKind.Code && _code.TryGetValue(found.Start, out List<Breakpoint>? here))
        {
            here.Remove(found);
            if (here.Count == 0)
            {
                _code.Remove(found.Start);
            }
        }
        return true;
    }

    public void Clear()
    {
        _all.Clear();
        _code.Clear();
        _data.Clear();
        _ports.Clear();
    }

    /// <summary>True when a code rule that is switched on belongs to this address, whatever its condition says.</summary>
    internal bool WatchesCode(int address)
    {
        return _code.TryGetValue(address, out List<Breakpoint>? here) && here.Exists((Breakpoint b) => b.Enabled);
    }

    /// <summary>Remembers that the machine stands before an instruction because of a code rule, or because a step ended there.</summary>
    public void NoteStop(Computer computer)
    {
        _stop = (computer.Epoch, computer.Cpu.Instructions, computer.Cpu.Pc);
    }

    /// <summary>For moves that do not raise the instruction count. Coming to the same place after one of them is a new visit.</summary>
    internal void ForgetStop()
    {
        _stop = null;
    }

    /// <summary>True when the machine still stands where the last code rule stopped it. Whichever engine goes on must not stop there again.</summary>
    internal bool StandsAtStop(Computer computer)
    {
        return _stop == (computer.Epoch, computer.Cpu.Instructions, computer.Cpu.Pc);
    }

    internal Breakpoint? HitCode(int address, Computer computer)
    {
        return _code.TryGetValue(address, out List<Breakpoint>? here) ? Hit(here, address, 1, DataAccess.Read, 0, 0, computer) : null;
    }

    /// <summary>Call after the access, so that conditions see its effect.</summary>
    internal Breakpoint? HitData(int address, int size, DataAccess kind, int changedAddress, int changedSize, Computer computer)
    {
        return Hit(_data, address, size, kind, changedAddress, changedSize, computer);
    }

    internal Breakpoint? HitPort(int port, DataAccess kind, Computer computer)
    {
        return Hit(_ports, port, 1, kind, 0, 0, computer);
    }

    private static Breakpoint? Hit(
        List<Breakpoint> candidates, int address, int size, DataAccess kind, int changedAddress, int changedSize, Computer computer)
    {
        Breakpoint? stop = null;
        foreach (Breakpoint candidate in candidates)
        {
            bool touched = (candidate.Access & kind) != 0 && candidate.Touches(address, size);
            bool changed = (candidate.Access & DataAccess.Change) != 0 && changedSize > 0 && candidate.Touches(changedAddress, changedSize);
            if (!candidate.Enabled || !(touched || changed))
            {
                continue;
            }
            if (candidate.Condition is not null && !candidate.Condition.Holds(computer))
            {
                continue;
            }
            candidate.HitCount++;
            if (candidate.HitCount > candidate.SkipCount)
            {
                stop ??= candidate;
            }
        }
        return stop;
    }

    private Breakpoint Add(BreakpointKind kind, int start, int length, DataAccess access, string? condition)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1);
        ConditionExpression? parsed = string.IsNullOrWhiteSpace(condition) ? null : ConditionExpression.Parse(condition, Symbols);
        Breakpoint added = new(_nextId++, kind, start, length, access, parsed);
        _all.Add(added);
        switch (kind)
        {
            case BreakpointKind.Code:
                if (!_code.TryGetValue(start, out List<Breakpoint>? here))
                {
                    here = [];
                    _code[start] = here;
                }
                here.Add(added);
                break;
            case BreakpointKind.Data:
                _data.Add(added);
                break;
            default:
                _ports.Add(added);
                break;
        }
        return added;
    }
}
