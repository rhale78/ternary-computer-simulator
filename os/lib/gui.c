/* gui.c - windows for programs, see gui.h. Each function makes a short record of what it was asked for. In WIN the record
   goes into a page of memory that the program and WIN share (guishare.h); on a text screen guitext.c takes it at once. */
#include <string.h>
#include <stdlib.h>
#include <dos.h>
#include <gui.h>
#include <guishare.h>

static const char numbers[] = GUI_NUMBERS;

static int where;                      /* 0 before gui_start() and after gui_end() */
static struct gui_share *share;
static int console;                    /* the one whose page is shared, when we have opened it ourselves; else 0 */
static int unsaid;                     /* there are requests of which WIN has not been told */
static char used[GUI_MOST_WINDOWS];
static char record[GUI_RECORD + 1];

struct canvas { char window; int id; int width; int height; };
#define MOST_CANVASES 20
static struct canvas canvases[MOST_CANVASES];

/* --- the way to WIN ------------------------------------------------------------------------------------------------- */

/* A call for the console that changes nothing. The kernel wakes the program that shows it. */
int __gui_woken;

static void nudge(void)
{
    struct coninfo c;
    dos_coninfo(&c);
    dos_gotoxy(c.col, c.row);
    unsaid = 0;
}

static int room(void)
{
    return (share->taken - share->sent - 1 + 2 * GUI_REQUESTS) % GUI_REQUESTS;
}

static int send_record(void)
{
    int length = record[0];
    int at = share->sent;
    int first;
    while (room() < length) {
        share->full = 1;
        nudge();
        if (room() < length && dos_readkey(KEY_OR_MOUSE) == E_INTR) {      /* WIN stirs the console when there is room */
            return E_INTR;
        }
    }
    share->full = 0;
    first = GUI_REQUESTS - at < length ? GUI_REQUESTS - at : length;
    memcpy(share->requests + at, record, first);
    memcpy(share->requests, record + first, length - first);
    share->sent = (at + length) % GUI_REQUESTS;        /* only now it counts */
    unsaid = 1;
    return 0;
}

static int take_event(struct gui_event *e)
{
    char event[GUI_EVENT_HEAD + sizeof(e->text)];
    int at = share->seen;
    int length;
    int first;
    if (at == share->posted) {
        return 0;
    }
    length = share->events[at];
    first = GUI_EVENTS - at < length ? GUI_EVENTS - at : length;
    memcpy(event, share->events + at, first);
    memcpy(event + first, share->events, length - first);
    share->seen = (at + length) % GUI_EVENTS;
    e->kind = event[1];
    e->window = event[2];
    e->id = event[3];
    e->a = event[4] + 19683 * event[5];
    e->b = event[6] + 19683 * event[7];
    memcpy(e->text, event + GUI_EVENT_HEAD, length - GUI_EVENT_HEAD);
    e->text[length - GUI_EVENT_HEAD] = 0;
    return 1;
}

static int wait_for_win(struct gui_event *e, int until, int forever)
{
    if (unsaid) {
        nudge();
    }
    for (;;) {
        if (__gui_woken) {
            __gui_woken = 0;
            return 0;
        }
        share->wake_at = forever ? 0 : until ? until : 1;
        if (take_event(e)) {
            return 1;
        }
        if (!forever && until - dos_millis() <= 0) {
            return 0;
        }
        if (dos_readkey(KEY_OR_MOUSE) == E_INTR) {     /* a key is for the terminal below, and nobody reads it now */
            return E_INTR;
        }
    }
}

/* The page of our own console, when WIN has started us; or that of another console, which we open for this. WIN finds it,
   knows by its size from which terminal it comes, and types the address of the page into this terminal. */
static int find_win(void)
{
    struct coninfo c;
    int until = dos_millis() + 3000;
    dos_coninfo(&c);
    if (getenv("GUI") == NULL || c.console < 3) {
        return 0;
    }
    share = (struct gui_share *)(c.page + GUI_SHARE_AT);
    if (share->magic == GUI_MAGIC && share->number == c.console) {
        return 1;
    }
    console = dos_winopen(1, c.console);
    while (console > 0 && until - dos_millis() > 0) {
        int key = dos_readkey(KEY_NOWAIT);
        if (key == E_INTR) {
            break;
        }
        if (key < -100) {              /* no key and no error is so far below 0 */
            share = (struct gui_share *)(-key + GUI_SHARE_AT);
            if (share->magic == GUI_MAGIC && share->number == console) {
                return 1;
            }
        }
        if (key == 0) {
            dos_sleep(10);
        }
    }
    if (console > 0) {
        dos_winclose(console);
    }
    console = 0;
    return 0;
}

/* --- records ---------------------------------------------------------------------------------------------------------- */

static int small(int n)
{
    return n > 9841 ? 9841 : n < -9841 ? -9841 : n;
}

