using System.Text.RegularExpressions;
using TernarySim.Circuits.Export;

namespace TernarySim.Circuits.Tests.Export;

public sealed class VerilogWriterTests
{
    private static readonly Dictionary<string, int> Trits = new() { ["10"] = -1, ["00"] = 0, ["01"] = 1 };

    [Theory]
    [InlineData("carry", "carry")]
    [InlineData("adder.S", "adder_S")]
    [InlineData("9lives", "_9lives")]
    [InlineData("and", "and_")]
    [InlineData("reg", "reg_")]
    [InlineData("a×b", "a_b")]
    public void AName_BecomesALegalIdentifier(string name, string expected)
    {
        Assert.Equal(expected, VerilogNames.Legal(name));
    }

    [Fact]
    public void NamesThatCollide_GetASuffix_AndTheFirstOneKeepsItsName()
    {
        VerilogNames names = new VerilogNames();
        Assert.Equal("sum", names.Claim("sum"));
        Assert.Equal("sum_w", names.Claim("sum", "_w"));
        Assert.Equal("sum_w2", names.Claim("sum", "_w"));
        Assert.Equal("a_b", names.Claim("a.b"));
        Assert.Equal("a_b_2", names.Claim("a-b"));
    }

    [Theory]
    [InlineData(0, 1, "2'b00")]
    [InlineData(1, 1, "2'b01")]
    [InlineData(-1, 1, "2'b10")]
    [InlineData(5, 3, "6'b01_10_10")]
    [InlineData(-4, 3, "6'b00_10_10")]
    public void ANumber_IsWrittenAsPairsOfBits_HighestTritFirst(int value, int width, string expected)
    {
        Assert.Equal(expected, VerilogTrits.Literal(value, width));
    }

    [Fact]
    public void EveryGate_IsWrittenAsItsOwnTruthTable()
    {
        foreach (GateDef gate in Gates.All)
        {
            string text = Export(OneGate(gate)).AllText;
            string module = ModuleText(text, "T3_" + gate.Name);
            Match input = Regex.Match(module, @"assign Y = truth\(\{?([A-Z, ]+)\}?\);");
            Assert.Equal(gate.InputNames.Reverse(), input.Groups[1].Value.Split(", "));
            MatchCollection rows = Regex.Matches(module, @"\d+'b([01_]+): truth = 2'b([01]{2});");
            Assert.Equal(gate.Table.Length, rows.Count);
            HashSet<string> seen = [];
            foreach (Match row in rows)
            {
                Assert.True(seen.Add(row.Groups[1].Value));
                int[] trits = row.Groups[1].Value.Split('_').Reverse().Select((string code) => Trits[code]).ToArray();
                Assert.Equal(gate.Evaluate(trits), Trits[row.Groups[2].Value]);
            }
            Assert.Contains("default: truth = 2'bxx;", module);
        }
    }

    [Theory]
    [InlineData(false, null, "Q <= D;", "2'b00")]
    [InlineData(true, null, "if (EN == 2'b01) Q <= D;", "2'b00")]
    [InlineData(false, -1, "if (RST == 2'b01) Q <= 2'b10; else Q <= D;", "2'b10")]
    [InlineData(true, 1, "if (RST == 2'b01) Q <= 2'b01; else if (EN == 2'b01) Q <= D;", "2'b01")]
    public void AFlipFlop_LoadsAtOneClockEdge_AndResetWins(bool enable, int? reset, string action, string start)
    {
        ModuleBuilder b = new ModuleBuilder("Store");
        Sig d = b.Input("D");
        b.Output("Q", b.Reg("cell", d, enable ? b.Input("LOAD") : null, reset));
        string module = ModuleText(Export(b.Build()).AllText, "T3_" + Flops.Get(enable, reset).Name);
        Assert.Contains("always @(posedge CLK[0])", module);
        Assert.Contains(action, module);
        Assert.Contains($"initial Q = {start};", module);
    }

    [Fact]
    public void AModule_KeepsItsNamesAndItsHierarchy()
    {
        ModuleBuilder half = new ModuleBuilder("Half") { Title = "Half adder", Summary = "Adds two trits." };
        Sig a = half.Input("A");
        Sig c = half.Input("B");
        half.Output("S", half.Gate(Gates.Sum, "sum", a, c));
        half.Output("COUT", half.Gate(Gates.Cons, "carry", a, c));
        ModuleDef halfAdder = half.Build();

        ModuleBuilder b = new ModuleBuilder("Top");
        Sig word = b.Input("WORD", 3);
        ModuleInstance first = b.Add(halfAdder, "first", ("A", word[0]), ("B", word[2]));
        b.Output("Y", Sig.Concat(first["S"], word[1], first["COUT"]));
        VerilogExport export = Export(b.Build());

        string inner = ModuleText(export.AllText, "Half");
        Assert.Contains("// Half adder. Adds two trits.", export.AllText);
        Assert.Contains("T3_SUM sum (", inner);
        Assert.Contains(".Y(S)", inner);
        string outer = ModuleText(export.AllText, "Top");
        Assert.Contains("input wire [5:0] WORD", outer);
        Assert.Contains("Half first (", outer);
        Assert.Contains(".A(WORD[1:0])", outer);
        Assert.Contains(".B(WORD[5:4])", outer);
        Assert.Contains("assign Y[3:2] = WORD[3:2];", outer);
        Assert.Contains(".S(Y[1:0])", outer);
        Assert.Contains(".COUT(Y[5:4])", outer);
        Assert.Equal("first.sum", export.PathOf("first/sum"));
    }

