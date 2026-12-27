using System.Diagnostics;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Server.Web;
using Xunit.Abstractions;

namespace TernarySim.Server.Tests;

/// <summary>Captures from a machine host whose clock the test turns.</summary>
public sealed class CaptureServiceTests(ITestOutputHelper output)
{
    private const int Tick = 2200;

    private static HostBench Start(string program = CaptureTests.Program)
    {
        HostBench bench = new HostBench(true);
        // The host measures the speed of its circuits at the start, which never ends while the clock stands.
        bench.Clock.Drift = 20;
        bench.Run(program);
        bench.Clock.Drift = 0;
        bench.Pass(20);
        return bench;
    }

    /// <summary>Lets the machine run while the capture is under way.</summary>
    /// <param name="passing">False: no time passes, so that a machine that stands still has no reason at all to change.</param>
    private static CaptureOutcome Capture(HostBench bench, CaptureRequest request, Action<int>? each = null, bool passing = true)
    {
        using CaptureService service = new CaptureService(bench.Host);
        Task<CaptureOutcome> task = service.Capture(request, default);
        Stopwatch watch = Stopwatch.StartNew();
        for (int i = 0; !task.IsCompleted; i++)
        {
            Assert.True(watch.Elapsed.TotalSeconds < 20, "The capture does not end.");
            each?.Invoke(i);
            bench.Clock.Pass(passing ? 5 : 0);
            bench.Host.Tick();
            Thread.Sleep(1);
        }
        return task.GetAwaiter().GetResult();
    }

    private static CaptureDto Get(HostBench bench, CaptureRequest request, Action<int>? each = null, bool passing = true)
    {
        CaptureOutcome outcome = Capture(bench, request, each, passing);
        Assert.True(outcome.Capture is not null, outcome.Missed);
        return outcome.Capture;
    }

    private static CaptureRequest Request(CaptureTrigger trigger, int cycles = 100, int before = 20)
    {
        return new CaptureRequest { Signals = CaptureTests.Signals, Cycles = cycles, Before = before, Trigger = trigger };
    }

    private static string ValueAt(CaptureDto capture, int signal, int cycle)
    {
        return CaptureTests.At(capture.Signals[signal], 4 * cycle);
    }

    private static CapturedInstruction? InStage(CaptureDto capture, int stage, int cycle)
    {
        int index = capture.Stages[stage][cycle];
        return index < 0 ? null : capture.Instructions[index];
    }

    private static void CheckShape(CaptureDto capture, int cycles)
    {
        Assert.Equal(cycles, capture.Cycles);
        Assert.Equal(5, capture.Stages.Length);
        Assert.All(capture.Stages, (int[] s) => Assert.Equal(cycles, s.Length));
        Assert.Equal(cycles, capture.Retired.Length);
        Assert.All(capture.Retired, (int r) => Assert.InRange(r, -1, capture.Instructions.Length - 1));
        Assert.Contains(capture.Retired, (int r) => r >= 0);
        foreach (CapturedSignal signal in capture.Signals)
        {
            Assert.Equal(0, signal.Changes[0]);
            Assert.All(signal.Values, (string v) => Assert.Equal(signal.Width, v.Length));
            int last = -1;
            for (int i = 0; i < signal.Changes.Length; i += 2)
            {
                Assert.InRange(signal.Changes[i], last + 1, (4 * cycles) - 1);
                last = signal.Changes[i];
            }
        }
    }

