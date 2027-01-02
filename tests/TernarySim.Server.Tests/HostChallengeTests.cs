using System.Text.Json;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>Faults found by driving the server like a browser, each reduced to a machine host with a clock turned by hand.</summary>
public sealed class HostChallengeTests
{
    private const string Busy = "_start:\nloop:\n    ADD A, 1\n    JMP loop\n";
    private const string Asleep = "_start:\n    EI\nloop:\n    HLT\n    JMP loop\n";

    /// <summary>A burst in the circuits of a sleeping CPU is one cycle long, but 2000 were taken from the clock for it.</summary>
    [Fact]
    public void WatchingASleepingMachineDoesNotSlowItsClock()
    {
        using HostBench bench = new HostBench(true);
        bench.Clock.Drift = 20;
        ClientSession client = bench.Connect(60, ["status", "pipeline"]);
        bench.Send(client, new ClientMessage { T = "clock", Hz = 1_000_000 });
        bench.Run(Asleep);
        bench.Pass(200);
        long before = bench.Computer.Cpu.Cycles;
        double start = bench.Clock.Milliseconds;
        for (int i = 0; i < 200; i++)
        {
            bench.Pass(5);
            client.TakeFrame();
        }
        double due = (bench.Clock.Milliseconds - start) * 1000;
        Assert.InRange(bench.Computer.Cpu.Cycles - before, due * 0.98, due * 1.02);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(10)]
    [InlineData(1000)]
    public void AMeasuredClockIsTheRealOne(double hz)
    {
        using HostBench bench = new HostBench(true);
        bench.Clock.Drift = 20;
        ClientSession client = bench.Connect("status", "pipeline");
        bench.Send(client, new ClientMessage { T = "clock", Hz = hz });
        bench.Run(Busy);
        bench.Clock.Drift = 1;
        bench.StatusAfter(client, 3500);
        for (int i = 0; i < 8; i++)
        {
            double shown = bench.StatusAfter(client, 700).GetProperty("actualHz").GetDouble();
            Assert.InRange(shown, hz * 0.95, hz * 1.05);
        }
    }

    [Theory]
    [InlineData("instruction", 3000)]
    [InlineData("cycle", 5000)]
    [InlineData("phase", 5000)]
    public void AStepOfManyLeavesTimeForOthers(string unit, int count)
    {
        using HostBench bench = new HostBench(true);
        bench.Clock.Drift = 20;
        ClientSession client = bench.Connect("status", "pipeline");
        bench.Send(client, new ClientMessage { T = "clock", Hz = 1000 });
        bench.Run(Busy);
        bench.Send(client, new ClientMessage { T = "pause" });
        bench.Host.Tick();
        long cycles = bench.Computer.Cpu.Cycles;
        bench.Send(client, new ClientMessage { T = "step", Unit = unit, Count = count });
        for (int i = 0; i < 10_000; i++)
        {
            double before = bench.Clock.Milliseconds;
            bench.Host.Tick();
            Assert.InRange(bench.Clock.Milliseconds - before, 0, 30);
            if (client.TakeFrame() is byte[] frame && HostBench.Json(Frame.Parse(frame), Block.Status) is JsonElement status
                && status.GetProperty("stop") is { ValueKind: JsonValueKind.Object } stop && stop.GetProperty("kind").GetString() == "step")
            {
                long passed = bench.Computer.Cpu.Cycles - cycles;
                long least = unit == "phase" ? count / 4 : count;
                // Instruction steps let one instruction at a time through all five stages.
                Assert.InRange(passed, least, least * (unit == "instruction" ? 6L : 4L) + 4);
                Assert.True(i > 2, "The whole step was made at once.");
                return;
            }
        }
        Assert.Fail("The step did not end.");
    }

