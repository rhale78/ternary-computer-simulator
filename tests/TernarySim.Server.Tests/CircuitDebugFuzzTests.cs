using System.Text.Json;
using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>
/// Somebody plays with the debugger: steps of every kind, edits, other engines, switches, breakpoints, snapshots, in any order. Next to it a fast engine
/// runs the same instructions with the same edits and nothing else. Whatever the browser shows must be a state that this engine passes through.
/// </summary>
public sealed class CircuitDebugFuzzTests
{
    private const string Program = """
        _start:
            MOV  SP, 5000
            MOV  A, 7290
            MTS  IVEC, A
            MOV  X, 3000
        top:
            ADD  B, A
            ADC  C, B
            ST   [X]+, C
            PUSH D
            MUL  E, B, 7
            POP  D
            CALL sub
            INT  5
            MOV  Y, 0
            DIV  D, Y
            CMP  D, E
            JGT  skip
            SBB  B, B, 4
        skip:
            OUT  100, B
            IN   Y, 27
            ADD  A, Y
            MTS  SCR0, A
            ADD  FP, 1
            CMP  FP, 20
            JLT  top
            MOV  FP, 0
            MOV  X, 3000
            MOV  SP, 5000
            JMP  top
        sub:
            NEG  C, C
            RET
        fault:
            MFS  SP, EPC
            ADD  SP, 2
            MTS  EPC, SP
            MOV  SP, 5000
            RETI
            .org 7272
            JMP  fault
            .org 7335
            ADD  D, 1
            RETI
        """;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void WhateverTheUserDoesNoInstructionIsLostOrDoneTwice(int seed)
    {
        Random random = new Random(seed);
        using HostBench bench = new HostBench(true);
        ClientSession client = bench.Connect("status", "cpu", "pipeline");
        bench.Clock.Drift = 20;
        JsonElement cpu = default;
        JsonElement status = default;
        void Order(ClientMessage? message)
        {
            if (message is not null)
            {
                bench.Send(client, message);
            }
            for (int i = 0; i < 10; i++)
            {
                bench.Clock.Pass(10);
                bench.Host.Tick();
                if (client.TakeFrame() is byte[] bytes)
                {
                    Frame frame = Frame.Parse(bytes);
                    cpu = HostBench.Json(frame, Block.Cpu) ?? cpu;
                    status = HostBench.Json(frame, Block.Status) ?? status;
                }
            }
        }
        Order(new ClientMessage { T = "clock", Hz = 100_000 });
        bench.Run(Program);
        Order(new ClientMessage { T = "pause" });
        Order(new ClientMessage { T = "engine", Mode = "fast" });
        for (int key = 1; key <= 12; key++)
        {
            bench.Computer.Keyboard.Press(key, key);
        }
        Computer reference = new Computer(new ComputerOptions());
        Snapshot.Restore(reference, Snapshot.Save(bench.Computer));
        FastEngine exact = new FastEngine(reference);
        Order(new ClientMessage { T = "engine", Mode = "gates" });

        long shown = 0;
        string history = "";
        string mode = "gates";
        void Compare(long limit, Action? edit = null)
        {
            string stop = status.TryGetProperty("stop", out JsonElement why) ? why.ToString() : "";
            Assert.False(status.GetProperty("running").GetBoolean(), $"seed {seed} runs after {history}");
            shown = status.GetProperty("instructions").GetInt64();
            Assert.True(shown <= limit, $"seed {seed}, {history}: {shown} instructions instead of at most {limit}");
            while (reference.Cpu.Instructions < shown)
            {
                exact.Step();
            }
            // The user's change comes after whatever had to finish first.
            edit?.Invoke();
            CpuState s = reference.Cpu;
            string expected = $"number {s.Instructions} PC {s.Pc} [{string.Join(' ', s.Registers)}] {s.S} {s.C} {s.I}";
            Dictionary<string, int> names = cpu.GetProperty("registers").EnumerateObject().ToDictionary((JsonProperty p) => p.Name, (JsonProperty p) => p.Value.GetInt32());
            string actual = $"number {shown} PC {cpu.GetProperty("pc")} [{string.Join(' ', Enumerable.Range(-4, 9).Select((int r) => names[((Reg)r).ToString()]))}] "
                + $"{cpu.GetProperty("s")} {cpu.GetProperty("c")} {cpu.GetProperty("i")}";
            Assert.True(expected == actual, $"seed {seed}, {history}, {stop}\nexpected {expected}\nactual   {actual}");
        }
        Order(null);
        Compare(long.MaxValue);
        for (int turn = 0; turn < 500; turn++)
        {
            long before = shown;
            // At most the instruction shown and one behind it may already have been noticed by memory or a device.
            long mayFinish = 0;
            CpuState look = new CpuState();
            reference.Cpu.CopyTo(look);
            for (int i = 0, pc = look.Pc; i < 2; i++)
            {
                Instruction next = Instruction.Decode(
                    (short)reference.Memory.ReadTryte(pc), (short)reference.Memory.ReadTryte(pc + 1), (short)reference.Memory.ReadTryte(pc + 2));
                bool acts = next.Op is Op.In or Op.Out or Op.Call or Op.Stp or Op.Stm;
                mayFinish = acts ? i + 1 : mayFinish;
                pc += next.Length;
            }
            ClientMessage? message = null;
            Action? edit = null;
            switch (random.Next(14))
            {
                case 0 or 1 or 2:
                    message = new ClientMessage { T = "step", Unit = "cycle", Count = random.Next(1, 12) };
                    break;
                case 3 or 4:
                    message = new ClientMessage { T = "step", Unit = "phase", Count = random.Next(1, 8) };
                    break;
                case 5 or 6:
                    message = new ClientMessage { T = "step", Unit = "instruction", Count = random.Next(1, 4) };
                    break;
                case 7 or 8:
                {
                    int register = random.Next(5);
                    int value = random.Next(-100_000, 100_000);
                    message = new ClientMessage { T = "setRegister", Name = "ABCDE"[register].ToString(), Value = value };
                    edit = () => reference.Cpu.Registers[register + 4] = value;
                    break;
                }
                case 9:
                {
                    int value = random.Next(-1, 2);
                    message = new ClientMessage { T = "setRegister", Name = "S", Value = value };
                    edit = () => reference.Cpu.S = value;
                    break;
                }
                case 10:
                    mode = new[] { "gates", "transistors", "fast", "auto", "gates", "transistors" }[random.Next(6)];
                    message = new ClientMessage { T = "engine", Mode = mode };
                    edit = () => { };
                    break;
                case 11:
                {
                    // The next word that POP or RET will read.
                    int address = reference.Cpu.Registers[0];
                    int value = random.Next(-9000, 9000);
                    message = new ClientMessage { T = "setMemory", Address = address - 20, Values = [value] };
                    edit = () => reference.Memory.WriteTryte(address - 20, value);
                    break;
                }
                case 12:
                    message = new ClientMessage { T = "features", Features = new Features { WaitStates = random.Next(4), Pipeline = random.Next(4) > 0, Forwarding = random.Next(2) > 0 } };
                    edit = () => { };
                    break;
                default:
                    bench.Host.SetBreakpoints(random.Next(2) == 0 ? [] : [new BreakpointDto { Kind = "code", Address = look.Pc + random.Next(1, 12) }]);
                    edit = () => { };
                    break;
            }
            history = $"turn {turn}, {mode}, {message?.T ?? "breakpoint"} {message?.Unit} {message?.Count} {message?.Name}";
            Order(message);
            Compare(edit is null ? long.MaxValue : before + mayFinish, edit);
            if (message?.Unit == "instruction" && status.GetProperty("stop").GetProperty("kind").GetString() == "step")
            {
                Assert.True(shown >= before + message.Count, $"seed {seed}, {history}: {shown - before} instructions");
            }
        }
        Order(new ClientMessage { T = "engine", Mode = "fast" });
        Compare(long.MaxValue);
        Assert.True(reference.Memory.Ram.AsSpan().SequenceEqual(bench.Computer.Memory.Ram), "RAM differs at the end.");
        Assert.Equal(reference.Keyboard.Count, bench.Computer.Keyboard.Count);
        Assert.True(shown > 200, $"only {shown} instructions");
    }
}
