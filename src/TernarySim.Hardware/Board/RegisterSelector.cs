using System.Collections.Concurrent;
using TernarySim.Circuits;

namespace TernarySim.Hardware.Chips;

/// <summary>Reads one of the nine registers of a chip.</summary>
internal static class RegisterSelector
{
    private static readonly ConcurrentDictionary<int, ModuleDef> Modules = new();

    /// <summary>REG(2), and the contents of the registers -4 to 4 on MINUS4 to MINUS1, ZERO and PLUS1 to PLUS4 -> Q.</summary>
    public static ModuleDef For(int width)
    {
        return Modules.GetOrAdd(width, Create);
    }

    /// <summary>The name of the input for a register.</summary>
    public static string Port(int register)
    {
        return register == 0 ? "ZERO" : (register < 0 ? "MINUS" : "PLUS") + Math.Abs(register);
    }

    private static ModuleDef Create(int width)
    {
        ModuleBuilder b = new ModuleBuilder("RegisterSelector" + width)
        {
            Title = "Register selector",
            Summary = "Passes on the register whose number stands on the two register wires.",
            Doc = "A port number is 9 · device + register, and the register is what the two lowest trits say: from -4 to 4. So nothing has to be decoded. "
                + "The first trit picks one of three registers in each of three groups, the second trit picks the group.\n\n"
                + "Nine registers take two wires and four three-way selectors per trit. In binary eight registers take three wires and seven two-way selectors.\n\n"
                + "A selector only connects one of its inputs with its output, it has no strength of its own. After two of them in a row an amplifier makes the levels strong again, because behind it waits the long data bus.",
        };
        Sig register = b.Input("REG", 2, NetRole.Address);
        Sig[] inputs = Enumerable.Range(-4, 9).Select((int i) => b.Input(Port(i), width)).ToArray();
        // One wire for all selectors of a trit would be slow, so each group has its own amplifier.
        Sig low = b.Amplify("low_amplifiers", register[0], 3);
        string[] names = ["minus_group", "zero_group", "plus_group"];
        Sig[] groups = Enumerable.Range(0, 3)
            .Select((int i) => b.Gate(Gates.Mux3, names[i], low[i], inputs[3 * i], inputs[(3 * i) + 1], inputs[(3 * i) + 2]))
            .ToArray();
        Sig chosen = b.Gate(Gates.Mux3, "pick_group", register[1], groups[0], groups[1], groups[2]);
        b.Output("Q", b.Gate(Gates.Buf, "amplifier", chosen), NetRole.Data);
        return b.Build();
    }
}