    /// <summary>Stepping over a function that waits for a key kept one processor of the real computer busy and let time race.</summary>
    [Fact]
    public void AStepThatWaitsForAKeyRests()
    {
        using HostBench bench = new HostBench();
        bench.Clock.Drift = 1;
        ClientSession client = bench.Connect("status");
        bench.Run("_start:\n    MOV SP, 5000\n    CALL wait\nend:\n    JMP end\nwait:\n    EI\n    HLT\n    RET\n");
        bench.Send(client, new ClientMessage { T = "pause" });
        bench.Host.Tick();
        bench.Host.Post(() =>
        {
            bench.Computer.Cpu.Halted = false;
            bench.Computer.Cpu.Pc = HostBench.Start;
        });
        bench.Send(client, new ClientMessage { T = "step", Unit = "instruction" });
        bench.Send(client, new ClientMessage { T = "step", Unit = "over" });
        bench.Pass(100);
        long before = bench.Computer.Cpu.Cycles;
        double start = bench.Clock.Milliseconds;
        double least = double.MaxValue;
        for (int i = 0; i < 100; i++)
        {
            bench.Clock.Pass(5);
            least = Math.Min(least, bench.Host.Tick());
        }
        Assert.True(least > 0, "The host did not rest.");
        Assert.True(bench.Computer.Cpu.Halted);
        double due = (bench.Clock.Milliseconds - start) * 5000;
        Assert.InRange(bench.Computer.Cpu.Cycles - before, due * 0.9, due * 1.1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5_000_000)]
    public void NothingToDoMeansNoWork(double hz)
    {
        using HostBench bench = new HostBench();
        ClientSession client = bench.Connect("status");
        bench.Send(client, new ClientMessage { T = "clock", Hz = hz });
        bench.Run(Asleep);
        bench.Host.Disconnect(client);
        int rounds = 0;
        for (double passed = 0; passed < 1000; rounds++)
        {
            double wait = Math.Max(0.1, bench.Host.Tick() * 1000);
            bench.Clock.Pass(wait);
            passed += wait;
        }
        Assert.InRange(rounds, 4, 150);
        Assert.InRange(bench.Computer.Cpu.Cycles, 4_800_000, 5_300_000);
    }

    [Fact]
    public void AKeyShowsItsEffectBeforeTheNextRegularFrame()
    {
        using HostBench bench = new HostBench();
        ClientSession client = bench.Connect(20, ["screen"]);
        bench.Run(Busy);
        bench.Pass(200);
        while (client.TakeFrame() is not null)
        {
            bench.Host.Tick();
        }
        bench.Pass(1, 1);
        bench.Send(client, new ClientMessage { T = "key", Code = 65, Char = 'a', Down = true });
        bench.Host.Post(() => bench.Computer.Memory.WriteTryte(TernarySim.Machine.MemorySystem.VramCentre, 'a'));
        double start = bench.Clock.Milliseconds;
        while (client.TakeFrame() is null)
        {
            bench.Pass(1, 1);
        }
        Assert.InRange(bench.Clock.Milliseconds - start, 0, 20);
    }

    /// <summary>A browser that is closed while a key is down never says that it came up again. A game would run on for ever.</summary>
    [Fact]
    public void ABrowserThatGoesLetsItsKeysGo()
    {
        using HostBench bench = new HostBench();
        ClientSession client = bench.Connect("cpu");
        bench.Run(Busy);
        bench.Send(client, new ClientMessage { T = "key", Code = 37, Down = true });
        bench.Send(client, new ClientMessage { T = "key", Code = 38, Down = true });
        bench.Send(client, new ClientMessage { T = "key", Code = 38, Down = false });
        bench.Pass(20);
        int before = bench.Computer.Keyboard.Count;
        bench.Host.Disconnect(client);
        bench.Pass(20);
        Assert.Equal((3, 4), (before, bench.Computer.Keyboard.Count));
        for (int i = 0; i < 3; i++)
        {
            bench.Computer.Keyboard.Read(0);
        }
        Assert.Equal((6561 + 37) * 19683, bench.Computer.Keyboard.Read(0));
    }

