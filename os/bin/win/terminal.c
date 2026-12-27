/* terminal.c - text programs in windows. Such a window is a console of the kernel, as in DESK: the program in it prints,
   reads keys and does not know about windows. WIN looks at the page of the console and draws the cells that are new. */
#include "win.h"

#define FIRST_CONSOLE 3
#define TERMINALS     9                /* the kernel has no more */
#define COLS          80
#define ROWS          25
#define MARGIN_X      3
#define MARGIN_Y      2

struct terminal {
    struct window *w;                  /* NULL: this console is not in use */
    int console;
    int *page;
    int cols, rows;
    int col, row, shape;               /* the cursor */
    int child;                         /* the program that we started, 0 when another one did */
    int front;                         /* pid of the program in the foreground, 0 when none is left */
    int programs;
    int waiting;
    int ended;
    int paints;                        /* it writes into its page without telling */
    int quiet;                         /* so many looks in a row found nothing new */
    int pasted;                        /* so much of `paste` is typed */
    int buttons;
    char *paste;
    char name[18];
    char label[40];
    int cells[COLS * ROWS];            /* what the window shows */
};

static struct terminal terminals[TERMINALS];

static void name_window(struct terminal *t)
{
    char title[70];
    if (t->ended) {
        snprintf(title, sizeof(title), "%s (ended, Enter closes)", t->label);
    } else if (t->front && strcmp(t->name, "COMMAND") != 0 && strnicmp(t->label, t->name, strlen(t->name)) != 0) {
        snprintf(title, sizeof(title), "%s: %s", t->label, t->name);
    } else {
        strlcpy(title, t->label, sizeof(title));
    }
    window_title(t->w, title);
}

static void cell_changed(struct terminal *t, int col, int row, int count)
{
    window_part(t->w, MARGIN_X + col * CELL_WIDTH, MARGIN_Y + row * CELL_HEIGHT, count * CELL_WIDTH, CELL_HEIGHT);
}

/* Takes over what is new in a row. Returns 1 when there was something. */
static int take_row(struct terminal *t, int row)
{
    int *old = t->cells + row * COLS;
    int *new = t->page + row * COLS;
    int first = 0;
    int last = t->cols - 1;
    if (memcmp(old, new, 2 * t->cols) == 0) {
        return 0;
    }
    while (first < last && old[first] == new[first]) {
        first++;
    }
    while (last > first && old[last] == new[last]) {
        last--;
    }
    memcpy(old + first, new + first, 2 * (last - first + 1));
    cell_changed(t, first, row, last - first + 1);
    return 1;
}

/* A page that has scrolled is recognized: its first row stands further down in what the window shows. Then the picture
   is moved, too, and only the new rows are drawn. */
static void take_scrolling(struct terminal *t)
{
    for (int by = 1; by <= t->rows / 2; by++) {
        int same = 0;
        while (same < t->rows - by && memcmp(t->page + same * COLS, t->cells + (same + by) * COLS, 2 * t->cols) == 0) {
            same++;
        }
        if (same >= t->rows - by - 1) {
            cell_changed(t, t->col, t->row, 1);        /* the cursor must not come along */
            memmove(t->cells, t->cells + by * COLS, 2 * COLS * (t->rows - by));
            window_scroll(t->w, MARGIN_X, MARGIN_Y, t->cols * CELL_WIDTH, t->rows * CELL_HEIGHT, by * CELL_HEIGHT);
            cell_changed(t, t->col, t->row - by, 1);
            return;
        }
    }
}

static int take_rows(struct terminal *t, int first, int last)
{
    int found = 0;
    if (first == 0 && last >= t->rows - 1 && memcmp(t->page, t->cells, 2 * t->cols) != 0) {
        take_scrolling(t);
    }
    for (int row = first; row <= last && row < t->rows; row++) {
        found += take_row(t, row);
    }
    return found;
}

