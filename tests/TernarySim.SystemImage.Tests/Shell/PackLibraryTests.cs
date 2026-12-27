using System.Runtime.CompilerServices;
using System.Text.Json;
using TernarySim.Core;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>pack.h and tcd.h on the machine, with the cases that every encoder shares.</summary>
public sealed class PackLibraryTests
{
    [Fact]
    public void SharedCases_BothWays()
    {
        List<int> data = [];
        int cases = 0;
        foreach (JsonElement item in Cases().GetProperty("plain").EnumerateArray())
        {
            int[] text = Points(item.GetProperty("text").GetString()!);
            if (text.Any((int c) => c > T3.TryteMax))
            {
                continue;
            }
            Assert.True(PackedText.TryParse(item.GetProperty("packing").GetString()!, out Packing packing));
            int[] trytes = item.GetProperty("trytes").EnumerateArray().Select((JsonElement t) => t.GetInt32()).ToArray();
            data.AddRange([(int)packing, text.Length, .. text, trytes.Length, .. trytes]);
            cases++;
        }
        string output = Run($$"""
            const char data[] = { {{string.Join(", ", data)}} };
            int main(void) {
                const char *p = data;
                char to[100], back[100], *end;
                for (int i = 0; i < {{cases}}; i++) {
                    int packing = p[0], length = p[1];
                    const char *text = p + 2, *want = text + length + 1;
                    int size = want[-1];
                    int n = pack(to, text, length, packing, 0);
                    int m = unpack(back, 100, want, size, packing, &end);
                    if (n != size || memcmp(to, want, size)) printf("case %d: pack\n", i);
                    if (m != length || memcmp(back, text, length) || back[length] || end != want + size) printf("case %d: unpack %d\n", i, m);
                    p = want + size;
                }
                printf("done");
                return 0;
            }
            """);
        Assert.Equal("done", output);
        Assert.True(cases > 40);
    }

    [Fact]
    public void ATextThatNamesItsPackings()
    {
        string output = Run("""
            void dump(const char *p, int n) { while (n--) printf("%d ", *p++); printf("\n"); }
            int main(void) {
                char to[100], back[8], *end;
                int n = pack(to, "ROOM", 4, PACK_UPPER, PACK_MORE);
                n += pack(to + n, "42", 2, PACK_DIGITS, PACK_MORE);
                n += pack(to + n, "------------", 12, PACK_ASCII, PACK_SELF + PACK_REPEAT);
                dump(to, n);
                printf("%d", unpack(back, 8, to, n, PACK_SELF_NAMED, &end));
                printf(" %s %d\n", back, end - to == n);
                printf("%d %d", pack(to, "ABC   DEF", 9, PACK_UPPER, 0), pack(to, "ABc", 3, PACK_UPPER, 0));
                back[0] = -1;
                printf(" %d\n", unpack(to, 100, back, 1, PACK_BYTES, NULL));
                return 0;
            }
            """);
        short[] want = PackedText.EncodeSelf([new PackedPart(Packing.Upper, Points("ROOM")), new PackedPart(Packing.Digits, Points("42")), new PackedPart(Packing.Ascii, Points("------------"))], true);
        Assert.Equal($"{string.Join(' ', want)} \n18 ROOM42- 1\n-4 -3 -1\n", output);
    }

    [Fact]
    public void RandomTexts_AreTheSameOnBothSides()
    {
        Random random = new Random(9);
        string[] sets = ["AZaz09+/", "AZaz09+/", " az", " AZ", "aZ9~ ", "aZ9─é", "\u0001\u007F\u0080ÿ", "0123456789", " 0+E&", "aé─"];
        List<int> data = [];
        List<string> want = [];
        for (int i = 0; i < 120; i++)
        {
            int packing = i % 10;
            int[] text = Enumerable.Range(0, random.Next(1, 25)).Select((int _) => (int)sets[packing][random.Next(sets[packing].Length)]).ToArray();
            data.AddRange([packing, text.Length, .. text]);
            want.Add(string.Join(' ', PackedText.EncodeSelf([new PackedPart((Packing)packing, text)], true)) + " ");
        }
        string output = Run($$"""
            const char data[] = { {{string.Join(", ", data)}} };
            int main(void) {
                const char *p = data;
                char to[100], back[100];
                for (int i = 0; i < 120; i++) {
                    int n = pack(to, p + 2, p[1], p[0], PACK_SELF + PACK_REPEAT);
                    for (int k = 0; k < n; k++) printf("%d ", to[k]);
                    if (unpack(back, 100, to, n, PACK_SELF_NAMED, NULL) != p[1] || memcmp(back, p + 2, p[1])) printf("wrong");
                    printf("\n");
                    p += p[1] + 2;
                }
                return 0;
            }
            """);
        Assert.Equal(want, output.TrimEnd('\n').Split('\n'));
    }

