/* MORE - shows text one screen at a time.   MORE name ...   or   command | MORE */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <limits.h>
#include <dos.h>

static int cols = 80;                      /* size of the screen, or of the window */
static int page = 24;                      /* one row stays free for the question */
static int rows;                           /* rows used since the last stop */
static int col;
static int total;                          /* size of the file, 0 when unknown */
static int shown;

/* How much of the file was shown. The size on drive H: is in bytes, so it does not always fit. */
static int percent(void)
{
    int part = total < INT_MAX / 100 ? shown * 100 / total : shown / (total / 100);
    return shown >= total || part > 100 ? 100 : part;
}

/* Stops at a full screen. Returns 0 when the user has seen enough. */
static int next_page(void)
{
    int key;
    int code;
    if (total) {
        printf("\e[7m-- More (%d%%) --\e[0m", percent());
    } else {
        printf("\e[7m-- More --\e[0m");
    }
    fflush(stdout);
    do {
        key = dos_readkey(1);
        code = KEY_CODE(key);
    } while (key > 0 && code != KEY_SPACE && code != KEY_PGDN && code != KEY_ENTER && code != KEY_DOWN &&
             code != 'Q' && code != KEY_ESC);
    printf("\r\e[K");
    if (code == KEY_ENTER || code == KEY_DOWN) {
        rows = page - 1;                   /* one line more */
    } else {
        rows = 0;
    }
    return key > 0 && code != 'Q' && code != KEY_ESC;
}

/* Prints a file. Returns 0 when the user stopped it. */
static int show(FILE *f)
{
    int c;
    while ((c = getc(f)) != EOF) {
        shown++;
        if (c == '\t') {
            int blanks = 8 - col % 8;
            while (blanks-- > 0) {
                putchar(' ');
                col++;
            }
        } else if (c == '\n') {
            putchar('\n');
            col = 0;
            rows++;
        } else if (c != '\r') {
            putchar(c);
            col++;
        }
        if (col >= cols) {
            col = 0;
            rows++;                        /* the screen went on to the next row by itself */
        }
        if (rows >= page && !next_page()) {
            return 0;
        }
    }
    return 1;
}

int main(int argc, char **argv)
{
    int to_screen = isatty(1);
    struct coninfo size;
    int going = 1;
    if (help_wanted(argc, argv, "MORE")) {
        return 0;
    }
    dos_consize(&size);
    cols = size.cols;
    page = size.rows > 1 ? size.rows - 1 : 1;
    if (!to_screen) {
        rows = INT_MIN;                 /* nobody is watching: never stop */
    }
    stdout->bylines = 0;                   /* fflush in next_page is enough, and much faster */
    if (argc < 2) {
        show(stdin);
        return 0;
    }
    for (int i = 1; i < argc && going; i++) {
        struct dirent entry;
        FILE *f = fopen(argv[i], "r");
        if (f == NULL) {
            perror(argv[i]);
            return 1;
        }
        total = dos_stat(argv[i], &entry) >= 0 ? entry.size : 0;
        shown = 0;
        going = show(f);
        fclose(f);
    }
    return 0;
}
