using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using Xunit.Abstractions;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>What the serial port adds to the board.</summary>
public sealed class SerialCostTests
{
    private readonly ITestOutputHelper _output;

    public SerialCostTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_slowest_way_through_the_board_does_not_lead_through_the_serial_port(bool fast)
    {
        Design design = Board.Elaborate(new CpuOptions(fast));
        TimingReport report = TimingAnalysis.Run(design);
        _output.WriteLine($"{design.Top.Name}: {design.GateCount} gates, {design.FlopCount} flip-flops, {report.MaximumFrequencyHz / 1e6:F3} MHz, period {report.MinimumPeriodNs:F1} ns");
        InstanceNode chip = design.Find("u15");
        _output.WriteLine($"u15: {TransistorTotals.Under(chip).Devices} transistors in {TransistorTotals.Under(chip).Cells.Sum((CellTransistors c) => c.Instances)} gates and flip-flops; board: {TransistorTotals.Under(design.Root).Devices}");
        _output.WriteLine($"from {report.CriticalPath[0].Node.Path} to {report.CriticalPath[^1].Node.Path}");
        Assert.DoesNotContain(report.CriticalPath, (TimingStep s) => s.Node.Path.StartsWith("u15/", StringComparison.Ordinal));
    }
}
