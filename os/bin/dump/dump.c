/* DUMP - shows the trytes of a file.   DUMP name [start [count]] [/D] [/T] [/Z]
                                         or [/X /I16 /U16 /I32 /F32 /F64] [/BE] for bytes, see bytes.c
   Without a switch every row is shown three times: decimal, trits and base 27. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>
#include <binary.h>
#include "dump.h"

#define ROW 6

static void print_letters(char *row, int count)
{
    putchar(' ');
    for (int i = 0; i < count; i++) {
        putchar(isprint(row[i]) && row[i] < 256 ? row[i] : '\u{B7}');
    }
    putchar('\n');
}

/* One row in one notation. The letters stand beside the first line only. */
static void print_row(char *row, int count, const char *format, int width, int letters)
{
    for (int i = 0; i < count; i++) {
        printf(format, row[i]);
    }
    if (letters) {
        printf("%*s", (ROW - count) * width, "");
        print_letters(row, count);
    } else {
        putchar('\n');
    }
}

int main(int argc, char **argv)
{
    char *name = NULL;
    int numbers[2];
    int given = 0;
    int decimal = 0;
    int trits = 0;
    int base27 = 0;
    int start;
    int left;
    int count;
    char row[ROW];
    struct dirent entry;
    const struct view *view = NULL;
    int how = 0;
    FILE *f;
    if (help_wanted(argc, argv, "DUMP")) {
        return 0;
    }
    numbers[0] = 0;
    numbers[1] = 193710244;
    for (int i = 1; i < argc; i++) {
        if (stricmp(argv[i], "/D") == 0) {
            decimal = 1;
        } else if (stricmp(argv[i], "/T") == 0) {
            trits = 1;
        } else if (stricmp(argv[i], "/Z") == 0) {
            base27 = 1;
        } else if (view_named(argv[i])) {
            if (view) {
                fprintf(stderr, "DUMP shows bytes in one way at a time, not %s and %s\n", view->name, argv[i]);
                return 1;
            }
            view = view_named(argv[i]);
        } else if (stricmp(argv[i], "/BE") == 0) {
            how = BIN_BIG;
        } else if (argv[i][0] == '/' && argv[i][1] && argv[i][2] == 0) {
            fprintf(stderr, "DUMP does not know the switch /%c. Try HELP DUMP\n", toupper(argv[i][1]));
            return 1;
        } else if (name == NULL) {
            name = argv[i];
        } else if (given < 2) {
            char *end;
            numbers[given++] = strtol(argv[i], &end, 0);
            if (*end) {
                fprintf(stderr, "%s is not a number. Try HELP DUMP\n", argv[i]);
                return 1;
            }
        }
    }
    if (name == NULL) {
        fprintf(stderr, "DUMP needs the name of a file. Try HELP DUMP\n");
        return 1;
    }
    if (view) {
        if (decimal + trits + base27) {
            fprintf(stderr, "DUMP shows trytes or bytes, so /D, /T and /Z do not go with %s\n", view->name);
            return 1;
        }
        return show_bytes(name, view, how, numbers[0], numbers[1]);
    }
    if (how) {
        fprintf(stderr, "/BE goes with /I16, /U16, /I32, /F32 or /F64. Try HELP DUMP\n");
        return 1;
    }
    if (decimal + trits + base27 == 0) {
        decimal = trits = base27 = 1;
    }
    f = fopen(name, "r");
    if (f == NULL) {
        perror(name);
        return 1;
    }
    start = numbers[0];
    left = numbers[1];
    if (dos_stat(name, &entry) >= 0 && (start < 0 || start > 0 && start >= entry.size)) {
        fprintf(stderr, "%s has %d trytes, numbered from 0\n", name, entry.size);
        fclose(f);
        return 1;
    }
    fseek(f, start, SEEK_SET);
    while (left > 0 && (count = fread(row, 1, left < ROW ? left : ROW, f)) > 0) {
        int first = 1;
        printf("%8d ", start);
        if (decimal) {
            print_row(row, count, " %9d", 10, 1);
            first = 0;
        }
        if (trits) {
            if (!first) {
                printf("%9s", "");
            }
            print_row(row, count, " %09t", 10, first);
            first = 0;
        }
        if (base27) {
            if (!first) {
                printf("%9s", "");
            }
            print_row(row, count, "       %03z", 10, first);
        }
        start += count;
        left -= count;
    }
    fclose(f);
    return 0;
}