    [Theory]
    [InlineData(true, "now")]
    [InlineData(true, "value")]
    [InlineData(true, "change")]
    [InlineData(true, "address")]
    [InlineData(true, "interrupt")]
    [InlineData(true, "wrongGuess")]
    [InlineData(true, "cacheMiss")]
    [InlineData(false, "now")]
    [InlineData(false, "value")]
    [InlineData(false, "change")]
    [InlineData(false, "address")]
    [InlineData(false, "interrupt")]
    [InlineData(false, "wrongGuess")]
    [InlineData(false, "cacheMiss")]
    public void EveryTriggerStartsAtItsEvent(bool running, string kind)
    {
        using HostBench bench = Start();
        ClientSession client = bench.Connect("status");
        if (!running)
        {
            bench.Send(client, new ClientMessage { T = "pause" });
            bench.Host.Tick();
        }
        CaptureTrigger trigger = new CaptureTrigger
        {
            Kind = kind,
            Path = "u1",
            Port = kind == "value" ? "READY" : "A",
            Value = 1,
            Address = Tick.ToString(),
        };
        byte[] before = Snapshot.Save(bench.Computer);
        CaptureDto capture = Get(bench, Request(trigger), null, running);
        CheckShape(capture, 100);
        Assert.Equal(!running, capture.Ahead);
        if (!running)
        {
            Assert.Equal(before, Snapshot.Save(bench.Computer));
        }
        if (kind == "now" && !running)
        {
            Assert.Equal(0, capture.Event);
            Assert.Equal(bench.Computer.Cpu.Cycles, capture.FirstCycle);
        }
        else if (running || kind is "address" or "interrupt")
        {
            Assert.Equal(20, capture.Event);
        }
        int at = capture.Event;
        Assert.NotEqual("", capture.EventText);
        output.WriteLine($"{capture.EventText} at {at} of {capture.FirstCycle}; {capture.Note}");
        switch (kind)
        {
            case "value":
                Assert.Equal("+", ValueAt(capture, 3, at));
                Assert.NotEqual("+", ValueAt(capture, 3, at - 1));
                break;
            case "change":
                Assert.NotEqual(ValueAt(capture, 1, at), ValueAt(capture, 1, at - 1));
                break;
            case "address":
                Assert.Equal(Tick, InStage(capture, 2, at)!.Address);
                Assert.StartsWith("PUSH A", InStage(capture, 2, at)!.Text);
                Assert.NotEqual(Tick, InStage(capture, 2, at - 1)?.Address);
                break;
            case "interrupt":
                Assert.Contains("timer", capture.EventText);
                Assert.Contains(capture.Retired.Skip(at), (int r) => r >= 0 && capture.Instructions[r].Address == Tick);
                break;
            case "wrongGuess" or "cacheMiss":
                Assert.Contains(capture.Events, (CapturedEvent e) => e.Kind == kind && e.Cycle == at);
                break;
        }
    }

    /// <summary>
    /// Now and then the interrupt comes a few cycles after the capture has begun, and there was no more than that to show before it.
    /// A machine that runs has another one soon, so that one is shown. 2026-12-26: a test of the presets had met such a moment.
    /// </summary>
    [Fact]
    public void AnInterruptThatComesTooSoonIsPassedOver()
    {
        using HostBench bench = Start();
        int[] events = Enumerable.Range(0, 60).Select((int _) => Get(bench, Request(new CaptureTrigger { Kind = "interrupt" }, 100, 81)).Event).ToArray();
        Assert.All(events, (int e) => Assert.Equal(81, e));
    }

    /// <summary>Two hosts get the same time. One of them is captured from all the while, and nobody can tell which.</summary>
    [Fact]
    public void ACapturedMachineEndsWhereTheOtherOneDoes()
    {
        using HostBench alone = Start();
        using HostBench watched = Start();
        // Both with the same random numbers and with empty caches.
        byte[] start = Snapshot.Save(alone.Computer);
        Snapshot.Restore(alone.Computer, start);
        Snapshot.Restore(watched.Computer, start);
        CaptureTrigger[] triggers =
        [
            new CaptureTrigger(), new CaptureTrigger { Kind = "address", Address = $"{Tick}" }, new CaptureTrigger { Kind = "interrupt" },
            new CaptureTrigger { Kind = "cacheMiss" },
        ];
        ClientSession one = alone.Connect("status");
        ClientSession two = watched.Connect("status");
        Random random = new Random(3);
        int found = 0;
        for (int turn = 0; turn < 40; turn++)
        {
            CaptureTrigger trigger = triggers[turn % 4];
            CaptureOutcome outcome = Capture(watched, Request(trigger, 60), (int i) =>
            {
                if (random.Next(20) == 0)
                {
                    ClientMessage key = new ClientMessage { T = "key", Code = random.Next(65, 91), Char = 97, Down = true };
                    alone.Send(one, key);
                    watched.Send(two, key);
                }
                alone.Clock.Pass(5);
                alone.Host.Tick();
            });
            found += outcome.Capture is null ? 0 : 1;
            Assert.Equal(alone.Computer.Cpu.Cycles, watched.Computer.Cpu.Cycles);
            Assert.Equal(alone.Computer.Cpu.Instructions, watched.Computer.Cpu.Instructions);
            Assert.Equal(Snapshot.Save(alone.Computer), Snapshot.Save(watched.Computer));
        }
        Assert.Equal(40, found);
    }

