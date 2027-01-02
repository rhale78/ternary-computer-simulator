/* DEBUG - looks at memory and programs.   DEBUG [program]

   With a program, its image is loaded and relocated exactly as the kernel does it, but not started. So its
   code can be read, and even changed, in peace. DEBUG is a trusted program: it can also look into other programs
   and into the kernel, and E can damage them. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include <dos.h>
#include <expr.h>
#include "disasm.h"

#define ROW 9

static int here;                           /* where D and U go on */
static int base;                           /* start of the loaded program, 0 when there is none */
static int entry;
static int size;

/* Names that may be used in addresses. */
static int look_up(const char *name, int *value)
{
    if (stricmp(name, "BASE") == 0) {
        *value = base;
    } else if (stricmp(name, "ENTRY") == 0) {
        *value = entry;
    } else if (stricmp(name, "HERE") == 0) {
        *value = here;
    } else {
        return 0;
    }
    return 1;
}

/* Reads one number or expression without spaces around operators mattering. Returns 0 when there is none. */
static int take(const char **p, int *value)
{
    char *error = NULL;
    int result;
    while (isspace(**p) || **p == ',') {
        ++*p;
    }
    if (**p == 0) {
        return 0;
    }
    result = expression(p, &error, look_up);
    if (error) {
        printf("  %s\n", error);
        *p += strlen(*p);
        return 0;
    }
    *value = result;
    return 1;
}

static void dump(const char *p)
{
    int count = 9 * ROW;
    if (take(&p, &here)) {
        take(&p, &count);
    }
    while (count > 0) {
        int now = count < ROW ? count : ROW;
        printf("%9d ", here);
        for (int i = 0; i < ROW; i++) {
            if (i < now) {
                printf(" %5d", ((char *)here)[i]);
            } else {
                printf("      ");
            }
        }
        printf("  ");
        for (int i = 0; i < now; i++) {
            int c = ((char *)here)[i];
            putchar(isprint(c) && c < 256 ? c : '\u{B7}');
        }
        putchar('\n');
        here += now;
        count -= now;
    }
}

static void unassemble(const char *p)
{
    int lines = 16;
    char text[54];
    if (take(&p, &here)) {
        take(&p, &lines);
    }
    while (lines-- > 0) {
        int length = disassemble(here, text);
        printf("%9d ", here);
        for (int i = 0; i < 3; i++) {
            if (i < length) {
                printf(" %03z", ((char *)here)[i]);
            } else {
                printf("    ");
            }
        }
        printf("   %s\n", text);
        here += length;
    }
}

/* E address value ... or "text" */
static void enter(const char *p)
{
    int address;
    int value;
    if (!take(&p, &address)) {
        printf("  E needs an address and values\n");
        return;
    }
    for (;;) {
        while (isspace(*p) || *p == ',') {
            p++;
        }
        if (*p == '"') {
            for (p++; *p && *p != '"'; p++) {
                *(char *)address++ = *p;
            }
            if (*p) {
                p++;
            }
        } else if (take(&p, &value)) {
            *(char *)address++ = value;
        } else {
            break;
        }
    }
    here = address;
}

static void fill(const char *p)
{
    int address;
    int count;
    int value;
    if (take(&p, &address) && take(&p, &count) && take(&p, &value) && count > 0) {
        memset((void *)address, value, count);
    } else {
        printf("  F needs an address, a count and a value\n");
    }
}

/* S address count value ... : finds a row of trytes */
static void search(const char *p)
{
    int address;
    int count;
    int value;
    int length = 0;
    char wanted[27];
    if (!take(&p, &address) || !take(&p, &count)) {
        printf("  S needs an address, a count and values\n");
        return;
    }
    while (isspace(*p)) {
        p++;
    }
    if (*p == '"') {
        for (p++; *p && *p != '"' && length < 27; p++) {
            wanted[length++] = *p;
        }
    } else {
        while (length < 27 && take(&p, &value)) {
            wanted[length++] = value;
        }
    }
    for (int i = 0; length && i <= count - length; i++) {
        if (*(char *)(address + i) == wanted[0] && memcmp((void *)(address + i), wanted, length) == 0) {
            printf("%9d\n", address + i);
        }
    }
}

