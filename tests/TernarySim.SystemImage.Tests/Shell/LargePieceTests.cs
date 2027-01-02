namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>fread and fwrite hand large pieces to the system without their buffer. Nothing else may notice it.</summary>
public sealed class LargePieceTests
{
    /// <summary>The same random steps on a file with FILE and on a copy in memory: pieces of all sizes, ungetc, seeking, and changing between reading and writing.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void A_file_behaves_like_a_piece_of_memory(int seed)
    {
        string program = $$"""
            #include <stdio.h>
            #include <stdlib.h>
            #include <string.h>
            #define ROOM 30000
            static char all[ROOM], piece[ROOM], got[ROOM];
            static int length, at, step;
            static void wrong(const char *what) { printf("step %d: %s at %d of %d\n", step, what, at, length); exit(1); }
            int main(void)
            {
                FILE *f = fopen("C:\\T\\F", "w+");
                int reads = 0;
                srand({{seed}});
                for (step = 0; step < 400; step++) {
                    int n = rand() % 4 == 0 ? rand() % 5 * 729 : rand() % 3 == 0 ? rand() % 4000 : rand() % 90;
                    int what = rand() % 8;
                    if (what < 3 && at + n < ROOM) {
                        if (reads) fseek(f, 0, SEEK_CUR);
                        reads = 0;
                        for (int i = 0; i < n; i++) piece[i] = rand() % 19683 - 9841;
                        if (fwrite(piece, 1, n, f) != n) wrong("fwrite");
                        memcpy(all + at, piece, n);
                        at += n;
                        if (at > length) length = at;
                    } else if (what < 6) {
                        int there = n < length - at ? n : length - at;
                        if (!reads) fseek(f, 0, SEEK_CUR);
                        reads = 1;
                        got[there] = 77;
                        if (fread(got, 1, n, f) != there) wrong("fread");
                        if (memcmp(got, all + at, there) || got[there] != 77) wrong("content");
                        at += there;
                        if (there < n && !feof(f)) wrong("feof");
                        if (there && rand() % 2) {
                            ungetc(got[there - 1], f);
                            at--;
                            if (ftell(f) != at) wrong("ftell after ungetc");
                            if (fgetc(f) != all[at]) wrong("fgetc");
                            at++;
                        }
                    } else {
                        at = length ? rand() % (length + 1) : 0;
                        if (rand() % 2) fseek(f, at, SEEK_SET); else fseek(f, at - length, SEEK_END);
                    }
                    if (ftell(f) != at) wrong("ftell");
                    if (ferror(f)) wrong("ferror");
                }
                fclose(f);
                f = fopen("C:\\T\\F", "r");
                at = 0;
                if (fread(got, 1, ROOM, f) != length || memcmp(got, all, length)) wrong("the whole");
                printf("right");
                return 0;
            }
            """;
        Assert.Equal("right", ShellSystem.Boot((@"C:\T\X.EXE", program)).Run(@"t\x", 2_000_000_000).Trim());
    }

    /// <summary>The console tells the end of its input only once.</summary>
    [Fact]
    public void One_end_of_input_is_enough()
    {
        const string program = """
            #include <stdio.h>
            int main(void)
            {
                static char piece[2000];
                FILE *f = fopen("CON", "r");
                int count = fread(piece, 1, 2000, f);
                printf("%d trytes, end %d\n", count, feof(f) != 0);
                return 0;
            }
            """;
        ShellSystem system = ShellSystem.Boot((@"C:\T\X.EXE", program));
        system.Session.Type("t\\x\nab\n");
        system.Session.Press('Z', '\u001a', ctrl: true);
        system.Expect("3 trytes, end 1");
    }

    [Fact]
    public void A_full_disk_ends_a_large_piece_with_an_error()
    {
        const string program = """
            #include <stdio.h>
            #include <stdlib.h>
            int main(void)
            {
                static char piece[72900];
                FILE *f = fopen("C:\\T\\F", "w");
                int good = 0;
                while (good < 400 && fwrite(piece, 1, 72900, f) == 72900) good++;
                printf("%s %d", good < 400 ? "full" : "never full", ferror(f) != 0);
                fclose(f);
                return 0;
            }
            """;
        Assert.Equal("full 1", ShellSystem.Boot((@"C:\T\X.EXE", program)).Run(@"t\x", 4_000_000_000).Trim());
    }
}
