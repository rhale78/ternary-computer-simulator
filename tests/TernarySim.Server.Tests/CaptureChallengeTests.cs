using System.Diagnostics;
using System.Text.Json;
using TernarySim.Circuits;
using TernarySim.Hardware;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Server.Web;
using Xunit.Abstractions;

namespace TernarySim.Server.Tests;

/// <summary>What the specification promises about captures, tried where it is most likely to break.</summary>
public sealed class CaptureChallengeTests(ITestOutputHelper output)
{
    /// <summary>Asleep nearly all the time. The handler has run often, so its code is in the cache.</summary>
    private const string Sleeper = """
        _start:
            MOV  SP, 30000
            MOV  A, 2187
            MTS  IVEC, A
            MOV  A, 1
            OUT  10, A
            MOV  A, 900000
            OUT  19, A
            MOV  A, 1
            OUT  20, A
            EI
        loop:
            HLT
            JMP  loop
        .org 2097
            JMP  tick
        .org 2200
        tick:
            PUSH A
            MOV  A, -3
            ADD  A, 1
            ADD  A, 1
            ADD  A, 1
            ADD  A, 1
            OUT  9, A
            POP  A
            RETI
        """;

    private static HostBench Start(string program)
    {
        HostBench bench = new HostBench(true);
        bench.Clock.Drift = 20;
        bench.Run(program);
        bench.Clock.Drift = 0;
        bench.Pass(20);
        return bench;
    }

