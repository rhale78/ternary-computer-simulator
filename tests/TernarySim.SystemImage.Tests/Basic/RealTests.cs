using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using TernarySim.Machine;
using TernarySim.Storage;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Basic;

/// <summary>
/// The software floating point of BASIC, run inside the machine on numbers made by chance (RealCheck.c, fixed seed) and
/// compared with doubles, which have ten binary digits more.
/// </summary>
public sealed class RealTests(ITestOutputHelper output)
{
    /// <summary>Half a unit of the last trit, relative to the smallest mantissa: no format with 27 trits can do better.</summary>
    private const double Unit = 3.94e-13;

    private const int TextRoom = 28;

    private static readonly Lazy<Toolchain.Asm.AssemblyOutput> Check = new(() =>
    {
        string basic = Path.Combine(Shell.LibraryHost.OsFolder, "bin", "basic");
        string[] files = [Path.Combine(BasicSystem.TestFolder, "RealCheck.c"), .. new[] { "decimal.c", "real.c", "series.c" }.Select(f => Path.Combine(basic, f))];
        Toolchain.Asm.AssemblyOutput program = SystemBuilder.BuildProgram(files, Path.Combine(Shell.LibraryHost.OsFolder, "lib"));
        Assert.True(program.Success, string.Join('\n', program.Diagnostics));
        return program;
    });

    private static double Real(MemorySystem memory, int address)
    {
        long high = Word(memory, address);
        long mantissa = (high * 19683) + memory.ReadTryte(address + 2);
        return mantissa / Math.Pow(3, 26) * Math.Pow(3, memory.ReadTryte(address + 3));
    }

    private static int Word(MemorySystem memory, int address)
    {
        return memory.ReadTryte(address) + (19683 * memory.ReadTryte(address + 1));
    }

    /// <summary>The error of a sum in units, without any rounding of our own: doubles are too short when most digits cancel out.</summary>
    private static double SumError(MemorySystem memory, int address, int sign)
    {
        int[] exponents = [.. Enumerable.Range(0, 3).Select(i => memory.ReadTryte(address + (4 * i) + 3))];
        BigInteger[] parts = [.. Enumerable.Range(0, 3).Select(i => ((BigInteger)Word(memory, address + (4 * i)) * 19683) + memory.ReadTryte(address + (4 * i) + 2))];
        int lowest = Enumerable.Range(0, 3).Where(i => !parts[i].IsZero).Select(i => exponents[i]).DefaultIfEmpty(0).Min();
        BigInteger Scaled(int i) => parts[i].IsZero ? 0 : parts[i] * BigInteger.Pow(3, exponents[i] - lowest);
        BigInteger sum = Scaled(0) + (sign * Scaled(1));
        BigInteger error = BigInteger.Abs(sum - Scaled(2));
        return error.IsZero ? 0 : sum.IsZero ? double.MaxValue : Math.Exp(BigInteger.Log(error) - BigInteger.Log(BigInteger.Abs(sum))) / Unit;
    }

    private static (MemorySystem Memory, int Address) Run(int kind, int count, ITestOutputHelper output)
    {
        BasicSystem system = BasicSystem.Boot(volume => SystemBuilder.InstallProgram(volume, @"C:\BIN\REAL.EXE", Check.Value));
        system.Session.Type($"CLS\nREAL {kind} {count}\n");
        system.Expect("ms.\n", 2_000_000_000);
        Match match = Regex.Match(system.Screen, @"ready (-?\d+) after (\d+) ms");
        output.WriteLine($"{kind}: {match.Groups[2].Value} ms for {count}");
        return (system.Session.Computer.Memory, int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// 25,000 cases for each of + - * / and 4,000 for each function. `allowed` is in units of the last trit; what the last
    /// trit of the arguments changes in the result (much, for a tangent near its pole) is allowed on top.
    /// </summary>
    [Theory]
    [InlineData(0, "+", 25000, 1.01)]
    [InlineData(1, "-", 25000, 1.01)]
    [InlineData(2, "*", 25000, 1.2)]
    [InlineData(3, "/", 25000, 1.2)]
    [InlineData(4, "SQR", 4000, 3)]
    [InlineData(5, "SIN", 4000, 6)]
    [InlineData(6, "COS", 4000, 6)]
    [InlineData(7, "TAN", 4000, 9)]
    [InlineData(8, "ATN", 4000, 6)]
    [InlineData(9, "EXP", 4000, 9)]
    [InlineData(10, "LOG", 4000, 9)]
    [InlineData(11, "^", 4000, 30)]
    [InlineData(12, "^ whole", 4000, 30)]
    public void Worst_error(int kind, string name, int count, double allowed)
    {
        (MemorySystem memory, int address) = Run(kind, count, output);
        double worst = 0;
        string where = string.Empty;
        for (int i = 0; i < count; i++)
        {
            double a = Real(memory, address + (12 * i));
            double b = Real(memory, address + (12 * i) + 4);
            double actual = Real(memory, address + (12 * i) + 8);
            (double expected, double sensitive) = kind switch
            {
                0 => (a + b, 0.0),
                1 => (a - b, 0.0),
                2 => (a * b, 0.0),
                3 => (a / b, 0.0),
                4 => (Math.Sqrt(a), 0.0),
                5 => (Math.Sin(a), Math.Abs(a * Math.Cos(a))),
                6 => (Math.Cos(a), Math.Abs(a * Math.Sin(a))),
                7 => (Math.Tan(a), Math.Abs(a * (1 + (Math.Tan(a) * Math.Tan(a))))),
                8 => (Math.Atan(a), 0.0),
                9 => (Math.Exp(a), Math.Abs(a * Math.Exp(a))),
                10 => (Math.Log(a), 0.0),
                _ => (Math.Pow(a, b), Math.Abs(b * Math.Log(Math.Abs(a)) * Math.Pow(a, b))),
            };
            double error = Math.Abs(actual - expected) / Unit;
            double scale = Math.Abs(expected) + sensitive;
            double units = scale == 0 ? error : error / scale;
            if (kind <= 1)
            {
                units = SumError(memory, address + (12 * i), kind == 0 ? 1 : -1);
            }
            if (units > worst)
            {
                worst = units;
                where = $"{name} of {a:R} and {b:R} is {expected:R}, not {actual:R}";
            }
        }
        output.WriteLine($"{name}: worst {worst:0.00} units = {worst * Unit:0.0e+0}. {where}");
        Assert.True(worst <= allowed, $"{worst:0.00} units: {where}");
    }

    [Fact]
    public void Printed_numbers_are_right_in_all_ten_digits_and_read_back()
    {
        const int Count = 3000;
        const int Each = 12 + TextRoom;
        (MemorySystem memory, int address) = Run(13, Count, output);
        for (int i = 0; i < Count; i++)
        {
            double value = Real(memory, address + (Each * i));
            double back = Real(memory, address + (Each * i) + 8);
            StringBuilder text = new();
            for (int at = address + (Each * i) + 12; memory.ReadTryte(at) != 0; at++)
            {
                text.Append((char)memory.ReadTryte(at));
            }
            double printed = double.Parse(text.ToString(), CultureInfo.InvariantCulture);
            Assert.True(Math.Abs(printed - value) <= 5.06e-10 * Math.Pow(10, Math.Floor(Math.Log10(Math.Abs(value)))), $"{value:R} is printed as {text}");
            // Powers of ten above 10^12 have more than 27 trits: two rounded factors and the division make up to 3 roundings.
            Assert.True(Math.Abs(back - printed) <= 3 * Unit * Math.Abs(printed), $"{text} is read as {back:R}");
        }
    }
}
