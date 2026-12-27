using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>How often the clock chip takes over the time of the real computer.</summary>
public enum ClockSync
{
    /// <summary>The seconds come from outside. A program sees the time of the real computer, however fast the machine runs.</summary>
    EverySecond,

    /// <summary>The chip counts clock cycles and is corrected every five minutes of real time.</summary>
    EveryFiveMinutes,

    /// <summary>The chip counts clock cycles, and only <see cref="ClockDevice.SyncNow"/> corrects it.</summary>
    Never,
}

/// <summary>Date and time as the registers hold them. The alarm has no weekday.</summary>
public readonly record struct ClockFields(int Second, int Minute, int Hour, int Day, int Weekday, int Month, int Year)
{
    public static ClockFields From(DateTime time)
    {
        return new ClockFields(time.Second, time.Minute, time.Hour, time.Day, (int)time.DayOfWeek, time.Month, time.Year);
    }

    /// <summary>Also for nonsense: day 40 is counted on into the next month.</summary>
    public DateTime ToDateTime()
    {
        return new DateTime(Math.Clamp(Year, 10, 3000), 1, 1).AddMonths(Month - 1).AddDays(Day - 1).AddHours(Hour).AddMinutes(Minute).AddSeconds(Second);
    }

    /// <summary>One second more, as the counters of the chip do it. A value past the end goes on until its trits run out.</summary>
    internal ClockFields Next()
    {
        if (Second != 59)
        {
            return this with { Second = ClockDevice.Trits(Second + 1, 5) };
        }
        if (Minute != 59)
        {
            return this with { Second = 0, Minute = ClockDevice.Trits(Minute + 1, 5) };
        }
        if (Hour != 23)
        {
            return this with { Second = 0, Minute = 0, Hour = ClockDevice.Trits(Hour + 1, 4) };
        }
        ClockFields next = this with { Second = 0, Minute = 0, Hour = 0, Weekday = Weekday == 6 ? 0 : ClockDevice.Trits(Weekday + 1, 3) };
        if (Day != LastDay(Month, Year))
        {
            return next with { Day = ClockDevice.Trits(Day + 1, 4) };
        }
        return Month != 12 ? next with { Day = 1, Month = ClockDevice.Trits(Month + 1, 3) }
            : next with { Day = 1, Month = 1, Year = ClockDevice.Trits(Year + 1, 8) };
    }

    /// <summary>Every fourth year is a leap year. That is right from 1901 to 2099.</summary>
    internal static int LastDay(int month, int year)
    {
        return month switch
        {
            2 => year % 4 == 0 ? 29 : 28,
            4 or 6 or 9 or 11 => 30,
            _ => 31,
        };
    }

    /// <summary>Not earlier than the other, without looking at the weekday.</summary>
    internal bool HasReached(in ClockFields other)
    {
        return (Year, Month, Day, Hour, Minute, Second).CompareTo((other.Year, other.Month, other.Day, other.Hour, other.Minute, other.Second)) >= 0;
    }
}

/// <summary>All that the registers in U23 hold.</summary>
public record struct ClockState
{
    public ClockFields Time { get; set; }

    public ClockFields Alarm { get; set; }

    /// <summary>Cycles until the next second. 5,000,000 while the chip does not count for itself.</summary>
    public int Left { get; set; }

    /// <summary>A program is setting the time: nothing moves.</summary>
    public bool IsHeld { get; set; }

    /// <summary>The ports lead to the registers of the alarm.</summary>
    public bool ShowsAlarm { get; set; }

    /// <summary>The alarm waits for its time.</summary>
    public bool IsArmed { get; set; }

    /// <summary>The alarm has gone off, and nobody has acknowledged it.</summary>
    public bool Rang { get; set; }

    /// <summary>A program has written the time, and the receiver has not yet worked out how far that is from the host.</summary>
    public bool IsTouched { get; set; }
}

