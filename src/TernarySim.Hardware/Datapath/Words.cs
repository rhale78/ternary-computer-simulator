using System.Collections.Concurrent;
using TernarySim.Circuits;

namespace TernarySim.Hardware.Datapath;

/// <summary>Questions about whole words.</summary>
public static class Words
{
    private static readonly ConcurrentDictionary<int, ModuleDef> SignCache = new();
    private static readonly ConcurrentDictionary<int, ModuleDef> ZeroCache = new();
    private static readonly ConcurrentDictionary<int, ModuleDef> SumSignCache = new();
    private static readonly Lazy<ModuleDef> SumOfTritsModule = new(CreateSumOfTrits);

    /// <summary>A(18) -> S(4), the sum of all its trits, -18 to 18.</summary>
    public static ModuleDef SumOfTrits => SumOfTritsModule.Value;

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

    private static ModuleDef CreateSumOfTrits()
    {
        ModuleBuilder b = new ModuleBuilder("SumOfTrits")
        {
            Title = "Sum of the trits",
            Summary = "Adds up 18 single trits.",
            Doc = "The word is not a number here but 18 small ones, each -1, 0 or 1. A full adder takes three trits of the same place and gives a sum of this place and a carry of the next one, "
                + "so six of them make 12 trits out of 18 in one go, and a few more rounds leave one trit for each place. Such a tree needs no carry that walks from end to end.\n\n"
                + "Behind the trit product this gives a weighted sum: every value is added, left out or subtracted, as its weight says. "
                + "A binary processor needs two steps for that, equal bits and then their number, and has no weight for leaving something out.",
        };
        Sig word = b.Input("A", 18);
        List<Sig>[] places = [Enumerable.Range(0, 18).Select((int i) => word[i]).ToList(), [], [], []];
        for (int round = 1; places.Any((List<Sig> p) => p.Count > 1); round++)
        {
            List<Sig>[] next = [[], [], [], []];
            for (int place = 0; place < places.Length; place++)
            {
                List<Sig> trits = places[place];
                int taken = 0;
                for (int number = 1; trits.Count - taken > 1; number++)
                {
                    // Two that are left over wait for a third one, except when nothing else is coming.
                    bool isLast = places[..place].All((List<Sig> p) => p.Count <= 1);
                    if (trits.Count - taken == 2 && !isLast)
                    {
                        break;
                    }
                    string name = $"round{round}_place{place}_{number}";
                    bool isFull = trits.Count - taken > 2;
                    Sig sum;
                    Sig? carry = null;
                    if (isFull)
                    {
                        ModuleInstance adder = b.Add(Adders.FullAdder, name, ("A", trits[taken]), ("B", trits[taken + 1]), ("CIN", trits[taken + 2]));
                        sum = adder["S"];
                        carry = adder["COUT"];
                    }
                    else
                    {
                        sum = b.Gate(Gates.Sum, name + "_sum", trits[taken], trits[taken + 1]);
                        carry = b.Gate(Gates.Cons, name + "_carry", trits[taken], trits[taken + 1]);
                    }
                    taken += isFull ? 3 : 2;
                    next[place].Add(sum);
                    // 18 fits into four places, so the last one never carries.
                    if (place + 1 < places.Length)
                    {
                        next[place + 1].Add(carry);
                    }
                }
                next[place].AddRange(trits.Skip(taken));
            }
            places = next;
        }
        b.Output("S", Sig.Concat(places.Select((List<Sig> p) => p[0])));
        return b.Build();
    }
}
