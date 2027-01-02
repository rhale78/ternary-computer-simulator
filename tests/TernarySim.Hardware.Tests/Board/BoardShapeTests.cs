using TernarySim.Circuits;
using Xunit.Abstractions;

namespace TernarySim.Hardware.Tests.Chips;

public sealed class BoardShapeTests
{
    private readonly ITestOutputHelper _output;

    public BoardShapeTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Theory]
    [InlineData(false, true, false, "TERN1")]
    [InlineData(false, true, false, "TERN1Guard", true)]
    [InlineData(true, false, true, "TERN1FastSmallGuardEveryGate", true)]
    [InlineData(true, true, false, "TERN1Fast")]
    [InlineData(false, false, false, "TERN1Small")]
    [InlineData(true, false, false, "TERN1FastSmall")]
    [InlineData(false, true, true, "TERN1EveryGate")]
    [InlineData(true, false, true, "TERN1FastSmallEveryGate")]
    public void The_board_expands_without_loops_or_open_inputs(bool fast, bool largeCache, bool everyGate, string name, bool largeGuard = false)
    {
        Design design = Board.Elaborate(new CpuOptions(fast, largeCache, everyGate, largeGuard));
        Assert.Equal(name, design.Top.Name);
        Assert.StartsWith("T18", design.Find(Board.CpuPath).Cell.Name);
        foreach (InstanceNode chip in design.Root.Children.Where((InstanceNode n) => n.Name[0] == 'u'))
        {
            _output.WriteLine($"{chip.Name,-4} {chip.Cell.Name,-20} {design.Gates.Count((InstanceNode g) => g.Path.StartsWith(chip.Path + "/", StringComparison.Ordinal)),6} gates");
        }
        _output.WriteLine($"gates {design.GateCount}, flip-flops {design.FlopCount}, nets {design.NetCount}, depth {design.Depth}");
    }

    [Fact]
    public void Every_reference_in_the_part_list_is_there()
    {
        Design design = Board.Elaborate(new CpuOptions());
        HashSet<string> names = design.Root.Children.Select((InstanceNode n) => n.Name).ToHashSet();
        for (int i = 1; i <= 27; i++)
        {
            Assert.Contains("u" + i, names);
            Assert.Contains($"c{i}1", names);
            Assert.Contains($"c{i}2", names);
        }
        string[] others = ["x1", "sw1", "sw2", "sw3", "sw4", "d1", "d2", "d3", "vr1", "vr2", "rn1", "rn12", "r1", "r6", "c1", "c7", "j1", "j10"];
        Assert.All(others, (string other) => Assert.Contains(other, names));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_module_and_part_explains_itself(bool everyGate)
    {
        HashSet<string> seen = new HashSet<string>();
        Stack<CellDef> pending = new Stack<CellDef>([Board.Build(new CpuOptions(EveryGate: everyGate))]);
        while (pending.TryPop(out CellDef? cell))
        {
            if (cell is ConstDef or GateDef or FlopDef or TriStateDef || !seen.Add(cell.Name))
            {
                continue;
            }
            Assert.False(string.IsNullOrWhiteSpace(cell.Summary), cell.Name + " has no summary");
            Assert.NotEqual(cell.Name, cell.Title);
            if (cell is not ModuleDef module)
            {
                continue;
            }
            if (module.VectorOf is null)
            {
                Assert.False(string.IsNullOrWhiteSpace(cell.Doc), cell.Name + " has no explanation");
            }
            foreach (InstanceDef part in module.Instances)
            {
                pending.Push(part.Cell);
            }
        }
    }

    /// <summary>A socket whose only wires are supplies would be mere decoration.</summary>
    [Fact]
    public void Every_socket_leads_to_a_chip()
    {
        InstanceNode board = Board.Elaborate(new CpuOptions()).Root;
        HashSet<int> chips = board.Children.Where((InstanceNode n) => n.Name[0] == 'u').SelectMany((InstanceNode n) => n.Cell.Ports.SelectMany((PortDef p) => n.PortNets(p.Name).ToArray())).ToHashSet();
        foreach (InstanceNode socket in board.Children.Where((InstanceNode n) => n.Name[0] == 'j' && n.Name != "j1"))
        {
            PortDef[] signals = socket.Cell.Ports.Where((PortDef p) => p.Role != NetRole.Power).ToArray();
            Assert.NotEmpty(signals);
            Assert.All(signals, (PortDef p) => Assert.All(socket.PortNets(p.Name).ToArray(), (int net) => Assert.True(chips.Contains(net), $"{socket.Name} {p.Name} leads nowhere.")));
        }
    }

    /// <summary>One capacitor per chip and supply, and really between the two wires it is meant for.</summary>
    [Fact]
    public void Every_chip_has_a_capacitor_across_each_supply()
    {
        InstanceNode board = Board.Elaborate(new CpuOptions()).Root;
        int Net(string part, string pin)
        {
            return board.Children.Single((InstanceNode n) => n.Name == part).PortNets(pin)[0];
        }
        int plus = Net("vr1", "OUT");
        int zero = Net("vr1", "ZERO");
        int minus = Net("vr2", "OUT");
        Assert.Equal(3, new[] { plus, zero, minus }.Distinct().Count());
        string[] chips = board.Children.Select((InstanceNode n) => n.Name).Where((string n) => n[0] == 'u' && char.IsDigit(n[1])).ToArray();
        Assert.Equal(27, chips.Length);
        foreach (string chip in chips)
        {
            Assert.Equal((plus, zero), (Net($"c{chip[1..]}1", "A"), Net($"c{chip[1..]}1", "B")));
            Assert.Equal((zero, minus), (Net($"c{chip[1..]}2", "A"), Net($"c{chip[1..]}2", "B")));
        }

        // The plus side of every electrolytic capacitor is on the higher voltage.
        Assert.Equal((zero, zero, plus, zero), (Net("c4", "B"), Net("c5", "A"), Net("c6", "A"), Net("c6", "B")));
        Assert.Equal((zero, minus), (Net("c7", "A"), Net("c7", "B")));
        Assert.Equal((Net("vr1", "IN"), Net("vr2", "IN")), (Net("c4", "A"), Net("c5", "B")));
    }

    /// <summary>A screen can show a level as a whole. The board itself is larger because of its many small parts.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void No_level_inside_the_support_chips_is_crowded(bool everyGate)
    {
        Queue<ModuleDef> pending = new Queue<ModuleDef>(Board.Build(new CpuOptions(EveryGate: everyGate)).Instances.Where((InstanceDef i) => i.Name != "u1").Select((InstanceDef i) => i.Cell).OfType<ModuleDef>());
        Assert.NotEmpty(pending);
        SortedSet<string> crowded = [];
        while (pending.TryDequeue(out ModuleDef? module))
        {
            if (module.Instances.Count > 40)
            {
                crowded.Add($"{module.Name} has {module.Instances.Count} parts.");
            }
            foreach (ModuleDef part in module.Instances.Select((InstanceDef i) => i.Cell).OfType<ModuleDef>().Where((ModuleDef m) => m.VectorOf is null))
            {
                pending.Enqueue(part);
            }
        }
        Assert.Empty(crowded);
    }
}