    /// <summary>Keys must not push the frame rate over the promised 60 per second.</summary>
    [Fact]
    public void ManyKeysDoNotMakeManyFrames()
    {
        using HostBench bench = new HostBench();
        ClientSession client = bench.Connect(30, ["cpu"]);
        bench.Run(Busy);
        int frames = 0;
        for (int i = 0; i < 1000; i++)
        {
            bench.Send(client, new ClientMessage { T = "key", Code = 65, Char = 'a', Down = true });
            bench.Pass(1, 1);
            frames += client.TakeFrame() is null ? 0 : 1;
        }
        Assert.InRange(frames, 28, 62);
    }

    [Fact]
    public void AMalformedWishHurtsNobodyElse()
    {
        using HostBench bench = new HostBench();
        ClientSession good = bench.Connect("cpu");
        ClientSession bad = bench.Connect("cpu");
        bench.Run(Busy);
        bench.Send(bad, new ClientMessage { T = "memory", Windows = [null!, new MemoryWindow(1, 0, 5)] });
        bench.Send(bad, new ClientMessage { T = "watch", Items = [null!, new WatchItem(1, "", "nets")] });
        bench.Pass(100);
        good.TakeFrame();
        bad.TakeFrame();
        bench.Pass(100);
        Assert.NotNull(good.TakeFrame());
        Assert.NotNull(bad.TakeFrame());
    }

    /// <summary>Counters and registers of one frame belong to the same cycle, also when several browsers ask at different times.</summary>
    [Fact]
    public void AFrameShowsOneMoment()
    {
        using HostBench bench = new HostBench();
        ClientSession[] clients = [bench.Connect(30, ["stats", "status"]), bench.Connect(47, ["stats", "cpu"]), bench.Connect(11, ["stats"])];
        bench.Run(Busy);
        int seen = 0;
        for (int i = 0; i < 1500; i++)
        {
            bench.Pass(1, 1);
            foreach (ClientSession client in clients)
            {
                if (client.TakeFrame() is byte[] bytes)
                {
                    Frame frame = Frame.Parse(bytes);
                    if (HostBench.Json(frame, Block.Stats) is JsonElement stats)
                    {
                        seen++;
                        Assert.Equal(frame.Cycle, stats.GetProperty("total").GetProperty("cycles").GetDouble());
                    }
                }
            }
        }
        Assert.InRange(seen, 15, 30);
    }

    /// <summary>A browser that reads slowly gets fewer frames, but not fewer kinds of blocks.</summary>
    [Fact]
    public void ASlowReaderSeesTheStatisticsToo()
    {
        using HostBench bench = new HostBench();
        ClientSession fast = bench.Connect("stats");
        ClientSession slow = bench.Connect("stats", "cpu");
        bench.Run(Busy);
        int often = 0;
        int seen = 0;
        for (int i = 1; i <= 4000; i++)
        {
            bench.Pass(1, 1);
            often += fast.TakeFrame() is byte[] quick && Frame.Parse(quick).Find(Block.Stats) is not null ? 1 : 0;
            if (i % 370 == 0 && slow.TakeFrame() is byte[] frame && Frame.Parse(frame).Find(Block.Stats) is not null)
            {
                seen++;
            }
        }
        Assert.InRange(seen, 8, 11);
        Assert.InRange(often, 17, 22);
    }

    [Fact]
    public void LateBrowsersHearAboutAProblemToo()
    {
        using HostBench bench = new HostBench();
        List<string> notices = new List<string>();
        bench.Host.Announce("warning", "Some programs could not be built");
        bench.Host.Tick();
        ClientSession late = bench.Connect("status");
        bench.Host.Tick();
        Assert.Contains(late.TakeEvents(), (string e) => e.Contains("could not be built") && e.Contains("notice"));
    }

    [Fact]
    public void FilesOfTheSharedFolderAreClosedWithTheMachine()
    {
        int closed = 0;
        using HostBench bench = new HostBench(false, () => closed++);
        ClientSession client = bench.Connect("status");
        bench.Run(Busy);
        int before = closed;
        bench.Send(client, new ClientMessage { T = "reset" });
        bench.Host.Tick();
        Assert.Equal(before + 1, closed);
        bench.Send(client, new ClientMessage { T = "power", On = false });
        bench.Host.Tick();
        Assert.Equal(before + 2, closed);
    }

