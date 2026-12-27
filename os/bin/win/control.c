/* control.c - the things inside a window that the user works with. A window has an array of them. They draw themselves,
   take the mouse and the keys, and tell their window with W_COMMAND what has happened. A window may be closed by that,
   so after send() nothing here touches the control again. */
#include "win.h"

#define ROW 14                         /* height of a row of a list */

static struct window *held_window;     /* the mouse button went down on ... */
static struct control *held;           /* ... this control, and is still down */
static int held_over;                  /* and the pointer is still over it */

struct control *asked_list;

struct control *control_of(struct window *w, int id)
{
    for (int i = 0; i < w->count; i++) {
        if (w->controls[i].id == id) {
            return &w->controls[i];
        }
    }
    return NULL;
}

void control_changed(struct window *w, struct control *c)
{
    window_part(w, c->x - 3, c->y - 3, c->width + 6, c->height + 6);
}

/* Some kinds never have the keys. */
static int takes_keys(struct control *c)
{
    return !c->off && c->kind != C_LABEL && c->kind != C_GROUP && c->kind != C_SCROLL;
}

void focus_at(struct window *w, int number)
{
    if (number != w->focus) {
        if (w->focus >= 0) {
            control_changed(w, &w->controls[w->focus]);
        }
        w->focus = number;
        if (number >= 0) {
            control_changed(w, &w->controls[number]);
        }
    }
}

void control_focus(struct window *w, int id)
{
    struct control *c = control_of(w, id);
    if (c) {
        focus_at(w, c - w->controls);
    }
}

void window_controls(struct window *w, struct control *controls, int count)
{
    w->controls = controls;
    w->count = count;
    w->focus = -1;
    for (int i = 0; i < count && w->focus < 0; i++) {
        if (takes_keys(&controls[i])) {
            w->focus = i;
        }
    }
    window_changed(w);
}

void controls_count(struct window *w, int count)
{
    int before = w->focus;
    w->count = count;
    if (before >= 0 && before < count && takes_keys(&w->controls[before])) {
        return;
    }
    w->focus = -1;
    for (int i = 0; i < count && w->focus < 0; i++) {
        if (takes_keys(&w->controls[i])) {
            focus_at(w, i);
        }
    }
}

void controls_forget(struct window *w)
{
    if (held_window == w) {
        held = NULL;
    }
}

/* --- scroll bars ------------------------------------------------------------------------------------------------------ */

static void measure_thumb(const struct scroll *s, int *start, int *size)
{
    int track = s->length - 2 * SCROLL_WIDTH;
    *size = s->last > 0 ? track * s->page / (s->last + s->page) : track;
    *size = *size < 12 ? 12 : *size;
    *start = SCROLL_WIDTH + (s->last > 0 ? (track - *size) * s->place / s->last : 0);
}

/* down: it goes from top to bottom, else from left to right */
void scroll_paint(const struct scroll *s)
{
    int start;
    int size;
    int width = s->down ? SCROLL_WIDTH : s->length;
    int height = s->down ? s->length : SCROLL_WIDTH;
    int ink = s->last > 0 ? C_INK : C_SHADE;
    if (!is_visible(s->x, s->y, width, height)) {
        return;
    }
    d_fill(s->x, s->y, width, height, C_SOFT);
    d_box(s->x, s->y, width, height, C_INK);
    d_button(s->x, s->y, SCROLL_WIDTH, SCROLL_WIDTH, 0);
    d_button(s->x + width - SCROLL_WIDTH, s->y + height - SCROLL_WIDTH, SCROLL_WIDTH, SCROLL_WIDTH, 0);
    for (int i = 0; i < 4; i++) {      /* two triangles */
        if (s->down) {
            d_fill(s->x + 7 - i, s->y + 5 + i, 2 * i + 1, 1, ink);
            d_fill(s->x + 7 - i, s->y + height - 6 - i, 2 * i + 1, 1, ink);
        } else {
            d_fill(s->x + 5 + i, s->y + 7 - i, 1, 2 * i + 1, ink);
            d_fill(s->x + width - 6 - i, s->y + 7 - i, 1, 2 * i + 1, ink);
        }
    }
    if (s->last > 0 && s->length > 2 * SCROLL_WIDTH + 12) {
        measure_thumb(s, &start, &size);
        if (s->down) {
            d_button(s->x, s->y + start, SCROLL_WIDTH, size, 0);
        } else {
            d_button(s->x + start, s->y, size, SCROLL_WIDTH, 0);
        }
    }
}

