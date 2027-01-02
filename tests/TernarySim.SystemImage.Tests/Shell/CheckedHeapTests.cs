using System.Text.RegularExpressions;
using TernarySim.Storage;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using Xunit;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>malloc with marks and with forbidden pages (heap.h), and the index checks of CC /B under the real kernel.</summary>
public sealed class CheckedHeapTests
{
    private const string Headers = "#include <stdio.h>\n#include <stdlib.h>\n#include <string.h>\n";

    private static AssemblyOutput Build(string body, bool checks)
    {
        string text = Headers + (checks ? "" : "#include <heap.h>\n") + body;
        AssemblyOutput output = ProgramBuilder.Build([new SourceText("t.c", text)], Path.Combine(LibraryHost.OsFolder, "lib"), checks: checks ? _ => true : null);
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        return output;
    }

    /// <summary>What the program writes, with offsets in the program as N, and its exit code in the last line.</summary>
    private static string Run(string body, bool checks = false, string before = "", string after = "IF ERRORLEVEL 1 ECHO failed")
    {
        ShellSystem system = ShellSystem.Boot((TfsVolume volume) => volume.WriteFile(@"C:\T.EXE", Build(body, checks).Program!.ToTrytes()));
        if (before.Length > 0)
        {
            system.Run(before);
        }
        string output = system.Run("T") + "\n" + system.Run(after);
        return Regex.Replace(output.Replace("\r", "").Trim(), "at offset [0-9]+", "at offset N");
    }

    [Fact]
    public void AllIsWell()
    {
        Assert.Equal("ab 0 0 0 2 1", Run("""
            int main(void) {
                char *a = malloc(1);
                char *b = calloc(3, 5);
                char *c = strdup("ab");
                int modes;
                a[0] = 'x';
                memset(b, 1, 15);
                b = realloc(b, 17);
                b[16] = 2;
                b = realloc(b, 2000);
                b[1999] = 3;
                b = realloc(b, 4);
                b[3] = b[2];
                modes = heap_mode(HEAP_STRICT);
                printf("%s %d ", c, heap_check());
                free(a);
                free(NULL);
                a = malloc(700);
                memset(a, 5, 700);
                a = realloc(a, 800);
                a[799] = a[699] - 5;
                printf("%d %d ", heap_check(), a[799]);
                free(c);
                printf("%d ", heap_mode(HEAP_PLAIN));
                c = malloc(10);
                c = realloc(c, 1000);
                free(c);
                free(b);
                free(a);
                printf("%d", modes);
                return 0;
            }
            """));
    }

    [Theory]
    [InlineData("a[20] = 0; free(a);", "heap: the block of 20 trytes, made at offset N was written behind its end\nheap: free at offset N has found it")]
    [InlineData("a[21] = 7; a = realloc(a, 50);", "heap: the block of 20 trytes, made at offset N was written behind its end\nheap: realloc at offset N has found it")]
    [InlineData("a[-1] = 0; free(a);", "heap: the block of 20 trytes, made at offset N was written before its start\nheap: free at offset N has found it")]
    [InlineData("memset(a - 8, 0, 8); free(a);", "heap: a block was written before its start\nheap: free at offset N has found it")]
    [InlineData("free(a); free(a);", "heap: a block was freed twice\nheap: free at offset N has found it")]
    [InlineData("free(a + 2);", "heap: this address is not a block of malloc\nheap: free at offset N has found it")]
    [InlineData("a[20] = 0;", "heap: the block of 20 trytes, made at offset N was written behind its end")]
    public void MarksShowWhatWasWrittenOutside(string mistake, string message)
    {
        Assert.Equal("before\n" + message + "\nfailed", Run("int main(void) { char *a = malloc(20); char *b = malloc(3); puts(\"before\"); " + mistake + " return b == NULL; }"));
    }

    [Fact]
    public void HeapCheckCountsDamagedBlocks()
    {
        Assert.Equal("""
            heap: the block of 5 trytes, made at offset N was written behind its end
            heap: the block of 4 trytes, made at offset N was written behind its end
            2
            heap: the block of 5 trytes, made at offset N was written behind its end
            heap: the block of 4 trytes, made at offset N was written behind its end
            failed
            """.ReplaceLineEndings("\n"), Run("int main(void) { char *a = malloc(4); char *b = malloc(5); char *c = malloc(6); a[4] = b[5] = c[5] = 1; printf(\"%d\\n\", heap_check()); return 0; }"));
    }

