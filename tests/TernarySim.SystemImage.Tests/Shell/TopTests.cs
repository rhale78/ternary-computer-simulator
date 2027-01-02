using System.Text.RegularExpressions;

namespace TernarySim.SystemImage.Tests.Shell;

public sealed class TopTests
{
    private const string Spin = "int main(void) { for (;;) { } }";

    private static string Row(ShellSystem system, string name)
    {
        return system.Screen.Split('\n').Skip(5).FirstOrDefault(l => l.TrimEnd().EndsWith(" " + name, StringComparison.Ordinal)) ?? "";
    }

    [Fact]
    public void Top_shows_who_uses_the_processor_and_ends_it()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\SPIN.EXE", Spin));
        system.Run(@"\t\spin &");
        system.Session.Type("top\n");
        system.Expect("Processor");
        Assert.True(system.Session.RunUntil(_ => Regex.IsMatch(Row(system, "SPIN"), @" (9\d|100)\.\d "), 100_000_000), system.Screen);
        Assert.Matches(@"Processor .* (9\d|100)%", system.Screen);
        Assert.Matches(@"Memory .*\d+%", system.Screen);
        // The busiest one is the first, and chosen.
        system.Session.Type("k");
        system.Expect("End SPIN");
        system.Session.Type("n");
        system.Session.RunFor(10_000_000);
        Assert.NotEqual("", Row(system, "SPIN"));
        system.Session.Type("k");
        system.Expect("End SPIN");
        system.Session.Type("y");
        // 2027-01-01: this waited for a list without SPIN and saw one only while the screen was half drawn. Until its shell asks for it, a program stays there as ended.
        Assert.True(system.Session.RunUntil(_ => Row(system, "SPIN").Contains(" ended "), 100_000_000), system.Screen);
        Assert.True(system.Session.RunUntil(_ => Regex.IsMatch(system.Screen, @"Processor .* \d%"), 100_000_000), system.Screen);
        system.Session.Press(27);
        system.Expect(@"C:\>");
        Assert.DoesNotContain("Processor", system.Screen);
        Assert.Equal("0", system.Run("ps | find /c \"SPIN\""));
    }

    [Fact]
    public void Top_orders_helps_and_protects_the_system()
    {
        ShellSystem system = ShellSystem.Boot();
        system.Session.Type("top\n");
        system.Expect("COMMAND");
        system.Session.Type("n");
        system.Session.RunFor(10_000_000);
        string[] rows = [.. system.Screen.Split('\n').Skip(5).Where(l => Regex.IsMatch(l, @"^ +\d+ "))];
        int[] pids = [.. rows.Select(r => int.Parse(r.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0]))];
        Assert.Equal(pids.Order(), pids);
        system.Session.Press(36);
        system.Session.Type("k");
        system.Expect("belongs to the system");
        system.Session.Press(112 - 16);
        system.Expect("TOP [/seconds]");
        system.Session.Press(27);
        Assert.True(system.Session.RunUntil(_ => system.Screen.Contains("Esc leave"), 50_000_000), system.Screen);
        system.Session.Press('C', '\u0003', ctrl: true);
        Assert.True(system.Session.RunUntil(_ => system.Screen.TrimEnd().EndsWith(@"C:\>", StringComparison.Ordinal), 50_000_000), system.Screen);
        Assert.Contains("needs a screen", system.Run("top | more"));
        Assert.Contains("does not know", system.Run("top /x"));
    }
}
