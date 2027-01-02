using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>memcpy, memmove, memset, memcmp and memchr on the real kernel, which does the large blocks with the block mover U19.</summary>
public sealed class LargeBlockTests(ITestOutputHelper log)
{
    private const string Header = """
        #include <dos.h>
        #include <sys.h>
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        #define POOL 60000
        int seed;
        int next(int range) { seed = seed * 1664525 + 101390422; int n = seed / 729 % range; return n < 0 ? -n : n; }
        int cycles;
        int now(void) { asm("MFS A, CYC\n ST [cycles], A"); return cycles; }
        FILE *out;

        """;

    private static string[] Run(string source)
    {
        AssemblyOutput program = ProgramBuilder.Build([new SourceText("test.c", Header + source)], Path.Combine(LibraryHost.OsFolder, "lib"));
        Assert.True(program.Success, string.Join('\n', program.Diagnostics));
        ShellSystem system = ShellSystem.BootWithProgram(@"C:\T\TEST.EXE", program);
        system.Run("\\t\\test", 900_000_000);
        return system.CheckedVolume().ReadText(@"C:\T\OUT.TXT").Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>
    /// Sizes on both sides of every limit, blocks that overlap, and blocks a multiple of 19,683 trytes apart, whose pages shared an entry of the page guard until 2026-12-26.
    /// </summary>
    [Fact]
    public void Large_blocks_come_out_like_a_loop()
    {
        Assert.Equal(["wrong 0"], Run("""
            int main(void) {
                char *real = malloc(POOL);
                char *model = malloc(POOL);
                int wrong = 0;
                out = fopen("\\T\\OUT.TXT", "w");
                seed = 815;
                for (int i = 0; i < POOL; i++) real[i] = model[i] = next(19683) - 9841;
                for (int round = 0; round < 90; round++) {
                    int kind = round % 3;
                    int n = kind == 2 && round % 2 ? 19680 + next(9) : round % 5 == 0 ? 2900 + next(40) : 200 + next(900);
                    int from = next(20000);
                    int to = round % 4 == 0 ? from + next(300) - 150 : from + 19683 + next(1400) - 700;
                    if (to < 0) to = 0;
                    char *result;
                    if (kind == 0 && (to >= from + n || to <= from)) {
                        for (int i = 0; i < n; i++) model[to + i] = model[from + i];
                        result = memcpy(real + to, real + from, n);
                    } else if (kind < 2) {
                        if (to <= from) for (int i = 0; i < n; i++) model[to + i] = model[from + i];
                        else for (int i = n; i-- > 0; ) model[to + i] = model[from + i];
                        result = memmove(real + to, real + from, n);
                    } else {
                        for (int i = 0; i < n; i++) model[to + i] = round * 101;
                        result = memset(real + to, round * 101, n);
                    }
                    if (result != real + to) wrong++;
                    for (int i = -3; i < n + 3; i++) if (to + i >= 0 && real[to + i] != model[to + i]) { wrong++; real[to + i] = model[to + i]; }
                }
                for (int i = 0; i < POOL; i++) if (real[i] != model[i]) wrong++;
                fprintf(out, "wrong %d\n", wrong);
                fclose(out);
                return 0;
            }
            """));
    }

    [Fact]
    public void Comparing_and_looking_answer_like_a_loop()
    {
        Assert.Equal(["wrong 0"], Run("""
            int main(void) {
                char *a = malloc(POOL);
                char *b = malloc(POOL);
                int wrong = 0;
                out = fopen("\\T\\OUT.TXT", "w");
                seed = 816;
                memset(a, 7, POOL);
                memset(b, 7, POOL);
                for (int round = 0; round < 300; round++) {
                    int n = round % 10 == 0 ? next(30000) : next(500);
                    int at = next(1000);
                    int place = next(n + n / 3 + 1);
                    int value = next(19683) - 9841;
                    if (value == 7) value = 8;
                    a[at + place] = value;
                    int expected = place < n ? value - 7 : 0;
                    if (memcmp(a + at, b + at, n) != expected || memcmp(b + at, a + at, n) != -expected) wrong++;
                    char *found = memchr(a + at, value, n);
                    if (found != (place < n ? a + at + place : NULL)) wrong++;
                    if (memchr(a + at, value + 19683, n) || memchr(a + at, 7, n) != (n == 0 || n == 1 && place == 0 ? NULL : place ? a + at : a + at + 1)) wrong++;
                    if (n && (dos_blockfind(a + at, n, value, FIND_VALUE) != (place < n ? place : n)
                           || dos_blockfind(a + at, n, 7, FIND_OTHER) != (place < n ? place : n)
                           || dos_blockfind(a + at, n, (int)(b + at), FIND_DIFFERENCE) != (place < n ? place : n))) wrong++;
                    a[at + place] = 7;
                }
                fprintf(out, "wrong %d\n", wrong);
                fclose(out);
                return 0;
            }
            """));
    }

    /// <summary>The second number is the limit: for small blocks what the plain loops needed before, and a little more; for large ones a part of that. The best of six runs, so that no timer interrupt counts.</summary>
    [Fact]
    public void Small_blocks_cost_no_more_than_before_and_large_ones_less()
    {
        // 2026-12-25: copy-81 was 318 and copy-243 was 790. The start code of the library grew for threads, which moves the program in the cache: 321 and 797.
        // 2026-12-25: look-243 had the limit 2600. The process table grew by 108 trytes. The same code needs 2,435 to 2,710 cycles, depending on where the kernel's data lies.
        // 2026-12-25, evening: mutexes with a name came, 2,615 to 2,780 for the same code at five places. look-243 had 2750, compare-243 3200 (3,195 measured).
        // 2027-01-01: the kernel protects the answer of a search until it is read: 3,358 to 3,471 and 2,916 to 2,941. The limits were 3350 and 2900.
        // 2026-12-25, night: copy-729 had 2110. The byte forms of drive H came into the kernel; memcpy is the same and lies elsewhere in the cache: 2,163.
        string[] lines = Run("""
            #define TIME(what, limit, x) { int best = 1000000; for (int k = 0; k < 6; k++) { int t = now(); x; t = now() - t; if (t < best) best = t; } fprintf(out, "%s %d %d\n", what, best, limit); }
            int main(void) {
                char *a = malloc(POOL);
                char *b = a + 14580 + 365;
                char *same = a + 19683;
                out = fopen("\\T\\OUT.TXT", "w");
                memset(a, 0, POOL);
                TIME("copy-9", 124, memcpy(b, a, 9))
                TIME("copy-81", 330, memcpy(b, a, 81))
                TIME("copy-243", 815, memcpy(b, a, 243))
                TIME("copy-729", 2210, memcpy(b, a, 729))
                TIME("copy-4374", 14600, memcpy(b, a, 4374))
                TIME("copy-13122", 36000, memcpy(b, a, 13122))
                TIME("same-entry-243", 900, memcpy(same, a, 243))
                TIME("same-entry-729", 5200, memcpy(same, a, 729))
                TIME("same-entry-2187", 9000, memmove(same, a, 2187))
                TIME("fill-9", 175, memset(b, 0, 9))
                TIME("fill-729", 1650, memset(b, 0, 729))
                TIME("fill-39366", 62000, memset(a, 0, 39366))
                TIME("compare-9", 200, memcmp(b, a, 9))
                TIME("compare-81", 1300, memcmp(b, a, 81))
                TIME("compare-243", 3600, memcmp(b, a, 243))
                TIME("compare-729", 4800, memcmp(b, a, 729))
                TIME("compare-13122", 36000, memcmp(b, a, 13122))
                TIME("look-9", 172, memchr(b, 5, 9))
                TIME("look-81", 1000, memchr(b, 5, 81))
                TIME("look-243", 3000, memchr(b, 5, 243))
                TIME("look-13122", 22000, memchr(b, 5, 13122))
                fclose(out);
                return 0;
            }
            """);
        foreach (string line in lines)
        {
            log.WriteLine(line);
        }
        Assert.Equal(21, lines.Length);
        Assert.Empty(lines.Where((string line) => int.Parse(line.Split(' ')[1]) > int.Parse(line.Split(' ')[2])));
    }
}
