namespace TernarySim.Circuits.Transistors;

/// <summary>
/// Round numbers for a CMOS process with 5 V supplies and channels of about one micrometre. They set the scale of all
/// delays; the comparison between two circuits hardly depends on them.
/// </summary>
public static class Process
{
    /// <summary>Resistance of one conducting channel. P devices are drawn wider to match N devices.</summary>
    public const double ChannelKiloOhms = 10;

    /// <summary>Capacitance of one gate electrode.</summary>
    public const double GateFemtoFarads = 4;

    /// <summary>Capacitance of one channel end.</summary>
    public const double ChannelFemtoFarads = 2;

    /// <summary>Wiring to one reader in another cell.</summary>
    public const double WireFemtoFarads = 6;

    /// <summary>
    /// Time constants until a node has arrived. From - to + it has 10 V to go and counts as + once 2.5 V are left, which takes
    /// ln 4 = 1.39 of them. Half way would be 0 V, and that is a level of its own.
    /// </summary>
    public const double Arrival = 1.39;

    /// <summary>Time a macro such as a memory array needs from address to data.</summary>
    public const double MacroAccessNs = 5;

    /// <summary>Kiloohms times femtofarads is picoseconds.</summary>
    internal static double DelayNs(double kiloOhms, double femtoFarads)
    {
        return Arrival * kiloOhms * femtoFarads / 1000;
    }
}

/// <summary>One cell on the critical path.</summary>
/// <param name="Node">The instance.</param>
/// <param name="Input">Port where the late signal enters.</param>
/// <param name="Output">Port where it leaves.</param>
/// <param name="DelayNs">Time spent in this cell and on the wire after it.</param>
/// <param name="ArrivalNs">When the output is ready, counted from the clock edge at the register where the path begins.</param>
public sealed record TimingStep(InstanceNode Node, string Input, string Output, double DelayNs, double ArrivalNs);

/// <param name="ArrivalNs">For every global net, the time after the clock edge at the pin of the design when it is certain to be settled.</param>
/// <param name="CriticalPath">The slowest chain of cells between two registers, first to last.</param>
/// <param name="SetupNs">Time the register at the end needs before the next edge.</param>
/// <param name="EndsAt">Path and port where the slowest chain ends.</param>
/// <param name="MinimumPeriodNs">
/// Shortest clock period that leaves every register enough time, from the rise to + until the clock leaves - again. The
/// short stop at 0 between the two is not included.
/// </param>
/// <param name="LaunchNs">When the clock edge arrives at the register where the slowest chain begins.</param>
/// <param name="CaptureNs">When it arrives at the register where the chain ends.</param>
/// <param name="EarliestClockNs">When the first flip-flop of the design gets the clock edge.</param>
/// <param name="LatestClockNs">When the last one gets it.</param>
public sealed record TimingReport(
    IReadOnlyList<double> ArrivalNs,
    IReadOnlyList<TimingStep> CriticalPath,
    double SetupNs,
    string EndsAt,
    double MinimumPeriodNs,
    double LaunchNs,
    double CaptureNs,
    double EarliestClockNs,
    double LatestClockNs)
{
    /// <summary>How far apart the clock arrives at the flip-flops of the design.</summary>
    public double ClockSkewNs => LatestClockNs - EarliestClockNs;

    public double MaximumFrequencyHz => MinimumPeriodNs > 0 ? 1e9 / MinimumPeriodNs : double.PositiveInfinity;
}

/// <summary>Static timing analysis: adds up worst-case delays along every path without simulating any values.</summary>
public static class TimingAnalysis
{
    /// <summary>What decided the arrival time of a net.</summary>
    private readonly record struct Cause(InstanceNode? Node, string Input, int InputNet, string Output, double DelayNs);

