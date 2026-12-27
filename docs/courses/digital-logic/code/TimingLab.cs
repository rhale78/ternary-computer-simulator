using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Hardware.Datapath;

namespace LogicCourse;

/// <summary>The slowest path through a ripple adder and through a carry-select adder, measured the way the board is measured.</summary>
public static class TimingLab
{
    public static int Run()
    {
        foreach (int width in new[] { 4, 9, 18 })
        {
            Report("ripple", width, Adders.Ripple(width));
            Report("select", width, Adders.Select(width));
        }
        // The same range in bits: 18 trits hold 387,420,489 values, and 29 bits are the fewest that hold as many.
        Report("binary", 29, BinaryRipple(29), -1);
        Console.WriteLine();
        Console.WriteLine("The slowest path of a registered 18-trit ripple adder, step by step:");
        PrintPath(Registered(Adders.Ripple(18), 18));
        Console.WriteLine();
        Console.WriteLine("The slowest path of a registered 29-bit binary ripple adder:");
        PrintPath(Registered(BinaryRipple(29), 29, -1));
        return 0;
    }

    /// <summary>A binary ripple adder: a chain of binary full adders, built from XOR2, AND2 and OR2.</summary>
    private static ModuleDef BinaryRipple(int width)
    {
        ModuleBuilder b = new ModuleBuilder("BinaryRipple" + width) { Title = "Ripple adder, binary", Summary = "A chain of binary full adders.", Doc = "One binary full adder per bit. The carry walks from the lowest bit to the highest, through an AND and an OR in every stage." };
        Sig a = b.Input("A", width, NetRole.Data, true);
        Sig other = b.Input("B", width, NetRole.Data, true);
        Sig carry = b.Input("CIN", 1, NetRole.Flag, true);
        List<Sig> sums = new List<Sig>();
        ModuleDef full = AddersLab.BuildBinaryFull();
        for (int i = 0; i < width; i++)
        {
            ModuleInstance adder = b.Add(full, "fa" + i, ("A", a[i]), ("B", other[i]), ("CIN", carry));
            sums.Add(adder["S"]);
            carry = adder["COUT"];
        }
        b.Output("S", Sig.Concat(sums), NetRole.Data, true);
        b.Output("COUT", carry, NetRole.Flag, true);
        return b.Build();
    }

    /// <summary>Puts a register in front of A and B and behind S, so that the timing tool has a path from clock edge to clock edge.</summary>
    private static ModuleDef Registered(ModuleDef adder, int width, int carryIn = 0)
    {
        ModuleBuilder b = new ModuleBuilder("Registered_" + adder.Name) { Title = "Registered adder", Summary = "An adder between two sets of registers.", Doc = "The inputs and the output are registered, so that the slowest path starts and ends at a flip-flop and the timing tool can measure it." };
        Sig a = b.Input("A", width);
        Sig other = b.Input("B", width);
        Sig ra = b.Reg("ra", a, resetTo: 0);
        Sig rb = b.Reg("rb", other, resetTo: 0);
        ModuleInstance sum = b.Add(adder, "adder", ("A", ra), ("B", rb), ("CIN", b.Const(carryIn, 1)));
        b.Output("S", b.Reg("rs", sum["S"], resetTo: 0));
        return b.Build();
    }

    private static void Report(string kind, int width, ModuleDef adder, int carryIn = 0)
    {
        Design plain = Design.Elaborate(adder);
        Design timed = Design.Elaborate(Registered(adder, width, carryIn));
        TimingReport report = TimingAnalysis.Run(timed);
        Console.WriteLine($"{kind,-7} {width,2} {(kind == "binary" ? "bits " : "trits")}: gates {plain.GateCount,4}  depth {plain.Depth,3}  transistors {TransistorTotals.Under(plain.Root).Devices,5}  minimum period {report.MinimumPeriodNs,6:F2} ns");
    }

    private static void PrintPath(ModuleDef module)
    {
        TimingReport report = TimingAnalysis.Run(Design.Elaborate(module));
        int count = report.CriticalPath.Count;
        for (int i = 0; i < count; i++)
        {
            if (i == 5)
            {
                Console.WriteLine($"  ... {count - 7} more steps of the carry ...");
                i = count - 3;
            }
            TimingStep step = report.CriticalPath[i];
            Console.WriteLine($"  {step.Node.Path,-24} {step.Node.Cell.Name,-8} {step.Input}->{step.Output}  +{step.DelayNs:F3} = {step.ArrivalNs:F3}");
        }
        Console.WriteLine($"  ends at {report.EndsAt}; minimum period {report.MinimumPeriodNs:F2} ns, at most {report.MaximumFrequencyHz / 1e6:F1} MHz");
    }
}