/// <summary>What the battery keeps while the computer is off.</summary>
/// <param name="Time">What the clock showed.</param>
/// <param name="Host">What the real computer showed at that moment.</param>
/// <param name="Difference">Seconds by which a program has set the clock ahead of the host.</param>
public sealed record ClockBattery(DateTime Time, DateTime Host, long Difference);

/// <summary>
/// The clock chip U23. Base port 72. It counts cycles or, with <see cref="ClockSync.EverySecond"/>, gets every second from outside. The chip in the gates does
/// the same; only what comes from the host arrives there up to three cycles later, because nobody can say in which cycle a real second begins.
/// </summary>
public sealed class ClockDevice : IPortDevice
{
    public const int Base = 72;
    public const int ControlPort = 68;
    public const int CyclesPerSecond = 5_000_000;

    // The trits of the control word. Written, + switches on, - switches off and 0 leaves it. Read, + is on.
    public const int Hold = 1;
    public const int AlarmBank = 3;
    public const int Alarm = 9;
    public const int Rang = 27;

    /// <summary>Written only: takes away the difference that a program has set.</summary>
    public const int FollowHost = 81;

    /// <summary>Size of the chip in a snapshot, without the milliseconds.</summary>
    public const int SavedBytes = (15 * 4) + 8 + 6;

    // More than 3,000 years. Only a damaged file asks for more.
    private const long MaxDifference = 100_000_000_000;

    private static readonly TimeSpan SyncInterval = TimeSpan.FromMinutes(5);

    /// <summary>
    /// While the host leads the seconds, an armed alarm is held against its time after this many cycles, 10 ms of the machine. Nobody has to look at the
    /// clock for that, and asking the host is too slow for every instruction.
    /// </summary>
    private const int LookInterval = CyclesPerSecond / 100;

    private readonly TimeProvider _time;
    private readonly InterruptController _interrupts;
    private int _untilLook = LookInterval;
    private long _start;
    private long _offset;
    private ClockState _state;
    private long _difference;
    private ClockSync _sync;
    private long _lastSync;
    private bool _syncWanted;

    // Nothing but the count of cycles changes.
    private bool _onlyCounts;
    private Noted? _noted;

    internal ClockDevice(TimeProvider time, InterruptController interrupts)
    {
        _time = time;
        _interrupts = interrupts;
        _state.Left = CyclesPerSecond;
        _state.Time = FromHost();
        Reset();
    }

    /// <summary>Milliseconds of real time since power on or reset.</summary>
    public long ElapsedMilliseconds => _offset + (long)_time.GetElapsedTime(_start).TotalMilliseconds;

    /// <summary>Date and time as the registers would give them now.</summary>
    public DateTime Now
    {
        get
        {
            Follow();
            return (_syncWanted && !_state.IsHeld ? FromHost() : _state.Time).ToDateTime();
        }
    }

    /// <summary>How far a program has set the clock ahead of the host.</summary>
    public TimeSpan Difference => TimeSpan.FromSeconds(_difference);

    /// <summary>A setting of the simulator and no part of the machine's state.</summary>
    public ClockSync Sync
    {
        get => _sync;
        set
        {
            if (value == _sync)
            {
                return;
            }
            Follow();
            _sync = value;
            _syncWanted = false;
            if (value == ClockSync.EveryFiveMinutes)
            {
                SyncNow();
            }
            Changed();
        }
    }

    /// <summary>The seconds come from the host.</summary>
    public bool FollowsHost => _sync == ClockSync.EverySecond;

    /// <summary>The time of the host is to be taken over as soon as cycles pass.</summary>
    internal bool IsSyncWanted => _syncWanted;

    /// <summary>All registers at once, for the gate engine that takes over or gives back.</summary>
    public ClockState State
    {
        get
        {
            Follow();
            return _state;
        }
        set
        {
            _state = value;
            _interrupts.SetLevel(InterruptController.AlarmLine, _state.Rang);
            Changed();
        }
    }