    public static TimingReport Run(Design design)
    {
        double[] load = new double[design.NetCount];
        double[] arrival = new double[design.NetCount];

        // What stands between each net and a supply. Pins of the design and macros count as one channel.
        double[] resistance = new double[design.NetCount];
        Array.Fill(resistance, Process.ChannelKiloOhms);

        // Nets that follow from constants alone never change, so no path starts there.
        bool[] moves = new bool[design.NetCount];
        Array.Fill(moves, true);
        moves.AsSpan(0, 3).Clear();
        Cause[] causes = new Cause[design.NetCount];
        Dictionary<int, List<InstanceNode>> busDrivers = new Dictionary<int, List<InstanceNode>>();
        AddLoads(design.Root, load, busDrivers);

        void Through(InstanceNode node, string output)
        {
            int target = node.PortNets(output)[0];
            CellTiming timing = CellTiming.For(node.Cell);
            double weakest = Process.ChannelKiloOhms;
            double behind = 0;
            foreach (string pin in timing.PassPins)
            {
                int data = node.PortNets(pin)[0];
                weakest = Math.Max(weakest, resistance[data]);
                behind = Math.Max(behind, timing.PassDelayNs(pin, resistance[data]));
            }
            double extra = weakest - Process.ChannelKiloOhms;
            resistance[target] = Math.Max(resistance[target], timing.DriveKiloOhms + extra);
            foreach (PortDef port in node.Cell.Ports.Where((PortDef p) => p.Direction == PortDirection.In))
            {
                int source = node.PortNets(port.Name)[0];
                if (!moves[source])
                {
                    continue;
                }
                double delay = timing.DelayNs(port.Name, load[target]) + behind + Process.DelayNs(extra, load[target]);
                Offer(target, arrival[source] + delay, new Cause(node, port.Name, source, output, delay));
            }
        }

        void Offer(int net, double time, Cause cause)
        {
            if (time > arrival[net])
            {
                arrival[net] = time;
                causes[net] = cause;
            }
        }

        Dictionary<int, double> clocks = ClockArrivals(design, load);
        double Clock(InstanceNode flop)
        {
            return clocks[flop.PortNets("CLK")[0]];
        }

        // Memory blocks have no clock pin in this design. For them the analysis takes the flip-flop that is worst in each case.
        double earliest = clocks.Count > 0 ? design.FlopNodes.Min(Clock) : 0;
        double latest = clocks.Count > 0 ? design.FlopNodes.Max(Clock) : 0;
        foreach (InstanceNode flop in design.FlopNodes)
        {
            int q = flop.PortNets("Q")[0];
            double delay = CellTiming.For(flop.Cell).DelayNs("CLK", load[q]);
            resistance[q] = CellTiming.For(flop.Cell).DriveKiloOhms;
            Offer(q, Clock(flop) + delay, new Cause(flop, "CLK", -1, "Q", delay));
        }
        foreach (Design.Run run in design.Runs)
        {
            for (int i = run.Start; i < run.Start + run.Count; i++)
            {
                switch (run.Kind)
                {
                    case Design.RunKind.Gates:
                        moves[design.GateNodes[i].PortNets(GateDef.OutputName)[0]] = ((GateDef)design.GateNodes[i].Cell).InputNames.Any((string n) => moves[design.GateNodes[i].PortNets(n)[0]]);
                        Through(design.GateNodes[i], GateDef.OutputName);
                        break;
                    case Design.RunKind.Macro:
                        ThroughMacro(design.Macros[i], latest, arrival, Offer);
                        break;
                    default:
                    {
                        Design.Resolver bus = design.Resolvers[i];
                        foreach (InstanceNode driver in busDrivers.GetValueOrDefault(bus.Net) ?? [])
                        {
                            Through(driver, "Y");
                        }
                        // Macros drive a bus through nets of their own, which the resolver joins to it.
                        for (int k = bus.Start * 2; k < (bus.Start + bus.Count) * 2; k++)
                        {
                            int source = design.ResolverWires[k];
                            if (causes[source].Node?.Cell is MacroDef)
                            {
                                Offer(bus.Net, arrival[source], causes[source]);
                            }
                        }
                        break;
                    }
                }
            }
        }

        double period = 0;
        double setup = 0;
        double capture = 0;
        int last = -1;
        string end = "";
        void Finish(int net, double needed, double clock, string where)
        {
            if (moves[net] && arrival[net] + needed - clock > period)
            {
                (period, setup, capture, last, end) = (arrival[net] + needed - clock, needed, clock, net, where);
            }
        }

        foreach (InstanceNode flop in design.FlopNodes)
        {
            CellTiming timing = CellTiming.For(flop.Cell);
            foreach (PortDef port in flop.Cell.Ports.Where((PortDef p) => p.Direction == PortDirection.In && p.Name != "CLK"))
            {
                int net = flop.PortNets(port.Name)[0];
                Finish(net, timing.SetupNs + timing.PassDelayNs(port.Name, resistance[net]), Clock(flop), $"{flop.Path}.{port.Name}");
            }
            if (((FlopDef)flop.Cell).HasEnable)
            {
                // While EN is -, the stored trit goes round through the enable selector.
                Finish(flop.PortNets("Q")[0], timing.SetupNs, Clock(flop), flop.Path + ".Q");
            }
        }
        foreach (Design.MacroSlot macro in design.Macros)
        {
            foreach (Design.MacroPortNets port in macro.Ports.Values)
            {
                foreach (int net in port.ReadNets)
                {
                    Finish(net, 0, earliest, $"{macro.Node.Path}.{port.Port.Name}");
                }
            }
        }
        foreach (PortDef port in design.Top.Ports.Where((PortDef p) => p.Direction != PortDirection.In))
        {
            foreach (int net in design.Root.PortNets(port.Name))
            {
                Finish(net, 0, earliest, port.Name);
            }
        }

        List<TimingStep> path = new List<TimingStep>();
        for (int net = last; net >= 0 && causes[net].Node is InstanceNode node; net = causes[net].InputNet)
        {
            path.Add(new TimingStep(node, causes[net].Input, causes[net].Output, causes[net].DelayNs, arrival[net]));
        }
        path.Reverse();
        double launch = path.Count > 0 ? path[0].ArrivalNs - path[0].DelayNs : 0;
        TimingStep[] steps = path.Select((TimingStep s) => s with { ArrivalNs = s.ArrivalNs - launch }).ToArray();
        return new TimingReport(arrival, steps, setup, end, period, launch, capture, earliest, latest);
    }

