/* main.c - WIN, a graphical desktop for TernDOS.

       WIN            opens with the program manager
       WIN file       opens this file as well

   This file starts and ends WIN and decides which window gets an event. */
#include "win.h"

#define FIRST_CONSOLE 3

/* Keys that WIN keeps for itself; the kernel gives all others to the terminal that is on top. They are those of DESK. */
#define ALT_F(n) WIN_KEY(KEY_F1 + (n) - 1, MOD_ALT)
static const int own_keys[] = {
    WIN_KEY(KEY_F1 + 11, 0), WIN_KEY(KEY_TAB, MOD_ALT), WIN_KEY(KEY_TAB, MOD_ALT + MOD_SHIFT),
    ALT_F(4), ALT_F(5), ALT_F(6), WIN_KEY(KEY_F1 + 5, MOD_ALT + MOD_SHIFT), ALT_F(7), ALT_F(8), ALT_F(9), ALT_F(10),
    ALT_F(12), WIN_KEY(KEY_ENTER, MOD_ALT),
};

static struct window *holder;          /* the button went down in this one, so it gets the mouse until it is up */

/* Closes all windows, and with them asks for everything that is not saved. */
void leave(void)
{
    static int asked;
    if (asked) {
        return;                        /* the manager closes itself with this function */
    }
    asked = 1;
    if (terminals_busy() + guests_busy() && message(I_WARNING, "Leave WIN", "A program is still running. It will be ended, "
                                    "and what it has not saved is lost.", "&Leave|&Stay") != 0) {
        asked = 0;
        return;
    }
    if (jobs_busy() && message(I_WARNING, "Leave WIN", "Files is still at work. Stop it? A file that is half copied will not "
                               "be there; the old one stays.", "&Stop it|&Wait") != 0) {
        asked = 0;
        return;
    }
    jobs_stop();
    for (int i = 0; i < MOST_WINDOWS; i++) {
        struct window *w = &windows[i];
        if (w->used && w->run(w, W_STATE, 0, 0) == 0 && w->icon != I_PROGRAMS && w->icon != I_TERMINAL && !window_close(w)) {
            asked = 0;
            return;
        }
    }
    asked = 0;
    leaving = 1;
}

/* --- keys --------------------------------------------------------------------------------------------------------- */

static int own_key(int key)
{
    struct window *w = active();
    int high = KEY_HIGH(key);
    if (high == WIN_KEY(KEY_F1 + 11, 0)) {
        if (dialog_on_top() == NULL) {
            manager_open();
        }
        return 1;
    }
    if (high == ALT_F(6) || high == WIN_KEY(KEY_TAB, MOD_ALT)) {
        window_next(1);
        return 1;
    }
    if (high == WIN_KEY(KEY_F1 + 5, MOD_ALT + MOD_SHIFT) || high == WIN_KEY(KEY_TAB, MOD_ALT + MOD_SHIFT)) {
        window_next(-1);
        return 1;
    }
    if (w == NULL) {
        return 0;
    }
    if (high == ALT_F(12) || high == ALT_F(4)) {
        window_close(w);
    } else if (high == ALT_F(7) || high == ALT_F(8)) {
        window_by_keys(w, high == ALT_F(8));
    } else if (high == ALT_F(9)) {
        window_state(w, SMALL);
    } else if (high == ALT_F(10) || high == WIN_KEY(KEY_ENTER, MOD_ALT)) {
        window_state(w, w->state == LARGE ? NORMAL : LARGE);
    } else if (high == ALT_F(5)) {
        if (__trit(w->flags, 1) != 1) {
            menu_of_window(w);
        }
    } else {
        return 0;
    }
    return 1;
}

static void key(struct event *e)
{
    struct window *w = active();
    if (own_key(e->key) || w == NULL) {
        return;
    }
    if (guest_instead(w)) {
        w = guest_instead(w);          /* its question lies below another window */
        window_raise(w);
    }
    if ( menu_key(w, e->key) || controls_key(w, e->key) || send(w, W_KEY, e->key, 0)) {
        return;
    }
    if (KEY_CODE(e->key) == KEY_ESC && w->used && __trit(w->flags, 1) == 1) {
        window_close(w);
    }
}

/* --- the mouse ------------------------------------------------------------------------------------------------------ */

static void to_area(struct window *w, int what, struct event *e)
{
    int x = e->x - w->inner.left;
    int y = e->y - w->inner.top;
    if (!controls_mouse(w, what, x, y)) {
        send(w, what, x, y);
    }
}

/* The pointer tells what a click would do here. */
static void show_shape(struct event *e)
{
    struct window *w = window_at(e->x, e->y);
    struct window *top = dialog_on_top();
    int part;
    if (w == NULL || top && w != top) {
        pointer_shape(P_ARROW);
        return;
    }
    part = part_at(w, e->x, e->y);
    if (part == IN_AREA) {
        for (int i = 0; i < w->count; i++) {
            struct control *c = &w->controls[i];
            struct rect r;
            set_rect(&r, c->x + w->inner.left, c->y + w->inner.top, c->width, c->height);
            if (c->kind == C_FIELD && inside(&r, e->x, e->y)) {
                pointer_shape(P_BEAM);
                return;
            }
        }
        pointer_shape(send(w, W_MOVE, e->x - w->inner.left, e->y - w->inner.top));
        return;
    }
    pointer_shape(part >= IN_AREA ? P_ARROW : part == EDGE_LEFT || part == EDGE_RIGHT ? P_ACROSS
                  : part == EDGE_TOP || part == EDGE_BOTTOM ? P_DOWN : P_CORNER);
}

