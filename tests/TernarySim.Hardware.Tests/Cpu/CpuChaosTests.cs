using System.Collections.Concurrent;
using System.Diagnostics;
using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Cpu;

/// <summary>Random rubbish as a program, with everything that can happen on the pins happening at random moments.</summary>
public sealed class CpuChaosTests
{
    /// <param name="Before">The cycle before, or null after a jump in time such as a hand-over.</param>
    private sealed record Moment(PipelineSnapshot Now, PipelineSnapshot? Before, bool Requested, bool Hold);

    /// <summary>Situations in which control logic likes to go wrong. The test demands that each of them has come up.</summary>
    private static readonly Dictionary<string, Func<Moment, bool>> Situations = new()
    {
        ["a trap waits in Execute for Memory"] = (Moment m) => m.Now.MemoryWaits && m.Now.Execute.Valid && (Runs(m.Now.Execute, Op.Int) || IsIllegal(m.Now.Execute)),
        ["an interrupt waits in Execute for Memory"] = (Moment m) => m.Now.MemoryWaits && m.Now.Execute.Interrupt,
        ["an interrupt request meets a taken jump"] = (Moment m) => m.Requested && m.Now.Redirects && m.Now.JumpTaken && m.Now.Decode.Valid,
        ["an interrupt request meets a wrong guess"] = (Moment m) => m.Requested && m.Now.WrongPath && !m.Now.JumpTaken,
        ["an interrupt request meets RETI"] = (Moment m) => m.Requested && m.Now.Completes && Runs(m.Now.Execute, Op.Reti),
        ["an interrupt request meets SEI"] = (Moment m) => m.Requested && m.Now.Completes && Runs(m.Now.Execute, Op.Sei),
        ["an interrupt request meets a predicted jump"] = (Moment m) => m.Requested && m.Before is { PredictsTaken: false, Decode.Valid: true } && m.Now.Execute.Interrupt && Is(m.Before.Decode, Op.Jmp, Op.Call, Op.Djnz),
        ["RET with a stale fetch under way"] = (Moment m) => Runs(m.Now.Memory, Op.Ret) && m.Now.FetchIsStale,
        ["RET answered by the cache"] = (Moment m) => Runs(m.Now.Memory, Op.Ret) && m.Now.DataCache == CacheActivity.Hit,
        ["INT on the wrong path"] = (Moment m) => m.Now.Redirects && Runs(m.Now.Decode, Op.Int),
        ["an illegal code on the wrong path"] = (Moment m) => m.Now.Redirects && m.Now.Decode.Valid && IsIllegal(m.Now.Decode),
        ["HLT on the wrong path"] = (Moment m) => m.Now.Redirects && Runs(m.Now.Decode, Op.Hlt),
        ["IN on the wrong path"] = (Moment m) => m.Now.Redirects && Runs(m.Now.Decode, Op.In),
        ["a load right behind a store, from the cache"] = (Moment m) => m.Now.DataCache == CacheActivity.Hit && m.Now.Writeback.Valid && Is(m.Now.Writeback, Op.St, Op.Sta, Op.Stp, Op.Stm),
        ["an instruction across the end of the cache rows"] = (Moment m) => m.Now.InstructionCache == CacheActivity.Hit && m.Now.Fetch.Valid && Row(m.Now.Fetch.Address) == 121 && T3.GetTrit(m.Now.Fetch.Address, 0) >= 0,
        ["multiplier after a memory wait"] = (Moment m) => m.Before is { MemoryWaits: true, MulDivBusy: true } && !m.Now.MemoryWaits && m.Now.MulDivBusy,
        ["multiplier after a hazard stall"] = (Moment m) => m.Before is { HazardStall: false, Execute.Valid: false } && m.Now.MulDivBusy && m.Now.ForwardA == ForwardSource.Writeback,
        ["hazard stall behind the multiplier"] = (Moment m) => m.Now.HazardStall && m.Now.MulDivBusy,
        ["division by zero behind a wait"] = (Moment m) => m.Now.Trap == -2 && Is(m.Now.Execute, Op.Div, Op.Mod),
        ["CALL not taken"] = (Moment m) => m.Now.Completes && Runs(m.Now.Execute, Op.Call) && !m.Now.JumpTaken,
        ["CALL guessed wrong"] = (Moment m) => Runs(m.Now.Execute, Op.Call) && m.Now.WrongPath && !m.Now.JumpTaken,
        ["RET not taken"] = (Moment m) => m.Now.Completes && Runs(m.Now.Execute, Op.Ret) && !m.Now.Redirects,
        ["DJNZ guessed right"] = (Moment m) => m.Now.Completes && Runs(m.Now.Execute, Op.Djnz) && m.Now.JumpTaken && !m.Now.WrongPath,
        ["DJNZ guessed wrong, taken"] = (Moment m) => Runs(m.Now.Execute, Op.Djnz) && m.Now.JumpTaken && m.Now.WrongPath,
        ["DJNZ guessed wrong, not taken"] = (Moment m) => Runs(m.Now.Execute, Op.Djnz) && !m.Now.JumpTaken && m.Now.WrongPath,
        ["a switch of CFG in running code"] = (Moment m) => m.Now.Completes && Runs(m.Now.Execute, Op.Mts) && m.Now.Execute.Instruction.Rs == (int)SpecialReg.Cfg,
        ["a load, its use and a jump on the result"] = (Moment m) => m.Now.ForwardA == ForwardSource.Writeback && m.Now.Execute.Valid && InstructionSet.Get(m.Now.Execute.Instruction.Op).SetsFlags
            && m.Now.Writeback.Valid && Is(m.Now.Writeback, Op.Ld, Op.Ldp, Op.Lda) && Runs(m.Now.Decode, Op.Jmp),
        ["HOLD meets a trap"] = (Moment m) => m.Hold && m.Now.Trap.HasValue,
        ["a page fault with a jump in Execute"] = (Moment m) => m.Now.Trap is -4 or -5 && m.Now.Execute.Valid && Is(m.Now.Execute, Op.Jmp, Op.Call, Op.Djnz),
        ["a page fault with another load in Execute"] = (Moment m) => m.Now.Trap is -4 or -5 && m.Now.Execute.Valid && Is(m.Now.Execute, Op.Ld, Op.Ldp, Op.St, Op.Stp),
        ["a page fault of RET"] = (Moment m) => m.Now.Trap is -4 or -5 && Runs(m.Now.Memory, Op.Ret),
        ["a page of the program that is missing"] = (Moment m) => m.Now.Trap == -6 && !m.Now.Completes,
        ["the same with a request"] = (Moment m) => m.Now.Trap == -6 && !m.Now.Completes && m.Requested,
        ["an instruction that is forbidden"] = (Moment m) => m.Now.Trap == -3,
        ["HLT that is forbidden, with a request"] = (Moment m) => m.Now.Trap == -3 && Runs(m.Now.Execute, Op.Hlt) && m.Requested,
        ["HOLD meets RET"] = (Moment m) => m.Hold && Runs(m.Now.Memory, Op.Ret),
        ["HOLD meets HLT"] = (Moment m) => m.Hold && m.Now.Completes && Runs(m.Now.Execute, Op.Hlt),
        ["held in HLT with a request"] = (Moment m) => m.Now.Held && m.Now.Halted && m.Requested,
    };