    /// <summary>For every wire that clocks a flip-flop, when the edge arrives there: the delays of all gates on the way from the pin of the design.</summary>
    private static Dictionary<int, double> ClockArrivals(Design design, double[] load)
    {
        Dictionary<int, InstanceNode> makers = design.GateNodes.ToDictionary((InstanceNode g) => g.PortNets(GateDef.OutputName)[0]);
        Dictionary<int, double> known = new Dictionary<int, double>();
        double At(int net)
        {
            if (!known.TryGetValue(net, out double time))
            {
                if (makers.TryGetValue(net, out InstanceNode? maker))
                {
                    time = ((GateDef)maker.Cell).InputNames.Max((string pin) => At(maker.PortNets(pin)[0]) + CellTiming.For(maker.Cell).DelayNs(pin, load[net]));
                }
                known.Add(net, time);
            }
            return time;
        }
        foreach (InstanceNode flop in design.FlopNodes)
        {
            At(flop.PortNets("CLK")[0]);
        }
        return known;
    }

    private static void ThroughMacro(Design.MacroSlot macro, double clock, double[] arrival, Action<int, double, Cause> offer)
    {
        MacroDef cell = (MacroDef)macro.Node.Cell;
        (double Time, int Net, string Input) Latest(string[]? inputs)
        {
            (double Time, int Net, string Input) latest = (clock, -1, "CLK");
            foreach (Design.MacroPortNets port in macro.Ports.Values.Where((Design.MacroPortNets p) => p.Port.Direction != PortDirection.Out && !cell.SampledInputs.Contains(p.Port.Name)))
            {
                foreach (int net in port.ReadNets)
                {
                    if (arrival[net] > latest.Time && (inputs is null || inputs.Contains(port.Port.Name)))
                    {
                        latest = (arrival[net], net, port.Port.Name);
                    }
                }
            }
            return latest;
        }
        // 2026-12-26: a memory with two doors has two ways through it. Without AnswersTo the last input of all decides, as before.
        (double Time, int Net, string Input) all = Latest(null);
        foreach (Design.MacroPortNets port in macro.Ports.Values)
        {
            (double latest, int from, string input) = cell.AnswersTo.TryGetValue(port.Port.Name, out string[]? inputs) ? Latest(inputs) : all;
            Cause cause = new Cause(macro.Node, input, from, port.Port.Name, Process.MacroAccessNs);
            foreach (int net in port.DriveNets)
            {
                offer(net, latest + Process.MacroAccessNs, cause);
            }
            if (port.EnableNet >= 0)
            {
                offer(port.EnableNet, latest + Process.MacroAccessNs, cause);
            }
        }
    }

    private static void AddLoads(InstanceNode node, double[] load, Dictionary<int, List<InstanceNode>> busDrivers)
    {
        if (node.Cell is GateDef or FlopDef or TriStateDef)
        {
            CellTiming timing = CellTiming.For(node.Cell);
            foreach (PortDef port in node.Cell.Ports.Where((PortDef p) => p.Direction == PortDirection.In))
            {
                load[node.PortNets(port.Name)[0]] += timing.PinFemtoFarads(port.Name) + Process.WireFemtoFarads;
            }
            if (node.Cell is TriStateDef)
            {
                int bus = node.PortNets("Y")[0];
                if (!busDrivers.TryGetValue(bus, out List<InstanceNode>? drivers))
                {
                    drivers = new List<InstanceNode>();
                    busDrivers.Add(bus, drivers);
                }
                drivers.Add(node);
                // Every driver on a bus loads it, also while it is switched off.
                load[bus] += (2 * Process.ChannelFemtoFarads) + Process.WireFemtoFarads;
            }
        }
        foreach (InstanceNode child in node.Children)
        {
            AddLoads(child, load, busDrivers);
        }
    }
}
