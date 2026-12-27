using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using TernarySim.Core;
using TernarySim.Core.Binary;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>binary.h on the machine, with the cases of docs/spec/12-binary.md that every side shares.</summary>
public sealed class BinaryLibraryTests
{
    private static readonly JsonElement Cases = Load();

    /// <summary>A guard byte stands behind everything that a function writes.</summary>
    [Fact]
    public void Integers()
    {
        List<int> data = [];
        BigInteger word = T3.WordMax;
        foreach (JsonElement item in All("integers"))
        {
            BigInteger value = Big(item, "value");
            int how = (item.GetProperty("signed").GetBoolean() ? 1 : 0) + (item.GetProperty("big").GetBoolean() ? 3 : 0);
            int[] three = Words(value, 3);
            data.AddRange([item.GetProperty("size").GetInt32(), how, BigInteger.Abs(value) <= word ? 1 : 0, three[2] == 0 ? 1 : 0, .. three, .. Hex(item, "hex")]);
            data.AddRange(Enumerable.Repeat(0, 8 - Hex(item, "hex").Length));
        }
        string output = Run($$"""
            const int data[] = { {{string.Join(", ", data)}} };
            int main(void) {
                for (int i = 0; i < {{data.Count / 15}}; i++) {
                    const int *p = data + 15 * i;
                    int size = p[0], how = p[1], v = 77, w[4] = { 5, 5, 5, 5 }, two[3] = { 5, 5, 5 };
                    char b[8], to[9];
                    for (int k = 0; k < 8; k++) b[k] = p[7 + k];
                    to[size] = -5;
                    if (bin_read(&v, b, size, how) != p[2] || v != (p[2] ? p[4] : 77)) printf("%d: read %d\n", i, v);
                    if (!bin_read_wide(w, 3, b, size, how) || memcmp(w, p + 4, 6) || w[3] != 5) printf("%d: wide\n", i);
                    if (bin_read_wide(two, 2, b, size, how) != p[3] || (p[3] ? memcmp(two, p + 4, 4) : two[0] != 5) || two[2] != 5) printf("%d: two\n", i);
                    if (p[2] && (!bin_write(to, v, size, how) || memcmp(to, b, size))) printf("%d: write\n", i);
                    memset(to, 0, size);
                    if (!bin_write_wide(to, w, 3, size, how) || memcmp(to, b, size) || to[size] != -5) printf("%d: write wide\n", i);
                }
                printf("done");
                return 0;
            }
            """);
        Assert.Equal("done", output);
    }

    [Fact]
    public void IntegersThatDoNotFit_ChangeNothing()
    {
        List<int> data = [];
        foreach (JsonElement item in All("integersUnfit"))
        {
            BigInteger value = Big(item, "value");
            data.AddRange([item.GetProperty("size").GetInt32(), item.GetProperty("signed").GetBoolean() ? 1 : 0, BigInteger.Abs(value) <= T3.WordMax ? 1 : 0, .. Words(value, 3)]);
        }
        string output = Run($$"""
            const int data[] = { {{string.Join(", ", data)}} };
            int main(void) {
                static const char bad[] = { 1, 256, 2, -1 };
                int v = 77, w[8];
                char to[8];
                memset(to, 7, 8);
                for (int i = 0; i < {{data.Count / 6}}; i++) {
                    const int *p = data + 6 * i;
                    if (p[2] && bin_write(to, p[3], p[0], p[1]) || bin_write_wide(to, p + 3, 3, p[0], p[1])) printf("%d\n", i);
                }
                for (int i = 0; i < 8; i++) if (to[i] != 7) printf("changed");
                printf("%d %d ", bin_read(&v, bad, 2, 0), bin_read(&v, bad + 2, 2, 3));
                printf("%d %d ", bin_read(&v, bad, 0, 0), bin_read(&v, bad, 9, 0));
                printf("%d %d %d ", bin_write(to, 1, 0, 0), bin_write(to, 1, 9, 0), bin_read_wide(w, 3, bad, 2, 0));
                memset(w, 0, sizeof(w));
                w[7] = 1;
                printf("%d %d", bin_write_wide(to, w, 8, 8, 0), v);
                return 0;
            }
            """);
        Assert.Equal("0 0 0 0 0 0 0 0 77", output);
    }

