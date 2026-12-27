/* screen.c - events from keyboard and mouse, the colours, and covering parts of the screen. */
#include "edit.h"

#define KEEP_CELLS 4500                /* cells that can be covered at the same time */
#define KEEP_AREAS 6

int attr[C_COUNT];
int screen_lost;

const char *scheme_names[] = { "Night blue", "Blackboard", "Paper", "Amber" };

/* One line for each scheme: text, keyword, type, number, string, comment, directive on the background. */
static const char schemes[4][8] = {
    { DARKBLUE, WHITE,  YELLOW, LIGHTGREEN, PINK,   LIGHTCYAN, GREY,      ORANGE },
    { BLACK,    WHITE,  YELLOW, LIGHTGREEN, PINK,   LIGHTCYAN, GREY,      ORANGE },
    { WHITE,    BLACK,  BLUE,   DARKCYAN,   PURPLE, DARKRED,   DARKGREEN, RED    },
    { BLACK,    ORANGE, YELLOW, YELLOW,     CREAM,  CREAM,     OLIVE,     WHITE  }
};

void set_scheme(int scheme)
{
    const char *s = schemes[scheme];
    int back = s[0];
    for (int i = C_TEXT; i <= C_DIRECTIVE; i++) {
        attr[i] = ATTR(s[i + 1], back);
    }
    attr[C_SELECTED] = ATTR(BLACK, scheme == 3 ? ORANGE : LIGHTCYAN);
    attr[C_MATCH] = ATTR(BLACK, YELLOW);
    attr[C_ERROR] = ATTR(WHITE, RED);
    attr[C_STOP] = ATTR(WHITE, DARKRED);
    attr[C_RUNNING] = ATTR(BLACK, scheme == 2 ? YELLOW : LIGHTGREEN);
    attr[C_FRAME] = ATTR(scheme == 2 ? DARKBLUE : GREY, back);
    attr[C_TITLE] = ATTR(scheme == 2 ? DARKBLUE : GREY, back);
    attr[C_ACTIVE] = scheme == 2 ? ATTR(WHITE, DARKBLUE) : ATTR(BLACK, scheme == 3 ? ORANGE : GREY);
    attr[C_SCROLL] = scheme == 3 ? ATTR(OLIVE, BLACK) : ATTR(BLACK, GREY);
    attr[C_MENU] = ATTR(BLACK, GREY);
    attr[C_MENU_KEY] = ATTR(DARKRED, GREY);
    attr[C_MENU_ON] = ATTR(WHITE, BLACK);
    attr[C_MENU_ON_KEY] = ATTR(YELLOW, BLACK);
    attr[C_MENU_OFF] = ATTR(OLIVE, GREY);
    attr[C_MENU_ON_OFF] = ATTR(GREY, BLACK);
    attr[C_STATUS] = scheme == 3 ? ATTR(BLACK, ORANGE) : ATTR(WHITE, DARKCYAN);
    attr[C_STATUS_KEY] = scheme == 3 ? ATTR(DARKRED, ORANGE) : ATTR(YELLOW, DARKCYAN);
    attr[C_DIALOG] = ATTR(BLACK, GREY);
    attr[C_DIALOG_KEY] = ATTR(DARKRED, GREY);
    attr[C_FIELD] = ATTR(WHITE, DARKBLUE);
    attr[C_BUTTON] = ATTR(BLACK, GREY);
    attr[C_BUTTON_ON] = ATTR(WHITE, BLACK);
    attr[C_SHADOW] = ATTR(GREY, BLACK);
}

/* --- events --- */

static struct mouse mouse;             /* what the mouse did last */
static int pressed;                    /* the left button is down */
static int press_time;
static int repeat_time;
static int press_col;
static int press_row;
static int alt_down;                   /* Alt is held and nothing else was pressed so far */

static void from_mouse(struct event *e, int kind)
{
    e->kind = kind;
    e->col = mouse.col;
    e->row = mouse.row;
}

static int mouse_event(struct event *e)
{
    struct mouse now;
    int down;
    int moved;
    dos_mouse(&now);
    moved = now.col != mouse.col || now.row != mouse.row;
    mouse = now;
    if (now.wheel) {
        from_mouse(e, E_WHEEL);
        e->wheel = now.wheel;
        return 1;
    }
    down = __trit(now.buttons, 0) == 1;
    if (down && !pressed) {
        int time = dos_millis();
        int twice = time - press_time < 450 && press_col == now.col && press_row == now.row;
        pressed = 1;
        press_time = twice ? 0 : time;
        press_col = now.col;
        press_row = now.row;
        repeat_time = time + 350;
        from_mouse(e, twice ? E_DOUBLE : E_DOWN);
        return 1;
    }
    if (!down && pressed) {
        pressed = 0;
        from_mouse(e, E_UP);
        return 1;
    }
    /* A held button repeats, so that scroll bars and dragging beyond the edge go on. */
    if (down && (moved || dos_millis() >= repeat_time)) {
        repeat_time = moved ? repeat_time : dos_millis() + 50;
        from_mouse(e, E_DRAG);
        return 1;
    }
    return 0;
}

