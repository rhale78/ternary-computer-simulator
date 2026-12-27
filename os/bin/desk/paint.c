/* paint.c - puts the picture together.

   The screen is a pile of layers: the scenery at the bottom, then the windows, then menus and dialogs. Nothing is
   painted twice. For a piece of a row, paint_span() goes down through the pile from the top; the first layer that
   covers a part of the piece paints it, and only the rest goes on to the layers below. So a window that lies
   behind others can bring its text up to date without touching them.

   A window throws a shadow to the right and below: there the layers under it are painted without their colours. */
#include "desk.h"

#define MOST_POPUPS 3

int scenery[ROWS * COLS];
int popups;
int changed_cells;

static struct popup popup[MOST_POPUPS];
static int *screen;                    /* our own text page */
static int damage_from[ROWS];          /* columns of each row that must be painted */
static int damage_to[ROWS];
static int cursor_shape = 2;           /* what the video chip shows now; 2: not known */
static int cursor_cell;

/* --- the desktop --- */

/* Pascal's triangle, counted modulo 3: the sum of the two numbers above, without the carry, is what one XOR gate
   for trits works out. Its zeros make the pattern of triangles in triangles. */
void scenery_start(void)
{
    static trit line[COLS + 2];
    screen = (int *)con.page;
    for (int row = 0; row < ROWS; row++) {
        damage_to[row] = 0;
        damage_from[row] = COLS;
    }
    line[COLS / 2] = 1;
    for (int row = 1; row < ROWS; row++) {
        int *cell = scenery + row * COLS;
        trit before = 0;
        for (int col = 0; col < COLS; col++) {
            trit here = line[col];
            /* Every second cell is empty in the triangle, so two neighbours never meet. */
            *cell++ = (here ? '\u{B7}' : ' ') + 19683 * (here == 1 ? A_DESKTOP_ON : A_DESKTOP);
            line[col] = before ^ line[col + 1];
            before = here;
        }
    }
}

/* --- damage --- */

void damage(int left, int top, int right, int bottom)
{
    if (left < 0) {
        left = 0;
    }
    if (right > COLS) {
        right = COLS;
    }
    if (top < 0) {
        top = 0;
    }
    if (bottom > ROWS) {
        bottom = ROWS;
    }
    for (int row = top; row < bottom; row++) {
        if (left < damage_from[row]) {
            damage_from[row] = left;
        }
        if (right > damage_to[row]) {
            damage_to[row] = right;
        }
    }
}

void damage_window(struct win *w)
{
    damage(w->left, w->top, w->right + 2, w->bottom + 1);
}

/* --- layers --- */

/* dark is 0, or the attribute that a shadow gives to what lies under it. */
static void copy(int row, int from, int to, int *cells, int dark)
{
    int *target = screen + row * COLS + from;
    if (dark) {
        blit_dark(target, cells, to - from, dark);
    } else {
        changed_cells += blit(target, cells, to - from);
    }
}

/* A piece of one row of a window: text, title, or border. */
static void paint_window(struct win *w, int row, int from, int to, int dark)
{
    int *line;
    if (row < w->row) {
        copy(row, from, to, w->head + from - w->left, dark);
        return;
    }
    if (row >= w->row + w->rows) {
        copy(row, from, to, w->foot + from - w->left, dark);
        return;
    }
    line = w->page + (row - w->row) * COLS - w->col;
    if (from < w->col) {
        copy(row, from, from + 1, &w->side, dark);
        from++;
    }
    if (to > w->col + w->cols) {
        to--;
        copy(row, to, to + 1, &w->side, dark);
    }
    if (from < to) {
        copy(row, from, to, line + from, dark);
    }
}

