using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Protocol;
using TernarySim.Server.Web;

namespace TernarySim.Server.Tests;

/// <summary>The copy of the machine that the logic analyser looks at, without a server around it.</summary>
public sealed class CaptureTests
{
    /// <summary>Arithmetic, memory, calls, branches in both directions, a timer interrupt and keys that are read from a port.</summary>
    internal const string Program = """
        .equ IVEC_BASE, 2187
        _start:
            MOV  SP, 30000
            MOV  A, IVEC_BASE
            MTS  IVEC, A
            MOV  A, 1
            OUT  10, A
            MOV  A, 700
            OUT  19, A
            MOV  A, 1
            OUT  20, A
            EI
            MOV  X, 5000
            MOV  C, 0
        loop:
            ADD  C, 7
            AND  B, C, 13
            JEQ  even
            ST   [X], C
            LD   D, [X]
            ADD  D, 1
            MUL  D, 3
            JMP  next
        even:
            IN   E, 27
            ST   [X+2], E
        next:
            CALL work
            ADD  X, 81
            CMP  X, 9000
            JLT  loop
            MOV  X, 5000
            JMP  loop
        work:
            PUSH C
            MOV  B, 3
        again:
            DJNZ B, again
            POP  C
            RET
        .org 2097
            JMP  tick
        .org 2200
        tick:
            PUSH A
            LDA  A, [4000]
            ADD  A, 1
            STA  [4000], A
            MOV  A, 1
            OUT  9, A
            POP  A
            RETI
        """;

    internal static readonly CaptureSignal[] Signals =
    [
        new CaptureSignal("", "CLK"),
        new CaptureSignal("u1", "A"),
        new CaptureSignal("u1", "D"),
        new CaptureSignal("u1", "READY"),
        new CaptureSignal("u1/core/fetch", "PC"),
        new CaptureSignal("u1/core/execute/alu/adder", "S"),
    ];

    private static readonly CaptureBench Shared = new CaptureBench(new CpuOptions());

    internal static Computer Create()
    {
        Computer computer = new Computer(new ComputerOptions { Time = new HostBench.HandClock(), RandomSeed = 7 });
        computer.Memory.WriteBlock(HostBench.Start, HostBench.Assemble(Program));
        computer.Cpu.Pc = HostBench.Start;
        for (int key = 1; key <= 50; key++)
        {
            computer.Keyboard.Press(key);
        }
        return computer;
    }

    [Fact]
    public void ACopiedCircuitGoesOnExactlyLikeTheOriginal()
    {
        Computer real = Create();
        GateEngine original = new GateEngine(real, new CpuOptions());
        Computer other = Create();
        GateEngine copy = new GateEngine(other, new CpuOptions());
        CaptureProbe probe = new CaptureProbe(original.Design, Signals);
        original.Load();
        Random random = new Random(5);
        for (int turn = 0; turn < 40; turn++)
        {
            for (int i = random.Next(1, 90); i > 0; i--)
            {
                original.StepCycle();
            }
            Snapshot.Copy(real, other);
            copy.CopyFrom(original);
            for (int i = 0; i < 60; i++)
            {
                CaptureCycle expected = probe.Read(original, real.Cpu.Cycles);
                CaptureCycle seen = probe.Read(copy, other.Cpu.Cycles);
                Assert.Equal(expected.Number, seen.Number);
                Assert.True(expected.Levels.AsSpan().SequenceEqual(seen.Levels), $"Turn {turn}, cycle {i}");
                Assert.Equal(expected.Pipeline.Stages, seen.Pipeline.Stages);
                original.StepCycle();
                copy.StepCycle();
            }
        }
    }

    [Fact]
    public void LookingAheadLeavesTheMachineAsItWas()
    {
        Computer real = Create();
        FastEngine fast = new FastEngine(real);
        CaptureProbe probe = new CaptureProbe(Shared.Design, Signals);
        Random random = new Random(1);
        for (int turn = 0; turn < 25; turn++)
        {
            fast.Run(random.Next(1, 3000));
            byte[] before = Snapshot.Save(real);
            Shared.Take(real, fast, null, 5e6, DateTimeOffset.UnixEpoch);
            Assert.Equal(before, Snapshot.Save(real));
            CaptureEnd end = Shared.Search(probe, Always(), 0, false, 10, long.MaxValue, default);
            Assert.Equal(CaptureEnd.Found, end);
            Assert.Null(Shared.Record(probe, 300, default));
            Assert.Equal(300, Shared.Cycles.Count);
            Assert.Equal(real.Cpu.Cycles, Shared.Cycles[0].Number);
            Assert.Equal(before, Snapshot.Save(real));
        }
    }