    /// <summary>The program waits for a key. The capture has to wait too, and then show the program with that key.</summary>
    [Fact]
    public void AnAddressThatOnlyAKeyLeadsToIsFound()
    {
        using HostBench bench = Start("""
            _start:
            wait:
                ADD  X, 1
                IN   A, 27
                CMP  A, 0
                JNE  got
                JMP  wait
            .org 1500
            got:
                ST   [5000], A
                JMP  wait
            """);
        ClientSession client = bench.Connect("status");
        CaptureDto capture = Get(bench, Request(new CaptureTrigger { Kind = "address", Address = "1500" }), (int i) =>
        {
            if (i == 25)
            {
                bench.Send(client, new ClientMessage { T = "key", Code = 66, Char = 98, Down = true });
            }
        });
        Assert.Equal(1500, InStage(capture, 2, capture.Event)!.Address);
        Assert.False(capture.Ahead);
        // What happened before the key came cannot be computed again, so there may be fewer cycles before the event.
        Assert.InRange(capture.Event, 5, 20);
    }

    [Fact]
    public void AFarAddressIsFoundWhileTheMachineStandsStill()
    {
        using HostBench bench = Start("""
            _start:
                MOV  A, 2000000
            wait:
                DJNZ A, wait
            done:
                ST   [5000], A
            stay:
                JMP  stay
            """);
        ClientSession client = bench.Connect("status");
        bench.Send(client, new ClientMessage { T = "pause" });
        bench.Host.Tick();
        long before = bench.Computer.Cpu.Cycles;
        // MOV has three trytes, DJNZ two.
        CaptureDto capture = Get(bench, Request(new CaptureTrigger { Kind = "address", Address = $"{HostBench.Start} + 5" }));
        Assert.Equal(HostBench.Start + 5, InStage(capture, 2, capture.Event)!.Address);
        Assert.InRange(capture.FirstCycle, before + 1_000_000, before + 20_000_000);
        Assert.True(capture.Ahead);
        Assert.Equal(before, bench.Computer.Cpu.Cycles);
    }

