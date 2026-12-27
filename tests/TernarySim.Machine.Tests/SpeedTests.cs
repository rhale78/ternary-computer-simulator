using System.Diagnostics;
using TernarySim.Isa;
using Xunit.Abstractions;

namespace TernarySim.Machine.Tests;

/// <summary>Prints the speed of the fast engine. Meaningful numbers need a Release build.</summary>
public sealed class SpeedTests(ITestOutputHelper output)
{
    private const int CachesOff = Computer.PipeSwitch + Computer.ForwardSwitch + Computer.PredictSwitch;

    [Fact]
    [Trait("Kind", "Performance")]
    public void InstructionsPerSecond()
    {
        foreach ((string name, Action<Computer> load) in new (string, Action<Computer>)[] { ("sieve", LoadSieve), ("copy", LoadCopy), ("frames", LoadFrames) })
        {
            Report(name, load, "timing off", exact: false, Computer.AllFeatures);
            Report(name, load, "exact, caches off", exact: true, CachesOff);
            Report(name, load, "exact, pipeline off", exact: true, 0);
            Report(name, load, "exact, everything on", exact: true, Computer.AllFeatures);
        }
    }

    private void Report(string name, Action<Computer> load, string mode, bool exact, int cfg)
    {
        Computer computer = Asm.NewComputer(cfg);
        load(computer);
        FastEngine engine = new(computer) { ExactTiming = exact };
        Stopwatch warmUp = Stopwatch.StartNew();
        while (warmUp.ElapsedMilliseconds < 250)
        {
            engine.Run(1_000_000);
        }
        engine.ClearStatistics();
        // Other programs take turns on the same cores, so the best of several short windows says most about the engine.
        double best = 0;
        for (int window = 0; window < 8; window++)
        {
            long before = computer.Cpu.Instructions;
            Stopwatch watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 50)
            {
                engine.Run(1_000_000);
            }
            best = Math.Max(best, (computer.Cpu.Instructions - before) / watch.Elapsed.TotalSeconds);
        }
        output.WriteLine($"{name,-7} {mode,-21} {best / 1e6,7:F1} million instructions per second, {engine.Statistics.CyclesPerInstruction:F2} cycles each");
        Assert.True(best > 0);
    }

    /// <summary>Primes below 5000, over and over.</summary>
    private static void LoadSieve(Computer computer)
    {
        Asm asm = new(computer.Memory, 1000);
        asm.L(Op.Mov, Asm.X, 0, 20000).I(Op.Mov, Asm.A, 0, 1).I(Op.Mov, Asm.B, 0, 5000);
        int fill = asm.Here;
        asm.R(Op.Sttp, Asm.A, Asm.X).Jump(Op.Djnz, Cond.AL, fill, Asm.B);
        asm.I(Op.Mov, Asm.C, 0, 2);
        int outer = asm.Here;
        asm.R(Op.Mov, Asm.X, Asm.C).L(Op.Add, Asm.X, Asm.X, 20000).I(Op.Ldt, Asm.A, Asm.X, 0).I(Op.Cmp, 0, Asm.A, 0);
        int skip = asm.Here;
        asm.I(Op.Jmp, 0, (int)Cond.EQ, 0);
        asm.R(Op.Mov, Asm.D, Asm.C).R(Op.Add, Asm.D, Asm.C).I(Op.Mov, Asm.E, 0, 0);
        int inner = asm.Here;
        asm.I(Op.Cmp, 0, Asm.D, 5000);
        int leave = asm.Here;
        asm.I(Op.Jmp, 0, (int)Cond.GE, 0);
        asm.R(Op.Mov, Asm.X, Asm.D).L(Op.Add, Asm.X, Asm.X, 20000).I(Op.Stt, Asm.E, Asm.X, 0).R(Op.Add, Asm.D, Asm.C).Jump(Op.Jmp, Cond.AL, inner);
        int nextNumber = asm.Here;
        asm.I(Op.Add, Asm.C, Asm.C, 1).I(Op.Cmp, 0, Asm.C, 2500).Jump(Op.Jmp, Cond.LT, outer).L(Op.Jmp, 0, 0, 1000 - asm.Here - 3);
        new Asm(computer.Memory, skip).Jump(Op.Jmp, Cond.EQ, nextNumber);
        new Asm(computer.Memory, leave).Jump(Op.Jmp, Cond.GE, nextNumber);
    }

    private static void LoadCopy(Computer computer)
    {
        Asm asm = new(computer.Memory, 1000);
        asm.L(Op.Mov, Asm.X, 0, 20000).L(Op.Mov, Asm.Y, 0, 60000).I(Op.Mov, Asm.B, 0, 9000);
        int loop = asm.Here;
        asm.R(Op.Ldp, Asm.A, Asm.X).R(Op.Stp, Asm.A, Asm.Y).Jump(Op.Djnz, Cond.AL, loop, Asm.B).Jump(Op.Jmp, Cond.AL, 1000);
    }

    /// <summary>What compiled C looks like: calls, stack frames, locals and masks.</summary>
    private static void LoadFrames(Computer computer)
    {
        Asm asm = new(computer.Memory, 1000);
        const int function = 1100;
        asm.I(Op.Mov, Asm.B, 0, 0);
        int loop = asm.Here;
        asm.R(Op.Stm, Asm.B, Asm.SP).Jump(Op.Call, Cond.AL, function).I(Op.Add, Asm.SP, Asm.SP, 2);
        asm.R(Op.Mov, Asm.B, Asm.A).Jump(Op.Jmp, Cond.AL, loop);
        asm = new Asm(computer.Memory, function);
        asm.R(Op.Stm, Asm.FP, Asm.SP).R(Op.Mov, Asm.FP, Asm.SP).I(Op.Sub, Asm.SP, Asm.SP, 4);
        asm.I(Op.Ld, Asm.A, Asm.FP, 4).I(Op.St, Asm.A, Asm.FP, -2).I(Op.Mov, Asm.A, 0, 3).I(Op.St, Asm.A, Asm.FP, -4);
        int again = asm.Here;
        asm.I(Op.Ld, Asm.A, Asm.FP, -2).I(Op.Mul, Asm.A, Asm.A, 7).I(Op.Msk, Asm.A, Asm.A, 1093).I(Op.Add, Asm.A, Asm.A, 1).I(Op.St, Asm.A, Asm.FP, -2);
        asm.I(Op.Ld, Asm.A, Asm.FP, -4).I(Op.Sub, Asm.A, Asm.A, 1).I(Op.St, Asm.A, Asm.FP, -4).Jump(Op.Jmp, Cond.GT, again);
        asm.I(Op.Ld, Asm.A, Asm.FP, -2).R(Op.Mov, Asm.SP, Asm.FP).R(Op.Ldp, Asm.FP, Asm.SP).R(Op.Ret);
    }
}