static void paint_page(struct terminal *t)
{
    struct window *w = t->w;
    d_fill(0, 0, w->width, MARGIN_Y, BLACK);
    d_fill(0, MARGIN_Y, MARGIN_X, w->height, BLACK);
    d_fill(MARGIN_X + t->cols * CELL_WIDTH, MARGIN_Y, w->width, w->height, BLACK);
    d_fill(0, MARGIN_Y + t->rows * CELL_HEIGHT, w->width, w->height, BLACK);
    for (int row = 0; row < t->rows; row++) {
        d_cells(MARGIN_X, MARGIN_Y + row * CELL_HEIGHT, t->cells + row * COLS, t->cols);
    }
    if (t->shape >= 0 && !t->ended && t->row < t->rows) {
        int high = t->shape > 0 ? CELL_HEIGHT : 2;
        d_fill(MARGIN_X + t->col * CELL_WIDTH, MARGIN_Y + t->row * CELL_HEIGHT + CELL_HEIGHT - high, CELL_WIDTH, high,
               w == active() ? WHITE : C_SHADE);
    }
}

/* --- keys and the mouse for the program ------------------------------------------------------------------------------ */

void terminals_focus(void)
{
    struct window *top = active();
    int console = 0;
    for (int i = 0; i < TERMINALS; i++) {
        if (terminals[i].w && terminals[i].w == top && !terminals[i].ended) {
            console = terminals[i].console;
        }
    }
    dos_winfocus(console, 0, 0);       /* its keys go there without a way through WIN */
}

static void hand_on(struct terminal *t, int x, int y, int buttons, int wheel)
{
    struct mouse m;
    m.col = (x - MARGIN_X) / CELL_WIDTH;
    m.row = (y - MARGIN_Y) / CELL_HEIGHT;
    m.col = m.col < 0 ? 0 : m.col >= t->cols ? t->cols - 1 : m.col;
    m.row = m.row < 0 ? 0 : m.row >= t->rows ? t->rows - 1 : m.row;
    m.px = m.col * 3 + 1;
    m.py = m.row * 6 + 3;
    m.buttons = buttons;
    m.wheel = wheel;
    t->buttons = buttons;
    dos_winmouse(t->console, &m);
}

/* Types the clipboard. The keyboard queue of a console is short, so it goes in pieces. */
static void type_on(struct terminal *t)
{
    while (t->paste && t->paste[t->pasted]) {
        int c = t->paste[t->pasted];
        int code = c == '\n' ? KEY_ENTER : toupper(c) < 243 ? toupper(c) : 0;
        int key = (c == '\n' ? 13 : c) + 19683 * (code > 0 ? code : 1);
        if (dos_wintype(t->console, key) <= 0) {
            t->w->timer = dos_millis() + 30;
            return;
        }
        t->pasted++;
    }
    free(t->paste);
    t->paste = NULL;
}

static void copy_text(struct terminal *t)
{
    char *text = malloc(t->rows * (t->cols + 1) + 1);
    char *to = text;
    char *end = text;
    if (text == NULL) {
        return;
    }
    for (int row = 0; row < t->rows; row++) {
        for (int col = 0; col < t->cols; col++) {
            *to = (char)t->cells[row * COLS + col];
            if (*to++ != ' ') {
                end = to;
            }
        }
        to = end;                      /* without the spaces at the end of the row */
        *to++ = '\n';
        if (to - 1 == text || to[-2] != '\n') {
            end = to;
        }
        end = to;
    }
    while (to > text && to[-1] == '\n') {
        to--;
    }
    clip_set(text, to - text);
    free(text);
}

/* --- the window ------------------------------------------------------------------------------------------------------------ */

enum { T_COPY = 1, T_PASTE, T_NEW, T_CLOSE };

static const struct entry edit_entries[] = {
    { "&Copy all text", NULL, 0, T_COPY },
    { "&Paste", NULL, 0, T_PASTE },
    { "-", NULL, 0, 0 },
    { "&New terminal", NULL, 0, T_NEW },
    { "C&lose", "Alt+F12", 0, T_CLOSE },
    { NULL, NULL, 0, 0 }
};
static const struct menu terminal_menus[] = { { "&Terminal", edit_entries }, { NULL, NULL } };

