/* window.c - the windows and what happens in them. The kernel keeps the consoles; here is where they are shown. */
#include "desk.h"

struct win windows[MOST];
struct win *order[MOST];
int shown;

struct win *active(void)
{
    return shown ? order[shown - 1] : NULL;
}

/* --- size and place --- */

/* Works the border out. Only a normal window has one; a large one has its buttons in the bar. */
static void measure(struct win *w)
{
    int border = w->state == S_NORMAL;
    w->left = w->col - border;
    w->top = w->row - border;
    w->right = w->col + w->cols + border;
    w->bottom = w->row + w->rows + border;
}

static void cell_text(int *cells, int from, int to, const char *text, int attr)
{
    while (from < to && *text) {
        cells[from++] = *text++ + 19683 * attr;
    }
}

static void cell_fill(int *cells, int count, int c, int attr)
{
    int value = c + 19683 * attr;
    while (count-- > 0) {
        *cells++ = value;
    }
}

/* " 1 Terminal          (down) (up) (x) " - and the lower border, where an ended program leaves its last word. */
void window_frame(struct win *w)
{
    int on = w == active();
    int title = on ? A_ACTIVE : A_IDLE;
    int border = on ? A_BORDER : A_BORDER_OFF;
    int width = w->cols + 2;
    char text[60];
    const char *closes = width < 24 ? " Enter closes " : " Ended. Enter closes. ";
    if (w->front && strcmp(w->name, "COMMAND") != 0 && strnicmp(w->label, w->name, strlen(w->name)) != 0) {
        snprintf(w->title, sizeof(w->title), "%s: %s", w->label, w->name);
    } else {
        strlcpy(w->title, w->label, sizeof(w->title));
    }
    cell_fill(w->head, width, ' ', title);
    w->head[1] = '1' + (w - windows) + 19683 * title;
    cell_text(w->head, 3, width - 10, w->title, title);
    cell_text(w->head, width - 9, width, " \u{2193}  \u{2191}  \u{D7} ", title);
    w->side = '\u{2502}' + 19683 * border;
    cell_fill(w->foot, width, '\u{2500}', border);
    w->foot[0] = '\u{2514}' + 19683 * border;
    w->foot[width - 1] = '\u{2518}' + 19683 * border;
    if (w->ended) {
        snprintf(text, sizeof(text), w->code && width >= 38 ? " Ended with code %d. Enter closes. " : closes, w->code);
        cell_text(w->foot, 2, width - 1, text, on ? A_HINT : A_IDLE);
    }
}

/* Shows the window at another place. While somebody drags its corner the program is not told yet. */
void window_place(struct win *w, int col, int row, int cols, int rows)
{
    int visible = !w->hidden;
    if (visible) {
        damage_window(w);
    }
    w->col = col;
    w->row = row;
    w->cols = cols;
    w->rows = rows;
    measure(w);
    window_frame(w);
    if (visible) {
        damage_window(w);
    }
}

void give_focus(void)
{
    struct win *w = active();
    if (w == NULL || w->ended || popups) {
        dos_winfocus(0, 0, 0);
    } else {
        dos_winfocus(w->number, w->col, w->row);
    }
}

void window_settle(struct win *w)
{
    dos_winsize(w->number, w->cols, w->rows);
    w->quiet = 0;
    give_focus();
}

void window_state(struct win *w, int state)
{
    if (w->state == S_NORMAL) {
        w->normal[0] = w->col;
        w->normal[1] = w->row;
        w->normal[2] = w->cols;
        w->normal[3] = w->rows;
    }
    damage_window(w);
    w->state = state;
    if (state == S_NORMAL) {
        window_place(w, w->normal[0], w->normal[1], w->normal[2], w->normal[3]);
    } else if (state == S_LARGE) {
        window_place(w, 0, 1, COLS, ROWS - 1);
    } else {
        window_place(w, 0, 0, COLS, ROWS);
    }
    window_settle(w);
    bar_paint(-1);
}

/* --- the pile --- */

static void take_out(struct win *w)
{
    int i = 0;
    while (i < shown && order[i] != w) {
        i++;
    }
    if (i == shown) {
        return;
    }
    shown--;
    while (i < shown) {
        order[i] = order[i + 1];
        i++;
    }
}

/* After any change of the pile: the window that is on top now looks different, and so does the one before. */
static void top_changed(struct win *before)
{
    struct win *now = active();
    if (before != now) {
        if (before && before->number && !before->hidden) {
            window_frame(before);
            damage_window(before);
        }
        if (now) {
            window_frame(now);
            damage_window(now);
        }
    }
    give_focus();
    bar_paint(-1);
}

