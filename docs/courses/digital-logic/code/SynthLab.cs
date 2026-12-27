using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Hardware.Datapath;

namespace LogicCourse;

/// <summary>Turns a truth table into gates. A row marked "don't care" may be answered either way, and the tool uses that to save gates.</summary>
public static class SynthLab
{
    public static int Run()
    {
        LogicPort[] bits = { new LogicPort("A", 1, true), new LogicPort("B", 1, true), new LogicPort("C", 1, true), new LogicPort("D", 1, true) };
        LogicPort[] bigOut = { new LogicPort("BIG", 1, true) };

        // A decimal digit in four bits (A is the lowest bit). BIG is + when the digit is 5 or more.
        // Rows 10 to 15 never happen in a decimal digit.
        Func<int[], int?[]?> withDontCares = (int[] v) =>
        {
            int digit = Digit(v);
            return digit > 9 ? null : new int?[] { digit >= 5 ? 1 : -1 };
        };
        Func<int[], int?[]?> forcedToMinus = (int[] v) => new int?[] { Digit(v) >= 5 && Digit(v) <= 9 ? 1 : -1 };

        Describe("binary, rows 10-15 are don't-care", Logic.Synthesize("BigWithDontCares", bits, bigOut, withDontCares));
        Describe("binary, rows 10-15 forced to -", Logic.Synthesize("BigForced", bits, bigOut, forcedToMinus));

        // The same idea with trits: the middle one of three trits (the median), 27 rows and no don't-care.
        LogicPort[] trits = { new LogicPort("A"), new LogicPort("B"), new LogicPort("C") };
        LogicPort[] medianOut = { new LogicPort("M") };
        Func<int[], int?[]?> median = (int[] v) => new int?[] { v.OrderBy((int x) => x).ElementAt(1) };
        ModuleDef medianModule = Logic.Synthesize("Median3", trits, medianOut, median);
        Describe("ternary, median of three trits", medianModule);

        // Check the median circuit on all 27 rows.
        CircuitSimulator sim = new CircuitSimulator(Design.Elaborate(medianModule));
        int wrong = 0;
        foreach (int a in new[] { -1, 0, 1 })
        {
            foreach (int b in new[] { -1, 0, 1 })
            {
                foreach (int c in new[] { -1, 0, 1 })
                {
                    sim.Set("A", a);
                    sim.Set("B", b);
                    sim.Set("C", c);
                    sim.Settle();
                    if (sim.Get("M") != new[] { a, b, c }.OrderBy((int x) => x).ElementAt(1))
                    {
                        wrong++;
                    }
                }
            }
        }
        Console.WriteLine("Median3 checked on 27 rows, wrong: " + wrong);
        return wrong == 0 ? 0 : 1;
    }

    private static int Digit(int[] v)
    {
        return (v[0] > 0 ? 1 : 0) + (v[1] > 0 ? 2 : 0) + (v[2] > 0 ? 4 : 0) + (v[3] > 0 ? 8 : 0);
    }

    private static void Describe(string label, ModuleDef module)
    {
        Design design = Design.Elaborate(module);
        string cells = string.Join(", ", design.CountCells().OrderBy((KeyValuePair<string, int> p) => p.Key).Select((KeyValuePair<string, int> p) => p.Value + " x " + p.Key));
        Console.WriteLine($"{label}: gates {design.GateCount}, depth {design.Depth}, transistors {TransistorTotals.Under(design.Root).Devices}  [{cells}]");
    }
}
