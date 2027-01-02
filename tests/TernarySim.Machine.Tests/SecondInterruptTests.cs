using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>U24, the second interrupt controller, and the two devices that ask through it: the alarm of the clock and the block mover.</summary>
public sealed class SecondInterruptTests
{
    private const int Second = ClockDevice.CyclesPerSecond;
    private const int Pending = 126;
    private const int Enable = 127;
    private const int Current = 128;
    private const int Table = -729_000;

    [Fact]
    public void Its_lines_have_numbers_and_vectors_of_their_own()
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(Enable, T3.TryteMax);
        for (int line = 9; line < 18; line++)
        {
            Assert.False(computer.InterruptPending);
            Assert.Equal(-1, computer.ReadPort(Current));
            computer.MoreInterrupts.Pulse(line);
            Assert.True(computer.InterruptPending);
            Assert.Equal((-10 - line, line, T3.Pow3(line - 9)), (computer.InterruptVector, computer.ReadPort(Current), computer.ReadPort(Pending)));
            Assert.Equal((0, -1), (computer.ReadPort(9), computer.ReadPort(11)));
            computer.WritePort(Pending, T3.Pow3(line - 9));
        }
        Assert.Equal(T3.TryteMax, computer.ReadPort(Enable));
    }

    [Fact]
    public void The_first_controller_wins_and_then_the_lowest_line()
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(Enable, T3.TryteMax);
        computer.WritePort(10, T3.TryteMax);
        computer.MoreInterrupts.Pulse(14);
        computer.MoreInterrupts.Pulse(10);
        computer.Interrupts.Pulse(8);
        Assert.Equal(-18, computer.InterruptVector);
        computer.WritePort(9, T3.TryteMax);
        Assert.Equal(-20, computer.InterruptVector);
        computer.WritePort(Pending, 3);
        Assert.Equal(-24, computer.InterruptVector);
        computer.WritePort(Enable, 0);
        Assert.False(computer.InterruptPending);
        Assert.Equal(T3.Pow3(5), computer.ReadPort(Pending));
        computer.Reset();
        Assert.Equal((0, 0), (computer.ReadPort(Pending), computer.ReadPort(Enable)));
    }

    /// <summary>The alarm holds its line as long as RANG is on, like a device with something to say.</summary>
    [Fact]
    public void The_alarm_wakes_a_sleeping_processor()
    {
        Computer computer = Asleep(enable: 1, orders: null);
        computer.Clock.Sync = ClockSync.Never;
        computer.Advance(1);
        SetAlarm(computer, computer.Clock.Now.AddSeconds(3));
        FastEngine engine = new(computer);
        engine.Run(10);
        long before = computer.Cpu.Cycles;
        Assert.True(computer.CyclesUntilNextEvent <= 3L * Second);
        Assert.Equal(StopReason.Halted, engine.Run(5L * Second));
        Assert.Equal((1, 1), (computer.Memory.ReadTryte(6000), computer.ReadPort(Pending)));
        Assert.True(computer.Cpu.Cycles - before > 2L * Second);
        // Still RANG: the line is up, and clearing the latch alone does not help.
        computer.WritePort(Pending, 1);
        Assert.Equal(1, computer.ReadPort(Pending));
        computer.WritePort(ClockDevice.ControlPort, -ClockDevice.Rang);
        computer.Advance(1);
        computer.WritePort(Pending, 1);
        Assert.Equal(0, computer.ReadPort(Pending));
    }

    /// <summary>The seconds come from outside, nobody looks at the clock, and the alarm must go off all the same.</summary>
    [Fact]
    public void The_alarm_comes_when_the_host_leads_the_clock()
    {
        FakeTime time = new();
        Computer computer = Asleep(enable: 1, orders: null, time: time);
        SetAlarm(computer, computer.Clock.Now.AddSeconds(2));
        FastEngine engine = new(computer);
        engine.Run(1_000_000);
        Assert.Equal(0, computer.Memory.ReadTryte(6000));
        time.Now += TimeSpan.FromSeconds(3);
        engine.Run(1_000_000);
        Assert.Equal(1, computer.Memory.ReadTryte(6000));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1 + 27, 1)]
    [InlineData(-1 + 27, 1)]
    public void The_block_mover_says_when_it_is_ready_but_only_if_asked(int order, int interrupts)
    {
        Computer computer = Asleep(enable: 3, orders: order);
        FastEngine engine = new(computer);
        Assert.Equal(StopReason.Halted, engine.Run(1_000_000));
        Assert.Equal((interrupts, 0), (computer.Memory.ReadTryte(6000), computer.ReadPort(-9)));
        Assert.Equal(0, computer.ReadPort(Pending) - (interrupts * 3));
    }

    [Fact]
    public void A_refused_order_asks_for_nothing()
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(-6, 0);
        computer.WritePort(-9, 1 + 27);
        computer.Advance(100);
        Assert.Equal((-1, 0), (computer.ReadPort(-9), computer.ReadPort(Pending)));
    }

    [Fact]
    public void A_snapshot_keeps_it()
    {
        Computer computer = Asleep(enable: 3, orders: 1 + 27);
        FastEngine engine = new(computer);
        engine.Run(40);
        computer.MoreInterrupts.Pulse(16);
        Computer loaded = Asm.NewComputer();
        Snapshot.Restore(loaded, Snapshot.Save(computer));
        Assert.Equal((3, T3.Pow3(7)), (loaded.ReadPort(Enable), loaded.ReadPort(Pending)));
        new FastEngine(loaded).Run(1_000_000);
        Assert.Equal(1, loaded.Memory.ReadTryte(6000));
    }

    [Fact]
    public void A_snapshot_of_version_10_has_a_quiet_one()
    {
        Computer computer = Asm.NewComputer();
        computer.Memory.Ram[12345] = 42;
        byte[] old = DmaTests.Pack(OldSnapshots.Version10(Snapshot.Save(computer)), 10);
        Computer loaded = Asm.NewComputer();
        loaded.WritePort(Enable, 5);
        loaded.MoreInterrupts.Pulse(11);
        Snapshot.Restore(loaded, old);
        Assert.Equal((0, 0, 42), (loaded.ReadPort(Enable), loaded.ReadPort(Pending), loaded.Memory.Ram[12345]));
    }

    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    public void A_snapshot_from_the_middle_of_the_work_is_refused(int version)
    {
        Computer computer = Asm.NewComputer();
        byte[] odd = DmaTests.Pack(OldSnapshots.Version10(Snapshot.Save(computer)), version);
        InvalidDataException error = Assert.Throws<InvalidDataException>(() => Snapshot.Restore(computer, odd));
        Assert.Contains($"format version {version}, which was only used", error.Message);
    }

    [Fact]
    public void Steps_back_take_its_lines_with_them()
    {
        // The transfer ends while the program still works with interrupts off, so the line stays pending for some steps.
        Computer computer = Asleep(enable: 3, orders: 1 + 27, works: 250);
        FastEngine engine = new(computer) { Recording = true };
        // In its sleep it is somewhere between two steps, and what it holds then does not count.
        (int Pc, int Pending, int Count) Look()
        {
            return (computer.Cpu.Pc, computer.Cpu.Halted ? 0 : computer.ReadPort(Pending), computer.Memory.ReadTryte(6000));
        }
        List<(int Pc, int Pending, int Count)> seen = [];
        for (int i = 0; i < 300; i++)
        {
            (int, int, int) now = Look();
            engine.Step();
            if (engine.RecordedSteps > seen.Count)
            {
                seen.Add(now);
            }
        }
        Assert.Contains(seen, ((int Pc, int Pending, int Count) s) => s.Pending == 3);
        for (int i = seen.Count - 1; i >= 0; i--)
        {
            Assert.True(engine.StepBack());
            Assert.Equal(seen[i], Look());
        }
        Assert.Equal(0, computer.ReadPort(Pending));
    }

    /// <summary>
    /// The server runs the machine until it sleeps, and lets it sleep in small portions until something wakes it. An interrupt that comes at the end of a
    /// loan is known before its time. Whoever asks for "until it sleeps" then must get on, or both wait for each other for ever.
    /// </summary>
    [Fact]
    public void Running_until_it_sleeps_always_gets_on()
    {
        for (int portion = 1; portion < 60; portion++)
        {
            Computer computer = Asleep(enable: 3, orders: 1 + 27);
            FastEngine engine = new(computer);
            long before = -1;
            int still = 0;
            while (computer.Memory.ReadTryte(6000) == 0 && computer.Cpu.Cycles < 10_000)
            {
                bool sleeps = computer.Cpu.Halted && !computer.InterruptPending;
                engine.StopAtSleep = !sleeps;
                engine.Run(sleeps ? portion : 1000);
                still = computer.Cpu.Cycles == before ? still + 1 : 0;
                before = computer.Cpu.Cycles;
                Assert.True(still < 5, $"Portions of {portion}: it stands still at cycle {before}.");
            }
            Assert.Equal(1, computer.Memory.ReadTryte(6000));
        }
    }

    /// <summary>
    /// A program that gives the block mover its orders and sleeps for ever. Every interrupt of U24 counts tryte 6000 up and
    /// switches the line off, so that a level does not come again. It can count down from a number first.
    /// </summary>
    private static Computer Asleep(int enable, int? orders, TimeProvider? time = null, int works = 0)
    {
        Computer computer = Asm.NewComputer(Computer.AllFeatures, time: time);
        computer.Cpu.Registers[0] = 700_000;
        for (int vector = -27; vector <= -19; vector++)
        {
            new Asm(computer.Memory, Table + (9 * vector)).L(Op.Jmp, 0, 0, 5000 - (Table + (9 * vector)) - 3);
        }
        new Asm(computer.Memory, 5000)
            .L(Op.Ldt, Asm.A, 0, 6000).I(Op.Add, Asm.A, Asm.A, 1).L(Op.Mov, Asm.X, 0, 6000).R(Op.Stt, Asm.A, Asm.X)
            .I(Op.Mov, Asm.A, 0, 0).I(Op.Out, Asm.A, 0, Enable).R(Op.Reti);
        Asm program = new Asm(computer.Memory, 1000).L(Op.Mov, Asm.A, 0, enable).I(Op.Out, Asm.A, 0, Enable);
        if (orders is int order)
        {
            computer.WritePort(-8, 7000);
            computer.WritePort(-7, 8000);
            computer.WritePort(-6, 100);
            program.L(Op.Mov, Asm.A, 0, order).I(Op.Out, Asm.A, 0, -9);
        }
        if (works > 0)
        {
            program.L(Op.Mov, Asm.B, 0, works);
            int again = program.Here;
            program.L(Op.Djnz, Asm.B, 0, 0);
            new Asm(computer.Memory, again).L(Op.Djnz, Asm.B, 0, again - program.Here);
        }
        program.R(Op.Sei, 0, 1);
        int loop = program.Here;
        program.R(Op.Hlt).Jump(Op.Jmp, Cond.AL, loop);
        return computer;
    }

    private static void SetAlarm(Computer computer, DateTime at)
    {
        computer.WritePort(ClockDevice.ControlPort, ClockDevice.AlarmBank);
        foreach ((int port, int value) in new[] { (73, at.Second), (74, at.Minute), (75, at.Hour), (76, at.Day), (71, at.Month), (70, at.Year) })
        {
            computer.WritePort(port, value);
        }
        computer.WritePort(ClockDevice.ControlPort, ClockDevice.Alarm - ClockDevice.AlarmBank);
    }
}
