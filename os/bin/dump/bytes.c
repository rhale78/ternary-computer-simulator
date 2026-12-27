/* bytes.c - DUMP for files of bytes: /X hexadecimal, /I16 /U16 /I32 /F32 /F64 numbers, /BE the highest byte first. */
#include <stdio.h>
#include <string.h>
#include <binary.h>
#include <wide.h>
#include <dos.h>
#include "dump.h"

#define ROOM 720                       /* a whole number of rows of every sort */

static const struct view views[] = {
    { "/X",   1, 0,          16, 3 },
    { "/I16", 2, BIN_SIGNED, 8,  8 },
    { "/U16", 2, 0,          8,  8 },
    { "/I32", 4, BIN_SIGNED, 4,  13 },
    { "/F32", 4, 0,          4,  17 },
    { "/F64", 8, 0,          2,  26 },
};

const struct view *view_named(const char *name)
{
    for (int i = 0; i < 6; i++) {
        if (stricmp(name, views[i].name) == 0) {
            return &views[i];
        }
    }
    return NULL;
}

/* The digits of a and the place of the point, as short as it goes. most: digits that mean something. */
static void write_number(char *to, char *digits, int exponent, int most)
{
    int length;
    if (*digits == '-') {
        *to++ = *digits++;
    }
    length = strlen(digits);
    if (length > most) {
        int i = most;
        int up = digits[most] >= '5';
        exponent += length - most;
        while (up && i > 0) {
            up = digits[--i] == '9';
            digits[i] = up ? '0' : digits[i] + 1;
        }
        length = most;
        if (up) {                      /* 999 has become 1000 */
            digits[0] = '1';
            exponent++;                /* and the zeros behind it are cut now, so one more or less does not matter */
        }
    }
    while (length > 1 && digits[length - 1] == '0') {
        length--;
        exponent++;
    }
    digits[length] = 0;
    if (exponent >= 0 && length + exponent <= most) {
        to += sprintf(to, "%s", digits);
        while (exponent-- > 0) {
            *to++ = '0';
        }
        *to = 0;
    } else if (exponent < 0 && length + exponent > 0) {
        sprintf(to, "%.*s.%s", length + exponent, digits, digits + length + exponent);
    } else if (exponent < 0 && length + exponent > -5) {
        sprintf(to, "0.%.*s%s", -length - exponent, "0000", digits);
    } else {
        sprintf(to, "%c%s%se%+d", digits[0], length > 1 ? "." : "", digits + 1, exponent + length - 1);
    }
}

/* One number. Returns 0 when something is no byte. */
static int number(char *to, const char *bytes, const struct view *v, int how)
{
    char digits[30];
    int r[2];
    int exponent;
    int what;
    if (v->size == 1) {
        if (*bytes < 0 || *bytes > 255) {
            return 0;
        }
        sprintf(to, "%02x", *bytes);
        return 1;
    }
    if (v->name[1] != 'F') {
        if (!bin_read_wide(r, 2, bytes, v->size, v->how + how)) {
            return 0;
        }
        wide_text(to, r, 2);
        return 1;
    }
    what = bin_read_digits(r, 2, &exponent, bytes, v->size, how, 10);
    if (what < 0) {
        return 0;
    }
    if (what == REAL_NAN || what == REAL_INFINITE) {
        strcpy(to, what == REAL_NAN ? "nan" : bytes[how ? 0 : v->size - 1] > 127 ? "-inf" : "inf");
        return 1;
    }
    wide_text(digits, r, 2);
    write_number(to, digits, exponent, v->size == 4 ? 9 : 17);
    return 1;
}

static void show_row(const char *row, int count, const struct view *v, int how, int start, int *bad)
{
    char text[40];
    int size = v->size;
    printf("%8d ", start);
    for (int i = 0; i + size <= count; i += size) {
        if (!number(text, row + i, v, how)) {
            strcpy(text, "**");
            ++*bad;
        }
        printf("%*s", v->width, text);
    }
    if (size == 1) {
        printf("%*s", (v->many - count) * v->width + 2, "");
        for (int i = 0; i < count; i++) {
            putchar(row[i] > 32 && row[i] < 127 || row[i] > 160 && row[i] < 256 ? row[i] : '\u{B7}');
        }
    }
    putchar('\n');
}

int show_bytes(const char *name, const struct view *v, int how, int start, int left)
{
    static char buffer[ROOM];
    struct dirent entry;
    int file = dos_open(name, O_READ + O_BYTES);           /* on drive H the bytes as they are there */
    int row = v->size * v->many;
    int bad = 0;
    int held = 0;
    int size = 0;
    int count;
    if (file < 0) {
        fprintf(stderr, "%s: %s\n", name, strerror(file));
        return 1;
    }
    if (dos_form(file) > 0) {
        size = dos_seek(file, 193710244, SEEK_SET);        /* drive H goes to the end and says where that is */
    } else if (dos_stat(name, &entry) >= 0) {
        size = entry.size;
    }
    if (start < 0 || start > 0 && start >= size) {
        fprintf(stderr, "%s has %d bytes, numbered from 0\n", name, size);
        dos_close(file);
        return 1;
    }
    dos_seek(file, start, SEEK_SET);
    while (left > 0 && (count = dos_read(file, buffer + held, left < ROOM - held ? left : ROOM - held)) != 0) {
        int at = 0;
        if (count < 0) {
            fflush(stdout);
            fprintf(stderr, "%s: %s\n", name, strerror(count));
            dos_close(file);
            return 1;
        }
        left -= count;
        count += held;
        while (count - at >= row) {
            show_row(buffer + at, row, v, how, start, &bad);
            at += row;
            start += row;
        }
        held = count - at;
        memmove(buffer, buffer + at, held);
    }
    dos_close(file);
    if (held >= v->size) {
        show_row(buffer, held, v, how, start, &bad);
    }
    if (held % v->size) {
        printf("%d byte%s at the end %s not enough for a number\n", held % v->size, held % v->size == 1 ? "" : "s",
               held % v->size == 1 ? "is" : "are");
    }
    if (bad) {
        printf("** %d of them hold%s a tryte that is no byte. DUMP without %s shows it\n", bad, bad == 1 ? "s" : "", v->name);
    }
    return 0;
}
