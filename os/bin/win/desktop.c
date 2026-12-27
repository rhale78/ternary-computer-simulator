/* desktop.c - what lies behind the windows: a colour, a pattern, and the icons of windows that were made small. */
#include "win.h"

#define SLOT_WIDTH  78                 /* room for an icon and its name */
#define SLOT_HEIGHT 54
#define SLOTS       8                  /* in a row */
#define STEP        27                 /* the pattern repeats after so many rows */

static char rows[STEP][GR_FINE_ROW];       /* finished rows, so painting is only copying */
static struct window *marked;          /* the icon that was clicked */

/* The colour of the pattern at a place. All of them come out of the digits of x and y. */
static int pattern(int kind, int x, int y)
{
    int on = 0;
    switch (kind) {
    case 1:                            /* dots */
        on = x % 9 == 4 && y % 9 == 4;
        break;
    case 2:                            /* threads */
        on = (x + y) % 9 == 0 || (x - y + 27) % 9 == 0;
        break;
    case 3:                            /* a carpet: no point where both digits are 1 */
        on = x % 3 == 1 && y % 3 == 1 || x / 3 % 3 == 1 && y / 3 % 3 == 1 || x / 9 % 3 == 1 && y / 9 % 3 == 1;
        break;
    case 4:                            /* bricks */
        on = y % 9 == 0 || (y / 9 % 3 * 9 + x) % 27 == 0;
        break;
    case 5:                            /* waves */
        on = (y + (x % 27 < 14 ? x % 27 : 27 - x % 27) / 2) % 9 == 0;
        break;
    }
    return on ? C_IDLE : C_DESK;
}

void desktop_make(void)
{
    for (int y = 0; y < STEP; y++) {
        for (int x = 0; x < 9; x++) {
            rows[y][x] = pattern(settings.pattern, 3 * x, y) + 27 * pattern(settings.pattern, 3 * x + 1, y)
                         + 729 * pattern(settings.pattern, 3 * x + 2, y);
        }
        for (int x = 9; x < GR_FINE_ROW; x++) {
            rows[y][x] = rows[y][x - 9];
        }
    }
}

static void slot(struct window *w, struct rect *r)
{
    set_rect(r, 9 + w->place % SLOTS * SLOT_WIDTH, GR_FINE_HEIGHT - 6 - (w->place / SLOTS + 1) * SLOT_HEIGHT,
             SLOT_WIDTH, SLOT_HEIGHT);
}

void desktop_icon(struct window *w)
{
    struct rect r;
    slot(w, &r);
    damage(&r);
    if (marked == w) {
        marked = NULL;
    }
}

static void paint_icon(struct window *w)
{
    struct rect r;
    char name[24];
    int width;
    slot(w, &r);
    if (!is_visible(r.left, r.top, SLOT_WIDTH, SLOT_HEIGHT)) {
        return;
    }
    strlcpy(name, w->title, sizeof(name));
    while (text_width(name) > SLOT_WIDTH - 9) {
        name[strlen(name) - 1] = 0;
    }
    width = text_width(name);
    d_picture(r.left + (SLOT_WIDTH - ICON_WIDTH) / 2, r.top, &win_icons[w->icon]);
    d_fill(r.left + (SLOT_WIDTH - width) / 2 - 3, r.top + 36, width + 5, LINE + 3, w == marked ? C_TITLE : C_DESK);
    d_text(r.left + (SLOT_WIDTH - width) / 2, r.top + 37, name, C_LIGHT);
}

void desktop_paint(const struct rect *part)
{
    struct rect all;
    set_rect(&all, 0, 0, GR_FINE_WIDTH, GR_FINE_HEIGHT);
    screen_limit(&all);
    if (settings.pattern) {
        d_rows(part, rows[0], STEP);
    } else {
        d_fill(0, 0, GR_FINE_WIDTH, GR_FINE_HEIGHT, C_DESK);       /* faster */
    }
    for (int i = 0; i < MOST_WINDOWS; i++) {
        if (windows[i].used && windows[i].state == SMALL) {
            paint_icon(&windows[i]);
        }
    }
}

/* A click marks an icon, a double click brings its window back. */
void desktop_mouse(struct event *e)
{
    struct window *hit = NULL;
    struct window *before = marked;
    if (e->kind != E_DOWN && e->kind != E_DOUBLE) {
        return;
    }
    for (int i = 0; i < MOST_WINDOWS; i++) {
        struct rect r;
        if (windows[i].used && windows[i].state == SMALL) {
            slot(&windows[i], &r);
            if (inside(&r, e->x, e->y)) {
                hit = &windows[i];
            }
        }
    }
    if (hit && e->kind == E_DOUBLE) {
        window_raise(hit);
        return;
    }
    if (hit != before) {
        if (before) {
            desktop_icon(before);
        }
        if (hit) {
            desktop_icon(hit);
        }
        marked = hit;
    }
}