static void press(struct window *w, struct event *e)
{
    int part = part_at(w, e->x, e->y);
    switch (part) {
    case IN_AREA:
        holder = w;
        to_area(w, e->kind == E_DOUBLE ? W_DOUBLE : W_DOWN, e);
        break;
    case IN_TITLE:
        if (e->kind == E_DOUBLE) {
            window_state(w, w->state == LARGE ? NORMAL : LARGE);
        } else if (w->state == NORMAL) {
            window_drag(w, 0);
        }
        break;
    case IN_BAR:
        if (menu_at(w, e->x) >= 0) {
            menu_run(w, menu_at(w, e->x), 0);
        }
        break;
    case IN_BOX:
        if (e->kind == E_DOUBLE) {
            window_close(w);
        } else {
            menu_of_window(w);
        }
        break;
    case IN_CLOSE:
        if (window_press(w, part)) {
            window_close(w);
        }
        break;
    case IN_SMALL:
        if (window_press(w, part)) {
            window_state(w, SMALL);
        }
        break;
    case IN_LARGE:
        if (window_press(w, part)) {
            window_state(w, w->state == LARGE ? NORMAL : LARGE);
        }
        break;
    case IN_FRAME:
        break;
    default:
        window_drag(w, part);
    }
}

void dispatch(struct event *e)
{
    struct window *top = dialog_on_top();
    struct window *w;
    if (e->kind == E_KEY) {
        key(e);
        return;
    }
    if (holder && !holder->used) {
        holder = NULL;
    }
    if (holder && (e->kind == E_MOVE || e->kind == E_UP)) {
        w = holder;
        if (e->kind == E_UP) {
            holder = NULL;
        }
        to_area(w, e->kind == E_UP ? W_UP : W_DRAG, e);
        return;
    }
    if (e->kind == E_MOVE || e->kind == E_UP) {
        show_shape(e);
        return;
    }
    w = window_at(e->x, e->y);
    if (top && w != top) {
        if (e->kind != E_WHEEL && settings.bell) {
            dos_beep(660, 40);         /* the dialog wants an answer first */
        }
        return;
    }
    if (w && guest_instead(w) && e->kind != E_WHEEL) {
        window_raise(guest_instead(w));
        return;
    }
    if (w == NULL) {
        desktop_mouse(e);
    } else if (e->kind == E_WHEEL) {
        if (!controls_mouse(w, W_WHEEL, e->wheel, 0)) {
            send(w, W_WHEEL, e->wheel, 0);
        }
    } else {
        window_raise(w);
        if (e->kind == E_RIGHT) {
            if (part_at(w, e->x, e->y) == IN_AREA) {
                send(w, W_RIGHT, e->x - w->inner.left, e->y - w->inner.top);
            }
        } else {
            press(w, e);
        }
    }
}

/* --- start and end ------------------------------------------------------------------------------------------------------ */

int main(int argc, char **argv)
{
    struct coninfo here;
    struct rect all;
    int first;
    asm(".equ __stack, 13122");        /* dialogs call the main loop again */
    if (help_wanted(argc, argv, "WIN")) {
        return 0;
    }
    dos_coninfo(&here);
    if (here.console >= FIRST_CONSOLE) {
        puts("WIN needs a screen of its own, not a window.");
        return 1;
    }
    first = dos_winopen(1, 1);         /* makes us the window manager of this screen */
    if (first < 0) {
        puts(first == E_DENIED ? "WIN needs a screen of its own: not in the background, and only once."
             : first == E_MANYOPEN ? "All nine terminals are in use by a desktop on another screen."
             : "There is not enough memory for WIN.");
        return 1;
    }
    dos_winclose(first);
    dos_breakmode(0);                  /* Ctrl+C copies */
    settings_load();
    if (screen_start() < 0) {
        puts("There is no picture.");
        return 1;
    }
    setenv("GUI", "WIN");              /* programs that are started from here see that they can have windows: gui.c */
    dos_winkeys(own_keys, sizeof(own_keys) / sizeof(int));
    screen_colours();
    desktop_make();
    set_rect(&all, 0, 0, GR_FINE_WIDTH, GR_FINE_HEIGHT);
    damage(&all);
    manager_open();
    if (argc < 2 || path_exists(argv[1]) || !terminal_named(argv + 1)) {
        for (int i = 1; i < argc; i++) {
            char path[PATH_MAX];
            path_full(path, argv[i]);
            open_path(path);
        }
    }
    while (!leaving) {
        struct event e;
        next_event(&e);
        if (!leaving) {
            dispatch(&e);
        }
    }
    jobs_end();
    screen_stop();
    return 0;                          /* the kernel closes the terminals and gives the memory back */
}