/* Tapping Alt opens the menu. The kernel does not report keys like Alt, but the keyboard tells which are held. */
static int alt_tapped(void)
{
    int held;
    if (__in(46) != con.page - 1594323) {                  /* another screen is visible */
        alt_down = 2;                  /* Alt and F1 brought us here or away, that is no tap */
        return 0;
    }
    held = __in(29) >= MOD_ALT / 2 + 1;
    if (held) {
        if (alt_down == 0) {
            alt_down = 1;
        }
        return 0;
    }
    held = alt_down == 1;
    alt_down = 0;
    return held;
}

int event_waiting(void)
{
    return con_keyready();
}

static void from_key(struct event *e, int key)
{
    int mods = KEY_MODS(key);
    e->kind = E_KEY;
    e->code = KEY_CODE(key);
    e->ch = KEY_CHAR(key);
    e->shift = __trit(mods, 0) == 1;
    e->ctrl = __trit(mods, 1) == 1;
    e->alt = __trit(mods, 2) == 1;
    alt_down = 2;
}

int seen_cols;                         /* what the window has. con.cols and con.rows may be more */
int seen_rows;

/* In a window of DESK the size may change at any time. Less than the frame and the menu need is not used. */
int follow_size(void)
{
    struct coninfo now;
    dos_coninfo(&now);
    seen_cols = now.cols;
    seen_rows = now.rows;
    now.cols = now.cols < 40 ? 40 : now.cols;
    now.rows = now.rows < 12 ? 12 : now.rows;
    if (now.cols == con.cols && now.rows == con.rows) {
        return 0;
    }
    con.cols = now.cols;
    con.rows = now.rows;
    return 1;
}

void next_event(struct event *e)
{
    int in_window = con.console > 2;
    memset(e, 0, sizeof(struct event));
    for (;;) {
        if (con_keyready()) {
            from_key(e, con_key());
            return;
        }
        if (mouse_event(e)) {
            return;
        }
        if (alt_tapped()) {
            e->kind = E_ALT;
            return;
        }
        if (in_window && covered == 0 && follow_size()) {
            e->kind = E_SIZE;
            return;
        }
        if (!idle_work()) {
            if (in_window && !pressed) {
                int key = dos_readkey(KEY_OR_MOUSE);       /* sleeps until there is news, 0 for the mouse or a new size */
                if (key > 0) {
                    from_key(e, key);
                    return;
                }
            } else {
                dos_sleep(10);         /* here a tap on Alt opens the menu, and nobody tells us about it */
            }
        }
    }
}

/* --- covering --- */

static int kept[KEEP_CELLS];
static int kept_used;
static int areas[KEEP_AREAS][5];       /* col, row, width, height, place in kept or -1 */
int covered;

int cover(int col, int row, int width, int height)
{
    int *area = areas[covered++];
    if (col + width > con.cols) {
        width = con.cols - col;
    }
    if (row + height > con.rows) {
        height = con.rows - row;
    }
    area[0] = col;
    area[1] = row;
    area[2] = width;
    area[3] = height;
    area[4] = -1;
    if (kept_used + width * height > KEEP_CELLS) {
        return 0;
    }
    area[4] = kept_used;
    for (int i = 0; i < height; i++) {
        memcpy(kept + kept_used, con_cell(col, row + i), 2 * width);
        kept_used += width;
    }
    return 1;
}

void uncover(void)
{
    int *area = areas[--covered];
    int *from;
    if (area[4] < 0) {
        screen_lost = 1;
        return;
    }
    kept_used = area[4];
    from = kept + kept_used;
    for (int i = 0; i < area[3]; i++) {
        memcpy(con_cell(area[0], area[1] + i), from, 2 * area[2]);
        from += area[2];
    }
}

/* Covers the place, then draws a frame with a shadow. */
void draw_box(int col, int row, int width, int height, const char *title, int kind)
{
    int a = attr[C_DIALOG];
    cover(col, row, width + 2, height + 1);
    con_fill(col, row, width, height, ' ', a);
    con_box(col, row, width, height, kind, a);
    if (title) {
        int length = strlen(title) < width - 4 ? strlen(title) : width - 4;
        int at = col + (width - length) / 2;
        con_put(at - 1, row, ' ', a);
        con_field(at, row, length, title, a);
        con_put(at + length, row, ' ', a);
    }
    /* A box as wide as the screen gets no shadow: it would only darken the last row. */
    for (int i = row + 1; i <= row + height && i < con.rows && width + 2 <= con.cols; i++) {
        int from = i == row + height ? col + 2 : col + width;
        int to = col + width + 2;
        if (to > con.cols) {
            to = con.cols;
        }
        if (from < to) {
            con_paint(from, i, to - from, 1, attr[C_SHADOW]);
        }
    }
}

void open_box(int width, int height, const char *title, int *col, int *row)
{
    *col = seen_cols > width ? (seen_cols - width) / 2 : 0;
    *row = seen_rows > height ? (seen_rows - height) / 2 : 0;
    draw_box(*col, *row, width, height, title, BOX_SINGLE);
}

/* --- labels --- */

int put_label(int col, int row, const char *text, int colour, int key_colour)
{
    while (*text) {
        int a = attr[colour];
        if (*text == '&' && text[1]) {
            text++;
            a = attr[key_colour];
        }
        con_put(col++, row, *text++, a);
    }
    return col;
}

int label_key(const char *text)
{
    while (*text) {
        if (*text++ == '&') {
            return toupper(*text);
        }
    }
    return 0;
}

int label_width(const char *text)
{
    int width = 0;
    while (*text) {
        if (*text++ != '&') {
            width++;
        }
    }
    return width;
}
