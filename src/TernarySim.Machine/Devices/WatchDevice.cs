using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>
/// The bus watcher U26. Base port 153. It hangs on the wires of the bus, moves nothing itself, and looks at what others move: it counts, and it asks for an
/// interrupt when a transfer touches one of three places in memory.
///
/// The gates see one clock cycle after the other, see <see cref="Clock"/>. The fast engine knows whole instructions, and some of its transfers become known
/// only when later instructions have been fetched. So it tells spans of cycles, see <see cref="Tell"/>, in any order.
/// </summary>
public sealed class WatchDevice : IPortDevice
{
    public const int Base = 153;

    /// <summary>Weight of the trit of CONTROL that sets all counters to 0. It is not stored.</summary>
    public const int Clears = 9;

    /// <summary>Weight of the trit of KIND that switches a place on.</summary>
    public const int IsOn = 3;

    private readonly InterruptController? _interrupts;

    /// <summary>All registers in a snapshot.</summary>
    internal const int SavedBytes = 35 * 4;

    // No transfer of the fast engine becomes known later than this many cycles after it began.
    private const int LatestNews = 200;

    // Spans that have not ended yet, and transfers that will end.
    private readonly List<(WatchCount Which, long From, long To)> _spans = [];
    // In the order of their ends. Those in front of the first are over.
    private readonly List<(long End, WatchSeen Seen)> _transfers = [];
    private int _first;
    private readonly List<(WatchCount Which, long From, long To)> _guesses = [];

    private WatchState _held;
    private long _now;

    // The counters count since this cycle.
    private long _from;

    // Stretches before that, in which they have counted, too. News from there may still come.
    private readonly List<(long From, long Till)> _past = [];

    // After a stop there is still news from before.
    private long _curiousUntil;

    // What the last cycle has found. An acknowledge in the same cycle does not take it away.
    private WatchHit _fresh;
    private long _freshAt = -1;

    /// <param name="interrupts">Where the line ends. Null for a chip that lies on the table.</param>
    internal WatchDevice(InterruptController? interrupts = null)
    {
        _interrupts = interrupts;
    }

    /// <summary>All registers at once. Setting them forgets what is on its way.</summary>
    public WatchState State
    {
        get => Held;
        internal set
        {
            Held = value;
            Forget();
            SetLine();
        }
    }

    private WatchState Held
    {
        get => _held;
        set
        {
            _held = value;
            _noted = null;
        }
    }

    // For the undo log: nothing has changed since.
    private Noted? _noted;

    /// <summary>What the undo log keeps for a step: the registers, and what is under way.</summary>
    internal sealed record Noted(WatchState State, long Now, long From, (long From, long Till)[] Past, (WatchCount Which, long From, long To)[] Spans, (long End, WatchSeen Seen)[] Transfers);

    /// <summary>The same object as long as the chip rests, so that a chip that nobody uses costs the undo log nothing.</summary>
    internal Noted Note
    {
        get
        {
            bool rests = !IsCurious && _spans.Count == 0 && _transfers.Count == 0;
            if (rests && _noted is not null)
            {
                return _noted;
            }
            Noted note = new Noted(Held, _now, _from, [.. _past], [.. _spans, .. _guesses], [.. _transfers.Skip(_first)]);
            _noted = rests ? note : null;
            return note;
        }
    }

    /// <summary>
    /// <see cref="State"/> after everything that the fast engine has begun is over. That is what somebody needs who goes on with an empty pipeline: the
    /// gates, or a snapshot.
    /// </summary>
    public WatchState Whole
    {
        get
        {
            if (_spans.Count == 0 && _transfers.Count == 0 && _guesses.Count == 0)
            {
                // The gates have a register for what the chip is just looking at.
                return Held;
            }
            WatchDevice copy = new WatchDevice { Held = Held, _now = _now, _from = _from };
            copy._past.AddRange(_past);
            copy._spans.AddRange(_spans);
            copy._transfers.AddRange(_transfers.Skip(_first));
            foreach ((WatchCount which, long from, long to) in _guesses)
            {
                copy.Tell(which, from, to);
            }
            copy.Advance(LatestNews, lent: false);
            return copy.Held;
        }
    }

    /// <summary>The line to the interrupt controller. It is held until a program has written to HIT.</summary>
    public bool Asks => Held.Hit.IsThere && Held.Asks;

    /// <summary>The engine has to tell what goes over the bus.</summary>
    internal bool IsCurious => Held.Runs || _now < _curiousUntil;

    /// <summary>A transfer can raise the line.</summary>
    internal bool MayAsk => Held.Runs && Held.Asks && (Held.Minus.IsOn || Held.Zero.IsOn || Held.Plus.IsOn);

