/* mouse.c - clicks on titles, borders and the bar, and moving and sizing with the mouse or with the keys. */
#include "desk.h"

#define LEAST_COLS 16
#define LEAST_ROWS 3

/* The window under the pointer, or NULL. */
static struct win *window_at(int col, int row)
{
    for (int i = shown - 1; i >= 0; i--) {
        struct win *w = order[i];
        if (col >= w->left && col < w->right && row >= w->top && row < w->bottom) {
            return w;
        }
    }
    return NULL;
}

static int between(int least, int n, int most)
{
    return n < least ? least : n > most ? most : n;
}

/* A window may stick out of the screen, but some of its title always stays visible. */
static void move_to(struct win *w, int col, int row)
{
    window_place(w, between(10 - w->cols, col, COLS - 8), between(2, row, ROWS - 1), w->cols, w->rows);
}

static void size_to(struct win *w, int cols, int rows)
{
    char text[20];
    window_place(w, w->col, w->row, between(LEAST_COLS, cols, COLS), between(LEAST_ROWS, rows, ROWS));
    snprintf(text, sizeof(text), "%dx%d ", w->cols, w->rows);
    for (int i = 0; text[i] && 3 + i < w->cols - 7; i++) {     /* the size stands in the title meanwhile */
        w->head[3 + i] = text[i] + 19683 * A_ACTIVE;
    }
}

/* Follows the mouse until the button is up. */
static void drag(struct win *w, int sizing, struct event *from)
{
    int col = from->col - (sizing ? w->cols : w->col);
    int row = from->row - (sizing ? w->rows : w->row);
    int number = w->number;
    struct event e;
    do {
        next_event(&e);
        if (w->number != number) {
            return;                    /* it has closed itself meanwhile */
        }
        if (e.kind == E_DRAG && sizing) {
            size_to(w, e.col - col, e.row - row);
        } else if (e.kind == E_DRAG) {
            move_to(w, e.col - col, e.row - row);
        }
    } while (e.kind != E_UP && !leaving);
    window_place(w, w->col, w->row, w->cols, w->rows);
    window_settle(w);
}

/* The arrow keys move the window or its lower right corner. Esc takes everything back. */
void move_by_keys(struct win *w, int sizing)
{
    int old[4];
    int number = w->number;
    int done = 0;
    old[0] = w->col;
    old[1] = w->row;
    old[2] = w->cols;
    old[3] = w->rows;
    strcpy(hint, sizing ? " Size:  &Arrows change it, with &Ctrl faster   &Enter done   &Esc back"
                        : " Move:  &Arrows move it, with &Ctrl faster   &Enter done   &Esc back");
    hint_paint();
    dos_winfocus(0, 0, 0);
    while (!done && !leaving) {
        struct event e;
        int step;
        int x = 0;
        int y = 0;
        next_event(&e);
        if (w->number != number || e.kind == E_DOWN) {
            break;
        }
        if (e.kind != E_KEY) {
            continue;
        }
        step = e.ctrl || e.shift ? 6 : 1;
        switch (e.code) {
        case KEY_LEFT:  x = -step; break;
        case KEY_RIGHT: x = step; break;
        case KEY_UP:    y = step > 1 ? -3 : -1; break;
        case KEY_DOWN:  y = step > 1 ? 3 : 1; break;
        case KEY_ENTER: done = 1; break;
        case KEY_ESC:
            window_place(w, old[0], old[1], old[2], old[3]);
            done = 1;
            break;
        }
        if ((x || y) && sizing) {
            size_to(w, w->cols + x, w->rows + y);
        } else if (x || y) {
            move_to(w, w->col + x, w->row + y);
        }
    }
    hint[0] = 0;
    hint_paint();
    if (w->number == number) {
        window_place(w, w->col, w->row, w->cols, w->rows);
        window_settle(w);
    }
    give_focus();
}

/* The three buttons at the end of a title or of the bar: 0 hide, 1 large, 2 close; -1 for none of them. */
static int button_at(int col, int end)
{
    int from_end = end - 1 - col;
    return from_end < 0 || from_end > 8 ? -1 : 2 - from_end / 3;
}

static void press_button(struct win *w, int button)
{
    if (button == 0) {
        window_hide(w);
    } else if (button == 1) {
        window_state(w, w->state == S_NORMAL ? S_LARGE : S_NORMAL);
    } else {
        window_close(w);
    }
}

static void click_hint(int col)
{
    static const int commands[] = { M_NEXT, M_MOVE, M_SIZE, M_HIDE, M_LARGE, M_NONE, M_CLOSE };       /* F6 to F12 */
    int number = hint_key_at(col);
    if (number == 12 && col < COLS / 2) {
        do_command(menu_run(0));
    } else if (number >= 6) {
        do_command(commands[number - 6]);
    }
}

/* The second half of a double click on a cross would close the next window as well. */
static int is_echo(struct event *e, int button)
{
    return e->kind == E_DOUBLE && button == 2;
}

static void click_bar(struct event *e)
{
    struct win *w = active();
    int menu = bar_menu_at(e->col);
    int button = w && w->state == S_LARGE ? button_at(e->col, COLS) : -1;
    if (menu >= 0) {
        do_command(menu_run(menu));
        return;
    }
    if (button >= 0) {
        if (!is_echo(e, button)) {
            press_button(w, button);
        }
        return;
    }
    w = bar_window_at(e->col);
    if (w && w == active()) {
        window_hide(w);
    } else if (w) {
        window_raise(w);
    }
}

/* Only what happens outside the text of the active window arrives here; the rest goes straight to its program. */
void mouse(struct event *e)
{
    struct win *w;
    if (e->kind != E_DOWN && e->kind != E_DOUBLE) {
        return;
    }
    w = active();
    if (e->row == 0 && (w == NULL || w->state != S_WHOLE)) {
        click_bar(e);
        return;
    }
    w = window_at(e->col, e->row);
    if (w == NULL) {
        if (e->row == ROWS - 1) {
            click_hint(e->col);
        }
        return;
    }
    if (w != active()) {
        window_raise(w);
    }
    if (w->state != S_NORMAL) {
        return;
    }
    if (e->row == w->top) {
        int button = button_at(e->col, w->right);
        if (button >= 0) {
            if (!is_echo(e, button)) {
                press_button(w, button);
            }
        } else if (e->kind == E_DOUBLE) {
            window_state(w, S_LARGE);
        } else {
            drag(w, 0, e);
        }
    } else if (e->row == w->bottom - 1 || e->col == w->right - 1) {
        drag(w, 1, e);
    }
}
