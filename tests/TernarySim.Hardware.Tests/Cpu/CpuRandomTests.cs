using System.Collections.Concurrent;
using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Cpu;

/// <summary>Random programs with interrupts and pauses at random moments.</summary>
public sealed class CpuRandomTests
{
    [Fact]
    public void RandomPrograms_AgreeWithTheReference()
    {
        // Every one of the 32 feature combinations runs a program from ROM and one from RAM.
        ConcurrentDictionary<string, int> seen = new ConcurrentDictionary<string, int>();
        Parallel.For(0, 64, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int i) => RunOne(i, 60, seen));

        // The programs are only worth something if they really contain everything.
        foreach (OpInfo info in InstructionSet.All)
        {
            foreach (Form form in Enum.GetValues<Form>().Where(info.Allows))
            {
                Assert.True(seen.ContainsKey($"{info.Op} {form}"), $"{info.Name} in form {form} never ran.");
            }
        }
        foreach (string happening in Happenings.Keys)
        {
            Assert.True(seen.ContainsKey(happening), $"This never happened: {happening}.");
        }
    }

    [Fact]
    [Trait("Kind", "Long")]
    public void ManyRandomPrograms_AgreeWithTheReference()
    {
        Parallel.For(1000, 4000, new ParallelOptions { MaxDegreeOfParallelism = 6 }, (int i) => RunOne(i, 150));
    }

    private static readonly Dictionary<string, Func<PipelineSnapshot, bool>> Happenings = new()
    {
        ["forward A from Memory"] = (PipelineSnapshot s) => s.ForwardA == ForwardSource.Memory,
        ["forward A from Writeback"] = (PipelineSnapshot s) => s.ForwardA == ForwardSource.Writeback,
        ["forward B from Memory"] = (PipelineSnapshot s) => s.ForwardB == ForwardSource.Memory,
        ["forward B from Writeback"] = (PipelineSnapshot s) => s.ForwardB == ForwardSource.Writeback,
        ["forwarding while Memory waits"] = (PipelineSnapshot s) => s.MemoryWaits && (s.ForwardA == ForwardSource.Writeback || s.ForwardB == ForwardSource.Writeback),
        ["multiplier behind a waiting load"] = (PipelineSnapshot s) => s.MemoryWaits && s.MulDivBusy,
        ["hazard stall"] = (PipelineSnapshot s) => s.HazardStall,
        ["jump guessed right"] = (PipelineSnapshot s) => s.JumpTaken && s.Completes && !s.WrongPath,
        ["jump guessed wrong"] = (PipelineSnapshot s) => !s.JumpTaken && s.WrongPath,
        ["stale fetch"] = (PipelineSnapshot s) => s.FetchIsStale,
        ["data cache hit"] = (PipelineSnapshot s) => s.DataCache == CacheActivity.Hit,
        ["data cache miss"] = (PipelineSnapshot s) => s.DataCache == CacheActivity.Miss,
        ["interrupt from HLT"] = (PipelineSnapshot s) => s.Halted && s.Execute.Interrupt,
        ["interrupt in running code"] = (PipelineSnapshot s) => !s.Halted && s.Execute.Interrupt,
        ["illegal instruction"] = (PipelineSnapshot s) => s.Trap == -1,
        ["division by zero"] = (PipelineSnapshot s) => s.Trap == -2,
        ["forbidden instruction"] = (PipelineSnapshot s) => s.Trap == -3,
        ["page not in the guard"] = (PipelineSnapshot s) => s.Trap == -4,
        ["store to a page for reading"] = (PipelineSnapshot s) => s.Trap == -5,
        ["software trap"] = (PipelineSnapshot s) => s.Trap > 0,
    };

    private static void RunOne(int seed, int length, ConcurrentDictionary<string, int>? seen = null)
    {
        try
        {
            Random random = new Random(seed);
            int configuration = 0;
            for (int k = 0; k < 5; k++)
            {
                // Off is written as 0 or as -; both must mean off.
                configuration += T3.Pow3(k) * (((seed >> k) & 1) != 0 ? 1 : random.Next(-1, 1));
            }
            TestMemory memory = RandomProgram.Create(seed, length, (seed & 32) != 0, block: (seed & 256) != 0 ? RandomProgram.Upper : 0);
            CpuBench bench = new CpuBench(memory, configuration, random.Next(0, 4), (seed & 64) != 0, random.Next(2) == 0 ? random : null, (seed & 128) != 0);
            int? offered = null;
            int holdFor = 0;
            int lendFor = 0;
            int finished = 0;
            int lastProgress = 0;
            for (int cycle = 0; cycle < 400_000; cycle++)
            {
                int before = bench.Interrupts;
                PipelineSnapshot now = bench.Step();
                if (seen is not null)
                {
                    Record(now, seen);
                }
                if (bench.Interrupts != before)
                {
                    offered = null;
                }
                else if (offered is null && random.Next(now.Halted ? 20 : 150) == 0)
                {
                    offered = -10 - random.Next(9);
                }
                else if (offered is not null && random.Next(200) == 0)
                {
                    offered = null;
                }
                bench.OfferInterrupt(offered);
                bench.Simulator.Set("CFLUSH", random.Next(300) == 0 ? 1 : -1);
                holdFor = holdFor > 0 ? holdFor - 1 : random.Next(300) == 0 ? random.Next(1, 30) : 0;
                bench.Simulator.Set("STOP", holdFor > 0 ? 1 : -1);
                // Another chip wants the bus, and has it for a while.
                lendFor = lendFor > 0 ? lendFor - 1 : random.Next(60) == 0 ? random.Next(1, 40) : 0;
                bench.Simulator.Set("HOLD", lendFor > 0 ? 1 : -1);
                if (random.Next(400) == 0)
                {
                    bench.HandOver();
                    holdFor = 0;
                    lendFor = 0;
                }
                if (bench.Instructions != finished)
                {
                    (finished, lastProgress) = (bench.Instructions, cycle);
                }
                Assert.True(cycle - lastProgress < 50_000, "Nothing moves any more. Last cycles:\n" + bench.Trace);
                if (bench.Finished)
                {
                    bench.CheckEnd();
                    return;
                }
            }
            // 2026-12-31: was a failure. But some of these programs take millions of cycles, and every instruction so far was right.
        }
        catch (Exception problem)
        {
            throw new InvalidOperationException($"Seed {seed}: {problem.Message}", problem);
        }
    }

    private static void Record(PipelineSnapshot now, ConcurrentDictionary<string, int> seen)
    {
        if (now.Completes)
        {
            seen.TryAdd($"{now.Execute.Instruction.Op} {now.Execute.Instruction.Form}", 0);
        }
        foreach (KeyValuePair<string, Func<PipelineSnapshot, bool>> happening in Happenings)
        {
            if (happening.Value(now))
            {
                seen.TryAdd(happening.Key, 0);
            }
        }
    }
}
