using TernarySim.Circuits;
using TernarySim.Hardware.Datapath;
using Xunit.Abstractions;

namespace TernarySim.Hardware.Tests.Datapath;

/// <summary>The simulator evaluates every gate in every cycle, so growth should be a decision, not an accident.</summary>
public sealed class SizeTests(ITestOutputHelper output)
{
    [Fact]
    public void GateCountsAndDepths_StayWithinTheirBudget()
    {
        (ModuleDef Module, int Gates, int Depth)[] budget =
        [
            (Adders.Ripple(18), 90, 40),
            (Adders.Select(18), 260, 16),
            (Words.Sign(), 17, 5),
            (Words.IsZero(), 18, 6),
            (Words.SumSign(), 35, 6),
            (Words.SumOfTrits, 80, 18),
            (Conditions.Build(), 6, 4),
            (RegisterFile.Build(), 450, 10),
            (Shifter.Barrel(), 130, 12),
            // 2026-12-25: 650 and 820 before the decimal unit of DAA and DAS came in.
            (Alu.Build(), 860, 60),
            (Alu.Build(new AluOptions(true)), 1030, 32),
            // Two of these levels are buffers. They make the unit a little deeper and a good deal faster.
            // 2026-12-31: 350 and 520 before MULW and DIVM, which have a second result.
            (MulDiv.Build(), 390, 57),
            (MulDiv.Build(true), 560, 37),
        ];
        foreach ((ModuleDef module, int gates, int depth) in budget)
        {
            Design design = Design.Elaborate(module);
            output.WriteLine($"{module.Name}: {design.GateCount} gates, {design.FlopCount} flip-flops, depth {design.Depth}, {module.Instances.Count} parts");
            Assert.True(design.GateCount <= gates, $"{module.Name} has {design.GateCount} gates, the budget is {gates}.");
            Assert.True(design.Depth <= depth, $"{module.Name} is {design.Depth} gates deep, the budget is {depth}.");
        }
    }

    [Fact]
    public void EveryPart_ExplainsItself()
    {
        ModuleDef[] tops = [Adders.Select(18), Words.IsZero(), Words.SumSign(), Conditions.Build(), RegisterFile.Build(), Alu.Build(), MulDiv.Build()];
        HashSet<string> seen = new HashSet<string>();
        void Visit(ModuleDef module)
        {
            if (!seen.Add(module.Name) || module.VectorOf is not null)
            {
                return;
            }
            Assert.True(module.Title != module.Name && module.Summary.Length > 10 && module.Doc.Length > 80, $"{module.Name} needs a title, a summary and a text.");
            foreach (InstanceDef part in module.Instances)
            {
                if (part.Cell is ModuleDef inner)
                {
                    Visit(inner);
                }
            }
        }
        foreach (ModuleDef top in tops)
        {
            Visit(top);
        }
    }
}