    [Fact]
    public void Reals()
    {
        string[] kinds = ["number", "large", "small", "infinity", "nan"];
        List<int> data = [];
        foreach (JsonElement item in All("reals"))
        {
            int[] bytes = Hex(item, "hex");
            data.AddRange([bytes.Length, Array.IndexOf(kinds, item.GetProperty("kind").GetString()), item.GetProperty("word").GetInt32(), .. bytes, .. new int[8 - bytes.Length]]);
        }
        List<int> back = [];
        foreach (JsonElement item in All("floats"))
        {
            foreach (string form in new[] { "half", "single", "double" })
            {
                int[] bytes = Hex(item, form);
                back.AddRange([bytes.Length, Array.IndexOf(kinds, item.GetProperty(form + "Kind").GetString()), item.GetProperty("word").GetInt32(), .. bytes, .. new int[8 - bytes.Length]]);
            }
        }
        string output = Run($$"""
            const int data[] = { {{string.Join(", ", data)}} };
            const int back[] = { {{string.Join(", ", back)}} };
            int main(void) {
                char b[8], c[8], to[9];
                float f;
                int kind;
                for (int i = 0; i < {{data.Count / 11}}; i++) {
                    const int *p = data + 11 * i;
                    for (int k = 0; k < p[0]; k++) { b[k] = p[3 + k]; c[p[0] - 1 - k] = p[3 + k]; }
                    kind = bin_read_real(&f, b, p[0], BIN_BIG);
                    if (kind != p[1] || *(int *)&f != p[2]) printf("%d: %d %d\n", i, kind, *(int *)&f);
                    kind = bin_read_real(&f, c, p[0], 0);
                    if (kind != p[1] || *(int *)&f != p[2]) printf("%d: little %d %d\n", i, kind, *(int *)&f);
                }
                for (int i = 0; i < {{back.Count / 11}}; i++) {
                    const int *p = back + 11 * i;
                    for (int k = 0; k < p[0]; k++) b[k] = p[3 + k];
                    to[p[0]] = -5;
                    kind = bin_write_real(to, *(float *)&p[2], p[0], BIN_BIG);
                    if (kind != p[1] || memcmp(to, b, p[0]) || to[p[0]] != -5) printf("back %d: %d\n", i, kind);
                }
                b[0] = 256;
                printf("%d %d %d", bin_read_real(&f, b, 2, 0), bin_read_real(&f, c, 3, 0), bin_write_real(to, 1.0, 5, 0));
                return 0;
            }
            """, 4_000_000_000);
        Assert.Equal("-1 -1 -1", output);
    }