    /// <summary>A machine that is copied now and then must end up where one ends that nobody ever looked at.</summary>
    [Fact]
    public void ALookedAtProgramRunsLikeOneThatIsLeftAlone()
    {
        Computer alone = Create();
        FastEngine first = new FastEngine(alone);
        Computer watched = Create();
        FastEngine second = new FastEngine(watched);
        CaptureProbe probe = new CaptureProbe(Shared.Design, Signals);
        Random random = new Random(2);
        for (int turn = 0; turn < 40; turn++)
        {
            int portion = random.Next(1, 2500);
            first.Run(portion);
            second.Run(portion);
            Shared.Take(watched, second, null, 5e6, DateTimeOffset.UnixEpoch);
            Shared.Search(probe, Always(), 0, false, 10, long.MaxValue, default);
            Shared.Record(probe, 100, default);
            Assert.Equal(alone.Cpu.Cycles, watched.Cpu.Cycles);
            Assert.Equal(alone.Keyboard.Count, watched.Keyboard.Count);
            Assert.Equal(Snapshot.Save(alone), Snapshot.Save(watched));
        }
    }

    [Fact]
    public void EveryQuarterCycleIsWhatAnEngineSteppedByHandShows()
    {
        Computer real = Create();
        FastEngine fast = new FastEngine(real);
        fast.Run(4000);
        CaptureProbe probe = new CaptureProbe(Shared.Design, Signals);
        Shared.Take(real, fast, null, 5e6, DateTimeOffset.UnixEpoch);
        Shared.Search(probe, Always(), 0, false, 10, long.MaxValue, default);
        Shared.Record(probe, 120, default);
        CapturedSignal[] captured = Enumerable.Range(0, Signals.Length).Select((int s) => probe.Describe(s, Shared.Cycles)).ToArray();

        Computer hand = Create();
        new FastEngine(hand).Run(4000);
        GateEngine engine = new GateEngine(hand, new CpuOptions());
        Assert.Equal(real.Cpu.Cycles, hand.Cpu.Cycles);
        engine.Load();
        engine.WarmFrom(fast);
        // Up to the moment at which the clock rises for the first cycle that both have in full.
        while (hand.Cpu.Cycles == real.Cpu.Cycles)
        {
            engine.StepPhase();
        }
        Assert.Equal(2, engine.Phase);
        for (int quarter = 4; quarter < 4 * 119; quarter++)
        {
            for (int s = 0; s < Signals.Length; s++)
            {
                int[] nets = engine.Design.Find(Signals[s].Path).PortNets(Signals[s].Port).ToArray();
                byte[] levels = new byte[nets.Length];
                engine.Simulator.CopyLevels(nets, levels);
                string expected = new string(levels.Reverse().Select((byte l) => "-0+~!"[l]).ToArray());
                Assert.True(expected == At(captured[s], quarter), $"{Signals[s]} at quarter {quarter}: {expected} by hand, {At(captured[s], quarter)} captured");
            }
            engine.StepPhase();
        }
    }

    [Fact]
    public void WrongNamesAreAllReported()
    {
        ApiException error = Assert.Throws<ApiException>(() => new CaptureProbe(Shared.Design, [new CaptureSignal("u1/nothing", "A"), new CaptureSignal("u1", "WRONG"), new CaptureSignal("u1", "A")]));
        Assert.Contains("u1/nothing", error.Message);
        Assert.Contains("WRONG", error.Message);
        Assert.Contains("READY", error.Message);
        error = Assert.Throws<ApiException>(() => new CaptureProbe(Shared.Design, Enumerable.Repeat(new CaptureSignal("u1", "A"), 33).ToArray()));
        Assert.Contains("32", error.Message);
    }

    internal static CaptureCondition Always()
    {
        return new CaptureCondition((CaptureCycle _, CaptureCycle? _) => true);
    }

    /// <summary>Value of a signal in a quarter cycle, read from the list of changes.</summary>
    internal static string At(CapturedSignal signal, int quarter)
    {
        int found = 0;
        for (int i = 0; i < signal.Changes.Length && signal.Changes[i] <= quarter; i += 2)
        {
            found = signal.Changes[i + 1];
        }
        return signal.Values[found];
    }
}