/* `text` may be NULL; `length` trytes of it are sent. */
static int put(int what, int window, int id, const int *list, const char *text, int length)
{
    int count = numbers[what];
    int result;
    if (where == 0) {
        return E_DENIED;
    }
    if (window < 1 || window > GUI_MOST_WINDOWS || !used[window - 1]) {
        return E_INVALID;
    }
    if (id < -9841 || id > 9841) {
        return E_INVALID;
    }
    record[0] = GUI_HEAD + count + length;
    record[1] = what;
    record[2] = window;
    record[3] = id;
    for (int i = 0; i < count; i++) {
        record[GUI_HEAD + i] = small(list[i]);
    }
    memcpy(record + GUI_HEAD + count, text, length);
    record[GUI_HEAD + count + length] = 0;
    if (where == GUI_WIN) {
        result = send_record();
        return result;
    }
    __guitext_take(record);
    return 0;
}

static int put_text(int what, int window, int id, const int *list, const char *text)
{
    int length = text ? strlen(text) : 0;
    return put(what, window, id, list, text ? text : "", length > GUI_PART ? GUI_PART : length);
}

/* A text of any length, in parts. */
static int put_long(int what, int window, int id, const char *text)
{
    int left = strlen(text);
    int flags = PART_FIRST;
    int result;
    if (left > GUI_MOST_ITEMS) {
        return E_NOMEM;
    }
    do {
        int part = left > GUI_PART ? GUI_PART : left;
        flags += left == part ? PART_LAST : 0;
        result = put(what, window, id, &flags, text, part);
        text += part;
        left -= part;
        flags = 0;
    } while (left > 0 && result == 0);
    return result;
}

/* --- the functions of gui.h ---------------------------------------------------------------------------------------------- */

int gui_start(void)
{
    asm(".equ __windows, 1");          /* in the header of the .EXE: WIN need not open a terminal for it */
    int result;
    if (where) {
        return where;
    }
    if (find_win()) {
        where = GUI_WIN;
    } else {
        result = __guitext_start();
        if (result < 0) {
            return result;
        }
        where = GUI_TEXT;
    }
    atexit(gui_end);
    return where;
}

void gui_end(void)
{
    if (where == GUI_WIN) {
        for (int i = 0; i < GUI_MOST_WINDOWS; i++) {
            if (used[i]) {
                gui_close(i + 1);
            }
        }
        nudge();
        if (console) {
            dos_winclose(console);
        }
    } else if (where == GUI_TEXT) {
        __guitext_end();
    }
    console = 0;
    where = 0;
    memset(used, 0, sizeof(used));
    memset(canvases, 0, sizeof(canvases));
}

int gui_window(const char *title, int cols, int rows)
{
    int size[2];
    int window = 1;
    int result;
    if (where == 0) {
        return E_DENIED;
    }
    while (window <= GUI_MOST_WINDOWS && used[window - 1]) {
        window++;
    }
    if (window > GUI_MOST_WINDOWS) {
        return E_MANYOPEN;
    }
    used[window - 1] = 1;
    size[0] = cols;
    size[1] = rows;
    result = put_text(R_WINDOW, window, 0, size, title);
    return result < 0 ? result : window;
}

int gui_title(int window, const char *title)
{
    return put_text(R_TITLE, window, 0, NULL, title);
}

int gui_close(int window)
{
    int result = put(R_CLOSE, window, 0, NULL, "", 0);
    if (window >= 1 && window <= GUI_MOST_WINDOWS) {
        used[window - 1] = 0;
        for (int i = 0; i < MOST_CANVASES; i++) {
            if (canvases[i].window == window) {
                canvases[i].window = 0;
            }
        }
    }
    return result;
}

static struct canvas *canvas_of(int window, int id)
{
    for (int i = 0; i < MOST_CANVASES; i++) {
        if (canvases[i].window == window && (window == 0 || canvases[i].id == id)) {
            return &canvases[i];
        }
    }
    return NULL;
}

int gui_control(int window, int id, int kind, int x, int y, int cols, int rows, const char *text)
{
    int place[5];
    int result;
    struct canvas *c = canvas_of(window, id);
    if (kind < GUI_LABEL || kind > GUI_BAR || cols < 0 || cols > 243 || rows < 0 || rows > 243) {
        return E_INVALID;
    }
    place[0] = kind;
    place[1] = x;
    place[2] = y;
    place[3] = cols;
    place[4] = rows;
    result = put_text(R_CONTROL, window, id, place, kind == GUI_LIST ? "" : text);
    if (result < 0) {
        return result;
    }
    if (kind == GUI_CANVAS) {
        c = c ? c : canvas_of(0, 0);
        if (c == NULL) {
            return E_MANYOPEN;
        }
        c->window = cols && rows ? window : 0;
        c->id = id;
        c->width = cols * GUI_CELL_WIDTH;
        c->height = rows * GUI_CELL_HEIGHT;
    } else if (kind == GUI_LIST && text && *text) {
        return gui_items(window, id, text);
    }
    return 0;
}

