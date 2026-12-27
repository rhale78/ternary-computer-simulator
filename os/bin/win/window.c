/* window.c - the pile of windows. Which window shows itself where, what their frames look like, moving and sizing.

   A window never draws by itself. When something about it changes, the place on the screen is noted as damaged. When
   there is nothing else to do, paint() goes through the damaged places from the front to the back: the window on top
   takes what it covers, and what is left over goes to the next one. So every pixel is drawn once, by the one it
   belongs to. */
#include "win.h"

struct window windows[MOST_WINDOWS];
struct window *order[MOST_WINDOWS];
int shown;

static int frozen;                     /* a frame follows the mouse: nothing may be painted under it */
static struct window *down_window;     /* a button of its title is held down */
static int down_part;

#define MOST_DAMAGE 12
static struct rect damages[MOST_DAMAGE];
static int damage_count;

struct window *active(void)
{
    return shown ? order[shown - 1] : NULL;
}

struct window *dialog_on_top(void)
{
    for (int i = shown - 1; i >= 0; i--) {
        if (__trit(order[i]->flags, 1) == 1) {
            return order[i];
        }
    }
    return NULL;
}

int windows_held(void)
{
    struct window *top = active();
    return frozen || down_window || top && __trit(top->flags, 2) == 1;
}

struct window *window_at(int x, int y)
{
    for (int i = shown - 1; i >= 0; i--) {
        if (inside(&order[i]->frame, x, y)) {
            return order[i];
        }
    }
    return NULL;
}

int send(struct window *w, int what, int a, int b)
{
    return w->run(w, what, a, b);
}

/* --- damage ----------------------------------------------------------------------------------------------------- */

static int area_of(const struct rect *r)
{
    return (r->right - r->left) * (r->bottom - r->top);
}

static void join(struct rect *r, const struct rect *with)
{
    r->left = r->left < with->left ? r->left : with->left;
    r->top = r->top < with->top ? r->top : with->top;
    r->right = r->right > with->right ? r->right : with->right;
    r->bottom = r->bottom > with->bottom ? r->bottom : with->bottom;
}

/* Two places become one when that costs little. The sides are put on multiples of three, where trytes begin. */
void damage(const struct rect *part)
{
    struct rect r = *part;
    struct rect screen;
    int best = -1;
    int least = 0;
    set_rect(&screen, 0, 0, GR_FINE_WIDTH, GR_FINE_HEIGHT);
    if (!cut(&r, &screen)) {
        return;
    }
    r.left -= r.left % 3;
    r.right += (3 - r.right % 3) % 3;
    for (int i = 0; i < damage_count; i++) {
        struct rect both = damages[i];
        int more;
        join(&both, &r);
        more = area_of(&both) - area_of(&damages[i]) - area_of(&r);
        if (best < 0 || more < least) {
            best = i;
            least = more;
        }
    }
    if (best >= 0 && (least <= 600 || damage_count == MOST_DAMAGE)) {
        join(&r, &damages[best]);
        damages[best] = damages[--damage_count];
        damage(&r);                    /* now it may join another one */
        return;
    }
    damages[damage_count++] = r;
}

/* What `old` covers and `now` does not */
static void damage_rest(const struct rect *old, const struct rect *now)
{
    struct rect common = *old;
    struct rect r;
    if (!cut(&common, now)) {
        damage(old);
        return;
    }
    r = *old;
    r.bottom = common.top;
    damage(&r);
    r = *old;
    r.top = common.bottom;
    damage(&r);
    r = common;
    r.left = old->left;
    r.right = common.left;
    damage(&r);
    r = common;
    r.left = common.right;
    r.right = old->right;
    damage(&r);
}

void window_part(struct window *w, int x, int y, int width, int height)
{
    struct rect r;
    if (w->state == SMALL) {
        return;
    }
    set_rect(&r, w->inner.left + x, w->inner.top + y, width, height);
    if (cut(&r, &w->inner)) {
        damage(&r);
    }
}

/* What is in this part of the window goes up by so many pixels (down when `by` is negative), and only the strip that
   comes into view is painted. The program has already scrolled: it calls this instead of window_part(). */
