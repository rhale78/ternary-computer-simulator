/* guest.c - programs of their own with windows on the desktop. They are written with <gui.h>, and what they and WIN say to
   each other lies in the page of a console that no window shows: see os/lib/guishare.h and docs/spec/11-guest-windows.md.

   A guest may hang, flood, send nonsense or die at any moment. So WIN never waits for one, spends only a part of its time
   on it, looks at every number before it uses it, and keeps everything that it needs for painting to itself. */
#include "win.h"
#include <gui.h>
#include <guishare.h>

#define FIRST_CONSOLE 3
#define CONSOLES      9
#define MARGIN        6                /* pixels around the cells of the program */
#define MOST_COLS     105              /* what fits on the screen */
#define MOST_ROWS     32
#define MOST_TABS     9
#define MOST_MENUS    9
#define MOST_ENTRIES  20               /* in one menu */
#define MOST_EVENTS   270              /* that wait here because the ring is full. Until 2026-12-26 27, so keys were lost */
#define MOST_MEMORY   200000           /* trytes for pictures and lists of one guest */
#define MENU_ID       10000            /* + number of the line */
#define BUDGET        50               /* milliseconds for one guest until the user has his turn */
#define DEAF_AFTER    2000

struct extra {                         /* what a control of a guest has besides struct control */
    int id;
    int kind;
    int cols;
    int rows;
    int size;                          /* trytes that count for MOST_MEMORY */
    char *text;                        /* of a label with several rows; what a field contained at the last event; a list */
    char **row;
    int tabs[MOST_TABS];
    struct canvas canvas;
};

struct view {                          /* a window of a guest */
    struct window *w;
    struct guest *guest;
    int number;
    int opened_at;
    int cols;
    int rows;
    int pressed;                       /* the button went down on this canvas, + 1 */
    struct control controls[GUI_MOST_CONTROLS];
    struct extra extras[GUI_MOST_CONTROLS];
    int count;
    struct menu menus[MOST_MENUS + 1];
    struct entry *entries;
    char *menu_text;
    struct rect drawn;                 /* what is new on its canvases and not painted yet */
};

/* An event that waits here. As struct gui_event, but few have a text, and there are many. */
struct waiting {
    int kind;
    int window;
    int id;
    int a;
    int b;
    char mouse[2];
    char *text;                        /* or NULL */
};

struct guest {
    int serial;
    int console;                       /* whose page is shared */
    int terminal;                      /* console of the terminal in which it runs, 0: it runs in `console` */
    int pid;
    char name[18];
    struct gui_share *share;
    int taken;                         /* our own copies: those in the page can be changed by the guest */
    int posted;
    struct view *views[GUI_MOST_WINDOWS];
    int above;                         /* number of the window with a question */
    struct waiting events[MOST_EVENTS];
    int event_count;
    int read_at;                       /* when it last made room for one of them */
    int answered_at;                   /* when the user answered its question, or 0 */
    int memory;
    char *parts;                       /* of a long text */
    int parts_length;
    int check_at;                      /* when it should have read that a window shall close, or 0 */
    int deaf;                          /* it has not */
    int show_at;                       /* when a picture is shown although more of it is coming, or 0 */
    const char *broken;                /* why the connection comes to an end */
};

#define OPENING 300                    /* milliseconds */
#define CLOSING 1000                   /* from an answer until the question is gone */
#define PATIENCE 5000                  /* so long keys wait for a program that takes none */

static const char numbers[] = GUI_NUMBERS;
static struct guest *guests[CONSOLES];

/* --- events ------------------------------------------------------------------------------------------------------------- */

/* It sleeps in dos_readkey(KEY_OR_MOUSE); news about the mouse wake it. */
static void wake(struct guest *g)
{
    static struct mouse nothing;
    dos_winmouse(g->terminal ? g->terminal : g->console, &nothing);
}

static int has_read_all(struct guest *g)
{
    return g->event_count == 0 && g->share->seen == g->posted;
}

static void take_event_out(struct guest *g, int number)
{
    free(g->events[number].text);
    g->event_count--;
    memmove(g->events + number, g->events + number + 1, (g->event_count - number) * sizeof(struct waiting));
}

/* Writes what fits into the ring. */
static void hand_out(struct guest *g)
{
    int any = 0;
    while (g->event_count) {
        struct waiting *e = &g->events[0];
        const char *text = e->kind == GUI_MOUSE ? e->mouse : e->text ? e->text : "";
        char record[GUI_EVENT_HEAD + sizeof(((struct gui_event *)NULL)->text)];
        int seen = g->share->seen;
        int length = GUI_EVENT_HEAD + (e->kind == GUI_MOUSE ? 2 : strlen(text));
        int first;
        if (seen < 0 || seen >= GUI_EVENTS) {
            g->broken = "nonsense";
            return;
        }
        if ((seen - g->posted - 1 + 2 * GUI_EVENTS) % GUI_EVENTS < length) {
            break;
        }
        record[0] = length;
        record[1] = e->kind;
        record[2] = e->window;
        record[3] = e->id;
        record[4] = (char)e->a;
        record[5] = (e->a - record[4]) / 19683;
        record[6] = (char)e->b;
        record[7] = (e->b - record[6]) / 19683;
        memcpy(record + GUI_EVENT_HEAD, text, length - GUI_EVENT_HEAD);
        first = GUI_EVENTS - g->posted < length ? GUI_EVENTS - g->posted : length;
        memcpy(g->share->events + g->posted, record, first);
        memcpy(g->share->events, record + first, length - first);
        g->posted = (g->posted + length) % GUI_EVENTS;
        g->share->posted = g->posted;
        take_event_out(g, 0);
        any = 1;
    }
    if (any) {
        g->read_at = dos_millis();
        wake(g);
    }
}

static int is_movement(struct waiting *a, struct waiting *b)
{
    return a->kind == GUI_MOUSE && b->kind == GUI_MOUSE && a->window == b->window && a->id == b->id
        && a->mouse[0] == b->mouse[0] && a->mouse[1] == 0 && b->mouse[1] == 0;
}