/* Paints the columns from .. to of one row as far as they belong to layer `layer` or to one below it. */
static void paint_span(int layer, int row, int from, int to, int dark)
{
    while (from < to) {
        int left;
        int top;
        int right;
        int bottom;
        int shadow;                    /* its columns */
        int shadow_end;
        struct win *w = NULL;
        struct popup *p = NULL;
        if (layer < 0) {
            /* No shadow on the list of keys: it must stay easy to read. */
            copy(row, from, to, scenery + row * COLS + from, row < ROWS - 1 ? dark : 0);
            return;
        }
        if (layer < shown) {
            w = order[layer];
            left = w->left;
            top = w->top;
            right = w->right;
            bottom = w->bottom;
        } else {
            p = &popup[layer - shown];
            left = p->left;
            top = p->top;
            right = p->right;
            bottom = p->bottom;
        }
        layer--;
        if (row == 0 && w && w != active()) {
            continue;                  /* only the window in front may cover the bar */
        }
        if (row < top || row > bottom || to <= left || from >= right + 2) {
            continue;
        }
        shadow = right;
        shadow_end = row > top ? right + 2 : right;
        if (row == bottom) {
            shadow = left + 2;
        } else {
            int a = from > left ? from : left;
            int b = to < right ? to : right;
            if (a < b) {
                if (from < a) {
                    paint_span(layer, row, from, a, dark);
                }
                if (w) {
                    paint_window(w, row, a, b, dark);
                } else {
                    copy(row, a, b, p->page + row * COLS + a, dark);
                }
                from = b;
            }
        }
        if (from < shadow_end && to > shadow) {
            int a = from > shadow ? from : shadow;
            int b = to < shadow_end ? to : shadow_end;
            if (from < a) {
                paint_span(layer, row, from, a, dark);
            }
            paint_span(layer, row, a, b, A_SHADOW);
            from = b;
        }
    }
}

void paint(void)
{
    for (int row = 0; row < ROWS; row++) {
        if (damage_from[row] < damage_to[row]) {
            paint_span(shown + popups - 1, row, damage_from[row], damage_to[row], 0);
            damage_from[row] = COLS;
            damage_to[row] = 0;
        }
    }
}

int paint_text(struct win *w)
{
    int from = w->col < 0 ? 0 : w->col;
    int to = w->col + w->cols;
    int end = w->row + w->rows;
    if (to > COLS) {
        to = COLS;
    }
    if (end > ROWS) {
        end = ROWS;
    }
    changed_cells = 0;
    for (int row = w->row; row < end; row++) {
        paint_span(shown + popups - 1, row, from, to, 0);
    }
    return changed_cells;
}

/* --- the cursor --- */

/* The chip has one cursor. It belongs to the window with the keys, if its place is visible. */
void paint_cursor(void)
{
    struct win *w = active();
    int col;
    int row;
    int shape;
    if (popups) {
        return;                        /* the dialog has put it where it needs it */
    }
    shape = CURSOR_HIDDEN;
    col = 0;
    row = 0;
    if (w && !w->ended && w->cursor_col < w->cols && w->cursor_row < w->rows) {
        col = w->col + w->cursor_col;
        row = w->row + w->cursor_row;
        shape = col >= 0 && col < COLS && row < ROWS ? w->shape : CURSOR_HIDDEN;
    }
    if (shape != cursor_shape) {
        cursor_shape = shape;
        dos_cursor(shape);
    }
    if (shape != CURSOR_HIDDEN && row * COLS + col != cursor_cell) {
        cursor_cell = row * COLS + col;
        dos_gotoxy(col, row);
    }
}

/* Another program has moved the cursor, so nothing is known about it. */
void cursor_lost(void)
{
    cursor_shape = 2;
    cursor_cell = -1;
}

/* --- menus and dialogs --- */

struct popup *popup_open(int width, int height, int col, int row)
{
    /* Not from malloc(): the user must be able to close windows when a program has taken all the memory. */
    static int pages[MOST_POPUPS][ROWS * COLS];
    struct popup *p = &popup[popups];
    if (popups == MOST_POPUPS) {
        return NULL;
    }
    p->left = col;
    p->top = row;
    p->right = col + width;
    p->bottom = row + height;
    p->page = pages[popups++];
    con.page = (int)p->page;           /* the functions of conio.h draw into this page from now on */
    dos_cursor(CURSOR_HIDDEN);
    cursor_shape = 2;
    popup_changed();
    return p;
}

void popup_changed(void)
{
    struct popup *p = &popup[popups - 1];
    damage(p->left, p->top, p->right + 2, p->bottom + 1);
}

void popup_close(void)
{
    popup_changed();
    popups--;
    con.page = (int)(popups ? popup[popups - 1].page : screen);
    cursor_lost();
}
