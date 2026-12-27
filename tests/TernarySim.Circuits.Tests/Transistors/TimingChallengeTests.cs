using TernarySim.Circuits.Transistors;

namespace TernarySim.Circuits.Tests.Transistors;

public sealed class TimingChallengeTests
{
    [Fact]
    public void TwoInverters_AreChargedForTheirLoadsOnly()
    {
        ModuleBuilder b = new ModuleBuilder("ByHand");
        b.Output("Y", b.Gate(Gates.Inv, "second", b.Gate(Gates.Inv, "first", b.Input("A", 1, NetRole.Control, true))));
        TimingReport report = Analyse(b.Build());
        // Outside, the first one has two gates (4 fF each) and a wire (6 fF), the second one nothing.
        CellTiming inverter = CellTiming.For(Gates.Inv);
        Assert.Equal(inverter.DelayNs("A", 14), report.CriticalPath[0].DelayNs, 9);
        Assert.Equal(inverter.DelayNs("A", 0), report.CriticalPath[1].DelayNs, 9);
        Assert.Equal(report.CriticalPath[0].DelayNs + report.CriticalPath[1].DelayNs, report.MinimumPeriodNs, 9);
        // Every further femtofarad costs ln 4 time constants of one channel: from - to within 2.5 V of +.
        Assert.InRange((inverter.DelayNs("A", 101) - inverter.DelayNs("A", 100)) / (Math.Log(4) * 10 / 1000), 0.98, 1.02);
    }

    /// <summary>Walks every single path of small circuits, which the analysis itself never does.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void TheReportedPeriod_IsTheSlowestOfAllPaths(int seed)
    {
        Random random = new Random(seed);
        GateDef[] kinds = Gates.All.Where((GateDef g) => !g.Name.StartsWith("MUX") && g.Name != "GATE0" && !g.Binary).ToArray();
        ModuleBuilder b = new ModuleBuilder("Paths" + seed);
        List<Sig> signals = [b.Input("A"), b.Input("B"), b.Input("C")];
        for (int i = 0; i < 28; i++)
        {
            GateDef gate = kinds[random.Next(kinds.Length)];
            signals.Add(b.Gate(gate, "g" + i, gate.InputNames.Select((string _) => signals[random.Next(Math.Max(0, signals.Count - 9), signals.Count)]).ToArray()));
        }
        b.Output("Y", Sig.Concat(signals.Skip(3)));
        Design design = Design.Elaborate(b.Build());
        Dictionary<int, InstanceNode> driver = design.Gates.ToDictionary((InstanceNode g) => g.PortNets("Y")[0]);
        double Load(int net)
        {
            return design.Gates.Sum((InstanceNode g) => ((GateDef)g.Cell).InputNames.Where((string n) => g.PortNets(n)[0] == net)
                .Sum((string n) => CellTiming.For(g.Cell).PinFemtoFarads(n) + Process.WireFemtoFarads));
        }

        IEnumerable<double> Paths(int net, double after)
        {
            if (!driver.TryGetValue(net, out InstanceNode? gate))
            {
                return [after];
            }
            double load = Load(net);
            return ((GateDef)gate.Cell).InputNames.SelectMany((string n) => Paths(gate.PortNets(n)[0], after + CellTiming.For(gate.Cell).DelayNs(n, load)));
        }

        double slowest = design.Root.PortNets("Y").ToArray().Max((int net) => Paths(net, 0).Max());
        Assert.Equal(slowest, TimingAnalysis.Run(design).MinimumPeriodNs, 9);
    }

    [Fact]
    public void Constants_NeverStartAPath()
    {
        ModuleBuilder b = new ModuleBuilder("Tied");
        Sig tied = b.Const(1, 1);
        for (int i = 0; i < 6; i++)
        {
            tied = b.Gate(Gates.Sum, "tied" + i, tied, b.Const(0, 1));
        }
        b.Output("Y", b.Gate(Gates.Min, "last", b.Gate(Gates.Nti, "alive", b.Input("A")), tied));
        TimingReport report = Analyse(b.Build());
        Assert.Equal(["alive", "last"], report.CriticalPath.Select((TimingStep s) => s.Node.Path));
    }

    /// <summary>Without an amplifier between them, transmission gates add up their resistances: the cost grows with the square.</summary>
    [Fact]
    public void TransmissionGatesInARow_GetSlowerAndSlower()
    {
        double[] period = Enumerable.Range(1, 8).Select((int n) => Analyse(MuxChain(n)).MinimumPeriodNs).ToArray();
        double early = period[2] - period[1];
        double late = period[6] - period[5];
        Assert.True(late > 2 * early, $"step 3 costs {early} ns, step 7 {late} ns");
    }

