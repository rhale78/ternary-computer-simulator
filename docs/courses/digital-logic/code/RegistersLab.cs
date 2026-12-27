using TernarySim.Circuits;
using TernarySim.Hardware.Datapath;

namespace LogicCourse;

/// <summary>A register with an enable, a shift register and a counter, run cycle by cycle.</summary>
public static class RegistersLab
{
    public static int Run()
    {
        RunRegister();
        Console.WriteLine();
        RunShift();
        Console.WriteLine();
        RunCounter();
        return 0;
    }

    private static void RunRegister()
    {
        ModuleBuilder b = new ModuleBuilder("Reg3") { Title = "Register, 3 trits", Summary = "Holds three trits, and loads D only while LOAD is +.", Doc = "Three flip-flops with an enable input. They take D on the rising clock edge when LOAD is + and keep their value otherwise." };
        Sig load = b.Input("LOAD", 1, NetRole.Control, true);
        Sig d = b.Input("D", 3);
        b.Output("Q", b.Reg("value", d, load, resetTo: 0));
        CircuitSimulator sim = new CircuitSimulator(Design.Elaborate(b.Build()));
        Console.WriteLine("Register of three trits (D shown as a number, then Q after the clock edge):");
        sim.Set("RST", 1);
        sim.Set("LOAD", 1);
        sim.Set("D", 0);
        sim.Step();
        sim.Set("RST", -1);
        (int Load, int D)[] script = { (1, 5), (-1, 9), (-1, -7), (1, -7), (1, 12) };
        foreach ((int load2, int d2) in script)
        {
            sim.Set("LOAD", load2);
            sim.Set("D", d2);
            sim.Step();
            Console.WriteLine($"  LOAD={Show.Sign(load2)} D={d2,3} -> Q={sim.Get("Q"),3} ({Show.Trits(sim.Get("Q"), 3)})");
        }
    }

    private static void RunShift()
    {
        ModuleBuilder b = new ModuleBuilder("Shift4") { Title = "Shift register, 4 trits", Summary = "Moves every trit one place along in each cycle.", Doc = "Four flip-flops in a row. All of them take their input at the same moment, so each trit moves exactly one place, and no trit runs through two flip-flops at once." };
        Sig input = b.Input("IN");
        Sig cells = b.Wire("cells", 4);
        b.Drive(cells, b.Reg("stage", Sig.Concat(input, cells[0], cells[1], cells[2]), resetTo: 0));
        b.Output("Q", cells);
        CircuitSimulator sim = new CircuitSimulator(Design.Elaborate(b.Build()));
        Console.WriteLine("Shift register of four trits: feed +, -, 0, +, 0, 0, 0, 0 in turn (lowest trit is the newest, shown on the right):");
        sim.Set("RST", 1);
        sim.Step();
        sim.Set("RST", -1);
        foreach (int trit in new[] { 1, -1, 0, 1, 0, 0, 0, 0 })
        {
            sim.Set("IN", trit);
            sim.Step();
            Console.WriteLine($"  IN={Show.Sign(trit)}  Q={Show.Trits(sim.Get("Q"), 4)}");
        }
    }

    private static void RunCounter()
    {
        // The ternary counter of docs/hardware/describing-circuits.md, two trits (9 states), against a binary counter of three bits (8 states).
        ModuleBuilder t = new ModuleBuilder("Count2") { Title = "Counter, 2 trits", Summary = "Counts up by one in each cycle, from -4 to 4.", Doc = "Each trit is added to the carry of the trit below it. The carry into the lowest trit is the constant +1. Two trits hold nine values." };
        Sig count = t.Wire("count", 2);
        Sig carry = t.Const(1, 1);
        List<Sig> sums = new List<Sig>();
        for (int i = 0; i < 2; i++)
        {
            sums.Add(t.Gate(Gates.Sum, "sum" + i, count[i], carry));
            carry = t.Gate(Gates.Cons, "carry" + i, count[i], carry);
        }
        t.Drive(count, t.Reg("value", Sig.Concat(sums), resetTo: 0));
        t.Output("Q", count);
        CircuitSimulator sim = new CircuitSimulator(Design.Elaborate(t.Build()));
        sim.Set("RST", 1);
        sim.Step();
        sim.Set("RST", -1);
        Console.WriteLine("Counter of two trits, eleven cycles after reset (it wraps after nine):");
        List<string> seen = new List<string>();
        for (int i = 0; i < 11; i++)
        {
            sim.Step();
            seen.Add(sim.Get("Q") + " (" + Show.Trits(sim.Get("Q"), 2) + ")");
        }
        Console.WriteLine("  " + string.Join("  ", seen));
    }
}
