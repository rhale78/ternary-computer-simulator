using TernarySim.Circuits.Transistors;

namespace TernarySim.Circuits.Tests.Transistors;

public sealed class TimingTests
{
    [Fact]
    public void Totals_AddUpPerCellAndPerInstance()
    {
        Design design = Design.Elaborate(HdlTests.BuildAdder(18));
        TransistorTotals totals = TransistorTotals.Under(design.Root);
        int fullAdder = (2 * TransistorLibrary.For(Gates.Sum).Devices.Count)
            + (2 * TransistorLibrary.For(Gates.Cons).Devices.Count)
            + TransistorLibrary.For(Gates.Any).Devices.Count;
        Assert.Equal(18 * fullAdder, totals.Devices);
        Assert.Equal(fullAdder, TransistorTotals.Under(design.Find("fa3")).Devices);
        CellTransistors sum = totals.Cells.Single((CellTransistors c) => c.Cell == "SUM");
        Assert.Equal((36, 36, 36 * 36), (sum.Instances, sum.DevicesEach, sum.Devices));
        Assert.Equal(totals.Devices, totals.Cells.Sum((CellTransistors c) => c.Devices));
    }

    /// <summary>A memory with two doors: a late address at one of them does not make the answer of the other one late.</summary>
    [Fact]
    public void AMacroWithTwoDoors_KeepsTheirTimesApart()
    {
        double Period(bool apart)
        {
            MacroDef memory = new MacroDef("TwoDoors",
            [
                new PortDef("A", PortDirection.In, 1), new PortDef("B", PortDirection.In, 1), new PortDef("QA", PortDirection.Out, 1), new PortDef("QB", PortDirection.Out, 1),
            ])
            {
                AnswersTo = apart ? new Dictionary<string, string[]> { ["QA"] = ["A"], ["QB"] = ["B"] } : new Dictionary<string, string[]>(),
            };
            ModuleBuilder b = new ModuleBuilder("Doors");
            ModuleInstance cells = b.Add(memory, "cells", ("A", b.Add(Chain(9), "before", ("A", b.Input("A")))["Y"]), ("B", b.Input("B")));
            b.Output("QA", cells["QA"]);
            b.Output("QB", b.Add(Chain(10), "behind", ("A", cells["QB"]))["Y"]);
            return Analyse(b.Build()).MinimumPeriodNs;
        }
        double nine = Analyse(Chain(9)).MinimumPeriodNs;
        Assert.True(Period(false) > (2 * nine) + Process.MacroAccessNs, "Everything may depend on everything.");
        Assert.True(Period(true) < (1.5 * nine) + Process.MacroAccessNs, $"{Period(true):F1} ns with {nine:F1} ns in front of the other door");
    }

    [Fact]
    public void ALongerChain_TakesProportionallyLonger()
    {
        double four = Analyse(Chain(4)).MinimumPeriodNs;
        double eight = Analyse(Chain(8)).MinimumPeriodNs;
        double twelve = Analyse(Chain(12)).MinimumPeriodNs;
        Assert.True(four > 0);
        Assert.Equal(eight - four, twelve - eight, 6);
    }

    [Fact]
    public void TheCriticalPath_IsAConnectedChainThatAddsUp()
    {
        Design design = Design.Elaborate(HdlTests.BuildAdder(18));
        TimingReport report = TimingAnalysis.Run(design);
        Assert.StartsWith("fa0/", report.CriticalPath[0].Node.Path);
        Assert.StartsWith("fa17/", report.CriticalPath[^1].Node.Path);
        double arrival = 0;
        for (int i = 0; i < report.CriticalPath.Count; i++)
        {
            TimingStep step = report.CriticalPath[i];
            arrival += step.DelayNs;
            Assert.Equal(arrival, step.ArrivalNs, 9);
            if (i > 0)
            {
                TimingStep before = report.CriticalPath[i - 1];
                Assert.Equal(before.Node.PortNets(before.Output)[0], step.Node.PortNets(step.Input)[0]);
            }
        }
        Assert.Equal(report.MinimumPeriodNs, arrival, 9);
        Assert.Equal(1e9 / report.MinimumPeriodNs, report.MaximumFrequencyHz, 3);
    }

    [Fact]
    public void ARegisterPath_IncludesClockToOutputAndSetup()
    {
        ModuleBuilder b = new ModuleBuilder("Toggle");
        Sig q = b.Wire("q", 1);
        b.Drive(q, b.Reg("r", b.Gate(Gates.Sti, "inv", q), null, 0));
        b.Output("Q", q);
        TimingReport report = Analyse(b.Build());
        Assert.Equal(["r", "inv"], report.CriticalPath.Select((TimingStep s) => s.Node.Path));
        Assert.Equal("CLK", report.CriticalPath[0].Input);
        Assert.True(report.SetupNs > 0);
        Assert.Equal(report.CriticalPath[^1].ArrivalNs + report.SetupNs, report.MinimumPeriodNs, 9);
        Assert.Contains("r", report.EndsAt);
    }

