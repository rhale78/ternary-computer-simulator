using System.Text;
using TernarySim.Core;

namespace TernarySim.Server.Debug;

/// <param name="Length">Trytes, the end included.</param>
/// <param name="Packing">Null for a text that names its own packings.</param>
public sealed record FoundString(int Address, int Length, Packing? Packing, string Text);

/// <summary>
/// Finds texts in memory. In most packings nearly every number is some character, so a run of characters proves nothing. Each place is weighed
/// instead: how much likelier are these trytes when somebody has written a text than when they are any numbers? A text has to be the more
/// convincing the more memory is searched, because chance has more tries there.
/// </summary>
public static class StringFinder
{
    private const int Codes = (2 * T3.TryteMax) + 1;
    private const int EndMark = 16384;
    private const int ChangeMark = 16400;
    private const double Impossible = double.NegativeInfinity;

    /// <summary>Walking back from an end, a text may lose this much of its weight in between, for a rare word.</summary>
    private const double Patience = 12;

    /// <summary>A program has a few thousand names at most, so where one stands chance has fewer tries.</summary>
    private const double NeededAtLabel = 6;

    /// <summary>How often a letter stands in English text, a to z, in percent. Program texts are close enough to it.</summary>
    private static readonly double[] Letters =
        [6.5, 1.2, 2.2, 3.3, 10.3, 1.8, 1.6, 5.0, 5.7, 0.2, 0.7, 3.4, 2.0, 5.7, 6.2, 1.6, 0.1, 5.0, 5.3, 7.5, 2.3, 0.8, 1.9, 0.2, 1.7, 0.1];

    /// <summary>The most frequent pairs of letters in English words. About three of four pairs in a text are among them.</summary>
    private const string UsualPairs =
        "th he in er an re on at en nd ti es or te of ed is it al ar st to nt ng se ha as ou io le ve co me de hi ri ro ic ne ea ra ce li ch ll be ma si om ur "
        + "ca el ta la ns di fo ho pe ec pr no ct us ac ot il tr ly nc et ut ss so rs un lo wa ge ie wh ee wi em ad ol rt po we na ul ni ts mo ow pa im mi ai sh";

    private static readonly Lazy<bool[]> Pairs = new Lazy<bool[]>(() =>
    {
        bool[] pairs = new bool[26 * 26];
        foreach (string pair in UsualPairs.Split(' '))
        {
            pairs[((pair[0] - 'a') * 26) + pair[1] - 'a'] = true;
        }
        return pairs;
    });

    private static readonly Packing[] Order = Enum.GetValues<Packing>();

    /// <summary>For the packings with one tryte per group: the weight of each tryte, by its code.</summary>
    private static readonly Lazy<double[]?[]> Weights = new Lazy<double[]?[]>(() => Order.Select(WeighAll).ToArray());

    private readonly record struct Hit(int Start, int Length, Packing? Packing, double Weight);

    /// <summary>Looks for texts that have an end and at least so many characters.</summary>
    /// <param name="memory">What to search.</param>
    /// <param name="address">Where it stands.</param>
    /// <param name="wanted">Null looks for all packings, also for texts that name their own.</param>
    /// <param name="least">Fewest characters.</param>
    /// <param name="hasLabel">Whether a program has given a name to an address.</param>
    public static List<FoundString> Find(ReadOnlySpan<short> memory, int address, Packing? wanted, int least, Func<int, bool>? hasLabel = null)
    {
        List<Hit> hits = [];
        // By chance one number in e^w weighs w. With one packing in mind, some false ones are better than missing the right one.
        double chance = Math.Max(1, Math.Log(Math.Max(memory.Length, 1)) + (wanted is null ? 2 : -4));
        foreach (Packing packing in Order)
        {
            // Small letters and capitals are the same trytes. Nothing in them tells which were meant, so they are capitals.
            if (wanted is null ? packing != Packing.Lower : wanted == packing)
            {
                // Numbers from 32 to 122 one after the other are hardly ever anything else.
                double needed = packing is Packing.Unicode or Packing.Wide ? 5 : chance;
                FindOne(memory, address, packing, needed, hasLabel, hits);
            }
        }
        if (wanted is null)
        {
            FindNamed(memory, chance, hits);
        }
        bool[] taken = new bool[memory.Length];
        List<FoundString> found = [];
        // Where the same trytes read as text in two packings, the more convincing one stands.
        foreach (Hit hit in hits.OrderByDescending((Hit h) => h.Weight))
        {
            if (taken.AsSpan(hit.Start, hit.Length).Contains(true))
            {
                continue;
            }
            UnpackedText text = PackedText.Decode(memory.Slice(hit.Start, hit.Length), hit.Packing ?? Packing.Base64Dense);
            if (!text.IsComplete || text.Length != hit.Length)
            {
                continue;
            }
            // Also one that is too short, so that no other packing claims its place.
            taken.AsSpan(hit.Start, hit.Length).Fill(true);
            if (text.Text.EnumerateRunes().Count() >= least && LooksWritten(text.Text, hit.Packing))
            {
                found.Add(new FoundString(address + hit.Start, hit.Length, hit.Packing, text.Text));
            }
        }
        found.Sort((FoundString a, FoundString b) => a.Address.CompareTo(b.Address));
        return found;
    }

