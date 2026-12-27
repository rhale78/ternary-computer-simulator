using System.Collections.Concurrent;

namespace TernarySim.Circuits;

/// <summary>
/// The standard cells. Ternary cells carry data. Binary cells use only the - and + rails and carry control
/// signals; on those two levels minimum, maximum and inversion are ordinary AND, OR and NOT, so both kinds mix freely.
/// </summary>
public static class Gates
{
    private static readonly string[] One = ["A"];
    private static readonly string[] Two = ["A", "B"];
    private static readonly string[] Three = ["A", "B", "C"];

    public static readonly GateDef Sti = new("STI", "inverter", One, (int[] t) => -t[0])
    {
        Title = "Standard ternary inverter",
        Summary = "Swaps - and +, keeps 0. This is negation.",
    };

    public static readonly GateDef Nti = new("NTI", "nti", One, (int[] t) => t[0] < 0 ? 1 : -1)
    {
        Title = "Negative ternary inverter",
        Summary = "+ when the input is -, otherwise -. Detects a negative trit.",
    };

    public static readonly GateDef Pti = new("PTI", "pti", One, (int[] t) => t[0] > 0 ? -1 : 1)
    {
        Title = "Positive ternary inverter",
        Summary = "- when the input is +, otherwise +.",
    };

    public static readonly GateDef Buf = new("BUF", "buffer", One, (int[] t) => t[0])
    {
        Title = "Buffer",
        Summary = "Repeats the input with fresh drive strength.",
    };

    public static readonly GateDef Min = new("MIN", "min", Two, (int[] t) => Math.Min(t[0], t[1]))
    {
        Title = "Minimum (ternary AND)",
        Summary = "The lower of the two inputs.",
    };

    public static readonly GateDef Max = new("MAX", "max", Two, (int[] t) => Math.Max(t[0], t[1]))
    {
        Title = "Maximum (ternary OR)",
        Summary = "The higher of the two inputs.",
    };

    public static readonly GateDef Nmin = new("NMIN", "nmin", Two, (int[] t) => -Math.Min(t[0], t[1]))
    {
        Title = "Inverted minimum (ternary NAND)",
        Summary = "The lower input, inverted.",
    };

    public static readonly GateDef Nmax = new("NMAX", "nmax", Two, (int[] t) => -Math.Max(t[0], t[1]))
    {
        Title = "Inverted maximum (ternary NOR)",
        Summary = "The higher input, inverted.",
    };

    public static readonly GateDef Sum = new("SUM", "sum", Two, (int[] t) => ((t[0] + t[1] + 4) % 3) - 1)
    {
        Title = "Sum",
        Summary = "Adds two trits and keeps the result trit. The carry comes from CONS.",
    };

    public static readonly GateDef Cons = new("CONS", "cons", Two, (int[] t) => t[0] == t[1] ? t[0] : 0)
    {
        Title = "Consensus",
        Summary = "The common value when both inputs agree, else 0. This is the carry of a half adder.",
    };

    public static readonly GateDef Any = new("ANY", "any", Two, (int[] t) => Math.Sign(t[0] + t[1]))
    {
        Title = "Accept anything",
        Summary = "The sign of A + B: whichever input is not 0 wins; opposite inputs cancel.",
    };

    public static readonly GateDef Mul = new("MUL", "mul", Two, (int[] t) => t[0] * t[1])
    {
        Title = "Trit product",
        Summary = "Multiplies two trits. There is never a carry.",
    };

    public static readonly GateDef Lead = new("LEAD", "lead", ["HI", "LO"], (int[] t) => t[0] != 0 ? t[0] : t[1])
    {
        Title = "Leading trit",
        Summary = "HI unless it is 0, then LO. A tree of these finds the sign of a word.",
    };

    public static readonly GateDef Mux3 = new("MUX3", "mux3", ["S", "N", "Z", "P"], (int[] t) => t[0] < 0 ? t[1] : t[0] == 0 ? t[2] : t[3])
    {
        Title = "Three-way selector",
        Summary = "Passes N, Z or P depending on whether S is -, 0 or +.",
    };

    public static readonly GateDef Mux2 = new("MUX2", "mux2", ["S", "A", "B"], (int[] t) => t[0] < 0 ? t[1] : t[0] > 0 ? t[2] : 0, false, ["S"])
    {
        Title = "Two-way selector",
        Summary = "Passes A when the binary select is -, B when it is +.",
    };

    public static readonly GateDef Gate0 = new("GATE0", "gate0", ["EN", "A"], (int[] t) => t[0] > 0 ? t[1] : 0, false, ["EN"])
    {
        Title = "Zero gate",
        Summary = "Passes A while EN is +, otherwise gives 0.",
    };

    public static readonly GateDef IsZero = new("ISZ", "isz", One, (int[] t) => t[0] == 0 ? 1 : -1)
    {
        Title = "Zero detector",
        Summary = "+ when the input is 0, otherwise -.",
    };

    public static readonly GateDef IsPlus = new("ISP", "isp", One, (int[] t) => t[0] > 0 ? 1 : -1)
    {
        Title = "Plus detector",
        Summary = "+ when the input is +, otherwise -.",
    };

    public static readonly GateDef Same = new("SAME", "same", Two, (int[] t) => t[0] == t[1] ? 1 : -1)
    {
        Title = "Equality",
        Summary = "+ when both trits are equal, otherwise -.",
    };

    public static readonly GateDef Inv = new("INV", "inverter", One, (int[] t) => -t[0], true)
    {
        Title = "Binary inverter",
        Summary = "NOT for two-level signals: two transistors.",
    };

