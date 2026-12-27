using System.Globalization;
using System.Text.RegularExpressions;

namespace TernarySim.SystemImage.Tests.Shell;

public sealed class BenchTests
{
    private static double[] Numbers(string text, string row)
    {
        string? line = text.Split('\n').FirstOrDefault(l => l.Contains(row, StringComparison.Ordinal));
        Assert.True(line != null, $"{row} is not in\n{text}");
        return [.. Regex.Matches(line[(line.IndexOf(row, StringComparison.Ordinal) + row.Length)..].Replace(",", ""), @"\d+(\.\d+)?").Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture))];
    }

    [Fact]
    public void Measures_what_the_processor_is_said_to_need()
    {
        ShellSystem system = ShellSystem.Boot();
        int before = system.Session.Computer.Cpu.Cfg;
        system.Run("bench cpu memory > \\b.txt", 1_000_000_000);
        Assert.Equal(before, system.Session.Computer.Cpu.Cfg);
        string text = system.CheckedVolume().ReadText(@"C:\B.TXT");
        Assert.Contains("Switched off: nothing", text);
        double[] sum = Numbers(text, "sum, needs the last one");
        Assert.InRange(sum[0], 0.98, 1.05);
        Assert.InRange(Numbers(text, "multiply")[0], 19.5, 20.5);
        Assert.InRange(Numbers(text, "divide")[0], 19.5, 20.5);
        // The word comes one cycle too late for the instruction behind it.
        Assert.InRange(Numbers(text, "load and use it at once")[0] - Numbers(text, "load a word")[0], 0.4, 0.6);
        foreach (string row in (string[])["sum, needs", "load a word", "store a word", "branch, always", "branch, by", "call and"])
        {
            double[] four = Numbers(text, row);
            Assert.True(four[0] < four[1] && four[0] < four[2] && four[1] <= four[3] && four[2] <= four[3], row + "\n" + text);
        }
        Assert.True(Numbers(text, "again and again")[0] < Numbers(text, "read 19,683 trytes")[0], text);
        Assert.InRange(Numbers(text, "copy them with the block mover")[0], 2.0, 2.7);
        Assert.All(text.Split('\n'), l => Assert.True(l.Length < 80, l));
    }

    [Fact]
    public void Disk_and_screen_leave_nothing_behind()
    {
        ShellSystem system = ShellSystem.Boot();
        int free = system.CheckedVolume().FreeSectors;
        system.Session.Type("bench disk screen\n");
        Assert.True(system.Session.RunUntil(s => Regex.IsMatch(s.Screen, @"print a line and scroll +\d+ a second\s+C:"), 1_000_000_000), system.Screen);
        string text = system.Screen;
        Assert.StartsWith("TERN-1 with", text.TrimStart());
        Assert.True(Numbers(text, "write a file")[^1] > 1000, text);
        Assert.True(Numbers(text, "read all of")[^1] > 1000, text);
        Assert.True(Numbers(text, "fill the whole page")[0] > 10, text);
        Assert.True(Numbers(text, "print a line")[0] > 10, text);
        Assert.Equal(free, system.CheckedVolume().FreeSectors);
        Assert.Contains("does not know", system.Run("bench speed"));
        Assert.Contains("no screen", system.Run("bench screen | more"));
    }

    [Fact]
    public void A_full_disk_is_said()
    {
        ShellSystem system = ShellSystem.Boot(v => v.WriteFile(@"C:\FILL", new short[(v.FreeSectors - 20) * 729]));
        Assert.Contains("disk is full", system.Run("bench disk"));
        Assert.Equal("1", system.Run("echo %errorlevel%"));
        Assert.DoesNotContain(system.CheckedVolume().List(@"C:\"), e => e.Name.Contains("BENCH", StringComparison.OrdinalIgnoreCase));
    }
}