    [Fact]
    public void ANetAndAPartWithTheSameName_AreToldApart()
    {
        ModuleBuilder b = new ModuleBuilder("Clash");
        Sig a = b.Input("A");
        Sig both = b.Gate(Gates.Sti, "both", a);
        b.Output("Y", b.Gate(Gates.Min, "low", both, a));
        string module = ModuleText(Export(b.Build()).AllText, "Clash");
        Assert.Contains("wire [1:0] both_w;", module);
        Assert.Contains("T3_STI both (", module);
        Assert.Contains(".A(both_w)", module);
    }

    [Fact]
    public void AConstant_IsAnAssignment()
    {
        ModuleBuilder b = new ModuleBuilder("Five");
        b.Output("Y", b.Const(5, 3));
        Assert.Contains("= 6'b01_10_10;", ModuleText(Export(b.Build()).AllText, "Five"));
    }

    [Fact]
    public void ASharedBus_IsPulledToZero_AndItsDriversLetGo()
    {
        ModuleBuilder b = new ModuleBuilder("Shared");
        Sig enable = b.Input("EN", 2);
        Sig data = b.Input("D", 4);
        Sig bus = b.TriStateBus("bus", 2, ("one", enable[0], data[0..2]), ("two", enable[1], data[2..4]));
        b.Output("Y", b.Gate(Gates.Sti, "invert", bus));
        VerilogExport export = Export(b.Build());
        Assert.Contains("tri0 [3:0] bus;", ModuleText(export.AllText, "Shared"));
        Assert.Contains("assign Y = (EN == 2'b01) ? A : 2'bzz;", ModuleText(export.AllText, "T3_TBUF"));

        // The z must reach the bus: through an assignment it would arrive as a value.
        string drivers = ModuleText(export.AllText, "TBUFx2_EN");
        Assert.Contains(".Y(Y[1:0])", drivers);
        Assert.Contains(".Y(Y[3:2])", drivers);
        Assert.DoesNotContain("assign", drivers);
        Assert.DoesNotContain("tri0", drivers);
    }

    [Fact]
    public void AnOutputThatShowsABidirectionalPort_ReadsIt()
    {
        ModuleBuilder b = new ModuleBuilder("Pins");
        Sig pins = b.InOut("D", 2);
        b.DriveBus("driver", pins, b.Input("EN"), b.Input("A", 2));
        b.Output("SEEN", pins);
        string module = ModuleText(Export(b.Build()).AllText, "Pins");
        Assert.Contains("inout wire [3:0] D", module);
        Assert.Contains("assign SEEN = D;", module);
        Assert.Contains(".Y(D)", module);
    }

    [Fact]
    public void ABusThatLeavesTheTop_IsPulledToZeroThere_ButNotInAPartOfALargerCircuit()
    {
        ModuleBuilder b = new ModuleBuilder("Chip");
        Sig pins = b.InOut("D", 2);
        b.DriveBus("driver", pins, b.Input("EN"), b.Input("A", 2));
        b.Output("SEEN", b.Gate(Gates.Sti, "invert", pins));
        ModuleDef chip = b.Build();
        Assert.Contains("pulldown pull_D [3:0] (D);", ModuleText(Export(chip).AllText, "Chip"));

        ModuleBuilder outer = new ModuleBuilder("Around");
        outer.Output("Y", outer.Add(chip, "chip", ("EN", outer.Input("EN")), ("A", outer.Input("A", 2)), ("D", outer.Wire("bus", 2)))["SEEN"]);
        string text = Export(outer.Build()).AllText;
        Assert.DoesNotContain("pulldown", text);
        Assert.Contains("tri0 [3:0] bus;", text);
    }

    [Fact]
    public void ABusThatIsItselfAnOrdinaryOutput_IsPulledToZeroInItsModule()
    {
        ModuleBuilder b = new ModuleBuilder("Select");
        Sig enable = b.Input("EN", 2);
        b.Output("Y", b.TriStateBus("bus", 2, ("one", enable[0], b.Input("A", 2)), ("two", enable[1], b.Input("B", 2))));
        ModuleDef select = b.Build();
        ModuleBuilder outer = new ModuleBuilder("Around");
        outer.Output("Y", outer.Add(select, "select", ("EN", outer.Input("EN", 2)), ("A", outer.Input("A", 2)), ("B", outer.Input("B", 2)))["Y"]);
        string module = ModuleText(Export(outer.Build()).AllText, "Select");
        Assert.Contains("pulldown pull_Y [3:0] (Y);", module);
        Assert.Equal(2, Regex.Matches(module, @"\.Y\(Y\)").Count);
    }

