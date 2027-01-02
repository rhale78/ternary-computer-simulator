using System.Diagnostics;
using System.Globalization;
using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.Cli;

/// <summary>tern bench: the same small program on every engine, timed on this computer.</summary>
internal static class BenchCommand
{
    public const string Usage =
        """
        tern bench [--seconds n]
        tern bench --sizes [--texts docs/numbers.json]

          Runs a loop of arithmetic, memory, branches and calls on every engine for n seconds each (default 2)
          and prints instructions and clock cycles per second of real time.
          --sizes  counts gates and transistors of the eight boards instead, and how fast their clock may be
          --texts  writes the numbers that the texts mention into this file; node tools/numbers.mjs
                   puts them into the texts
        """;

    private const int LoadAddress = 1000;
    private const int StackTop = 60_000;

    private const string Program =
        """
        _start: MOV   E, 0
        again:  MOV   D, 0
                MOV   X, table
                MOV   C, 500
        fill:   MOV   A, C
                MUL   A, 7
                ADD   D, A
                ST    [X], A
                LD    B, [X]
                ADD   B, D
                ADD   X, 2
                CMP   B, 0
                JLT   skip
                SUB   D, B
        skip:   DJNZ  C, fill
                CALL  leaf
                JMP   again
        leaf:   PUSH  D
                ADD   E, 1
                POP   D
                RET
                .bss
        table:  .space 1000
        """;

    public static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter errors)
    {
        CommandArguments parsed = CommandArguments.Parse(arguments, ["--sizes"], ["--seconds", "--texts"]).Expect(0, 0);
        if (parsed.Has("--sizes"))
        {
            if (parsed.Value("--texts") is string file)
            {
                output.WriteLine($"{file}: {BoardSizes.Write(file)} numbers. node tools/numbers.mjs puts them into the texts.");
                return 0;
            }
            BoardSizes.Print(output);
            return 0;
        }
        double seconds = 2;
        if (parsed.Value("--seconds") is string text
            && (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) || seconds is not (> 0 and <= 600)))
        {
            throw new UsageException($"--seconds needs a number up to 600, not '{text}'.");
        }

        output.WriteLine($"{"engine",-34} {"instructions/s",16} {"cycles/s",16} {"cycles/instr",13}");
        Fast("fast, exact timing", true, seconds, output);
        Fast("fast, simple timing", false, seconds, output);
        CircuitBench.Run(seconds, output);
        return 0;
    }

    /// <summary>A computer with the loop in memory and the CPU at its start.</summary>
    public static Computer Prepare()
    {
        AssemblyOutput assembled = Assembler.Assemble([new SourceText("bench.asm", Program)], new AssemblerOptions { AbsoluteBase = LoadAddress });
        if (!assembled.Success || assembled.Program is null)
        {
            throw new InvalidDataException(string.Join(Environment.NewLine, assembled.Diagnostics));
        }
        Computer computer = new(new ComputerOptions());
        computer.Reset();
        for (int i = 0; i < assembled.Program.Image.Length; i++)
        {
            computer.Memory.WriteTryte(LoadAddress + i, assembled.Program.Image[i]);
        }
        computer.Cpu.Pc = LoadAddress + assembled.Program.EntryOffset;
        computer.Cpu.Registers[0] = StackTop;
        return computer;
    }

    /// <summary>Calls a slice of work until the time is up and prints the speed.</summary>
    public static void Measure(string name, double seconds, CpuState cpu, Action slice, TextWriter output)
    {
        // One slice first, so that the just-in-time compiler is not part of the result.
        slice();
        long cycles = cpu.Cycles;
        long instructions = cpu.Instructions;
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds < seconds)
        {
            slice();
        }
        double elapsed = watch.Elapsed.TotalSeconds;
        Print(name, (cpu.Instructions - instructions) / elapsed, (cpu.Cycles - cycles) / elapsed, output);
    }

    public static void Print(string name, double instructionRate, double cycleRate, TextWriter output)
    {
        string ratio = instructionRate > 0 ? (cycleRate / instructionRate).ToString("F2", CultureInfo.InvariantCulture) : "-";
        output.WriteLine($"{name,-34} {instructionRate,16:N0} {cycleRate,16:N0} {ratio,13}");
    }

    private static void Fast(string name, bool exact, double seconds, TextWriter output)
    {
        Computer computer = Prepare();
        FastEngine engine = new(computer) { ExactTiming = exact };
        Measure(name, seconds, computer.Cpu, () =>
        {
            StopReason reason = engine.Run(1_000_000);
            if (reason != StopReason.Budget)
            {
                throw new InvalidDataException($"The benchmark stopped: {reason}.");
            }
        }, output);
    }
}
