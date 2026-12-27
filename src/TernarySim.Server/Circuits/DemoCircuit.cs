using TernarySim.Circuits;

namespace TernarySim.Server.Circuits;

/// <summary>
/// A small circuit that keeps itself busy: an 18-trit accumulator that adds a changing step. It stands in for the
/// computer when the board cannot be built, so the circuit views still show real levels.
/// </summary>
public sealed class DemoCircuit : ICircuitSource
{
    public DemoCircuit()
    {
        Simulator = new CircuitSimulator(Design.Elaborate(BuildBoard()));
        Simulator.Set("STEP", 1);
        Simulator.Settle();
    }

    public ICircuitSimulator Simulator { get; }

    public string CpuPath => "u1";

    public void Step()
    {
        Simulator.Step();
        if (Simulator.Cycle % 64 == 0)
        {
            Simulator.Set("STEP", (int)((Simulator.Cycle / 64 * 37) % 243) - 121);
        }
    }

    private static ModuleDef BuildBoard()
    {
        ModuleDef accumulator = BuildAccumulator();
        ModuleBuilder board = new ModuleBuilder("DEMO_BOARD")
        {
            Title = "Demonstration board",
            Summary = "One accumulator that adds a step in every clock cycle.",
            Doc = "This board is shown while the real computer board is not available. Everything on it is simulated.",
        };
        Sig step = board.Input("STEP", 18);
        ModuleInstance chip = board.Add(accumulator, "u1", ("STEP", step));
        board.Output("TOTAL", chip["TOTAL"]);
        board.Output("SIGN", chip["SIGN"], NetRole.Flag);
        return board.Build();
    }

    private static ModuleDef BuildAccumulator()
    {
        ModuleBuilder builder = new ModuleBuilder("DEMO_ACCUMULATOR")
        {
            Title = "Accumulator",
            Summary = "Keeps a running total.",
            Doc = "The register holds the total. The adder works out the next total, which the register takes when the clock rises.",
        };
        Sig step = builder.Input("STEP", 18);
        Sig next = builder.Wire("next", 18);
        Sig total = builder.Reg("total", next, null, 0);
        ModuleInstance adder = builder.Add(BuildAdder(6, 3), "adder", ("A", total), ("B", step), ("CIN", builder.Const(0, 1)));
        builder.Drive(next, adder["S"]);
        Sig sign = total[0];
        for (int i = 1; i < 18; i++)
        {
            sign = builder.Gate(Gates.Lead, "lead" + i, total[i], sign);
        }
        builder.Output("TOTAL", total);
        builder.Output("SIGN", sign, NetRole.Flag);
        builder.Output("CARRY", adder["COUT"], NetRole.Flag);
        return builder.Build();
    }

    private static ModuleDef BuildAdder(int blocks, int blockWidth)
    {
        ModuleDef block = BuildRipple($"DEMO_ADDER{blockWidth}", "fa", blockWidth, 1, BuildFullAdder());
        return BuildRipple($"DEMO_ADDER{blocks * blockWidth}", "group", blocks, blockWidth, block);
    }

    private static ModuleDef BuildRipple(string name, string partName, int count, int partWidth, ModuleDef part)
    {
        ModuleBuilder builder = new ModuleBuilder(name)
        {
            Title = $"{count * partWidth}-trit adder",
            Summary = "Adds two numbers. The carry runs from the lowest trit to the highest.",
        };
        Sig a = builder.Input("A", count * partWidth);
        Sig b = builder.Input("B", count * partWidth);
        Sig carry = builder.Input("CIN");
        List<Sig> sums = new List<Sig>();
        for (int i = 0; i < count; i++)
        {
            ModuleInstance stage = builder.Add(
                part, partName + i, ("A", a.Slice(i * partWidth, partWidth)), ("B", b.Slice(i * partWidth, partWidth)), ("CIN", carry));
            sums.Add(stage["S"]);
            carry = stage["COUT"];
        }
        builder.Output("S", Sig.Concat(sums));
        builder.Output("COUT", carry);
        return builder.Build();
    }

    private static ModuleDef BuildFullAdder()
    {
        ModuleBuilder builder = new ModuleBuilder("DEMO_FULL_ADDER")
        {
            Title = "Full adder",
            Summary = "Adds three trits and gives a sum trit and a carry trit.",
        };
        Sig a = builder.Input("A");
        Sig b = builder.Input("B");
        Sig carryIn = builder.Input("CIN");
        Sig half = builder.Gate(Gates.Sum, "half", a, b);
        Sig carry1 = builder.Gate(Gates.Cons, "carry1", a, b);
        Sig sum = builder.Gate(Gates.Sum, "sum", half, carryIn);
        Sig carry2 = builder.Gate(Gates.Cons, "carry2", half, carryIn);
        builder.Output("S", sum);
        builder.Output("COUT", builder.Gate(Gates.Any, "carry", carry1, carry2));
        return builder.Build();
    }
}