    /// <summary>Cycles from now until the line goes up, or long.MaxValue when nothing on its way will do that.</summary>
    public long CyclesUntilEvent
    {
        get
        {
            if (!Held.Asks)
            {
                return long.MaxValue;
            }
            if (Held.Hit.IsThere)
            {
                // The latch of the interrupt controller sees it with the next cycle.
                return _interrupts is null || _interrupts.IsLatched(InterruptController.WatchLine) ? long.MaxValue : 1;
            }
            if (FindPlace(Held.Seen) is not null)
            {
                return 2;
            }
            long first = long.MaxValue;
            for (int i = _first; i < _transfers.Count && first == long.MaxValue; i++)
            {
                first = FindPlace(_transfers[i].Seen) is null ? first : _transfers[i].End + 3 - _now;
            }
            return first;
        }
    }

    public int Read(int register)
    {
        WatchPlace place = Held[Held.Chosen];
        return register switch
        {
            -4 => (Held.Runs ? 1 : 0) + (Held.Asks ? 3 : 0),
            -3 => Held.Chosen + (3 * Held.Counter),
            -2 => place.From,
            -1 => place.To,
            0 => place.Kind + (place.IsOn ? IsOn : 0),
            1 => HitWord(Held.Hit),
            2 => Held.Hit.Address,
            3 => T3.Wrap18(Held.Counts[(WatchCount)Held.Counter] + Guessed((WatchCount)Held.Counter)),
            _ => 0,
        };
    }

    /// <summary>What a program reads at HIT.</summary>
    public static int HitWord(in WatchHit hit)
    {
        return hit.IsThere ? 1 + (3 * hit.Place) + (9 * hit.Direction) + (hit.ByOther ? 27 : 0) + (hit.HasMore ? 81 : 0) : 0;
    }

    public void Write(int register, int value)
    {
        WatchPlace place = Held[Held.Chosen];
        switch (register)
        {
            case -4:
                Control(value);
                break;
            case -3:
                Held = Held with { Chosen = T3.GetTrit(value, 0), Counter = T3.GetTrit(value, 1) + (3 * T3.GetTrit(value, 2)) };
                break;
            case -2:
                Put(place with { From = value });
                break;
            case -1:
                Put(place with { To = value });
                break;
            case 0:
                Put(place with { Kind = T3.GetTrit(value, 0), IsOn = T3.GetTrit(value, 1) > 0 });
                break;
            case 1:
                Held = Held with { Hit = _freshAt == _now ? _fresh : new WatchHit { Address = Held.Hit.Address } };
                break;
        }
    }

    public void Reset()
    {
        State = new WatchState();
    }

    /// <summary>Back to an earlier moment. The line at the interrupt controller is not touched.</summary>
    internal void GoBack(Noted note)
    {
        Held = note.State;
        _now = note.Now;
        Forget();
        _from = note.From;
        _past.AddRange(note.Past);
        _spans.AddRange(note.Spans);
        _transfers.AddRange(note.Transfers);
    }

    /// <summary>One cycle, with everything that the chip sees on its pins.</summary>
    public void Clock(in WatchPins pins)
    {
        SetLine();
        if (!Held.Runs)
        {
            Look(new WatchSeen());
            _now++;
            return;
        }
        bool moves = pins.Direction != 0;
        bool ends = moves && pins.IsReady;
        bool fetches = pins.IsCode && !pins.IsLent;
        WatchCounts counts = Held.Counts;
        counts = pins.Retires ? Add(counts, WatchCount.Instructions, 1) : counts;
        counts = pins.Sleeps ? Add(counts, WatchCount.Asleep, 1) : counts;
        if (pins.IsLent)
        {
            counts = Add(counts, WatchCount.Lent, 1);
        }
        else if (moves)
        {
            counts = Add(counts, !ends ? WatchCount.Waits : pins.IsPort ? WatchCount.Ports : fetches ? WatchCount.Fetches : pins.Direction > 0 ? WatchCount.Reads : WatchCount.Writes, 1);
        }
        Held = Held with { Counts = counts };
        bool isData = ends && !pins.IsPort && !fetches;
        Look(isData ? new WatchSeen(pins.Address, pins.Size, pins.Direction, pins.IsLent) : new WatchSeen());
        _now++;
    }