    /// <summary>
    /// Cycles until the interrupt line may rise, or long.MaxValue when it will not. Never later than it really does. 1 when it has just risen:
    /// the interrupt controller sees it with the next cycle.
    /// </summary>
    public long CyclesUntilEvent
    {
        get
        {
            if (_state.Rang)
            {
                return _interrupts.IsLatched(InterruptController.AlarmLine) ? long.MaxValue : 1;
            }
            if (!_state.IsArmed || _state.IsHeld)
            {
                return long.MaxValue;
            }
            return _onlyCounts ? _state.Left : FollowsHost && !_state.IsTouched && !IsDue ? _untilLook : 1;
        }
    }

    /// <summary>What survives while the computer is off. Put back later, the clock has gone on in the meantime.</summary>
    public ClockBattery Battery
    {
        get => new ClockBattery(Now, HostNow(), _difference);
        set
        {
            _difference = Math.Clamp(value.Difference, -MaxDifference, MaxDifference);
            TimeSpan off = HostNow() - value.Host;
            _state.Time = ClockFields.From(Limit(value.Time, off > TimeSpan.Zero ? off : TimeSpan.Zero));
            Changed();
        }
    }

    /// <summary>Takes over the time of the host, and the difference to it that was set, with the next cycles.</summary>
    public void SyncNow()
    {
        _lastSync = _time.GetTimestamp();
        _syncWanted = !FollowsHost;
        Changed();
    }

    /// <summary>To be called again and again while the machine runs: every five minutes of real time it syncs, if that is wanted.</summary>
    public void SyncWhenDue()
    {
        if (_sync == ClockSync.EveryFiveMinutes && _time.GetElapsedTime(_lastSync) >= SyncInterval)
        {
            SyncNow();
        }
    }

    public int Read(int register)
    {
        if (register == 0)
        {
            return T3.Wrap18(ElapsedMilliseconds);
        }
        Follow();
        if (register == ControlPort - Base)
        {
            return (_state.IsHeld ? Hold : 0) + (_state.ShowsAlarm ? AlarmBank : 0) + (_state.IsArmed ? Alarm : 0) + (_state.Rang ? Rang : 0);
        }
        ClockFields shown = _state.ShowsAlarm ? _state.Alarm : _state.Time;
        return register switch
        {
            1 => shown.Second,
            2 => shown.Minute,
            3 => shown.Hour,
            4 => shown.Day,
            -1 => shown.Month,
            -2 => shown.Year,
            -3 => shown.Weekday,
            _ => 0,
        };
    }

    public void Write(int register, int value)
    {
        if (register == 0)
        {
            return;
        }
        Follow();
        if (register == ControlPort - Base)
        {
            Control(value);
        }
        else if (_state.ShowsAlarm)
        {
            _state.Alarm = Replace(_state.Alarm, register, value) with { Weekday = 0 };
        }
        else
        {
            _state.Time = Replace(_state.Time, register, value);
            _state.IsTouched = true;
        }
        Changed();
    }

    public void Advance(long cycles)
    {
        if (FollowsHost && _state.IsArmed && cycles > 0)
        {
            _untilLook -= (int)Math.Min(cycles, _untilLook);
            if (_untilLook == 0)
            {
                _untilLook = LookInterval;
                Follow();
            }
        }
        while (cycles > 0)
        {
            // The latch of the interrupt controller takes the wire as it was before the clock edge, like every flip-flop.
            _interrupts.SetLevel(InterruptController.AlarmLine, _state.Rang);
            if (_onlyCounts)
            {
                if (cycles < _state.Left)
                {
                    _state.Left -= (int)cycles;
                    return;
                }
                cycles -= _state.Left;
                _state.Left = CyclesPerSecond;
                _state.Time = _state.Time.Next();
                Changed();
                continue;
            }
            if (IsAtRest)
            {
                return;
            }
            Step();
            cycles--;
        }
    }

    /// <summary>The time of the host with the difference that a program has set.</summary>
    internal ClockFields FromHost()
    {
        return ClockFields.From(Limit(HostNow(), TimeSpan.FromSeconds(_difference)));
    }

