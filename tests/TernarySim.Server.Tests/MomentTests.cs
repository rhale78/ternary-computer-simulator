using System.Text.Json;
using System.Text.RegularExpressions;
using TernarySim.Circuits;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>
/// The levels of the depth rail, the pipeline and the circuits tell one story: whatever clock cycle is on show, the words belong to the numbers on the wires.
/// </summary>
public sealed class MomentTests
{
    private const string Program = """
        _start:
            MOV  SP, 5000
            MOV  X, 3000
            MOV  A, 7
        top:
            ADD  B, A
            ADD  C, B, 12
            ST   [X+3], C
            LD   D, [X+3]
            SUB  D, B
            PUSH D
            MUL  E, B, 7
            POP  Y
            CALL sub
            ST   [4000], E
            LD   C, [4000]
            CMP  C, B
            JGT  skip
            SBB  B, B, 4
        skip:
            OUT  100, B
            IN   Y, 28
            SHL  D, 2
            STT  [X]+, D
            ADD  FP, 1
            CMP  FP, 20
            JLT  top
            MOV  FP, 0
            MOV  X, 3000
            JMP  top
        sub:
            NEG  C, C
            RET
        """;

    /// <summary>A browser that shows status, registers and pipeline of a machine that stands still.</summary>
    private sealed class Viewer : IDisposable
    {
        private readonly ClientSession _client;

        public Viewer(string program, string mode, params string[] blocks)
        {
            Bench = new HostBench(true);
            _client = Bench.Connect(["status", "cpu", "pipeline", .. blocks]);
            Bench.Clock.Drift = 20;
            // Slow until the pause: time passes with every look at the clock, and the server looks often while it measures the circuits.
            Order("clock", hz: 1);
            Bench.Run(program);
            Order("pause");
            Order("clock", hz: 100_000);
            Send(new ClientMessage { T = "engine", Mode = mode });
        }

        public HostBench Bench { get; }

        public JsonElement Status { get; private set; }

        public JsonElement Cpu { get; private set; }

        public JsonElement Pipeline { get; private set; }

        public JsonElement Where => Status.GetProperty("where");

        public int Pc => Cpu.GetProperty("pc").GetInt32();

        public long Cycles => Status.GetProperty("cycles").GetInt64();

        public long Instructions => Status.GetProperty("instructions").GetInt64();

        public JsonElement Stage(int index) => Pipeline.GetProperty("stages")[index];

        public bool Valid(int index) => Stage(index).GetProperty("valid").GetBoolean();

        public string Text(string property) => Where.GetProperty(property).GetString() ?? "";

        public int Net(string path, string port)
        {
            ICircuitSimulator simulator = Bench.Circuit!.Simulator;
            return simulator.Read(simulator.Design.Find(path).PortNets(port).ToArray());
        }

        public void Order(string type, string? unit = null, int count = 1, double hz = 0)
        {
            Send(new ClientMessage { T = type, Unit = unit, Count = count, Hz = hz });
        }

        public void Send(ClientMessage message, int turns = 10)
        {
            Bench.Send(_client, message);
            for (int i = 0; i < turns; i++)
            {
                Bench.Clock.Pass(10);
                Bench.Host.Tick();
                Look();
            }
        }

        public bool Look()
        {
            if (_client.TakeFrame() is not byte[] bytes)
            {
                return false;
            }
            Frame frame = Frame.Parse(bytes);
            Status = HostBench.Json(frame, Block.Status) ?? Status;
            Cpu = HostBench.Json(frame, Block.Cpu) ?? Cpu;
            Pipeline = HostBench.Json(frame, Block.Pipeline) ?? Pipeline;
            return true;
        }

        public void Dispose()
        {
            Bench.Dispose();
        }
    }