    /// <summary>Cycles pass. What happens in them has been told, or will be.</summary>
    /// <param name="cycles">How many.</param>
    /// <param name="lent">Another chip had the bus.</param>
    internal void Advance(long cycles, bool lent)
    {
        long end = _now + cycles;
        if (cycles > 0)
        {
            SetLine();
        }
        if (lent && Held.Runs)
        {
            Held = Held with { Counts = Add(Held.Counts, WatchCount.Lent, cycles) };
        }
        while (_now < end && (_transfers.Count > 0 || Held.Seen.Direction != 0))
        {
            long at = _first < _transfers.Count ? _transfers[_first].End : long.MaxValue;
            if (Held.Seen.Direction == 0 && at > _now)
            {
                _now = Math.Min(at, end);
                continue;
            }
            WatchSeen seen = new WatchSeen();
            if (at <= _now)
            {
                seen = Held.Runs ? _transfers[_first].Seen : seen;
                _first++;
                if (_first == _transfers.Count)
                {
                    _transfers.Clear();
                    _first = 0;
                }
            }
            Look(seen);
            _now++;
            if (_now < end)
            {
                SetLine();
            }
        }
        _now = end;
        for (int i = _spans.Count - 1; i >= 0; i--)
        {
            (WatchCount which, long from, long to) = _spans[i];
            if (from < end)
            {
                _spans.RemoveAt(i);
                Tell(which, from, to);
            }
        }
    }

    /// <summary>
    /// The fast engine has found out about something that is counted. The cycles may be over already, or lie ahead.
    /// </summary>
    /// <param name="which">What it is.</param>
    /// <param name="from">The first cycle in which it is so.</param>
    /// <param name="to">The first cycle in which it is no longer so.</param>
    internal void Tell(WatchCount which, long from, long to)
    {
        long counted = Overlap(from, to);
        if (counted > 0)
        {
            Held = Held with { Counts = Add(Held.Counts, which, counted) };
        }
        // Also while the chip stands still: the OUT that starts it is told before it does.
        if (to > _now)
        {
            _spans.Add((which, Math.Max(from, _now), to));
        }
    }

    /// <summary>A transfer of data that touches one of the places will end in this cycle, or did a moment ago.</summary>
    internal void Tell(long end, in WatchSeen seen)
    {
        if (Held.Runs && FindPlace(seen) is not null)
        {
            end = Math.Max(end, _now);
            // Nearly always it is the last one.
            int place = _transfers.Count;
            while (place > _first && _transfers[place - 1].End > end)
            {
                place--;
            }
            _transfers.Insert(place, (end, seen));
        }
    }

    /// <summary>One of the other chips moves something.</summary>
    /// <param name="left">Cycles that remain, after this move, of the time that is just passing.</param>
    internal void See(int address, int size, int direction, long left)
    {
        if (left != MemorySystem.OnlyLooks)
        {
            Tell(PassingUntil - left - 1, new WatchSeen(address, size, direction, true));
        }
    }

    /// <summary>Until when the time goes that is just passing. The other chips have their turn before this one.</summary>
    internal long PassingUntil { get; set; }

    /// <summary>The same as <see cref="Tell(WatchCount, long, long)"/> for something that is only looked ahead at. It holds until <see cref="ForgetGuesses"/>.</summary>
    internal void Guess(WatchCount which, long from, long to)
    {
        _guesses.Add((which, from, to));
    }

    internal void ForgetGuesses()
    {
        _guesses.Clear();
    }

    /// <summary>One of the places wants to know about this.</summary>
    internal bool Touches(int address, int size, int direction)
    {
        return Held.Runs && FindPlace(new WatchSeen(address, size, direction, false)) is not null;
    }

    /// <summary>The cycle that the chip counts from, for an engine that counts its cycles from somewhere else.</summary>
    internal long Now
    {
        get => _now;
        set
        {
            Forget();
            _now = value;
            _from = value;
        }
    }

    /// <summary>The latch of the interrupt controller takes the wire as it was before the clock edge.</summary>
    private void SetLine()
    {
        _interrupts?.SetLevel(InterruptController.WatchLine, Asks);
    }

    internal void Save(BinaryWriter writer)
    {
        WatchState s = Whole;
        List<int> values = [s.Runs ? 1 : 0, s.Asks ? 1 : 0, s.Chosen, s.Counter];
        for (int i = -1; i <= 1; i++)
        {
            values.AddRange([s[i].From, s[i].To, s[i].Kind, s[i].IsOn ? 1 : 0]);
        }
        values.AddRange([s.Seen.Address, s.Seen.Size, s.Seen.Direction, s.Seen.ByOther ? 1 : 0]);
        values.AddRange([s.Hit.IsThere ? 1 : 0, s.Hit.Place, s.Hit.Direction, s.Hit.ByOther ? 1 : 0, s.Hit.HasMore ? 1 : 0, s.Hit.Address]);
        for (int i = -4; i <= 4; i++)
        {
            values.Add(s.Counts[(WatchCount)i]);
        }
        foreach (int value in values)
        {
            writer.Write(value);
        }
    }