static void post(struct view *v, int kind, int id, int a, int b, const char *text)
{
    struct guest *g = v->guest;
    struct waiting e;
    struct waiting *last = g->event_count ? &g->events[g->event_count - 1] : NULL;
    memset(&e, 0, sizeof(e));
    e.kind = kind;
    e.window = v->number;
    e.id = id;
    e.a = a;
    e.b = b;
    if (kind == GUI_MOUSE) {
        e.mouse[0] = text[0];
        e.mouse[1] = text[1];
    } else if (text) {
        int size = strlen(text) + 1;
        if (size > sizeof(((struct gui_event *)NULL)->text)) {
            size = sizeof(((struct gui_event *)NULL)->text);
        }
        e.text = malloc(size);
        if (e.text == NULL) {
            return;                    /* better no news than wrong news */
        }
        strlcpy(e.text, text, size);
    }
    if (g->above == v->number && (kind == GUI_CLICK || kind == GUI_TAKEN || kind == GUI_CLOSE)) {
        g->answered_at = dos_millis() | 1;
    }
    if (kind == GUI_CLOSE) {
        for (int i = 0; i < g->event_count; i++) {
            if (g->events[i].kind == GUI_CLOSE && g->events[i].window == v->number) {
                return;                /* once is enough */
            }
        }
    }
    if (last && (is_movement(last, &e) || kind == GUI_CHANGE && text && last->kind == GUI_CHANGE && last->id == id
                 && last->window == v->number)) {
        free(last->text);
        *last = e;                     /* only where the pointer is and what the field contains now counts */
        hand_out(g);
        return;
    }
    if (g->event_count == MOST_EVENTS) {
        int number = 0;
        while (number < MOST_EVENTS && g->events[number].kind != GUI_MOUSE) {
            number++;
        }
        if (number < MOST_EVENTS) {
            take_event_out(g, number);
        } else if (kind == GUI_CLOSE) {
            take_event_out(g, MOST_EVENTS - 1);
        } else {
            free(e.text);
            return;
        }
    }
    g->events[g->event_count++] = e;
    hand_out(g);
}

/* --- controls ------------------------------------------------------------------------------------------------------------- */

static int may_have(struct guest *g, int size)
{
    if (g->memory + size > MOST_MEMORY) {
        g->broken = "memory";
        return 0;
    }
    return 1;
}

static int find(struct view *v, int id)
{
    for (int i = 0; i < v->count; i++) {
        if (v->extras[i].kind >= 0 && v->extras[i].id == id) {
            return i;
        }
    }
    return -1;
}

static void drop_control(struct view *v, int number)
{
    struct control *c = &v->controls[number];
    struct extra *x = &v->extras[number];
    control_changed(v->w, c);
    if (c->text && (x->kind == GUI_FIELD || c->text[0])) {     /* an empty label is a constant */
        free(c->text);
    }
    free(x->text);
    free(x->row);
    free(x->canvas.pixels);
    v->guest->memory -= x->size;
    memset(c, 0, sizeof(struct control));
    memset(x, 0, sizeof(struct extra));
    x->kind = -1;
    c->kind = C_LABEL;
    c->text = "";
    c->id = number;
}

static const char *list_row(struct window *w, int number, int *picture)
{
    struct view *v = w->data;
    return v->extras[asked_list->id].row[number];
}

/* Where a cell of the program is in the window */
static int left_of(int col)
{
    return MARGIN + col * GUI_CELL_WIDTH;
}

static int top_of(int row)
{
    return MARGIN + row * GUI_CELL_HEIGHT;
}

static void put_control(struct view *v, int number, const char *n)
{
    static const char kinds[] = { C_LABEL, C_BUTTON, C_CHECK, C_CHOICE, C_FIELD, C_LIST, C_OWN, C_LABEL };
    struct control *c = &v->controls[number];
    struct extra *x = &v->extras[number];
    int cols = n[3];
    int rows = n[4] < 1 ? 1 : n[4];
    control_changed(v->w, c);
    c->kind = kinds[n[0]];
    c->id = number;
    c->x = left_of(n[1]);
    c->y = top_of(n[2]);
    c->width = cols * GUI_CELL_WIDTH;
    c->height = rows * GUI_CELL_HEIGHT;
    x->cols = cols;
    x->rows = rows;
    switch (n[0]) {
    case GUI_BUTTON:
        c->y -= 2;
        c->height += 4;
        break;
    case GUI_FIELD:
        c->y -= 1;
        c->height = 17;
        c->value = 1;                  /* it tells us of each change */
        break;
    case GUI_LIST:
        c->y -= 2;
        c->height += 4;
        c->width = c->width < 24 ? 24 : c->width;
        c->row = list_row;
        c->tabs = x->tabs;
        break;
    }
    control_changed(v->w, c);
}

static void set_label(struct view *v, int number, const char *text)
{
    struct control *c = &v->controls[number];
    struct extra *x = &v->extras[number];
    if (c->text && c->text[0]) {
        free(c->text);
    }
    c->text = text[0] ? strdup(text) : "";
    c->text = c->text ? c->text : "";
    if (x->kind == GUI_LABEL && x->rows > 1) {         /* control.c draws one line only, so this one is drawn here */
        free(x->text);
        x->text = strdup(text);
        if (c->text[0]) {
            free(c->text);
        }
        c->text = "";
    }
    control_changed(v->w, c);
}

static void set_field(struct view *v, int number, const char *text)
{
    struct control *c = &v->controls[number];
    if (c->text && v->extras[number].text) {
        field_set(v->w, c, text);
        strcpy(v->extras[number].text, c->text);
    }
}