static int busy(struct terminal *t)
{
    int idle_shell = t->programs == 1 && t->waiting && strcmp(t->name, "COMMAND") == 0;
    return t->programs > 0 && !idle_shell;
}

int terminals_busy(void)
{
    int count = 0;
    terminals_look(1);
    for (int i = 0; i < TERMINALS; i++) {
        count += terminals[i].w && busy(&terminals[i]);
    }
    return count;
}

static void end(struct terminal *t)
{
    dos_winclose(t->console);
    if (t->child) {
        dos_wait(t->child);            /* takes it out of the table of processes */
        t->child = 0;
    }
    free(t->paste);
    t->paste = NULL;
    t->w = NULL;
}

static int may_close(struct terminal *t)
{
    char text[160];
    terminals_look(1);
    if (t->w == NULL || !busy(t) || leaving) {
        return 1;
    }
    snprintf(text, sizeof(text), "%s is still running. Closing the window ends it, and what it has not saved is lost.",
             t->name[0] ? t->name : "A program");
    return message(I_WARNING, "Close the terminal", text, "&Close|&Keep") == 0;
}

static int terminal_run(struct window *w, int what, int a, int b)
{
    struct terminal *t = w->data;
    int cols;
    int rows;
    switch (what) {
    case W_PAINT:
        paint_page(t);
        break;
    case W_SIZE:
        cols = (w->width - 2 * MARGIN_X) / CELL_WIDTH;
        rows = (w->height - 2 * MARGIN_Y) / CELL_HEIGHT;
        cols = cols > COLS ? COLS : cols;
        rows = rows > ROWS ? ROWS : rows;
        if (cols != t->cols || rows != t->rows) {
            t->cols = cols;
            t->rows = rows;
            dos_winsize(t->console, cols, rows);
            memcpy(t->cells, t->page, 2 * COLS * ROWS);
            t->quiet = 0;
            window_changed(w);
        }
        break;
    case W_FOCUS:
        t->w = w;                      /* the first time this happens while the window is still being opened */
        cell_changed(t, t->col, t->row, 1);
        break;
    case W_DOWN:
    case W_DOUBLE:
    case W_DRAG:
        hand_on(t, a, b, 1, 0);
        break;
    case W_UP:
        hand_on(t, a, b, 0, 0);
        break;
    case W_RIGHT:
        hand_on(t, a, b, 3, 0);
        hand_on(t, a, b, 0, 0);
        break;
    case W_WHEEL:
        hand_on(t, mouse_x - w->inner.left, mouse_y - w->inner.top, 0, a);
        break;
    case W_KEY:                        /* only when its program has ended; the others go straight to the console */
        if (t->ended && (KEY_CODE(a) == KEY_ENTER || KEY_CODE(a) == KEY_ESC || KEY_CODE(a) == KEY_SPACE)) {
            window_drop(w);
            return 1;
        }
        break;
    case W_TIMER:
        type_on(t);
        break;
    case W_STATE:
        return a == T_PASTE && (clip_text == NULL || t->ended || t->paste) ? -1 : 0;
    case W_COMMAND:
        if (a == T_COPY) {
            copy_text(t);
        } else if (a == T_PASTE) {
            t->paste = strdup(clip_text);
            t->pasted = 0;
            type_on(t);
        } else if (a == T_NEW) {
            terminal_shell();
        } else if (a == T_CLOSE) {
            window_close(w);
        }
        break;
    case W_CLOSE:
        return !may_close(t);
    case W_GONE:
        end(t);
        break;
    }
    return 0;
}

/* --- news from the kernel ------------------------------------------------------------------------------------------------------ */

/* A program that has drawn a screen of its own leaves nothing behind, and a shell that was left is done with. */
static int page_is_blank(struct terminal *t)
{
    for (int i = 0; i < ROWS * COLS; i++) {
        if ((char)t->page[i] != ' ') {
            return 0;
        }
    }
    return 1;
}