    [Theory]
    [InlineData("auto", 150)]
    [InlineData("gates", 150)]
    [InlineData("transistors", 60)]
    public void AfterAStepEveryLevelShowsTheInstructionThatComesNext(string mode, int steps)
    {
        using Viewer view = new Viewer(Program, mode);
        int sums = 0;
        for (int i = 0; i < steps; i++)
        {
            long before = view.Instructions;
            view.Order("step", "instruction");
            string at = $"step {i}, {view.Text("text")}, {view.Text("unitText")}: ";
            Assert.Equal(before + 1, view.Instructions);
            Assert.Equal(view.Pc, view.Where.GetProperty("address").GetInt32());
            Assert.Equal("execute", view.Text("stage"));
            Assert.True(view.Valid(2) && view.Stage(2).GetProperty("address").GetInt32() == view.Pc, at + view.Stage(2));
            Assert.Equal(view.Text("text"), view.Stage(2).GetProperty("text").GetString());
            Assert.False(view.Valid(1) || view.Valid(3) || view.Valid(4), at + "not alone");
            // Without a word about it, a student would ask what Fetch is waiting for.
            Assert.Matches("^(held back|waits for memory)", view.Stage(0).GetProperty("note").GetString());
            if (view.Text("unit") == "u1/core/execute/alu/adder")
            {
                MatchCollection numbers = Regex.Matches(view.Text("unitText"), @"-?\d+");
                Assert.True(int.Parse(numbers[0].Value) == view.Net(view.Text("unit"), "A"), at + view.Net(view.Text("unit"), "A"));
                if (view.Text("unitText").Contains('='))
                {
                    Assert.True(int.Parse(numbers[^1].Value) == view.Net(view.Text("unit"), "S"), at + view.Net(view.Text("unit"), "S"));
                    sums++;
                }
            }
        }
        Assert.True(sums > steps / 4, $"{sums} sums");
    }

    /// <summary>Clock steps show several instructions at once. The words then follow the one in Execute, and the bus line says what is on the pins.</summary>
    [Theory]
    [InlineData("gates")]
    [InlineData("auto")]
    public void InEveryClockCycleTheWordsBelongToTheWires(string mode)
    {
        using Viewer view = new Viewer(Program, mode);
        HashSet<string> stages = new HashSet<string>();
        HashSet<string> uses = new HashSet<string>();
        for (int i = 0; i < 500; i++)
        {
            view.Order("step", "cycle");
            string stage = view.Text("stage");
            string at = $"cycle {i}, {stage}, {view.Text("text")}, {view.Text("unitText")}, {view.Text("busText")}: ";
            stages.Add(stage);
            int address = view.Where.GetProperty("address").GetInt32();
            int index = Array.IndexOf(["fetch", "decode", "execute", "memory", "writeback"], stage);
            Assert.True(index >= 0, at);
            Assert.True(address == view.Stage(index).GetProperty("address").GetInt32() && (index == 0 || view.Valid(index)), at + view.Stage(index));
            Assert.True(index == 2 || !view.Valid(2), at + "Execute is busy with something else");
            if (view.Text("unitText").StartsWith("sets the control lines for "))
            {
                // By the name in the listing: JGT and JMP are one operation for the decoder, but not for the reader.
                Assert.EndsWith($" {view.Text("text").Split(' ')[0]}", view.Text("unitText"));
            }

            int direction = view.Net("u1/bus", "RW");
            Assert.True(direction == 0 == (view.Text("busText").Length == 0), at + direction);
            if (direction != 0)
            {
                Assert.Matches($@"\b(at|port) {view.Net("u1/bus", "A")}\b".Replace("port -", "port "), view.Text("busText"));
                Assert.Contains(direction < 0 ? "write" : "read", view.Text("busText"));
                uses.Add(view.Text("busText").Split(' ')[0] + (view.Net("u1/bus", "SPACE") > 0 ? "" : " port"));
                if (direction < 0)
                {
                    Assert.Contains($" {view.Net("u1/core/memory", "ACCESS") * 0 + view.Net("u1/core/executeMemory", "STORE")} ", view.Text("busText"));
                }
            }
            if (view.Text("unit") == "u1/core/execute/alu/adder" && view.Text("unitText").Contains('='))
            {
                MatchCollection numbers = Regex.Matches(view.Text("unitText"), @"-?\d+");
                Assert.True(int.Parse(numbers[^1].Value) == view.Net(view.Text("unit"), "S"), at + view.Net(view.Text("unit"), "S"));
            }
        }
        Assert.Superset(new HashSet<string> { "fetch", "execute", "memory" }, stages);
        Assert.Superset(new HashSet<string> { "reads", "writes", "reads port", "writes port" }, uses);
    }

