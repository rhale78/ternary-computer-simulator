using System.Collections.Concurrent;
using TernarySim.Circuits;

namespace TernarySim.Hardware.Datapath;

/// <summary>Questions about whole words.</summary>
public static class Words
{
    private static readonly ConcurrentDictionary<int, ModuleDef> SignCache = new();
    private static readonly ConcurrentDictionary<int, ModuleDef> ZeroCache = new();
    private static readonly ConcurrentDictionary<int, ModuleDef> SumSignCache = new();

    /// <summary>A -> S(1), the sign of A.</summary>
    public static ModuleDef Sign(int width = 18)
    {
        return SignCache.GetOrAdd(width, CreateSign);
    }

    /// <summary>A -> Z, + when A is 0.</summary>
    public static ModuleDef IsZero(int width = 18)
    {
        return ZeroCache.GetOrAdd(width, CreateIsZero);
    }

    /// <summary>A, B -> S(1), the sign of the exact sum A + B, without adding.</summary>
    public static ModuleDef SumSign(int width = 18)
    {
        return SumSignCache.GetOrAdd(width, CreateSumSign);
    }

    private static ModuleDef CreateSign(int width)
    {
        ModuleBuilder b = new ModuleBuilder("WordSign" + width)
        {
            Title = "Sign finder",
            Summary = "The highest trit that is not 0 is the sign of the number.",
            Doc = "Balanced ternary has no sign trit. The sign is that of the leading non-zero trit, because all lower trits together can never outweigh it. "
                + "A LEAD gate gives the leading trit of a pair; a tree of them finds it for the whole word in a few levels. "
                + "The result is -, 0 or +, so one tree answers less than zero, equal to zero and greater than zero at the same time.",
        };
        Sig word = b.Input("A", width);
        List<Sig> level = Enumerable.Range(0, width).Select((int i) => word[i]).ToList();
        int row = 0;
        while (level.Count > 1)
        {
            List<Sig> next = new List<Sig>();
            for (int i = 0; i < level.Count; i += 2)
            {
                next.Add(i + 1 < level.Count ? b.Gate(Gates.Lead, $"lead{row}_{i / 2}", level[i + 1], level[i]) : level[i]);
            }
            level = next;
            row++;
        }
        b.Output("S", level[0], NetRole.Flag);
        return b.Build();
    }

    private static ModuleDef CreateIsZero(int width)
    {
        ModuleBuilder b = new ModuleBuilder("WordIsZero" + width)
        {
            Title = "Zero finder",
            Summary = "+ when every trit of the word is 0.",
            Doc = "A number is zero exactly when its sign is 0, so the sign finder does the work and one zero detector turns its answer into yes or no. "
                + "Binary has to join all bits with OR gates for this; here the same tree also tells negative from positive.",
        };
        Sig word = b.Input("A", width);
        Sig sign = b.Add(Sign(width), "sign", ("A", word))["S"];
        b.Output("Z", b.Gate(Gates.IsZero, "is_zero", sign), NetRole.Flag, true);
        return b.Build();
    }

    private static ModuleDef CreateSumSign(int width)
    {
        ModuleBuilder b = new ModuleBuilder("WordSumSign" + width)
        {
            Title = "Sign of a sum",
            Summary = "The sign of A + B, found without any carry.",
            Doc = "Asking for the sign of A + B is the same as comparing A with -B, and balanced ternary numbers compare like words in a dictionary: the highest trit that differs decides. "
                + "An ANY gate per trit gives the sign of that pair of trits, and the sign finder picks the highest one that is not 0. "
                + "No carry has to travel, so this takes about 6 gate delays where a ripple adder takes about 36.",
        };
        Sig a = b.Input("A", width);
        Sig other = b.Input("B", width);
        Sig pairs = b.Gate(Gates.Any, "pairs", a, other);
        b.Output("S", b.Add(Sign(width), "sign", ("A", pairs))["S"], NetRole.Flag);
        return b.Build();
    }
}
