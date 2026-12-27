/* MEM - shows how the memory is used: totals, a map, and who has what. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>

#define MAP_WIDTH 81
#define FIRST 365                          /* programs live from here to the end of the RAM */

static char map[MAP_WIDTH];                /* of the RAM */
static char upper_map[MAP_WIDTH];

static void bar(const char *label, int part, int whole)
{
    int cells = part / (whole / 27 + 1) + (part > 0);
    printf("  %-22s %9d  ", label, part);
    for (int i = 0; i < 27; i++) {
        putchar(i < cells ? '\u{2588}' : '\u{2591}');
    }
    putchar('\n');
}

static void mark(char *line, const struct procinfo *p, int first, int size)
{
    int cell = size / (MAP_WIDTH - 1) + 1;
    for (int at = p->base; at < p->base + p->size; at += cell) {
        int column = (at - first) / cell;
        if (column >= 0 && column < MAP_WIDTH - 1) {
            line[column] = '0' + p->pid % 10;
        }
    }
}

static void show_programs(const struct meminfo *m)
{
    struct procinfo p;
    printf("\n  Pid  Name              Address      Size\n");
    for (int i = 0; dos_procinfo(i, &p) > 0; i++) {
        if (p.base <= 0 || p.state == PROC_ENDED) {
            continue;                      /* part of the kernel, or gone */
        }
        printf("%5d  %-16s %8d  %8d\n", p.pid, p.name, p.base, p.size);
        if (p.base >= UPPER_RAM) {
            mark(upper_map, &p, UPPER_RAM, m->upper);
        } else {
            mark(map, &p, FIRST, m->total - m->upper);
        }
    }
}

int main(int argc, char **argv)
{
    struct meminfo m;
    if (help_wanted(argc, argv, "MEM")) {
        return 0;
    }
    dos_meminfo(&m);
    printf("Memory for programs, in trytes\n");
    bar("all of it", m.total, m.total);
    bar("in use", m.total - m.free, m.total);
    bar("free", m.free, m.total);
    if (m.upper) {
        bar("free in the RAM", m.free - m.upper_free, m.total);
        bar("free in the upper RAM", m.upper_free, m.total);
    }
    bar("largest free block", m.largest, m.total);
    printf("  %-22s %9d\n", "the kernel uses", m.kernel);
    memset(map, '\u{B7}', MAP_WIDTH - 1);
    memset(upper_map, '\u{B7}', MAP_WIDTH - 1);
    show_programs(&m);
    printf("\nMap of the memory: digits are the last digit of the pid, dots are free or data\n%.79s\n", map);
    if (m.upper) {
        printf("The upper RAM, where programs are slower\n%.79s\n", upper_map);
    }
    return 0;
}
