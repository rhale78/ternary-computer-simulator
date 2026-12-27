using System.Text;
using TernarySim.Isa;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.C;

namespace TernarySim.Toolchain.Tests.C;

/// <summary>Compiles, assembles and runs a C program on the test interpreter.</summary>
internal static class CProgram
{
    /// <summary>Console output on port 99, an exit call, and nothing else.</summary>
    public const string Start = """
                .text
        _start: PUSH  B
                PUSH  A
                CALL  main
                MOV   B, A
                MOV   A, 1
                INT   33
        """;

    public const string Prelude = """
        void putc(int c) { __out(99, c); }
        void puts(char *s) { while (*s) { putc(*s++); } }
        void putn(int n) {
            char digits[12];
            int i = 0;
            if (n < 0) { putc('-'); n = -n; }
            do { digits[i++] = '0' + n % 10; n /= 10; } while (n);
            while (i > 0) { putc(digits[--i]); }
        }
        void show(int n) { putn(n); putc(' '); }

        """;

    public sealed record Result(string Output, int ExitCode, long Instructions, string Assembly);

    public static CompilerOutput Compile(string text, bool optimize = true, IncludeLoader? include = null)
    {
        return TernCompiler.Compile(new SourceText("test.c", text), new CompilerOptions { Optimize = optimize, Include = include });
    }

    public static Result Run(string text, bool optimize, IncludeLoader? include = null, long limit = 50_000_000)
    {
        CompilerOutput compiled = Compile(text, optimize, include);
        Assert.True(compiled.Success, string.Join('\n', compiled.Diagnostics));
        return RunAssembly(compiled.Assembly, limit);
    }

    public static Result RunAssembly(string assembly, long limit = 50_000_000)
    {
        AssemblyOutput program = Assembler.Assemble([new SourceText("start.asm", Start), new SourceText("test.asm", assembly)], new AssemblerOptions());
        Assert.True(program.Success, string.Join('\n', program.Diagnostics) + "\n" + assembly);
        MiniCpu cpu = MiniCpu.Load(program.Program!, 1000, program.Symbols);
        StringBuilder output = new();
        cpu.InstructionLimit = limit;
        cpu.PortWrite = (port, value) =>
        {
            if (port == 99)
            {
                output.Append(char.ConvertFromUtf32(Math.Max(0, value)));
            }
        };
        cpu.PortRead = port => port * 3;
        cpu.Interrupt = (machine, number) =>
        {
            if (machine[Reg.A] == 1)
            {
                machine.Stop(machine[Reg.B]);
                return;
            }
            // A made-up system call that shows its arguments arrive in the right registers.
            machine[Reg.A] = machine[Reg.A] + (10 * machine[Reg.B]) + (100 * machine[Reg.C]) + (1000 * machine[Reg.D]) + (10000 * machine[Reg.E]);
        };
        try
        {
            int exit = cpu.Run();
            return new Result(output.ToString(), exit, cpu.Instructions, assembly);
        }
        catch (MiniCpuException error)
        {
            throw new MiniCpuException(error.Message + "\noutput: " + output + "\n" + assembly);
        }
    }

    /// <summary>Runs with and without optimisation and checks the output of both.</summary>
    public static void Expect(string expected, string text)
    {
        foreach (bool optimize in (bool[])[false, true])
        {
            Result result = Run(Prelude + text, optimize);
            Assert.True(expected == result.Output, $"optimize={optimize}\nexpected: {expected}\nactual:   {result.Output}\n{result.Assembly}");
        }
    }

    /// <summary>The body of main prints with show(); expected is compared after trimming.</summary>
    public static void ExpectMain(string expected, string body, string before = "")
    {
        Expect(expected + " ", before + "\nint main() {\n" + body + "\nreturn 0; }\n");
    }
}
