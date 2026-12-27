/* event.c - waiting. WIN sleeps in dos_winwait() until the user, a terminal or the clock has something for it.

   Nothing in WIN is ever done by two at the same time: one event after the other is taken here and handed to the one
   window it is for, which does its work and returns. Only when no event is left is the screen painted. */
#include "win.h"

int mouse_x = 324;
int mouse_y = 243;
int mouse_down;
int mods;
int leaving;
int repeating;

static int buttons;                    /* as the kernel says it: left 1, right 3, middle 9, added */
static int press_time;
static int press_x;
static int press_y;
static int repeat_at;

static int near(int a, int b)
{
    return a - b < 5 && b - a < 5;
}

static int mouse_event(struct event *e)
{
    struct mouse now;
    int left;
    int right;
    dos_mouse(&now);
    left = __trit(now.buttons, 0) == 1;
    right = __trit(now.buttons, 1) == 1 && __trit(buttons, 1) != 1;
    e->kind = 0;
    e->x = now.px;
    e->y = now.py;
    if (left && !mouse_down) {
        int time = dos_mousetime();        /* not now: WIN may have been busy since */
        repeat_at = dos_millis() + 300;
        repeating = 0;
        int twice = time - press_time < 450 && near(press_x, now.px) && near(press_y, now.py);
        press_time = twice ? 0 : time;
        press_x = now.px;
        press_y = now.py;
        e->kind = twice ? E_DOUBLE : E_DOWN;
    } else if (!left && mouse_down) {
        e->kind = E_UP;
        repeating = 0;
    } else if (right) {
        e->kind = E_RIGHT;
    } else if (now.wheel) {
        e->kind = E_WHEEL;
        e->wheel = now.wheel;
    } else if (now.px != mouse_x || now.py != mouse_y) {
        e->kind = E_MOVE;
    }
    buttons = now.buttons;
    mouse_down = left;
    mouse_x = now.px;
    mouse_y = now.py;
    pointer_move(mouse_x, mouse_y);
    return e->kind;
}

/* Sends W_TIMER to every window whose time has come. Returns the milliseconds until the next one. */
static int timers(void)
{
    int now = dos_millis();
    int next = 1000;
    for (int i = 0; i < MOST_WINDOWS; i++) {
        struct window *w = &windows[i];
        if (w->used && w->timer && w->timer - now <= 0) {
            w->timer = 0;
            send(w, W_TIMER, 0, 0);
        }
        if (w->used && w->timer && w->timer - now < next) {
            next = w->timer - now;
        }
    }
    return next > 0 ? next : 0;
}

void next_event(struct event *e)
{
    memset(e, 0, sizeof(struct event));
    for (;;) {
        int flags;
        int opening = guest_not_ready(active());
        int key = opening ? 0 : dos_readkey(KEY_NOWAIT);
        int pause;
        int soon;
        if (key > 0) {
            e->kind = E_KEY;
            e->key = key;
            e->x = mouse_x;
            e->y = mouse_y;
            mods = KEY_MODS(key);
            return;
        }
        if (key < 0 || leaving) {
            leaving = 1;
            return;
        }
        if (mouse_event(e)) {
            return;
        }
        if (repeating && dos_millis() - repeat_at >= 0) {
            repeat_at = dos_millis() + 50;
            e->kind = E_MOVE;
            return;
        }
        pause = timers();
        if (repeating && pause > 50) {
            pause = 50;
        }
        soon = guests_look();
        pause = soon < pause ? soon : pause;
        soon = jobs_look();
        pause = soon < pause ? soon : pause;
        paint();
        if (opening) {
            dos_sleep(5);              /* dos_winwait() would come back at once when a key waits */
        }
        flags = dos_winwait(pause);
        if (flags < 0) {
            leaving = 1;               /* somebody ends us */
            return;
        }
        if (__trit(flags, 3) == 1) {   /* another program had the screen */
            struct rect all;
            set_rect(&all, 0, 0, GR_FINE_WIDTH, GR_FINE_HEIGHT);
            damage(&all);
        }
        if (flags >= WIN_OUTPUT - 1) {
            terminals_look(__trit(flags, 2) == 1);
        }
    }
}