/* New numbers for a control that is there, or a new one */
static void set_control(struct view *v, int id, const char *n, const char *text)
{
    struct guest *g = v->guest;
    int number = find(v, id);
    int kind = n[0];
    struct extra *x;
    if (number >= 0 && (n[3] == 0 || v->extras[number].kind != kind)) {
        controls_forget(v->w);
        drop_control(v, number);
        number = -1;
    }
    if (n[3] == 0) {
        controls_count(v->w, v->count);
        return;
    }
    if (number < 0) {
        number = 0;
        while (number < v->count && v->extras[number].kind >= 0) {
            number++;
        }
        if (number == GUI_MOST_CONTROLS) {
            return;
        }
        v->count += number == v->count;
        x = &v->extras[number];
        memset(&v->controls[number], 0, sizeof(struct control));
        memset(x, 0, sizeof(struct extra));
        x->id = id;
        x->kind = kind;
        v->controls[number].value = kind == GUI_LIST ? -1 : 0;
        if (kind == GUI_BUTTON || kind == GUI_CHECK || kind == GUI_CHOICE) {
            v->controls[number].text = "";
        } else if (kind == GUI_FIELD) {
            v->controls[number].text = calloc(GUI_MOST_TEXT + 1, 1);
            v->controls[number].count = GUI_MOST_TEXT + 1;
            x->text = calloc(GUI_MOST_TEXT + 1, 1);
            if (v->controls[number].text == NULL || x->text == NULL) {
                g->broken = "memory";
                return;
            }
        }
    }
    x = &v->extras[number];
    put_control(v, number, n);
    if (kind == GUI_CANVAS) {
        int cols = x->cols > MOST_COLS ? MOST_COLS : x->cols;
        int rows = x->rows > MOST_ROWS ? MOST_ROWS : x->rows;
        int size = cols * 2 * rows * GUI_CELL_HEIGHT;
        v->controls[number].width = cols * GUI_CELL_WIDTH;
        v->controls[number].height = rows * GUI_CELL_HEIGHT;
        free(x->canvas.pixels);
        x->canvas.pixels = NULL;
        g->memory -= x->size;
        x->size = 0;
        if (!may_have(g, size)) {
            return;
        }
        if (!canvas_make(&x->canvas, cols * GUI_CELL_WIDTH, rows * GUI_CELL_HEIGHT)) {
            g->broken = "memory";
            return;
        }
        g->memory += x->size = size;
    } else if (kind == GUI_FIELD) {
        set_field(v, number, text);
    } else if (kind != GUI_LIST) {
        set_label(v, number, text);
    }
    controls_count(v->w, v->count);
}

/* Takes over `text`, which is from malloc, and makes a row of each line. The columns are as wide as their widest entry; a
   column of numbers is set to the right. */
static void set_items(struct view *v, int number, char *text)
{
    struct guest *g = v->guest;
    struct control *c = &v->controls[number];
    struct extra *x = &v->extras[number];
    int widest[MOST_TABS + 1];
    char numeric[MOST_TABS + 1];
    int size = strlen(text);
    int count = 0;
    int at = 4;
    char **row;
    for (char *p = text; *p; p++) {
        count += *p == '\n' || p[1] == 0;
    }
    count = count > GUI_MOST_ROWS ? GUI_MOST_ROWS : count;
    size += 2 * count;
    row = malloc((count + 1) * sizeof(char *));
    if (row == NULL || !may_have(g, size - x->size)) {
        g->broken = "memory";
        free(row);
        free(text);
        return;
    }
    free(x->text);
    free(x->row);
    g->memory += size - x->size;
    x->size = size;
    x->text = text;
    x->row = row;
    memset(widest, 0, sizeof(widest));
    memset(numeric, 1, sizeof(numeric));
    for (int i = 0; i < count; i++) {
        int column = 0;
        int done = 0;
        row[i] = text;
        while (!done) {
            char *start = text;
            char end;
            while (*text && *text != '\n' && *text != '\t') {
                if (numeric[column] && !isdigit(*text) && !strchr("+-.,% ", *text)) {
                    numeric[column] = 0;
                }
                text++;
            }
            end = *text;
            *text = 0;
            if ((text - start) * 11 > widest[column]) {        /* else it cannot be the widest */
                int width = text_width(start);
                widest[column] = width > widest[column] ? width : widest[column];
            }
            done = end != '\t';
            if (!done) {
                *text = column < MOST_TABS ? '\t' : ' ';
                column += column < MOST_TABS;
            }
            text += end != 0;
        }
    }
    for (int i = 0; i < MOST_TABS; i++) {
        int next = widest[i + 1] < 48 ? 48 : widest[i + 1];    /* control.c leaves so much room before a number */
        at += widest[i] + 9;
        x->tabs[i] = numeric[i + 1] && widest[i + 1] ? -(at + next) : at;
        if (numeric[i + 1] && widest[i + 1]) {
            at += next - widest[i + 1];
        }
    }
    c->count = count;
    c->value = c->value >= count ? count - 1 : c->value;
    c->top = c->top > count - x->rows ? count > x->rows ? count - x->rows : 0 : c->top;
    control_changed(v->w, c);
}

static void set_value(struct view *v, int number, int value)
{
    struct control *c = &v->controls[number];
    switch (v->extras[number].kind) {
    case GUI_CHECK:
        c->value = value != 0;
        break;
    case GUI_CHOICE:
        if (value) {
            int i = number;
            while (i > 0 && c[i - 1 - number].kind == C_CHOICE) {
                i--;
            }
            for (; i < v->count && v->controls[i].kind == C_CHOICE; i++) {
                if (v->controls[i].value) {
                    v->controls[i].value = 0;
                    control_changed(v->w, &v->controls[i]);
                }
            }
        }
        c->value = value != 0;
        break;
    case GUI_LIST:
        if (value >= 0) {
            list_show(v->w, c, value);
            return;
        }
        c->value = -1;
        break;
    case GUI_BAR:
        value = value < 0 ? 0 : value > 100 ? 100 : value;
        if (value == c->value) {
            return;
        }
        c->value = value;
        break;
    default:
        return;
    }
    control_changed(v->w, c);
}

/* --- menus -------------------------------------------------------------------------------------------------------------------- */