/* One mouse event for a scroll bar. Its arrows go one step, the track beside the thumb a page, the thumb follows. */
int scroll_mouse(const struct scroll *s, int what, int x, int y, int step)
{
    static int holds;                  /* 0 nothing, -1 and 1 arrows, -2 and 2 the track, 3 the thumb */
    static int grip;
    int along = s->down ? y - s->y : x - s->x;
    int across = s->down ? x - s->x : y - s->y;
    int place = s->place;
    int start;
    int size;
    int over;
    if (what == W_UP) {
        over = holds;
        holds = 0;
        return over ? place : -1;
    }
    measure_thumb(s, &start, &size);
    over = across < 0 || across >= SCROLL_WIDTH || along < 0 || along >= s->length ? 0
         : along < SCROLL_WIDTH ? -1 : along >= s->length - SCROLL_WIDTH ? 1
         : along < start ? -2 : along >= start + size ? 2 : 3;
    if (what == W_DOWN || what == W_DOUBLE) {
        holds = over;
        grip = along - start;
        if (over == 0) {
            return -1;
        }
        repeating = over != 3;
    } else if (what != W_DRAG || holds == 0) {
        return -1;
    }
    if (s->last <= 0) {
        return 0;
    }
    if (holds == 3) {
        int room = s->length - 2 * SCROLL_WIDTH - size;
        place = room > 0 ? ((along - grip - SCROLL_WIDTH) * s->last + room / 2) / room : 0;
    } else if (over == holds) {
        place += holds == -1 ? -step : holds == 1 ? step : holds == -2 ? -s->page : s->page;
    }
    return place < 0 ? 0 : place > s->last ? s->last : place;
}

/* --- lists ---------------------------------------------------------------------------------------------------------------- */

static int rows_of(struct control *c)
{
    return (c->height - 4) / ROW;
}

static void list_scroll(struct control *c, struct scroll *s)
{
    int rows = rows_of(c);
    s->x = c->x + c->width - SCROLL_WIDTH;
    s->y = c->y;
    s->length = c->height;
    s->down = 1;
    s->place = c->top;
    s->last = c->count > rows ? c->count - rows : 0;
    s->page = rows;
}

static void row_changed(struct window *w, struct control *c, int row)
{
    if (row >= c->top && row < c->top + rows_of(c)) {
        window_part(w, c->x + 1, c->y + 2 + (row - c->top) * ROW, c->width - SCROLL_WIDTH - 1, ROW);
    }
}

static void scroll_to(struct window *w, struct control *c, int top)
{
    int last = c->count - rows_of(c);
    top = top > last ? last : top;
    top = top < 0 ? 0 : top;
    if (top != c->top) {
        int by = (top - c->top) * ROW;
        c->top = top;
        window_scroll(w, c->x + 1, c->y + 2, c->width - SCROLL_WIDTH - 1, rows_of(c) * ROW, by);
        window_part(w, c->x + c->width - SCROLL_WIDTH, c->y, SCROLL_WIDTH, c->height);
    }
}

void list_show(struct window *w, struct control *c, int row)
{
    int rows = rows_of(c);
    row = row >= c->count ? c->count - 1 : row < 0 && c->count ? 0 : row;
    if (row != c->value) {
        row_changed(w, c, c->value);
        c->value = row;
        row_changed(w, c, row);
    }
    if (row >= 0) {
        scroll_to(w, c, row < c->top ? row : row >= c->top + rows ? row - rows + 1 : c->top);
    }
}