    [Fact]
    public void AClockThatArrivesLater_CostsTimeAtTheStartAndGivesItAtTheEnd()
    {
        (double together, _) = TwoRegisters(0, 0);
        (double lateStart, TimingReport start) = TwoRegisters(3, 0);
        (double lateEnd, TimingReport end) = TwoRegisters(0, 3);
        Assert.Equal(0, start.CaptureNs);
        Assert.True(start.LaunchNs > 1);
        Assert.Equal(start.LaunchNs, start.ClockSkewNs, 9);
        // The two clock wires carry different loads, but the gates between the registers are the same.
        Assert.Equal(together + start.LaunchNs, lateStart, 9);
        Assert.Equal(together - end.CaptureNs, lateEnd, 9);
        Assert.Equal(end.CaptureNs, end.ClockSkewNs, 9);

        static (double PeriodNs, TimingReport Report) TwoRegisters(int buffersBefore, int buffersAfter)
        {
            ModuleBuilder b = new ModuleBuilder($"Skew{buffersBefore}{buffersAfter}");
            Sig Late(string name, int count)
            {
                Sig clock = b.Clock;
                for (int i = 0; i < count; i++)
                {
                    clock = b.Gate(Gates.Buf, name + i, clock);
                }
                return clock;
            }
            Sig q = b.Add(Flops.Get(false, null), "first", ("D", b.Input("A")), ("CLK", Late("early", buffersBefore)))["Q"];
            for (int i = 0; i < 12; i++)
            {
                q = b.Gate(Gates.Sti, "way" + i, q);
            }
            b.Add(Flops.Get(false, null), "last", ("D", q), ("CLK", Late("late", buffersAfter)));
            TimingReport report = Analyse(b.Build());
            Assert.Equal("first", report.CriticalPath[0].Node.Path);
            return (report.MinimumPeriodNs, report);
        }
    }

    [Fact]
    public void ASharedClock_PutsNoMoreThanTheLimitOnOneBuffer()
    {
        ModuleBuilder inner = new ModuleBuilder("ThreeAndTwo");
        inner.Reg("three", inner.Input("A", 3));
        inner.Output("Q", inner.Reg("two", inner.Input("B", 2)));
        ModuleBuilder b = new ModuleBuilder("Shared");
        b.ShareClock(9);
        Sig a = b.Input("A", 9);
        b.Reg("r0", a[0..5]);
        b.Reg("r1", a[0..4]);
        b.Add(inner.Build(), "part", ("A", a[0..3]), ("B", a[0..2]));
        b.Output("Q", b.Reg("r2", a));
        ModuleDef module = b.Build();
        Design design = Design.Elaborate(module);
        Assert.Equal(3, design.GateCount);
        InstanceNode buffers = design.Find("clock_buffers");
        int[] outputs = buffers.PortNets("Y").ToArray();
        Assert.Equal(3, outputs.Length);
        Assert.Equal(outputs[0], design.Find("r0").PortNets("CLK")[0]);
        Assert.Equal(outputs[0], design.Find("r1").PortNets("CLK")[0]);
        Assert.Equal(outputs[1], design.Find("part").PortNets("CLK")[0]);
        Assert.Equal(outputs[2], design.Find("r2").PortNets("CLK")[0]);
        Assert.Single(buffers.PortNets("A").ToArray().Distinct());
        Assert.Equal(NetRole.Clock, module.Nets.Single((NetDef n) => n.Name == "near_clock").Role);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 3)]
    public void AChipCanPutOneInputOnTheClockOfTheBoard(bool oneInput, int expected)
    {
        ModuleBuilder b = new ModuleBuilder("Chip");
        b.ShareClock(9, oneInput);
        Sig a = b.Input("A", 9);
        b.Output("Q", b.Reg("r2", b.Reg("r1", b.Reg("r0", a))));
        Design design = Design.Elaborate(b.Build());
        int clock = design.Root.PortNets("CLK")[0];
        InstanceNode[] behind = design.Root.Children.Where((InstanceNode n) => n.Cell.Ports.Any((PortDef p) => p.Direction == PortDirection.In && n.PortNets(p.Name).ToArray().Contains(clock))).ToArray();
        int inputs = behind.Sum((InstanceNode n) => n.PortNets("A").ToArray().Count((int net) => net == clock));
        Assert.Equal(expected, inputs);
        Assert.Equal(3, design.Find("clock_buffers").PortNets("Y").Length);
    }

    [Fact]
    public void FanOut_SlowsTheDriver()
    {
        Assert.True(FirstDelay(8) > FirstDelay(1));

        static double FirstDelay(int readers)
        {
            ModuleBuilder b = new ModuleBuilder("Fan" + readers);
            Sig first = b.Gate(Gates.Sti, "first", b.Input("A"));
            b.Output("Q", Sig.Concat(Enumerable.Range(0, readers).Select((int i) => b.Gate(Gates.Sti, "g" + i, first)).ToArray()));
            return Analyse(b.Build()).CriticalPath[0].DelayNs;
        }
    }

    [Fact]
    public void ARandomDesignWithBuses_HasAFiniteReport()
    {
        TimingReport report = Analyse(RandomDesigns.Build(3, 400));
        Assert.InRange(report.MinimumPeriodNs, 0.1, 1000);
        Assert.NotEmpty(report.CriticalPath);
    }

    private static TimingReport Analyse(ModuleDef module)
    {
        return TimingAnalysis.Run(Design.Elaborate(module));
    }

    private static ModuleDef Chain(int length)
    {
        ModuleBuilder b = new ModuleBuilder("Chain" + length);
        Sig x = b.Input("A");
        for (int i = 0; i < length; i++)
        {
            x = b.Gate(Gates.Sti, "g" + i, x);
        }
        b.Output("Y", x);
        return b.Build();
    }
}