static void program_ended(struct terminal *t)
{
    if (t->child) {
        dos_wait(t->child);
        t->child = 0;
    }
    if (strcmp(t->label, "Terminal") == 0 || page_is_blank(t)) {
        window_drop(t->w);
        return;
    }
    t->ended = 1;
    name_window(t);
    window_changed(t->w);
    terminals_focus();
}

/* How long the next look at the page may wait when it is not certain that there is something new. */
static int patience(struct terminal *t)
{
    return t->w->state == SMALL || t->quiet >= 4 && !t->paints ? -500 : t->quiet < 4 ? 20 : t->quiet < 12 ? 60 : 240;
}

static void look_at(struct terminal *t)
{
    struct wininfo info;
    int empty;
    if (dos_wininfo(t->console, &info, patience(t)) < 0) {
        window_drop(t->w);             /* who had opened it could not start his program and has closed it again */
        return;
    }
    empty = info.front < 0;            /* its program is still being read from the disk */
    info.front = empty ? 0 : info.front;
    t->programs = info.programs;
    t->waiting = info.waiting;
    if (info.front != t->front) {
        t->front = info.front;
        t->quiet = 0;
        t->paints = 0;
        if (info.front) {
            strlcpy(t->name, info.name, sizeof(t->name));
            if (t->label[0] == 0) {
                strlcpy(t->label, info.name, sizeof(t->label));
            }
        }
        name_window(t);
    }
    if (info.first <= info.last) {
        take_rows(t, info.first, info.last);
    }
    if (info.maybe) {
        if (take_rows(t, 0, t->rows - 1)) {
            t->paints = 1;
            t->quiet = 0;
        } else {
            t->quiet++;
        }
    }
    if (info.col != t->col || info.row != t->row || info.shape != t->shape) {
        cell_changed(t, t->col, t->row, 1);
        t->col = info.col;
        t->row = info.row;
        t->shape = info.shape;
        cell_changed(t, t->col, t->row, 1);
    }
    if (info.front == 0 && !t->ended && !empty) {
        program_ended(t);              /* perhaps it was so short that we have never seen it */
    }
}

/* A window for a console. Without a label it gets the name of its program. */
static struct terminal *set_up(int console, const char *label, int cols, int rows)
{
    struct terminal *t = &terminals[console - FIRST_CONSOLE];
    struct wininfo info;
    if (dos_wininfo(console, &info, 0) < 0) {
        return NULL;
    }
    memset(t, 0, sizeof(struct terminal));
    t->console = console;
    t->page = (int *)info.page;
    t->cols = cols;
    t->rows = rows;
    strlcpy(t->label, label, sizeof(t->label));
    memcpy(t->cells, t->page, 2 * COLS * ROWS);
    t->w = window_open(label, I_TERMINAL, F_SIZE, cols * CELL_WIDTH + 2 * MARGIN_X, rows * CELL_HEIGHT + 2 * MARGIN_Y,
                       terminal_run, t);
    if (t->w == NULL) {
        return NULL;
    }
    t->w->paper = GR_NONE;
    t->w->most_width = COLS * CELL_WIDTH + 2 * MARGIN_X;
    t->w->most_height = ROWS * CELL_HEIGHT + 2 * MARGIN_Y;
    t->w->least_width = 16 * CELL_WIDTH + 2 * MARGIN_X;
    t->w->least_height = 3 * CELL_HEIGHT + 2 * MARGIN_Y;
    window_menus(t->w, terminal_menus);
    terminals_focus();
    return t;
}

/* A program in one of our terminals may open a window by itself, as FILES does. It gets a window here, too. */
static void adopt(int console)
{
    struct wininfo info;
    int size;
    if (guest_has(console)) {
        return;
    }
    size = dos_wininfo(console, &info, 0);
    if (size >= 0 && info.cols == 1 && info.rows >= FIRST_CONSOLE && info.rows < FIRST_CONSOLE + TERMINALS
        && terminals[info.rows - FIRST_CONSOLE].w) {
        if (!guest_adopt(console, info.rows)) {
            dos_winclose(console);
        }
        return;
    }
    if (size >= 0 && set_up(console, "", info.cols, info.rows) == NULL) {
        dos_winclose(console);
    }
}

