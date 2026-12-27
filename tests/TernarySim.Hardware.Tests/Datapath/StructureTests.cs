using TernarySim.Circuits;
using TernarySim.Hardware.Datapath;
using TernarySim.Isa;
using Xunit.Abstractions;

namespace TernarySim.Hardware.Tests.Datapath;

/// <summary>The conventions of docs/spec/05-circuits.md, section 2, and the electrical rule behind two-level signals.</summary>
public sealed class StructureTests(ITestOutputHelper output)
{
    [Fact]
    public void EveryModule_FitsOnOneScreen_AndHasATextOfTwoToSixSentences()
    {
        List<string> faults = new List<string>();
        foreach (ModuleDef module in AllModules())
        {
            int sentences = System.Text.RegularExpressions.Regex.Count(module.Doc, @"[.?!](\s|$)");
            output.WriteLine($"{module.Name}: {module.Instances.Count} parts, {sentences} sentences");
            if (module.Instances.Count > 40)
            {
                faults.Add($"{module.Name} has {module.Instances.Count} parts.");
            }
            if (sentences is < 2 or > 6)
            {
                faults.Add($"{module.Name} has {sentences} sentences.");
            }
        }
        Assert.True(faults.Count == 0, string.Join(" ", faults));
    }

    [Fact]
    public void WiresKeepTheirRole_FromOneModuleToTheNext()
    {
        List<string> faults = new List<string>();
        foreach (ModuleDef module in AllModules())
        {
            foreach (InstanceDef part in module.Instances.Where((InstanceDef i) => i.Cell is ModuleDef { VectorOf: null }))
            {
                foreach (PortDef port in part.Cell.Ports)
                {
                    foreach (NetSlice slice in part.Connections[port.Name])
                    {
                        NetDef net = module.Nets[slice.NetId];
                        // The carry out of an adder is a digit there and becomes a flag where it leaves the ALU.
                        if (port.Name == "COUT" && net.Role == NetRole.Flag)
                        {
                            continue;
                        }
                        if (net.Role != port.Role || (port.Binary && !net.Binary))
                        {
                            faults.Add($"{module.Name}: {net.Name} ({net.Role}, binary {net.Binary}) goes to {part.Name}.{port.Name} ({port.Role}, binary {port.Binary})");
                        }
                    }
                }
            }
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    [Fact]
    public void TwoLevelSignals_NeverRestAtZero()
    {
        // A binary gate is plain CMOS: at 0 V both of its transistors would conduct.
        Random random = new Random(7);
        Op[] mulDiv = [Op.Mul, Op.Mulh, Op.Div, Op.Mod];
        foreach (ModuleDef module in new[] { Alu.Build(), Alu.Build(new AluOptions(true)), MulDiv.Build(), RegisterFile.Build(), Shifter.Barrel(), Conditions.Build(), Words.IsZero() })
        {
            CircuitSimulator sim = Probe.Simulate(module);
            for (int round = 0; round < 60; round++)
            {
                foreach (PortDef port in module.Ports.Where((PortDef p) => p.Direction == PortDirection.In && p.Role != NetRole.Clock && p.Name != "RST"))
                {
                    int max = (int)((Math.Pow(3, port.Width) - 1) / 2);
                    int value = port.Binary ? (random.Next(2) * 2) - 1 : random.Next(-max, max + 1);
                    if (port.Name == "OP" && module.Name.StartsWith("MulDiv", StringComparison.Ordinal))
                    {
                        value = (int)mulDiv[random.Next(4)];
                    }
                    sim.Set(port.Name, port.Name == "START" && round % 25 != 0 ? 1 : value);
                }
                sim.Step();
                Walk(sim, sim.Design.Root);
            }
        }
    }

    private static void Walk(CircuitSimulator sim, InstanceNode node)
    {
        foreach (PortDef port in node.Cell.Ports.Where((PortDef p) => p.Binary))
        {
            foreach (int net in node.PortNets(port.Name))
            {
                Assert.True(sim.LevelOf(net) != Level.Zero, $"{sim.Design.Top.Name}: {node.Path}.{port.Name} is 0.");
            }
        }
        foreach (InstanceNode child in node.Children)
        {
            Walk(sim, child);
        }
    }

    private static List<ModuleDef> AllModules()
    {
        Dictionary<string, ModuleDef> seen = new Dictionary<string, ModuleDef>();
        void Visit(ModuleDef module)
        {
            if (module.VectorOf is not null || !seen.TryAdd(module.Name, module))
            {
                return;
            }
            foreach (InstanceDef part in module.Instances)
            {
                if (part.Cell is ModuleDef inner)
                {
                    Visit(inner);
                }
            }
        }
        foreach (ModuleDef top in new[]
        {
            Adders.Ripple(18), Adders.Select(18), Words.IsZero(), Words.SumSign(), Conditions.Build(), RegisterFile.Build(),
            Shifter.Barrel(), Alu.Build(), Alu.Build(new AluOptions(true)), MulDiv.Build(), MulDiv.Build(true),
        })
        {
            Visit(top);
        }
        return seen.Values.ToList();
    }
}