    [Theory]
    [InlineData("a[size] = 1;")]
    [InlineData("a[0] = a[size];")]
    [InlineData("memset(a, 0, size + 1);")]
    [InlineData("*(int *)(a + size) = 0;")]
    public void StrictBlocksStopAtTheInstruction(string mistake)
    {
        foreach (int size in (int[])[1, 20, 709, 710, 3000])
        {
            string output = Run($"int main(void) {{ int size = {size}; char *a; heap_mode(HEAP_STRICT); a = malloc(size); a[size - 1] = 5; puts(\"before\"); {mistake} puts(\"after\"); return 0; }}");
            Assert.Equal("before\nT was stopped: memory that is not its own at offset N", output);
        }
    }

    /// <summary>
    /// Any single word that the heap keeps in front of a block may be damaged, by any value: also by one that looks like the mark of
    /// a plain, a strict or a free block. Seven words: next, prev, size, who, front, kind, and before them the one of malloc.c.
    /// </summary>
    [Theory]
    [InlineData(false, "free(b);")]
    [InlineData(false, "")]
    [InlineData(true, "free(b);")]
    [InlineData(true, "b = realloc(b, 400);")]
    [InlineData(true, "")]
    public void NoDamagedWordOfTheHeapPassesForAGoodOne(bool withPlainBlocks, string end)
    {
        string body = $$"""
            #include <dos.h>
            int main(int argc, char **argv) {
                static int values[] = { 0, 1, 3, 81, -20, 141414141, 151515151, 161616161, 131313131 };
                char *plain = NULL;
                char *a;
                char *b;
                char *c;
                int missed = 0;
                static char list[500];
                if (argc > 2) {
                    int *word;
                    if ({{(withPlainBlocks ? 1 : 0)}}) { heap_mode(HEAP_PLAIN); plain = malloc(9); heap_mode(HEAP_MARKED); }
                    a = malloc(30); b = malloc(20); c = malloc(30);
                    word = (int *)b - atoi(argv[1]);
                    if (*word == values[atoi(argv[2])]) return 1;
                    *word = values[atoi(argv[2])];
                    {{end}}
                    return a == c;
                }
                for (int i = 1; i <= 7; i++) {
                    for (int k = 0; k < 9; k++) {
                        char where[14]; char value[14]; char *arguments[4]; int code;
                        itoa(i, where, 10); itoa(k, value, 10);
                        arguments[0] = "T"; arguments[1] = where; arguments[2] = value; arguments[3] = NULL;
                        fflush(stdout);
                        code = spawnv(P_WAIT, "C:\\T.EXE", arguments);
                        if (code == 0 && missed++ < 12) { sprintf(list + strlen(list), "missed word %d value %d\n", i, values[k]); }
                    }
                }
                FILE *f = fopen("C:\\OUT.TXT", "w");      // the messages of 63 programs scroll the screen away
                fprintf(f, "%s%d missed\n", list, missed);
                fclose(f);
                return 0;
            }
            """;
        string output = Run(body, after: @"TYPE C:\OUT.TXT");
        List<string> missed = [.. output.Split('\n').Where(line => line.Contains("missed", StringComparison.OrdinalIgnoreCase))];
        Assert.True(missed is ["0 missed"], missed.Count > 0 ? string.Join(", ", missed) : output);
    }

    /// <summary>A new block is linked to the damaged one. That must not make its mark right again.</summary>
    [Fact]
    public void ANewBlockDoesNotHideTheDamageOfTheOneBefore()
    {
        string output = Run("int main(void) { char *a = malloc(20); char *b; ((int *)a)[-4] = 21; b = malloc(20); puts(\"after\"); free(b); return 0; }");
        Assert.Equal("heap: a block was written before its start\nheap: malloc at offset N has found it\nfailed", output);
    }

