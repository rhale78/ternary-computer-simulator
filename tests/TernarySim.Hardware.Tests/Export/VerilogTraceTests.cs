using System.Text;
using TernarySim.Core;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Export;

/// <summary>
/// Writes programs that nobody chose, with the expected signals of every cycle, for tools/verilog-check.sh --random. Without the
/// variable TERNARYSIM_VERILOG_CASES only a few are made, to see that the files are complete.
/// </summary>
public sealed class VerilogTraceTests
{
    private const int CasesPerKind = 32;

    [Fact]
    public void RandomPrograms_AreReadyForTheIndependentSimulator()
    {
        string? wanted = Environment.GetEnvironmentVariable("TERNARYSIM_VERILOG_CASES");
        string folder = string.IsNullOrEmpty(wanted) ? Directory.CreateTempSubdirectory("ternarysim-trace").FullName : wanted;
        int count = string.IsNullOrEmpty(wanted) ? 2 : CasesPerKind;
        try
        {
            // The first one has the small caches and the other one the large page guard, so that both kinds of all parts are compared.
            VerilogTrace[] traces = [new VerilogTrace(new CpuOptions(LargeCache: false)), new VerilogTrace(new CpuOptions(FastAdder: true, LargeGuard: true))];
            string[] names = ["ripple", "fast"];
            for (int adder = 0; adder < 2; adder++)
            {
                string target = Directory.CreateDirectory(Path.Combine(folder, names[adder])).FullName;
                foreach (TernarySim.Circuits.Export.VerilogFile file in traces[adder].Export.Files)
                {
                    File.WriteAllText(Path.Combine(target, file.Name), file.Text);
                }
                File.WriteAllText(Path.Combine(target, "files.f"), string.Concat(traces[adder].Export.Files.Select(f => f.Name + "\n")));
                File.WriteAllText(Path.Combine(target, "trace.v"), traces[adder].Bench());
            }
            StringBuilder list = new StringBuilder();
            void Add(string name, int adder, TraceCase run)
            {
                VerilogTrace.WriteMemory(run.Memory, Path.Combine(folder, name));
                string expected = traces[adder].Expected(run, out int instructions);
                Assert.True(instructions > 0, name);
                Assert.DoesNotContain("999999999", expected);
                File.WriteAllText(Path.Combine(folder, name + ".expected"), expected);
                list.Append($"{name} {names[adder]} {run.Waits} {run.Switches} {run.Cycles} {run.ResetAt} {run.SwitchesAfter} {instructions}\n");
            }
            for (int i = 0; i < count; i++)
            {
                // Bit k of i is switch k: every combination once per kind.
                int switches = Combination(i);
                int resetAt = i % 3 == 1 ? 90 + (7 * i) : -1;
                Add($"random{i}", i % 2, new TraceCase(RandomProgram.Create(9000 + i, 40, i % 4 >= 2), 600, i * 5 % 9, switches, resetAt, Combination(31 - i)));
                Add($"chaos{i}", (i + 1) % 2, new TraceCase(Chaos(500 + i), 600, i * 7 % 9, switches, resetAt, Combination(31 - i)));
            }
            Add("extremes0", 0, new TraceCase(Extremes(), 2500, 0, 121, -1, 0));
            Add("extremes1", 1, new TraceCase(Extremes(), 2500, 0, 0, -1, 0));
            File.WriteAllText(Path.Combine(folder, "cases.txt"), list.ToString());
            Assert.Equal((2 * count) + 2, File.ReadAllLines(Path.Combine(folder, "cases.txt")).Length);
        }
        finally
        {
            if (string.IsNullOrEmpty(wanted))
            {
                Directory.Delete(folder, true);
            }
        }
    }