/* "File\n Open\tCtrl+O\n -\n" becomes what menu.c wants. An entry without & gets the first letter as its key. */
static void set_menu(struct view *v, const char *text)
{
    struct entry *entries;
    char *copy;
    char *to;
    int lines = 1;
    int titles = 0;
    int in_menu = 0;                   /* entries of the present menu */
    struct entry *e;
    for (const char *p = text; *p; p++) {
        lines += *p == '\n';
    }
    entries = calloc(lines + MOST_MENUS + 2, sizeof(struct entry));
    copy = malloc(strlen(text) + 2 * lines + 2);
    if (entries == NULL || copy == NULL) {
        free(entries);
        free(copy);
        v->guest->broken = "memory";
        return;
    }
    e = entries;
    to = copy;
    for (int line = 0; *text; line++) {
        int length = strcspn(text, "\n");
        int is_title = *text != ' ';
        const char *from = text + !is_title;
        int most = length - !is_title;
        char *start = to;
        char *keys;
        most = most > 60 ? 60 : most;
        if (memchr(from, '&', most) == NULL && *from != '-' && most > 0) {
            *to++ = '&';
        }
        memcpy(to, from, most);
        to[most] = 0;
        to += most + 1;
        keys = strchr(start, '\t');
        if (keys) {
            *keys++ = 0;
        }
        if (is_title && titles < MOST_MENUS && most > 0) {
            e += titles > 0;           /* the empty entry between two menus */
            v->menus[titles].name = start;
            v->menus[titles++].entries = e;
            in_menu = 0;
        } else if (!is_title && titles && in_menu < MOST_ENTRIES && start[0]) {
            e->text = start;
            e->keys = keys;
            e->key = keys ? __gui_key(keys) : 0;
            e->id = MENU_ID + line;
            e++;
            in_menu++;
        }
        text += length;
        text += *text == '\n';
    }
    v->menus[titles].name = NULL;
    free(v->entries);
    free(v->menu_text);
    v->entries = entries;
    v->menu_text = copy;
    if (titles && v->w->menus == NULL) {
        window_menus(v->w, v->menus);
    }
    window_frame(v->w);
}

/* --- the window ----------------------------------------------------------------------------------------------------------------- */

static struct canvas *canvas_at(struct view *v, int number, int *x, int *y)
{
    struct control *c = &v->controls[number];
    *x -= c->x;
    *y -= c->y;
    return &v->extras[number].canvas;
}

static void tell_mouse(struct view *v, int number, int x, int y, int buttons, int wheel)
{
    struct canvas *c = canvas_at(v, number, &x, &y);
    char state[2];
    state[0] = buttons;
    state[1] = wheel;
    x = x < 0 ? 0 : x >= c->width ? c->width - 1 : x;
    y = y < 0 ? 0 : y >= c->height ? c->height - 1 : y;
    post(v, GUI_MOUSE, v->extras[number].id, x, y, state);
}

static int canvas_under(struct view *v, int x, int y)
{
    for (int i = v->count - 1; i >= 0; i--) {
        struct control *c = &v->controls[i];
        if (c->kind == C_OWN && !c->off && x >= c->x && x < c->x + c->width && y >= c->y && y < c->y + c->height) {
            return i;
        }
    }
    return -1;
}

static void mouse(struct view *v, int what, int a, int b)
{
    int x = a;
    int y = b;
    int number;
    if (what == W_WHEEL) {
        x = mouse_x - v->w->inner.left;
        y = mouse_y - v->w->inner.top;
    }
    number = what == W_DRAG || what == W_UP ? v->pressed - 1 : canvas_under(v, x, y);
    if (number < 0 || v->controls[number].kind != C_OWN) {
        v->pressed = 0;
        return;
    }
    switch (what) {
    case W_DOWN:
    case W_DOUBLE:
        v->pressed = number + 1;
        tell_mouse(v, number, x, y, 1, 0);
        break;
    case W_DRAG:
        tell_mouse(v, number, x, y, 1, 0);
        break;
    case W_UP:
        v->pressed = 0;
        tell_mouse(v, number, x, y, 0, 0);
        break;
    case W_RIGHT:
        tell_mouse(v, number, x, y, 3, 0);
        tell_mouse(v, number, x, y, 0, 0);
        break;
    case W_WHEEL:
        tell_mouse(v, number, x, y, 0, a);
        break;
    case W_MOVE:
        tell_mouse(v, number, x, y, 0, 0);
        break;
    }
}

static void paint_view(struct view *v)
{
    for (int i = 0; i < v->count; i++) {
        struct control *c = &v->controls[i];
        struct extra *x = &v->extras[i];
        if (!is_visible(c->x, c->y, c->width, c->height)) {
            continue;
        }
        if (x->kind == GUI_CANVAS && x->canvas.pixels) {
            d_bitmap(c->x, c->y, x->canvas.width, x->canvas.height, x->canvas.pixels);
        } else if (x->kind == GUI_BAR) {
            d_sunken(c->x, c->y, c->width, c->height, C_LIGHT);
            d_fill(c->x + 1, c->y + 1, (c->width - 2) * c->value / 100, c->height - 2, C_TITLE);
        } else if (x->kind == GUI_LABEL && x->rows > 1 && x->text) {
            const char *line = x->text;
            for (int k = 0; k < x->rows && line; k++) {
                char part[90];
                int length = strcspn(line, "\n");
                strlcpy(part, line, length < 89 ? length + 1 : 90);
                d_text(c->x, c->y + k * GUI_CELL_HEIGHT, part, c->off ? C_SHADE : C_INK);
                line = line[length] ? line + length + 1 : NULL;
            }
        }
    }
}

static void command(struct view *v, int id, int what)
{
    struct control *c;
    struct extra *x;
    if (id >= MENU_ID) {
        post(v, GUI_MENU, 0, id - MENU_ID, 0, NULL);
        return;
    }
    c = &v->controls[id];
    x = &v->extras[id];
    switch (x->kind) {
    case GUI_BUTTON:
        post(v, GUI_CLICK, x->id, 0, 0, NULL);
        break;
    case GUI_CHECK:
    case GUI_CHOICE:
        post(v, GUI_CHANGE, x->id, c->value, 0, NULL);
        break;
    case GUI_LIST:
        post(v, what == TAKEN ? GUI_TAKEN : GUI_CHANGE, x->id, c->value, 0, NULL);
        break;
    case GUI_FIELD:
        if (strcmp(x->text, c->text) != 0) {
            strcpy(x->text, c->text);
            post(v, GUI_CHANGE, x->id, 0, 0, c->text);
        }
        break;
    }
}