    [Fact]
    public void AnyRubbish_RunsLikeTheReference()
    {
        ConcurrentDictionary<string, int> seen = new ConcurrentDictionary<string, int>();
        // 96 programs until 2026-12-26. With the upper RAM they take other ways, and none of those met SEI.
        Parallel.For(0, 112, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int i) => RunOne(i, 5000, seen));
        string[] missing = Situations.Keys.Where((string s) => !seen.ContainsKey(s)).ToArray();
        Assert.True(missing.Length == 0, "These never happened: " + string.Join("; ", missing) + ". The others: " + string.Join("; ", seen.Select((KeyValuePair<string, int> s) => $"{s.Key} {s.Value}")));
    }

    /// <summary>T18_FUZZ_SECONDS and T18_FUZZ_SEED set the time and the first program, so that several runs can share the work.</summary>
    [Fact]
    [Trait("Kind", "Long")]
    public void MuchMoreRubbish_RunsLikeTheReference()
    {
        int seconds = int.Parse(Environment.GetEnvironmentVariable("T18_FUZZ_SECONDS") ?? "50");
        int first = int.Parse(Environment.GetEnvironmentVariable("T18_FUZZ_SEED") ?? "1000");
        Stopwatch watch = Stopwatch.StartNew();
        Parallel.For(first, first + 1_000_000, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int i, ParallelLoopState loop) =>
        {
            RunOne(i, 6000, null);
            if (watch.Elapsed.TotalSeconds > seconds)
            {
                loop.Stop();
            }
        });
    }

    private static void RunOne(int seed, int cycles, ConcurrentDictionary<string, int>? seen)
    {
        try
        {
            Random random = new Random(seed);
            ChaosProgram program = new ChaosProgram(seed);
            CpuBench bench = new CpuBench(program.Image, 0, random.Next(0, 4), (seed & 32) != 0, random.Next(2) == 0 ? random : null, (seed & 64) != 0, largeGuard: (seed & 4) != 0);
            // A request that is nearly always there is taken right after EI. Short ones that come and go also meet everything else.
            (int comes, int goes) = (seed & 1) == 0 ? (10, 80) : (25, 6);
            int? offered = null;
            int holdFor = 0;
            int restartIn = 0;
            PipelineSnapshot? before = null;
            for (int cycle = 0; cycle < cycles; cycle++)
            {
                if (restartIn-- <= 0 || (bench.Reference.State.Halted && bench.Reference.State.I <= 0))
                {
                    bench.MoveTo(program.AnyState(Configuration(seed, random), (seed & 4) != 0));
                    restartIn = random.Next(40, 500);
                    holdFor = 0;
                    before = null;
                }
                if (bench.NextIsUnpredictable)
                {
                    // It jumped into data it had written. The rules leave open what happens now.
                    bench.PressReset(Configuration(seed, random));
                    restartIn = 0;
                    continue;
                }
                bench.Simulator.Set("STOP", holdFor > 0 ? 1 : -1);
                bench.Simulator.Set("CFLUSH", random.Next(300) == 0 ? 1 : -1);
                bench.OfferInterrupt(offered);
                int interrupts = bench.Interrupts;
                // Asked before the step, because accepting the interrupt switches I off.
                bool requested = offered.HasValue && bench.Reference.State.I > 0;
                PipelineSnapshot now = bench.Step();
                bench.Simulator.Set("CFLUSH", -1);
                if (seen is not null)
                {
                    Moment moment = new Moment(now, before, requested, holdFor > 0);
                    foreach (KeyValuePair<string, Func<Moment, bool>> situation in Situations)
                    {
                        if (situation.Value(moment))
                        {
                            seen.AddOrUpdate(situation.Key, 1, (string _, int n) => n + 1);
                        }
                    }
                }
                before = now;
                holdFor = holdFor > 0 ? holdFor - 1 : random.Next(80) == 0 ? random.Next(1, 25) : 0;
                // The hardest moment for a request is while a jump is being decided. Chance alone seldom finds it.
                bool jumpAhead = bench.Reference.State.I > 0 && now.Decode.Valid && Is(now.Decode, Op.Jmp, Op.Call, Op.Djnz);
                if (offered is null ? random.Next(jumpAhead ? 3 : comes) == 0 : bench.Interrupts != interrupts || random.Next(goes) == 0)
                {
                    offered = offered is null ? -10 - random.Next(9) : null;
                }
                if (random.Next(700) == 0)
                {
                    bench.HandOver();
                    holdFor = 0;
                    before = null;
                }
                if (random.Next(2500) == 0)
                {
                    bench.PressReset(Configuration(seed, random));
                    restartIn = random.Next(0, 60);
                    before = null;
                }
            }
        }
        catch (Exception problem)
        {
            throw new InvalidOperationException($"Seed {seed}: {problem.Message}", problem);
        }
    }

    /// <summary>The seed says which of the 32 combinations; off is written as 0 or as -.</summary>
    private static int Configuration(int seed, Random random)
    {
        int configuration = 0;
        for (int k = 0; k < 5; k++)
        {
            configuration += T3.Pow3(k) * (((seed >> k) & 1) != 0 ? 1 : random.Next(-1, 1));
        }
        return configuration;
    }

    private static bool Runs(StageView stage, Op op)
    {
        return stage.Valid && !stage.Interrupt && stage.Instruction.Op == op && stage.Instruction.IsLegal;
    }

    private static bool Is(StageView stage, params Op[] ops)
    {
        return ops.Contains(stage.Instruction.Op);
    }

    private static bool IsIllegal(StageView stage)
    {
        return !stage.Interrupt && !stage.Instruction.IsLegal;
    }

    private static int Row(int address)
    {
        int row = 0;
        for (int i = 0; i < 5; i++)
        {
            row += T3.GetTrit(address, i + 1) * T3.Pow3(i);
        }
        return row;
    }
}
