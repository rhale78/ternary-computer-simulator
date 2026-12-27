using System.Text.Json;
using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Server.Debug;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>What the page says about one execution: every value comes from the machine, old ones too.</summary>
public sealed class InstructionCardTests : IDisposable
{
    private readonly HostBench _bench = new HostBench();

    public void Dispose()
    {
        _bench.Dispose();
    }

    private ClientSession Paused(string program, params string[] more)
    {
        ClientSession client = _bench.Connect(["status", "trace", .. more]);
        _bench.Send(client, new ClientMessage { T = "pause" });
        _bench.Run(program);
        _bench.Send(client, new ClientMessage { T = "pause" });
        _bench.Host.Tick();
        return client;
    }

    /// <summary>One instruction from the start with these registers.</summary>
    private ExecutedDto Execute(string program, Action<CpuState>? prepare = null)
    {
        ClientSession client = Paused(program);
        _bench.Host.Post(() =>
        {
            _bench.Computer.Memory.WriteBlock(HostBench.Start, HostBench.Assemble(program));
            CpuState cpu = _bench.Computer.Cpu;
            Array.Clear(cpu.Registers);
            cpu.Pc = HostBench.Start;
            cpu.Halted = false;
            prepare?.Invoke(cpu);
        });
        _bench.Send(client, new ClientMessage { T = "step", Unit = "instruction" });
        return Trace(client).GetProperty("last").Deserialize(WireJson.Default.ExecutedDto)!;
    }

    /// <summary>Lets time pass and returns the newest trace: a frame from before may still wait.</summary>
    private JsonElement Trace(ClientSession client)
    {
        JsonElement? last = null;
        for (int i = 0; i < 100; i++)
        {
            _bench.Pass(5);
            last = HostBench.Json(client.TakeFrame() is byte[] frame ? Frame.Parse(frame) : null, Block.Trace) ?? last;
        }
        return last ?? throw new TimeoutException("No trace arrived.");
    }

    private static string[] Lines(ExecutedDto executed)
    {
        return executed.Changes.Select((ChangeDto c) => $"{c.Name}: {c.Before?.ToString() ?? "?"} to {c.After}").ToArray();
    }

    [Fact]
    public void RegistersAndFlagsHaveTheirOldAndNewValues()
    {
        ExecutedDto e = Execute("ADD A, B", (CpuState cpu) =>
        {
            cpu.Registers[4] = 12;
            cpu.Registers[5] = 30;
            cpu.C = 0;
            cpu.S = -1;
        });
        Assert.Equal(["A: 12 to 42", "sign: -1 to 1", "carry: 0 to 0"], Lines(e));
        Assert.Equal("Adds B to A.", e.Instruction.Sentence);
        Assert.Equal(["A = 12", "B = 30"], e.Instruction.Reads.Select((ValueDto v) => $"{v.Name} = {v.Value}"));
        Assert.Null(e.Fault);
    }

    [Fact]
    public void WhatWasWrittenWithTheSameValueIsThereToo()
    {
        ExecutedDto e = Execute("MOV A, 0");
        Assert.Equal(["A: 0 to 0"], Lines(e));
    }

    [Fact]
    public void AMemoryWordHasItsOldValue_AndThePointerMoves()
    {
        ExecutedDto e = Execute("PUSH A", (CpuState cpu) =>
        {
            cpu.Registers[4] = 77;
            cpu.Registers[0] = 5002;
            _bench.Computer.Memory.WriteWord(5000, -4);
        });
        Assert.Equal(["word at 5000: -4 to 77", "SP: 5002 to 5000"], Lines(e));
        Assert.Equal("memory", e.Changes[0].Kind);
        Assert.Equal(5000, e.Changes[0].Address);
    }

    [Fact]
    public void AConditionalCallThatIsNotTakenWritesNothing()
    {
        ExecutedDto e = Execute("CALLLT Start\nStart: NOP", (CpuState cpu) => cpu.S = 1);
        Assert.Empty(e.Changes);
        Assert.Equal(["sign = 1", "SP = 0"], e.Instruction.Reads.Select((ValueDto v) => $"{v.Name} = {v.Value}"));
    }

    [Fact]
    public void AJumpShowsWhereItWent()
    {
        ExecutedDto e = Execute("JMP There\nNOP\nThere: NOP");
        Assert.Equal(["PC: 1000 to 1003"], Lines(e));
    }

    [Fact]
    public void APortHasNoOldValue_BecauseLookingWouldDisturbTheDevice()
    {
        ExecutedDto e = Execute("OUT 42, A", (CpuState cpu) => cpu.Registers[4] = 5);
        Assert.Equal(["port 42, video BORDER: ? to 5"], Lines(e));
        ExecutedDto read = Execute("IN A, 42", (CpuState _) => _bench.Computer.WritePort(42, 5));
        Assert.Equal(["port 42, video BORDER = 5"], read.Instruction.Reads.Select((ValueDto v) => $"{v.Name} = {v.Value}"));
    }

    [Fact]
    public void ARefusedInstructionShowsTheTrapInstead()
    {
        ExecutedDto e = Execute("DIV A, B", (CpuState cpu) =>
        {
            cpu.Registers[4] = 7;
            cpu.Ivec = 7290;
        });
        Assert.Contains("vector -2", e.Fault);
        Assert.Contains("PC: 1000 to 7272", Lines(e));
        Assert.DoesNotContain(e.Changes, (ChangeDto c) => c.Name == "A");
        Assert.Contains("EPC: 0 to 1000", Lines(e));
    }