    /// <summary>
    /// The weight knows single characters only. Machine code reads as letters in the right mixture, but in an order that no language has,
    /// and tables of numbers read as signs of many scripts.
    /// </summary>
    private static bool LooksWritten(string text, Packing? packing)
    {
        int plain = 0;
        int blanks = 0;
        int pairs = 0;
        int usual = 0;
        for (int i = 0; i < text.Length; i++)
        {
            plain += char.IsAscii(text[i]) ? 1 : 0;
            blanks += text[i] == ' ' ? 1 : 0;
            if (i > 0 && char.IsAsciiLetter(text[i]) && char.IsAsciiLetter(text[i - 1]))
            {
                pairs++;
                usual += Pairs.Value[((text[i - 1] | 32) - 'a') * 26 + (text[i] | 32) - 'a'] ? 1 : 0;
            }
        }
        return 2 * plain >= text.Length && 5 * blanks <= 3 * text.Length
            && (packing is not (Packing.Upper or Packing.Lower) || (pairs > 0 && 2 * usual > pairs));
    }

    /// <summary>From every end backwards, as far as it gains weight.</summary>
    private static void FindOne(ReadOnlySpan<short> memory, int address, Packing packing, double needed, Func<int, bool>? hasLabel, List<Hit> hits)
    {
        int size = packing switch
        {
            Packing.Base64Dense => 3,
            Packing.Bytes => 4,
            Packing.Wide => 2,
            _ => 1,
        };
        int group = packing switch
        {
            Packing.Base64Dense or Packing.Bytes => 7,
            Packing.Base64 => 2,
            Packing.Digits => 4,
            _ => 1,
        };
        int ending = packing == Packing.Wide ? 2 : 1;
        double[]? weights = Weights.Value[(int)packing];
        for (int end = 1; end + ending <= memory.Length; end++)
        {
            int at = end;
            double weight = 0;
            int code = Code(memory[end]);
            if (code == 0)
            {
                if (memory[end - 1] == 0 && (packing != Packing.Wide || end < 2 || memory[end - 2] == 0))
                {
                    continue;
                }
                if (packing == Packing.Wide && memory[end + 1] != 0)
                {
                    continue;
                }
            }
            else if (code > EndMark && code < EndMark + group)
            {
                // The last group is not full.
                int left = code - EndMark;
                int trytes = packing switch
                {
                    Packing.Base64Dense => Math.Min((left + 1) / 2, 3),
                    Packing.Bytes => ((8 * left) + 13) / 14,
                    _ => 1,
                };
                at = end - trytes;
                if (at < 0)
                {
                    continue;
                }
                UnpackedText rest = PackedText.Decode(memory[at..(end + 1)], packing);
                // The mark itself is a sign too: six numbers of 19,683.
                weight = rest.IsComplete && rest.Text.Length == left ? Weigh(rest.Text, memory[at..end], packing) + 3 : Impossible;
            }
            else
            {
                continue;
            }
            (int start, double best) = (at, weight);
            bool isWhole = false;
            while (weight > best - Patience)
            {
                if (at < size || memory[at - 1] == 0 && packing != Packing.Wide)
                {
                    isWhole = true;
                    break;
                }
                double more = weights is null ? WeighGroup(memory.Slice(at - size, size), packing) : weights[Code(memory[at - 1])];
                if (more == Impossible)
                {
                    // Something that is no text can stand directly before one.
                    isWhole = true;
                    break;
                }
                at -= size;
                weight += more;
                if (weight > best)
                {
                    (start, best) = (at, weight);
                }
                if (hasLabel is not null && needed > NeededAtLabel && weight + needed - NeededAtLabel > best && hasLabel(address + at))
                {
                    weight += needed - NeededAtLabel;
                    (start, best) = (at, weight);
                    isWhole = false;
                    break;
                }
            }
            if (isWhole && weight > best - 4)
            {
                // Behind the end of something else is a better beginning than one letter later.
                start = at;
            }
            if (best >= needed && start < end)
            {
                hits.Add(new Hit(start, end + ending - start, packing, best));
            }
        }
    }

