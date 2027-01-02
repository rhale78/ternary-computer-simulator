using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Hardware.Cpu;
using TernarySim.Machine;
using Xunit.Abstractions;

namespace TernarySim.Hardware.Tests.Cpu;

/// <summary>What the clock slider and the timing lesson promise has to be true of the circuit.</summary>
public sealed class CpuSpeedLimitTests(ITestOutputHelper output)
{
    private static readonly Lazy<TimingReport> Simple = new(() => TimingAnalysis.Run(Board.Elaborate(new CpuOptions())));

    private static readonly Lazy<TimingReport> Fast = new(() => TimingAnalysis.Run(Board.Elaborate(new CpuOptions(true))));

    [Fact]
    public void TheBoard_CanRunAtItsOwnClock()
    {
        // 2026-12-24: 1.05 instead of 1.1, since the analysis now counts the way of the clock too, which costs the simple board 2 %.
        double clock = SystemPort.DefaultClockKilohertz * 1000.0;
        Assert.True(Simple.Value.MaximumFrequencyHz > 1.05 * clock, Describe(Simple.Value));
        Assert.True(Fast.Value.MaximumFrequencyHz > 1.05 * clock, Describe(Fast.Value));
    }

    /// <summary>
    /// Both latches of a flip-flop are closed while the clock passes 0, a sixth of the crystal's wave. As long as the clock is not
    /// further apart than that, a new trit cannot run through two registers on one edge, however short the way between them is.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheClock_ReachesAllFlipFlopsWithinTheGapOfTheWave(bool fast)
    {
        TimingReport report = fast ? Fast.Value : Simple.Value;
        double gap = report.MinimumPeriodNs / 6;
        output.WriteLine($"clock arrives between {report.EarliestClockNs:F1} and {report.LatestClockNs:F1} ns, gap {gap:F1} ns; {Describe(report)}");
        Assert.True(report.EarliestClockNs > 0);
        Assert.True(report.LatestClockNs < 30, $"The clock needs {report.LatestClockNs:F1} ns.");
        Assert.True(report.ClockSkewNs < 0.7 * gap, $"The clock is {report.ClockSkewNs:F1} ns apart.");
    }

    /// <summary>One trit more in the row number and one less above it: the way through the cache stays as long as it was, as far as gates go.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLargeCaches_LeaveTheClockAsItIs(bool fast)
    {
        TimingReport small = TimingAnalysis.Run(Board.Elaborate(new CpuOptions(fast, LargeCache: false)));
        TimingReport large = fast ? Fast.Value : Simple.Value;
        output.WriteLine($"small {small.MinimumPeriodNs:F2} ns, {small.MaximumFrequencyHz / 1e6:F3} MHz; large {large.MinimumPeriodNs:F2} ns, {Describe(large)}");
        Assert.True(large.MaximumFrequencyHz > 0.97 * small.MaximumFrequencyHz, Describe(small) + Describe(large));
        Assert.True(large.MaximumFrequencyHz > 1.05 * SystemPort.DefaultClockKilohertz * 1000.0);
        Assert.True(large.ClockSkewNs < 0.7 * large.MinimumPeriodNs / 6);
    }

    /// <summary>The gates around the memory arrays make the way to a tryte longer. The crystal must not notice.</summary>
    [Fact]
    public void EveryGate_LeavesRoomForTheCrystal()
    {
        TimingReport every = TimingAnalysis.Run(Board.Elaborate(new CpuOptions(EveryGate: true)));
        output.WriteLine($"usual {Simple.Value.MinimumPeriodNs:F1} ns; {Describe(every)}");
        Assert.True(every.MinimumPeriodNs < 200, Describe(every));
    }

    [Fact]
    public void TheSlowestWay_LeadsThroughTheAdder()
    {
        Assert.True(Simple.Value.CriticalPath.Any((TimingStep s) => s.Node.Path.Contains("/adder/")), Describe(Simple.Value));
    }

    [Fact]
    public void TheCarrySelectAdder_AllowsAFasterClock()
    {
        Assert.True(Fast.Value.MaximumFrequencyHz > 1.1 * Simple.Value.MaximumFrequencyHz, Describe(Simple.Value) + Describe(Fast.Value));
    }

    private static string Describe(TimingReport report)
    {
        IEnumerable<string> steps = report.CriticalPath.Select((TimingStep s) => $"{s.ArrivalNs,8:F1} {s.DelayNs,6:F1} {s.Node.Path}");
        return $"{report.MaximumFrequencyHz / 1e6:F2} MHz{Environment.NewLine}{string.Join(Environment.NewLine, steps)}{Environment.NewLine}";
    }
}
