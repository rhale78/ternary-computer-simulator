using System.Text;
using TernarySim.Isa;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.C;
using TernarySim.Toolchain.Formats;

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

    /// <summary>
    /// -O0, the ordinary level, -O2, and -O2 with much longer functions written where they are called. Then the same as the code of a shared library,
    /// with the variables far away from it.
    /// </summary>
    public static readonly (bool Optimize, int Inline, bool Shared)[] Levels = [(false, 0, false), (true, 0, false), (true, 8, false), (true, 60, false), (false, 0, true), (true, 0, true), (true, 8, true)];

    private const string Library = "T";

    public sealed record Result(string Output, int ExitCode, long Instructions, string Assembly);

    /// <param name="text">The source.</param>
    /// <param name="optimize">False is -O0.</param>
    /// <param name="include">Finds other files.</param>
    /// <param name="inline">0 is the ordinary level. Any other number is -O2, and how long a function may be to be written where it is called.</param>
    public static CompilerOutput Compile(string text, bool optimize = true, IncludeLoader? include = null, int inline = 0, bool shared = false)
    {
        return TernCompiler.Compile(new SourceText("test.c", text), new CompilerOptions { Optimize = optimize, Include = include, Faster = inline > 0, InlineSize = inline, Library = shared ? Library : null });
    }

    public static Result Run(string text, bool optimize, IncludeLoader? include = null, long limit = 50_000_000, int inline = 0, bool shared = false)
    {
        CompilerOutput compiled = Compile(text, optimize, include, inline, shared);
        Assert.True(compiled.Success, string.Join('\n', compiled.Diagnostics));
        return RunAssembly(compiled.Assembly, limit, shared);
    }

    public static Result RunAssembly(string assembly, long limit = 50_000_000, bool shared = false)
    {
        List<SourceText> sources = [new SourceText("start.asm", Start), new SourceText("test.asm", assembly)];
        if (shared)
        {
            sources.Insert(0, new SourceText("names.asm", SharedNames.Source(Library)));
        }
        AssemblyOutput program = Assembler.Assemble(sources, new AssemblerOptions { IsLibrary = shared });
        Assert.True(program.Success, string.Join('\n', program.Diagnostics) + "\n" + assembly);
        MiniCpu cpu = shared ? MiniCpu.LoadApart(program.Program!, 1000, -300_000) : MiniCpu.Load(program.Program!, 1000, program.Symbols);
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
    /// <param name="expected">What it prints.</param>
    /// <param name="text">The program.</param>
    /// <param name="library">False when it cannot be the code of a library, because asm() names a variable.</param>
    public static void Expect(string expected, string text, bool library = true)
    {
        foreach ((bool optimize, int inline, bool shared) in Levels.Where(level => library || !level.Shared))
        {
            Result result = Run(Prelude + text, optimize, inline: inline, shared: shared);
            Assert.True(expected == result.Output, $"optimize={optimize} inline={inline} shared={shared}\nexpected: {expected}\nactual:   {result.Output}\n{result.Assembly}");
        }
    }

    /// <summary>The body of main prints with show(); expected is compared after trimming.</summary>
    public static void ExpectMain(string expected, string body, string before = "", bool library = true)
    {
        Expect(expected + " ", before + "\nint main() {\n" + body + "\nreturn 0; }\n", library);
    }
}