/* What the loader of the kernel does: read the image, clear the variables, add the address to every
   word in the relocation table. */
static void load(const char *name)
{
    char path[PATH_MAX];
    int header[13];                        /* 27 trytes, of which we need the first 13 words */
    int relocations;
    int bss;
    int offset;
    char *image;
    FILE *f;
    while (isspace(*name)) {
        name++;
    }
    if (!path_program(name, path)) {
        printf("  File not found: %s\n", name);
        return;
    }
    f = fopen(path, "r");
    if (f == NULL || fread(header, 1, 26, f) != 26 || header[0] != 'T' + 19683 * 'X' || header[1] != 1) {
        printf("  %s is not a TernDOS program\n", path);
        if (f) {
            fclose(f);
        }
        return;
    }
    entry = header[2];
    size = header[3];
    bss = header[4];
    relocations = header[6];
    image = calloc(size + bss + 1, 1);
    if (image == NULL) {
        printf("  Not enough memory\n");
        fclose(f);
        return;
    }
    getc(f);                               /* the last tryte of the header */
    fread(image, 1, size, f);
    while (relocations-- > 0 && fread(&offset, 1, 2, f) == 2) {
        *(int *)(image + offset) += (int)image;
    }
    fclose(f);
    if (base) {
        free((void *)base);
    }
    base = (int)image;
    entry += base;
    here = entry;
    printf("  %s: %d trytes at BASE = %d, starts at ENTRY = %d,\n", path, size, base, entry);
    printf("  code %d, variables %d, stack %d\n", header[7], bss, header[5]);
    if ((char)header[11]) {
        printf("  It uses shared libraries: calls that leave it show no right address here\n");
    }
}

static void help(void)
{
    puts("  D [address [count]]        dump memory");
    puts("  U [address [lines]]        unassemble");
    puts("  E address value ...        enter trytes; \"text\" works as well");
    puts("  F address count value      fill");
    puts("  S address count value ...  search");
    puts("  L program                  load a program without starting it");
    puts("  P                          list the running programs and their addresses");
    puts("  ? expression               calculate");
    puts("  Q                          quit");
    puts("Numbers may be 42, 0t1T0, 0z01M or 0x1F. BASE, ENTRY and HERE are addresses.");
}

static void programs(void)
{
    struct procinfo p;
    for (int i = 0; dos_procinfo(i, &p) > 0; i++) {
        printf("  %4d %-16s %9d .. %d\n", p.pid, p.name, p.base, p.base + p.size - 1);
    }
}

static void calculate(const char *p)
{
    int value;
    if (take(&p, &value)) {
        printf("  %d   0t%t   0z%z\n", value, value, value);
    } else {
        help();
    }
}

int main(int argc, char **argv)
{
    static char line[162];
    asm(".equ __trusted, 1");              /* the whole memory is what it is for */
    if (help_wanted(argc, argv, "DEBUG")) {
        return 0;
    }
    here = (int)main;
    if (argc > 1) {
        load(argv[1]);
    }
    puts("DEBUG: ? shows the commands, Q ends.");
    for (;;) {
        char *p;
        printf("-");
        if (gets_s(line, sizeof(line)) == NULL) {
            break;
        }
        p = line + strspn(line, " ");
        switch (toupper(*p)) {
        case 0:   break;
        case 'D': dump(p + 1); break;
        case 'U': unassemble(p + 1); break;
        case 'E': enter(p + 1); break;
        case 'F': fill(p + 1); break;
        case 'S': search(p + 1); break;
        case 'L': load(p + 1); break;
        case 'P': programs(); break;
        case '?': calculate(p + 1); break;
        case 'Q': return 0;
        default:  printf("  %c is not a command, ? shows them\n", *p);
        }
    }
    return 0;
}