    [Fact]
    public void RealsWithMoreDigits()
    {
        List<int> data = [];
        foreach (JsonElement item in All("realsToWide"))
        {
            data.AddRange([item.GetProperty("base").GetInt32(), item.GetProperty("words").GetInt32(), item.GetProperty("exponent").GetInt32(), item.GetProperty("exact").GetBoolean() ? 0 : 5,
                .. Hex(item, "hex"), .. Words(Big(item, "digits"), 8)]);
        }
        string[] kinds = ["number", "large", "small"];
        List<int> back = [];
        foreach (JsonElement item in All("wideToReals"))
        {
            back.AddRange([item.GetProperty("base").GetInt32(), item.GetProperty("exponent").GetInt32(), .. Words(Big(item, "digits"), 8),
                Array.IndexOf(kinds, item.GetProperty("singleKind").GetString()), .. Hex(item, "single"), Array.IndexOf(kinds, item.GetProperty("doubleKind").GetString()), .. Hex(item, "double")]);
        }
        string output = Run($$"""
            const int data[] = { {{string.Join(", ", data)}} };
            const int back[] = { {{string.Join(", ", back)}} };
            int main(void) {
                char b[8], to[8];
                int kind, e, r[8];
                for (int i = 0; i < {{data.Count / 20}}; i++) {
                    const int *p = data + 20 * i;
                    for (int k = 0; k < 8; k++) b[k] = p[4 + k];
                    kind = bin_read_digits(r, p[1], &e, b, 8, BIN_BIG, p[0]);
                    if (kind != p[3] || e != p[2] || memcmp(r, p + 12, 2 * p[1])) printf("%d: %d %d\n", i, kind, e);
                }
                for (int i = 0; i < {{back.Count / 24}}; i++) {
                    const int *p = back + 24 * i;
                    for (int k = 0; k < 4; k++) b[k] = p[11 + k];
                    kind = bin_write_digits(to, p + 2, 8, p[1], 4, BIN_BIG, p[0]);
                    if (kind != p[10] || memcmp(to, b, 4)) printf("back %d: %d\n", i, kind);
                    for (int k = 0; k < 8; k++) b[k] = p[16 + k];
                    kind = bin_write_digits(to, p + 2, 8, p[1], 8, BIN_BIG, p[0]);
                    if (kind != p[15] || memcmp(to, b, 8)) printf("back %d: double %d\n", i, kind);
                }
                kind = bin_write_digits(to, r, 8, 2000000, 8, 0, 10);
                printf("%d ", kind);
                kind = bin_write_digits(to, r, 8, -2000000, 8, 0, 3);
                printf("%d %d %d", kind, bin_read_digits(r, 9, &e, b, 8, 0, 10), bin_read_digits(r, 2, &e, b, 8, 0, 7));
                return 0;
            }
            """, 8_000_000_000);
        Assert.Equal("1 2 -1 -1", output);
    }

    [Fact]
    public void ThirtyTwoBits()
    {
        Random random = new(32);
        List<uint> numbers = [0, 1, 0xFFFFFFFF, 0x80000000, 0xFFFF, 0x10000, 0xFFFF0000, 0x55555555];
        while (numbers.Count < 60)
        {
            numbers.Add((uint)random.NextInt64(1L << 32));
        }
        StringBuilder want = new();
        for (int i = 0; i + 1 < numbers.Count; i++)
        {
            uint a = numbers[i];
            uint b = numbers[i + 1];
            int n = i % 33;
            uint[] all = [a + b, a - b, a * b, a & b, a | b, a ^ b, ~a, n == 32 ? 0 : a << n, n == 32 ? 0 : a >> n, BitOperations.RotateLeft(a, n), BitOperations.RotateRight(a, n)];
            want.Append(string.Concat(all.Select(x => x.ToString("x8", CultureInfo.InvariantCulture) + " "))).Append(a.CompareTo(b)).Append('\n');
        }
        string output = Run($$"""
            const int data[] = { {{string.Join(", ", numbers.Select(x => $"{x & 0xFFFF}, {x >> 16}"))}} };
            void show(const int *r) { printf("%04x%04x ", r[1], r[0]); }
            int main(void) {
                for (int i = 0; i < {{numbers.Count - 1}}; i++) {
                    const int *a = data + 2 * i, *b = a + 2;
                    int r[2], n = i % 33;
                    u32_add(r, a, b); show(r);
                    u32_sub(r, a, b); show(r);
                    u32_mul(r, a, b); show(r);
                    u32_and(r, a, b); show(r);
                    u32_or(r, a, b); show(r);
                    r[0] = a[0]; r[1] = a[1];
                    u32_xor(r, r, b); show(r);
                    u32_not(r, a); show(r);
                    u32_shl(r, a, n); show(r);
                    u32_shr(r, a, n); show(r);
                    u32_rol(r, a, n); show(r);
                    u32_ror(r, a, n); show(r);
                    printf("%d\n", u32_compare(a, b));
                }
                return 0;
            }
            """);
        Assert.Equal(want.ToString(), output);
    }

    private static readonly string[] Codes = ["utf8", "utf16", "utf16be", "latin1", "cp437"];