void window_scroll(struct window *w, int x, int y, int width, int height, int by)
{
    struct rect r;
    struct rect screen;
    struct rect old[MOST_DAMAGE];
    int far = by < 0 ? -by : by;
    int count = damage_count;
    set_rect(&r, w->inner.left + x, w->inner.top + y, width, height);
    set_rect(&screen, 0, 0, GR_FINE_WIDTH, GR_FINE_HEIGHT);
    if (w != active() || frozen || far > height / 2 || !cut(&r, &w->inner) || r.right > screen.right || r.bottom > screen.bottom
        || r.left < 0 || r.top < 0 || !dos_picture()) {
        window_part(w, x, y, width, height);           /* not all of it is on the screen, or copying does not pay */
        return;
    }
    memcpy(old, damages, sizeof(old));
    damage_count = 0;
    for (int i = 0; i < count; i++) {  /* what was not painted yet moves along */
        struct rect moved = old[i];
        if (cut(&moved, &r)) {
            moved.top -= by;
            moved.bottom -= by;
            if (cut(&moved, &r)) {
                damage(&moved);
            }
            damage_rest(&old[i], &r);
        } else {
            damage(&old[i]);
        }
    }
    pointer_hide();
    gr_noclip();
    height = r.bottom - r.top;
    gr_copy(r.left, by > 0 ? r.top + by : r.top, r.right - r.left, height - far, r.left, by > 0 ? r.top : r.top - by);
    pointer_show();
    if (by > 0) {
        r.top = r.bottom - far;
    } else {
        r.bottom = r.top + far;
    }
    damage(&r);
}

void window_changed(struct window *w)
{
    window_part(w, 0, 0, w->width, w->height);
}

/* Title and menu bar */
static void head_changed(struct window *w)
{
    struct rect r = w->frame;
    r.bottom = w->inner.top;
    if (w->state != SMALL) {
        damage(&r);
    }
}

void window_frame(struct window *w)
{
    if (w->state != SMALL) {
        damage_rest(&w->frame, &w->inner);
    }
}

/* --- painting ------------------------------------------------------------------------------------------------------ */

static void paint_mark(int x, int y, int part, int large)
{
    switch (part) {
    case IN_BOX:
        for (int i = 0; i < 3; i++) {
            d_fill(x + 5, y + 5 + 3 * i, 8, 2, C_INK);
        }
        break;
    case IN_SMALL:
        d_fill(x + 5, y + 11, 7, 2, C_INK);
        break;
    case IN_LARGE:
        if (large) {
            d_box(x + 7, y + 4, 7, 6, C_INK);
            d_fill(x + 7, y + 4, 7, 2, C_INK);
            d_fill(x + 4, y + 7, 7, 7, C_FACE);
            d_box(x + 4, y + 7, 7, 6, C_INK);
            d_fill(x + 4, y + 7, 7, 2, C_INK);
        } else {
            d_box(x + 4, y + 4, 10, 9, C_INK);
            d_fill(x + 4, y + 4, 10, 2, C_INK);
        }
        break;
    case IN_CLOSE:
        for (int i = 0; i < 2; i++) {
            d_line(x + 5 + i, y + 5, x + 11 + i, y + 11, C_INK);
            d_line(x + 11 + i, y + 5, x + 5 + i, y + 11, C_INK);
        }
        break;
    }
}

static void paint_button(struct window *w, int x, int part)
{
    int down = w == down_window && part == down_part;
    d_button(x, BORDER, TITLE, TITLE, down);
    paint_mark(x + down, BORDER + down, part, w->state == LARGE);
}

