using TernarySim.Core;

namespace TernarySim.Machine.Tests;

/// <summary>The counters as docs/spec/02-machine.md describes them, k=13.</summary>
public sealed class CounterTests
{
    private const int Channel = 117;
    private const int Count = 118;
    private const int Reload = 119;
    private const int Compare = 120;
    private const int Mode = 121;
    private const int Ended = 116;
    private const int Run = 1;
    private const int Once = 3;
    private const int Edges = 9;
    private const int Ask = 27;
    private const int LineTrit = 2187;

    [Fact]
    public void Each_channel_has_registers_of_its_own()
    {
        Computer computer = Asm.NewComputer();
        for (int channel = -1; channel <= 1; channel++)
        {
            Set(computer, channel, 1000 + channel, -40 * channel, Once + Edges);
        }
        for (int channel = -1; channel <= 1; channel++)
        {
            computer.WritePort(Channel, channel);
            Assert.Equal((channel, 0, 1000 + channel, -40 * channel, Once + Edges),
                (computer.ReadPort(Channel), computer.ReadPort(Count), computer.ReadPort(Reload), computer.ReadPort(Compare), computer.ReadPort(Mode)));
        }
        computer.Reset();
        for (int port = Ended - 3; port <= Mode; port++)
        {
            Assert.Equal(0, computer.ReadPort(port));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(7)]
    [InlineData(1000)]
    public void The_period_is_exactly_reload(int period)
    {
        Computer computer = Asm.NewComputer();
        Set(computer, 0, period, 0, Run);
        Assert.Equal(period, computer.ReadPort(Count));
        for (int i = 0; i < 5; i++)
        {
            computer.Advance(period - 1);
            Assert.Equal((1, 0), (computer.ReadPort(Count), computer.ReadPort(Ended)));
            computer.Advance(1);
            Assert.Equal((period, 3), (computer.ReadPort(Count), computer.ReadPort(Ended)));
            computer.WritePort(Ended, 9841);
            // The end of the very same cycle stays.
            Assert.Equal(3, computer.ReadPort(Ended));
            computer.Advance(period);
            computer.Advance(1);
            if (period > 1)
            {
                computer.WritePort(Ended, 3);
                Assert.Equal(0, computer.ReadPort(Ended));
            }
            // From the beginning again: a counter loads its period only when it starts from standstill.
            computer.WritePort(Mode, 0);
            computer.WritePort(Mode, Run);
            computer.WritePort(Ended, 3);
            if (period == 1)
            {
                return;
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Without_a_period_it_stands_still(int period)
    {
        Computer computer = Asm.NewComputer();
        Set(computer, 1, period, -100, Run + Ask);
        computer.Advance(1000);
        Assert.Equal((0, 0, Run + Ask), (computer.ReadPort(Count), computer.ReadPort(Ended), computer.ReadPort(Mode)));
        Assert.Equal(0, computer.Counters.Out(2));
        Assert.Equal(long.MaxValue, computer.CyclesUntilNextEvent);
    }

    [Fact]
    public void Once_means_once()
    {
        Computer computer = Asm.NewComputer();
        Set(computer, -1, 20, 5, Run + Once);
        computer.Advance(20);
        Assert.Equal((Once, 1, 20), (computer.ReadPort(Mode), computer.ReadPort(Ended), computer.ReadPort(Count)));
        computer.Advance(500);
        Assert.Equal((Once, 20), (computer.ReadPort(Mode), computer.ReadPort(Count)));
        Assert.Equal(0, computer.Counters.Out(0));
    }

    [Fact]
    public void Compare_sets_the_width_of_the_pulse()
    {
        Computer computer = Asm.NewComputer();
        Set(computer, 0, 9, 6, Run);
        string levels = "";
        for (int i = 0; i < 18; i++)
        {
            levels += T3.ToTernary(computer.Counters.Out(1), 1);
            computer.Advance(1);
        }
        Assert.Equal("111TTTTTT111TTTTTT", levels);
        computer.WritePort(Mode, 0);
        Assert.Equal(0, computer.Counters.Out(1));
    }

    /// <summary>So a program can ask for an interrupt, or for the last round, without a dent in its pulses.</summary>
    [Fact]
    public void Only_a_start_from_standstill_loads_the_count()
    {
        Computer computer = Asm.NewComputer();
        Set(computer, 0, 100, 50, Run);
        computer.Advance(30);
        computer.WritePort(Mode, Run + Ask);
        Assert.Equal((70, Run + Ask), (computer.ReadPort(Count), computer.ReadPort(Mode)));
        computer.WritePort(Reload, 40);
        computer.WritePort(Mode, Run + Once);
        Assert.Equal(70, computer.ReadPort(Count));
        computer.WritePort(Mode, 0);
        Assert.Equal(70, computer.ReadPort(Count));
        computer.WritePort(Mode, Run);
        Assert.Equal(40, computer.ReadPort(Count));
    }

    [Fact]
    public void It_can_count_rising_edges_on_its_pin()
    {
        Computer computer = Asm.NewComputer();
        Set(computer, 1, 4, 0, Run + Edges);
        foreach (int level in new[] { 1, 0, 1, -1, 0, 1, 1, -1 })
        {
            computer.Header[PinHeader.Pins + 2] = level;
            computer.Advance(10);
        }
        Assert.Equal((1, 0), (computer.ReadPort(Count), computer.ReadPort(Ended)));
        computer.Header[PinHeader.Pins + 2] = 1;
        computer.Advance(2);
        Assert.Equal(1, computer.ReadPort(Count));
        computer.Advance(1);
        Assert.Equal((4, 9), (computer.ReadPort(Count), computer.ReadPort(Ended)));
    }

    [Fact]
    public void A_counter_can_count_the_ends_of_the_one_before_it()
    {
        Computer computer = Asm.NewComputer();
        Set(computer, 0, 10, 0, Run - Edges);
        Set(computer, 1, 3, 0, Run - Edges + Once);
        Set(computer, -1, 7, 0, Run);
        computer.Advance(7);
        computer.WritePort(Channel, 0);
        Assert.Equal(10, computer.ReadPort(Count));
        computer.Advance(1);
        Assert.Equal(9, computer.ReadPort(Count));
        computer.Advance(70 - 8);
        Assert.Equal((1, 1), (computer.ReadPort(Count), computer.ReadPort(Ended)));
        computer.Advance(1);
        Assert.Equal((10, 1 + 3), (computer.ReadPort(Count), computer.ReadPort(Ended)));
        // Three times ten times seven cycles, and one more for each hand-over.
        computer.WritePort(Channel, 1);
        computer.Advance(211 - 71);
        Assert.Equal((1, 1 + 3, 1 + Once - Edges), (computer.ReadPort(Count), computer.ReadPort(Ended), computer.ReadPort(Mode)));
        computer.Advance(1);
        Assert.Equal((3, 1 + 3 + 9, Once - Edges), (computer.ReadPort(Count), computer.ReadPort(Ended), computer.ReadPort(Mode)));
    }

    [Fact]
    public void Three_counters_that_wait_for_each_other_stand_still()
    {
        Computer computer = Asm.NewComputer();
        for (int channel = -1; channel <= 1; channel++)
        {
            Set(computer, channel, 1, 0, Run - Edges + Ask);
        }
        Assert.Equal(long.MaxValue, computer.CyclesUntilNextEvent);
        computer.Advance(100);
        Assert.Equal(0, computer.ReadPort(Ended));
    }

    [Fact]
    public void An_end_holds_line_7_until_it_is_acknowledged()
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(10, LineTrit);
        Set(computer, 0, 30, 0, Run);
        Set(computer, 1, 100, 0, Run + Ask);
        Assert.Equal(100, computer.CyclesUntilNextEvent);
        computer.Advance(100);
        Assert.False(computer.InterruptPending);
        Assert.Equal(1, computer.CyclesUntilNextEvent);
        computer.Advance(1);
        Assert.True(computer.InterruptPending);
        Assert.Equal(-17, computer.InterruptVector);
        computer.WritePort(9, LineTrit);
        Assert.True(computer.InterruptPending);
        computer.WritePort(Ended, 9);
        computer.Advance(1);
        computer.WritePort(9, LineTrit);
        Assert.False(computer.InterruptPending);
        Assert.Equal(3, computer.ReadPort(Ended));
    }

    /// <summary>The device takes many cycles in one go. That must come out as if it had taken each of them alone, and no event may come sooner than announced.</summary>
    [Fact]
    public void Many_cycles_at_once_are_the_same_as_one_after_another()
    {
        int ends = 0;
        for (int seed = 0; seed < 60; seed++)
        {
            Random random = new Random(seed);
            Computer jumps = Asm.NewComputer();
            Computer steps = Asm.NewComputer();
            for (int i = 0; i < 300; i++)
            {
                int same = random.Next();
                PinsTests.Disturb(jumps, new Random(same));
                PinsTests.Disturb(steps, new Random(same));
                int cycles = random.Next(4) == 0 ? random.Next(1, 400) : random.Next(1, 6);
                jumps.Advance(cycles);
                for (int cycle = 0; cycle < cycles; cycle++)
                {
                    long announced = Math.Min(steps.Counters.CyclesUntilEvent, steps.Pins.CyclesUntilEvent);
                    int before = steps.Interrupts.Pending;
                    bool lines = steps.Counters.Interrupt || steps.Pins.Interrupt;
                    steps.Advance(1);
                    ends += steps.ReadPort(Ended) != 0 ? 1 : 0;
                    if (!lines && (steps.Counters.Interrupt || steps.Pins.Interrupt))
                    {
                        Assert.Equal(1, announced);
                    }
                    Assert.True(steps.Interrupts.Pending == before || announced == 1, $"seed {seed}: an interrupt came {announced} cycles early.");
                }
                Assert.Equal(steps.Counters.State, jumps.Counters.State);
                Assert.Equal(steps.Pins.State, jumps.Pins.State);
                Assert.Equal((steps.Interrupts.Pending, steps.Interrupts.Levels), (jumps.Interrupts.Pending, jumps.Interrupts.Levels));
                steps.WritePort(9, 9841);
                jumps.WritePort(9, 9841);
            }
        }
        Assert.True(ends > 1000);
    }

    private static void Set(Computer computer, int channel, int reload, int compare, int mode)
    {
        computer.WritePort(Channel, channel);
        computer.WritePort(Reload, reload);
        computer.WritePort(Compare, compare);
        computer.WritePort(Mode, mode);
    }
}