    /// <summary>Four threads make, change and free blocks. The blocks of all threads are neighbours in one list. {0} ends the work of a thread.</summary>
    private const string Workers = """
        #include <thread.h>
        #include <dos.h>
        static int until;
        static int wrong;
        static int work(void *argument) {
            int mine = (int)argument;
            int rounds = 0;
            char *kept[3] = { NULL, NULL, NULL };
            int size[3];
            while (dos_millis() < until) {
                int k = rounds % 3;
                int n = 5 + (rounds * 7 + mine) % 60;
                switch ((rounds + mine) % 4) {
                case 0:
                    free(kept[k]);
                    kept[k] = malloc(n);
                    size[k] = n;
                    memset(kept[k], mine, n);
                    break;
                case 1:
                case 2:
                    kept[k] = realloc(kept[k], n);
                    if (kept[k] && rounds > 9 && n > 5 && size[k] > 5 && kept[k][4] != mine) wrong++;
                    size[k] = n;
                    memset(kept[k], mine, n);
                    break;
                default:
                    if (rounds % 5 == 0 && wrong == 0 && heap_check()) { wrong++; until = 0; }
                }
                rounds++;
            }
            LAST
            for (int k = 0; k < 3; k++) free(kept[k]);
            return rounds > 50;
        }
        int main(void) {
            int threads[4];
            int good = 0;
            heap_mode(MODE);
            until = dos_millis() + 6000;
            for (int i = 0; i < 4; i++) threads[i] = thread_start(work, (void *)(i + 1));
            for (int i = 0; i < 4; i++) good += thread_join(threads[i]);
            printf("%d good, %d wrong, %d damaged\n", good, wrong, heap_check());
            return 0;
        }
        """;

    [Theory]
    [InlineData("HEAP_MARKED")]
    [InlineData("HEAP_STRICT")]
    public void ThreadsDoNotTakeEachOthersChangesForDamage(string mode)
    {
        string output = Run(Workers.Replace("LAST", "").Replace("MODE", mode));
        Assert.True(output == "4 good, 0 wrong, 0 damaged", output);
    }

    [Fact]
    public void AnOverrunBetweenThreadsIsStillFound()
    {
        string output = Run(Workers.Replace("LAST", "if (mine == 3) kept[1][size[1]] = 1;").Replace("MODE", "HEAP_MARKED"));
        Assert.True(Regex.IsMatch(output, @"^(heap: the block of \d+ trytes, made at offset N was written behind its end\n)+heap: (free|realloc) at offset N has found it\nfailed$"), output);
    }

    /// <summary>A thread that ended inside of the heap leaves the lock to the next one, so the test at the end does not wait for ever.</summary>
    [Fact]
    public void ALockThatNobodyGivesBackDoesNotStopTheEnd()
    {
        Assert.Equal("joined", Run("""
            #include <thread.h>
            extern int lock__lib_heap;
            static int work(void *argument) { char *a = malloc(9); mutex_lock((mutex_t *)&lock__lib_heap); return a != NULL; }
            int main(void) { char *a = malloc(9); if (thread_join(thread_start(work, NULL)) == 1) puts("joined"); return a == NULL; }
            """));
    }

    /// <summary>When the heap has lost its list of blocks, it must not say that all of them are well.</summary>
    [Fact]
    public void ALostListIsNoticed()
    {
        string output = Run("extern int blocks__lib_heap; int main(void) { char *a = malloc(20); char *b = malloc(20); blocks__lib_heap = 0; return a == b; }");
        Assert.Equal("heap: the list of blocks is damaged\nfailed", output);
    }

    /// <summary>The guard asks for the page of the second tryte, too. (Until 2026-12-31 such a word was not seen.)</summary>
    [Fact]
    public void AWordThatBeginsInTheLastTryteIsSeen()
    {
        Assert.StartsWith("T was stopped: memory that is not its own", Run("int main(void) { char *a; heap_mode(HEAP_STRICT); a = malloc(20); *(int *)(a + 19) = 0; puts(\"after\"); free(a); return 0; }"));
    }

    /// <summary>The environment makes a finished program strict, for tests. A program without checks does not look at it.</summary>
    [Fact]
    public void TheEnvironmentMakesAProgramStrict()
    {
        const string Body = "int main(void) { char *a = malloc(20); puts(\"before\"); a[20] = 0; puts(\"after\"); return 0; }";
        Assert.Equal("before\nT was stopped: memory that is not its own at offset N", Run(Body, true, "SET HEAP=STRICT"));
        Assert.Equal("before\nafter\nheap: the block of 20 trytes, made at offset N was written behind its end\nfailed", Run(Body, true));
    }

