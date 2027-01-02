namespace TernarySim.Machine.Tests;

/// <summary>The bus watcher U26 by itself, one clock cycle after the other.</summary>
public sealed class WatchChipTests
{
    private const int Control = -4;
    private const int Select = -3;
    private const int From = -2;
    private const int To = -1;
    private const int Kind = 0;
    private const int Hit = 1;
    private const int Address = 2;
    private const int Count = 3;

    private const int Runs = 1;
    private const int Asks = 3;
    private const int Clears = 9;
    private const int IsOn = 3;
    private const int Base = WatchDevice.Base;

    private readonly WatchDevice _chip = new WatchDevice();

    [Fact]
    public void A_write_into_a_place_is_a_hit_one_cycle_after_it_ended()
    {
        Watch(0, 500, 503, kind: -1);
        Move(502, 1, -1);
        Assert.Equal(0, _chip.Read(Hit));
        Rest();
        // There is one, place 0, a write, by the processor, and no other after it.
        Assert.Equal(1 - 9, _chip.Read(Hit));
        Assert.Equal(502, _chip.Read(Address));
    }

    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(1, -1, false)]
    [InlineData(-1, 1, false)]
    [InlineData(-1, -1, true)]
    [InlineData(0, 1, true)]
    [InlineData(0, -1, true)]
    public void A_place_says_what_it_wants_to_know(int kind, int direction, bool isHit)
    {
        Watch(-1, 40, 40, kind);
        Move(40, 1, direction);
        Rest();
        Assert.Equal(isHit, _chip.State.Hit.IsThere);
    }

    /// <summary>A word that begins in front of the place reaches into it.</summary>
    [Theory]
    [InlineData(98, 1, false)]
    [InlineData(98, 2, false)]
    [InlineData(99, 1, false)]
    [InlineData(99, 2, true)]
    [InlineData(100, 1, true)]
    [InlineData(102, 2, true)]
    [InlineData(103, 1, false)]
    public void Every_tryte_of_a_transfer_counts(int address, int size, bool isHit)
    {
        Watch(1, 100, 102, kind: 0);
        Move(address, size, -1);
        Rest();
        Assert.Equal(isHit, _chip.State.Hit.IsThere);
    }

    [Theory]
    [InlineData(193_710_244, 1, true)]
    [InlineData(-193_710_244, 1, false)]
    [InlineData(193_710_243, 2, true)]
    public void The_ends_of_the_address_space_are_no_neighbours(int address, int size, bool isHit)
    {
        Watch(0, 193_710_244, 193_710_244, kind: 0);
        Move(address, size, -1);
        Rest();
        Assert.Equal(isHit, _chip.State.Hit.IsThere);
    }

    /// <summary>A load that the data cache does not have reads three trytes, too, and that is no fetch.</summary>
    [Fact]
    public void Fetches_and_ports_are_no_hits()
    {
        Watch(0, 0, 1000, kind: 0);
        _chip.Clock(new WatchPins(10, 3, 1, false, true, false, false, false, IsCode: true));
        Move(10, 1, 1, isPort: true);
        Rest();
        Assert.False(_chip.State.Hit.IsThere);
        Move(10, 3, 1, isLent: true);
        Rest();
        Assert.True(_chip.State.Hit is { IsThere: true, ByOther: true, Direction: 1 });
        Assert.Equal((1, 1, 0, 1), (Read(WatchCount.Fetches), Read(WatchCount.Ports), Read(WatchCount.Reads), Read(WatchCount.Hits)));
    }

    [Fact]
    public void The_first_hit_stays_until_somebody_has_seen_it()
    {
        Watch(0, 5, 5, kind: 0);
        Watch(1, 7, 7, kind: 0);
        Move(7, 1, -1);
        Move(5, 1, 1);
        Rest();
        Assert.Equal(new WatchHit(true, 1, -1, false, true, 7), _chip.State.Hit);
        Assert.Equal(2, Read(WatchCount.Hits));
        Rest();
        _chip.Write(Hit, 0);
        Assert.Equal((0, 7), (_chip.Read(Hit), _chip.Read(Address)));
        Move(5, 1, 1);
        Rest();
        Assert.Equal(new WatchHit(true, 0, 1, false, false, 5), _chip.State.Hit);
    }

    /// <summary>The program thanks for one hit in the cycle in which the next one comes.</summary>
    [Fact]
    public void An_acknowledge_does_not_take_a_new_hit_away()
    {
        Watch(0, 5, 6, kind: 0);
        Move(5, 1, -1);
        Move(6, 1, -1);
        Rest();
        _chip.Write(Hit, 0);
        Assert.Equal(new WatchHit(true, 0, -1, false, false, 6), _chip.State.Hit);
    }

    /// <summary>The same traffic, told as single cycles and as spans that come late, early and in any order.</summary>
    [Fact]
    public void Both_ways_to_tell_it_give_the_same()
    {
        for (int seed = 0; seed < 300; seed++)
        {
            Random random = new Random(seed);
            WatchDevice pins = new WatchDevice();
            WatchDevice spans = new WatchDevice();
            void Write(int register, int value)
            {
                pins.Write(register, value);
                spans.Write(register, value);
            }
            List<Action> late = [];
            long now = 0;
            for (int step = 0; step < 200; step++)
            {
                if (random.Next(6) == 0)
                {
                    foreach (Action action in late)
                    {
                        action();
                    }
                    late.Clear();
                    // OUT has a cycle of its own on the bus, and the register changes at its end.
                    pins.Clock(new WatchPins(Base, 1, -1, true, true, false, false, false));
                    spans.Tell(WatchCount.Ports, now, now + 1);
                    spans.Advance(1, lent: false);
                    now++;
                    (int register, int value) = random.Next(5) switch
                    {
                        0 => (Control, random.Next(-13, 14)),
                        1 => (Select, random.Next(-13, 14)),
                        2 => (Kind, random.Next(-1, 2) + IsOn),
                        3 => (Hit, 0),
                        _ => (random.Next(From, To + 1), random.Next(20)),
                    };
                    Write(register, value);
                    Assert.Equal(pins.State.Counts, spans.State.Counts);
                    Assert.Equal(pins.State.Hit, spans.State.Hit);
                    continue;
                }
                int waits = random.Next(3);
                int direction = random.Next(-1, 2);
                WatchPins move = new WatchPins(random.Next(20), random.Next(1, 3), direction, random.Next(4) == 0, false, false, false, random.Next(5) == 0);
                long begin = now;
                long end = now + waits;
                bool retires = random.Next(2) == 0;
                bool isData = direction != 0 && !move.IsPort;
                if (isData)
                {
                    // A transfer that touches a place is known before it ends.
                    spans.Tell(end, new WatchSeen(move.Address, move.Size, direction, false));
                }
                void Tell()
                {
                    if (direction != 0)
                    {
                        spans.Tell(WatchCount.Waits, begin, end);
                        spans.Tell(move.IsPort ? WatchCount.Ports : direction > 0 ? WatchCount.Reads : WatchCount.Writes, end, end + 1);
                    }
                    if (retires)
                    {
                        spans.Tell(WatchCount.Instructions, end, end + 1);
                    }
                    if (move.Sleeps)
                    {
                        spans.Tell(WatchCount.Asleep, begin, end + 1);
                    }
                }
                if (random.Next(2) == 0)
                {
                    late.Insert(random.Next(late.Count + 1), Tell);
                }
                else
                {
                    Tell();
                }
                for (; now <= end; now++)
                {
                    pins.Clock(move with { IsReady = now == end, Retires = retires && now == end });
                }
                spans.Advance(end + 1 - begin, lent: false);
            }
        }
    }

    /// <summary>When several places have the same address, the lowest one gets the hit, and it counts once.</summary>
    [Fact]
    public void The_lowest_place_goes_first()
    {
        Watch(1, 5, 5, kind: 0);
        Watch(-1, 0, 9, kind: 0);
        Move(5, 1, -1);
        Rest();
        Assert.Equal((-1, 1), (_chip.State.Hit.Place, Read(WatchCount.Hits)));
    }

    [Fact]
    public void Cycles_and_instructions_are_counted()
    {
        _chip.Write(Control, Runs);
        for (int i = 0; i < 4; i++)
        {
            _chip.Clock(new WatchPins(8, 2, -1, false, i == 3, false, i % 2 == 0, false));
        }
        _chip.Clock(new WatchPins(0, 1, 0, false, false, false, false, true));
        _chip.Clock(new WatchPins(9, 3, -1, false, false, true, false, true));
        Assert.Equal(new WatchCounts(2, 0, 0, 1, 0, 0, 3, 2, 1), _chip.State.Counts);
    }

    [Fact]
    public void It_stands_still_until_it_is_told_to_run()
    {
        Watch(0, 5, 5, kind: 0);
        _chip.Write(Control, Asks);
        Move(5, 1, -1);
        Rest();
        Assert.Equal((0, 3, new WatchCounts()), (_chip.Read(Hit), _chip.Read(Control), _chip.State.Counts));
        _chip.Write(Control, Runs);
        Move(5, 1, -1);
        Rest();
        _chip.Write(Control, Runs + Asks + Clears);
        Assert.Equal((4, new WatchCounts(), true), (_chip.Read(Control), _chip.State.Counts, _chip.State.Hit.IsThere));
    }

    [Fact]
    public void What_is_written_can_be_read_back()
    {
        foreach (int place in new[] { -1, 0, 1 })
        {
            _chip.Write(Select, place + 6);
            _chip.Write(From, 1000 + place);
            _chip.Write(To, -5000 - place);
            _chip.Write(Kind, place + 3);
        }
        foreach (int place in new[] { -1, 0, 1 })
        {
            _chip.Write(Select, place - 9);
            Assert.Equal((place - 9, 1000 + place, -5000 - place, place + 3), (_chip.Read(Select), _chip.Read(From), _chip.Read(To), _chip.Read(Kind)));
        }
        Assert.Equal(0, _chip.Read(4));
    }

    [Fact]
    public void A_snapshot_keeps_the_chip_and_an_old_one_has_none()
    {
        Computer one = new Computer(new ComputerOptions());
        foreach ((int port, int value) in new[] { (150, 1), (151, 20), (152, 30), (153, IsOn - 1), (149, Runs + Asks), (150, 6) })
        {
            one.WritePort(port, value);
        }
        one.Watcher.Clock(new WatchPins(25, 2, -1, false, true, true, true, false));
        one.Watcher.Clock(new WatchPins(24, 1, -1, false, true, false, true, false));
        one.Watcher.Clock(new WatchPins(0, 1, 0, false, false, false, false, false));
        byte[] saved = Snapshot.Save(one);
        Computer two = new Computer(new ComputerOptions());
        Snapshot.Restore(two, saved);
        Assert.Equal(one.Watcher.Whole, two.Watcher.State);
        Assert.True(two.Watcher.State is { Hit: { IsThere: true, ByOther: true, HasMore: true, Address: 25 }, Counts.Hits: 2, Counter: 2 });
        Snapshot.Restore(two, DmaTests.Pack(OldSnapshots.Version15(saved), 15));
        Assert.Equal(new WatchState(), two.Watcher.State);
    }

    private int Read(WatchCount which)
    {
        _chip.Write(Select, 3 * (int)which);
        return _chip.Read(Count);
    }

    private void Watch(int place, int from, int to, int kind)
    {
        _chip.Write(Select, place);
        _chip.Write(From, from);
        _chip.Write(To, to);
        _chip.Write(Kind, kind + 3);
        _chip.Write(Control, Runs);
    }

    private void Move(int address, int size, int direction, bool isPort = false, bool isLent = false)
    {
        _chip.Clock(new WatchPins(address, size, direction, isPort, true, isLent, false, false));
    }

    private void Rest()
    {
        _chip.Clock(new WatchPins(0, 1, 0, false, false, false, false, false));
    }
}
