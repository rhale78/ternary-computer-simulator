using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace TernarySim.Circuits.Transistors;

/// <summary>Stages that appear in many cells.</summary>
internal static class StandardStages
{
    /// <summary>+ only when x is -. Returns the output node.</summary>
    public static int Nti(CircuitBuilder b, int x, string name, string? group, int? output = null, bool feedback = false)
    {
        int y = output ?? b.Signal($"NTI({name})", $"+ when {name} is -, otherwise -");
        b.Static("NTI", group, y, SwitchSpec.PHigh(x, name + " is -"), null, SwitchSpec.N(x, name + " is 0 or +"), feedback);
        return y;
    }

    /// <summary>- only when x is +.</summary>
    public static int Pti(CircuitBuilder b, int x, string name, string? group, int? output = null, bool feedback = false)
    {
        int y = output ?? b.Signal($"PTI({name})", $"- when {name} is +, otherwise +");
        b.Static("PTI", group, y, SwitchSpec.P(x, name + " is - or 0"), null, SwitchSpec.NHigh(x, name + " is +"), feedback);
        return y;
    }

    /// <summary>Inverter for a signal that only uses the outer levels.</summary>
    public static int Not(CircuitBuilder b, int x, string name, string? group, int? output = null)
    {
        int y = output ?? b.Signal("not " + name, $"{name} inverted");
        b.Static("INV", group, y, SwitchSpec.P(x, name + " is -"), null, SwitchSpec.N(x, name + " is +"));
        return y;
    }

    /// <summary>Standard ternary inverter: two decoders and an output stage, eight devices.</summary>
    /// <returns>The outputs of the two decoders.</returns>
    public static (int Nti, int Pti) Sti(CircuitBuilder b, int x, string name, int output, string? decodeGroup, string? group, bool feedback = false)
    {
        int nti = Nti(b, x, name, decodeGroup, null, feedback);
        int pti = Pti(b, x, name, decodeGroup, null, feedback);
        StiOutput(b, x, name, nti, pti, output, group, feedback);
        return (nti, pti);
    }

    /// <summary>The last four devices of an STI. A second one can share the decoders of the first.</summary>
    public static void StiOutput(CircuitBuilder b, int x, string name, int nti, int pti, int output, string? group, bool feedback = false)
    {
        b.Static(
            "STI output",
            group,
            output,
            SwitchSpec.PHigh(x, name + " is -"),
            SwitchSpec.Series(SwitchSpec.P(nti, name + " is 0 or +"), SwitchSpec.N(pti, name + " is - or 0")),
            SwitchSpec.NHigh(x, name + " is +"),
            feedback);
    }
}

/// <summary>The transistor circuit of every cell that has one.</summary>
public static class TransistorLibrary
{
    private static readonly ConcurrentDictionary<string, TransistorCircuit> Cache = new();

    /// <summary>The circuit of a gate, flip-flop, bus driver or memory cell. Built on first use.</summary>
    public static TransistorCircuit For(CellDef cell)
    {
        return TryFor(cell, out TransistorCircuit? circuit)
            ? circuit
            : throw new ArgumentException($"{cell.Name} has no transistor circuit.");
    }

    /// <summary>False for constants, passive parts, modules and all macros but the memory cell.</summary>
    public static bool TryFor(CellDef cell, [NotNullWhen(true)] out TransistorCircuit? circuit)
    {
        circuit = cell is GateDef or FlopDef or TriStateDef || cell == MemoryCell.Def ? Cache.GetOrAdd(cell.Name, (string _) => Build(cell)) : null;
        return circuit is not null;
    }

    private static TransistorCircuit Build(CellDef cell)
    {
        return cell switch
        {
            FlopDef flop => FlopCircuit.Build(flop),
            TriStateDef => BuildBusDriver(cell),
            GateDef gate => BuildGate(gate),
            MacroDef => MemoryCell.Build(),
            _ => throw new ArgumentException("No circuit."),
        };
    }

    private static TransistorCircuit BuildGate(GateDef gate)
    {
        if (!Gates.All.Contains(gate))
        {
            return NetworkSynthesizer.Build(gate);
        }
        CircuitBuilder b = new CircuitBuilder();
        int[] x = gate.InputNames.Select(b.Input).ToArray();
        int y = b.Output(GateDef.OutputName);
        switch (gate.Name)
        {
            case "NTI":
                StandardStages.Nti(b, x[0], "A", null, y);
                break;
            case "PTI":
                StandardStages.Pti(b, x[0], "A", null, y);
                break;
            case "INV":
                StandardStages.Not(b, x[0], "A", null, y);
                break;
            case "STI":
                StandardStages.Sti(b, x[0], "A", y, "decode A", null);
                break;
            case "NAND2":
                Nand(b, gate, x, y, null);
                break;
            case "NOR2":
                Nor(b, gate, x, y, null);
                break;
            case "AND2" or "AND3":
            {
                int nand = b.Signal("NAND", "- only when all inputs are +");
                Nand(b, gate, x, nand, "NAND");
                StandardStages.Not(b, nand, "NAND", "output inverter", y);
                break;
            }
            case "OR2" or "OR3":
            {
                int nor = b.Signal("NOR", "+ only when all inputs are -");
                Nor(b, gate, x, nor, "NOR");
                StandardStages.Not(b, nor, "NOR", "output inverter", y);
                break;
            }
            case "XOR2" or "XNOR2":
                Parity(b, x, y, gate.Name == "XOR2");
                break;
            case "MUX3":
                Mux3(b, x, y);
                break;
            case "MUX2":
            {
                int notS = b.Signal("not S", "S inverted");
                b.Pass("select", "pass", y,
                [
                    new PassRowSpec(x[1], new PassSpec(notS, x[0], "S is -")),
                    new PassRowSpec(x[2], new PassSpec(x[0], notS, "S is +")),
                ]);
                b.NextBand();
                StandardStages.Not(b, x[0], "S", "decode S", notS);
                break;
            }
            case "GATE0":
            {
                int notEnable = b.Signal("not EN", "EN inverted");
                b.Pass("select", "pass", y,
                    [new PassRowSpec(x[1], new PassSpec(x[0], notEnable, "EN is +"))],
                    new TieSpec(TransistorCircuit.RailZero, SwitchSpec.N(notEnable, "EN is -")));
                b.NextBand();
                StandardStages.Not(b, x[0], "EN", "decode EN", notEnable);
                break;
            }
            default:
                return NetworkSynthesizer.Build(gate);
        }
        return b.Build(gate.Name);
    }