    public static readonly GateDef And2 = new("AND2", "and", Two, (int[] t) => Math.Min(t[0], t[1]), true)
    {
        Title = "Binary AND",
        Summary = "+ when both inputs are +.",
    };

    public static readonly GateDef And3 = new("AND3", "and", Three, (int[] t) => Math.Min(t[0], Math.Min(t[1], t[2])), true)
    {
        Title = "Binary AND, three inputs",
        Summary = "+ when all inputs are +.",
    };

    public static readonly GateDef Or2 = new("OR2", "or", Two, (int[] t) => Math.Max(t[0], t[1]), true)
    {
        Title = "Binary OR",
        Summary = "+ when at least one input is +.",
    };

    public static readonly GateDef Or3 = new("OR3", "or", Three, (int[] t) => Math.Max(t[0], Math.Max(t[1], t[2])), true)
    {
        Title = "Binary OR, three inputs",
        Summary = "+ when at least one input is +.",
    };

    public static readonly GateDef Nand2 = new("NAND2", "nand", Two, (int[] t) => -Math.Min(t[0], t[1]), true)
    {
        Title = "Binary NAND",
        Summary = "- only when both inputs are +.",
    };

    public static readonly GateDef Nor2 = new("NOR2", "nor", Two, (int[] t) => -Math.Max(t[0], t[1]), true)
    {
        Title = "Binary NOR",
        Summary = "+ only when both inputs are -.",
    };

    public static readonly GateDef Xor2 = new("XOR2", "xor", Two, (int[] t) => -(t[0] * t[1]), true)
    {
        Title = "Binary XOR",
        Summary = "+ when the inputs differ.",
    };

    public static readonly GateDef Xnor2 = new("XNOR2", "xnor", Two, (int[] t) => t[0] * t[1], true)
    {
        Title = "Binary XNOR",
        Summary = "+ when the inputs match.",
    };

    public static readonly TriStateDef TriState = new();

    public static readonly IReadOnlyList<GateDef> All =
    [
        Sti, Nti, Pti, Buf, Min, Max, Nmin, Nmax, Sum, Cons, Any, Mul, Lead, Mux3, Mux2, Gate0, IsZero, IsPlus, Same,
        Inv, And2, And3, Or2, Or3, Nand2, Nor2, Xor2, Xnor2,
    ];
}

/// <summary>Flip-flop variants, created on first use.</summary>
public static class Flops
{
    private static readonly ConcurrentDictionary<string, FlopDef> Cache = new();

    public static FlopDef Get(bool hasEnable, int? resetTo)
    {
        // The level of one trit. The cell is kept under its name, so a wrong one would spoil every other circuit, too.
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Math.Abs(resetTo ?? 0), 1, nameof(resetTo));
        string reset = resetTo switch
        {
            null => "",
            < 0 => "RN",
            0 => "RZ",
            _ => "RP",
        };
        string name = "DFF" + (hasEnable ? "E" : "") + reset;
        return Cache.GetOrAdd(name, (string key) => new FlopDef(key, hasEnable, resetTo)
        {
            Title = "Flip-flop" + (hasEnable ? " with enable" : "") + (resetTo.HasValue ? $", resets to {resetTo}" : ""),
            Summary = "Stores one trit. It takes the input when the clock rises to + and holds it until the next cycle.",
        });
    }
}

/// <summary>Cells repeated once per trit.</summary>
public static class VectorCells
{
    private static readonly ConcurrentDictionary<string, ModuleDef> Cache = new();

    /// <param name="cell">The one-trit cell to repeat.</param>
    /// <param name="width">How many copies.</param>
    /// <param name="shared">Ports wired to every copy, such as a select line or the clock.</param>
    public static ModuleDef Get(CellDef cell, int width, IReadOnlyCollection<string> shared)
    {
        string suffix = shared.Count == 0 ? "" : "_" + string.Join("_", shared.Order());
        return Cache.GetOrAdd($"{cell.Name}x{width}{suffix}", (string name) => Build(name, cell, width, shared));
    }

    private static ModuleDef Build(string name, CellDef cell, int width, IReadOnlyCollection<string> shared)
    {
        ModuleBuilder builder = new ModuleBuilder(name)
        {
            Title = $"{cell.Title} × {width}",
            Summary = cell.Summary,
            VectorOf = cell,
        };
        Dictionary<string, Sig> inputs = new Dictionary<string, Sig>();
        Dictionary<string, List<Sig>> outputs = new Dictionary<string, List<Sig>>();
        foreach (PortDef port in cell.Ports)
        {
            if (port.Direction == PortDirection.In)
            {
                inputs[port.Name] = builder.Input(port.Name, shared.Contains(port.Name) ? 1 : width, port.Role, port.Binary);
            }
            else
            {
                outputs[port.Name] = new List<Sig>();
            }
        }
        for (int i = 0; i < width; i++)
        {
            List<(string Port, Sig Value)> connections = new List<(string Port, Sig Value)>();
            foreach (KeyValuePair<string, Sig> input in inputs)
            {
                connections.Add((input.Key, shared.Contains(input.Key) ? input.Value : input.Value[i]));
            }
            ModuleInstance copy = builder.Add(cell, "t" + i, connections.ToArray());
            foreach (KeyValuePair<string, List<Sig>> output in outputs)
            {
                output.Value.Add(copy[output.Key]);
            }
        }
        foreach (PortDef port in cell.Ports.Where((PortDef p) => p.Direction != PortDirection.In))
        {
            builder.Output(port.Name, Sig.Concat(outputs[port.Name]), port.Role, port.Binary, port.TriState);
        }
        return builder.Build();
    }
}
