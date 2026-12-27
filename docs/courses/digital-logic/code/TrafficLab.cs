using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Hardware.Datapath;

namespace LogicCourse;

/// <summary>
/// A traffic light with three states (red, green, yellow) and one button. Red goes to green. Green stays green until the button is pressed, then goes to yellow.
/// Yellow goes to red. Built twice: with one trit of state, and with two bits of state.
/// </summary>
public static class TrafficLab
{
    private static readonly string[] Names = { "red", "green", "yellow" };

    public static int Run()
    {
        ModuleDef ternary = BuildTernary();
        ModuleDef binary = BuildBinary();
        Report("one trit of state ", ternary);
        Report("two bits of state ", binary);

        // The button script: how many cycles the button is held, in order.
        int[] button = { -1, -1, -1, 1, -1, -1, 1, 1, -1, -1, -1, -1 };
        CircuitSimulator a = new CircuitSimulator(Design.Elaborate(ternary));
        CircuitSimulator b = new CircuitSimulator(Design.Elaborate(binary));
        foreach (CircuitSimulator sim in new[] { a, b })
        {
            sim.Set("RST", 1);
            sim.Set("BTN", -1);
            sim.Step();
            sim.Set("RST", -1);
        }
        Console.WriteLine();
        Console.WriteLine("cycle  button  ternary  binary");
        int differences = 0;
        for (int i = 0; i < button.Length; i++)
        {
            string before = Lamp(a) + " / " + Lamp(b);
            a.Set("BTN", button[i]);
            b.Set("BTN", button[i]);
            a.Step();
            b.Step();
            if (Lamp(a) != Lamp(b))
            {
                differences++;
            }
            Console.WriteLine($"{i + 1,4}   {(button[i] > 0 ? "pressed" : "-      "),-7}  {Lamp(a),-7}  {Lamp(b),-7}   (was {before})");
        }
        Console.WriteLine("Both lights agreed in every cycle: " + (differences == 0));
        return differences == 0 ? 0 : 1;
    }

    private static string Lamp(CircuitSimulator sim)
    {
        for (int i = 0; i < 3; i++)
        {
            if (sim.Get(new[] { "R", "G", "Y" }[i]) > 0)
            {
                return Names[i];
            }
        }
        return "none";
    }

    public static ModuleDef BuildTernary()
    {
        LogicPort[] inputs = { new LogicPort("STATE"), new LogicPort("BTN", 1, true) };
        LogicPort[] next = { new LogicPort("NEXT") };
        // States: red = -, green = 0, yellow = +.
        ModuleDef nextLogic = Logic.Synthesize("TrafficNext3", inputs, next, (int[] v) => new int?[] { v[0] < 0 ? 0 : v[0] == 0 ? (v[1] > 0 ? 1 : 0) : -1 });
        ModuleBuilder b = new ModuleBuilder("Traffic3") { Title = "Traffic light, one trit of state", Summary = "Three states in one trit.", Doc = "The state is one trit: red is -, green is 0 and yellow is +. The next state comes from a synthesised truth table, and the lamps are three detectors." };
        Sig button = b.Input("BTN", 1, NetRole.Control, true);
        Sig state = b.Wire("state", 1);
        ModuleInstance logic = b.Add(nextLogic, "next_state", ("STATE", state), ("BTN", button));
        b.Drive(state, b.Reg("state_reg", logic["NEXT"], resetTo: -1));
        b.Output("R", b.Gate(Gates.Nti, "lamp_red", state), NetRole.Control, true);
        b.Output("G", b.Gate(Gates.IsZero, "lamp_green", state), NetRole.Control, true);
        b.Output("Y", b.Gate(Gates.IsPlus, "lamp_yellow", state), NetRole.Control, true);
        return b.Build();
    }

    private static ModuleDef BuildBinary()
    {
        // States: red = 00, green = 01, yellow = 10. S0 is the lower bit. The code 11 never happens.
        LogicPort[] inputs = { new LogicPort("S0", 1, true), new LogicPort("S1", 1, true), new LogicPort("BTN", 1, true) };
        LogicPort[] next = { new LogicPort("N0", 1, true), new LogicPort("N1", 1, true) };
        ModuleDef nextLogic = Logic.Synthesize("TrafficNext2", inputs, next, (int[] v) =>
        {
            int state = (v[0] > 0 ? 1 : 0) + (v[1] > 0 ? 2 : 0);
            if (state == 3)
            {
                return null;
            }
            int target = state == 0 ? 1 : state == 1 ? (v[2] > 0 ? 2 : 1) : 0;
            return new int?[] { (target & 1) != 0 ? 1 : -1, (target & 2) != 0 ? 1 : -1 };
        });
        LogicPort[] stateIn = { new LogicPort("S0", 1, true), new LogicPort("S1", 1, true) };
        LogicPort[] lamps = { new LogicPort("R", 1, true), new LogicPort("G", 1, true), new LogicPort("Y", 1, true) };
        ModuleDef lampLogic = Logic.Synthesize("TrafficLamps2", stateIn, lamps, (int[] v) =>
        {
            int state = (v[0] > 0 ? 1 : 0) + (v[1] > 0 ? 2 : 0);
            return state == 3 ? null : new int?[] { state == 0 ? 1 : -1, state == 1 ? 1 : -1, state == 2 ? 1 : -1 };
        });
        ModuleBuilder b = new ModuleBuilder("Traffic2") { Title = "Traffic light, two bits of state", Summary = "Three states in two bits.", Doc = "The state is two bits: red is 00, green is 01 and yellow is 10, and the code 11 never happens. The next state and the lamps come from synthesised truth tables that use that." };
        Sig button = b.Input("BTN", 1, NetRole.Control, true);
        Sig state = b.Wire("state", 2);
        ModuleInstance logic = b.Add(nextLogic, "next_state", ("S0", state[0]), ("S1", state[1]), ("BTN", button));
        b.Drive(state, b.Reg("state_reg", Sig.Concat(logic["N0"], logic["N1"]), resetTo: -1));
        ModuleInstance decode = b.Add(lampLogic, "lamps", ("S0", state[0]), ("S1", state[1]));
        b.Output("R", decode["R"], NetRole.Control, true);
        b.Output("G", decode["G"], NetRole.Control, true);
        b.Output("Y", decode["Y"], NetRole.Control, true);
        return b.Build();
    }

    private static void Report(string label, ModuleDef module)
    {
        Design design = Design.Elaborate(module);
        Console.WriteLine($"{label}: gates {design.GateCount}, flip-flops {design.FlopCount}, depth {design.Depth}, transistors {TransistorTotals.Under(design.Root).Devices}");
    }
}
