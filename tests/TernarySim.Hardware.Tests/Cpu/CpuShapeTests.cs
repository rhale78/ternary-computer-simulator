using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;

namespace TernarySim.Hardware.Tests.Cpu;

public sealed class CpuShapeTests
{
    [Fact]
    public void TheWholeChip_Elaborates()
    {
        Design design = Design.Elaborate(T18.Build(new CpuOptions()));
        Assert.InRange(design.GateCount, 3000, 20000);
        Assert.All(T18.Registers.Values, (string path) => Assert.NotNull(design.TryFind(path)));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    public void EveryPart_ExplainsItself_AndFitsOnAScreen(bool fastAdder, bool largeCache, bool largeGuard)
    {
        List<string> complaints = new List<string>();
        HashSet<string> seen = new HashSet<string>();
        void Visit(CellDef cell)
        {
            if (cell is not (ModuleDef or MacroDef) || !seen.Add(cell.Name) || cell is ModuleDef { VectorOf: not null })
            {
                return;
            }
            if (cell.Title == cell.Name || cell.Summary.Length < 10 || cell.Doc.Length < 80)
            {
                complaints.Add($"{cell.Name} needs a title, a summary and a text.");
            }
            if (cell is ModuleDef module)
            {
                int parts = module.Instances.Count((InstanceDef i) => i.Name != "clock_buffers");
                if (parts > 40)
                {
                    complaints.Add($"{module.Name} has {parts} parts.");
                }
                foreach (InstanceDef part in module.Instances)
                {
                    Visit(part.Cell);
                }
            }
        }
        Visit(T18.Build(new CpuOptions(fastAdder, largeCache, LargeGuard: largeGuard)));
        Assert.True(complaints.Count == 0, string.Join("\n", complaints));
    }

    [Theory]
    [InlineData(false, 243)]
    [InlineData(true, 729)]
    public void OnlyTheCacheMemories_AreMacros(bool largeCache, int entries)
    {
        Design design = Design.Elaborate(T18.Build(new CpuOptions(LargeCache: largeCache)));
        List<string> macros = new List<string>();
        void Visit(InstanceNode node)
        {
            if (node.Cell is MacroDef)
            {
                // 2026-12-31: each bank has its tags twice, the second time for the bus listener.
                IMacroBehavior behavior = T18.CreateMacro(node)!;
                Assert.Equal(entries, behavior is CacheTagCopy copy ? copy.Tags.Length : Assert.IsType<CacheSram>(behavior).Data.Length);
                macros.Add(node.Path);
            }
            foreach (InstanceNode child in node.Children)
            {
                Visit(child);
            }
        }
        Visit(design.Root);
        Assert.Equal(12, macros.Count);
        Assert.All(macros, (string path) => Assert.Matches("^(icache|dcache)/bank_(minus|zero|plus)/(sram|tag_copy)$", path));
    }
}
