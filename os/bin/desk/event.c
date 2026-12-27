/* event.c - waiting. DESK sleeps in dos_winwait() until the user or a program does something. */
#include "desk.h"

static struct mouse pointer;           /* what the mouse did last */
static int pressed;
static int press_time;
static int press_col;
static int press_row;

static void from_mouse(struct event *e, int kind)
{
    e->kind = kind;
    e->col = pointer.col;
    e->row = pointer.row;
}

static int mouse_event(struct event *e)
{
    struct mouse now;
    int moved;
    int down;
    dos_mouse(&now);
    moved = now.col != pointer.col || now.row != pointer.row;
    down = __trit(now.buttons, 0) == 1;
    pointer = now;
    if (now.wheel) {
        from_mouse(e, E_WHEEL);
        e->wheel = now.wheel;
        return 1;
    }
    if (down && !pressed) {
        int time = dos_millis();
        int twice = time - press_time < 450 && press_col == now.col && press_row == now.row;
        pressed = 1;
        press_time = twice ? 0 : time;
        press_col = now.col;
        press_row = now.row;
        from_mouse(e, twice ? E_DOUBLE : E_DOWN);
        return 1;
    }
    if (!down && pressed) {
        pressed = 0;
        from_mouse(e, E_UP);
        return 1;
    }
    if (down && moved) {
        from_mouse(e, E_DRAG);
        return 1;
    }
    return 0;
}

static int key_event(struct event *e)
{
    int key = dos_readkey(KEY_NOWAIT);
    int mods;
    if (key <= 0) {
        return 0;
    }
    mods = KEY_MODS(key);
    e->kind = E_KEY;
    e->key = key;
    e->code = KEY_CODE(key);
    e->ch = KEY_CHAR(key);
    e->shift = __trit(mods, 0) == 1;
    e->ctrl = __trit(mods, 1) == 1;
    e->alt = __trit(mods, 2) == 1;
    return 1;
}

void next_event(struct event *e)
{
    memset(e, 0, sizeof(struct event));
    for (;;) {
        int flags;
        int pause;
        if (key_event(e) || mouse_event(e)) {
            return;
        }
        pause = bar_clock();
        paint();
        paint_cursor();
        flags = dos_winwait(pause);
        if (flags < 0) {
            leaving = 1;               /* somebody ends us */
            return;
        }
        if (__trit(flags, 3) == 1) {   /* another program has written over our screen */
            damage(0, 0, COLS, ROWS);
            cursor_lost();
        }
        if (flags >= WIN_OUTPUT - 1) {
            windows_look(__trit(flags, 2) == 1);
        }
    }
}