    /// <summary>Every register gets only as many trits as it has.</summary>
    internal void Load(BinaryReader reader)
    {
        int Next(int trits)
        {
            return T3.Mask(T3.Wrap18(reader.ReadInt32()), (T3.Pow3(trits) - 1) / 2);
        }
        WatchPlace Place()
        {
            return new WatchPlace(Next(18), Next(18), Next(1), Next(1) > 0);
        }
        State = new WatchState
        {
            Runs = Next(1) > 0, Asks = Next(1) > 0, Chosen = Next(1), Counter = Next(2), Minus = Place(), Zero = Place(), Plus = Place(),
            Seen = new WatchSeen(Next(18), Math.Clamp(Next(2), 0, 3), Next(1), Next(1) > 0),
            Hit = new WatchHit(Next(1) > 0, Next(1), Next(1), Next(1) > 0, Next(1) > 0, Next(18)),
            Counts = new WatchCounts(Next(18), Next(18), Next(18), Next(18), Next(18), Next(18), Next(18), Next(18), Next(18)),
        };
    }

    private void Control(int value)
    {
        bool runs = T3.GetTrit(value, 0) > 0;
        bool clears = T3.GetTrit(value, 2) > 0;
        if (!runs && Held.Runs)
        {
            _past.RemoveAll(((long From, long Till) stretch) => stretch.Till < _now - LatestNews);
            _past.Add((_from, _now));
            _curiousUntil = _now + LatestNews;
        }
        if (clears)
        {
            _past.Clear();
        }
        if (clears || (runs && !Held.Runs))
        {
            _from = _now;
        }
        Held = Held with { Runs = runs, Asks = T3.GetTrit(value, 1) > 0, Counts = clears ? new WatchCounts() : Held.Counts };
    }

    private void Put(WatchPlace place)
    {
        Held = Held.Chosen < 0 ? Held with { Minus = place } : Held.Chosen == 0 ? Held with { Zero = place } : Held with { Plus = place };
    }

    /// <summary>The chip looks at what the cycle before has left, and keeps what this one brings.</summary>
    private void Look(in WatchSeen next)
    {
        WatchSeen seen = Held.Seen;
        Held = Held with { Seen = next };
        if (FindPlace(seen) is int place)
        {
            _fresh = new WatchHit(true, place, seen.Direction, seen.ByOther, false, seen.Address);
            _freshAt = _now + 1;
            Held = Held with
            {
                Hit = Held.Hit.IsThere ? Held.Hit with { HasMore = true } : _fresh,
                Counts = Held.Runs ? Add(Held.Counts, WatchCount.Hits, 1) : Held.Counts,
            };
        }
    }

    private int? FindPlace(in WatchSeen seen)
    {
        if (seen.Direction == 0)
        {
            return null;
        }
        int last = T3.Wrap18((long)seen.Address + seen.Size - 1);
        for (int i = -1; i <= 1; i++)
        {
            WatchPlace place = Held[i];
            if (place.IsOn && place.Kind != -seen.Direction && seen.Address <= place.To && last >= place.From)
            {
                return i;
            }
        }
        return null;
    }

    private long Overlap(long from, long to)
    {
        long sum = Held.Runs ? Math.Max(0, Math.Min(to, _now) - Math.Max(from, _from)) : 0;
        foreach ((long begin, long till) in _past)
        {
            sum += Math.Max(0, Math.Min(to, till) - Math.Max(from, begin));
        }
        return sum;
    }

    private int Guessed(WatchCount which)
    {
        long sum = 0;
        foreach ((WatchCount other, long from, long to) in _guesses)
        {
            sum += other == which ? Overlap(from, to) : 0;
        }
        return (int)sum;
    }

    private void Forget()
    {
        _spans.Clear();
        _transfers.Clear();
        _guesses.Clear();
        _freshAt = -1;
        _first = 0;
        _past.Clear();
        _from = _now;
        _curiousUntil = _now;
    }

    private static WatchCounts Add(in WatchCounts counts, WatchCount which, long more)
    {
        int sum = T3.Wrap18(counts[which] + more);
        return which switch
        {
            WatchCount.Instructions => counts with { Instructions = sum },
            WatchCount.Fetches => counts with { Fetches = sum },
            WatchCount.Reads => counts with { Reads = sum },
            WatchCount.Writes => counts with { Writes = sum },
            WatchCount.Hits => counts with { Hits = sum },
            WatchCount.Ports => counts with { Ports = sum },
            WatchCount.Waits => counts with { Waits = sum },
            WatchCount.Asleep => counts with { Asleep = sum },
            _ => counts with { Lent = sum },
        };
    }
}