int gui_text(int window, int id, const char *text)
{
    return put_text(R_TEXT, window, id, NULL, text);
}

int gui_value(int window, int id, int value)
{
    int parts[2];
    parts[0] = (char)value;
    parts[1] = (value - parts[0]) / 19683;
    return put(R_VALUE, window, id, parts, "", 0);
}

int gui_items(int window, int id, const char *lines)
{
    return put_long(R_ITEMS, window, id, lines);
}

int gui_enable(int window, int id, int on)
{
    int now = on != 0;
    return put(R_ENABLE, window, id, &now, "", 0);
}

int gui_focus(int window, int id)
{
    return put(R_FOCUS, window, id, NULL, "", 0);
}

int gui_menu(int window, const char *lines)
{
    return put_long(R_MENU, window, 0, lines);
}

int gui_clear(int window, int id, int color)
{
    return put(R_CLEAR, window, id, &color, "", 0);
}

int gui_line(int window, int id, int x1, int y1, int x2, int y2, int color)
{
    int list[5];
    list[0] = x1;
    list[1] = y1;
    list[2] = x2;
    list[3] = y2;
    list[4] = color;
    return put(R_LINE, window, id, list, "", 0);
}

int gui_fill(int window, int id, int x, int y, int width, int height, int color)
{
    int list[5];
    list[0] = x;
    list[1] = y;
    list[2] = width;
    list[3] = height;
    list[4] = color;
    return put(R_FILL, window, id, list, "", 0);
}

int gui_circle(int window, int id, int x, int y, int radius, int color)
{
    int list[4];
    list[0] = x;
    list[1] = y;
    list[2] = radius;
    list[3] = color;
    return put(R_CIRCLE, window, id, list, "", 0);
}

int gui_draw(int window, int id, int x, int y, const char *text, int color)
{
    int list[3];
    list[0] = x;
    list[1] = y;
    list[2] = color;
    return put_text(R_DRAW, window, id, list, text);
}

int gui_dots(int window, int id, int x, int y, int count, const char *dots)
{
    int list[] = { x, y, count };
    return count < 0 || count > 3 * GUI_PART ? E_INVALID : put(R_DOTS, window, id, list, dots, (count + 2) / 3);
}

int gui_canvas_size(int window, int id, int *width, int *height)
{
    struct canvas *c = window > 0 ? canvas_of(window, id) : NULL;
    if (c == NULL) {
        return E_INVALID;
    }
    *width = c->width;
    *height = c->height;
    return 0;
}

int gui_copy(const char *text)
{
    int left = strlen(text);
    int any = 0;
    while (any < GUI_MOST_WINDOWS && !used[any]) {
        any++;
    }
    return left > GUI_MOST_ITEMS ? E_NOMEM : put_long(R_COPY, any + 1, 0, text);
}

/* --- waiting --------------------------------------------------------------------------------------------------------------- */

/* What comes for other windows while a question is open waits here for the next gui_wait(). */
#define MOST_KEPT 9
static struct gui_event kept[MOST_KEPT];
static int kept_count;

int gui_wake(void)
{
    __gui_woken = 1;
    return dos_stir();
}

static int next_event(struct gui_event *e, int milliseconds)
{
    int forever = milliseconds < 0;
    int until = forever ? 0 : dos_millis() + milliseconds;
    if (where == 0) {
        return E_DENIED;
    }
    return where == GUI_WIN ? wait_for_win(e, until, forever) : __guitext_wait(e, until, forever);
}

int gui_wait(struct gui_event *e, int milliseconds)
{
    int result;
    while (kept_count) {
        *e = kept[0];
        kept_count--;
        memmove(kept, kept + 1, kept_count * sizeof(struct gui_event));
        if (e->window >= 1 && e->window <= GUI_MOST_WINDOWS && used[e->window - 1]) {
            return 1;
        }
    }
    do {
        result = next_event(e, milliseconds);
    } while (result > 0 && (e->window < 1 || e->window > GUI_MOST_WINDOWS || !used[e->window - 1]));       /* it is closed */
    return result;
}

/* Until something happens in this window, which lies above the others. */
int __gui_wait_in(int window, struct gui_event *e)
{
    for (;;) {
        int result = next_event(e, -1);
        if (result < 0) {
            return result;
        }
        if (result == 0) {
            continue;                      /* gui_wake() is not meant for a question */
        }
        if (e->window == window) {
            return 1;
        }
        if (kept_count == MOST_KEPT) {
            kept_count--;
            memmove(kept, kept + 1, kept_count * sizeof(struct gui_event));
        }
        kept[kept_count++] = *e;
    }
}

int __gui_above(int window)
{
    return put(R_ABOVE, window, 0, NULL, "", 0);
}