static void size_changed(struct view *v)
{
    int cols = (v->w->width - 2 * MARGIN) / GUI_CELL_WIDTH;
    int rows = (v->w->height - 2 * MARGIN) / GUI_CELL_HEIGHT;
    if (cols != v->cols || rows != v->rows) {
        v->cols = cols;
        v->rows = rows;
        post(v, GUI_SIZE, 0, cols, rows, NULL);
    }
    window_changed(v->w);
}

static void end_it(struct guest *g);

/* The program decides whether its window closes. When it does not even read the question, the user may end it. */
static void close_pressed(struct view *v)
{
    struct guest *g = v->guest;
    int console = g->console;
    int serial = g->serial;
    char text[80];
    if (g->deaf) {
        snprintf(text, sizeof(text), "%s does not answer. End it?", g->name);
        if (message(I_WARNING, "End a program", text, "&End it|&Wait") == 0) {
            g = guests[console - FIRST_CONSOLE];       /* the desktop went on meanwhile */
            if (g && g->serial == serial) {
                end_it(g);
            }
        }
        return;
    }
    post(v, GUI_CLOSE, 0, 0, 0, NULL);
    g->check_at = dos_millis() + DEAF_AFTER;
}

static int view_run(struct window *w, int what, int a, int b)
{
    struct view *v = w->data;
    switch (what) {
    case W_PAINT:
        paint_view(v);
        break;
    case W_SIZE:
        size_changed(v);
        break;
    case W_FOCUS:
        if (w->focus >= 0) {
            control_changed(w, &w->controls[w->focus]);
        }
        break;
    case W_KEY:
        post(v, GUI_KEY, w->focus >= 0 ? v->extras[w->focus].id : 0, a, 0, NULL);
        return 1;
    case W_DOWN:
    case W_DOUBLE:
    case W_DRAG:
    case W_UP:
    case W_RIGHT:
    case W_WHEEL:
    case W_MOVE:
        mouse(v, what, a, b);
        return P_ARROW;
    case W_COMMAND:
        command(v, a, b);
        break;
    case W_STATE:
        return a == 0 ? -1 : 0;        /* leave() asks nobody: it ends the program */
    case W_CLOSE:
        close_pressed(v);
        return 1;
    case W_GONE:
        controls_forget(w);
        for (int i = 0; i < v->count; i++) {
            drop_control(v, i);
        }
        free(v->entries);
        free(v->menu_text);
        v->guest->views[v->number - 1] = NULL;
        if (v->guest->above == v->number) {
            v->guest->above = 0;
            v->guest->answered_at = 0;
        }
        free(v);
        break;
    }
    return 0;
}

/* window_open() asks the user when there are too many windows. That must not happen while we work for a guest. */
static int room_for_window(void)
{
    int free = 0;
    while (free < MOST_WINDOWS && windows[free].used) {
        free++;
    }
    return free < MOST_WINDOWS - 5;
}

static void new_view(struct guest *g, int number, int cols, int rows, const char *title)
{
    struct view *v;
    int grows = cols > GUI_GROWS / 2;
    cols -= grows ? GUI_GROWS : 0;
    cols = cols < 8 ? 8 : cols > MOST_COLS ? MOST_COLS : cols;
    rows = rows < 1 ? 1 : rows > MOST_ROWS ? MOST_ROWS : rows;
    if (g->views[number - 1]) {
        window_drop(g->views[number - 1]->w);
    }
    v = calloc(1, sizeof(struct view));
    if (v == NULL) {
        g->broken = "memory";
        return;
    }
    v->guest = g;
    v->number = number;
    v->opened_at = dos_millis();
    v->cols = cols;
    v->rows = rows;
    if (room_for_window()) {
        v->w = window_open(title, program_icon(g->name), grows ? F_SIZE : 0, cols * GUI_CELL_WIDTH + 2 * MARGIN,
                           rows * GUI_CELL_HEIGHT + 2 * MARGIN, view_run, v);
    }
    if (v->w == NULL) {
        post(v, GUI_CLOSE, 0, 0, 0, NULL);
        free(v);
        return;
    }
    v->w->least_width = 24 * GUI_CELL_WIDTH + 2 * MARGIN;
    v->w->least_height = 4 * GUI_CELL_HEIGHT + 2 * MARGIN;
    g->views[number - 1] = v;
    window_controls(v->w, v->controls, 0);
}

/* Do keys have to wait before WIN takes them for this window? They are safe in the queue of the kernel. The window may be so
   new that its program has not put anything on it yet that takes keys: what the user types ahead belongs to the field that
   comes in a moment. Or it is a question that has its answer and goes away in a moment. Or the program is so busy that no
   more events fit; but not for ever, because Alt+F4 has to wait as well. */
int guest_not_ready(struct window *w)
{
    struct view *v;
    struct guest *g;
    int now;
    if (w == NULL || w->run != view_run) {
        return 0;
    }
    v = w->data;
    g = v->guest;
    now = dos_millis();
    return w->focus < 0 && now - v->opened_at < OPENING
        || g->above == v->number && g->answered_at && now - g->answered_at < CLOSING
        || g->event_count > MOST_EVENTS - 9 && now - g->read_at < PATIENCE;
}

/* The window that must be answered before this one gets anything, or NULL */
struct window *guest_instead(struct window *w)
{
    struct view *v = w->data;
    struct guest *g;
    if (w->run != view_run) {
        return NULL;
    }
    g = v->guest;
    return g->above && g->above != v->number && g->views[g->above - 1] ? g->views[g->above - 1]->w : NULL;
}

/* --- requests --------------------------------------------------------------------------------------------------------------------- */

