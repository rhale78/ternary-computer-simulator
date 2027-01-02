/* screen.c - text and keys for the ROM and for programs that run without a system. */
#include "rom.h"

int cursor(int shape)
{
    VARS->shape = shape;
    __out(PORT_SHAPE, shape);
    __out(PORT_CURSOR, VARS->row * COLS + VARS->col);
    return 0;
}

int go(int col, int row)
{
    VARS->col = col < 0 ? 0 : col >= COLS ? COLS - 1 : col;
    VARS->row = row < 0 ? 0 : row >= ROWS ? ROWS - 1 : row;
    return cursor(VARS->shape);
}

static void fill(int from, int to)
{
    int empty = ' ' + 19683 * VARS->attr;
    for (int *p = SCREEN + from; p < SCREEN + to; p++) *p = empty;
}

int blank_rows(int from, int to)
{
    VARS->attr = PLAIN;
    fill(from * COLS, (to + 1) * COLS);
    return 0;
}

int clear(int attr)
{
    VARS->attr = attr ? attr : VARS->attr;
    fill(0, ROWS * COLS);
    return go(0, 0);
}

static void new_line(void)
{
    VARS->col = 0;
    if (++VARS->row < ROWS) return;
    VARS->row = ROWS - 1;
    for (int *p = SCREEN; p < SCREEN + (ROWS - 1) * COLS; p++) *p = p[COLS];
    fill((ROWS - 1) * COLS, ROWS * COLS);
}

static void put_one(int c)
{
    if (c == '\n') new_line();
    else if (c == '\r') VARS->col = 0;
    else if (c == '\b') VARS->col -= VARS->col > 0;
    else if (c == '\t') {
        do put_one(' '); while (VARS->col % 8);
    }
    else {
        SCREEN[VARS->row * COLS + VARS->col] = (c @ 9841) + 19683 * VARS->attr;
        if (++VARS->col == COLS) new_line();
    }
}

int put(int c)
{
    put_one(c);
    return cursor(VARS->shape);
}

int text(char *s)
{
    while (*s) put_one(*s++);
    return cursor(VARS->shape);
}

int text_in(char *s, int attr)
{
    int kept = VARS->attr;
    VARS->attr = attr;
    text(s);
    VARS->attr = kept;
    return 0;
}

int padded(int n, int width)
{
    char digits[12];
    int i = 11;
    int negative = n < 0;
    digits[11] = 0;
    n = negative ? -n : n;
    do {
        digits[--i] = '0' + n % 10;
        n /= 10;
    } while (n);
    if (negative) digits[--i] = '-';
    for (int k = 11 - i; k < width; k++) put_one(' ');
    return text(&digits[i]);
}

int number(int n) { return padded(n, 0); }

/* --- keys --- */

int poll(void)
{
    while (__in(PORT_KEYSTATUS) > 0) {
        int event = __in(PORT_KEYDATA);
        int code = KEY_CODE(event);
        int released = KEY_HIGH(event) > 6561 / 2;
        if (code >= 0) VARS->down[code] = !released;
        if (released || code == 16 || code == 17 || code == 18 || code == 20) continue;
        if (VARS->key_count < KEYQ) VARS->keys[(VARS->key_head + VARS->key_count++) % KEYQ] = event;
    }
    return VARS->key_count;
}

int key(int wait)
{
    int event;
    while (poll() == 0) {
        if (!wait) return 0;
    }
    event = VARS->keys[VARS->key_head];
    VARS->key_head = (VARS->key_head + 1) % KEYQ;
    VARS->key_count--;
    return event;
}

int read_line(char *to, int size)
{
    int length = 0;
    int shape = VARS->shape;
    cursor(0);
    for (;;) {
        int event = key(1);
        int c = KEY_CHAR(event);
        int code = KEY_CODE(event);
        if (code == KEY_ENTER || code == KEY_ESC) {
            to[length] = 0;
            cursor(shape);
            return code == KEY_ESC ? -1 : length;
        }
        if (code == KEY_BACKSPACE && length) {
            length--;
            if (VARS->col) text("\b \b");
            else {                          /* the line began further up */
                go(COLS - 1, VARS->row - 1);
                put(' ');
                go(COLS - 1, VARS->row - 1);
            }
        }
        else if (c >= ' ' && length < size - 1) {
            to[length++] = c;
            put(c);
        }
    }
}

/* --- other small things --- */

int wait_ms(int ms)
{
    int per_ms = __in(PORT_CLOCK);
    for (; ms > 0; ms--) {
        int start = rom_cycles();
        while (rom_cycles() - start < per_ms) {
        }
    }
    return 0;
}

static int large(int c) { return c >= 'a' && c <= 'z' ? c - 32 : c; }

int same(char *a, char *b)
{
    while (*a && large(*a) == large(*b)) {
        a++;
        b++;
    }
    return *a == 0 && *b == 0;
}

int copy_name(char *to, char *from, int size)
{
    int i = 0;
    while (i < size - 1 && from[i]) {
        to[i] = from[i];
        i++;
    }
    to[i] = 0;
    return i;
}