    /// <summary>Every text at once, and then in pieces of every length up to 5, with room for a few characters.</summary>
    [Fact]
    public void Texts()
    {
        List<int> data = [];
        List<JsonElement> all = All("texts");
        foreach (JsonElement item in all)
        {
            int[] bytes = Hex(item, "hex");
            int[] points = Numbers(item.GetProperty("points"));
            data.AddRange([Array.IndexOf(Codes, item.GetProperty("form").GetString()), item.GetProperty("broken").GetInt32(), item.GetProperty("foreign").GetInt32(),
                bytes.Length, .. bytes, points.Length, .. points]);
        }
        string output = Run($$"""
            const char data[] = { {{string.Join(", ", data)}} };
            char to[300];
            int main(void) {
                const char *p = data;
                for (int i = 0; i < {{all.Count}}; i++) {
                    const char *bytes = p + 4, *want = bytes + p[3] + 1;
                    int count = p[3], length = want[-1];
                    for (int piece = 0; piece < 6; piece++) {
                        struct bintext job = { p[0], '?' };
                        int at = 0, n = 0, end = piece ? 0 : count, rounds = 0;
                        to[length] = -7;
                        do {
                            int room = piece > 2 ? 2 : 299;
                            job.last = end == count;
                            if (room > length - n) room = length - n;      /* not one more than there are */
                            n += bin_read_text(to + n, room, bytes + at, end - at, &job);
                            at += job.taken;
                            if (piece && end < count) end = end + piece > count ? count : end + piece;
                        } while (at < count && rounds++ < 600);
                        if (n != length || memcmp(to, want, length) || to[length] != -7 || at != count
                            || job.broken != p[1] || job.foreign != p[2]) printf("%d/%d: %d of %d, %d %d\n", i, piece, n, length, job.broken, job.foreign);
                    }
                    p = want + length;
                }
                {
                    struct bintext job = { TEXT_UTF8, 0, 1 };
                    static const char bad[] = { 'a', 'b', 0xC3, 'c' }, odd[] = { 'a', 300, -1, 'b' };
                    int n = bin_read_text(to, 9, bad, 4, &job);
                    printf("%d %d %d ", n, job.taken, job.broken);
                    job.replace = '?';
                    n = bin_read_text(to, 9, odd, 4, &job);
                    printf("%d %d %.4s ", n, job.broken, to);
                    job.code = TEXT_UTF16;
                    n = bin_read_text(to, 9, odd, 4, &job);
                    printf("%d %d %.2s ", n, job.broken, to);
                    job.code = TEXT_LATIN1;
                    n = bin_read_text(to, 0, odd, 4, &job);
                    printf("%d %d", n, job.taken);
                }
                return 0;
            }
            """, 8_000_000_000);
        Assert.Equal("2 2 1 4 3 a??b 2 5 ?? 0 0", output);
    }

    [Fact]
    public void TextsWritten()
    {
        List<int> data = [];
        List<JsonElement> all = All("textWrites");
        foreach (JsonElement item in all)
        {
            int[] bytes = Hex(item, "hex");
            int[] points = Numbers(item.GetProperty("points"));
            data.AddRange([Array.IndexOf(Codes, item.GetProperty("form").GetString()), item.GetProperty("foreign").GetInt32(), points.Length, .. points, bytes.Length, .. bytes]);
        }
        string output = Run($$"""
            const char data[] = { {{string.Join(", ", data)}} };
            char to[300];
            int main(void) {
                const char *p = data;
                int code;
                static const char marks[] = { 0xEF, 0xBB, 0xBF, 'a', 0xFE, 0xFF, 0xFE };
                static const char line[] = { 'a', 'b', 0x2500, 'c' };
                struct bintext stop = { TEXT_LATIN1 };
                for (int i = 0; i < {{all.Count}}; i++) {
                    const char *text = p + 3, *want = text + p[2] + 1;
                    int count = p[2], length = want[-1];
                    for (int room = 3; room < 200; room += 148) {
                        struct bintext job = { p[0], '?' };
                        int at = 0, n = 0;
                        while (at < count) {
                            to[n + room] = -7;
                            n += bin_write_text(to + n, room, text + at, count - at, &job);
                            if (job.taken == 0) { printf("stands still\n"); break; }
                            at += job.taken;
                        }
                        if (n != length || memcmp(to, want, length) || job.foreign != p[1]) printf("%d: %d of %d, %d\n", i, n, length, job.foreign);
                    }
                    p = want + length;
                }
                for (int room = 0; room < 4; room++) {     /* a character of three bytes, or nothing of it */
                    struct bintext job = { TEXT_UTF8 };
                    to[room] = -7;
                    printf("%d", bin_write_text(to, room, line + 2, 1, &job));
                    printf("%d%s ", job.taken, to[room] == -7 ? "" : "!");
                }
                printf("%d ", bin_write_text(to, 9, line, 4, &stop));
                printf("%d %d ", stop.taken, stop.foreign);
                printf("%d ", bin_text_mark(marks, 4, &code));
                printf("%d ", code);
                printf("%d ", bin_text_mark(marks + 4, 2, &code));
                printf("%d ", code);
                printf("%d ", bin_text_mark(marks + 5, 2, &code));
                printf("%d %d %d", code, bin_text_mark(marks, 2, &code), bin_text_mark(marks + 5, 1, &code));
                return 0;
            }
            """);
        Assert.Equal("00 00 00 31 2 2 1 3 0 2 2 2 1 0 0", output);
    }

