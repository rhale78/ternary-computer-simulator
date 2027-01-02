/* monitor.c - looks into the memory, changes it and runs code, as the ROM of many home computers did it around 1980. */
#include "rom.h"

/* A number: 4711, -12 or 0t+0-. Moves *s behind it. 0 when there is none. */
static int take(char **s, int *to)
{
    char *p = *s;
    int n = 0;
    int negative = 0;
    while (*p == ' ') p++;
    if (p[0] == '0' && p[1] == 't') {
        for (p += 2; *p == '+' || *p == '-' || *p == '0' || *p == '1' || *p == 'T'; p++) {
            n = 3 * n + (*p == '+' || *p == '1') - (*p == '-' || *p == 'T');
        }
    }
    else {
        if (*p == '-') {
            negative = 1;
            p++;
        }
        if (*p < '0' || *p > '9') return 0;
        while (*p >= '0' && *p <= '9') n = 10 * n + *p++ - '0';
    }
    if (*p && *p != ' ') return 0;
    *to = negative ? -n : n;
    *s = p;
    return 1;
}

static void at(int address)
{
    padded(address, 10);
    text("  ");
}

static void dump(int from, int count, int trits)
{
    int row = trits ? 3 : 9;
    for (int i = 0; i < count; i += row) {
        at(from + i);
        for (int k = 0; k < row && i + k < count; k++) {
            int v = *(char *)(from + i + k);
            if (!trits) {
                padded(v, 6);
                continue;
            }
            for (int t = 8; t >= 0; t--) put("-0+"[__trit(v, t) + 1]);
            put(' ');
        }
        for (int k = 0; k < row && i + k < count && !trits; k++) {
            int v = *(char *)(from + i + k);
            if (k == 0) {
                while (VARS->col < 68) put(' ');
            }
            put(v > ' ' && v < 127 ? v : '.');
        }
        put('\n');
        if (i >= 20 * row && key(0)) return;            /* in a short one a key is the next order, typed ahead */
    }
}

static void registers(void)
{
    static char *const names[] = { "A", "B", "C", "D", "E", "X", "Y", "FP", "SP" };
    for (int i = 0; i < 9; i++) {
        text(names[i]);
        text(" = ");
        number(VARS->registers[i]);
        text(i == 4 ? "\n" : "   ");
    }
    put('\n');
}

static void help(void)
{
    text("  d address [count]      shows trytes as numbers and letters\n"
         "  t address [count]      shows them as trits\n"
         "  w address n n n ...    writes trytes there\n"
         "  r                      the registers of the program that was stopped\n"
         "  g address              runs the code there until its RET, and shows A\n"
         "  s sector address       reads a sector of the disk to this address\n"
         "  q                      the start menu\n"
         "  A number is written 72, -5 or 0t+0-. A key stops a long list.\n");
}

int rom_monitor(void)
{
    char typed[COLS];
    int next = 0;
    if (VARS->cause) registers();
    else {
        clear(PLAIN);
        text_in("Monitor of the TERN-1. ? shows all orders.\n", TITLE);
    }
    VARS->cause = 0;
    for (;;) {
        char *p = typed + 1;
        int n = 0;
        int m = 0;
        int good = 1;
        int order;
        VARS->attr = PLAIN;
        text_in("*", BRIGHT);
        if (read_line(typed, COLS - 3) < 0) typed[0] = 'q', typed[1] = 0;
        put('\n');
        order = typed[0] >= 'A' && typed[0] <= 'Z' ? typed[0] + 32 : typed[0];
        if (order && typed[1] && typed[1] != ' ') order = -1;
        switch (order) {
        case 0: break;
        case '?': help(); break;
        case 'q': return 0;
        case 'r': registers(); break;
        case 'd':
        case 't':
            if (!take(&p, &n)) n = next;
            if (!take(&p, &m)) m = order == 'd' ? 72 : 24;
            dump(n, m, order == 't');
            next = n + m;
            break;
        case 'w':
            good = take(&p, &n);
            for (; good && take(&p, &m); n++) *(char *)n = m;
            break;
        case 'g':
            good = take(&p, &n);
            if (good) {
                rom_flush();
                n = rom_call(n);
                text("A = ");
                number(n);
                put('\n');
            }
            break;
        case 's':
            good = take(&p, &n) && take(&p, &m);
            if (good && disk(READ, n, m, 1) < 0) text("The disk cannot give this sector.\n");
            break;
        default: good = 0;
        }
        while (*p == ' ') p++;
        if (!good || order && order != '?' && order != 'r' && *p) text_in("That was not understood. ? shows all orders.\n", ALARM);
    }
}
