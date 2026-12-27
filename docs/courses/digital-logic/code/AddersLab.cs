using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Hardware.Datapath;

namespace LogicCourse;

/// <summary>A half adder and a full adder in both worlds, checked on every input.</summary>
public static class AddersLab
{
    public static int Run()
    {
        int faults = 0;
        faults += CheckTernary("TernaryHalfAdder", BuildTernaryHalf(), false);
        faults += CheckTernary("FullAdder (library)", Adders.FullAdder, true);
        faults += CheckBinary("BinaryHalfAdder", BuildBinaryHalf(), false);
        faults += CheckBinary("BinaryFullAdder", BuildBinaryFull(), true);

        Console.WriteLine();
        Console.WriteLine("Four-trit ripple adder, a few sums (A + B + CIN):");
        CircuitSimulator sim = new CircuitSimulator(Design.Elaborate(Adders.Ripple(4)));
        int[,] cases = { { 13, 14, 0 }, { -20, 7, 0 }, { 40, 1, 0 }, { 5, -5, 1 } };
        for (int i = 0; i < cases.GetLength(0); i++)
        {
            sim.Set("A", cases[i, 0]);
            sim.Set("B", cases[i, 1]);
            sim.Set("CIN", cases[i, 2]);
            sim.Settle();
            int s = sim.Get("S");
            int cout = sim.Get("COUT");
            Console.WriteLine($"  {cases[i, 0],4} + {cases[i, 1],4} + {cases[i, 2]} = S {s,4} ({Show.Trits(s, 4)}), carry out {Show.Sign(cout)}   (81 * carry + S = {81 * cout + s})");
        }
        Console.WriteLine(faults == 0 ? "All adders agree with ordinary arithmetic." : faults + " faults.");
        return faults == 0 ? 0 : 1;
    }

    private static ModuleDef BuildTernaryHalf()
    {
        ModuleBuilder b = new ModuleBuilder("TernaryHalfAdder") { Title = "Half adder, ternary", Summary = "Adds two trits.", Doc = "SUM gives the trit that fits and CONS the carry. Together they give 3 * carry + sum = A + B." };
        Sig a = b.Input("A");
        Sig other = b.Input("B");
        b.Output("S", b.Gate(Gates.Sum, "sum", a, other));
        b.Output("COUT", b.Gate(Gates.Cons, "carry", a, other));
        return b.Build();
    }

    private static ModuleDef BuildBinaryHalf()
    {
        ModuleBuilder b = new ModuleBuilder("BinaryHalfAdder") { Title = "Half adder, binary", Summary = "Adds two bits.", Doc = "XOR gives the sum bit and AND the carry. A bit here is a trit that only takes - (0) and + (1)." };
        Sig a = b.Input("A", 1, NetRole.Data, true);
        Sig other = b.Input("B", 1, NetRole.Data, true);
        b.Output("S", b.Gate(Gates.Xor2, "sum", a, other), NetRole.Data, true);
        b.Output("COUT", b.Gate(Gates.And2, "carry", a, other), NetRole.Flag, true);
        return b.Build();
    }

    public static ModuleDef BuildBinaryFull()
    {
        ModuleBuilder b = new ModuleBuilder("BinaryFullAdder") { Title = "Full adder, binary", Summary = "Adds two bits and a carry bit.", Doc = "Two half adders in a row. The two carries are joined by OR, because they can never both be 1." };
        Sig a = b.Input("A", 1, NetRole.Data, true);
        Sig other = b.Input("B", 1, NetRole.Data, true);
        Sig carryIn = b.Input("CIN", 1, NetRole.Flag, true);
        Sig half = b.Gate(Gates.Xor2, "half_sum", a, other);
        Sig firstCarry = b.Gate(Gates.And2, "half_carry", a, other);
        Sig sum = b.Gate(Gates.Xor2, "sum", half, carryIn);
        Sig secondCarry = b.Gate(Gates.And2, "second_carry", half, carryIn);
        b.Output("S", sum, NetRole.Data, true);
        b.Output("COUT", b.Gate(Gates.Or2, "carry", firstCarry, secondCarry), NetRole.Flag, true);
        return b.Build();
    }

    private static int CheckTernary(string label, ModuleDef module, bool withCarryIn)
    {
        Design design = Design.Elaborate(module);
        CircuitSimulator sim = new CircuitSimulator(design);
        int checkedRows = 0;
        int faults = 0;
        foreach (int a in new[] { -1, 0, 1 })
        {
            foreach (int b in new[] { -1, 0, 1 })
            {
                foreach (int c in withCarryIn ? new[] { -1, 0, 1 } : new[] { 0 })
                {
                    sim.Set("A", a);
                    sim.Set("B", b);
                    if (withCarryIn)
                    {
                        sim.Set("CIN", c);
                    }
                    sim.Settle();
                    checkedRows++;
                    if (3 * sim.Get("COUT") + sim.Get("S") != a + b + c)
                    {
                        faults++;
                    }
                }
            }
        }
        Report(label, design, checkedRows, faults);
        return faults;
    }

    private static int CheckBinary(string label, ModuleDef module, bool withCarryIn)
    {
        Design design = Design.Elaborate(module);
        CircuitSimulator sim = new CircuitSimulator(design);
        int checkedRows = 0;
        int faults = 0;
        foreach (int a in new[] { 0, 1 })
        {
            foreach (int b in new[] { 0, 1 })
            {
                foreach (int c in withCarryIn ? new[] { 0, 1 } : new[] { 0 })
                {
                    sim.Set("A", 2 * a - 1);
                    sim.Set("B", 2 * b - 1);
                    if (withCarryIn)
                    {
                        sim.Set("CIN", 2 * c - 1);
                    }
                    sim.Settle();
                    checkedRows++;
                    int s = sim.Get("S") > 0 ? 1 : 0;
                    int cout = sim.Get("COUT") > 0 ? 1 : 0;
                    if (2 * cout + s != a + b + c)
                    {
                        faults++;
                    }
                }
            }
        }
        Report(label, design, checkedRows, faults);
        return faults;
    }

    private static void Report(string label, Design design, int rows, int faults)
    {
        int devices = TransistorTotals.Under(design.Root).Devices;
        Console.WriteLine($"{label,-22} gates {design.GateCount,2}  depth {design.Depth}  transistors {devices,3}  inputs tried {rows,2}  wrong {faults}");
    }
}
