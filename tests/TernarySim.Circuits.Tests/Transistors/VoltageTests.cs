using TernarySim.Circuits.Transistors;

namespace TernarySim.Circuits.Tests.Transistors;

/// <summary>Compares the table of delays with the voltages in circuits of several gates.</summary>
public sealed class VoltageTests
{
    private static double VoltsOf(byte level)
    {
        return (level - 1) * VoltageSimulator.Step;
    }

    /// <summary>Every net a node, every gate its transistors, every reader its piece of wire.</summary>
    private static (VoltageSimulator Volts, int[] Nodes) Flatten(Design design)
    {
        VoltageSimulator volts = new VoltageSimulator();
        int[] nodes = Enumerable.Range(0, design.NetCount).Select((int net) => net < 3 ? net : volts.AddNode()).ToArray();
        foreach (InstanceNode gate in design.Gates)
        {
            GateDef cell = (GateDef)gate.Cell;
            Dictionary<string, int> ports = cell.Ports.ToDictionary((PortDef p) => p.Name, (PortDef p) => nodes[gate.PortNets(p.Name)[0]]);
            volts.AddCell(TransistorLibrary.For(cell), ports);
            foreach (string input in cell.InputNames)
            {
                volts.AddLoad(ports[input], Process.WireFemtoFarads);
            }
        }
        return (volts, nodes);
    }

    /// <summary>Changes the inputs at random and compares when each output has arrived with what the analysis promises.</summary>
    /// <returns>The latest arrival seen, as a share of the promise.</returns>
    private static double Slowest(ModuleDef module, int changes, Func<Random, string, int, byte[]>? choose = null)
    {
        Design design = Design.Elaborate(module);
        TimingReport report = TimingAnalysis.Run(design);
        (VoltageSimulator volts, int[] nodes) = Flatten(design);
        Random random = new Random(7);
        CircuitSimulator logic = new CircuitSimulator(design);
        PortDef[] inputs = module.Ports.Where((PortDef p) => p.Direction == PortDirection.In).ToArray();
        int[] outputs = module.Ports.Where((PortDef p) => p.Direction == PortDirection.Out).SelectMany((PortDef p) => design.Root.PortNets(p.Name).ToArray()).ToArray();
        double worst = 0;
        for (int round = 0; round <= changes; round++)
        {
            foreach (PortDef input in inputs)
            {
                byte[] levels = choose is null
                    ? Enumerable.Range(0, input.Width).Select((int _) => (byte)(input.Binary ? 2 * random.Next(2) : random.Next(3))).ToArray()
                    : choose(random, input.Name, round);
                for (int i = 0; i < input.Width; i++)
                {
                    volts.Hold(nodes[design.Root.PortNets(input.Name)[i]], VoltsOf(levels[i]));
                }
                logic.Set(input.Name, levels.Select((byte l, int i) => (l - 1) * (int)Math.Pow(3, i)).Sum());
            }
            logic.Settle();
            double[] arrived = volts.Run(outputs.Select((int net) => nodes[net]).ToArray());
            for (int i = 0; i < outputs.Length; i++)
            {
                Assert.Equal(VoltsOf(logic.LevelOf(outputs[i])), volts.Volts(nodes[outputs[i]]), 0.5);
                if (round > 0)
                {
                    double promised = report.ArrivalNs[outputs[i]];
                    Assert.True(arrived[i] / 1000 <= promised, $"round {round}, output {i}: {arrived[i] / 1000:F2} ns, promised {promised:F2} ns");
                    worst = Math.Max(worst, arrived[i] / 1000 / promised);
                }
            }
        }
        return worst;
    }

    [Fact]
    public void TheSimulator_AgreesWithThePage()
    {
        // web/src/lab/sim/analog.test.ts has the same inverter: from - to + at the input the output is half way after about 0.3 ns.
        TransistorCircuit inverter = TransistorLibrary.For(Gates.Inv);
        VoltageSimulator volts = new VoltageSimulator();
        int a = volts.AddNode();
        int y = volts.AddNode(30);
        volts.AddCell(inverter, new Dictionary<string, int> { ["A"] = a, ["Y"] = y });
        volts.Hold(a, -5);
        volts.Run([y]);
        Assert.Equal(5, volts.Volts(y), 0.01);
        volts.Hold(a, 5);
        double arrived = volts.Run([y])[0];
        Assert.Equal(-5, volts.Volts(y), 0.01);
        // 10 kiloohms and 34 femtofarads: from 10 V above the goal to 2.5 V above it takes ln 4 time constants.
        Assert.Equal(Math.Log(4) * 10 * 34, arrived, 5.0);
    }