    /// <summary>
    /// The processor alone with noise on all pins: READY, interrupts with their numbers, HOLD, CFLUSH, resets, CFG, and random
    /// instructions as the answer to every read. This reaches what a program without devices cannot.
    /// </summary>
    [Fact]
    public void RandomPins_AreReadyForTheIndependentSimulator()
    {
        string? wanted = Environment.GetEnvironmentVariable("TERNARYSIM_VERILOG_CASES");
        string folder = string.IsNullOrEmpty(wanted) ? Directory.CreateTempSubdirectory("ternarysim-pins").FullName : wanted;
        try
        {
            foreach (bool fast in new[] { false, true })
            {
                VerilogPins pins = new VerilogPins(new CpuOptions(fast, fast));
                string target = Directory.CreateDirectory(Path.Combine(folder, fast ? "pinsfast" : "pinsripple")).FullName;
                foreach (TernarySim.Circuits.Export.VerilogFile file in pins.Export.Files)
                {
                    File.WriteAllText(Path.Combine(target, file.Name), file.Text);
                }
                File.WriteAllText(Path.Combine(target, "files.f"), string.Concat(pins.Export.Files.Select(f => f.Name + "\n")));
                File.WriteAllText(Path.Combine(target, "trace.v"), pins.Bench());
                for (int seed = 0; seed < (string.IsNullOrEmpty(wanted) ? 1 : 4); seed++)
                {
                    (string stimulus, string expected, int retired, int held) = pins.Run((fast ? 700 : 600) + seed);
                    File.WriteAllText(Path.Combine(target, $"{seed}.pins"), stimulus);
                    File.WriteAllText(Path.Combine(target, $"{seed}.expected"), expected);
                    Assert.True(retired > 50 && held > 10, $"{retired} instructions, {held} cycles on hold");
                }
            }
        }
        finally
        {
            if (string.IsNullOrEmpty(wanted))
            {
                Directory.Delete(folder, true);
            }
        }
    }

    private static int Combination(int bits)
    {
        return Enumerable.Range(0, 5).Sum(k => ((bits >> k) & 1) * T3.Pow3(k));
    }

    /// <summary>A chaos program starts from a loaded state; from a reset the first instructions have to make one.</summary>
    private static TestMemory Chaos(int seed)
    {
        ChaosProgram program = new ChaosProgram(seed);
        ProgramWriter writer = new ProgramWriter(program.Image);
        writer.Mov(Reg.A, ProgramWriter.Rom + 1458).Special(Op.Mts, Reg.A, SpecialReg.Ivec).Mov(Reg.SP, 40_000).Mov(Reg.FP, 39_990).Mov(Reg.X, 40_729);
        writer.Mov(Reg.Y, -797_161).Mov(Reg.B, 797_161).Mov(Reg.C, ProgramWriter.Rom + 500).Mov(Reg.D, T3.WordMax).Mov(Reg.E, -T3.WordMax);
        return program.Image;
    }

    /// <summary>MUL, MULH, DIV and MOD of the largest and smallest numbers with the flags, and words across the ends of every memory.</summary>
    private static TestMemory Extremes()
    {
        TestMemory memory = new TestMemory();
        ProgramWriter writer = new ProgramWriter(memory);
        writer.Mov(Reg.SP, 60_000).Mov(Reg.Y, 40_001);
        (int, int)[] pairs =
        [
            (T3.WordMax, T3.WordMax), (-T3.WordMax, T3.WordMax), (T3.WordMax, -1), (-T3.WordMax, 2), (1, T3.WordMax), (T3.WordMax, T3.WordMax - 1), (0, -T3.WordMax), (T3.WordMax, 19683),
        ];
        foreach ((int a, int b) in pairs)
        {
            writer.Mov(Reg.A, a).Mov(Reg.B, b);
            foreach (Op op in new[] { Op.Mul, Op.Mulh, Op.Div, Op.Mod })
            {
                writer.R(Op.Mov, Reg.C, Reg.A).R(op, Reg.C, Reg.B).Special(Op.Mfs, Reg.D, SpecialReg.Flags).R(Op.Stp, Reg.C, Reg.Y).R(Op.Stp, Reg.D, Reg.Y);
            }
        }
        writer.Mov(Reg.D, 123_456_789);
        foreach (int edge in new[] { 797_160, 797_161, -797_161, -797_162, T3.WordMax, -T3.WordMax, 0, -1, 364, 365 })
        {
            writer.L(Op.Sta, Reg.D, Reg.A, edge).L(Op.Lda, Reg.E, Reg.A, edge).R(Op.Stp, Reg.E, Reg.Y).L(Op.Ldta, Reg.E, Reg.A, edge).R(Op.Sttp, Reg.E, Reg.Y);
        }
        writer.Halt();
        writer.Finish();
        return memory;
    }
}