static void paint_frame(struct window *w)
{
    int width = w->frame.right - w->frame.left;
    int height = w->frame.bottom - w->frame.top;
    int is_dialog = __trit(w->flags, 1) == 1;
    int has_focus = w == active() || w->open_menu > 0;
    int from = BORDER + (is_dialog ? 0 : TITLE);
    int can_size = __trit(w->flags, 0) == 1 && !is_dialog;
    int to = width - BORDER - (is_dialog ? 1 : can_size ? 3 : 2) * TITLE;
    d_box(0, 0, width, height, C_INK);
    d_fill(1, 1, width - 2, 1, C_LIGHT);
    d_fill(1, 2, 1, height - 3, C_LIGHT);
    d_fill(2, 2, width - 4, 1, C_FACE);
    d_fill(2, 3, 1, height - 5, C_FACE);
    d_fill(2, height - 2, width - 3, 1, C_SHADE);
    d_fill(width - 2, 2, 1, height - 4, C_SHADE);
    d_fill(2, height - 3, width - 4, 1, C_FACE);
    d_fill(width - 3, 3, 1, height - 6, C_FACE);
    if (is_visible(0, 0, width, BORDER + TITLE + 1)) {
        d_fill(from, BORDER, to - from, TITLE, has_focus ? C_TITLE : C_IDLE);
        d_limit(from, BORDER, to - from - 3, TITLE);
        d_bold(from + 6, BORDER + 3, w->title, has_focus ? C_LIGHT : C_INK);
        d_free();
        if (!is_dialog) {
            paint_button(w, BORDER, IN_BOX);
            paint_button(w, to, IN_SMALL);
            if (can_size) {
                paint_button(w, to + TITLE, IN_LARGE);
            }
        }
        paint_button(w, width - BORDER - TITLE, IN_CLOSE);
        d_fill(BORDER, BORDER + TITLE, width - 2 * BORDER, 1, C_INK);
    }
    if (w->menus) {
        menu_bar_paint(w);
    }
}

static int covers(const struct rect *r, const struct rect *part)
{
    return part->left >= r->left && part->right <= r->right && part->top >= r->top && part->bottom <= r->bottom;
}

static void paint_window(struct window *w, const struct rect *part)
{
    screen_open(part);
    if (!covers(&w->inner, part) && __trit(w->flags, 2) != 1) {
        screen_limit(&w->frame);
        paint_frame(w);
    }
    if (screen_limit(&w->inner)) {
        if (w->paper != GR_NONE) {
            d_fill(0, 0, w->width, w->height, w->paper);
        }
        send(w, W_PAINT, 0, 0);
        controls_paint(w);
    }
    screen_shut();
}

/* The windows from number `level` down to the desktop share this part of the screen. */
static void paint_part(const struct rect *part, int level)
{
    struct rect mine = *part;
    struct rect r;
    while (level >= 0) {
        mine = *part;
        if (cut(&mine, &order[level]->frame)) {
            break;
        }
        level--;
    }
    if (level < 0) {
        screen_open(part);
        desktop_paint(part);
        screen_shut();
        return;
    }
    paint_window(order[level], &mine);
    r = *part;                         /* above, below, to the left and to the right of it */
    r.bottom = mine.top;
    if (r.top < r.bottom) {
        paint_part(&r, level - 1);
    }
    r = *part;
    r.top = mine.bottom;
    if (r.top < r.bottom) {
        paint_part(&r, level - 1);
    }
    r = mine;
    r.left = part->left;
    r.right = mine.left;
    if (r.left < r.right) {
        paint_part(&r, level - 1);
    }
    r = mine;
    r.left = mine.right;
    r.right = part->right;
    if (r.left < r.right) {
        paint_part(&r, level - 1);
    }
}

void paint(void)
{
    if (damage_count == 0 || frozen || !dos_picture()) {
        return;
    }
    while (damage_count) {
        if (!dos_picture()) {          /* a program in a terminal wants it for its own picture */
            return;
        }
        struct rect r = damages[--damage_count];
        if (r.bottom - r.top > STRIP && r.bottom - r.top <= 3 * STRIP && area_of(&r) < 45000) {
            struct rect strip = r;     /* in strips that fit into the hidden rows, so that a clock does not flicker */
            for (strip.top = r.top; strip.top < r.bottom; strip.top += STRIP) {
                strip.bottom = strip.top + STRIP < r.bottom ? strip.top + STRIP : r.bottom;
                paint_part(&strip, shown - 1);
            }
        } else {
            paint_part(&r, shown - 1);
        }
    }
    pointer_show();
}

/* --- size and place -------------------------------------------------------------------------------------------------- */

static void measure(struct window *w)
{
    w->inner = w->frame;
    if (__trit(w->flags, 2) != 1) {
        w->inner.left += BORDER;
        w->inner.right -= BORDER;
        w->inner.top += BORDER + TITLE + 1 + (w->menus ? BAR : 0);
        w->inner.bottom -= BORDER;
    }
    w->width = w->inner.right - w->inner.left;
    w->height = w->inner.bottom - w->inner.top;
}