static void drew(struct view *v, int number, int x1, int y1, int x2, int y2)
{
    struct control *c = &v->controls[number];
    struct rect r;
    struct rect all;
    r.left = c->x + (x1 < x2 ? x1 : x2);
    r.right = c->x + (x1 < x2 ? x2 : x1) + 1;
    r.top = c->y + (y1 < y2 ? y1 : y2);
    r.bottom = c->y + (y1 < y2 ? y2 : y1) + 1;
    set_rect(&all, c->x, c->y, c->width, c->height);
    if (!cut(&r, &all)) {
        return;
    }
    if (v->drawn.right > v->drawn.left) {
        v->drawn.left = v->drawn.left < r.left ? v->drawn.left : r.left;
        v->drawn.top = v->drawn.top < r.top ? v->drawn.top : r.top;
        v->drawn.right = v->drawn.right > r.right ? v->drawn.right : r.right;
        v->drawn.bottom = v->drawn.bottom > r.bottom ? v->drawn.bottom : r.bottom;
    } else {
        v->drawn = r;
    }
}

static void draw(struct view *v, int number, int what, const char *n, const char *text)
{
    struct canvas *c = &v->extras[number].canvas;
    if (c->pixels == NULL) {
        return;
    }
    switch (what) {
    case R_CLEAR:
        canvas_fill(c, 0, 0, c->width, c->height, n[0]);
        drew(v, number, 0, 0, c->width, c->height);
        break;
    case R_LINE:
        canvas_line(c, n[0], n[1], n[2], n[3], n[4]);
        drew(v, number, n[0], n[1], n[2], n[3]);
        break;
    case R_FILL:
        if (n[2] > 0 && n[3] > 0) {
            canvas_fill(c, n[0], n[1], n[2], n[3], n[4]);
            drew(v, number, n[0], n[1], n[0] + n[2], n[1] + n[3]);
        }
        break;
    case R_CIRCLE:
        canvas_circle(c, n[0], n[1], n[2], n[3]);
        drew(v, number, n[0] - n[2], n[1] - n[2], n[0] + n[2], n[1] + n[2]);
        break;
    case R_DOTS:
        canvas_dots(c, n[0], n[1], n[2], text);
        drew(v, number, n[0], n[1], n[0] + n[2] - 1, n[1]);
        break;
    case R_DRAW:
        canvas_text(c, n[0], n[1], text, n[2]);
        drew(v, number, n[0] - 3, n[1], n[0] + strlen(text) * CELL_WIDTH + 3, n[1] + CELL_HEIGHT + 1);
        break;
    }
}

/* Adds a part of a long text. Returns 1 when it is complete, in g->parts. */
static int complete(struct guest *g, int flags, const char *text)
{
    int length = strlen(text);
    char *more;
    if (__trit(flags, 0) == 1) {
        free(g->parts);
        g->parts = NULL;
        g->parts_length = 0;
    }
    if (g->parts_length + length > GUI_MOST_ITEMS) {
        g->broken = "nonsense";
        return 0;
    }
    more = realloc(g->parts, g->parts_length + length + 1);
    if (more == NULL) {
        g->broken = "memory";
        return 0;
    }
    g->parts = more;
    strcpy(g->parts + g->parts_length, text);
    g->parts_length += length;
    return __trit(flags, 1) == 1;
}

static void for_window(struct view *v, int what, int id, const char *n, const char *text)
{
    struct guest *g = v->guest;
    int number;
    switch (what) {
    case R_TITLE:
        window_title(v->w, text);
        return;
    case R_CLOSE:
        window_drop(v->w);
        return;
    case R_ABOVE:
        g->above = v->number;
        g->answered_at = 0;
        window_center(v->w);
        window_raise(v->w);
        return;
    case R_CONTROL:
        if (n[0] < GUI_LABEL || n[0] > GUI_BAR || n[3] < 0 || n[3] > 243 || n[4] < 0 || n[4] > 243) {
            g->broken = "nonsense";
        } else {
            set_control(v, id, n, text);
        }
        return;
    case R_MENU:
        if (complete(g, n[0], text)) {
            set_menu(v, g->parts);
        }
        return;
    }
    number = find(v, id);
    if (what == R_ITEMS) {
        if (complete(g, n[0], text) && number >= 0 && v->extras[number].kind == GUI_LIST) {
            char *all = g->parts;
            g->parts = NULL;
            g->parts_length = 0;
            set_items(v, number, all);
        }
        return;
    }
    if (number < 0) {
        return;                        /* no such control: a mistake that does no harm */
    }
    switch (what) {
    case R_TEXT:
        if (v->extras[number].kind == GUI_FIELD) {
            set_field(v, number, text);
        } else if (v->extras[number].kind <= GUI_CHOICE) {
            set_label(v, number, text);
        }
        break;
    case R_VALUE:
        set_value(v, number, n[0] + 19683 * n[1]);
        break;
    case R_FOCUS:
        if (!v->controls[number].off && v->extras[number].kind != GUI_LABEL && v->extras[number].kind != GUI_BAR) {
            focus_at(v->w, number);
        }
        break;
    case R_ENABLE:
        v->controls[number].off = n[0] == 0;
        control_changed(v->w, &v->controls[number]);
        controls_count(v->w, v->count);
        break;
    default:
        draw(v, number, what, n, text);
    }
}

/* record[length] is 0, so a text always ends. */
static void obey(struct guest *g, const char *record, int length)
{
    int what = record[1];
    int number = record[2];
    const char *n = record + GUI_HEAD;
    const char *text;
    if (what < R_WINDOW || what >= R_KINDS || length < GUI_HEAD + numbers[what] || number < 1 || number > GUI_MOST_WINDOWS) {
        g->broken = "nonsense";
        return;
    }
    text = n + numbers[what];
    if (what == R_DOTS && (n[2] < 1 || length < GUI_HEAD + numbers[what] + (n[2] + 2) / 3)) {
        return;
    }
    if (what == R_WINDOW) {
        new_view(g, number, n[0], n[1], text);
    } else if (what == R_COPY) {
        if (complete(g, n[0], text)) {
            char *copy = strdup(g->parts);
            if (copy) {                /* clip_set() would ask the user when there is no memory */
                free(clip_text);
                clip_text = copy;
                clip_length = strlen(copy);
            }
        }
    } else if (g->views[number - 1]) {
        for_window(g->views[number - 1], what, record[3], n, text);
    }
}