static void paint_row(struct window *w, struct control *c, int row, int y, int has_focus)
{
    int picture = -1;
    asked_list = c;
    const char *text = c->row(w, row, &picture);
    int x = c->x + 4;
    int ink = C_INK;
    int column = 0;
    int right = c->x + c->width - SCROLL_WIDTH;
    if (row == c->value) {
        d_fill(c->x + 1, y, c->width - SCROLL_WIDTH - 1, ROW, has_focus ? C_TITLE : C_IDLE);
        ink = has_focus ? C_LIGHT : C_INK;
    }
    if (picture >= 0) {
        d_picture(x + 1, y + 1, &win_small[picture]);
        x += 20;
    }
    while (*text) {                    /* column by column, with a tab between them */
        char part[80];
        int length = strcspn(text, "\t");
        int next = c->tabs && text[length] ? c->tabs[column] : right;
        int most = length < sizeof(part) - 1 ? length : sizeof(part) - 1;
        memcpy(part, text, most);
        part[most] = 0;
        if (column && c->tabs[column - 1] < 0) {
            d_text(c->x - c->tabs[column - 1] - text_width(part), y + 1, part, ink);
        } else {
            d_text_in(x, y + 1, (next < 0 ? c->x - next - 50 : next == right ? right : c->x + next) - x - 3, part, ink);
        }
        text += length;
        if (*text) {
            text++;
            x = c->x + (c->tabs[column] < 0 ? 0 : c->tabs[column]);
            column++;
        }
    }
}

static void paint_list(struct window *w, struct control *c, int has_focus)
{
    struct scroll s;
    int rows = rows_of(c);
    d_box(c->x, c->y, c->width - SCROLL_WIDTH + 1, c->height, C_INK);
    d_fill(c->x + 1, c->y + 1, c->width - SCROLL_WIDTH - 1, c->height - 2, C_LIGHT);
    for (int i = 0; i < rows && c->top + i < c->count; i++) {
        int y = c->y + 2 + i * ROW;
        if (is_visible(c->x, y, c->width - SCROLL_WIDTH, ROW)) {
            paint_row(w, c, c->top + i, y, has_focus);
        }
    }
    list_scroll(c, &s);
    scroll_paint(&s);
}

static void list_choose(struct window *w, struct control *c, int row)
{
    int before = c->value;
    list_show(w, c, row);
    if (c->value != before) {
        send(w, W_COMMAND, c->id, CHOSEN);
    }
}

static int list_key(struct window *w, struct control *c, int key)
{
    int rows = rows_of(c);
    int row = c->value;
    int letter = KEY_CHAR(key);
    switch (KEY_CODE(key)) {
    case KEY_UP:   row--; break;
    case KEY_DOWN: row++; break;
    case KEY_PGUP: row -= rows - 1; break;
    case KEY_PGDN: row += rows - 1; break;
    case KEY_HOME: row = 0; break;
    case KEY_END:  row = c->count - 1; break;
    case KEY_ENTER:
        if (row >= 0) {
            send(w, W_COMMAND, c->id, TAKEN);
        }
        return 1;
    default:
        if (letter <= 32 || HAS_ALT(key) || HAS_CTRL(key)) {
            return 0;
        }
        asked_list = c;
        for (int i = 1; i <= c->count; i++) {          /* the next row that begins with it */
            int at = (row + i) % c->count;
            int picture;
            if (toupper(*c->row(w, at, &picture)) == toupper(letter)) {
                list_choose(w, c, at);
                break;
            }
        }
        return 1;
    }
    list_choose(w, c, row < 0 ? 0 : row);
    return 1;
}