/* x and width become multiples of 3. Some of the title always stays on the screen. */
void window_place(struct window *w, int x, int y, int width, int height)
{
    struct rect old = w->frame;
    int moved_only = width == old.right - old.left && height == old.bottom - old.top;
    x = x < 48 - width ? 48 - width : x > GR_FINE_WIDTH - 48 ? GR_FINE_WIDTH - 48 : x;
    y = y < 0 ? 0 : y > GR_FINE_HEIGHT - 24 ? GR_FINE_HEIGHT - 24 : y;
    x = (x + 648) / 3 * 3 - 648;
    width = (width + 2) / 3 * 3;
    if (moved_only && x == old.left && y == old.top) {
        return;
    }
    if (w->state != SMALL && w == active() && moved_only && old.left >= 0 && old.right <= GR_FINE_WIDTH
        && old.bottom <= GR_FINE_HEIGHT && x >= 0 && x + width <= GR_FINE_WIDTH && y + height <= GR_FINE_HEIGHT) {
        paint();                       /* what is on the screen is complete now, so it can be moved as it is */
        if (damage_count == 0) {
            pointer_hide();
            gr_noclip();
            gr_copy(old.left, old.top, width, height, x, y);
            set_rect(&w->frame, x, y, width, height);
            measure(w);
            damage_rest(&old, &w->frame);
            return;
        }
    }
    set_rect(&w->frame, x, y, width, height);
    measure(w);
    if (w->state != SMALL) {
        damage_rest(&old, &w->frame);
        damage(&w->frame);
    }
    if (!moved_only) {
        send(w, W_SIZE, 0, 0);
    }
}

void window_center(struct window *w)
{
    int width = w->frame.right - w->frame.left;
    int height = w->frame.bottom - w->frame.top;
    window_place(w, (GR_FINE_WIDTH - width) / 2, (GR_FINE_HEIGHT - height) * 2 / 5, width, height);
}

/* --- the pile ----------------------------------------------------------------------------------------------------------- */

static void take_out(struct window *w)
{
    int i = 0;
    while (i < shown && order[i] != w) {
        i++;
    }
    if (i == shown) {
        return;
    }
    shown--;
    for (; i < shown; i++) {
        order[i] = order[i + 1];
    }
}

/* After every change of the pile: the one that was on top and the one that is there now look different. */
static void top_changed(struct window *before)
{
    struct window *now = active();
    if (before != now) {
        int is_menu = before && __trit(before->flags, 2) == 1 || now && __trit(now->flags, 2) == 1;
        if (before && before->used && before->state != SMALL) {
            if (!is_menu) {            /* a window keeps its look while its menu is open */
                head_changed(before);
            }
            send(before, W_FOCUS, 0, 0);
        }
        if (now) {
            if (!is_menu) {
                head_changed(now);
            }
            send(now, W_FOCUS, 1, 0);
        }
    }
    terminals_focus();
}

void window_raise(struct window *w)
{
    struct window *before = active();
    if (w == before) {
        return;
    }
    if (w->state == SMALL) {
        w->state = w->was_large ? LARGE : NORMAL;
        desktop_icon(w);
        damage(&w->frame);
    } else {
        int at = 0;
        while (at < shown - 1 && order[at] != w) {
            at++;
        }
        for (int i = at + 1; i < shown; i++) {         /* only what the others have covered is new */
            struct rect r = order[i]->frame;
            if (cut(&r, &w->frame)) {
                damage(&r);
            }
        }
    }
    take_out(w);
    order[shown++] = w;
    top_changed(before);
}

void window_next(int step)
{
    struct window *before = active();
    if (dialog_on_top()) {
        return;
    }
    if (shown < 2) {                   /* bring back one of those that are small */
        for (int i = 0; i < MOST_WINDOWS; i++) {
            if (windows[i].used && windows[i].state == SMALL) {
                window_raise(&windows[i]);
                return;
            }
        }
        return;
    }
    if (step > 0) {
        window_raise(order[0]);
        return;
    }
    for (int i = shown - 1; i > 0; i--) {
        order[i] = order[i - 1];
    }
    order[0] = before;
    damage(&before->frame);
    top_changed(before);
}