    /// <summary>"Follow this instruction": it goes back to where nothing of it has happened yet, and then clock steps show its whole way.</summary>
    [Fact]
    public void AnInstructionCanBeFollowedFromItsFetch()
    {
        using Viewer view = new Viewer(Program, "auto");
        HashSet<string> ways = new HashSet<string>();
        for (int i = 0; i < 30; i++)
        {
            view.Order("step", "instruction");
            int address = view.Pc;
            string text = view.Text("text");
            long instructions = view.Instructions;
            long cycles = view.Cycles;
            view.Order("step", "fetch");
            Assert.Equal("fetch", view.Text("stage"));
            Assert.Equal((address, text, instructions), (view.Pc, view.Text("text"), view.Instructions));
            Assert.True(view.Cycles < cycles, $"{view.Cycles} is not before {cycles}");
            Assert.False(view.Valid(1) || view.Valid(2) || view.Valid(3) || view.Valid(4));
            Assert.False(view.Status.GetProperty("running").GetBoolean());
            string way = "";
            for (int cycle = 0; cycle < 60 && view.Instructions == instructions; cycle++)
            {
                int place = Enumerable.Range(0, 5).Last((int s) => s == 0 || (view.Valid(s) && view.Stage(s).GetProperty("address").GetInt32() == address));
                way += way.EndsWith("FDEMW"[place]) ? "" : "FDEMW"[place];
                // Younger ones come in behind it, but the words stay with the one that is followed.
                string stage = new[] { "fetch", "decode", "execute", "memory", "writeback" }[place];
                Assert.Equal((address, text, stage), (view.Where.GetProperty("address").GetInt32(), view.Text("text"), view.Text("stage")));
                view.Order("step", "cycle");
            }
            Assert.NotEqual(address, view.Where.GetProperty("address").GetInt32());
            ways.Add(way);
            Assert.True(way is "FDEMW" or "FDE", $"{text} went {way}");
        }
        Assert.Contains("FDEMW", ways);
    }

    /// <summary>Another view may be opened while somebody goes cycle by cycle. The circuits must stay where they are.</summary>
    [Fact]
    public void OpeningAViewDoesNotMoveTheClock()
    {
        using Viewer view = new Viewer(Program, "auto");
        view.Order("step", "fetch");
        long cycles = view.Cycles;
        view.Send(new ClientMessage { T = "subscribe", Blocks = ["status", "cpu", "pipeline", "caches"], Fps = 30 });
        Assert.Equal(cycles, view.Cycles);
        Assert.Equal("fetch", view.Text("stage"));
    }

    /// <summary>The fast engine keeps notes of what it changed. Looking at circuits must not make them worthless.</summary>
    [Fact]
    public void StepsBackWorkWhileTheCircuitsAreOnShow()
    {
        using Viewer view = new Viewer(Program, "auto");
        view.Send(new ClientMessage { T = "record", On = true });
        view.Order("run");
        view.Order("pause");
        long stopped = view.Instructions;
        Assert.True(stopped > 50);
        for (int back = 1; back <= 20; back++)
        {
            view.Order("step", "back");
            Assert.Equal(stopped - back, view.Instructions);
            Assert.Equal("execute", view.Text("stage"));
            Assert.Equal(view.Pc, view.Stage(2).GetProperty("address").GetInt32());
        }
    }

    [Theory]
    [InlineData("auto")]
    [InlineData("gates")]
    public void RunningOnStopsAtTheNextBreakpointAndNotAtTheOneOnShow(string mode)
    {
        using Viewer view = new Viewer("_start:\n    MOV A, 0\ntop:\n    ADD A, 1\n    ADD B, 1\n    ADD C, 1\n    JMP top\n", mode);
        int first = HostBench.Start + 2;
        view.Bench.Host.SetBreakpoints([new BreakpointDto { Kind = "code", Address = first }, new BreakpointDto { Kind = "code", Address = first + 2 }]);
        for (int i = 0; i < 12; i++)
        {
            view.Order("run");
            Assert.False(view.Status.GetProperty("running").GetBoolean());
            Assert.Equal(first + (i % 2 == 0 ? 0 : 2), view.Pc);
            Assert.Equal(view.Pc, view.Stage(2).GetProperty("address").GetInt32());
        }
    }

    /// <summary>A step out of a function that never returns goes on until the user presses Run. From then on the clock counts again.</summary>
    [Fact]
    public void RunEndsAStepThatNeverArrives()
    {
        using Viewer view = new Viewer("_start:\n    MOV SP, 5000\n    CALL sub\n    HLT\nsub:\n    ADD A, 1\n    JMP sub\n", "fast");
        view.Order("step", "instruction", 3);
        view.Order("step", "out");
        Assert.True(view.Status.GetProperty("running").GetBoolean());
        view.Order("run");
        long before = view.Cycles;
        view.Send(new ClientMessage { T = "mouse" }, 100);
        Assert.InRange(view.Cycles - before, 50_000, 150_000);
    }