    private static CaptureDto Get(HostBench bench, CaptureRequest request, bool passing = true)
    {
        using CaptureService service = new CaptureService(bench.Host);
        Task<CaptureOutcome> task = service.Capture(request, default);
        Stopwatch watch = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            Assert.True(watch.Elapsed.TotalSeconds < 20, "The capture does not end.");
            bench.Clock.Pass(passing ? 5 : 0);
            bench.Host.Tick();
            Thread.Sleep(1);
        }
        CaptureOutcome outcome = task.GetAwaiter().GetResult();
        Assert.True(outcome.Capture is not null, outcome.Missed);
        return outcome.Capture;
    }

    private static CaptureSignal S(string path, string port)
    {
        return new CaptureSignal(path, port);
    }

    /// <summary>"The copy starts with that engine's caches and branch history", also when the way to the event was run again.</summary>
    [Theory]
    [InlineData("interrupt")]
    [InlineData("address")]
    [InlineData("cacheMiss")]
    public void CodeThatRunsOftenIsStillInTheCache(string kind)
    {
        using HostBench bench = Start(Sleeper);
        bench.Pass(1500);
        CaptureRequest request = new CaptureRequest
        {
            Signals = [S("u1/icache", "HIT"), S("u1/icache", "MISS")],
            Cycles = 81,
            Before = 9,
            Trigger = kind == "cacheMiss" ? new CaptureTrigger { Kind = "change", Path = "u1", Port = "RETIRE" } : new CaptureTrigger { Kind = kind, Address = "2200" },
        };
        CaptureDto capture = Get(bench, request);
        int misses = capture.Events.Count((CapturedEvent e) => e.Kind == "cacheMiss" && e.Text.Contains("instruction"));
        output.WriteLine($"{kind}: {misses} misses at {string.Join(" ", capture.Events.Select((CapturedEvent e) => $"{e.Cycle - capture.Event}:{e.Text}"))}; {string.Join(", ", capture.Retired.Where((int r) => r >= 0).Select((int r) => capture.Instructions[r].Text))}");
        Assert.Contains(capture.Retired, (int r) => r >= 0 && capture.Instructions[r].Address == 2200);
        Assert.Equal(0, misses);
    }

    /// <summary>One look per cycle is only enough for wires that really stand still between two rising clocks.</summary>
    [Fact]
    public void EveryWireThatMovesWithinACycleIsShownMoving()
    {
        Computer computer = CaptureTests.Create();
        new FastEngine(computer).Run(4000);
        GateEngine engine = new GateEngine(computer, new CpuOptions());
        engine.Load();
        while (engine.Phase != 2)
        {
            engine.StepPhase();
        }
        int[] nets = Enumerable.Range(0, engine.Design.NetCount).ToArray();
        byte[] first = new byte[nets.Length];
        byte[] now = new byte[nets.Length];
        HashSet<int> moving = [];
        for (int i = 0; i < 600; i++)
        {
            engine.Simulator.CopyLevels(nets, engine.Phase == 2 ? first : now);
            if (engine.Phase != 2)
            {
                moving.UnionWith(nets.Where((int n) => now[n] != first[n]));
            }
            engine.StepPhase();
        }
        List<string> names = [];
        Stack<InstanceNode> pending = new Stack<InstanceNode>([engine.Design.Root]);
        while (pending.TryPop(out InstanceNode? node))
        {
            foreach (PortDef port in node.Cell.Ports)
            {
                if (names.Count < 20 && node.PortNets(port.Name).ToArray().Any(moving.Contains))
                {
                    CaptureProbe probe = new CaptureProbe(engine.Design, [S(node.Path, port.Name)]);
                    CaptureCycle[] cycles = [probe.Read(engine, 1), probe.Read(engine, 2)];
                    if (probe.Describe(0, cycles).Changes.Length < 8)
                    {
                        names.Add($"{node.Path} {port.Name}");
                    }
                }
            }
            foreach (InstanceNode child in node.Children)
            {
                pending.Push(child);
            }
        }
        output.WriteLine($"{moving.Count} moving nets");
        Assert.Empty(names);
    }

    /// <summary>
    /// Counts in a sector of the disk: read it, add one, write it back. The way to the event is run more than once in the copy, and what
    /// an earlier run has written must not be there in the next one.
    /// </summary>
    private const string DiskCounter = """
        _start:
            MOV  SP, 30000
            MOV  C, 0
        loop:
            MOV  A, 1
            CALL transfer
            LD   B, [5000]
            ADD  B, 1
            ST   [5000], B
            MOV  A, 2
            CALL transfer
            ADD  C, 1
            JMP  mark
        transfer:                   ; 2026-12-26: the registers go on with a transfer, so all are written before each
            MOV  D, 1
            OUT  57, D
            OUT  55, D
            MOV  D, 5000
            OUT  56, D
            OUT  54, A
        busy:
            IN   A, 58
            CMP  A, 0
            JNE  busy
            RET
        .org 1500
        mark:
            MOV  D, 3000
        rest:
            DJNZ D, rest
            JMP  loop
        """;

    private static int Number(string trits)
    {
        return trits.Aggregate(0, (int sum, char t) => (3 * sum) + (t == '+' ? 1 : t == '-' ? -1 : 0));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhatTheCopyWritesOnItsDiskIsForgottenWhenItGoesBack(bool running)
    {
        using HostBench bench = Start(DiskCounter);
        ClientSession client = bench.Connect("status");
        for (int turn = 0; turn < 6; turn++)
        {
            bench.Send(client, new ClientMessage { T = running ? "run" : "pause" });
            bench.Host.Tick();
            CaptureDto capture = Get(bench, new CaptureRequest
            {
                Signals = [S("u1/core/registers/b", "Q"), S("u1/core/registers/c", "Q")],
                Cycles = 27,
                Before = 9,
                Trigger = new CaptureTrigger { Kind = "address", Address = "1500" },
            });
            int counted = Number(CaptureTests.At(capture.Signals[0], capture.Event * 4));
            int loops = Number(CaptureTests.At(capture.Signals[1], capture.Event * 4));
            output.WriteLine($"{loops} loops, {counted} on the disk");
            Assert.Equal(loops, counted);
            bench.Send(client, new ClientMessage { T = "run" });
            bench.Pass(7);
        }
    }

    /// <summary>With a slow clock the circuit holds the machine. The capture begins in the cycle that the circuit view shows.</summary>
    [Theory]
    [InlineData("auto")]
    [InlineData("gates")]
    [InlineData("transistors")]
    public void AtASlowClockNowIsTheCycleOnShow(string mode)
    {
        using HostBench bench = Start(CaptureTests.Program);
        ClientSession client = bench.Connect("status", "pipeline");
        bench.Send(client, new ClientMessage { T = "engine", Mode = mode });
        bench.Send(client, new ClientMessage { T = "clock", Hz = 1 });
        bench.Pass(5000);
        long stands = bench.Computer.Cpu.Cycles;
        CaptureDto capture = Get(bench, new CaptureRequest { Signals = [S("u1", "A")], Cycles = 27, Before = 9 }, false);
        Assert.Equal(stands, bench.Computer.Cpu.Cycles);
        Assert.Equal(stands, capture.FirstCycle + capture.Event);
        Assert.Contains("still to come", capture.Note);
    }

    /// <summary>The program waits for a key while somebody also looks at the pipeline, so the circuits have a turn in every frame.</summary>
    [Fact]
    public async Task AnEventAfterAKeyIsFoundWhileCircuitsAreOnShow()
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
        // A burst of the circuits ends when its time is over, so the clock must not stand still.
        bench.Clock.Drift = 20;
        ClientSession client = bench.Connect("status", "pipeline");
        for (int turn = 0; turn < 5; turn++)
        {
            CaptureOutcome outcome = await CaptureWithKey();
            // A capture waits for two real seconds. On a very busy computer they can be over before the key was pressed.
            for (int again = 0; outcome.Capture is null && again < 3; again++)
            {
                outcome = await CaptureWithKey();
            }
            Assert.True(outcome.Capture is not null, $"Turn {turn}: {outcome.Missed}");
        }

        async Task<CaptureOutcome> CaptureWithKey()
        {
            using CaptureService service = new CaptureService(bench.Host);
            Task<CaptureOutcome> task = service.Capture(
                new CaptureRequest { Signals = [S("u1", "A")], Cycles = 27, Before = 9, Trigger = new CaptureTrigger { Kind = "address", Address = "1500" } }, default);
            for (int i = 0; !task.IsCompleted; i++)
            {
                // Late enough that the capture is waiting.
                if (i == 15)
                {
                    bench.Send(client, new ClientMessage { T = "key", Code = 66, Char = 98, Down = true });
                }
                bench.Clock.Pass(5);
                bench.Host.Tick();
                client.TakeFrame();
                Thread.Sleep(1);
            }
            return await task;
        }
    }

    private static string PlaceOf(Design design, int net)
    {
        Stack<InstanceNode> pending = new Stack<InstanceNode>([design.Root]);
        List<string> found = [];
        while (pending.TryPop(out InstanceNode? node))
        {
            found.AddRange(node.Cell.Ports.Where((PortDef p) => node.PortNets(p.Name).Contains(net)).Select((PortDef p) => $"{node.Path} {p.Name}"));
            foreach (InstanceNode child in node.Children)
            {
                pending.Push(child);
            }
        }
        return string.Join(", ", found);
    }

    /// <summary>Every flip-flop, in any quarter of the cycle, with gates and with transistors.</summary>
    [Theory]
    [InlineData(CircuitLevel.Gates)]
    [InlineData(CircuitLevel.Transistors)]
    public void ACopyFromTheMiddleOfACycleGoesOnLikeTheOriginal(CircuitLevel level)
    {
        Computer real = CaptureTests.Create();
        GateEngine original = new GateEngine(real, new CpuOptions(), level);
        Computer other = CaptureTests.Create();
        GateEngine copy = new GateEngine(other, new CpuOptions());
        original.Load();
        // Numbers that no part has a name for belong to the simulator's own bookkeeping.
        HashSet<int> named = [];
        Stack<InstanceNode> pending = new Stack<InstanceNode>([original.Design.Root]);
        while (pending.TryPop(out InstanceNode? node))
        {
            named.UnionWith(node.Cell.Ports.SelectMany((PortDef p) => node.PortNets(p.Name).ToArray()));
            foreach (InstanceNode child in node.Children)
            {
                pending.Push(child);
            }
        }
        int[] nets = named.ToArray();
        byte[] expected = new byte[nets.Length];
        byte[] seen = new byte[nets.Length];
        Random random = new Random(11);
        for (int turn = 0; turn < 24; turn++)
        {
            for (int i = random.Next(1, 60); i > 0; i--)
            {
                original.StepPhase();
            }
            Snapshot.Copy(real, other);
            copy.CopyFrom(original);
            Assert.Equal(real.Cpu.Cycles, other.Cpu.Cycles);
            while (original.Phase != 0)
            {
                original.StepPhase();
            }
            while (other.Cpu.Cycles < real.Cpu.Cycles)
            {
                copy.StepCycle();
            }
            for (int i = 0; i < 12; i++)
            {
                original.Simulator.CopyLevels(nets, expected);
                copy.Simulator.CopyLevels(nets, seen);
                int wrong = Enumerable.Range(0, nets.Length).FirstOrDefault((int n) => expected[n] != seen[n], -1);
                Assert.True(wrong < 0, wrong < 0 ? "" : $"Turn {turn}, cycle {i}: {PlaceOf(original.Design, nets[wrong])}: {expected[wrong]}, copied {seen[wrong]}");
                original.StepCycle();
                copy.StepCycle();
            }
        }
    }

    /// <summary>The view offers its examples whatever switches the user has set.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryExampleFitsTheAdderThatIsBuiltIn(bool fast)
    {
        string folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "TernarySim.slnx")))
        {
            folder = Path.GetDirectoryName(folder)!;
        }
        using JsonDocument presets = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "web", "src", "scope", "presets.json")));
        Design design = Board.Elaborate(new CpuOptions(fast));
        foreach (JsonElement preset in presets.RootElement.EnumerateArray())
        {
            JsonElement shown = fast && preset.TryGetProperty("fastAdder", out JsonElement other) ? other : preset;
            List<CaptureSignal> signals = shown.GetProperty("signals").EnumerateArray()
                .Select((JsonElement s) => S(s.GetProperty("path").GetString()!, s.GetProperty("port").GetString()!)).ToList();
            if (shown.GetProperty("trigger").TryGetProperty("path", out JsonElement path))
            {
                signals.Add(S(path.GetString()!, shown.GetProperty("trigger").GetProperty("port").GetString()!));
            }
            Assert.NotNull(new CaptureProbe(design, signals));
        }
    }
}
