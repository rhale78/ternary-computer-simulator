using System.Text.RegularExpressions;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>The math chip U25 under TernDOS: programs share it without noticing, and go on without it.</summary>
public sealed class MathChipTests(ITestOutputHelper output)
{
    /// <summary>
    /// Every operator against the function of float.c that does the same without the chip. Each thread and each program has numbers of its own, so a register
    /// that somebody else has filled would show at once.
    /// </summary>
    private const string Source = """
        #include <stdio.h>
        #include <stdlib.h>
        #include <thread.h>
        #include <math.h>
        int __fadd(int a, int b); int __fsub(int a, int b); int __fmul(int a, int b); int __fdiv(int a, int b); int __ffrom(int n);
        int __fadd_soft(int a, int b); int __fsub_soft(int a, int b); int __fmul_soft(int a, int b); int __fdiv_soft(int a, int b);
        int wrong[5];
        int rounds;
        int number(int *seed) {
            *seed = *seed * 1597 + 51749;
            return __ffrom(*seed >> 3) + (*seed % 17) * 4782969;
        }
        int check(int *seed) {
            int a = number(seed);
            int b = number(seed);
            return (__fadd(a, b) != __fadd_soft(a, b)) + (__fsub(a, b) != __fsub_soft(a, b)) + (__fmul(a, b) != __fmul_soft(a, b)) + (__fdiv(a, b) != __fdiv_soft(a, b));
        }
        int work(void *argument) {
            int me = (int)argument;
            int seed = me * 7919;
            for (int i = 0; i < rounds; i++) { wrong[me] += check(&seed); }
            return 0;
        }
        int main(int argc, char **argv) {
            int threads[4];
            int first = atoi(argv[1]);
            rounds = atoi(argv[2]);
            for (int i = 0; i < 4; i++) { threads[i] = thread_start(work, (void *)(first + i)); }
            for (int i = 0; i < 4; i++) { thread_join(threads[i]); }
            printf("%s: %d wrong, chip %d\n", argv[3], wrong[first] + wrong[first + 1] + wrong[first + 2] + wrong[first + 3], math_chip(1));
            return 0;
        }
        """;

    [Fact]
    public void Four_threads_never_see_the_numbers_of_each_other()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\BIN\SUMS.EXE", Source));
        Assert.Contains("one: 0 wrong, chip 1", system.Run("sums 0 3000 one", 2_000_000_000));
    }

    [Fact]
    public void Two_programs_share_the_chip()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\BIN\SUMS.EXE", Source));
        system.Session.Type("cls\nsums 1 4000 back &\nsums 0 4000 front\n");
        // Both lines to their ends, not only their beginnings.
        Assert.True(system.Session.RunUntil(s => s.Screen.Split(" wrong, chip ").Length > 2, 4_000_000_000), system.Screen);
        system.Session.RunFor(100_000);
        output.WriteLine(system.Screen);
        Assert.Contains("back: 0 wrong, chip 1", system.Screen);
        Assert.Contains("front: 0 wrong, chip 1", system.Screen);
    }

    /// <summary>The chip leaves its socket and comes back while the program calculates.</summary>
    [Fact]
    public void A_program_goes_on_when_the_chip_is_taken_out()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\BIN\SUMS.EXE", Source));
        system.Session.Type("cls\nsums 0 3000 one\n");
        for (int i = 0; i < 400; i++)
        {
            system.Session.RunFor(30_011);
            for (int k = 0; k < 1000 && system.Session.Computer.Cpu.I <= 0; k++)
            {
                system.Session.RunFor(7);           // not in the middle of an order; the server waits for that, too
            }
            system.Session.Computer.HasMathChip = i % 2 == 1;
        }
        system.Expect("one: 0 wrong, chip", 2_000_000_000);
        Assert.Contains("one: 0 wrong, chip 0", system.Screen.Replace("chip 1", "chip 0"));
    }

    /// <summary>A trap without an order must not give away what the program before has calculated.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    [InlineData(-27)]
    public void A_trap_without_an_order_gives_nothing_away(int order)
    {
        ShellSystem system = ShellSystem.Boot(
            (@"C:\BIN\FIRST.EXE", "int main(int argc, char **argv) { float x = argc; x = x * 7; return x > 100; }"),
            (@"C:\BIN\SPY.EXE", """
                #include <stdio.h>
                int result = 5; int status = 5; int order = ORDER;
                int main(void) {
                    asm("LD A, [result]\n LD B, [result]\n LD C, [order]\n INT 34\n ST [result], A\n ST [status], C");
                    printf("result %d status %d\n", result, status);
                    return 0;
                }
                """.Replace("ORDER", order.ToString())));
        system.Run("first");
        Assert.NotEqual(0, system.Session.Computer.MathChip.State.Result);
        Assert.Contains("result 0 status 0", system.Run("spy"));
    }

    [Fact]
    public void Without_the_chip_the_same_program_calculates_by_itself()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\BIN\SUMS.EXE", Source));
        system.Session.Computer.HasMathChip = false;
        Assert.Contains("one: 0 wrong, chip 0", system.Run("sums 0 500 one", 2_000_000_000));
    }

    /// <summary>The chip is worth its call for all four operators, with the call. This is why the library uses it.</summary>
    [Fact]
    public void The_sample_compares_both_ways()
    {
        ShellSystem system = ShellSystem.BootAsShipped();
        string text = system.Run("floats /t", 2_000_000_000);
        output.WriteLine(text);
        foreach (string row in (string[])["a + b", "a - b", "a * b", "a / b"])
        {
            Match match = Regex.Match(text, Regex.Escape(row) + @" +(\d+) +(\d+)");
            Assert.True(match.Success && int.Parse(match.Groups[1].Value) < int.Parse(match.Groups[2].Value), row + "\n" + text);
        }
        Assert.Contains("the same in every trit", text);
        system.Session.Computer.HasMathChip = false;
        text = system.Run("floats /t", 2_000_000_000);
        output.WriteLine(text);
        Assert.Matches(@"a / b +- +\d+", text);
        Assert.Contains("The socket of the math chip is empty", text);
    }
}