    [Fact]
    public void ABreakpointOfTheUserStillStopsTheMachine()
    {
        using HostBench bench = Start();
        bench.Host.SetBreakpoints([new BreakpointDto { Kind = "code", Address = Tick, Enabled = true }]);
        CaptureDto capture = Get(bench, Request(new CaptureTrigger { Kind = "address", Address = $"{Tick}" }));
        Assert.Equal(Tick, InStage(capture, 2, capture.Event)!.Address);
        Assert.Equal(Tick, bench.Computer.Cpu.Pc);
        long stands = bench.Computer.Cpu.Cycles;
        bench.Pass(50);
        Assert.Equal(stands, bench.Computer.Cpu.Cycles);
        Assert.Single(bench.Host.SetBreakpoints([new BreakpointDto { Kind = "code", Address = Tick, Enabled = true }]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnEventThatDoesNotComeIsReportedInTime(bool running)
    {
        using HostBench bench = Start();
        ClientSession client = bench.Connect("status");
        if (!running)
        {
            bench.Send(client, new ClientMessage { T = "pause" });
        }
        bench.Host.Tick();
        Stopwatch watch = Stopwatch.StartNew();
        CaptureOutcome outcome = Capture(bench, Request(new CaptureTrigger { Kind = "address", Address = "77" }));
        output.WriteLine($"{watch.ElapsedMilliseconds} ms: {outcome.Missed}");
        Assert.Null(outcome.Capture);
        Assert.Contains("did not come to 77 within 2 seconds", outcome.Missed);
        Assert.InRange(watch.ElapsedMilliseconds, 1900, 3500);
    }

    [Fact]
    public void ASleepingMachineSaysSo()
    {
        using HostBench bench = Start("_start:\n    EI\nloop:\n    HLT\n    JMP loop\n");
        ClientSession client = bench.Connect("status");
        bench.Send(client, new ClientMessage { T = "pause" });
        bench.Host.Tick();
        CaptureOutcome outcome = Capture(bench, Request(new CaptureTrigger { Kind = "change", Path = "u1", Port = "A" }));
        Assert.Contains("sleeps", outcome.Missed);
        Assert.NotNull(Capture(bench, Request(new CaptureTrigger())).Capture);
    }

    /// <summary>Like the computer at the prompt: asleep nearly all the time, and woken by the timer.</summary>
    [Theory]
    [InlineData(true, "interrupt")]
    [InlineData(false, "interrupt")]
    [InlineData(true, "address")]
    [InlineData(true, "change")]
    public void TheShortWorkOfASleepingMachineIsFound(bool running, string kind)
    {
        using HostBench bench = Start(CaptureTests.Program.Replace("MOV  A, 700", "MOV  A, 90000").Replace("loop:", "loop:\n    HLT\n    JMP loop\nunused:"));
        ClientSession client = bench.Connect("status");
        bench.Send(client, new ClientMessage { T = running ? "run" : "pause" });
        bench.Host.Tick();
        for (int i = 0; i < 5; i++)
        {
            CaptureDto capture = Get(bench, Request(new CaptureTrigger { Kind = kind, Address = $"{Tick}", Path = "u1", Port = "A" }));
            Assert.Equal(20, capture.Event);
            Assert.Contains(capture.Retired, (int r) => r >= 0 && capture.Instructions[r].Address == Tick);
            bench.Pass(35);
        }
    }

    /// <summary>Port 63 starts a request to the real computer. The copy must stop there instead of doing it a second time.</summary>
    [Fact]
    public void ARequestForAFileEndsTheCapture()
    {
        using HostBench bench = Start("""
            _start:
                MOV  A, 4000
                OUT  64, A
                MOV  A, 5
                ST   [4000], A
                MOV  A, 1
            loop:
                MOV  B, 100
            wait:
                DJNZ B, wait
                OUT  63, A
                JMP  loop
            """);
        CaptureDto capture = Get(bench, Request(new CaptureTrigger(), 729, 0));
        Assert.InRange(capture.Cycles, 1, 728);
        Assert.Contains("ends early", capture.Note);
    }

    [Theory]
    [InlineData(8, 0, "now", "9 to 729")]
    [InlineData(730, 0, "now", "9 to 729")]
    [InlineData(100, 82, "now", "81")]
    [InlineData(50, 50, "now", "fewer")]
    [InlineData(100, 0, "sometime", "sometime")]
    [InlineData(100, 0, "value", "needs a signal")]
    [InlineData(100, 0, "address", "needs an address")]
    public void WrongRequestsAreRefused(int cycles, int before, string kind, string says)
    {
        using HostBench bench = Start();
        ApiException error = Assert.Throws<ApiException>(() => Capture(bench, Request(new CaptureTrigger { Kind = kind }, cycles, before)));
        output.WriteLine(error.Message);
        Assert.Contains(says, error.Message);
    }

    [Fact]
    public void WrongValuesAreRefused()
    {
        using HostBench bench = Start();
        foreach (double value in new[] { 2, 0.5, double.NaN })
        {
            ApiException error = Assert.Throws<ApiException>(() => Capture(bench, Request(new CaptureTrigger { Kind = "value", Path = "u1", Port = "READY", Value = value })));
            Assert.Contains("-1 to 1", error.Message);
        }
    }

    [Fact]
    public void WithoutPowerOrCircuitsThereIsNothingToCapture()
    {
        using HostBench bench = Start();
        ClientSession client = bench.Connect("status");
        bench.Send(client, new ClientMessage { T = "power", On = false });
        Assert.Contains("switched off", Assert.Throws<ApiException>(() => Capture(bench, Request(new CaptureTrigger()))).Message);
        using HostBench plain = new HostBench();
        plain.Run(CaptureTests.Program);
        Assert.Contains("not available", Assert.Throws<ApiException>(() => Capture(plain, Request(new CaptureTrigger()))).Message);
    }

    /// <summary>The view repeats twice a second, and the machine thread must stay free.</summary>
    [Fact]
    public void ACaptureIsFastEnoughToRepeat()
    {
        using HostBench bench = Start();
        using CaptureService service = new CaptureService(bench.Host);
        double longest = 0;
        for (int i = 0; i < 6; i++)
        {
            Stopwatch watch = Stopwatch.StartNew();
            Task<CaptureOutcome> task = service.Capture(Request(new CaptureTrigger(), 729, 81), default);
            while (!task.IsCompleted)
            {
                // Without passing time, a tick does nothing but answer.
                Stopwatch tick = Stopwatch.StartNew();
                bench.Host.Tick();
                longest = Math.Max(longest, i == 0 ? 0 : tick.Elapsed.TotalMilliseconds);
            }
            output.WriteLine($"{watch.ElapsedMilliseconds} ms, longest tick {longest:0.0} ms");
        }
        Assert.InRange(longest, 0, 40);
    }
}