    /// <summary>P devices in parallel, N devices in series.</summary>
    private static void Nand(CircuitBuilder b, GateDef gate, int[] x, int output, string? group)
    {
        b.Static("NAND", group, output,
            SwitchSpec.Parallel(x.Select((int node, int i) => SwitchSpec.P(node, gate.InputNames[i] + " is -"))),
            null,
            SwitchSpec.Series(x.Select((int node, int i) => SwitchSpec.N(node, gate.InputNames[i] + " is +"))));
    }

    /// <summary>P devices in series, N devices in parallel.</summary>
    private static void Nor(CircuitBuilder b, GateDef gate, int[] x, int output, string? group)
    {
        b.Static("NOR", group, output,
            SwitchSpec.Series(x.Select((int node, int i) => SwitchSpec.P(node, gate.InputNames[i] + " is -"))),
            null,
            SwitchSpec.Parallel(x.Select((int node, int i) => SwitchSpec.N(node, gate.InputNames[i] + " is +"))));
    }

    private static void Parity(CircuitBuilder b, int[] x, int output, bool plusWhenDifferent)
    {
        int notA = StandardStages.Not(b, x[0], "A", "invert A");
        b.NextBand();
        int notB = StandardStages.Not(b, x[1], "B", "invert B");
        b.NextColumn();
        SwitchSpec P(int node, string condition)
        {
            return SwitchSpec.P(node, condition);
        }

        SwitchSpec N(int node, string condition)
        {
            return SwitchSpec.N(node, condition);
        }

        SwitchSpec differentUp = SwitchSpec.Parallel(
            SwitchSpec.Series(P(notA, "A is +"), P(x[1], "B is -")),
            SwitchSpec.Series(P(x[0], "A is -"), P(notB, "B is +")));
        SwitchSpec equalUp = SwitchSpec.Parallel(
            SwitchSpec.Series(P(notA, "A is +"), P(notB, "B is +")),
            SwitchSpec.Series(P(x[0], "A is -"), P(x[1], "B is -")));
        SwitchSpec differentDown = SwitchSpec.Parallel(
            SwitchSpec.Series(N(x[0], "A is +"), N(notB, "B is -")),
            SwitchSpec.Series(N(notA, "A is -"), N(x[1], "B is +")));
        SwitchSpec equalDown = SwitchSpec.Parallel(
            SwitchSpec.Series(N(x[0], "A is +"), N(x[1], "B is +")),
            SwitchSpec.Series(N(notA, "A is -"), N(notB, "B is -")));
        b.Static("output", null, output, plusWhenDifferent ? differentUp : equalUp, null, plusWhenDifferent ? equalDown : differentDown);
    }

    /// <summary>One transmission gate for each outer level of S and two in series for the middle level.</summary>
    private static void Mux3(CircuitBuilder b, int[] x, int output)
    {
        int nti = b.Signal("NTI(S)", "+ when S is -, otherwise -");
        int notNti = b.Signal("not NTI(S)", "+ when S is 0 or +, otherwise -");
        int pti = b.Signal("PTI(S)", "- when S is +, otherwise +");
        int notPti = b.Signal("not PTI(S)", "+ when S is +, otherwise -");
        b.Pass("select", "pass", output,
        [
            new PassRowSpec(x[1], new PassSpec(nti, notNti, "S is -")),
            new PassRowSpec(x[2], new PassSpec(pti, notPti, "S is - or 0"), new PassSpec(notNti, nti, "S is 0 or +")),
            new PassRowSpec(x[3], new PassSpec(notPti, pti, "S is +")),
        ]);
        b.NextBand();
        StandardStages.Nti(b, x[0], "S", "decode S", nti);
        StandardStages.Not(b, nti, "NTI(S)", "decode S", notNti);
        StandardStages.Pti(b, x[0], "S", "decode S", pti);
        StandardStages.Not(b, pti, "PTI(S)", "decode S", notPti);
    }

    private static TransistorCircuit BuildBusDriver(CellDef cell)
    {
        CircuitBuilder b = new CircuitBuilder();
        int enable = b.Input("EN");
        int data = b.Input("A");
        int y = b.Output("Y");
        int notEnable = b.Signal("not EN", "EN inverted");
        b.Pass("switch", "pass", y, [new PassRowSpec(data, new PassSpec(enable, notEnable, "EN is +"))]);
        b.NextBand();
        StandardStages.Not(b, enable, "EN", "decode EN", notEnable);
        return b.Build(cell.Name, true);
    }
}
