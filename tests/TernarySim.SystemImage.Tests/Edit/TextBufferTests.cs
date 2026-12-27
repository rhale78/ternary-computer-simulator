namespace TernarySim.SystemImage.Tests.Edit;

/// <summary>The editor's text buffer, compiled into small programs that run under the real kernel.</summary>
public sealed class TextBufferTests
{
    private const string Head = """
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        #include <dos.h>
        #include "text.h"
        static char all[60000];
        static void show(struct text *t) {
            int n = text_copy(t, 0, all, 50000);
            all[n] = 0;
            for (int i = 0; i < n; i++) if (all[i] == '\n') all[i] = '|';
            printf("%d/%d %s\n", t->length, t->lines, all);
        }

        """;

    private static string Run(string body)
    {
        return EditSystem.RunUnit(EditSystem.BuildWith(Head + "int main(void) {\n" + body + "\nreturn 0; }", "text.c"));
    }

    [Fact]
    public void InsertAndDelete_KeepLengthLinesAndPositions()
    {
        string output = Run("""
            struct text *t = text_new();
            show(t);
            text_insert(t, 0, "hello\nworld", 11);
            show(t);
            text_insert(t, 5, ", big\nwide", 10);
            show(t);
            printf("%d %d %d\n", text_line_of(t, 0), text_line_of(t, 11), text_line_of(t, t->length));
            printf("%d %d %d %d\n", text_line_start(t, 0), text_line_start(t, 1), text_line_start(t, 2), text_line_start(t, 9));
            printf("%d %d %d\n", text_start(t, 13), text_end(t, 13), text_end(t, 17));
            printf("%c %d\n", text_char(t, 7), text_char(t, 99));
            text_delete(t, 5, 10);
            show(t);
            text_delete(t, 0, 11);
            show(t);
            text_free(t);
            """);
        Assert.Equal("""
            0/0 
            11/1 hello|world
            21/2 hello, big|wide|world
            0 1 2
            0 11 16 16
            11 15 21
            b 10
            11/1 hello|world
            0/0 

            """.Replace("\r\n", "\n"), output);
    }

    [Fact]
    public void RandomEdits_AgreeWithAPlainArray()
    {
        string output = Run("""
            static char model[60000];
            static char piece[4000];
            int length = 0;
            int errors = 0;
            struct text *t = text_new();
            srand(7);
            for (int round = 0; round < 300; round++) {
                int at = length ? rand() % (length + 1) : 0;
                if (rand() % 5 < 3 || length < 100) {
                    int n = rand() % 4 == 0 ? rand() % 3900 : rand() % 30;
                    if (length + n > 50000) continue;
                    for (int i = 0; i < n; i++) piece[i] = rand() % 20 == 0 ? '\n' : 'a' + rand() % 26;
                    text_insert(t, at, piece, n);
                    memmove(model + at + n, model + at, length - at);
                    memcpy(model + at, piece, n);
                    length += n;
                } else {
                    int n = rand() % 4 == 0 ? rand() % 5000 : rand() % 30;
                    if (n > length - at) n = length - at;
                    text_delete(t, at, n);
                    memmove(model + at, model + at + n, length - at - n);
                    length -= n;
                }
                int lines = 0;
                for (int i = 0; i < length; i++) lines += model[i] == '\n';
                int probe = rand() % (length + 1);
                int line = 0, start = 0;
                for (int i = 0; i < probe; i++) if (model[i] == '\n') { line++; start = i + 1; }
                if (t->length != length || t->lines != lines) errors++;
                if (text_copy(t, 0, all, 60000) != length || memcmp(all, model, length)) errors++;
                if (text_line_of(t, probe) != line || text_start(t, probe) != start || text_line_start(t, line) != start) errors++;
                if (errors) { printf("round %d ", round); break; }
            }
            int used = 0, blocks = 0;
            for (struct block *b = t->first; b; b = b->next) { used += b->used; blocks++; }
            printf("errors %d, blocks add up %d, well filled %d\n", errors, used == length, blocks < length / 400 + 3);
            """);
        Assert.Equal("errors 0, blocks add up 1, well filled 1\n", output);
    }

    [Fact]
    public void WithoutMemory_InsertFailsAndChangesNothing()
    {
        string output = Run("""
            struct text *t = text_new();
            struct meminfo info;
            static char piece[20000];
            memset(piece, 'x', 20000);
            text_insert(t, 0, "keep", 4);
            for (;;) {
                dos_meminfo(&info);
                if (info.largest < 5000) break;
                dos_alloc(info.largest > 100000 ? 100000 : info.largest - 3000);
            }
            printf("%d ", text_insert(t, 2, piece, 20000));
            show(t);
            printf("%d ", text_insert(t, 2, "--", 2));
            show(t);
            """);
        Assert.Equal("0 4/0 keep\n1 6/0 ke--ep\n", output);
    }

    /// <summary>Many small replacements, checked against a plain string, and without blocks that are half empty.</summary>
    [Fact]
    public void Replace_AgreesWithAPlainString()
    {
        string output = Run("""
            static char plain[60000];
            struct text *t = text_new();
            char piece[40];
            int length = 0, wrong = 0, blocks = 0, seed = 7;
            for (int i = 0; i < 900; i++) {
                int n = sprintf(piece, "row %d of it\n", i);
                text_insert(t, t->length, piece, n);
                memcpy(plain + length, piece, n);
                length += n;
            }
            for (int i = 0; i < 1500; i++) {
                seed = (seed * 37 + 11) % 100003;
                int at = seed % length;
                int out = seed % 9 == 0 ? 2000 : seed % 7;
                int in = seed / 5 % (seed % 11 == 0 ? 40 : 8);
                if (length < 8000 && out > 20) out = 0;
                if (at + out > length) out = length - at;
                for (int k = 0; k < in; k++) piece[k] = k % 5 == 4 ? '\n' : 'a' + (seed + k) % 26;
                if (!text_replace(t, at, out, piece, in)) wrong++;
                memmove(plain + at + in, plain + at + out, length - at - out);
                memcpy(plain + at, piece, in);
                length += in - out;
                if (t->length != length || t->lines != count_lines(plain, length)) wrong++;
            }
            text_copy(t, 0, all, length);
            for (struct block *b = t->first; b; b = b->next) blocks++;
            printf("%d wrong, same %d\n", wrong, memcmp(all, plain, length) == 0);
            printf("enough blocks %d\n", blocks <= 3 * length / BLOCK_TEXT + 3);
            """);
        Assert.Equal("0 wrong, same 1\nenough blocks 1\n", output);
    }
}
