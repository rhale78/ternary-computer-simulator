using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using TernarySim.Machine;
using TernarySim.Tests;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>The binary coprocessor as programs under TernDOS use it. BinaryLibraryTests looks at the same functions on a bare machine, where they calculate by software.</summary>
public sealed class BinaryChipLibraryTests(ITestOutputHelper output)
{
    private const string Head = "#include <stdio.h>\n#include <stdlib.h>\n#include <string.h>\n#include <dos.h>\n#include <bits.h>\n#include <binary.h>\n";

    private static string Run(string program)
    {
        return ShellSystem.Boot((@"C:\T\X.EXE", Head + program)).Run(@"t\x", 4_000_000_000).Trim();
    }

    private static string RunToFile(string program)
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\X.EXE", Head + program));
        Assert.Equal("", system.Run(@"t\x > t\out", 4_000_000_000));
        return system.CheckedVolume().ReadText(@"C:\T\OUT");
    }

    [Fact]
    public void Programs_calculate_with_32_bits()
    {
        Random random = new(27);
        List<uint> numbers = [0, 1, 0xFFFFFFFF, 0x80000000, 0xFFFF, 0x10000];
        while (numbers.Count < 50)
        {
            numbers.Add(BinaryOrders.Value(random));
        }
        StringBuilder want = new();
        for (int i = 0; i + 1 < numbers.Count; i++)
        {
            uint a = numbers[i];
            uint b = numbers[i + 1];
            int n = i % 33;
            uint[] all = [a + b, a - b, a * b, a & b, a | b, a ^ b, n == 32 ? 0 : a << n, n == 32 ? 0 : a >> n, BitOperations.RotateLeft(a, n), BitOperations.RotateRight(a, n),
                b == 0 ? uint.MaxValue : a / b, b == 0 ? a : a % b];
            want.Append(string.Concat(all.Select(x => x.ToString("x8", CultureInfo.InvariantCulture) + " "))).Append('\n');
        }
        string shown = RunToFile($$"""
            static const int data[] = { {{string.Join(", ", numbers.Select(x => $"{x & 0xFFFF}, {x >> 16}"))}} };
            static void show(const int *r) { printf("%04x%04x ", r[1], r[0]); }
            int main(void) {
                for (int i = 0; i < {{numbers.Count - 1}}; i++) {
                    const int *a = data + 2 * i, *b = a + 2;
                    int r[2], rest[2], n = i % 33;
                    u32_add(r, a, b); show(r);
                    u32_sub(r, a, b); show(r);
                    u32_mul(r, a, b); show(r);
                    u32_and(r, a, b); show(r);
                    u32_or(r, a, b); show(r);
                    r[0] = a[0]; r[1] = a[1];
                    u32_xor(r, r, b); show(r);
                    u32_shl(r, a, n); show(r);
                    u32_shr(r, a, n); show(r);
                    u32_rol(r, a, n); show(r);
                    u32_ror(r, a, n); show(r);
                    u32_div(r, rest, a, b); show(r); show(rest);
                    printf("\n");
                }
                return 0;
            }
            """);
        Assert.Equal(want.ToString(), shown);
    }

    /// <summary>Every order, with 32 bits and with whole numbers. A wrong order does nothing.</summary>
    [Fact]
    public void A_program_can_give_every_order()
    {
        Random random = new(28);
        StringBuilder rows = new();
        StringBuilder want = new();
        for (int i = 0; i < 240; i++)
        {
            int order = 1 + (i % BinaryDevice.Rotate);
            uint a = BinaryOrders.Value(random);
            uint b = BinaryOrders.Value(random);
            (uint A, uint? High, bool Carry, bool Overflow) expected = BinaryOrders.Expect(order, a, b, 0);
            int status = Math.Sign((int)expected.A) + (expected.Carry ? 3 : 0) + (expected.Overflow ? 9 : 0) - 27;
            rows.Append($"{order}, {a & 0xFFFF}, {a >> 16}, {b & 0xFFFF}, {b >> 16}, ");
            want.Append($"{order} {expected.A:x8} {(order is BinaryDevice.Multiply or BinaryDevice.Divide ? expected.High!.Value : b):x8} {status}\n");
            int x = random.Next(-131072, 131072);
            int y = order >= BinaryDevice.ShiftLeft ? random.Next(9) : random.Next(1, 1000);
            expected = BinaryOrders.Expect(order, (uint)x, (uint)y, 0);
            rows.Append($"{x}, {y}, ");
            want.Append(Math.Abs((long)(int)expected.A) > 193_710_244 ? "large\n" : $"{(int)expected.A}\n");
        }
        string shown = RunToFile($$"""
            static const int data[] = { {{rows}} };
            int main(void) {
                int r[2] = { 7, 8 }, upper[2] = { 9, 10 }, x = 11;
                for (const int *d = data; d < data + sizeof(data) / sizeof(int); d += 7) {
                    int status = u32_order(r, d + 1, d + 3, d[0], upper);
                    printf("%d %04x%04x %04x%04x %d\n", d[0], r[1], r[0], upper[1], upper[0], status);
                    x = d[5];
                    status = int_order(&x, d[6], d[0]);
                    if (__trit(status, 2)) printf("large\n"); else printf("%d\n", x);
                }
                r[0] = 7; r[1] = 8; x = 11;
                for (int order = -60; order < 60; order++) {
                    if (order >= 1 && order <= 13) continue;
                    if (u32_order(r, data, data, order, upper) || int_order(&x, 1, order) || r[0] != 7 || r[1] != 8 || x != 11) printf("order %d ", order);
                }
                return 0;
            }
            """);
        Assert.Equal(want.ToString(), shown);
    }

    /// <summary>All lengths around the pieces in which the kernel works, and bytes that are none.</summary>
    [Fact]
    public void A_checksum_comes_from_the_chip()
    {
        Random random = new(5);
        int[] lengths = [0, 1, 2, 3, 7, 8, 100, 161, 162, 163, 323, 324, 325, 1000, 1457];
        byte[] bytes = new byte[1500];
        random.NextBytes(bytes);
        string expected = string.Join("\n", lengths.Select(n => (~BinaryOrders.Crc(uint.MaxValue, bytes[3..(3 + n)])).ToString("x8", CultureInfo.InvariantCulture)))
            + "\n" + (~BinaryOrders.Crc(uint.MaxValue, bytes)).ToString("x8", CultureInfo.InvariantCulture);
        string shown = Run($$"""
            static char data[1500] = { {{string.Join(", ", bytes)}} };
            static const int lengths[] = { {{string.Join(", ", lengths)}} };
            int main(void) {
                int sum[2], kept;
                for (int i = 0; i < {{lengths.Length}}; i++) {
                    sum[0] = sum[1] = 0;
                    if (!bin_crc32(sum, data + 3, lengths[i])) printf("refused ");
                    printf("%04x%04x\n", sum[1], sum[0]);
                }
                sum[0] = sum[1] = 0;
                for (int at = 0, n; at < 1500; at += n) {
                    n = rand() % 50;
                    if (n > 1500 - at) n = 1500 - at;
                    bin_crc32(sum, data + at, n);
                }
                printf("%04x%04x\n", sum[1], sum[0]);
                for (int at = 0; at < 200; at += 7) for (int bad = -1; bad < 2; bad++) {
                    int before[2] = { 7, 9 };
                    kept = data[at];
                    data[at] = bad ? 128 + 128 * bad - (bad < 0) : 9841;
                    if (bin_crc32(before, data, 201) || before[0] != 7 || before[1] != 9) printf("took %d at %d\n", data[at], at);
                    data[at] = kept;
                }
                return 0;
            }
            """);
        Assert.Equal(expected, shown);
    }

    /// <summary>Two programs and the kernel use the one chip at the same time. Nobody gets a number of somebody else.</summary>
    [Fact]
    public void Programs_share_the_chip()
    {
        const string program = """
            int main(int argc, char **argv) {
                int seed = argc * 1000 + 1, wrong = 0, first[2], sum[2], a[2], b[2], r[2];
                static char data[301];
                for (int i = 0; i < 301; i++) data[i] = (i * 7 + argc * 31) % 256;
                first[0] = first[1] = 0;
                bin_crc32(first, data, 301);
                for (int i = 0; i < 300; i++) {
                    sum[0] = sum[1] = 0;
                    bin_crc32(sum, data, 301);
                    if (sum[0] != first[0] || sum[1] != first[1]) wrong++;
                    a[0] = seed; a[1] = i; b[0] = 3; b[1] = 0;
                    u32_mul(r, a, b);
                    if (r[0] != seed * 3 || r[1] != i * 3) wrong++;
                }
                printf("%d wrong %d\n", argc, wrong);
                return 0;
            }
            """;
        ShellSystem system = ShellSystem.Boot((@"C:\T\X.EXE", Head + program));
        system.Run(@"t\x one > t\one &");
        Assert.Contains("1 wrong 0", system.Run(@"t\x", 4_000_000_000));
        Assert.Contains("2 wrong 0", system.Run(@"type t\one", 4_000_000_000));
    }

    /// <summary>A long row of bytes takes the kernel seconds. Others run meanwhile, and Ctrl+C ends it.</summary>
    [Fact]
    public void A_long_checksum_leaves_time_for_others()
    {
        const string program = """
            int main(int argc, char **argv) {
                static char data[300000];
                int sum[2];
                if (argc > 1) {
                    for (int i = 0; i < 40; i++) { printf("%d ", i); fflush(stdout); dos_sleep(10); }
                    return 0;
                }
                printf("begin\n");
                fflush(stdout);
                for (;;) bin_crc32(sum, data, 300000);
            }
            """;
        ShellSystem system = ShellSystem.Boot((@"C:\T\X.EXE", Head + program));
        system.Session.Type("t\\x\n");
        system.Expect("begin");
        long start = system.Session.Computer.Cpu.Cycles;
        system.Session.Press('C', '\u0003', ctrl: true);
        Assert.True(system.Session.RunUntil(_ => system.Screen.TrimEnd().EndsWith(@"C:\>", StringComparison.Ordinal), 2_000_000), system.Screen);
        system.Run(@"t\x > nul &");
        string shown = system.Run(@"t\x count", 40_000_000);
        Assert.Contains("38 39", shown);
    }

    /// <summary>NOT needs only one number.</summary>
    [Fact]
    public void An_order_without_a_second_number_takes_NULL()
    {
        Assert.Equal("65535 65530 -28", Run("""
            int main(void) {
                int r[2], a[2] = { 0, 5 };
                int status = u32_order(r, a, NULL, U32_NOT, NULL);
                printf("%d %d %d", r[0], r[1], status);
                return 0;
            }
            """));
    }

    /// <summary>The kernel does not read for a program what the program may not read.</summary>
    [Fact]
    public void Nobody_gets_a_checksum_of_foreign_memory()
    {
        string shown = Run("""
            #include <sys.h>
            int main(void) {
                int sum[2] = { 1, 2 };
                char one = 0;
                printf("%d %d %d ", __syscall(SYS_CHECKSUM, (int)sum, 200000, 100, 0), __syscall(SYS_CHECKSUM, 200000, (int)&one, 1, 0), __syscall(SYS_CHECKSUM, (int)sum, (int)&one, -5, 0));
                printf("%d %d", sum[0], sum[1]);
                return 0;
            }
            """);
        Assert.Equal("-13 -13 -13 1 2", shown);
    }

    /// <summary>Cycles for a call, and for each byte. Each limit is about a sixth above what was measured on 2027-01-01.</summary>
    [Theory]
    [InlineData("u32_mul(r, a, b)", 1, 600)]
    [InlineData("u32_div(r, r + 2, a, b)", 1, 600)]
    [InlineData("bin_crc32(r, data, 1400)", 1400, 18)]
    public void The_chip_is_worth_the_way(string call, int parts, int most)
    {
        int times = parts == 1 ? 2000 : 100;
        string shown = Run($$"""
            static char data[1400];
            static int a[2] = { 51234, 1234 }, b[2] = { 99, 65535 }, r[4];
            int main(void) {
                int start;
                {{call}};
                start = dos_millis();
                for (int i = 0; i < {{times}}; i++) { {{call}}; }
                printf("=%d", dos_millis() - start);
                return 0;
            }
            """);
        double cycles = int.Parse(Regex.Match(shown, @"=(\d+)").Groups[1].Value) * 5000.0 / times / parts;
        output.WriteLine($"MEASURED {cycles,6:F1} {call}");
        Assert.True(cycles <= most, $"{call}: {cycles:F1} cycles, limit {most}");
    }
}