    /// <summary>When the kernel has no more pages, blocks are only marked. Everything is given back at the end.</summary>
    [Fact]
    public void StrictBlocksRunOutSoftly()
    {
        Assert.Equal("ok 0", Run("""
            static char *all[3000];
            int main(void) {
                heap_mode(HEAP_STRICT);
                for (int i = 0; i < 3000; i++) {
                    all[i] = malloc(50);
                    if (all[i] == NULL) { printf("none %d", i); return 1; }
                    memset(all[i], i % 9, 50);
                }
                for (int i = 0; i < 3000; i++) {
                    if (all[i][49] != i % 9) { printf("wrong %d", i); return 1; }
                }
                printf("ok %d", heap_check());
                for (int i = 0; i < 3000; i++) { free(all[i]); }
                return 0;
            }
            """));
    }

    [Theory]
    [InlineData("static int t[10]; int main(int argc, char **argv) { puts(\"before\"); return t[argc + 9]; }", "before\nt.c(4): index 10 is outside of the array: it has 10 elements, 0 to 9\nfailed")]
    [InlineData("static int t[1]; static void last(void) { puts(\"last\"); } int main(int argc, char **argv) { atexit(last); printf(\"before \"); return t[-argc]; }",
        "before last\nt.c(4): index -1 is outside of the array: it has 1 element, 0\nfailed")]
    public void WrongIndexUnderTheKernel(string body, string expected)
    {
        Assert.Equal(expected, Run(body, true));
    }

    [Fact]
    public void WhichSaysWhetherAProgramWasBuiltWithChecks()
    {
        ShellSystem system = ShellSystem.Boot((TfsVolume volume) =>
        {
            volume.WriteFile(@"C:\ONE.EXE", Build("int main(void) { return 0; }", true).Program!.ToTrytes());
            volume.WriteFile(@"C:\TWO.EXE", Build("int main(void) { return 0; }", false).Program!.ToTrytes());
            volume.WriteText(@"C:\THREE.BAT", "@TWO\n");
        });
        Assert.Equal("C:\\ONE.EXE (built with checks)\nC:\\TWO.EXE\nC:\\THREE.BAT", system.Run("WHICH one two three").Replace("\r", "").Trim());
        Assert.Equal(@"C:\ONE.EXE (built with checks)", system.Run("WHICH /A one").Trim());
    }

    /// <summary>A program without checks has nothing of them, and the header tells the two apart.</summary>
    [Fact]
    public void ProgramsWithoutChecksPayNothing()
    {
        const string Body = "static int t[10]; int main(int argc, char **argv) { char *a = malloc(argc); free(a); return t[argc]; }";
        AssemblyOutput plain = ProgramBuilder.Build([new SourceText("t.c", Headers + Body)], Path.Combine(LibraryHost.OsFolder, "lib"));
        Assert.DoesNotContain(plain.Symbols!.Symbols, symbol => symbol.Name.Contains("heap") || symbol.Name.Contains("__tell") || symbol.Name.Contains("bounds"));
        Assert.False(plain.Program!.IsChecked);
        AssemblyOutput with = Build(Body, true);
        Assert.True(TernarySim.Toolchain.Formats.ExecutableFile.Parse(with.Program!.ToTrytes()).IsChecked);
        Assert.DoesNotContain(with.Symbols!.Symbols, symbol => symbol.Name is "malloc" or "free");
    }

    /// <summary>The offsets are those of the .SYM file. CC puts the program first and the start of the library behind it, so _start is no base.</summary>
    [Fact]
    public void OffsetsAreThoseOfTheSymbolFile()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.C", """
            #include <heap.h>
            #include <stdio.h>
            int last(void);
            int other(void) { puts("other"); return 5; }
            int main(void) { char *a = malloc(9); if (!a) return other() + last(); a[9] = 1; free(a); return 0; }
            int last(void) { puts("last"); return 7; }
            """));
        system.Run(@"cd \t");
        system.Run("cc /b a.c", 3_000_000_000);
        string shown = system.Run("a").Replace("\r", "");
        Dictionary<string, int> places = new string([.. system.CheckedVolume().ReadFile(@"C:\T\A.SYM").Select(c => (char)c)]).Split('\n').Select(line => line.Trim().Split(' ')).Where(words => words is ["S", _, _])
            .ToDictionary(words => words[2], words => int.Parse(words[1], System.Globalization.CultureInfo.InvariantCulture));
        MatchCollection offsets = Regex.Matches(shown, @"at offset (-?\d+)");
        Assert.True(offsets.Count == 2, shown);
        Assert.True(places["other"] < places["main"]);
        Assert.All(offsets, (Match m) => Assert.InRange(int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), places["main"], places["last"]));
    }
}