    /// <summary>Texts that begin with a change mark. The mark tells where, so also short ones are found.</summary>
    private static void FindNamed(ReadOnlySpan<short> memory, double needed, List<Hit> hits)
    {
        for (int at = 0; at + 2 < memory.Length; at++)
        {
            int code = Code(memory[at]) - ChangeMark;
            if (code < 0 || code >= Order.Length || memory[at + 1] < 0)
            {
                continue;
            }
            UnpackedText text = PackedText.Decode(memory[at..Math.Min(memory.Length, at + 20_000)], Packing.Base64Dense);
            if (!text.IsComplete || text.Text.Length == 0)
            {
                continue;
            }
            double weight = Weigh(text.Text, memory.Slice(at, text.Length), Packing.Bytes);
            if (weight >= needed)
            {
                hits.Add(new Hit(at, text.Length, null, weight));
            }
        }
    }

    private static int Code(short tryte)
    {
        return tryte < 0 ? tryte + Codes : tryte;
    }

    private static double[]? WeighAll(Packing packing)
    {
        if (packing is Packing.Base64Dense or Packing.Bytes or Packing.Wide)
        {
            return null;
        }
        double[] weights = new double[Codes];
        for (int code = 0; code < Codes; code++)
        {
            short tryte = (short)(code > T3.TryteMax ? code - Codes : code);
            // A counted run of one tryte: blanks at its end are kept.
            UnpackedText text = PackedText.Decode([(short)(ChangeMark + (int)packing - Codes), 1, tryte, 0], Packing.Base64Dense);
            weights[code] = code > 0 && text.IsComplete && text.Text.Length > 0 ? Weigh(text.Text, [tryte], packing) : Impossible;
        }
        return weights;
    }

    private static double WeighGroup(ReadOnlySpan<short> trytes, Packing packing)
    {
        if (packing == Packing.Wide)
        {
            int point = trytes[0] + (trytes[1] * Codes);
            return Rune.IsValid(point) && point != 0 ? Weigh(new Rune(point).ToString(), trytes, packing) : Impossible;
        }
        Span<short> text = stackalloc short[trytes.Length + 1];
        trytes.CopyTo(text);
        text[^1] = 0;
        UnpackedText read = PackedText.Decode(text, packing);
        return read.IsComplete && read.Text.Length == 7 ? Weigh(read.Text, trytes, packing) : Impossible;
    }

    /// <summary>The logarithm of: how likely a writer makes these trytes, against how likely they are as numbers.</summary>
    private static double Weigh(string text, ReadOnlySpan<short> trytes, Packing packing)
    {
        double weight = 0;
        foreach (Rune rune in text.EnumerateRunes())
        {
            double share = ShareOf(rune.Value, packing);
            if (share == 0)
            {
                return Impossible;
            }
            weight += Math.Log(share);
        }
        foreach (short tryte in trytes)
        {
            // Small numbers are much more frequent than others in programs and tables.
            weight -= Math.Log((0.6 / Codes) + (Math.Abs(tryte) <= 128 ? 0.4 / 257 : 0));
        }
        return weight;
    }

    /// <summary>How often a character stands in a text of this packing. 0: never.</summary>
    private static double ShareOf(int c, Packing packing)
    {
        switch (packing)
        {
            case Packing.Digits:
                return 0.1;
            case Packing.Symbols:
                return c is >= '0' and <= '9' ? 0.07 : c == ' ' ? 0.1 : 0.2 / 16;
            case Packing.Lower or Packing.Upper:
                return c == ' ' ? 0.17 : 0.0083 * Letters[(c | 32) - 'a'];
            case Packing.Base64 or Packing.Base64Dense:
                // Half of these texts are words, the others are data where each character is as frequent as any other.
                return (0.3 / 64) + (0.7 * (c is >= 'a' and <= 'z' ? 0.0085 * Letters[c - 'a'] : c is >= 'A' and <= 'Z' ? 0.0012 * Letters[c - 'A'] : 0.003));
            default:
                return c switch
                {
                    ' ' => 0.15,
                    >= 'a' and <= 'z' => 0.0065 * Letters[c - 'a'],
                    >= 'A' and <= 'Z' => 0.001 + (0.001 * Letters[c - 'A']),
                    >= '0' and <= '9' => 0.006,
                    '\n' or '.' or ',' or '%' => 0.01,
                    > ' ' and < 127 => 0.002,
                    '\t' or '\r' or 27 => 0.001,
                    // Accented Latin, Greek, Cyrillic. The rest of Unicode is so large that chance finds something in it everywhere.
                    >= 0xA0 and < 0x530 => 0.0001,
                    >= 0x530 => 0.00000001,
                    _ => 0,
                };
        }
    }
}