static void list_mouse(struct window *w, struct control *c, int what, int x, int y)
{
    static int scrolls;
    struct scroll s;
    int top;
    int row = y < c->y + 2 ? c->top - 1 : c->top + (y - c->y - 2) / ROW;
    list_scroll(c, &s);
    if (what == W_DOWN || what == W_DOUBLE) {
        scrolls = x >= s.x;
        repeating = 1;
    }
    if (scrolls) {
        top = scroll_mouse(&s, what, x, y, 1);
        if (top >= 0) {
            scroll_to(w, c, top);
        }
        return;
    }
    if (what == W_UP || row >= c->count && what != W_DRAG) {
        return;
    }
    if (what == W_DOUBLE && row == c->value) {
        send(w, W_COMMAND, c->id, TAKEN);
        return;
    }
    list_choose(w, c, row > c->top + rows_of(c) ? c->top + rows_of(c) : row);
}

/* --- fields ------------------------------------------------------------------------------------------------------------------ */

static int width_to(const char *text, int count)
{
    char part[PATH_MAX];
    strlcpy(part, text, count + 1 < PATH_MAX ? count + 1 : PATH_MAX);
    return text_width(part);
}

void field_set(struct window *w, struct control *c, const char *text)
{
    if (text != c->text) {
        strlcpy(c->text, text, c->count);
    }
    c->caret = strlen(c->text);
    c->anchor = 0;
    c->top = 0;
    control_changed(w, c);
}

static void field_sort(struct control *c, int *first, int *last)
{
    *first = c->caret < c->anchor ? c->caret : c->anchor;
    *last = c->caret < c->anchor ? c->anchor : c->caret;
}

static void paint_field(struct control *c, int has_focus)
{
    int x = c->x + 4 - (has_focus ? c->top : 0);       /* the others show how their text begins */
    int y = c->y + (c->height - LINE) / 2;
    int first;
    int last;
    field_sort(c, &first, &last);
    d_box(c->x, c->y, c->width, c->height, C_INK);
    d_fill(c->x + 1, c->y + 1, c->width - 2, c->height - 2, c->off ? C_FACE : C_LIGHT);
    d_limit(c->x + 3, c->y + 1, c->width - 6, c->height - 2);
    if (has_focus && first != last) {
        int from = width_to(c->text, first);
        int to = width_to(c->text, last);
        d_text(x, y, c->text, C_INK);
        d_limit(c->x + 3 > x + from ? c->x + 3 : x + from, c->y + 1,
                (x + to < c->x + c->width - 3 ? x + to : c->x + c->width - 3) - (c->x + 3 > x + from ? c->x + 3 : x + from),
                c->height - 2);
        d_fill(x + from, y - 1, to - from, LINE + 2, C_TITLE);
        d_text(x, y, c->text, C_LIGHT);
    } else {
        d_text(x, y, c->text, C_INK);
        if (has_focus) {
            d_fill(x + width_to(c->text, c->caret) - 1, y - 1, 1, LINE + 1, C_INK);
        }
    }
    d_free();
}

static void field_delete(struct control *c)
{
    int first;
    int last;
    field_sort(c, &first, &last);
    memmove(c->text + first, c->text + last, strlen(c->text) - last + 1);
    c->caret = c->anchor = first;
}

static void field_insert(struct control *c, const char *text, int length)
{
    field_delete(c);
    for (int i = 0; i < length && strlen(c->text) < c->count - 1; i++) {
        if (text[i] < ' ') {
            break;                     /* only the first line of what is in the clipboard */
        }
        memmove(c->text + c->caret + 1, c->text + c->caret, strlen(c->text) - c->caret + 1);
        c->text[c->caret++] = text[i];
    }
    c->anchor = c->caret;
}

/* Ctrl+C, X, V and A. Returns 1 when it was one of them. */
static int field_clip(struct control *c, int code)
{
    int first;
    int last;
    field_sort(c, &first, &last);
    switch (code) {
    case 'C':
    case 'X':
        if (first != last && clip_set(c->text + first, last - first) && code == 'X') {
            field_delete(c);
        }
        return 1;
    case 'V':
        if (clip_text) {
            field_insert(c, clip_text, clip_length);
        }
        return 1;
    case 'A':
        c->anchor = 0;
        c->caret = strlen(c->text);
        return 1;
    }
    return 0;
}

