using System.Collections.Concurrent;
using TernarySim.Circuits;

namespace TernarySim.Hardware.Cpu;

/// <summary>Short forms for the gates that control logic uses all the time, and small parts shared by several stages.</summary>
internal static class Wiring
{
    private static readonly ConcurrentDictionary<int, ModuleDef> Incrementers = new();
    private static readonly ConcurrentDictionary<(int Width, bool GoesOn), ModuleDef> IncrementerBlocks = new();

    /// <summary>+ when every input is +. More than three inputs become a tree.</summary>
    public static Sig And(this ModuleBuilder b, string name, params Sig[] inputs)
    {
        return Tree(b, name, inputs, Gates.And2, Gates.And3);
    }

    /// <summary>+ when any input is +.</summary>
    public static Sig Or(this ModuleBuilder b, string name, params Sig[] inputs)
    {
        return Tree(b, name, inputs, Gates.Or2, Gates.Or3);
    }

    public static Sig Not(this ModuleBuilder b, string name, Sig input)
    {
        return b.Gate(Gates.Inv, name, input);
    }

    /// <summary>One of two signals, chosen by a yes-or-no signal.</summary>
    public static Sig Pick(this ModuleBuilder b, string name, Sig select, Sig whenNo, Sig whenYes)
    {
        return b.Gate(Gates.Mux2, name, select, whenNo, whenYes);
    }

    /// <summary>Widens a number. Balanced ternary needs no sign extension, only zeros.</summary>
    public static Sig Widen(this ModuleBuilder b, Sig value, int width)
    {
        return value.Width == width ? value : Sig.Concat(value, b.Const(0, width - value.Width));
    }

    /// <summary>A -> S = A + 1 for any width.</summary>
    public static ModuleDef Incrementer(int width)
    {
        return Incrementers.GetOrAdd(width, CreateIncrementer);
    }

    private static Sig Tree(ModuleBuilder b, string name, Sig[] inputs, GateDef two, GateDef three)
    {
        List<Sig> level = inputs.ToList();
        int number = 0;
        while (level.Count > 3)
        {
            List<Sig> next = new List<Sig>();
            for (int i = 0; i < level.Count; i += 3)
            {
                int count = Math.Min(3, level.Count - i);
                next.Add(count switch
                {
                    1 => level[i],
                    2 => b.Gate(two, $"{name}_part{++number}", level[i], level[i + 1]),
                    _ => b.Gate(three, $"{name}_part{++number}", level[i], level[i + 1], level[i + 2]),
                });
            }
            level = next;
        }
        return level.Count switch
        {
            1 => level[0],
            2 => b.Gate(two, name, level[0], level[1]),
            _ => b.Gate(three, name, level[0], level[1], level[2]),
        };
    }

    private static ModuleDef CreateIncrementer(int width)
    {
        // Below this width, blocks save nothing worth the extra level to open.
        return width < 8 ? CreateShortIncrementer(width) : CreateBlockIncrementer(width);
    }

    private static ModuleDef CreateShortIncrementer(int width)
    {
        ModuleBuilder b = new ModuleBuilder("AddOne" + width)
        {
            Title = "Add one",
            Summary = "Adds 1 to a number with one half adder per trit.",
            Doc = "Adding a constant needs only half adders: a SUM gate for the trit and a CONS gate for the carry. The carry goes on only where a trit was + already.",
        };
        Sig number = b.Input("A", width);
        Sig carry = b.Const(1, 1);
        List<Sig> sums = new List<Sig>();
        for (int i = 0; i < width; i++)
        {
            sums.Add(b.Gate(Gates.Sum, "sum" + i, number[i], carry));
            if (i < width - 1)
            {
                carry = b.Gate(Gates.Cons, "carry" + i, number[i], carry);
            }
        }
        b.Output("S", Sig.Concat(sums));
        return b.Build();
    }

    private static ModuleDef CreateBlockIncrementer(int width)
    {
        ModuleBuilder b = new ModuleBuilder("AddOne" + width)
        {
            Title = "Add one",
            Summary = "Adds 1 to a number with half adders, and lets the carry skip whole blocks.",
            Doc = "Adding a constant needs only half adders. The carry goes on only where a trit was + already, so a block needs just one gate to say whether the carry gets past it.\n\n"
                + "Every block says at once whether all its trits are +. The gates named carry combine that with the first block, so the carry reaches the last block after two gates and does not walk from block to block.",
        };
        Sig number = b.Input("A", width);
        Sig carry = b.Const(1, 1);
        Sig first = carry;
        Sig between = carry;
        List<Sig> sums = new List<Sig>();
        for (int start = 0, size = 3; start < width; start += size, size++)
        {
            int end = Math.Min(start + size, width);
            ModuleInstance block = b.Add(IncrementerBlocks.GetOrAdd((end - start, end < width), CreateIncrementerBlock), "block" + sums.Count, ("A", number[start..end]), ("CIN", carry));
            sums.Add(block["S"]);
            if (end < width)
            {
                // 2026-12-25: the carry no longer goes through every block, since the bus of the board has become slower with U19.
                // carry = block["COUT"];
                if (sums.Count == 1)
                {
                    first = b.Gate(Gates.Cons, "carry1", block["ALL"], carry);
                    carry = first;
                    continue;
                }
                between = sums.Count == 2 ? block["ALL"] : b.Gate(Gates.Cons, "between" + sums.Count, between, block["ALL"]);
                carry = b.Gate(Gates.Cons, "carry" + sums.Count, between, first);
            }
        }
        b.Output("S", Sig.Concat(sums));
        return b.Build();
    }
    /// <summary>A, CIN (+ or 0) -> S, ALL (+ while all trits are +). The last block has no ALL.</summary>
    private static ModuleDef CreateIncrementerBlock((int Width, bool GoesOn) key)
    {
        ModuleBuilder b = new ModuleBuilder("AddOneBlock" + key.Width + (key.GoesOn ? "" : "Last"))
        {
            Title = $"Add one, block of {key.Width}",
            Summary = "Half adders that all get their carry at the same time.",
            Doc = "While the carry is still on its way, a chain of CONS gates works out which of the lowest trits are all +, because CONS is + only when both inputs are. "
                + "When the carry arrives, one more CONS gate per trit combines the two. So the carry passes a single gate on its way to any trit. ALL is the end of the chain and tells the blocks above.",
        };
        Sig number = b.Input("A", key.Width);
        Sig arriving = b.Input("CIN");
        Sig below = arriving;
        Sig allPlus = number[0];
        List<Sig> sums = new List<Sig>();
        for (int i = 0; i < key.Width; i++)
        {
            sums.Add(b.Gate(Gates.Sum, "sum" + i, number[i], below));
            if (i < key.Width - 1 || key.GoesOn)
            {
                allPlus = i == 0 ? allPlus : b.Gate(Gates.Cons, "all_plus" + i, allPlus, number[i]);
                if (i < key.Width - 1)
                {
                    below = b.Gate(Gates.Cons, "carry" + i, allPlus, arriving);
                }
            }
        }
        b.Output("S", Sig.Concat(sums));
        if (key.GoesOn)
        {
            b.Output("ALL", allPlus);
        }
        return b.Build();
    }
}