void window_raise(struct win *w)
{
    struct win *before = active();
    take_out(w);
    order[shown++] = w;
    if (w->hidden) {
        w->hidden = 0;
        w->quiet = 0;
        damage_window(w);
    }
    top_changed(before);
}

void window_hide(struct win *w)
{
    struct win *before = active();
    damage_window(w);
    take_out(w);
    w->hidden = 1;
    top_changed(before);
}

/* Forward: the lowest window comes to the top. Backward: the one on top goes to the bottom. Hidden ones are left
   out, they come back with their number or a click in the bar. */
void window_next(int step)
{
    struct win *before = active();
    if (shown < 2) {
        for (int i = 0; i < MOST; i++) {
            struct win *w = &windows[i];
            if (w->number && w->hidden) {
                window_raise(w);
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
    damage_window(before);
    top_changed(before);
}

/* --- opening and closing --- */

static struct win *set_up(int number, const char *label, int cols, int rows, int state)
{
    struct win *w = &windows[number - FIRST_WINDOW];
    int step = (w - windows) % 5;
    memset(w, 0, sizeof(struct win));
    w->number = number;
    w->hidden = 1;                     /* until window_raise() */
    strlcpy(w->label, label, sizeof(w->label));
    if (cols > COLS - 2) {
        cols = COLS - 2;
    }
    if (rows > ROWS - 3) {
        rows = ROWS - 3;
    }
    /* Each new window lies a little to the right of and below the one before, as far as there is room. */
    w->normal[0] = 2 + 3 * step;
    w->normal[1] = 3 + step;
    if (w->normal[0] + cols > COLS - 1) {
        w->normal[0] = COLS - 1 - cols;
    }
    if (w->normal[1] + rows > ROWS - 1) {
        w->normal[1] = ROWS - 1 - rows;
    }
    w->normal[2] = cols;
    w->normal[3] = rows;
    w->state = state;
    if (state == S_NORMAL) {
        window_place(w, w->normal[0], w->normal[1], cols, rows);
    } else {
        window_place(w, 0, state == S_LARGE, COLS, state == S_LARGE ? ROWS - 1 : ROWS);
    }
    return w;
}

static void read_page(struct win *w)
{
    struct wininfo info;
    if (dos_wininfo(w->number, &info, 0) >= 0) {
        w->page = (int *)info.page;
    }
}

struct win *window_new(const char *label, int cols, int rows, int state)
{
    int number = dos_winopen(state == S_NORMAL ? cols : COLS, state == S_NORMAL ? rows : ROWS - (state == S_LARGE));
    struct win *w;
    if (number < 0) {
        if (number == E_MANYOPEN) {
            message("No more windows", "There are nine windows already. Close one of them first.", "&OK", 0);
        } else {
            message("No more windows", "There is not enough memory for another window.", "&OK", 0);
        }
        return NULL;
    }
    w = set_up(number, label, cols, rows, state);
    if (w->state == S_NORMAL && (w->cols != cols || w->rows != rows)) {
        dos_winsize(number, w->cols, w->rows);
    }
    read_page(w);
    window_raise(w);
    return w;
}

/* A program in one of our windows has opened this one by itself, as FILES does. */
void window_adopt(int number)
{
    struct wininfo info;
    struct win *w;
    int state;
    if (dos_wininfo(number, &info, 0) < 0) {
        return;                        /* no window, or not ours */
    }
    state = info.cols == COLS && info.rows >= ROWS - 1 ? S_LARGE : S_NORMAL;
    w = set_up(number, "", info.cols, info.rows, state);
    dos_winsize(number, w->cols, w->rows);
    w->page = (int *)info.page;
    window_raise(w);
}

void window_drop(struct win *w)
{
    struct win *before = active();
    if (!w->hidden) {
        damage_window(w);
    }
    take_out(w);
    dos_winclose(w->number);
    if (w->child) {
        dos_wait(w->child);            /* takes it out of the table of processes; it ends in a moment */
    }
    w->number = 0;
    top_changed(before == w ? NULL : before);
}

int window_busy(struct win *w)
{
    int idle_shell = w->programs == 1 && w->waiting && strcmp(w->name, "COMMAND") == 0;
    return w->programs > 0 && !idle_shell;
}

void window_close(struct win *w)
{
    int number = w->number;
    char text[160];
    windows_look(1);                   /* the last word on what runs there */
    if (w->number != number) {
        return;
    }
    if (window_busy(w)) {
        snprintf(text, sizeof(text), "%s is still running in window %d.\nClosing ends it. What it has not saved is lost.",
                 w->name[0] ? w->name : "A program", w - windows + 1);
        if (message("Close window", text, "&Close|&Keep", 1) != 0 || w->number != number) {
            return;
        }
    }
    window_drop(w);
}

/* Puts all visible windows beside each other: 1, 2, 2 x 2, 3 x 2 or 3 x 3 of them. */
void windows_arrange(void)
{
    int across = shown > 4 ? 3 : shown > 1 ? 2 : 1;
    int down = shown > 0 ? (shown + across - 1) / across : 1;
    for (int i = 0; i < shown; i++) {
        struct win *w = order[i];
        int here = i / across == down - 1 ? shown - across * (down - 1) : across;      /* the last row may be shorter */
        int left = i % across * COLS / here;
        int right = (i % across + 1) * COLS / here;
        int top = 1 + i / across * (ROWS - 2) / down;
        int bottom = 1 + (i / across + 1) * (ROWS - 2) / down;
        w->state = S_NORMAL;
        window_place(w, left + 1, top + 1, right - left - 2, bottom - top - 2);
        window_settle(w);
    }
    damage(0, 0, COLS, ROWS);
    bar_paint(-1);
}

/* --- news from the kernel --- */

/* A program that has drawn a screen of its own leaves nothing behind, and a shell that was left is done with. */
static int page_is_blank(struct win *w)
{
    int *cell = w->page;
    for (int i = 0; i < ROWS * COLS; i++) {
        if ((char)*cell++ != ' ') {
            return 0;
        }
    }
    return 1;
}

static void program_ended(struct win *w)
{
    if (w->child) {
        w->name[0] = w->name[0] ? w->name[0] : '?';
        w->code = dos_wait(w->child);
        w->child = 0;
    }
    if (strcmp(w->label, "Terminal") == 0 || page_is_blank(w)) {
        window_drop(w);
        return;
    }
    w->ended = 1;
    window_frame(w);
    if (!w->hidden) {
        damage_window(w);
    }
    give_focus();
}

/* How long the next look at the page may wait when it is not certain that there is something new. A program that
   only seems to work must not keep the processor busy with looking; one that paints is looked at often. */
static int patience(struct win *w)
{
    if (w->hidden) {
        return -500;
    }
    if (w->quiet < 4) {
        return 20;
    }
    if (!w->paints) {
        return -500;                   /* it only prints, and that the kernel sees */
    }
    return w->quiet < 12 ? 60 : 240;
}

static void look_at(struct win *w)
{
    struct wininfo info;
    int new_front;
    int empty;
    if (dos_wininfo(w->number, &info, patience(w)) < 0) {
        window_drop(w);                /* who had opened it could not start his program and has closed it again */
        return;
    }
    empty = info.front < 0;            /* its program is still being read from the disk */
    if (empty) {
        info.front = 0;
    }
    w->cursor_col = info.col;
    w->cursor_row = info.row;
    w->shape = info.shape;
    w->programs = info.programs;
    w->waiting = info.waiting;
    w->fullscreen = info.fullscreen;
    new_front = info.front != w->front;
    if (new_front) {
        w->front = info.front;
        w->quiet = 0;
        w->paints = 0;
        if (info.front) {
            strlcpy(w->name, info.name, sizeof(w->name));
            if (w->label[0] == 0) {
                strlcpy(w->label, info.name, sizeof(w->label));
            }
            if (w->ended) {
                w->ended = 0;
                give_focus();
            }
        }
        window_frame(w);
        if (!w->hidden) {
            damage(w->left, w->top, w->right, w->row);
        }
        bar_paint(-1);
    }
    if (!w->hidden) {
        if (info.last >= w->rows) {
            info.last = w->rows - 1;
        }
        if (info.first <= info.last) {
            damage(w->col, w->row + info.first, w->col + w->cols, w->row + info.last + 1);
            paint();
        }
        if (info.maybe) {
            if (paint_text(w)) {
                w->paints = 1;
                w->quiet = 0;
            } else {
                w->quiet++;
            }
        }
    }
    if (info.front == 0 && !w->ended && !empty) {
        program_ended(w);              /* perhaps it was so short that we have never seen it */
    }
}

void windows_look(int everything)
{
    for (int i = 0; i < MOST; i++) {
        if (windows[i].number) {
            look_at(&windows[i]);
        } else if (everything) {
            window_adopt(FIRST_WINDOW + i);
        }
    }
}
