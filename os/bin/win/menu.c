/* menu.c - the bar below a title and the menus that open from it. An open menu is a window without a frame: it lies on
   top of all others, and when it goes, what it has covered is painted again like everything else. */
#include "win.h"

#define ENTRY 17                       /* height of an entry ... */
#define RULE  7                        /* ... and of a line between two */
#define MOST_ENTRIES 20

struct open_menu {
    struct window *owner;
    const struct entry *entries;
    char state[MOST_ENTRIES];          /* of each entry: -1 not now, 0, 1 with a tick */
    int count;
    int chosen;                        /* -1 none */
};

static int is_rule(const struct entry *e)
{
    return e->text[0] == '-';
}

static int name_width(const struct menu *m)
{
    return label_width(m->name) + 14;
}

/* Coordinates of the frame, because the bar does not belong to the area of the program. */
void menu_bar_paint(struct window *w)
{
    int width = w->frame.right - w->frame.left - 2 * BORDER;
    int y = BORDER + TITLE + 1;
    int x = BORDER;
    if (!is_visible(x, y, width, BAR)) {
        return;
    }
    d_fill(x, y, width, BAR - 1, C_FACE);
    d_fill(x, y + BAR - 1, width, 1, C_INK);
    for (int i = 0; w->menus[i].name; i++) {
        int wide = name_width(&w->menus[i]);
        int on = w->open_menu == i + 1;
        if (x + wide > width + BORDER) {
            break;
        }
        if (on) {
            d_fill(x, y, wide, BAR - 1, C_TITLE);
        }
        d_label(x + 7, y + 2, w->menus[i].name, on ? C_LIGHT : C_INK);
        x += wide;
    }
}

static void bar_changed(struct window *w)
{
    struct rect r = w->frame;
    r.top = w->inner.top - BAR;
    r.bottom = w->inner.top;
    damage(&r);
}

int menu_at(struct window *w, int x)
{
    int at = w->inner.left;
    for (int i = 0; w->menus && w->menus[i].name; i++) {
        int wide = name_width(&w->menus[i]);
        if (x >= at && x < at + wide) {
            return i;
        }
        at += wide;
    }
    return -1;
}

/* --- the open menu --------------------------------------------------------------------------------------------------- */

static int entry_top(struct open_menu *m, int number)
{
    int y = 3;
    for (int i = 0; i < number; i++) {
        y += is_rule(&m->entries[i]) ? RULE : ENTRY;
    }
    return y;
}

static int entry_at(struct window *popup, int x, int y)
{
    struct open_menu *m = popup->data;
    if (!inside(&popup->frame, x, y)) {
        return -1;
    }
    y -= popup->frame.top;
    for (int i = 0; i < m->count; i++) {
        int top = entry_top(m, i);
        if (y >= top && y < top + ENTRY && !is_rule(&m->entries[i])) {
            return i;
        }
    }
    return -1;
}

static int popup_run(struct window *w, int what, int a, int b)
{
    struct open_menu *m = w->data;
    if (what != W_PAINT) {
        return 0;
    }
    d_box(0, 0, w->width, w->height, C_INK);
    d_raised(1, 1, w->width - 2, w->height - 2);
    for (int i = 0; i < m->count; i++) {
        const struct entry *e = &m->entries[i];
        int y = entry_top(m, i);
        int ink = m->state[i] < 0 ? C_SHADE : C_INK;
        if (is_rule(e)) {
            d_fill(3, y + 2, w->width - 6, 1, C_SHADE);
            d_fill(3, y + 3, w->width - 6, 1, C_LIGHT);
            continue;
        }
        if (!is_visible(0, y, w->width, ENTRY)) {
            continue;
        }
        if (i == m->chosen) {
            d_fill(3, y, w->width - 6, ENTRY, C_TITLE);
            ink = m->state[i] < 0 ? C_IDLE : C_LIGHT;
        }
        if (m->state[i] > 0) {
            d_text(8, y + 2, "\u{A4}", ink);
        }
        d_label(21, y + 2, e->text, ink);
        if (e->keys) {
            d_text(w->width - 12 - text_width(e->keys), y + 2, e->keys, ink);
        }
    }
    return 0;
}

