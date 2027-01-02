using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>The programs of the course "Making programs fast" (docs/courses/optimization/code) give the right answers, and the story they tell is still true.</summary>
public sealed class CourseProgramTests(ITestOutputHelper log)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Each_level_of_the_checksum_is_right_and_faster(bool faster)
    {
        string shown = Run("crc", faster, "crcfast.asm");
        Assert.Equal(6, shown.Split("the sum is ff1135cc").Length - 1);
        double[] levels = [.. new[] { "1 textbook", "2 one bit", "3 a table", "4 the same", "5 in assembly", "6 with the chip" }.Select(name => Cycles(shown, name))];
        // With -O2 the compiler is a little better than the assembly of level 5; the texts say so.
        Assert.True(levels[0] > 10 * levels[1] && levels[1] > 5 * levels[2] && levels[2] > levels[3] && levels[3] < 1.1 * levels[4] && levels[4] > 1.5 * levels[5], shown);
    }

    [Theory]
    [InlineData("algorithm", "found 100", "one after the other", "sorted, always", "a table, the place")]
    [InlineData("loops", "the sum is 159400", "a function for each", "no function", "a pointer", "the sum in a local", "four in a round  ", "four in a round, loads")]
    [InlineData("memory", "", "column by column", "row by row", "the same row")]
    [InlineData("calls", "100 lines", "a system call", "getc", "turn by 7 bits, chip", "add, chip", "add, program", "one call, and")]
    [InlineData("arithmetic", "", "i / d", "i / 10", "i / 9", "i * 10", "i * 9", "nothing but")]
    public void The_slower_way_is_still_the_slower_one(string program, string result, params string[] slowestFirst)
    {
        string shown = Run(program, false);
        Assert.Contains(result, shown);
        double[] cycles = [.. slowestFirst.Select(name => Cycles(shown, name))];
        if (program == "calls")
        {
            // Two tables in one program: reading a file, and one calculation.
            Assert.True(cycles[0] > 10 * cycles[1] && cycles[1] > cycles[5] && cycles[3] > 3 * cycles[4], shown);
            return;
        }
        Assert.Equal(cycles.OrderDescending(), cycles);
    }

    private static double Cycles(string shown, string name)
    {
        string line = shown.Split('\n').First(text => text.StartsWith(name, StringComparison.Ordinal));
        return double.Parse(line[(line.LastIndexOf(' ') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
    }

    private string Run(string program, bool faster, params string[] more)
    {
        string folder = Path.Combine(LibraryHost.OsFolder, "..", "docs", "courses", "optimization", "code");
        SourceText Source(string name)
        {
            return new SourceText(name, File.ReadAllText(Path.Combine(folder, name)));
        }
        AssemblyOutput built = ProgramBuilder.Build([Source(program + ".c"), .. more.Select(Source)], Path.Combine(LibraryHost.OsFolder, "lib"),
            new AssemblerOptions { Include = (name, _) => name == "measure.h" ? Source(name) : null }, faster: faster);
        Assert.True(built.Success, string.Join('\n', built.Diagnostics));
        string shown = ShellSystem.BootWithProgram(@"C:\T\X.EXE", built).Run(@"t\x", 1_000_000_000);
        log.WriteLine(shown);
        return shown;
    }
}