static int field_key(struct window *w, struct control *c, int key)
{
    char letter = KEY_CHAR(key);
    int length = strlen(c->text);
    int place;
    if (HAS_CTRL(key) && !HAS_ALT(key)) {
        if (!field_clip(c, KEY_CODE(key))) {
            return 0;
        }
    } else {
        switch (KEY_CODE(key)) {
        case KEY_LEFT:
            c->caret -= c->caret > 0;
            break;
        case KEY_RIGHT:
            c->caret += c->caret < length;
            break;
        case KEY_HOME:
            c->caret = 0;
            break;
        case KEY_END:
            c->caret = length;
            break;
        case KEY_BACKSPACE:
            if (c->caret == c->anchor) {
                c->anchor -= c->anchor > 0;
            }
            field_delete(c);
            break;
        case KEY_DEL:
            if (c->caret == c->anchor) {
                c->anchor += c->anchor < length;
            }
            field_delete(c);
            break;
        default:
            if (letter < ' ' || HAS_ALT(key)) {
                return 0;
            }
            field_insert(c, &letter, 1);
        }
        if (KEY_CODE(key) >= KEY_END && KEY_CODE(key) <= KEY_RIGHT && !HAS_SHIFT(key) && letter < ' ') {
            c->anchor = c->caret;
        }
    }
    place = width_to(c->text, c->caret);
    if (place < c->top) {
        c->top = place;
    } else if (place > c->top + c->width - 12) {
        c->top = place - c->width + 12;
    }
    control_changed(w, c);
    if (c->value) {
        send(w, W_COMMAND, c->id, EDITED);
    }
    return 1;
}

/* --- all kinds together ---------------------------------------------------------------------------------------------------------- */

static void paint_control(struct window *w, struct control *c, int has_focus)
{
    int ink = c->off ? C_SHADE : C_INK;
    int down = c == held && held_over;
    int y = c->y + (c->height - LINE) / 2;
    struct scroll s;
    switch (c->kind) {
    case C_LABEL:
        d_label(c->x, c->y, c->text, ink);
        break;
    case C_GROUP:
        d_box(c->x + 1, c->y + 7, c->width - 1, c->height - 7, C_LIGHT);
        d_box(c->x, c->y + 6, c->width - 1, c->height - 7, C_SHADE);
        d_fill(c->x + 7, c->y, text_width(c->text) + 6, LINE, C_FACE);
        d_text(c->x + 10, c->y, c->text, C_INK);
        break;
    case C_BUTTON:
        if (c->value) {                /* the one for Enter */
            d_box(c->x - 1, c->y - 1, c->width + 2, c->height + 2, C_INK);
        }
        d_button(c->x, c->y, c->width, c->height, down);
        d_label(c->x + (c->width - label_width(c->text)) / 2 + down, y + down, c->text, ink);
        if (has_focus) {
            d_box(c->x + 4, c->y + 4, c->width - 8, c->height - 8, C_SHADE);
        }
        break;
    case C_CHECK:
        d_box(c->x, y, 12, 12, C_INK);
        d_fill(c->x + 1, y + 1, 10, 10, down ? C_FACE : C_LIGHT);
        if (c->value) {
            d_text(c->x + 2, y - 1, "\u{A4}", C_INK);
        }
        d_label(c->x + 18, y, c->text, ink);
        if (has_focus) {
            d_box(c->x + 15, y - 1, label_width(c->text) + 5, LINE + 3, C_SHADE);
        }
        break;
    case C_CHOICE:
        for (int i = 0; i < 6; i++) {  /* a diamond */
            d_fill(c->x + 5 - i, y + i, 2 * i + 2, 1, C_INK);
            d_fill(c->x + 5 - i, y + 11 - i, 2 * i + 2, 1, C_INK);
            if (i > 0) {
                d_fill(c->x + 6 - i, y + i, 2 * i, 1, down ? C_FACE : C_LIGHT);
                d_fill(c->x + 6 - i, y + 11 - i, 2 * i, 1, down ? C_FACE : C_LIGHT);
            }
        }
        for (int i = 0; c->value && i < 3; i++) {
            d_fill(c->x + 5 - i, y + 3 + i, 2 * i + 2, 1, C_TITLE);
            d_fill(c->x + 5 - i, y + 8 - i, 2 * i + 2, 1, C_TITLE);
        }
        d_label(c->x + 18, y, c->text, ink);
        if (has_focus) {
            d_box(c->x + 15, y - 1, label_width(c->text) + 5, LINE + 3, C_SHADE);
        }
        break;
    case C_FIELD:
        paint_field(c, has_focus);
        break;
    case C_LIST:
        paint_list(w, c, has_focus);
        break;
    case C_SCROLL:
        s.x = c->x;
        s.y = c->y;
        s.down = c->height > c->width;
        s.length = s.down ? c->height : c->width;
        s.place = c->value;
        s.last = c->count;
        s.page = c->page;
        scroll_paint(&s);
        break;
    case C_OWN:
        d_box(c->x - 1, c->y - 1, c->width + 2, c->height + 2, has_focus ? C_TITLE : C_SHADE);
        break;
    }
}