    /// <summary>In one piece and in pieces of 1, 7 and 64 bytes.</summary>
    [Fact]
    public void CheckSums()
    {
        List<int> data = [];
        StringBuilder want = new();
        List<JsonElement> all = All("sums");
        foreach (JsonElement item in all)
        {
            int[] unit = Hex(item, "hex");
            data.AddRange([unit.Length, item.GetProperty("times").GetInt32(), .. unit]);
            want.Append($"{item.GetProperty("crc32").GetString()} {item.GetProperty("internet").GetInt32()} {item.GetProperty("sha256").GetString()}\n");
        }
        string output = Run($$"""
            const int data[] = { {{string.Join(", ", data)}} };
            static const int pieces[] = { 100000, 1, 7, 64 };
            char all[10001];
            int main(void) {
                const int *p = data;
                for (int i = 0; i < {{all.Count}}; i++) {
                    char first[32];
                    int count = p[0] * p[1];
                    for (int k = 0; k < count; k++) all[k] = p[2 + k % p[0]];
                    for (int j = 0; j < (count > 600 ? 1 : 4); j++) {
                        int crc[2] = { 0, 0 }, sum = 0, good = 1;
                        struct binsha s;
                        char digest[32];
                        bin_sha256_start(&s);
                        for (int at = 0; at < count; at += pieces[j]) {
                            int n = count - at < pieces[j] ? count - at : pieces[j];
                            if (!bin_crc32(crc, all + at, n) || !bin_sha256(&s, all + at, n)) good = 0;
                            if (j % 3 == 0 && !bin_sum16(&sum, all + at, n)) good = 0;
                        }
                        bin_sha256_end(&s, digest);
                        if (!good) printf("no bytes?\n");
                        if (j) {
                            if (memcmp(first, digest, 32)) printf("in pieces of %d\n", pieces[j]);
                            continue;
                        }
                        memcpy(first, digest, 32);
                        printf("%04x%04x %d ", crc[1], crc[0], 65535 - sum);
                        for (int k = 0; k < 32; k++) printf("%02x", digest[k]);
                        printf("\n");
                    }
                    p += p[0] + 2;
                }
                return 0;
            }
            """, 20_000_000_000);
        Assert.Equal(want.ToString(), output);
    }

    [Fact]
    public void SumsRefuseWhatIsNoByte()
    {
        string output = Run("""
            int main(void) {
                static const char bad[] = { 1, 256, 1, -1, 1, 9841, 1, -9841 };
                struct binsha s;
                int crc[2] = { 3, 4 }, sum = 5;
                bin_sha256_start(&s);
                for (int i = 0; i < 8; i += 2) {
                    printf("%d%d%d ", bin_crc32(crc, bad + i, 2), bin_sum16(&sum, bad + i, 2), bin_sha256(&s, bad + i, 2));
                    printf("%d ", bin_sum16(&sum, bad + i + 1, 1));
                }
                printf("%d %d %d %d", crc[0], crc[1], sum, s.count);
                return 0;
            }
            """);
        Assert.Equal("000 0 000 0 000 0 000 0 3 4 5 0", output);
    }

