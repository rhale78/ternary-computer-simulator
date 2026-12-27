using System.Collections.Concurrent;
using TernarySim.Circuits;

namespace TernarySim.Hardware.Datapath;

/// <summary>Adders. Ports: A, B, CIN(1) -> S, COUT(1).</summary>
public static class Adders
{
    private static readonly ConcurrentDictionary<int, ModuleDef> RippleCache = new();
    private static readonly ConcurrentDictionary<int, ModuleDef> SelectCache = new();
    private static readonly ConcurrentDictionary<int, ModuleDef> BlockCache = new();
    private static readonly Lazy<ModuleDef> FullAdderModule = new(CreateFullAdder);

    /// <summary>Adds two trits and a carry.</summary>
    public static ModuleDef FullAdder => FullAdderModule.Value;

    /// <summary>The smallest adder: the carry walks from trit to trit.</summary>
    public static ModuleDef Ripple(int width)
    {
        return RippleCache.GetOrAdd(width, CreateRipple);
    }

    /// <summary>A faster, larger adder: each block is computed for all three carries and the right answer is picked.</summary>
    public static ModuleDef Select(int width)
    {
        return SelectCache.GetOrAdd(width, CreateSelect);
    }

    internal static ModuleDef Get(int width, bool fast)
    {
        return fast ? Select(width) : Ripple(width);
    }

    private static ModuleDef CreateFullAdder()
    {
        ModuleBuilder b = new ModuleBuilder("FullAdder")
        {
            Title = "Full adder",
            Summary = "Adds two trits and a carry trit.",
            Doc = "Two half adders in a row. SUM gives the result trit and CONS (consensus) the carry: only 1+1 and -1-1 leave the range of a single trit, "
                + "so a carry appears exactly when both inputs agree and are not 0. "
                + "The two carries can never add up to 2, and if they are opposite they cancel, so the simple ANY gate joins them. "
                + "The three inputs range from -3 to 3, and two trits of output cover -4 to 4. "
                + "The carry may be -1, which is why the same adder also subtracts.",
        };
        Sig a = b.Input("A");
        Sig other = b.Input("B");
        Sig carryIn = b.Input("CIN");
        Sig half = b.Gate(Gates.Sum, "half_sum", a, other);
        Sig firstCarry = b.Gate(Gates.Cons, "half_carry", a, other);
        Sig sum = b.Gate(Gates.Sum, "sum", half, carryIn);
        Sig secondCarry = b.Gate(Gates.Cons, "second_carry", carryIn, half);
        b.Output("S", sum);
        // The carry comes last, and input A is the faster one of both gates in its way.
        b.Output("COUT", b.Gate(Gates.Any, "carry", secondCarry, firstCarry));
        return b.Build();
    }

    private static ModuleDef CreateRipple(int width)
    {
        ModuleBuilder b = new ModuleBuilder("RippleAdder" + width)
        {
            Title = $"Ripple adder, {width} trits",
            Summary = "A chain of full adders; the carry walks from the lowest trit to the highest.",
            Doc = "This is addition as done on paper, one full adder per trit. It is the smallest adder, but in the worst case the carry has to pass through every stage before the top trit is right. "
                + $"A binary adder with the same range needs {Math.Ceiling(width * Math.Log2(3))} stages instead of {width}. "
                + "Negative numbers need no special care, because the sign is simply part of the digits.",
        };
        Sig a = b.Input("A", width);
        Sig other = b.Input("B", width);
        Sig carry = b.Input("CIN");
        List<Sig> sums = new List<Sig>();
        for (int i = 0; i < width; i++)
        {
            ModuleInstance adder = b.Add(FullAdder, "fa" + i, ("A", a[i]), ("B", other[i]), ("CIN", carry));
            sums.Add(adder["S"]);
            carry = adder["COUT"];
        }
        b.Output("S", Sig.Concat(sums));
        b.Output("COUT", carry);
        return b.Build();
    }

    private static ModuleDef CreateSelect(int width)
    {
        ModuleBuilder b = new ModuleBuilder("SelectAdder" + width)
        {
            Title = $"Carry-select adder, {width} trits",
            Summary = "Splits the word into blocks, prepares each block for every possible carry and picks the right one.",
            Doc = "A block does not wait for its carry. It adds three times at once, for a carry of -, 0 and +, and a three-way selector passes the right answer as soon as the carry arrives. "
                + "Binary needs two copies per block; ternary needs three, but one selector gate still decides. "
                + "Each block is one trit longer than the one before, because the carry reaches it one selector later and it can use that time. "
                + "The price for the shorter path is about three times as many gates as the ripple adder.",
        };
        Sig a = b.Input("A", width);
        Sig other = b.Input("B", width);
        Sig carry = b.Input("CIN");
        List<Sig> sums = new List<Sig>();
        int start = 0;
        int size = 3;
        while (start < width)
        {
            int take = Math.Min(size, width - start);
            ModuleDef block = start == 0 ? Ripple(take) : BlockCache.GetOrAdd(take, CreateBlock);
            ModuleInstance part = b.Add(block, "block" + sums.Count, ("A", a.Slice(start, take)), ("B", other.Slice(start, take)), ("CIN", carry));
            sums.Add(part["S"]);
            carry = part["COUT"];
            start += take;
            size++;
        }
        b.Output("S", Sig.Concat(sums));
        b.Output("COUT", carry);
        return b.Build();
    }

    private static ModuleDef CreateBlock(int width)
    {
        ModuleBuilder b = new ModuleBuilder("CarrySelectBlock" + width)
        {
            Title = $"Carry-select block, {width} trits",
            Summary = "Three short adders, one per possible carry, and a selector.",
            Doc = "All three sums are ready before the carry comes in. The carry then acts as the select input of a three-way selector, so it passes the whole block in the time of a single gate.",
        };
        Sig a = b.Input("A", width);
        Sig other = b.Input("B", width);
        Sig carry = b.Input("CIN");
        ModuleInstance minus = b.Add(Ripple(width), "if_minus", ("A", a), ("B", other), ("CIN", b.Const(-1, 1)));
        ModuleInstance zero = b.Add(Ripple(width), "if_zero", ("A", a), ("B", other), ("CIN", b.Const(0, 1)));
        ModuleInstance plus = b.Add(Ripple(width), "if_plus", ("A", a), ("B", other), ("CIN", b.Const(1, 1)));
        b.Output("S", b.Gate(Gates.Mux3, "pick_sum", carry, minus["S"], zero["S"], plus["S"]));
        b.Output("COUT", b.Gate(Gates.Mux3, "pick_carry", carry, minus["COUT"], zero["COUT"], plus["COUT"]));
        return b.Build();
    }
}
