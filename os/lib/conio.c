/* conio.c - full-screen text. Every cell of the text page is one word: character + 19683 * attribute. */
#include <conio.h>
#include <dos.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>

#define STRIDE 80                          /* cells from one row to the next, also in a narrow window */

struct coninfo con;

static int waiting_key;                    /* a key con_keyready() has already taken from the system */
static struct mouse last_mouse;

int con_open(void)
{
    int result;
    fflush(stdout);
    result = dos_coninfo(&con);
    dos_mouse(&last_mouse);
    return result;
}

void con_close(void)
{
    dos_setcolor(ATTR(GREY, BLACK));
    dos_cursor(CURSOR_LINE);
    dos_clear();
}

int *con_cell(int col, int row)
{
    return (int *)con.page + row * STRIDE + col;
}

void con_put(int col, int row, int c, int attr)
{
    if (col >= 0 && col < con.cols && row >= 0 && row < con.rows) {
        *con_cell(col, row) = c + 19683 * attr;
    }
}

int con_text(int col, int row, const char *text, int attr)
{
    int *cell = con_cell(col, row);
    int high = 19683 * attr;
    while (*text && col < con.cols) {
        *cell++ = *text++ + high;
        col++;
    }
    return col;
}

void con_field(int col, int row, int width, const char *text, int attr)
{
    int *cell = con_cell(col, row);
    int high = 19683 * attr;
    while (width-- > 0) {
        *cell++ = (*text ? *text++ : ' ') + high;
    }
}

int con_printf(int col, int row, int attr, const char *format, ...)
{
    char line[162];
    va_list args;
    va_start(args, format);
    vsnprintf(line, sizeof(line), format, args);
    va_end(args);
    return con_text(col, row, line, attr);
}

void con_fill(int col, int row, int width, int height, int c, int attr)
{
    int value = c + 19683 * attr;
    while (height-- > 0) {
        int *cell = con_cell(col, row++);
        int i;
        for (i = 0; i < width; i++) {
            *cell++ = value;
        }
    }
}

void con_paint(int col, int row, int width, int height, int attr)
{
    while (height-- > 0) {
        char *half = (char *)con_cell(col, row++) + 1;     /* the high tryte is the attribute */
        int i;
        for (i = 0; i < width; i++) {
            *half = attr;
            half += 2;
        }
    }
}

/* Corners and sides for each kind: top left, top, top right, side, bottom left, bottom right. */
static const char box_parts[5][7] = {
    "      ",
    "\u{250C}\u{2500}\u{2510}\u{2502}\u{2514}\u{2518}",
    "\u{2554}\u{2550}\u{2557}\u{2551}\u{255A}\u{255D}",
    "\u{256D}\u{2500}\u{256E}\u{2502}\u{2570}\u{256F}",
    "\u{250F}\u{2501}\u{2513}\u{2503}\u{2517}\u{251B}"
};

void con_box(int col, int row, int width, int height, int kind, int attr)
{
    const char *part = box_parts[kind];
    int right = col + width - 1;
    int bottom = row + height - 1;
    int i;
    con_fill(col, row, width, 1, part[1], attr);
    con_fill(col, bottom, width, 1, part[1], attr);
    for (i = row + 1; i < bottom; i++) {
        con_put(col, i, part[3], attr);
        con_put(right, i, part[3], attr);
    }
    con_put(col, row, part[0], attr);
    con_put(right, row, part[2], attr);
    con_put(col, bottom, part[4], attr);
    con_put(right, bottom, part[5], attr);
}

void con_scroll(int col, int row, int width, int height, int lines)
{
    int step = lines > 0 ? 1 : -1;
    int from = lines > 0 ? row : row + height - 1;
    int moved = height - abs(lines);
    while (moved-- > 0) {
        memcpy(con_cell(col, from), con_cell(col, from + lines), width * 2);
        from += step;
    }
}

struct window *con_window(int col, int row, int width, int height, int kind, int attr, const char *title)
{
    struct window *w = malloc(sizeof(struct window));
    int i;
    if (w == NULL) {
        return NULL;
    }
    w->col = col;
    w->row = row;
    w->width = width;
    w->height = height;
    w->attr = attr;
    w->behind = malloc(width * height * 2);
    for (i = 0; w->behind && i < height; i++) {
        memcpy(w->behind + i * width, con_cell(col, row + i), width * 2);
    }
    con_fill(col, row, width, height, ' ', attr);
    if (kind != BOX_NONE) {
        con_box(col, row, width, height, kind, attr);
    }
    if (title && *title) {
        con_printf(col + 2, row, attr, " %.*s ", width - 6, title);
    }
    return w;
}

void con_endwindow(struct window *w)
{
    int i;
    if (w == NULL) {
        return;
    }
    for (i = 0; w->behind && i < w->height; i++) {
        memcpy(con_cell(w->col, w->row + i), w->behind + i * w->width, w->width * 2);
    }
    free(w->behind);
    free(w);
}

void con_cursor(int col, int row, int shape)
{
    dos_gotoxy(col, row);
    dos_cursor(shape);
}

int con_key(void)
{
    int key = waiting_key;
    if (key) {
        waiting_key = 0;
        return key;
    }
    fflush(stdout);
    return dos_readkey(1);
}

int con_getch(void)
{
    int key = con_key();
    return KEY_CHAR(key);
}

int con_keyready(void)
{
    if (waiting_key == 0) {
        waiting_key = dos_readkey(0);
        if (waiting_key < 0) {
            waiting_key = 0;               /* an error, not a key */
        }
    }
    return waiting_key != 0;
}

int con_mouse(struct mouse *m)
{
    int changed;
    dos_mouse(m);
    changed = m->wheel != 0 || memcmp(m, &last_mouse, sizeof(struct mouse)) != 0;
    last_mouse = *m;
    last_mouse.wheel = 0;
    return changed;
}

int con_ask(int col, int row, int width, char *text, int size, int attr)
{
    int length = strlen(text);
    int at = length;
    int first = 0;                         /* first visible character, for text wider than the field */
    for (;;) {
        int key;
        int c;
        if (at < first) {
            first = at;
        }
        if (at >= first + width) {
            first = at - width + 1;
        }
        con_field(col, row, width, text + first, attr);
        con_cursor(col + at - first, row, CURSOR_LINE);
        key = con_key();
        c = KEY_CHAR(key);
        switch (KEY_CODE(key)) {
        case KEY_ENTER: return 1;
        case KEY_ESC:   return 0;
        case KEY_HOME:  at = 0; break;
        case KEY_END:   at = length; break;
        case KEY_LEFT:  if (at > 0) { at--; } break;
        case KEY_RIGHT: if (at < length) { at++; } break;
        case KEY_BACKSPACE:
            if (at > 0) {
                at--;
                memmove(text + at, text + at + 1, length - at);
                length--;
            }
            break;
        case KEY_DEL:
            if (at < length) {
                memmove(text + at, text + at + 1, length - at);
                length--;
            }
            break;
        default:
            if (isprint(c) && length < size - 1) {
                memmove(text + at + 1, text + at, length - at + 1);
                text[at++] = c;
                length++;
            }
        }
    }
}