static struct window *popup_open(struct open_menu *m, struct window *owner, const struct entry *entries, int x, int y)
{
    int width = 60;
    int keys = 0;
    struct window *w;
    m->owner = owner;
    m->entries = entries;
    m->chosen = -1;
    for (m->count = 0; entries[m->count].text; m->count++) {
        const struct entry *e = &entries[m->count];
        int wide = label_width(e->text);
        width = wide > width ? wide : width;
        wide = e->keys ? text_width(e->keys) + 16 : 0;
        keys = wide > keys ? wide : keys;
        m->state[m->count] = is_rule(e) ? -1 : send(owner, W_STATE, e->id, 0);
    }
    w = window_open("", 0, F_POPUP, width + keys + 36, entry_top(m, m->count) + 3, popup_run, m);
    if (w) {
        w->paper = GR_NONE;
        window_place(w, x + w->width > GR_FINE_WIDTH ? GR_FINE_WIDTH - w->width : x,
                     y + w->height > GR_FINE_HEIGHT ? GR_FINE_HEIGHT - w->height : y, w->width, w->height);
    }
    return w;
}

static void choose(struct window *popup, int number)
{
    struct open_menu *m = popup->data;
    if (number != m->chosen) {
        window_part(popup, 0, entry_top(m, m->chosen < 0 ? 0 : m->chosen), popup->width, ENTRY);
        m->chosen = number;
        window_part(popup, 0, entry_top(m, number < 0 ? 0 : number), popup->width, ENTRY);
    }
}

static void step(struct window *popup, int by)
{
    struct open_menu *m = popup->data;
    int number = m->chosen < 0 && by < 0 ? m->count : m->chosen;
    for (int i = 0; i < m->count; i++) {
        number = (number + by + m->count) % m->count;
        if (m->state[number] >= 0) {   /* not a line, and possible now */
            choose(popup, number);
            return;
        }
    }
}

/* Follows keys and mouse until something is chosen. Returns the number of the entry, -1 for none, -2 and -3 for the
   menu to the left and to the right; in *other the menu of the bar on which the mouse is now. */
static int follow(struct window *popup, struct window *owner, int *other)
{
    struct open_menu *m = popup->data;
    struct event e;
    int moved = 0;
    for (;;) {
        int over;
        next_event(&e);
        if (leaving) {
            return -1;
        }
        if (e.kind == E_KEY) {
            int letter = toupper(KEY_CHAR(e.key));
            switch (KEY_CODE(e.key)) {
            case KEY_UP:    step(popup, -1); break;
            case KEY_DOWN:  step(popup, 1); break;
            case KEY_LEFT:  return -2;
            case KEY_RIGHT: return -3;
            case KEY_ESC:   return -1;
            case KEY_ENTER:
                if (m->chosen >= 0) {
                    return m->chosen;
                }
                break;
            default:
                for (int i = 0; i < m->count && letter > ' '; i++) {
                    if (!is_rule(&m->entries[i]) && label_key(m->entries[i].text) == letter) {
                        return i;
                    }
                }
                if (KEY_CODE(e.key) == KEY_F1 + 9) {
                    return -1;
                }
            }
            continue;
        }
        over = entry_at(popup, e.x, e.y);
        if (e.kind == E_MOVE || e.kind == E_DOWN || e.kind == E_DOUBLE) {
            if (owner->menus && owner->open_menu && part_at(owner, e.x, e.y) == IN_BAR) {
                int menu = menu_at(owner, e.x);
                if (menu >= 0 && menu + 1 != owner->open_menu) {
                    *other = menu;
                    return -2;
                }
                if (e.kind != E_MOVE) {
                    return -1;         /* a second click on its name closes it */
                }
            } else if (e.kind != E_MOVE && !inside(&popup->frame, e.x, e.y)) {
                return -1;
            }
            moved |= over >= 0;
            if (over >= 0 || moved) {
                choose(popup, over);
            }
        } else if (e.kind == E_UP && over >= 0) {
            return over;
        }
    }
}