    /// <summary>Any section of any text, in every packing, is what cutting it out of the whole text gives.</summary>
    [Fact]
    public void APart_IsUnpackedOnItsOwn()
    {
        string output = Run("""
            int check(const char *text, int packing, int flags) {
                char to[80], part[80];
                int length = strlen(text), wrong = 0, size = pack(to, text, length, packing, flags);
                if (flags & PACK_SELF) packing = PACK_SELF_NAMED;
                for (int first = 0; first <= length + 1; first++) {
                    for (int count = 0; count <= length + 2; count++) {
                        int left = first < length ? length - first : 0;
                        int want = count < left ? count : left;
                        int got = unpack_part(part, 80, to, size, packing, first, count);
                        if (got != want || strncmp(part, text + (first < length ? first : length), want) || part[want]) wrong++;
                    }
                }
                return wrong;
            }
            int main(void) {
                char to[80], part[4] = { 1, 2, 3, 4 };
                int n;
                printf("%d %d ", check("THE QUICK BROWN FOX", PACK_UPPER, 0), check("the lazy dog", PACK_LOWER, PACK_SELF));
                printf("%d %d ", check("3.14159 + 2 = 5", PACK_SYMBOLS, 0), check("0123456789012", PACK_DIGITS, 0));
                printf("%d %d ", check("aaaaaaaaaaaaaaaaaaaaaaab", PACK_ASCII, PACK_REPEAT), check("Hello, world", PACK_ASCII, PACK_SELF));
                printf("%d %d ", check("Zm9vYmFyZm9vYmFy", PACK_BASE64DENSE, 0), check("Zm9vYmFy", PACK_BASE64, 0));
                printf("%d %d %d ", check("any bytes at all", PACK_BYTES, 0), check("wide", PACK_WIDE, 0), check("uni", PACK_UNICODE, 0));
                n = pack(to, "ABCDEF", 6, PACK_UPPER, 0);
                printf("%d %s %d ", unpack_part(part, 3, to, n, PACK_UPPER, 1, 5), part, part[3]);
                n = unpack_word(to, n, PACK_UPPER, 2);
                printf("%c%c %d ", (char)n, n >> 9, unpack_word(to, 2, PACK_UPPER, 9));
                printf("%d %d", unpack_part(part, 4, to, 3, PACK_UPPER, -1, 2), unpack_part(part, 4, to, 3, PACK_UPPER, 0, -2));
                return 0;
            }
            """);
        Assert.Equal("0 0 0 0 0 0 0 0 0 0 0 2 BC 4 CD 0 -1 -1", output);
    }

    /// <summary>Packed text can come from a file or another computer, so nothing in it may lead past its end or beyond the stack.</summary>
    [Fact]
    public void HostileText_IsRefused()
    {
        string output = Run("""
            char big[60000];
            int main(void) {
                char to[20];
                static const char cut[] = { 16400 + PACK_ASCII, 9000, 8385 };
                static const char open[] = { 8385, 8385 };
                static const char dense[] = { 5, 6 };
                static const char wide[] = { 65, 0, 66 };
                printf("%d %d ", unpack(to, 20, cut, 3, PACK_SELF_NAMED, NULL), unpack(to, 20, cut, 1, PACK_SELF_NAMED, NULL));
                printf("%d %d ", unpack(to, 20, open, 2, PACK_ASCII, NULL), unpack(to, 20, dense, 2, PACK_BASE64DENSE, NULL));
                printf("%d %d ", unpack(to, 20, wide, 3, PACK_WIDE, NULL), unpack(to, 20, open, 0, PACK_ASCII, NULL));
                for (int i = 0; i < 60000; i += 2) { big[i] = 16400; big[i + 1] = 0; }
                printf("%d ", unpack(to, 20, big, 60000, PACK_SELF_NAMED, NULL));
                for (int i = 0; i < 60000; i += 2) { big[i] = 8385; big[i + 1] = 17000 + 2186; }
                big[59999] = 0;
                printf("%d %s ", unpack(to, 20, big, 60000, PACK_ASCII, NULL), to);
                to[0] = 77;
                printf("%d %d", unpack(to, 0, open, 2, PACK_ASCII, NULL), to[0]);
                return 0;
            }
            """);
        int all = (29_999 * 2 * 2186) + 2;
        Assert.Equal($"-1 -1 -1 -1 -1 -1 -1 {all} AAAAAAAAAAAAAAAAAAA -1 77", output);
    }

    [Fact]
    public void CodedDecimals_AddLikeNumbers()
    {
        Random random = new Random(4);
        List<int> numbers = [999_999, -999_999, 9, 9, 555_555, 444_444, 100_000, -1, -100_000, 1, 5, -5, 0, 0];
        while (numbers.Count < 400)
        {
            int a = random.Next(-499_999, 500_000);
            numbers.AddRange([a, random.Next(2) == 0 ? random.Next(-499_999, 500_000) : -a + random.Next(-9, 10)]);
        }
        string output = Run($$"""
            int n[] = { {{string.Join(", ", numbers)}} };
            int main(void) {
                for (int i = 0; i < {{numbers.Count}}; i += 2) {
                    int a = tcd(n[i]), b = tcd(n[i + 1]), sum = tcd_add(a, b);
                    if (tcd_int(a) != n[i] || sum != tcd(n[i] + n[i + 1])) printf("%d + %d gives %d\n", n[i], n[i + 1], tcd_int(sum));
                }
                printf("%d", tcd(123456));
                return 0;
            }
            """);
        Assert.Equal(CodedDecimal.FromInt(123_456).ToString(), output);
    }

    private static string Run(string source)
    {
        return LibraryHost.Run("#include <stdio.h>\n#include <string.h>\n#include <pack.h>\n#include <tcd.h>\n" + source, 1_000_000_000).Output;
    }

    private static int[] Points(string text)
    {
        return text.EnumerateRunes().Select((System.Text.Rune rune) => rune.Value).ToArray();
    }

    private static JsonElement Cases([CallerFilePath] string here = "")
    {
        string file = Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "shared", "packed-text.json");
        return JsonDocument.Parse(File.ReadAllText(file)).RootElement;
    }
}