    /// <summary>The same as in C#, cut into random pieces, both ways.</summary>
    [Fact]
    public void CodesInPieces()
    {
        Random random = new(5);
        List<int> data = [];
        int count = 0;
        void Add(int what, IEnumerable<int> from, IEnumerable<int> to)
        {
            int[] a = [.. from];
            int[] b = [.. to];
            data.AddRange([what, a.Length, .. a, b.Length, .. b]);
            count++;
        }
        for (int length = 0; length < 45; length++)
        {
            byte[] bytes = new byte[length];
            random.NextBytes(bytes);
            short[] trytes = [.. Enumerable.Range(0, length).Select(_ => (short)random.Next(-9841, 9842))];
            int[] loose = [.. bytes.Select(b => (int)b)];
            Add(0, loose, Codings.ToHex(bytes).Select(c => (int)c));
            Add(1, Codings.ToHex(bytes, true).Select(c => (int)c), loose);
            Add(2, loose, Codings.ToBase64(bytes).Select(c => (int)c));
            Add(3, Codings.ToBase64(bytes, true).Select(c => (int)c), loose);
            Add(4, loose, Codings.ToPacked(bytes).Select(t => (int)t));
            Add(5, Codings.ToPacked(bytes).Select(t => (int)t), loose);
            Add(6, trytes.Select(t => (int)t), TritFile.Pack(trytes).Select(b => (int)b));
            Add(7, TritFile.Pack(trytes).Select(b => (int)b), trytes.Select(t => (int)t));
        }
        foreach (JsonElement item in All("packed"))
        {
            Add(4, Hex(item, "hex"), Numbers(item.GetProperty("trytes")));
        }
        string output = Run($$"""
            const char data[] = { {{string.Join(", ", data)}} };
            char to[300];
            int main(void) {
                const char *p = data;
                srand(3);
                for (int i = 0; i < {{count}}; i++) {
                    const char *from = p + 2, *want = from + p[1] + 1;
                    int count = p[1], length = want[-1];
                    for (int round = 0; round < 4; round++) {
                        struct bincode c;
                        int at = 0, n = 0, m;
                        bin_code_start(&c, p[0]);
                        while (at < count) {
                            int piece = round ? 1 + rand() % (4 * round) : count;
                            int room;
                            if (piece > count - at) piece = count - at;
                            room = bin_code_room(p[0], piece);
                            to[n + room] = -9000;
                            m = bin_code(&c, to + n, from + at, piece);
                            if (m < 0 || m > room || to[n + room] != -9000) { printf("%d: %d", i, m); break; }
                            n += m;
                            at += piece;
                        }
                        m = bin_code_end(&c, to + n);
                        n += m;
                        if (m < 0 || n != length || memcmp(to, want, n)) printf("%d (%d), round %d: %d of %d\n", i, p[0], round, n, length);
                    }
                    p = want + length;
                }
                printf("done");
                return 0;
            }
            """);
        Assert.Equal("done", output);
    }

    [Fact]
    public void DamagedCodes_AreRefused()
    {
        List<int> data = [];
        int count = 0;
        void Add(int what, IEnumerable<int> from)
        {
            int[] a = [.. from];
            data.AddRange([what, a.Length, .. a]);
            count++;
        }
        All("badHex").ForEach(item => Add(1, item.GetString()!.Select(c => (int)c)));
        All("badBase64").ForEach(item => Add(3, item.GetString()!.Select(c => (int)c)));
        All("badPacked").ForEach(item => Add(5, Numbers(item)));
        foreach (int what in new[] { 0, 2, 4 })
        {
            Add(what, [1, 2, 256]);
            Add(what, [1, 2, 3, 4, 5, 6, -1, 8]);
            Add(what, [-9841]);
        }
        Add(7, [243]);
        Add(7, [121, 121, 121, 255, 121, 121, 121, 121, 121]);
        Add(7, [121, -1]);
        Add(7, [121]);
        Add(7, [121, 242]);
        string output = Run($$"""
            const char data[] = { {{string.Join(", ", data)}} };
            char to[300];
            int main(void) {
                const char *p = data;
                for (int i = 0; i < {{count}}; i++) {
                    struct bincode c;
                    bin_code_start(&c, p[0]);
                    if (bin_code(&c, to, p + 2, p[1]) >= 0 && bin_code_end(&c, to) >= 0) printf("%d (%d) was taken\n", i, p[0]);
                    p += 2 + p[1];
                }
                printf("done");
                return 0;
            }
            """);
        Assert.Equal("done", output);
    }