    [Theory]
    [InlineData("SUM")]
    [InlineData("SAME")]
    [InlineData("MIN")]
    [InlineData("ANY")]
    [InlineData("STI")]
    public void ARowOfOneKind_ArrivesWhenTheTableSays(string name)
    {
        GateDef gate = Gates.All.Single((GateDef g) => g.Name == name);
        ModuleBuilder b = new ModuleBuilder("Row" + name);
        Sig x = b.Input("A");
        for (int i = 0; i < 5; i++)
        {
            Sig passed = x;
            int stage = i;
            x = b.Gate(gate, "g" + i, gate.InputNames.Select((string _, int k) => k == 0 ? passed : b.Input($"B{stage}{k}")).ToArray());
        }
        b.Output("Y", x);
        Assert.InRange(Slowest(b.Build(), 60), 0.3, 1);
    }

    [Fact]
    public void TheCarryThroughAnAdder_ArrivesWhenTheTableSays()
    {
        const int Width = 6;
        // The carry runs all the way when A is all +, B is 0 and the carry in changes.
        double share = Slowest(HdlTests.BuildAdder(Width), 60, (Random random, string port, int round) => port switch
        {
            "A" => Enumerable.Repeat((byte)(round % 4 < 2 ? 2 : random.Next(3)), Width).ToArray(),
            "B" => Enumerable.Range(0, Width).Select((int _) => (byte)(round % 4 < 2 ? 1 : random.Next(3))).ToArray(),
            _ => [(byte)(round % 2 == 0 ? 1 : 2)],
        });
        Assert.InRange(share, 0.6, 1);
    }

    [Fact]
    public void SelectorsInARow_ArriveWhenTheTableSays()
    {
        ModuleBuilder b = new ModuleBuilder("Selectors");
        Sig x = b.Input("A");
        for (int i = 0; i < 4; i++)
        {
            x = b.Gate(Gates.Mux3, "m" + i, b.Input("S" + i), b.Gate(Gates.Sti, "n" + i, b.Input("N" + i)), x, b.Gate(Gates.Sti, "p" + i, b.Input("P" + i)));
        }
        b.Output("Y", b.Gate(Gates.Sti, "last", x));
        Assert.InRange(Slowest(b.Build(), 80), 0.3, 1);
    }

    /// <summary>A trit that comes as late as the setup time allows is stored; Q has it when the table says so.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AFlipFlop_StoresWhatArrivesInTime(bool enable, bool reset)
    {
        FlopDef flop = Flops.Get(enable, reset ? 0 : null);
        TransistorCircuit circuit = TransistorLibrary.For(flop);
        CellTiming timing = CellTiming.For(flop);
        for (byte before = 0; before < 3; before++)
        {
            for (byte after = 0; after < 3; after++)
            {
                VoltageSimulator volts = new VoltageSimulator();
                Dictionary<string, int> ports = flop.Ports.ToDictionary((PortDef p) => p.Name, (PortDef _) => volts.AddNode());
                volts.AddCell(circuit, ports);
                volts.AddLoad(ports["Q"], 30);
                int source = volts.AddNode();
                volts.AddResistor(source, ports["D"], Process.ChannelKiloOhms);
                if (enable)
                {
                    volts.Hold(ports["EN"], 5);
                }
                if (reset)
                {
                    volts.Hold(ports["RST"], -5);
                }
                volts.Hold(source, VoltsOf(before));
                foreach (int clock in new[] { -5, 0, 5, 0, -5 })
                {
                    volts.Hold(ports["CLK"], clock);
                    volts.Run([ports["Q"]]);
                }
                Assert.Equal(VoltsOf(before), volts.Volts(ports["Q"]), 0.1);

                volts.Hold(source, VoltsOf(after));
                volts.Run([ports["D"]], timing.SetupNs * 1000);
                volts.Hold(ports["CLK"], 0);
                volts.Run([ports["Q"]]);
                volts.Hold(source, VoltsOf((byte)((after + 1) % 3)));
                volts.Hold(ports["CLK"], 5);
                double arrived = volts.Run([ports["Q"]])[0];
                Assert.Equal(VoltsOf(after), volts.Volts(ports["Q"]), 0.1);
                Assert.InRange(arrived / 1000, 0, timing.DelayNs("CLK", 30));
            }
        }
    }
}