void window_state(struct window *w, int state)
{
    struct window *before = active();
    struct rect n;
    if (state == w->state || __trit(w->flags, 1) == 1 || state == LARGE && __trit(w->flags, 0) != 1) {
        return;
    }
    if (state == SMALL) {
        int place = 0;
        for (int i = 0; i < MOST_WINDOWS; i++) {
            if (windows[i].used && windows[i].state == SMALL && windows[i].place == place) {
                place++;
                i = -1;                /* this place is taken: look at all of them again */
            }
        }
        w->was_large = w->state == LARGE;
        w->state = SMALL;
        w->place = place;
        damage(&w->frame);
        desktop_icon(w);
        take_out(w);
        top_changed(before);
        return;
    }
    if (w->state == SMALL) {
        window_raise(w);
        if (w->state == state) {
            return;
        }
    }
    if (state == LARGE) {
        w->normal = w->frame;
        w->state = state;
        set_rect(&n, 0, 0, GR_FINE_WIDTH, GR_FINE_HEIGHT);
        if (w->most_width) {           /* a terminal has no use for more */
            n.right = w->most_width + 2 * BORDER;
            n.bottom = w->most_height + w->inner.top - w->frame.top + BORDER;
            n.left = w->frame.left + n.right > GR_FINE_WIDTH ? GR_FINE_WIDTH - n.right : w->frame.left < 0 ? 0 : w->frame.left;
            n.top = w->frame.top + n.bottom > GR_FINE_HEIGHT ? GR_FINE_HEIGHT - n.bottom : w->frame.top;
        }
        window_place(w, n.left, n.top, n.right, n.bottom);
    } else {
        n = w->normal;
        w->state = state;
        window_place(w, n.left, n.top, n.right - n.left, n.bottom - n.top);
    }
}

/* --- opening and closing --------------------------------------------------------------------------------------------------- */

/* width and height are those of the area. Every new window lies a little to the right of and below the one before. */
struct window *window_open(const char *title, int icon, int flags, int width, int height, window_function run, void *data)
{
    static int step;
    struct window *w = windows;
    struct window *before = active();
    int place;
    while (w < windows + MOST_WINDOWS && w->used) {
        w++;
    }
    if (w == windows + MOST_WINDOWS) {
        return NULL;
    }
    if (w >= windows + MOST_WINDOWS - 5 && __trit(flags, 1) != 1 && __trit(flags, 2) != 1) {   /* the rest is for questions */
        message(I_NOTICE, "Too many windows", "There is no room for another window. Close one of them first.", "&OK");
        return NULL;
    }
    memset(w, 0, sizeof(struct window));
    w->used = 1;
    w->run = run;
    w->data = data;
    w->icon = icon;
    w->flags = flags;
    w->paper = C_FACE;
    w->focus = -1;
    w->least_width = 120;
    w->least_height = 40;
    strlcpy(w->title, title, sizeof(w->title));
    width = (width + 2) / 3 * 3;
    if (__trit(flags, 2) != 1) {
        width += 2 * BORDER;
        height += 2 * BORDER + TITLE + 1;
    }
    place = 24 + 24 * step;
    step = step == 5 ? 0 : step + 1;
    set_rect(&w->frame, place + width > GR_FINE_WIDTH ? (GR_FINE_WIDTH - width) / 6 * 3 : place,
             place + height > GR_FINE_HEIGHT ? (GR_FINE_HEIGHT - height) / 2 : place, width, height);
    if (w->frame.left < 0) {
        w->frame.right -= w->frame.left;
        w->frame.left = 0;
    }
    if (w->frame.top < 0) {
        w->frame.bottom -= w->frame.top;
        w->frame.top = 0;
    }
    measure(w);
    order[shown++] = w;
    damage(&w->frame);
    top_changed(before);
    return w;
}

void window_menus(struct window *w, const struct menu *menus)
{
    w->menus = menus;                  /* the frame grows, so that the area keeps its size */
    w->frame.bottom += BAR;
    if (w->frame.bottom > GR_FINE_HEIGHT && w->frame.top >= BAR) {
        w->frame.top -= BAR;
        w->frame.bottom -= BAR;
    }
    measure(w);
    damage(&w->frame);
}