void controls_paint(struct window *w)
{
    int has_focus = w == active();
    for (int i = 0; i < w->count; i++) {
        struct control *c = &w->controls[i];
        if (is_visible(c->x - 3, c->y - 3, c->width + 6, c->height + 6)) {
            paint_control(w, c, has_focus && i == w->focus);
        }
    }
}

/* A button is pressed, a box is ticked, one of several is chosen. */
static void use(struct window *w, struct control *c)
{
    if (c->kind == C_CHECK) {
        c->value = !c->value;
        control_changed(w, c);
    } else if (c->kind == C_CHOICE) {
        struct control *first = c;     /* those that stand together in the array belong together */
        while (first > w->controls && first[-1].kind == C_CHOICE) {
            first--;
        }
        for (; first < w->controls + w->count && first->kind == C_CHOICE; first++) {
            if (first->value != (first == c)) {
                first->value = first == c;
                control_changed(w, first);
            }
        }
    }
    send(w, W_COMMAND, c->id, 0);
}

int controls_mouse(struct window *w, int what, int x, int y)
{
    struct control *c = NULL;
    struct rect r;
    int is_down = what == W_DOWN || what == W_DOUBLE;
    if (is_down) {
        held = NULL;
        for (int i = w->count - 1; i >= 0 && c == NULL; i--) {
            struct control *this = &w->controls[i];
            set_rect(&r, this->x, this->y, this->width, this->height);
            if (inside(&r, x, y) && this->kind != C_LABEL && this->kind != C_GROUP) {
                c = this;
            }
        }
        if (c == NULL || c->off) {
            return c != NULL;
        }
        if (c->kind == C_OWN) {
            focus_at(w, c - w->controls);
            return 0;
        }
        held = c;
        held_window = w;
        held_over = 1;
        if (takes_keys(c)) {
            focus_at(w, c - w->controls);
        }
    } else if (what == W_WHEEL) {
        for (int i = 0; i < w->count; i++) {           /* the list under the pointer, else the first one */
            struct control *this = &w->controls[i];
            set_rect(&r, this->x, this->y, this->width, this->height);
            if (this->kind == C_OWN && inside(&r, mouse_x - w->inner.left, mouse_y - w->inner.top)) {
                return 0;
            }
            if (this->kind == C_LIST && (c == NULL || inside(&r, mouse_x - w->inner.left, mouse_y - w->inner.top))) {
                c = this;
            }
        }
        if (c) {
            scroll_to(w, c, c->top + 3 * x);
        }
        return c != NULL;
    } else if (held == NULL || held_window != w) {
        return 0;
    }
    c = held;
    set_rect(&r, c->x, c->y, c->width, c->height);
    if (what == W_UP) {
        held = NULL;
    }
    switch (c->kind) {
    case C_LIST:
        list_mouse(w, c, what, x, y);
        break;
    case C_FIELD:
        if (what != W_UP) {
            c->caret = what == W_DOUBLE ? strlen(c->text) : text_fit(c->text, x - c->x - 4 + c->top);
            if (is_down) {
                c->anchor = what == W_DOUBLE ? 0 : c->caret;
            }
            control_changed(w, c);
        }
        break;
    case C_SCROLL: {
        struct scroll s;
        int place;
        s.x = c->x;
        s.y = c->y;
        s.down = c->height > c->width;
        s.length = s.down ? c->height : c->width;
        s.place = c->value;
        s.last = c->count;
        s.page = c->page;
        place = scroll_mouse(&s, what, x, y, 1);
        if (place >= 0 && place != c->value) {
            c->value = place;
            control_changed(w, c);
            send(w, W_COMMAND, c->id, 0);
        }
        break;
    }
    default: {
        int over = inside(&r, x, y);
        if (what == W_UP || over != held_over || is_down) {
            held_over = over && what != W_UP;
            control_changed(w, c);
        }
        if (what == W_UP && over) {
            use(w, c);
        }
    }
    }
    return 1;
}