/* Reads the ring until it is empty or the time is over. Returns 1 when something was read. */
static int read_requests(struct guest *g, int *more)
{
    static char record[GUI_RECORD + 1];
    int until = dos_millis() + BUDGET;
    int count = 0;
    *more = 0;
    while (g->broken == NULL) {
        int sent = g->share->sent;
        int there;
        int length;
        int first;
        if (sent == g->taken) {
            break;
        }
        if (count % 9 == 8 && dos_millis() - until > 0) {
            *more = 1;
            break;
        }
        if (sent < 0 || sent >= GUI_REQUESTS) {
            g->broken = "nonsense";
            break;
        }
        there = (sent - g->taken + GUI_REQUESTS) % GUI_REQUESTS;
        length = g->share->requests[g->taken];
        if (length < GUI_HEAD || length > GUI_RECORD || length > there) {
            g->broken = "nonsense";
            break;
        }
        first = GUI_REQUESTS - g->taken < length ? GUI_REQUESTS - g->taken : length;
        memcpy(record, g->share->requests + g->taken, first);  /* a copy: it cannot change while we look at it */
        memcpy(record + first, g->share->requests, length - first);
        record[length] = 0;
        if (record[1] == R_WINDOW && dialog_on_top()) {
            break;                     /* nothing may cover a question; we look again soon */
        }
        g->taken = (g->taken + length) % GUI_REQUESTS;
        g->share->taken = g->taken;
        count++;
        obey(g, record, length);
    }
    return count > 0;
}

/* --- the end of a guest --------------------------------------------------------------------------------------------------------------- */

struct notice { char line[GUI_TEXT_ROWS][81]; int lines; struct control ok; };

static int notice_run(struct window *w, int what, int a, int b)
{
    struct notice *n = w->data;
    switch (what) {
    case W_PAINT:
        d_picture(15, 14, &win_icons[I_NOTICE]);
        for (int i = 0; i < n->lines; i++) {
            d_text(66, 16 + (n->lines == 1 ? 8 : n->lines == 2 ? 2 : 0) + i * 14, n->line[i], C_INK);
        }
        break;
    case W_KEY:
        if (KEY_CODE(a) == KEY_ENTER || KEY_CODE(a) == KEY_ESC) {
            window_drop(w);
            return 1;
        }
        break;
    case W_COMMAND:
        window_drop(w);
        break;
    case W_GONE:
        free(n);
        break;
    }
    return 0;
}

/* Says what happened. Unlike message() it does not wait for the answer, because nothing here may wait. */
static void show_notice(const char *title, struct notice *from)
{
    struct notice *n = malloc(sizeof(struct notice));
    struct window *w;
    int width = 150;
    if (n == NULL || !room_for_window()) {
        free(n);
        return;
    }
    *n = *from;
    for (int i = 0; i < n->lines; i++) {
        int wide = text_width(n->line[i]);
        width = wide > width ? wide : width;
    }
    memset(&n->ok, 0, sizeof(struct control));
    n->ok.kind = C_BUTTON;
    n->ok.text = "&OK";
    n->ok.x = (width + 84 - 72) / 2;
    n->ok.y = 66;
    n->ok.width = 72;
    n->ok.height = 22;
    w = window_open(title, I_NOTICE, 0, width + 84, 98, notice_run, n);
    if (w == NULL) {
        free(n);
        return;
    }
    window_controls(w, &n->ok, 1);
    window_center(w);
}

/* What the program has printed, or the kernel when it stopped the program */
static void last_words(struct guest *g, struct notice *n)
{
    int *cell = (int *)((char *)g->share - GUI_SHARE_AT);
    n->lines = 0;
    for (int row = 0; row < GUI_TEXT_ROWS; row++) {
        char *line = n->line[n->lines];
        int length = 0;
        for (int i = 0; i < 80; i++) {
            line[i] = (char)*cell++;
            line[i] = line[i] < ' ' ? ' ' : line[i];
            if (line[i] != ' ') {
                length = i + 1;
            }
        }
        line[length] = 0;
        n->lines += length > 0;
    }
}

/* Takes everything of a guest away. The program has ended, or it ends by this. */
static void forget(struct guest *g)
{
    for (int i = 0; i < GUI_MOST_WINDOWS; i++) {
        if (g->views[i]) {
            window_drop(g->views[i]->w);
        }
    }
    dos_winclose(g->console);          /* with the program in it */
    if (!g->terminal && g->pid) {
        dos_wait(g->pid);              /* takes it out of the table of processes */
    }
    guests[g->console - FIRST_CONSOLE] = NULL;
    while (g->event_count) {
        take_event_out(g, g->event_count - 1);
    }
    free(g->parts);
    free(g);
}

static void end_it(struct guest *g)
{
    struct procinfo p;
    if (g->terminal) {                 /* the number may belong to another program by now: only if it is still there */
        for (int i = 0; dos_procinfo(i, &p) > 0; i++) {
            if (p.pid == g->pid && p.console == g->terminal && p.state != PROC_ENDED) {
                dos_kill(g->pid);
                break;
            }
        }
    }
    forget(g);
}

static void break_off(struct guest *g)
{
    struct notice n;
    char name[18];
    strcpy(name, g->name);
    n.lines = 1;
    snprintf(n.line[0], 81, strcmp(g->broken, "memory") == 0 ? "%s was ended: there is not enough memory for what it shows."
             : "%s was ended: what it has sent to WIN makes no sense.", name);
    end_it(g);
    show_notice(name, &n);
}

/* --- looking after them ------------------------------------------------------------------------------------------------------------------ */

static int sooner(int a, int b)
{
    return a < b ? a : b;
}

static void show_drawn(struct guest *g)
{
    for (int i = 0; i < GUI_MOST_WINDOWS; i++) {
        struct view *v = g->views[i];
        if (v && v->drawn.right > v->drawn.left) {
            window_part(v->w, v->drawn.left, v->drawn.top, v->drawn.right - v->drawn.left, v->drawn.bottom - v->drawn.top);
            v->drawn.right = v->drawn.left;
        }
    }
}