void window_title(struct window *w, const char *title)
{
    if (strcmp(w->title, title) != 0) {
        strlcpy(w->title, title, sizeof(w->title));
        head_changed(w);
        if (w->state == SMALL) {
            desktop_icon(w);
        }
    }
}

void window_drop(struct window *w)
{
    struct window *before = active();
    if (w->state == SMALL) {
        desktop_icon(w);
    } else {
        damage(&w->frame);
    }
    take_out(w);
    w->used = 0;
    send(w, W_GONE, 0, 0);
    top_changed(before == w ? NULL : before);
}

int window_close(struct window *w)
{
    if (__trit(w->flags, 1) != 1 && dialog_on_top() || send(w, W_CLOSE, 0, 0)) {
        return 0;
    }
    if (w->used) {
        window_drop(w);
    }
    return 1;
}

/* --- the mouse on the frame ---------------------------------------------------------------------------------------------------- */

#define CORNER 15

int part_at(struct window *w, int x, int y)
{
    int width = w->frame.right - w->frame.left;
    int height = w->frame.bottom - w->frame.top;
    int is_dialog = __trit(w->flags, 1) == 1;
    x -= w->frame.left;
    y -= w->frame.top;
    if (inside(&w->inner, x + w->frame.left, y + w->frame.top)) {
        return IN_AREA;
    }
    if (x < BORDER || x >= width - BORDER || y < BORDER || y >= height - BORDER) {
        int edges = 0;
        if (__trit(w->flags, 0) != 1 || w->state == LARGE) {
            return IN_FRAME;
        }
        edges += x < BORDER || x < CORNER && (y < BORDER || y >= height - BORDER) ? EDGE_LEFT : 0;
        edges += x >= width - BORDER || x >= width - CORNER && (y < BORDER || y >= height - BORDER) ? EDGE_RIGHT : 0;
        edges += y < BORDER || y < CORNER && (x < BORDER || x >= width - BORDER) ? EDGE_TOP : 0;
        edges += y >= height - BORDER || y >= height - CORNER && (x < BORDER || x >= width - BORDER) ? EDGE_BOTTOM : 0;
        return edges;
    }
    if (y < BORDER + TITLE) {
        int from_right = (width - BORDER - 1 - x) / TITLE;
        if (from_right == 0) {
            return IN_CLOSE;
        }
        if (is_dialog) {
            return IN_TITLE;
        }
        if (from_right > 0 && __trit(w->flags, 0) != 1) {
            from_right++;              /* a window of a fixed size has no button for a large one */
        }
        return from_right == 1 ? IN_LARGE : from_right == 2 ? IN_SMALL : x < BORDER + TITLE ? IN_BOX : IN_TITLE;
    }
    return w->menus ? IN_BAR : IN_FRAME;
}

/* The button looks pressed as long as the pointer is over it. */
int window_press(struct window *w, int part)
{
    struct event e;
    down_window = w;
    down_part = part;
    head_changed(w);
    do {
        int now;
        next_event(&e);
        now = window_at(e.x, e.y) == w && part_at(w, e.x, e.y) == part ? part : 0;
        if (now != down_part) {
            down_part = now;
            head_changed(w);
        }
    } while (e.kind != E_UP && !leaving && w->used);
    part = down_part;
    down_part = 0;
    down_window = NULL;
    head_changed(w);
    return part && !leaving && w->used;
}

static void show_outline(const struct rect *r, int step)
{
    if (dos_picture()) {
        pointer_hide();
        outline(r, step);
        pointer_show();
    }
}