    [Fact]
    public async Task OlderExecutionsCanBeAskedFor()
    {
        ClientSession client = Paused("MOV A, 5\nADD A, 1\nADD A, 1\nHLT");
        _bench.Host.Post(() => _bench.Computer.Cpu.Pc = HostBench.Start);
        _bench.Send(client, new ClientMessage { T = "step", Unit = "instruction", Count = 3 });
        JsonElement trace = Trace(client);
        long[] ids = trace.GetProperty("entries").EnumerateArray().Select((JsonElement x) => x.GetProperty("id").GetInt64()).ToArray();
        Assert.True(ids.Length >= 3);
        Task<ExecutedDto?> wanted = _bench.Host.Ask(() => _bench.Host.Executed(ids[^3]));
        _bench.Host.Tick();
        ExecutedDto first = (await wanted)!;
        Assert.Equal("Puts 5 into A.", first.Instruction.Sentence);
        Task<ExecutedDto?> gone = _bench.Host.Ask(() => _bench.Host.Executed(ids[^1] + 1000));
        _bench.Host.Tick();
        Assert.Null(await gone);
    }

    [Fact]
    public async Task TheNextInstructionIsExplainedWithTheValuesItWillRead()
    {
        Paused("LDP A, [X]\nHLT");
        _bench.Host.Post(() =>
        {
            _bench.Computer.Cpu.Registers[3] = 5000;
            _bench.Computer.Memory.WriteWord(5000, 1234);
        });
        Task<ExplainDto> card = _bench.Host.Inspect((DebugInfo d) => InstructionCard.At(d, HostBench.Start));
        _bench.Host.Tick();
        ExplainDto e = await card;
        Assert.Equal("Loads the word at the address in X into A, then adds 2 to X.", e.Sentence);
        Assert.Equal(["X = 5000", "word at 5000 = 1234"], e.Reads.Select((ValueDto v) => $"{v.Name} = {v.Value}"));
        Assert.Equal(["A", "X"], e.Writes.Select((ValueDto v) => v.Name));
        Assert.Single(e.Trytes);
    }

    /// <summary>
    /// With a slow clock the circuits have several instructions under way. What is written down of each must be the same as when the fast engine
    /// runs them one by one, except the old value of a memory cell, which is gone by then.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CircuitsWithASlowClockWriteDownTheSameExecutions(bool inClockSteps)
    {
        const string program = """
            _start:
                MOV SP, 5200
                MOV X, table
                MOV B, 3
                MOV A, 0
            loop:
                LD C, [X]+
                ADD A, C
                CALL twice
                ST [X-2], A
                CMP A, 40
                JGT done
                DJNZ B, loop
            done:
                DIV A, 7
                PUSH A
                POP D
                OUT 42, D
                IN E, 42
                HLT
            twice:
                ADD C, C
                RET
            table:
                .word 5, 7, 9
            """;
        List<string> expected = await Entries(program, onBoard: false, inClockSteps: false);
        using HostBench board = new HostBench(withBoard: true);
        List<string> seen = await Entries(program, onBoard: true, inClockSteps, board);
        Assert.True(expected.Count > 30);
        // The first one after the start may have no state before it.
        Assert.Equal(string.Join('\n', expected.Skip(1)), string.Join('\n', seen.SkipWhile((string l) => l != expected[1])));
    }

    private async Task<List<string>> Entries(string program, bool onBoard, bool inClockSteps, HostBench? other = null)
    {
        HostBench bench = other ?? _bench;
        bench.Clock.Drift = onBoard ? 20 : 0;
        ClientSession client = bench.Connect(onBoard ? ["status", "trace", "pipeline"] : ["status", "trace"]);
        bench.Send(client, new ClientMessage { T = "clock", Hz = 500 });
        bench.Run(program);
        if (inClockSteps)
        {
            bench.Send(client, new ClientMessage { T = "step", Unit = "cycle", Count = 600 });
        }
        else if (!onBoard)
        {
            bench.Send(client, new ClientMessage { T = "step", Unit = "instruction", Count = 60 });
        }
        bench.Pass(3000);
        JsonElement? last = null;
        for (int i = 0; i < 4; i++)
        {
            last = HostBench.Json(client.TakeFrame() is byte[] frame ? Frame.Parse(frame) : null, Block.Trace) ?? last;
            bench.Pass(300);
        }
        List<string> lines = [];
        foreach (JsonElement entry in last!.Value.GetProperty("entries").EnumerateArray())
        {
            Task<ExecutedDto?> asked = bench.Host.Ask(() => bench.Host.Executed(entry.GetProperty("id").GetInt64()));
            bench.Host.Tick();
            ExecutedDto e = (await asked)!;
            string changes = string.Join(", ", e.Changes.Select((ChangeDto c) => $"{c.Name} {(c.Kind == "memory" ? "" : c.Before)} to {c.After}"));
            string reads = string.Join(", ", e.Instruction.Reads.Select((ValueDto v) => $"{v.Name} {v.Value}"));
            lines.Add($"{e.Instruction.Text}: {reads}: {changes}");
        }
        return lines;
    }
}