static int run(struct open_menu *m, struct window *owner, const struct entry *entries, int x, int y, int by_key, int *other)
{
    struct window *popup = popup_open(m, owner, entries, x, y);
    int result;
    if (popup == NULL) {
        return -1;
    }
    pointer_shape(P_ARROW);
    if (by_key) {
        step(popup, 1);
    }
    result = follow(popup, owner, other);
    window_drop(popup);
    return result >= 0 && m->state[result] < 0 ? -1 : result;
}

void menu_run(struct window *w, int number, int by_key)
{
    struct open_menu m;
    int count = 0;
    int result;
    while (w->menus[count].name) {
        count++;
    }
    do {
        int x = w->inner.left;
        int other = -1;
        for (int i = 0; i < number; i++) {
            x += name_width(&w->menus[i]);
        }
        w->open_menu = number + 1;
        bar_changed(w);
        result = run(&m, w, w->menus[number].entries, x, w->inner.top - 1, by_key, &other);
        if (result < -1) {
            number = other >= 0 ? other : (number + (result == -2 ? count - 1 : 1)) % count;
        }
    } while (result < -1);
    w->open_menu = 0;
    bar_changed(w);
    if (result >= 0) {
        send(w, W_COMMAND, m.entries[result].id, 0);
    }
}

/* --- keys -------------------------------------------------------------------------------------------------------------- */

int menu_key(struct window *w, int key)
{
    int high = KEY_HIGH(key);
    if (w->menus == NULL) {
        return 0;
    }
    if (high == KEY_F1 + 9) {          /* F10 */
        menu_run(w, 0, 1);
        return 1;
    }
    for (int i = 0; w->menus[i].name; i++) {
        if (HAS_ALT(key) && !HAS_CTRL(key) && label_key(w->menus[i].name) == toupper(KEY_CODE(key))) {
            menu_run(w, i, 1);
            return 1;
        }
        for (const struct entry *e = w->menus[i].entries; e->text; e++) {
            if (e->key && e->key == high) {
                if (send(w, W_STATE, e->id, 0) >= 0) {
                    send(w, W_COMMAND, e->id, 0);
                }
                return 1;
            }
        }
    }
    return 0;
}

/* --- the menu that every window has ---------------------------------------------------------------------------------------- */

enum { B_BACK = -100, B_MOVE, B_SIZE, B_SMALL, B_LARGE, B_NEXT, B_CLOSE };

static const struct entry box_entries[] = {
    { "&Normal size", NULL, 0, B_BACK },
    { "&Move", "Alt+F7", 0, B_MOVE },
    { "&Size", "Alt+F8", 0, B_SIZE },
    { "&Icon", "Alt+F9", 0, B_SMALL },
    { "&Large", "Alt+F10", 0, B_LARGE },
    { "-", NULL, 0, 0 },
    { "Ne&xt window", "Alt+F6", 0, B_NEXT },
    { "&Close", "Alt+F12", 0, B_CLOSE },
    { NULL, NULL, 0, 0 }
};

/* It asks this function, and not the program, what is possible now. */
static struct window *box_owner;

static int box_run(struct window *w, int what, int a, int b)
{
    int can_size = __trit(box_owner->flags, 0) == 1;
    int is_normal = box_owner->state == NORMAL;
    if (what != W_STATE) {
        return 0;
    }
    return a == B_BACK ? is_normal ? -1 : 0
         : a == B_MOVE ? is_normal ? 0 : -1
         : a == B_SIZE || a == B_LARGE ? is_normal && can_size ? 0 : -1 : 0;
}

void menu_of_window(struct window *w)
{
    struct window asks;
    struct open_menu m;
    int other;
    int result;
    memset(&asks, 0, sizeof(asks));
    asks.run = box_run;
    box_owner = w;
    result = run(&m, &asks, box_entries, w->frame.left + BORDER, w->frame.top + BORDER + TITLE, 1, &other);
    if (result < 0 || !w->used) {
        return;
    }
    switch (box_entries[result].id) {
    case B_BACK:  window_state(w, NORMAL); break;
    case B_MOVE:  window_by_keys(w, 0); break;
    case B_SIZE:  window_by_keys(w, 1); break;
    case B_SMALL: window_state(w, SMALL); break;
    case B_LARGE: window_state(w, LARGE); break;
    case B_NEXT:  window_next(1); break;
    case B_CLOSE: window_close(w); break;
    }
}
