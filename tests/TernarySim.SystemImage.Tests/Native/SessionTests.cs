using System.Text;
using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Shell;
using Xunit;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Native;

/// <summary>The compiler and the assembler at the prompt of the complete system, and how long they take there.</summary>
public class SessionTests(ITestOutputHelper log)
{
    private const long CyclesPerSecond = 5_000_000;

    /// <summary>Runs a command and gives its machine time; the prompt that comes back is part of it.</summary>
    private (string Output, long Cycles) Measure(ShellSystem system, string command)
    {
        long before = system.Session.Computer.Cpu.Cycles;
        string output = system.Run(command, 2_000_000_000);
        long cycles = system.Session.Computer.Cpu.Cycles - before;
        log.WriteLine($"{command}: {cycles} cycles, {(double)cycles / CyclesPerSecond:0.0} s");
        return (output, cycles);
    }

    [Fact]
    public void Hello_is_translated_and_runs()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\HELLO.C", "#include <stdio.h>\n\nint main(void)\n{\n    printf(\"Hello, %s! %d\\n\", \"world\", 42);\n    return 0;\n}\n"));
        system.Run(@"cd \t");
        (string output, long cycles) = Measure(system, "cc hello.c");
        Assert.Matches(@"^hello\.EXE: \d+ trytes$", output);
        Assert.True(cycles < 4 * CyclesPerSecond, $"{cycles} cycles");
        Assert.Equal("Hello, world! 42", system.Run("hello"));
        TfsVolume volume = system.CheckedVolume();
        Assert.True(volume.Exists(@"C:\T\HELLO.SYM"));
        Assert.False(volume.Exists(@"C:\T\HELLO.$$$"));
    }

    /// <summary>As ThreadTests has it for the compiler on the PC: large variables cannot jump over the page below the stack of a thread.</summary>
    [Fact]
    public void Large_local_variables_cannot_jump_over_the_end_of_the_stack()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\BIG.C", """
            #include <stdio.h>
            #include <string.h>
            #include <dos.h>
            #include <thread.h>
            int large(int n) { volatile char room[3000]; room[0] = n; return room[0]; }
            int calls(void *ticks) { dos_sleep((int)ticks); return large(7); }
            int below(void *nothing) { char mine[6000]; memset(mine, 0, 6000); dos_sleep(100); return mine[0]; }
            int main(void)
            {
                int t;
                printf("fits %d\n", thread_join(thread_start_with(calls, NULL, 3700)));
                t = thread_start_with(calls, (void *)20, 700);
                thread_start_with(below, NULL, 6700);
                printf("came back with %d\n", thread_join(t));
                return 0;
            }

            """));
        system.Run(@"cd \t");
        Assert.Matches(@"^big\.EXE: \d+ trytes$", system.Run("cc big.c", 2_000_000_000));
        string text = system.Run("big");
        Assert.Contains("fits 7", text);
        Assert.Contains("was stopped: stack overflow", text);
        Assert.DoesNotContain("came back", text);
    }

    [Fact]
    public void An_assembly_program_is_translated_and_runs()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\SEVEN.ASM", "_start: MOV A, 1\n MOV B, 7\n INT 33\n"));
        system.Run(@"cd \t");
        Assert.Equal("SEVEN.EXE: 6 trytes", system.Run("asm SEVEN.ASM"));
        system.Run("seven");
        Assert.Equal("SEVEN", system.Run("if errorlevel 7 echo SEVEN"));
    }

    [Fact]
    public void A_thousand_lines_take_less_than_twenty_seconds()
    {
        StringBuilder text = new("#include <stdio.h>\n#include <string.h>\n");
        int count = 0;
        while (text.ToString().Count(c => c == '\n') < 990)
        {
            count++;
            text.Append($$"""
                /* Counts the words of a line and adds up their lengths. */
                static int words{{count}}(const char *line, int *total)
                {
                    int count = 0;
                    int length = 0;
                    while (*line) {
                        while (*line == ' ') {
                            line++;
                        }
                        length = 0;
                        while (*line && *line != ' ') {
                            length++;
                            line++;
                        }
                        if (length > 0) {
                            count++;
                            *total += length * {{count}} + (count & 1);
                        }
                    }
                    return count;
                }


                """.Replace("\r", ""));
        }
        text.Append("int main(void)\n{\n    int total = 0;\n    int n = 0;\n");
        text.Append(string.Concat(Enumerable.Range(1, count).Select(i => $"    n += words{i}(\"the quick brown fox\", &total);\n")));
        text.Append("    printf(\"%d %d\\n\", n, total);\n    return 0;\n}\n");
        ShellSystem system = ShellSystem.Boot((@"C:\T\LONG.C", text.ToString()));
        system.Run(@"cd \t");
        (string output, long cycles) = Measure(system, "cc LONG.C");
        Assert.Matches(@"^LONG\.EXE: \d+ trytes$", output);
        Assert.True(cycles < 20 * CyclesPerSecond, $"{cycles} cycles");
        Assert.StartsWith($"{4 * count} ", system.Run("long"));
    }

    /// <summary>With the real file system of drive C and a real folder behind drive H.</summary>
    [Theory]
    [InlineData(@"C:\T")]
    [InlineData(@"H:\")]
    public void A_failed_build_keeps_the_program_that_was_there(string folder)
    {
        string shared = Directory.CreateTempSubdirectory("ternarysim-build-").FullName;
        try
        {
            using HostFolder host = new HostFolder(shared);
            ShellSystem system = ShellSystem.Boot(host, (@"C:\GOOD.ASM", "_start: MOV A, 1\n MOV B, 7\n INT 33\n"), (@"C:\BAD.ASM", "_start: JMP.I far\n.space 10000\nfar: NOP\n"),
                (@"C:\GOOD.C", "int main(void)\n{\n    return 5;\n}\n"), (@"C:\BAD.C", "int main(void)\n{\n    return nothing;\n}\n"));
            system.Run(folder[..2]);
            system.Run("cd " + folder);
            Assert.Equal("P.EXE: 6 trytes", system.Run(@"asm C:\GOOD.ASM -o P.EXE"));
            string before = system.Run("dir /b");
            Assert.Equal("P.EXE\nP.SYM", before);
            Assert.Contains("this form reaches", system.Run(@"asm C:\BAD.ASM -o P.EXE"));
            Assert.Contains("not declared", system.Run(@"cc C:\BAD.C -o P.EXE"));
            Assert.Contains("not declared", system.Run(@"cc C:\BAD.C -S -o P.SYM"));
            Assert.Equal(before, system.Run("dir /b"));
            Assert.Contains("_start", system.Run("type p.sym"));
            system.Run("p");
            Assert.Equal("SEVEN", system.Run("if errorlevel 7 echo SEVEN"));
            Assert.Contains("P.EXE: ", system.Run(@"cc C:\GOOD.C -o P.EXE"));
            Assert.Equal(before, system.Run("dir /b"));
            system.Run("p");
            Assert.Equal("", system.Run("if errorlevel 6 echo SEVEN"));
            Assert.Equal("FIVE", system.Run("if errorlevel 5 echo FIVE"));
            system.CheckedVolume();
        }
        finally
        {
            Directory.Delete(shared, true);
        }
    }

    [Fact]
    public void Mistakes_are_listed_and_the_exit_code_is_one()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\BAD.C", "int main(void)\n{\n    return nothing;\n}\n"));
        system.Run(@"cd \t");
        Assert.Equal("BAD.C(3): error: 'nothing' is not declared", system.Run("cc BAD.C"));
        system.Run("cc BAD.C");
        Assert.Equal("failed", system.Run("if errorlevel 1 echo failed"));
    }
}