static void name_views(struct guest *g)
{
    static const char mark[] = " (no answer)";
    for (int i = 0; i < GUI_MOST_WINDOWS; i++) {
        if (g->views[i]) {
            struct window *w = g->views[i]->w;
            char title[60];
            char *end;
            strcpy(title, w->title);
            end = strstr(title, mark);
            if (end) {
                *end = 0;
            }
            if (g->deaf) {
                title[60 - sizeof(mark)] = 0;
                strcat(title, mark);
            }
            window_title(w, title);
        }
    }
}

/* Returns the milliseconds until it wants to be looked at again. */
static int look_at(struct guest *g, int held)
{
    int next = 1000;
    int now = dos_millis();
    int wake_at = g->share->wake_at;
    int more = 0;
    if (!held) {
        struct wininfo info;
        int is_over = dos_wininfo(g->console, &info, -500) < 0;        /* from here on the page may be gone */
        if (is_over || !g->terminal && info.front == 0) {
            struct notice n;
            char name[18];
            strcpy(name, g->name);
            n.lines = 0;
            if (!is_over) {
                last_words(g, &n);
            }
            forget(g);
            if (n.lines) {
                show_notice(name, &n);
            }
            return 0;
        }
        if (read_requests(g, &more) && g->share->full) {
            wake(g);
        }
        next = more ? 0 : g->share->sent != g->taken ? 50 : next;
        hand_out(g);
        if (g->broken) {
            break_off(g);
            return 0;
        }
        if (more || g->share->full) {  /* it is in the middle of a picture: show it when it is ready, but not too late */
            g->show_at = g->show_at ? g->show_at : now + 150;
        } else {
            g->show_at = 0;
        }
        if (g->show_at == 0 || g->show_at - now <= 0) {
            show_drawn(g);
            g->show_at = 0;
        } else {
            next = sooner(next, g->show_at - now);
        }
        if (g->check_at || g->deaf) {
            int fine = has_read_all(g);
            if (!fine && g->check_at && g->check_at - now <= 0) {
                g->deaf = 1;
                g->check_at = 0;
                name_views(g);
            } else if (fine) {
                g->check_at = 0;
                if (g->deaf) {
                    g->deaf = 0;
                    name_views(g);
                }
            }
            next = sooner(next, g->check_at ? g->check_at - now + 10 : 200);
        }
        if (g->event_count) {
            next = sooner(next, 100);
        }
    }
    if (wake_at) {
        if (wake_at - now <= 0) {
            g->share->wake_at = 0;
            wake(g);
        } else {
            next = sooner(next, wake_at - now);
        }
    }
    return held ? sooner(next, 30) : next;
}

/* Called whenever WIN has nothing else to do. While a menu is open or a frame follows the mouse, no window may come or go. */
int guests_look(void)
{
    int next = 1000;
    int held = windows_held();
    for (int i = 0; i < CONSOLES; i++) {
        if (guests[i]) {
            next = sooner(next, look_at(guests[i], held));
        }
    }
    return next < 0 ? 0 : next;
}

int guest_has(int console)
{
    return guests[console - FIRST_CONSOLE] != NULL;
}

/* How many run that have no terminal. Those in a terminal are counted there. */
int guests_busy(void)
{
    int count = 0;
    for (int i = 0; i < CONSOLES; i++) {
        count += guests[i] && !guests[i]->terminal;
    }
    return count;
}

/* --- the beginning ------------------------------------------------------------------------------------------------------------------------- */

static struct guest *new_guest(int console, const char *name)
{
    static int serial;
    struct wininfo info;
    struct guest *g = calloc(1, sizeof(struct guest));
    if (g == NULL || dos_wininfo(console, &info, -500) < 0) {
        free(g);
        return NULL;
    }
    g->serial = ++serial;
    g->console = console;
    strlcpy(g->name, name, sizeof(g->name));
    g->share = (struct gui_share *)(info.page + GUI_SHARE_AT);
    memset(g->share, 0, sizeof(struct gui_share));
    g->share->number = console;
    g->share->magic = GUI_MAGIC;
    guests[console - FIRST_CONSOLE] = g;
    return g;
}

/* A program in a terminal has called gui_start(). It has opened a console one column wide; the rows are the number of its
   terminal. It gets the address of the page as a key, which no keyboard can send. */
int guest_adopt(int console, int terminal)
{
    struct wininfo info;
    struct guest *g;
    int page;
    if (dos_wininfo(terminal, &info, 20) < 0 || info.front <= 0) {
        return 0;
    }
    g = new_guest(console, info.name);
    if (g == NULL) {
        return 0;
    }
    g->terminal = terminal;
    g->pid = info.front;
    page = (int)g->share - GUI_SHARE_AT;
    dos_winsize(console, 80, GUI_TEXT_ROWS);
    if (dos_wintype(terminal, -page) <= 0) {
        forget(g);
    }
    return 1;
}

/* Was this program built with gui.h? The header of the .EXE says so. */
int guest_program(const char *path)
{
    char header[20];
    int f = dos_open(path, O_READ);
    int count;
    if (f < 0) {
        return 0;
    }
    count = dos_read(f, header, sizeof(header));
    dos_close(f);
    return count == sizeof(header) && header[0] == 'T' && header[1] == 'X' && header[18] == 1;
}

/* Starts it in a console that no window shows. */
int guest_start(const char *path, char **argv)
{
    int console = dos_winopen(80, GUI_TEXT_ROWS);
    char name[18];
    struct guest *g;
    int pid;
    if (console < 0) {
        message(I_NOTICE, "Too many programs", console == E_MANYOPEN
                ? "Nine programs and terminals are open already. Close one of them first."
                : "There is not enough memory for another program.", "&OK");
        return console;
    }
    strlcpy(name, path_name(path), sizeof(name));
    *path_extension(name) = 0;
    for (char *c = name; *c; c++) {
        *c = toupper(*c);
    }
    g = new_guest(console, name);
    if (g == NULL) {
        dos_winclose(console);
        problem(path, E_NOMEM);
        return E_NOMEM;
    }
    pointer_shape(P_BUSY);
    pid = spawn_with(path, argv, SPAWN_ON(console), NULL);
    pointer_shape(P_ARROW);
    if (pid < 0) {
        forget(g);
        problem(path, pid);
        return pid;
    }
    g->pid = pid;
    return 0;
}