    [Fact]
    public void BreakpointsOutsideOfTheMachineAreMistakes()
    {
        using HostBench bench = new HostBench();
        BreakpointDto[] list = bench.Host.SetBreakpoints([
            new BreakpointDto { Kind = "code", Address = 999_999_999 },
            new BreakpointDto { Kind = "code", Address = 700 },
        ]);
        Assert.NotNull(list[0].Error);
        Assert.Null(list[1].Error);
    }

    [Fact]
    public void ANewAdderKeepsTheMeasuredSpeed()
    {
        using HostBench bench = new HostBench(true);
        bench.Clock.Drift = 20;
        ClientSession client = bench.Connect("status");
        bench.Run(Asleep);
        Assert.NotEqual(0, bench.Host.DescribeDesign().GateHz);
        string hash = bench.Host.Circuits.Catalog.Hash;
        bench.Send(client, new ClientMessage { T = "features", Features = new Features { FastAdder = true } });
        for (int i = 0; i < 3000 && bench.Host.Circuits.Catalog.Hash == hash; i++)
        {
            Thread.Sleep(10);
            bench.Pass(5);
        }
        Assert.NotEqual(hash, bench.Host.Circuits.Catalog.Hash);
        Assert.NotEqual(0, bench.Host.DescribeDesign().GateHz);
        Assert.NotEqual(0, bench.Host.DescribeDesign().TransistorHz);
    }

    /// <summary>Heat marks are about now. A new loop must show up although older code ran a thousand times more often.</summary>
    [Fact]
    public void HeatIsAboutTheLastMoments()
    {
        using HostBench bench = new HostBench();
        ClientSession client = bench.Connect("trace");
        string old = "_start:\nold:\n" + string.Concat(Enumerable.Repeat("    ADD A, 1\n", 1500)) + "    JMP old\n";
        int fresh = HostBench.Start + HostBench.Assemble(old).Length;
        bench.Run(old + "fresh:\n    JMP fresh\n");
        bench.Pass(1000);
        client.TakeFrame();
        bench.Host.Post(() => bench.Computer.Cpu.Pc = fresh);
        for (int i = 0; i < 100; i++)
        {
            bench.Pass(5);
            if (client.TakeFrame() is byte[] frame && HostBench.Json(Frame.Parse(frame), Block.Trace) is JsonElement trace
                && trace.GetProperty("heat").EnumerateArray().Any((JsonElement h) => h.GetProperty("address").GetInt32() == fresh))
            {
                return;
            }
        }
        Assert.Fail("The new code never became warm.");
    }

    /// <summary>
    /// The list of code may begin anywhere, also in the middle of an instruction. Trying every way back one after the other
    /// held the machine up for most of a second.
    /// </summary>
    [Fact]
    public void TheWayBackFromTheMiddleOfAnInstructionIsFoundQuickly()
    {
        using HostBench bench = new HostBench();
        bench.Run("_start:\n" + string.Concat(Enumerable.Range(0, 4000).Select((int i) => i % 7 == 0 ? "    ADD A, 1\n" : $"    MOV A, {100_000 + i}\n")));
        int inside = HostBench.Start + 9000;
        CodeLine first = bench.Host.Debug.Disassembly(inside, 0, 1)[0];
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int address = inside; address < inside + 6; address++)
        {
            CodeLine[] lines = bench.Host.Debug.Disassembly(address, 2000, 1);
            Assert.Equal(address, lines[^1].Address);
            for (int i = 1; i < lines.Length; i++)
            {
                Assert.Equal(lines[i - 1].Address + lines[i - 1].Trytes.Length, lines[i].Address);
            }
        }
        Assert.InRange(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds, 0, 500);
        Assert.Equal(inside, first.Address);
    }
}