void terminals_look(int everything)
{
    for (int i = 0; i < TERMINALS; i++) {
        if (terminals[i].w) {
            look_at(&terminals[i]);
        } else if (everything && FIRST_CONSOLE + i != diag_console()) {
            adopt(FIRST_CONSOLE + i);
        }
    }
}

/* --- starting programs ------------------------------------------------------------------------------------------------------------- */

int terminal_open(const char *title, const char *path, char **argv, int cols, int rows)
{
    int console = dos_winopen(cols, rows);
    struct terminal *t;
    int pid;
    if (console < 0) {
        message(I_NOTICE, "No more terminals", console == E_MANYOPEN ? "There are nine terminals already. Close one of them first."
                : "There is not enough memory for another terminal.", "&OK");
        return console;
    }
    pointer_shape(P_BUSY);
    pid = spawn_with(path, argv, SPAWN_ON(console), NULL);
    pointer_shape(P_ARROW);
    if (pid < 0) {
        dos_winclose(console);
        problem(path, pid);
        return pid;
    }
    t = set_up(console, title, cols, rows);
    if (t == NULL) {
        dos_winclose(console);
        dos_wait(pid);
        return E_NOMEM;
    }
    t->child = pid;
    return 0;
}

static char *shell(void)
{
    char *path = getenv("COMSPEC");
    return path ? path : "C:\\COMMAND.EXE";
}

void terminal_shell(void)
{
    char *argv[2];
    argv[0] = "COMMAND";
    argv[1] = NULL;
    terminal_open("Terminal", shell(), argv, COLS, 20);
}

/* A line that is nothing but a program with windows and its arguments needs no terminal. Returns 1 when it was started. */
static int is_guest(const char *line)
{
    char words[PATH_MAX];
    char path[PATH_MAX];
    char *argv[20];
    int count = 0;
    if (strlen(line) >= PATH_MAX || strpbrk(line, "|<>&%\"") || strstr(line, "/?")) {
        return 0;
    }
    strcpy(words, line);
    for (char *word = strtok(words, " "); word && count < 19; word = strtok(NULL, " ")) {
        argv[count++] = word;
    }
    argv[count] = NULL;
    if (count == 0 || !path_program(argv[0], path) || stricmp(path_extension(path), ".EXE") != 0 || !guest_program(path)) {
        return 0;
    }
    guest_start(path, argv);
    return 1;
}

/* WIN CHART A.CSV: a program by its name, found as at the prompt, with its arguments. Returns 1 when there is one. */
int terminal_named(char **argv)
{
    char path[PATH_MAX];
    if (!path_program(argv[0], path) || stricmp(path_extension(path), ".EXE") != 0) {
        return 0;
    }
    if (guest_program(path)) {
        guest_start(path, argv);
    } else {
        terminal_open(argv[0], path, argv, COLS, ROWS);
    }
    return 1;
}

/* Through the shell, so that pipes, DIR and batch files work as well. */
void terminal_command(const char *line)
{
    char *argv[4];
    if (is_guest(line)) {
        return;
    }
    argv[0] = "COMMAND";
    argv[1] = "/C";
    argv[2] = (char *)line;
    argv[3] = NULL;
    terminal_open(line, shell(), argv, COLS, ROWS);
}

/* It starts in its own folder, because some of the samples look for files there. */
void terminal_program(const char *path)
{
    char here[PATH_MAX];
    char folder[PATH_MAX];
    char name[18];
    char *argv[2];
    strlcpy(name, path_name(path), sizeof(name));
    *path_extension(name) = 0;
    argv[0] = name;
    argv[1] = NULL;
    dos_getcwd(here);
    path_folder(path, folder);
    if (strnicmp(path, "C:\\BIN\\", 7) != 0) {
        dos_chdir(folder);
    }
    if (guest_program(path)) {
        guest_start(path, argv);
    } else {
        terminal_open(name, path, argv, COLS, ROWS);
    }
    dos_chdir(here);
}