    /// <summary>A program has set this time and let go: from now on the clock is so far away from the host.</summary>
    internal void TakeOver(in ClockFields set)
    {
        _difference = (long)(set.ToDateTime() - HostNow()).TotalSeconds;
        _noted = null;
    }

    /// <summary>A program wants the time of the host.</summary>
    internal void ForgetDifference()
    {
        _difference = 0;
        SyncNow();
    }

    /// <summary>The receiver hands a time to the chip in the gates.</summary>
    internal bool TakeRequest()
    {
        bool wanted = _syncWanted;
        _syncWanted = false;
        Changed();
        return wanted;
    }

    /// <summary>The number in the lowest trits.</summary>
    internal static int Trits(int value, int width)
    {
        int size = T3.Pow3(width);
        int rest = value % size;
        return rest > size / 2 ? rest - size : rest < -(size / 2) ? rest + size : rest;
    }

    /// <summary>For the undo log. The first is the same object as long as only the count of cycles changes.</summary>
    internal (Noted Registers, int Left) Note => (_noted ??= new Noted(_state, _difference, _syncWanted), _state.Left);

    internal void GoBack(Noted registers, int left)
    {
        _state = registers.State;
        _state.Left = left;
        _difference = registers.Difference;
        _syncWanted = registers.SyncWanted && !FollowsHost;
        Changed();
        _noted = registers;
    }

    /// <summary>The time does not stop for a reset, and it stays when the computer is switched off: the chip has a battery.</summary>
    internal void Reset()
    {
        _start = _time.GetTimestamp();
        _offset = 0;
        _state.IsHeld = false;
        _state.ShowsAlarm = false;
        _state.IsArmed = false;
        _state.Rang = false;
        _interrupts.SetLevel(InterruptController.AlarmLine, false);
        Changed();
    }

    internal void SaveMilliseconds(BinaryWriter writer)
    {
        writer.Write(ElapsedMilliseconds);
    }

    internal void LoadMilliseconds(BinaryReader reader)
    {
        _start = _time.GetTimestamp();
        _offset = reader.ReadInt64();
    }

    internal void Save(BinaryWriter writer)
    {
        Follow();
        foreach (ClockFields fields in new[] { _state.Time, _state.Alarm })
        {
            writer.Write(fields.Second);
            writer.Write(fields.Minute);
            writer.Write(fields.Hour);
            writer.Write(fields.Day);
            writer.Write(fields.Weekday);
            writer.Write(fields.Month);
            writer.Write(fields.Year);
        }
        writer.Write(_state.Left);
        writer.Write(_difference);
        writer.Write(_state.IsHeld);
        writer.Write(_state.ShowsAlarm);
        writer.Write(_state.IsArmed);
        writer.Write(_state.Rang);
        writer.Write(_state.IsTouched);
        writer.Write(_syncWanted);
    }

    internal void Load(BinaryReader reader)
    {
        ClockFields ReadFields()
        {
            return new ClockFields(Trits(reader.ReadInt32(), 5), Trits(reader.ReadInt32(), 5), Trits(reader.ReadInt32(), 4), Trits(reader.ReadInt32(), 4),
                Trits(reader.ReadInt32(), 3), Trits(reader.ReadInt32(), 3), Trits(reader.ReadInt32(), 8));
        }
        _state = new ClockState { Time = ReadFields(), Alarm = ReadFields(), Left = Math.Clamp(reader.ReadInt32(), 1, CyclesPerSecond) };
        _difference = Math.Clamp(reader.ReadInt64(), -MaxDifference, MaxDifference);
        _state.IsHeld = reader.ReadBoolean();
        _state.ShowsAlarm = reader.ReadBoolean();
        _state.IsArmed = reader.ReadBoolean();
        _state.Rang = reader.ReadBoolean();
        _state.IsTouched = reader.ReadBoolean();
        _syncWanted = reader.ReadBoolean() && !FollowsHost;
        Changed();
    }

    /// <summary>For snapshots from before the clock could be set.</summary>
    internal void LoadNothing()
    {
        _difference = 0;
        _syncWanted = false;
        _state = new ClockState { Time = FromHost(), Left = CyclesPerSecond };
        Changed();
    }