    /// <summary>A browser that was busy for a while gets its next picture at once, not after as long again.</summary>
    [Fact]
    public void ASlowBrowserIsNotMadeToWait()
    {
        using Viewer view = new Viewer(Program, "fast");
        view.Order("run");
        view.Bench.Pass(2000);
        Assert.True(view.Look());
        int waited = 0;
        do
        {
            view.Bench.Pass(5);
            waited += 5;
        }
        while (!view.Look() && waited < 3000);
        Assert.InRange(waited, 0, 70);
    }

    /// <summary>Behind the data cache the pins carry three trytes when one is wanted. The words speak of what the instruction gets.</summary>
    [Fact]
    public void ATryteIsCalledATryteAlsoWhenTheCacheFetchesThree()
    {
        using Viewer view = new Viewer("""
            _start:
                MOV  X, 3000
                MOV  A, 5
                STT  [X], A
                STT  [X+1], A
            top:
                ADD  X, 54
                LDT  B, [X+1]
                JMP  top
            """, "gates");
        int triple = 0;
        for (int i = 0; i < 300; i++)
        {
            view.Order("step", "cycle");
            string bus = view.Text("busText");
            if (bus.StartsWith("read") && !bus.Contains("code"))
            {
                Assert.StartsWith("reads tryte ", bus);
                triple += view.Net("u1/bus", "SIZE") > 0 ? 1 : 0;
            }
        }
        Assert.True(triple > 3, $"{triple} reads for the cache");
    }

    /// <summary>A sleeping CPU does nothing to the instruction behind HLT, and the interrupt that wakes it is seen in Execute.</summary>
    [Theory]
    [InlineData("gates")]
    [InlineData("fast")]
    public void TheWordsSayThatTheCpuSleepsAndWhatWakesIt(string mode)
    {
        using Viewer view = new Viewer("""
            _start:
                MOV  SP, 5000
                MOV  A, 2187
                MTS  IVEC, A
                MOV  A, 1
                OUT  10, A
                MOV  A, 100
                OUT  19, A
                MOV  A, 1
                OUT  20, A
                EI
            sleep:
                HLT
                MOV  B, 5
                JMP  sleep
                .org 2097
                MOV  A, 1
                OUT  9, A
                RETI
            """, mode);
        int asleep = 0;
        int woken = 0;
        for (int i = 0; i < 700; i++)
        {
            view.Order("step", mode == "fast" ? "instruction" : "cycle");
            bool halted = view.Status.GetProperty("halted").GetBoolean();
            string text = view.Text("unitText");
            if (halted && mode == "fast")
            {
                Assert.Equal("waiting for an interrupt", text);
                asleep++;
                woken++;
            }
            else if (halted)
            {
                bool interrupt = view.Net("u1/core/execute", "IRQ") > 0;
                Assert.Equal(interrupt ? "an interrupt takes the place of this instruction" : "waiting for an interrupt", text);
                asleep += interrupt ? 0 : 1;
                woken += interrupt ? 1 : 0;
            }
        }
        Assert.True(asleep > 5 && woken > 2, $"{asleep} asleep, {woken} woken");
    }

    /// <summary>The multiplier starts only when its operands are final, and a division by zero ends before it has begun.</summary>
    [Fact]
    public void OnlyAMultiplierThatWorksIsSaidToWork()
    {
        using Viewer view = new Viewer("""
            _start:
                MOV  SP, 5000
                MOV  A, 2187
                MTS  IVEC, A
                MOV  X, 3000
                MOV  E, 11
            top:
                ADD  X, 54
                LD   B, [X]
                MUL  C, E, 7
                DIV  C, E, 3
                MOV  D, 0
                DIV  C, D
                JMP  top
                .org 2169
                MOV  Y, top
                MTS  EPC, Y
                RETI
            """, "gates");
        int works = 0;
        int waits = 0;
        int zero = 0;
        for (int i = 0; i < 700; i++)
        {
            view.Order("step", "cycle");
            string text = view.Text("unitText");
            if (view.Text("stage") != "execute" || !Regex.IsMatch(view.Text("text"), "^(MUL|DIV) "))
            {
                continue;
            }
            bool started = view.Net("u1/core/execute/muldiv", "START") > 0;
            // The circuit finds the zero in the second cycle. The words know it at once.
            bool divides = !text.Contains(" / 0:");
            bool busy = view.Net("u1/core/execute", "BUSY") > 0;
            Assert.True(text.EndsWith("one trit per clock cycle") == (started && divides && busy), $"{view.Text("text")}: {text}, started {started}, divides {divides}, busy {busy}");
            works += started && divides && busy ? 1 : 0;
            waits += started ? 0 : 1;
            zero += divides ? 0 : 1;
        }
        Assert.True(works > 20 && waits > 2 && zero > 2, $"{works} working, {waits} waiting, {zero} by zero");
    }

