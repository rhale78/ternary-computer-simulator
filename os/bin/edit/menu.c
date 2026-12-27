/* menu.c - the menu bar and the menus that drop down from it. */
#include "edit.h"

#define FIRST_COL 2

static int menu_col(int index)
{
    int col = FIRST_COL;
    for (int i = 0; i < index; i++) {
        col += label_width(menus[i].title) + 3;
    }
    return col;
}

int menu_at(int col)
{
    for (int i = 0; i < menu_count; i++) {
        int start = menu_col(i);
        if (col >= start - 1 && col <= start + label_width(menus[i].title)) {
            return i;
        }
    }
    return -1;
}

int menu_for_key(int letter)
{
    for (int i = 0; i < menu_count; i++) {
        if (label_key(menus[i].title) == letter) {
            return i;
        }
    }
    return -1;
}

void menu_bar(int open)
{
    con_fill(0, 0, con.cols, 1, ' ', attr[C_MENU]);
    for (int i = 0; i < menu_count; i++) {
        int col = menu_col(i);
        if (i == open) {
            con_fill(col - 1, 0, label_width(menus[i].title) + 2, 1, ' ', attr[C_MENU_ON]);
        }
        put_label(col, 0, menus[i].title, i == open ? C_MENU_ON : C_MENU, i == open ? C_MENU_ON_KEY : C_MENU_KEY);
    }
}

/* --- the open menu --- */

static int box_col(int index)
{
    int col = menu_col(index) - 2;
    int most = con.cols - menus[index].width - 2;
    return col > most ? most : col;
}

static void paint_item(int index, int item, int on)
{
    const struct menu *m = &menus[index];
    const struct item *it = &m->items[item];
    int col = box_col(index);
    int row = 2 + item;
    int enabled;
    int colour;
    if (it->text == NULL) {
        con_put(col, row, '\u{251C}', attr[C_MENU]);
        con_fill(col + 1, row, m->width - 2, 1, '\u{2500}', attr[C_MENU]);
        con_put(col + m->width - 1, row, '\u{2524}', attr[C_MENU]);
        return;
    }
    enabled = command_enabled(it->command);
    colour = enabled ? (on ? C_MENU_ON : C_MENU) : on ? C_MENU_ON_OFF : C_MENU_OFF;
    con_fill(col + 1, row, m->width - 2, 1, ' ', attr[colour]);
    con_put(col + 1, row, command_checked(it->command) ? '\u{221A}' : ' ', attr[colour]);
    put_label(col + 2, row, it->text, colour, !enabled ? colour : on ? C_MENU_ON_KEY : C_MENU_KEY);
    con_text(col + m->width - 2 - strlen(it->keys), row, it->keys, attr[colour]);
    if (on) {
        status(it->hint);
    }
}

static int step_item(int index, int item, int step)
{
    int count = menus[index].count;
    do {
        item += step;
        if (item < 0) {
            item = count - 1;
        }
        if (item >= count) {
            item = 0;
        }
    } while (menus[index].items[item].text == NULL);
    return item;
}

static void open_menu(int index, int item)
{
    const struct menu *m = &menus[index];
    menu_bar(index);
    draw_box(box_col(index), 1, m->width, m->count + 2, NULL, BOX_SINGLE);
    for (int i = 0; i < m->count; i++) {
        paint_item(index, i, i == item);
    }
}

/* The item under the mouse, or -1. */
static int item_at(int index, int col, int row)
{
    int left = box_col(index);
    int item = row - 2;
    if (col <= left || col >= left + menus[index].width - 1 || item < 0 || item >= menus[index].count) {
        return -1;
    }
    return menus[index].items[item].text ? item : -1;
}

static int item_for_key(int index, int letter)
{
    for (int i = 0; i < menus[index].count; i++) {
        if (menus[index].items[i].text && label_key(menus[index].items[i].text) == letter) {
            return i;
        }
    }
    return -1;
}