    /// <summary>What a copy of the machine needs and a snapshot leaves out.</summary>
    internal void CopySettings(ClockDevice other)
    {
        _sync = other._sync;
        _lastSync = _time.GetTimestamp();
        _syncWanted = other._syncWanted;
        Changed();
    }

    /// <summary>Held, or led by the host with nothing left to do: then cycles change nothing.</summary>
    private bool IsAtRest => _state.Left == CyclesPerSecond && !IsDue
        && (_state.IsHeld || (FollowsHost && !_state.IsTouched));

    private bool IsDue => _state.IsArmed && !_state.IsHeld && _state.Time.HasReached(_state.Alarm);

    /// <summary>One cycle in which more happens than counting. Every part works with what the others held at its beginning, like flip-flops do.</summary>
    private void Step()
    {
        ClockState old = _state;
        bool stands = old.IsHeld || FollowsHost;
        if (IsDue)
        {
            _state.Rang = true;
            _state.IsArmed = false;
        }
        bool steps = !stands && old.Left <= 1;
        _state.Left = stands || steps ? CyclesPerSecond : old.Left - 1;
        if (steps)
        {
            _state.Time = old.Time.Next();
        }
        if (!old.IsHeld)
        {
            if (old.IsTouched)
            {
                TakeOver(old.Time);
                _state.IsTouched = false;
            }
            else if (_syncWanted)
            {
                _syncWanted = false;
                _state.Time = FromHost();
                _state.Left = CyclesPerSecond;
            }
        }
        Changed();
    }

    /// <summary>Under <see cref="ClockSync.EverySecond"/> the registers follow the host. It is enough to do that when somebody looks.</summary>
    private void Follow()
    {
        if (!FollowsHost || _state.IsHeld || _state.IsTouched)
        {
            return;
        }
        ClockFields now = FromHost();
        if (now != _state.Time)
        {
            _state.Time = now;
            _noted = null;
        }
        if (IsDue)
        {
            _state.Rang = true;
            _state.IsArmed = false;
            _noted = null;
        }
    }

    private void Control(int value)
    {
        bool Switch(int place, bool old)
        {
            int order = T3.GetTrit(value, place);
            return order > 0 || (order == 0 && old);
        }
        _state.IsHeld = Switch(0, _state.IsHeld);
        _state.ShowsAlarm = Switch(1, _state.ShowsAlarm);
        _state.IsArmed = Switch(2, _state.IsArmed);
        _state.Rang = Switch(3, _state.Rang);
        if (T3.GetTrit(value, 4) > 0)
        {
            ForgetDifference();
        }
    }

    private static ClockFields Replace(in ClockFields fields, int register, int value)
    {
        return register switch
        {
            1 => fields with { Second = Trits(value, 5) },
            2 => fields with { Minute = Trits(value, 5) },
            3 => fields with { Hour = Trits(value, 4) },
            4 => fields with { Day = Trits(value, 4) },
            -1 => fields with { Month = Trits(value, 3) },
            -2 => fields with { Year = Trits(value, 8) },
            -3 => fields with { Weekday = Trits(value, 3) },
            _ => fields,
        };
    }

    private void Changed()
    {
        _noted = null;
        _onlyCounts = !FollowsHost && !_state.IsHeld && !_state.IsTouched && !_syncWanted && !IsDue;
    }

    /// <summary>Local time in whole seconds.</summary>
    private DateTime HostNow()
    {
        DateTime now = _time.GetLocalNow().DateTime;
        return new DateTime(now.Ticks - (now.Ticks % TimeSpan.TicksPerSecond));
    }

    /// <summary>The chip has eight trits for the year.</summary>
    private static DateTime Limit(DateTime time, TimeSpan more)
    {
        return new DateTime(Math.Clamp(time.Ticks + more.Ticks, 0, new DateTime(3200, 1, 1).Ticks));
    }

    internal sealed record Noted(ClockState State, long Difference, bool SyncWanted);
}
