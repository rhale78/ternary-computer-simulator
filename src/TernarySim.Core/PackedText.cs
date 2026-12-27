using System.Text;

namespace TernarySim.Core;

/// <summary>The packings of docs/spec/09-packed-text.md, with their numbers.</summary>
public enum Packing
{
    Base64Dense,
    Base64,
    Lower,
    Upper,
    Ascii,
    Unicode,
    Bytes,
    Digits,
    Symbols,
    Wide,
}

/// <summary>A piece of a text that names its own packings. The characters are code points; in <see cref="Packing.Bytes"/> they are bytes.</summary>
public sealed record PackedPart(Packing Packing, IReadOnlyList<int> Text);

/// <param name="Length">Trytes that were read, the end included.</param>
/// <param name="IsComplete">False when the memory ended before the text did, or when something stood there that has no meaning.</param>
public sealed record UnpackedText(string Text, int Length, bool IsComplete);

/// <summary>Several characters in one tryte: writes and reads the format of docs/spec/09-packed-text.md.</summary>
public static class PackedText
{
    private const int Codes = 2 * T3.TryteMax + 1;
    private const int EndMark = 16384;
    private const int ChangeMark = 16400;
    private const int RepeatMark = 17000;
    private const int MaxRepeat = 2186;

    /// <summary>A reader stops here: counted groups can turn a little memory into a very long text.</summary>
    public const int MostCharacters = 1 << 20;