    [Fact]
    public void HeadsOfTritFiles()
    {
        List<int> data = [];
        List<string> want = [];
        foreach (JsonElement item in All("trb").Concat(All("badTrb")))
        {
            int[] file = Hex(item, "file");
            data.AddRange([file.Length, .. file]);
            bool good = item.TryGetProperty("trytes", out JsonElement trytes);
            want.Add(good ? $"{trytes.GetArrayLength()} {item.GetProperty("kind").GetInt32()}" : "damaged");
        }
        string output = Run($$"""
            const char data[] = { {{string.Join(", ", data)}} };
            char trytes[300], again[600];
            /* A whole file, as a program would read it. */
            int check(const char *file, int length) {
                struct trbhead head;
                struct trblook look;
                struct bincode c;
                int crc[2] = { 0, 0 };
                int n, m;
                if (!trb_read(&head, file, length) || length - TRB_HEAD != trb_size(head.trytes)) return 0;
                if (!bin_crc32(crc, file + TRB_HEAD, length - TRB_HEAD) || u32_compare(crc, head.crc)) return 0;
                bin_code_start(&c, CODE_UNTRITS);
                n = bin_code(&c, trytes, file + TRB_HEAD, length - TRB_HEAD);
                m = n < 0 ? -1 : bin_code_end(&c, trytes + n);
                if (m < 0 || n + m != head.trytes) return 0;
                memset(&look, 0, sizeof(look));
                trb_look(&look, trytes, n);
                trb_look(&look, trytes + n, m);
                if (trb_kind(&look) != head.kind) printf("another kind ");
                trb_write(again, &head);
                if (memcmp(again, file, TRB_HEAD)) printf("another head ");
                printf("%d %d\n", head.trytes, head.kind);
                return 1;
            }
            int main(void) {
                const char *p = data;
                for (int i = 0; i < {{want.Count}}; i++) {
                    if (!check(p + 1, *p)) printf("damaged\n");
                    p += *p + 1;
                }
                printf("%d %d %d %d %d", trb_size(TRB_MOST), trb_size(TRB_MOST + 1), trb_size(-1), trb_size(0), trb_size(7));
                return 0;
            }
            """);
        Assert.Equal(string.Join('\n', want) + $"\n{TritFile.BytesFor(TritFile.MostTrytes)} -1 -1 0 13", output);
    }

    private static int[] Numbers(JsonElement list)
    {
        return [.. list.EnumerateArray().Select(value => value.GetInt32())];
    }

    private static string Run(string source, long cycles = 2_000_000_000)
    {
        return LibraryHost.Run("#include <stdio.h>\n#include <stdlib.h>\n#include <string.h>\n#include <binary.h>\n#include <wide.h>\n" + source, cycles).Output;
    }

    private static int[] Words(BigInteger value, int count)
    {
        BigInteger all = T3.WordMod;
        int[] words = new int[count];
        for (int i = 0; i < count; i++)
        {
            BigInteger low = ((value + T3.WordMax) % all + all) % all - T3.WordMax;
            words[i] = (int)low;
            value = (value - low) / all;
        }
        Assert.True(value.IsZero);
        return words;
    }

    private static List<JsonElement> All(string name)
    {
        return [.. Cases.GetProperty(name).EnumerateArray()];
    }

    private static int[] Hex(JsonElement item, string name)
    {
        return [.. Convert.FromHexString(item.GetProperty(name).GetString()!).Select(b => (int)b)];
    }

    private static BigInteger Big(JsonElement item, string name)
    {
        return BigInteger.Parse(item.GetProperty(name).GetString()!, CultureInfo.InvariantCulture);
    }

    private static JsonElement Load([CallerFilePath] string here = "")
    {
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "shared", "binary-cases.json"))).RootElement;
    }
}