static void stretch(struct window *w, struct rect *r, int edges, int dx, int dy)
{
    int least_width = w->least_width + 2 * BORDER;
    int least_height = w->least_height + w->inner.top - w->frame.top + BORDER;
    dx = (dx + 648) / 3 * 3 - 648;
    *r = w->frame;
    if (edges == 0) {
        r->left += dx;
        r->right += dx;
        dy = r->top + dy < 0 ? -r->top : dy;
        r->top += dy;
        r->bottom += dy;
        return;
    }
    if (w->most_width) {               /* not larger than it can use */
        int more_x = w->most_width - w->width;
        int more_y = w->most_height - w->height;
        dx = __trit(edges, 0) == 1 ? dx > more_x ? more_x : dx : dx < -more_x ? -more_x : dx;
        dy = __trit(edges, 1) == 1 ? dy > more_y ? more_y : dy : dy < -more_y ? -more_y : dy;
    }
    if (__trit(edges, 0) == 1) {
        r->right = r->right + dx < r->left + least_width ? r->left + least_width : r->right + dx;
    }
    if (__trit(edges, 1) == 1) {
        r->bottom = r->bottom + dy < r->top + least_height ? r->top + least_height : r->bottom + dy;
    }
    if (__trit(edges, 2) == 1) {
        r->left = r->left + dx > r->right - least_width ? r->right - least_width : r->left + dx;
    }
    if (__trit(edges, 3) == 1) {
        r->top = r->top + dy > r->bottom - least_height ? r->bottom - least_height : r->top + dy;
        r->top = r->top < 0 ? 0 : r->top;
    }
}

/* While the button is held only a frame moves; the window follows when it is let go. With keys, the arrows do it. */
static void follow(struct window *w, int edges, int by_keys)
{
    struct rect r = w->frame;
    struct rect now;
    struct event e;
    int from_x = mouse_x;
    int from_y = mouse_y;
    int dx = 0;
    int dy = 0;
    int done = 0;
    int moved = by_keys;
    paint();
    frozen = 1;
    if (by_keys) {
        show_outline(&r, 1);
    }
    while (!done && !leaving) {
        next_event(&e);
        if (e.kind == E_KEY) {
            int far = HAS_CTRL(e.key) || HAS_SHIFT(e.key) ? 30 : 6;
            switch (KEY_CODE(e.key)) {
            case KEY_LEFT:  dx -= far; break;
            case KEY_RIGHT: dx += far; break;
            case KEY_UP:    dy -= far; break;
            case KEY_DOWN:  dy += far; break;
            case KEY_ENTER: done = 1; break;
            case KEY_ESC:   done = -1; break;
            }
        } else if (e.kind == E_UP || by_keys && e.kind == E_DOWN) {
            done = 1;
        }
        if (!by_keys && e.kind != E_KEY) {     /* also with the button: a quick hand is there before we have looked */
            dx = e.x - from_x;
            dy = e.y - from_y;
        }
        stretch(w, &now, edges, dx, dy);
        if (memcmp(&now, &r, sizeof(struct rect)) != 0) {
            if (moved) {
                show_outline(&r, -1);
            }
            r = now;
            moved = 1;
            show_outline(&r, 1);
        }
    }
    if (moved) {
        show_outline(&r, -1);
    }
    frozen = 0;
    if (done > 0 && moved && w->used) {
        window_place(w, r.left, r.top, r.right - r.left, r.bottom - r.top);
    }
}

void window_drag(struct window *w, int edges)
{
    follow(w, edges, 0);
}

void window_by_keys(struct window *w, int sizing)
{
    if (w->state == NORMAL && (!sizing || __trit(w->flags, 0) == 1)) {
        follow(w, sizing ? EDGE_RIGHT + EDGE_BOTTOM : 0, 1);
    }
}

/* Side by side in rows of up to three, or one behind the other with all titles visible. Windows with a fixed size keep it. */
void windows_arrange(int beside)
{
    int across = shown > 4 ? 3 : shown > 1 ? 2 : 1;
    int down = shown > 0 ? (shown + across - 1) / across : 1;
    if (dialog_on_top()) {
        return;
    }
    for (int i = 0; i < shown; i++) {
        struct window *w = order[i];
        int here = i / across == down - 1 ? shown - across * (down - 1) : across;      /* the last row may be shorter */
        int x = i % across * GR_FINE_WIDTH / here / 3 * 3;
        int y = i / across * (GR_FINE_HEIGHT - 60) / down;
        int width = GR_FINE_WIDTH / here / 3 * 3;
        int height = (GR_FINE_HEIGHT - 60) / down;
        if (!beside) {
            x = y = i % 9 * 24;
            width = 408;
            height = 270;
        }
        w->state = NORMAL;
        if (__trit(w->flags, 0) != 1) {
            width = w->frame.right - w->frame.left;
            height = w->frame.bottom - w->frame.top;
        }
        window_place(w, x, y, width, height);
    }
}
