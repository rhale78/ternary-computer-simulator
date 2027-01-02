using System.Text.RegularExpressions;
using TernarySim.SystemImage.Tests.Shell;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>Three characters of six trits in a word, and the sum over a block (os/lib/netcheck.asm).</summary>
public sealed class SmallCharacterTests(ITestOutputHelper output)
{
    private const string Head = """
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        #include <dos.h>
        int __net_pack(char *to, const char *from, int groups);
        void __net_unpack(char *to, const char *from, int groups);
        int __net_sum(int a, int b, const char *data, int count);
        int __net_check(int check, const char *data, int count);
        static char a[532], b[400], c[540];

        """;

    private static string Run(string body)
    {
        return ShellSystem.Boot((@"C:\T\X.EXE", Head + "int main(void)\n{\n" + body + "\nreturn 0;\n}\n")).Run(@"t\x", 1_000_000_000).Trim();
    }

    [Fact]
    public void What_is_packed_comes_out_again_and_stays_in_its_room()
    {
        Assert.Equal("0 wrong", Run("""
            int wrong = 0;
            srand(3);
            for (int groups = 1; groups <= 88; groups++) {
                for (int i = 0; i < 532; i++) a[i] = rand() % 729 - 364;
                a[groups * 6 - 1] = groups % 2 ? 364 : -364;
                memset(b, 7777, 400);
                memset(c, 7777, 540);
                if (!__net_pack(b, a, groups) || b[groups * 4] != 7777) wrong++;
                __net_unpack(c, b, groups);
                if (memcmp(a, c, groups * 6) || c[groups * 6] != 7777) wrong++;
            }
            printf("%d wrong", wrong);
            """));
    }

    [Fact]
    public void Only_six_trits_fit()
    {
        Assert.Equal("0 wrong", Run("""
            static const int large[] = { 365, -365, 729, -729, 9841, -9841, 9477, -9477, 3000, -3000 };
            int wrong = 0;
            for (int i = 0; i < 18; i++) {
                for (int k = 0; k < 10; k++) {
                    for (int n = 0; n < 18; n++) a[n] = k % 3 * 364 - 364;
                    if (!__net_pack(b, a, 3)) wrong++;
                    a[i] = large[k];
                    if (__net_pack(b, a, 3)) wrong++;
                }
            }
            printf("%d wrong", wrong);
            """));
    }

    /// <summary>
    /// One tryte changed or one less at the end: the sum is always another one. Of 9,000 exchanges of two trytes it misses one: with 18 trits
    /// that cannot be avoided when the difference of the two and their distance are both divisible by high powers of three.
    /// </summary>
    [Fact]
    public void The_sum_notices_every_small_change()
    {
        string shown = Run("""
            int missed = 0, swaps = 0, all = 0, good;
            srand(5);
            for (int count = 1; count < 360; count += 7) {
                for (int i = 0; i < count; i++) a[i] = rand() % 19683 - 9841;
                good = __net_sum(4, 5, a, count);
                for (int i = 0; i < count; i++) {
                    char old = a[i], other = a[(i * 5 + 3) % count];
                    a[i] += 1 + rand() % 19681;
                    missed += __net_sum(4, 5, a, count) == good;
                    a[i] = other;
                    a[(i * 5 + 3) % count] = old;
                    all += other != old;
                    swaps += other != old && __net_sum(4, 5, a, count) == good;
                    a[(i * 5 + 3) % count] = other;
                    a[i] = old;
                }
                a[count - 1] |= 1;
                missed += __net_sum(4, 5, a, count) == __net_sum(4, 5, a, count - 1);
            }
            printf("%d missed, %d of %d exchanges", missed, swaps, all);
            """);
        output.WriteLine($"MEASURED {shown}");
        Assert.Matches(@"^0 missed, [01] of \d{4} exchanges$", shown);
    }

    [Theory]
    [InlineData("__net_pack(b, a, 88)", 528, 6)]
    [InlineData("__net_unpack(c, b, 88)", 528, 6)]
    [InlineData("__net_sum(1, 2, a, 352)", 352, 4)]
    public void Each_costs_a_few_cycles(string call, int trytes, int most)
    {
        string shown = Run($"int start = dos_millis();\nfor (int i = 0; i < 2000; i++) {call};\nprintf(\"%d ms\", dos_millis() - start);");
        double cycles = double.Parse(Regex.Match(shown, @"\d+").Value) * 5000 / 2000 / trytes;
        output.WriteLine($"MEASURED {call}: {cycles:F2} cycles a tryte");
        Assert.InRange(cycles, 0.5, most);
    }
}