static int next_control(struct window *w, int step)
{
    int number = w->focus;
    int old = number;
    for (int i = 0; i < w->count; i++) {
        number = (number + step + w->count) % w->count;
        if (takes_keys(&w->controls[number])) {
            focus_at(w, number);
            if (w->controls[number].kind == C_FIELD) {
                field_set(w, &w->controls[number], w->controls[number].text);
            }
            return number != old;
        }
    }
    return 0;
}

int controls_key(struct window *w, int key)
{
    struct control *c = w->focus >= 0 ? &w->controls[w->focus] : NULL;
    int code = KEY_CODE(key);
    int letter = toupper(KEY_CHAR(key));
    int is_field = c && c->kind == C_FIELD;
    int is_own = c && c->kind == C_OWN;
    if (w->count == 0) {
        return 0;
    }
    if (code == KEY_TAB && !HAS_CTRL(key) && !HAS_ALT(key)) {
        /* 2026-12-26: an area of the program that is alone hears Tab itself; WEB goes from link to link with it */
        return next_control(w, HAS_SHIFT(key) ? -1 : 1) || !is_own;
    }
    if (is_field && field_key(w, c, key) || c && c->kind == C_LIST && code != KEY_ENTER && list_key(w, c, key)) {
        return 1;
    }
    if (c && (code == KEY_SPACE || code == KEY_ENTER && c->kind == C_BUTTON) && !HAS_ALT(key) && !is_field && !is_own
        && c->kind != C_LIST) {
        use(w, c);
        return 1;
    }
    if (c && c->kind == C_LIST && code == KEY_ENTER && __trit(w->flags, 1) != 1) {
        return list_key(w, c, key);
    }
    if (c && (c->kind == C_CHOICE || c->kind == C_BUTTON) && code >= KEY_LEFT && code <= KEY_DOWN) {
        next_control(w, code == KEY_LEFT || code == KEY_UP ? -1 : 1);
        if (w->controls[w->focus].kind == C_CHOICE) {
            use(w, &w->controls[w->focus]);
        }
        return 1;
    }
    if (letter > ' ' && (HAS_ALT(key) || !is_field && !is_own && !HAS_CTRL(key) && (c == NULL || c->kind != C_LIST))) {
        for (int i = 0; i < w->count; i++) {
            struct control *this = &w->controls[i];
            if (this->text == NULL || this->off || this->kind == C_FIELD || this->kind == C_LIST || label_key(this->text) != letter) {
                continue;
            }
            if (this->kind == C_LABEL) {       /* the name of the control that follows */
                w->focus = i;
                next_control(w, 1);
            } else {
                if (takes_keys(this)) {
                    focus_at(w, i);
                }
                use(w, this);
            }
            return 1;
        }
    }
    if (code == KEY_ENTER && __trit(w->flags, 1) == 1) {
        for (int i = 0; i < w->count; i++) {
            if (w->controls[i].kind == C_BUTTON && w->controls[i].value && !w->controls[i].off) {
                use(w, &w->controls[i]);
                return 1;
            }
        }
    }
    return 0;
}
