namespace TernarySim.Circuits.Transistors;

/// <summary>
/// One cell of a static memory. The arrays of the memory chips have millions of them and are simulated as numbers; this one can be looked into.
/// </summary>
public static class MemoryCell
{
    /// <summary>The node of the loop that holds the trit, and the pin that tells the page which one it is.</summary>
    public const string Kept = "KEPT";

    public static readonly MacroDef Def = new MacroDef("MEMCELL",
    [
        new PortDef("D", PortDirection.In, 1),
        new PortDef("STORE", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("NOT_STORE", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("OPEN", PortDirection.In, 1, NetRole.Control, true),
        new PortDef("NOT_OPEN", PortDirection.In, 1, NetRole.Control, true),
        new PortDef(Kept, PortDirection.In, 1),
        new PortDef("BIT", PortDirection.Out, 1, NetRole.Data, false, true),
    ])
    {
        Title = "Memory cell",
        Summary = "Keeps one trit as long as the power is on: 22 transistors.",
        Doc = "Two standard inverters in a loop: the second one turns back what the first one has turned over, so each of the three levels holds itself. Unlike a flip-flop the cell has no clock and only one loop, and that makes it less than half as large.\n\n"
            + "**Writing:** while STORE is +, the loop is open and D goes in. When STORE falls, the loop closes around the new trit.\n\n"
            + "**Reading:** while OPEN is +, the cell drives the bit line that it shares with all cells of its column. All others there are silent.\n\n"
            + "The inverted lines NOT_STORE and NOT_OPEN are made once for a whole line of cells. KEPT is no wire: it tells this page which trit is in the loop.",
    };

    /// <summary>Levels in the order that the circuit takes them.</summary>
    public static byte[] Inputs(byte data, bool stores, bool open)
    {
        return [data, LevelOf(stores), LevelOf(!stores), LevelOf(open), LevelOf(!open)];
    }

    /// <summary>A cell at rest that was given this trit.</summary>
    public static SwitchSolution Holding(byte trit)
    {
        TransistorCircuit circuit = TransistorLibrary.For(Def);
        return SwitchSolver.Solve(circuit, Inputs(trit, false, false), SwitchSolver.Solve(circuit, Inputs(trit, true, false)));
    }

    internal static TransistorCircuit Build()
    {
        CircuitBuilder b = new CircuitBuilder();
        int data = b.Input("D");
        int store = b.Input("STORE");
        int notStore = b.Input("NOT_STORE");
        int open = b.Input("OPEN");
        int notOpen = b.Input("NOT_OPEN");
        int bit = b.Output("BIT");
        int kept = b.Signal(Kept, "the trit in the cell");
        int inverse = b.Signal("inverse", "the trit turned over");
        int back = b.Signal("back", "turned over twice: the same trit again, on its way back");
        b.Pass("write switch", "write switch", kept, [new PassRowSpec(data, new PassSpec(store, notStore, "STORE is +"))]);
        StandardStages.Sti(b, kept, Kept, inverse, "first inverter", "first inverter");
        b.Pass("read switch", "read switch", bit, [new PassRowSpec(back, new PassSpec(open, notOpen, "OPEN is +"))]);
        b.NextBand();
        StandardStages.Sti(b, inverse, "inverse", back, "second inverter", "second inverter", true);
        b.Pass("loop switch", "loop switch", kept, [new PassRowSpec(back, new PassSpec(notStore, store, "STORE is -"))], null, true);
        return b.Build(Def.Name, true);
    }

    private static byte LevelOf(bool on)
    {
        return on ? Level.Plus : Level.Minus;
    }
}