    private const string Base64Set = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    private const string LowerSet = " abcdefghijklmnopqrstuvwxyz";
    private const string UpperSet = " ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private const string SymbolSet = " 0123456789+-.,:;/*=()%$#&E";

    /// <param name="Group">Characters that are packed together.</param>
    /// <param name="Trytes">Trytes of a full group.</param>
    /// <param name="Set">The characters in the order of their places, or null when the place is the code point.</param>
    /// <param name="Marks">Whether the codes above 16,384 are marks.</param>
    private sealed record Kind(string Name, int Group, int Trytes, string? Set, bool Marks);

    private static readonly Kind[] Kinds =
    [
        new Kind("base64dense", 7, 3, Base64Set, true),
        new Kind("base64", 2, 1, Base64Set, true),
        new Kind("lower", 3, 1, LowerSet, false),
        new Kind("upper", 3, 1, UpperSet, false),
        new Kind("ascii", 2, 1, null, true),
        new Kind("unicode", 1, 1, null, false),
        new Kind("bytes", 7, 4, null, true),
        new Kind("digits", 4, 1, "0123456789", true),
        new Kind("symbols", 3, 1, SymbolSet, false),
        new Kind("wide", 1, 2, null, false),
    ];

    public static IReadOnlyList<string> Names { get; } = Kinds.Select((Kind kind) => kind.Name).ToArray();

    public static bool TryParse(string name, out Packing packing)
    {
        int place = Array.FindIndex(Kinds, (Kind kind) => kind.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        packing = (Packing)Math.Max(place, 0);
        return place >= 0;
    }

    /// <summary>A string in one packing, with its end. The reader must know the packing.</summary>
    /// <param name="repeat">Writes equal groups once with a count, where the packing has marks.</param>
    /// <exception cref="ArgumentException">A character is not in the set, or three blanks would end the string.</exception>
    public static short[] Encode(IReadOnlyList<int> text, Packing packing, bool repeat = false)
    {
        Kind kind = Kinds[(int)packing];
        List<short> trytes = [];
        bool ended = Write(trytes, text, packing, repeat);
        if (IsLetters(kind) && trytes.Contains(0))
        {
            throw new ArgumentException($"Three blanks fall into one tryte, which would end the text. Let the text name its packing (self), then it is counted.");
        }
        AddEnd(trytes, packing, ended);
        return [.. trytes];
    }

    /// <summary>A string that names its packings itself, so that a reader needs to know nothing.</summary>
    public static short[] EncodeSelf(IReadOnlyList<PackedPart> parts, bool repeat = false)
    {
        parts = [.. parts.Where((PackedPart part) => part.Text.Count > 0)];
        List<PackedPart> runs = [];
        for (int i = 0; i < parts.Count; i++)
        {
            PackedPart part = parts[i];
            Kind kind = Kinds[(int)part.Packing];
            int rest = IsLetters(kind) ? part.Text.Count % kind.Group : 0;
            // Letters are filled up with blanks. Where those would be read as part of the text, the last ones travel as ASCII.
            if (rest > 0 && (i < parts.Count - 1 || part.Text[^1] == ' ' || HasBlankTryte(part.Text)))
            {
                Check(part.Text, part.Packing);
                int full = part.Text.Count - rest;
                runs.Add(new PackedPart(part.Packing, [.. part.Text.Take(full)]));
                runs.Add(new PackedPart(Packing.Ascii, [.. part.Text.Skip(full)]));
            }
            else
            {
                runs.Add(part);
            }
        }
        runs.RemoveAll((PackedPart run) => run.Text.Count == 0);
        List<short> trytes = [];
        for (int i = 0; i < runs.Count; i++)
        {
            Kind kind = Kinds[(int)runs[i].Packing];
            List<short> body = [];
            bool ended = Write(body, runs[i].Text, runs[i].Packing, repeat);
            // Blanks at the end and trytes of three blanks are only kept by a count.
            bool isOpen = i == runs.Count - 1 && !(IsLetters(kind) && (body.Contains(0) || runs[i].Text[^1] == ' '));
            if (!isOpen && body.Count > T3.TryteMax)
            {
                throw new ArgumentException($"A part of a text that names its packing has at most {T3.TryteMax} trytes, unless it is the last one.");
            }
            trytes.Add(ToTryte(ChangeMark + (int)runs[i].Packing));
            trytes.Add(isOpen ? (short)0 : (short)body.Count);
            trytes.AddRange(body);
            if (isOpen)
            {
                AddEnd(trytes, runs[i].Packing, ended);
                return [.. trytes];
            }
        }
        trytes.Add(0);
        return [.. trytes];
    }

    /// <summary>Reads a string. It never fails: any memory can be looked at.</summary>
    /// <param name="packing">The packing at the start; <see cref="Packing.Base64Dense"/> for a string that names its own.</param>
    public static UnpackedText Decode(ReadOnlySpan<short> trytes, Packing packing)
    {
        StringBuilder text = new StringBuilder();
        int at = 0;
        bool isComplete = Read(trytes, ref at, packing, -1, text);
        return new UnpackedText(text.ToString(), at, isComplete);
    }

    /// <summary>Whether three blanks share a tryte, which is then 0 and has to be counted.</summary>
    private static bool HasBlankTryte(IReadOnlyList<int> text)
    {
        for (int i = 0; i + 2 < text.Count; i += 3)
        {
            if (text[i] == ' ' && text[i + 1] == ' ' && text[i + 2] == ' ')
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsLetters(Kind kind)
    {
        return kind.Group == 3;
    }

    private static void AddEnd(List<short> trytes, Packing packing, bool ended)
    {
        if (!ended)
        {
            trytes.Add(0);
            if (packing == Packing.Wide)
            {
                trytes.Add(0);
            }
        }
    }

    private static int[] Check(IReadOnlyList<int> text, Packing packing)
    {
        Kind kind = Kinds[(int)packing];
        (int low, int high) = packing switch
        {
            Packing.Ascii => (1, 127),
            Packing.Bytes => (0, 255),
            Packing.Unicode => (1, T3.TryteMax),
            Packing.Wide => (1, 0x10FFFF),
            _ => (0, 0),
        };
        int[] places = new int[text.Count];
        for (int i = 0; i < places.Length; i++)
        {
            int c = text[i];
            places[i] = kind.Set is null ? c : c is > 0 and < 128 ? kind.Set.IndexOf((char)c) : -1;
            if (kind.Set is null ? c < low || c > high : places[i] < 0)
            {
                string shown = c is > 32 and < 127 ? $"'{(char)c}'" : $"U+{c:X4}";
                string hint = packing == Packing.Unicode && c > high ? " Use wide." : "";
                throw new ArgumentException($"The packing {kind.Name} has no character {shown}.{hint}");
            }
        }
        return places;
    }

    /// <returns>True when an end mark was written.</returns>
    private static bool Write(List<short> trytes, IReadOnlyList<int> text, Packing packing, bool repeat)
    {
        Kind kind = Kinds[(int)packing];
        int[] places = Check(text, packing);
        Span<int> group = stackalloc int[7];
        for (int i = 0; i < places.Length; i += kind.Group)
        {
            int count = Math.Min(kind.Group, places.Length - i);
            group.Clear();
            places.AsSpan(i, count).CopyTo(group);
            AddGroup(trytes, group, packing, count);
            if (count < kind.Group && kind.Marks && packing != Packing.Ascii)
            {
                trytes.Add(ToTryte(EndMark + count));
                return true;
            }
            if (!repeat || !kind.Marks || count < kind.Group)
            {
                continue;
            }
            int times = 1;
            while (times < MaxRepeat && i + ((times + 1) * kind.Group) <= places.Length
                && places.AsSpan(i + (times * kind.Group), kind.Group).SequenceEqual(places.AsSpan(i, kind.Group)))
            {
                times++;
            }
            if ((times - 1) * kind.Trytes > 1)
            {
                trytes.Add(ToTryte(RepeatMark + times));
                i += (times - 1) * kind.Group;
            }
        }
        return false;
    }

    private static void AddGroup(List<short> trytes, ReadOnlySpan<int> c, Packing packing, int count)
    {
        switch (packing)
        {
            case Packing.Base64Dense:
                for (int i = 0; i < TrytesFor(packing, count); i++)
                {
                    trytes.Add(ToTryte(1 + (64 * c[2 * i]) + c[(2 * i) + 1] + (4096 * ((c[6] >> (4 - (2 * i))) & 3))));
                }
                break;
            case Packing.Bytes:
                ulong bits = 0;
                for (int i = 0; i < 7; i++)
                {
                    bits = (bits << 8) | (uint)c[i];
                }
                for (int i = 0; i < TrytesFor(packing, count); i++)
                {
                    trytes.Add(ToTryte(1 + (int)((bits >> (42 - (14 * i))) & 16383)));
                }
                break;
            case Packing.Base64:
                trytes.Add(ToTryte(1 + (64 * c[0]) + c[1]));
                break;
            case Packing.Ascii:
                trytes.Add(ToTryte((128 * c[0]) + c[1]));
                break;
            case Packing.Digits:
                trytes.Add(ToTryte(1 + (1000 * c[0]) + (100 * c[1]) + (10 * c[2]) + c[3]));
                break;
            case Packing.Unicode:
                trytes.Add((short)c[0]);
                break;
            case Packing.Wide:
                trytes.Add((short)T3.Lo(c[0]));
                trytes.Add((short)T3.Hi(c[0]));
                break;
            default:
                trytes.Add(ToTryte(c[0] + (27 * c[1]) + (729 * c[2])));
                break;
        }
    }

    /// <summary>Trytes that hold the first characters of a group.</summary>
    private static int TrytesFor(Packing packing, int count)
    {
        return packing switch
        {
            Packing.Base64Dense => Math.Min((count + 1) / 2, 3),
            Packing.Bytes => ((8 * count) + 13) / 14,
            _ => Kinds[(int)packing].Trytes,
        };
    }

    /// <param name="end">Where a counted run ends, or -1 for a text that ends with 0 or a mark.</param>
    /// <returns>True when the text or the run came to its proper end.</returns>
    private static bool Read(ReadOnlySpan<short> trytes, ref int at, Packing packing, int end, StringBuilder text)
    {
        Kind kind = Kinds[(int)packing];
        int limit = end < 0 ? trytes.Length : end;
        Span<int> codes = stackalloc int[4];
        string last = "";
        while (true)
        {
            if (text.Length > MostCharacters - (MaxRepeat * 7))
            {
                return false;
            }
            if (at >= limit)
            {
                return end >= 0;
            }
            int code = ToCode(trytes[at]);
            if (packing == Packing.Wide)
            {
                if (at + 1 >= limit)
                {
                    return false;
                }
                int point = trytes[at] + (trytes[at + 1] * Codes);
                if (point != 0 && !Rune.IsValid(point))
                {
                    return false;
                }
                at += 2;
                if (point == 0 && end < 0)
                {
                    return true;
                }
                text.Append(new Rune(point));
                continue;
            }
            if (code == 0 && end < 0)
            {
                at++;
                if (IsLetters(kind))
                {
                    TrimPadding(text, last);
                }
                return true;
            }
            if (kind.Marks && code > EndMark)
            {
                if (code is > RepeatMark + 1 and <= RepeatMark + MaxRepeat && last.Length > 0)
                {
                    at++;
                    text.Insert(text.Length, last, code - RepeatMark - 1);
                    last = "";
                    continue;
                }
                int next = code - ChangeMark;
                if (end >= 0 || next < 0 || next >= Kinds.Length || at + 1 >= limit || trytes[at + 1] < 0 || at + 2 + trytes[at + 1] > limit)
                {
                    return false;
                }
                int count = trytes[at + 1];
                at += 2;
                if (count == 0)
                {
                    // To the end: the rest is read by this same loop, so that a chain of changes does not use up the stack.
                    packing = (Packing)next;
                    kind = Kinds[next];
                    last = "";
                    continue;
                }
                if (!Read(trytes, ref at, (Packing)next, at + count, text))
                {
                    return false;
                }
                last = "";
                continue;
            }
            // A group: as many trytes as it needs, and the end mark behind it if there is one.
            int size = 0;
            while (size < kind.Trytes && at + size < limit && (code = ToCode(trytes[at + size])) is var c && !(kind.Marks && c > EndMark) && !(c == 0 && end < 0))
            {
                codes[size++] = c;
            }
            int mark = kind.Marks && at + size < limit ? ToCode(trytes[at + size]) - EndMark : 0;
            int used = mark >= 1 && mark < kind.Group && TrytesFor(packing, mark) == size ? mark : 0;
            if (used == 0 && size < kind.Trytes)
            {
                return false;
            }
            string? characters = TakeApart(codes[..size], packing, used == 0 ? kind.Group : used);
            if (characters is null)
            {
                return false;
            }
            last = characters;
            text.Append(last);
            at += size;
            if (used > 0)
            {
                at++;
                return end < 0 || at == end;
            }
        }
    }

    /// <summary>The blanks that filled up the last tryte of letters are not part of the text.</summary>
    private static void TrimPadding(StringBuilder text, string last)
    {
        int blanks = last.Length - last.TrimEnd(' ').Length;
        text.Length -= blanks;
    }

    /// <returns>Null when a code has no meaning in this packing.</returns>
    private static string? TakeApart(ReadOnlySpan<int> codes, Packing packing, int count)
    {
        Kind kind = Kinds[(int)packing];
        Span<int> c = stackalloc int[7];
        c.Clear();
        int code = codes[0];
        switch (packing)
        {
            case Packing.Base64Dense:
                for (int i = 0; i < codes.Length; i++)
                {
                    int piece = codes[i] - 1;
                    if (piece < 0)
                    {
                        return null;
                    }
                    c[2 * i] = (piece >> 6) & 63;
                    c[(2 * i) + 1] = piece & 63;
                    c[6] |= (piece >> 12) << (4 - (2 * i));
                }
                break;
            case Packing.Bytes:
                ulong bits = 0;
                for (int i = 0; i < 4; i++)
                {
                    int piece = i < codes.Length ? codes[i] - 1 : 0;
                    if (piece < 0)
                    {
                        return null;
                    }
                    bits = (bits << 14) | (uint)piece;
                }
                for (int i = 0; i < 7; i++)
                {
                    c[i] = (int)((bits >> (48 - (8 * i))) & 255);
                }
                break;
            case Packing.Base64:
                if (code is < 1 or > 4096)
                {
                    return null;
                }
                (c[0], c[1]) = ((code - 1) / 64, (code - 1) % 64);
                break;
            case Packing.Ascii:
                (c[0], c[1]) = (code / 128, code % 128);
                if (c[0] is < 1 or > 127)
                {
                    return null;
                }
                count = c[1] == 0 ? 1 : count;
                break;
            case Packing.Digits:
                if (code is < 1 or > 10_000)
                {
                    return null;
                }
                (c[0], c[1], c[2], c[3]) = ((code - 1) / 1000, (code - 1) / 100 % 10, (code - 1) / 10 % 10, (code - 1) % 10);
                break;
            case Packing.Unicode:
                if (code > T3.TryteMax || !Rune.IsValid(code))
                {
                    return null;
                }
                c[0] = code;
                break;
            default:
                (c[0], c[1], c[2]) = (code % 27, code / 27 % 27, code / 729);
                break;
        }
        return string.Create(count, c, (Span<char> text, Span<int> places) =>
        {
            for (int i = 0; i < text.Length; i++)
            {
                text[i] = kind.Set is null ? (char)places[i] : kind.Set[places[i]];
            }
        });
    }

    private static short ToTryte(int code)
    {
        return (short)(code > T3.TryteMax ? code - Codes : code);
    }

    private static int ToCode(short tryte)
    {
        return tryte < 0 ? tryte + Codes : tryte;
    }
}
