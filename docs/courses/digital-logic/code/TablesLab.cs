using TernarySim.Circuits;

namespace LogicCourse;

/// <summary>Prints the truth table of gates of the library, read from the very definitions the board is made of.</summary>
public static class TablesLab
{
    public static int Run(string[] names)
    {
        List<string> wanted = names.Length > 0 ? names.ToList() : new List<string> { "STI", "NTI", "PTI", "MIN", "MAX", "SUM", "CONS", "ANY", "AND2", "OR2", "NAND2", "XOR2" };
        foreach (string name in wanted)
        {
            GateDef? gate = Gates.All.FirstOrDefault((GateDef g) => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase));
            if (gate is null)
            {
                Console.WriteLine("No gate called " + name + ".");
                return 1;
            }
            Print(gate);
        }
        return 0;
    }

    private static void Print(GateDef gate)
    {
        int[] levels = gate.Binary ? new[] { -1, 1 } : new[] { -1, 0, 1 };
        Console.WriteLine(gate.Name + (gate.Binary ? " (binary: only - and +)" : ""));
        if (gate.InputNames.Count == 1)
        {
            foreach (int a in levels)
            {
                Console.WriteLine("  " + gate.InputNames[0] + "=" + Show.Sign(a) + "  Y=" + Show.Sign(gate.Evaluate(new[] { a })));
            }
        }
        else if (gate.InputNames.Count == 2)
        {
            Console.WriteLine("  " + gate.InputNames[0] + " \\ " + gate.InputNames[1] + "   " + string.Join("  ", levels.Select((int b) => Show.Sign(b))));
            foreach (int a in levels)
            {
                Console.WriteLine("  " + Show.Sign(a) + "       " + string.Join("  ", levels.Select((int b) => Show.Sign(gate.Evaluate(new[] { a, b })))));
            }
        }
        else
        {
            Console.WriteLine("  (" + gate.InputNames.Count + " inputs: see docs/hardware/gates.md)");
        }
        Console.WriteLine();
    }
}