/* Runs until something is chosen. `dropped` is 0 while only the bar is active, as after F10. */
static int menu_loop(int open, int by_mouse)
{
    int dropped = by_mouse >= 0;
    int item = 0;
    int moved = 0;                     /* the mouse has been on an item, so letting go chooses */
    if (dropped) {
        open_menu(open, item);
    } else {
        menu_bar(open);
        status("Choose a menu with the arrows and Enter, or with its letter.");
    }
    for (;;) {
        struct event e;
        int next = -1;                 /* another menu */
        int chosen = -1;
        next_event(&e);
        if (e.kind == E_DOWN || e.kind == E_DOUBLE || e.kind == E_DRAG || e.kind == E_UP) {
            int under = dropped ? item_at(open, e.col, e.row) : -1;
            if (e.row == 0) {
                next = menu_at(e.col);
                if (e.kind == E_UP) {
                    continue;
                }
                if (next == open && dropped) {
                    if (e.kind != E_DRAG) {
                        return 0;      /* a second click closes it */
                    }
                    continue;
                }
                if (next < 0) {
                    if (e.kind == E_DRAG) {
                        continue;
                    }
                    return 0;
                }
            } else if (under >= 0) {
                if (under != item) {
                    paint_item(open, item, 0);
                    item = under;
                    paint_item(open, item, 1);
                }
                moved = 1;
                if (e.kind != E_UP) {
                    continue;
                }
                chosen = item;
            } else if (e.kind == E_DOWN || e.kind == E_DOUBLE || e.kind == E_UP && moved) {
                return 0;
            } else {
                continue;
            }
        } else if (e.kind == E_ALT) {
            return 0;
        } else if (e.kind == E_KEY) {
            int letter = e.code >= 'A' && e.code <= 'Z' ? e.code : toupper(e.ch);
            switch (e.code) {
            case KEY_ESC:
            case KEY_F1 + 9:
                return 0;
            case KEY_LEFT:
                next = open > 0 ? open - 1 : menu_count - 1;
                break;
            case KEY_RIGHT:
                next = open < menu_count - 1 ? open + 1 : 0;
                break;
            case KEY_UP:
            case KEY_DOWN:
                if (!dropped) {
                    next = open;
                    dropped = 1;
                    open_menu(open, item);
                    continue;
                }
                paint_item(open, item, 0);
                item = step_item(open, item, e.code == KEY_UP ? -1 : 1);
                paint_item(open, item, 1);
                continue;
            case KEY_ENTER:
                if (!dropped) {
                    dropped = 1;
                    open_menu(open, item);
                    continue;
                }
                chosen = item;
                break;
            default:
                if (dropped && !e.alt) {
                    chosen = item_for_key(open, letter);
                } else {
                    next = menu_for_key(letter);
                    if (next >= 0 && !dropped) {
                        dropped = 1;
                        open = next;
                        open_menu(open, item);
                        continue;
                    }
                }
                if (next < 0 && chosen < 0) {
                    continue;
                }
            }
        } else {
            continue;
        }
        if (chosen >= 0) {
            int command = menus[open].items[chosen].command;
            if (command_enabled(command)) {
                return command;
            }
            continue;
        }
        if (next >= 0) {
            int drop = dropped || e.kind != E_KEY;
            if (dropped) {
                uncover();
            }
            open = next;
            item = 0;
            moved = 0;
            dropped = drop;
            if (drop) {
                open_menu(open, item);
            } else {
                menu_bar(open);
            }
        }
    }
}

/* `by_mouse` is -1 to begin with the bar alone. */
int menu_run(int open, int by_mouse)
{
    int boxes = covered;
    int command;
    con_cursor(0, 0, CURSOR_HIDDEN);
    command = menu_loop(open, by_mouse);
    while (covered > boxes) {
        uncover();
    }
    menu_bar(-1);
    status("");
    return command;
}