    [Fact]
    public void ABufferAfterTransmissionGates_StopsTheSquareGrowth()
    {
        static double Tail(bool buffered)
        {
            ModuleBuilder b = new ModuleBuilder("Tail" + buffered);
            Sig x = b.Input("A");
            for (int i = 0; i < 8; i++)
            {
                x = b.Gate(Gates.Mux3, "m" + i, b.Input("S" + i), x, b.Input("Z" + i), b.Input("P" + i));
                if (i == 3)
                {
                    x = buffered ? b.Gate(Gates.Sti, "strong", x) : x;
                }
            }
            b.Output("Y", x);
            return Analyse(b.Build()).ArrivalNs.Max();
        }

        Assert.True(Tail(true) < Tail(false));
    }

    [Fact]
    public void AWeaklyDrivenRegisterInput_NeedsMoreSetupTime()
    {
        static double Setup(int gates)
        {
            ModuleBuilder b = new ModuleBuilder("Weak" + gates);
            Sig x = b.Input("A");
            for (int i = 0; i < gates; i++)
            {
                x = b.Gate(Gates.Mux3, "m" + i, b.Input("S" + i), x, x, x);
            }
            b.Output("Q", b.Reg("r", x));
            return Analyse(b.Build()).SetupNs;
        }

        Assert.True(Setup(6) > Setup(2));
    }

    [Fact]
    public void ARegisterThatKeepsItsTrit_LimitsTheClockThroughItsOwnSelector()
    {
        ModuleBuilder b = new ModuleBuilder("Keeper");
        b.Output("Q", b.Reg("r", b.Input("D"), b.Input("EN", 1, NetRole.Control, true)));
        TimingReport report = Analyse(b.Build());
        Assert.Equal(["r"], report.CriticalPath.Select((TimingStep s) => s.Node.Path));
        Assert.Equal(report.CriticalPath[0].ArrivalNs + report.SetupNs, report.MinimumPeriodNs, 9);
        Assert.True(report.SetupNs > 0);
    }

    [Fact]
    public void AMacro_PassesTimeOnThroughItsAddress_ButNotThroughSampledPins()
    {
        MacroDef memory = new MacroDef("SlowRam",
            [
                new PortDef("A", PortDirection.In, 1),
                new PortDef("DI", PortDirection.In, 1),
                new PortDef("DO", PortDirection.Out, 1),
                new PortDef("D", PortDirection.InOut, 1),
            ],
            ["DI", "D"]);
        ModuleBuilder b = new ModuleBuilder("AroundMemory");
        Sig address = b.Gate(Gates.Sti, "address", b.Input("A"));
        Sig data = b.Input("X");
        for (int i = 0; i < 2; i++)
        {
            data = b.Gate(Gates.Cons, "data" + i, data, data);
        }
        Sig bus = b.TriStateBus("bus", 1, ("cpu", b.Input("CE", 1, NetRole.Control, true), b.Input("W")));
        ModuleInstance ram = b.Add(memory, "ram", ("A", address), ("DI", data), ("D", bus));
        b.Output("Q", b.Reg("r", b.Gate(Gates.Sti, "after", bus)));
        b.Output("P", ram["DO"]);
        Design design = Design.Elaborate(b.Build());
        TimingReport report = TimingAnalysis.Run(design);
        Assert.Equal(["address", "ram", "after"], report.CriticalPath.Select((TimingStep s) => s.Node.Path));
        Assert.Equal("A", report.CriticalPath[1].Input);
        Assert.Equal("r.D", report.EndsAt);
        double arrival = design.Find("address") is InstanceNode a ? report.ArrivalNs[a.PortNets("Y")[0]] : 0;
        Assert.Equal(arrival + Process.MacroAccessNs, report.ArrivalNs[design.Find("ram").PortNets("DO")[0]], 9);
    }

    private static ModuleDef MuxChain(int length)
    {
        ModuleBuilder b = new ModuleBuilder("MuxChain" + length);
        Sig x = b.Input("A");
        for (int i = 0; i < length; i++)
        {
            x = b.Gate(Gates.Mux3, "m" + i, b.Input("S" + i), x, b.Input("Z" + i), b.Input("P" + i));
        }
        b.Output("Y", x);
        return b.Build();
    }

    private static TimingReport Analyse(ModuleDef module)
    {
        return TimingAnalysis.Run(Design.Elaborate(module));
    }
}
