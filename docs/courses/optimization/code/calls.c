/* calls.c - the way costs more than the work: reading a file, and a chip that is slower than the program.   tern cc calls.c */
#include <binary.h>
#include <dos.h>
#include "measure.h"

#define SIZE 3000

static char buffer[SIZE];
static int lines;

static void one_by_one(int file)
{
    char c;
    lines = 0;
    while (dos_read(file, &c, 1) == 1) {
        lines += c == '\n';
    }
}

static void with_getc(FILE *f)
{
    int c;
    lines = 0;
    while ((c = getc(f)) != EOF) {
        lines += c == '\n';
    }
}

static void in_one_piece(int file)
{
    int n = dos_read(file, buffer, SIZE);
    lines = 0;
    for (const char *p = buffer; p < buffer + n; p++) {
        lines += *p == '\n';
    }
}

int main(void)
{
    static const char name[] = "CALLS.TMP";
    int number[2] = { 51234, 1234 };
    int places[2] = { 7, 0 };
    int r[2];
    int file;
    FILE *f = fopen(name, "w");
    for (int i = 0; i < SIZE; i++) {
        putc(i % 30 == 29 ? '\n' : 'a' + i % 26, f);
    }
    fclose(f);
    printf("Counting lines in %d characters         cycles   each one\n", SIZE);
    file = dos_open(name, O_READ);
    MEASURE(dos_seek(file, 0, SEEK_SET); one_by_one(file));
    report("a system call for each character", SIZE);
    dos_close(file);
    f = fopen(name, "r");
    MEASURE(rewind(f); with_getc(f));
    report("getc, which has a buffer", SIZE);
    fclose(f);
    file = dos_open(name, O_READ);
    MEASURE(dos_seek(file, 0, SEEK_SET); in_one_piece(file));
    report("one call, and a loop over the buffer", SIZE);
    dos_close(file);
    printf("%d lines\n\nOne calculation with 32 bits              cycles   each one\n", lines);
    MEASURE(u32_rol(r, number, 7));
    report("turn by 7 bits, program", 1);
    MEASURE(u32_order(r, number, places, U32_ROTATE, NULL));
    report("turn by 7 bits, chip", 1);
    MEASURE(u32_add(r, number, places));
    report("add, program", 1);
    MEASURE(u32_order(r, number, places, U32_ADD, NULL));
    report("add, chip", 1);
    MEASURE(u32_mul(r, number, number));
    report("multiply, chip", 1);
    remove(name);
    return 0;
}