    /// <summary>The number of an INT has four trits. A hand-made code word may carry more, and the CPU leaves them out.</summary>
    [Fact]
    public void TheHandlerOfAnIntIsWhereTheCpuGoes()
    {
        using Viewer view = new Viewer("_start:\n    MOV SP, 5000\n    MOV A, 2000\n    MTS IVEC, A\n    INT 5\n    HLT\n", "fast");
        int address = HostBench.Start + 5;
        Assert.Equal(5, view.Bench.Computer.Memory.ReadTryte(address + 1));
        view.Bench.Computer.Memory.WriteBlock(address + 1, [(short)(5 + 81)]);
        view.Order("step", "instruction", 3);
        Assert.Equal(address, view.Pc);
        string text = view.Text("unitText");
        view.Order("step", "instruction");
        Assert.EndsWith($" = {view.Pc}", text);
    }

    /// <summary>Goes on as an ordinary program with an empty guard, and stores.</summary>
    private const string Protected = """
        _start:
            MOV  SP, 5000
            MOV  A, 7290
            MTS  IVEC, A
            MFS  A, CFG
            ADD  A, 243
            MTS  CFG, A
            MOV  X, 3000
            MOV  A, 27
            MTS  FLAGS, A
            ST   [X], A
            ADD  B, B, 1
            JMP  _start
        """;

    [Fact]
    public void ARefusedAccessIsCalledThat()
    {
        using Viewer view = new Viewer("_start: JMP _start\n", "fast");
        view.Bench.Run(Protected);
        view.Order("pause");
        view.Send(new ClientMessage { T = "engine", Mode = "gates" });
        List<string> texts = [];
        for (int i = 0; i < 400 && !texts.Exists((string t) => t.Contains("refuses")); i++)
        {
            view.Order("step", "cycle");
            texts.Add($"{view.Text("stage")}: {view.Text("unitText")}");
        }
        Assert.Contains("memory: the page guard refuses it, because it does not know the page: trap -4", texts);
    }

    /// <summary>The kernel switches the guard on by itself, so the switch in the panel has to follow the register, and the other switches must not touch it.</summary>
    [Fact]
    public void TheSwitchOfTheGuardFollowsTheProcessor()
    {
        using HostBench bench = new HostBench();
        ClientSession client = bench.Connect("status", "cpu");
        bench.Computer.Cpu.Cfg = 121 + 243;
        bench.Computer.Cpu.Mode = 1;
        JsonElement status = default;
        JsonElement cpu = default;
        void Turn(Features? features)
        {
            if (features is not null)
            {
                bench.Send(client, new ClientMessage { T = "features", Features = features });
            }
            for (int i = 0; i < 10; i++)
            {
                bench.Clock.Pass(50);
                bench.Host.Tick();
                if (client.TakeFrame() is byte[] bytes)
                {
                    Frame frame = Frame.Parse(bytes);
                    status = HostBench.Json(frame, Block.Status) ?? status;
                    cpu = HostBench.Json(frame, Block.Cpu) ?? cpu;
                }
            }
        }

        Turn(null);
        Assert.True(status.GetProperty("features").GetProperty("guard").GetBoolean());
        Assert.Equal(1, cpu.GetProperty("mode").GetInt32());
        Turn(new Features { Dcache = false });
        Assert.Equal(1 + 3 + 9 + 27 + 243, bench.Computer.Cpu.Cfg);
        Turn(new Features { Guard = false });
        Assert.Equal(121, bench.Computer.Cpu.Cfg);
        Assert.False(status.GetProperty("features").GetProperty("guard").GetBoolean());
        Assert.Equal(121, bench.Computer.Switches);
        bench.Send(client, new ClientMessage { T = "setRegister", Name = "MODE", Value = -1 });
        bench.Host.Tick();
        Assert.Equal(-1, bench.Computer.Cpu.Mode);
    }
}