    [Fact]
    public void AGate_WhoseInputsHaveForbiddenNames_UsesTheSameNamesInsideAndOutside()
    {
        GateDef gate = new GateDef("PICK", "mux", ["wire", "a-b", "truth"], (int[] t) => t[0]);
        string module = ModuleText(Export(OneGate(gate)).AllText, "T3_PICK");
        Assert.Contains("input wire [1:0] wire_,", module);
        Assert.Contains("assign Y = truth_2({truth, a_b, wire_});", module);
    }

    [Fact]
    public void AMacro_GetsTheBodyItIsGiven_OrStaysABlackBox()
    {
        MacroDef macro = new MacroDef("Store", [new PortDef("A", PortDirection.In, 2), new PortDef("Q", PortDirection.Out, 2)]);
        ModuleBuilder b = new ModuleBuilder("Around");
        b.Output("Q", b.Add(macro, "store", ("A", b.Input("A", 2)))["Q"]);
        ModuleDef top = b.Build();
        Assert.Contains("black box", VerilogWriter.Write(top).AllText);
        string text = VerilogWriter.Write(top, (MacroDef m) => m.Name == "Store" ? new VerilogMacro("    assign Q = A;") : null).AllText;
        Assert.Contains("assign Q = A;", ModuleText(text, "Store"));
        Assert.DoesNotContain("black box", text);
    }

    [Fact]
    public void AMacroThatStores_GetsTheClockThroughEveryModuleAroundIt()
    {
        MacroDef macro = new MacroDef("Store", [new PortDef("D", PortDirection.In), new PortDef("Q", PortDirection.Out)]);
        ModuleBuilder inner = new ModuleBuilder("Inner");
        inner.Output("Q", inner.Add(macro, "store", ("D", inner.Input("D")))["Q"]);
        ModuleBuilder outer = new ModuleBuilder("Outer");
        Sig held = outer.Reg("first", outer.Input("D"));
        outer.Output("Q", outer.Add(inner.Build(), "inner", ("D", held))["Q"]);
        string text = VerilogWriter.Write(outer.Build(), (MacroDef _) => new VerilogMacro("    // body", true)).AllText;
        Assert.Contains("input wire [1:0] CLK", ModuleText(text, "Store"));
        Assert.Contains("input wire [1:0] CLK", ModuleText(text, "Inner"));
        Assert.Contains(".CLK(CLK)", ModuleText(text, "Inner"));
        string around = ModuleText(text, "Outer");
        Assert.Single(Regex.Matches(around, @"input wire \[1:0\] CLK"));
        Assert.Equal(2, Regex.Matches(around, @"\.CLK\(CLK\)").Count);
    }

    [Fact]
    public void EachModule_IsWrittenOnce_AndFilesHaveDifferentNamesOnAnyDisk()
    {
        ModuleBuilder small = new ModuleBuilder("part");
        small.Output("Y", small.Gate(Gates.Sti, "x", small.Input("A")));
        ModuleBuilder large = new ModuleBuilder("PART");
        large.Output("Y", large.Gate(Gates.Pti, "x", large.Input("A")));
        ModuleDef one = small.Build();
        ModuleBuilder b = new ModuleBuilder("Top");
        Sig a = b.Input("A");
        Sig x = b.Add(one, "p", ("A", a))["Y"];
        Sig y = b.Add(one, "q", ("A", x))["Y"];
        b.Output("Y", b.Add(large.Build(), "r", ("A", y))["Y"]);
        VerilogExport export = Export(b.Build());
        Assert.Single(Regex.Matches(export.AllText, @"^module part\b", RegexOptions.Multiline));
        Assert.Equal(export.Files.Count, export.Files.Select((VerilogFile f) => f.Name.ToLowerInvariant()).Distinct().Count());
    }

    private static VerilogExport Export(ModuleDef top)
    {
        Design.Elaborate(top);
        return VerilogWriter.Write(top);
    }

    private static ModuleDef OneGate(GateDef gate)
    {
        ModuleBuilder b = new ModuleBuilder("Only_" + gate.Name);
        b.Output("Y", b.Gate(gate, "dut", gate.InputNames.Select((string n) => b.Input(n)).ToArray()));
        return b.Build();
    }

    private static string ModuleText(string text, string name)
    {
        Match match = Regex.Match(text, $@"^module {name}\b.*?^endmodule", RegexOptions.Multiline | RegexOptions.Singleline);
        Assert.True(match.Success, $"There is no module {name}.");
        return match.Value;
    }
}
