/* notes.c - the note editor. The text is one piece of memory, with a table of where its lines begin. Everything that
   changes it goes through replace(), which also keeps that table right and remembers the last step for undo. */
#include "win.h"

#define MOST     100000                /* trytes in a text */
#define ROW      12                    /* height of a line on the screen */
#define MARGIN   3
#define STATUS   18
#define TAB_STEP 4
#define MOST_COLS 108

struct notes {
    char path[PATH_MAX];               /* "" as long as it was never saved */
    char *text;
    int length;
    int room;
    int *starts;                       /* where each line begins */
    int lines;
    int line_room;
    int caret;
    int anchor;                        /* the selection is between it and the caret */
    int wish;                          /* the column that Up and Down try to keep */
    int top;                           /* first visible line and column */
    int left;
    int changed;
    int crlf;                          /* the file has \r\n, as on the host */
    char *old;                         /* undo: `now` characters at `at` were these `was` ones before */
    int at;
    int now;
    int was;
    int typing;                        /* the last step was typing, and the next letter belongs to it */
};

static char sought[60];

enum { N_NEW = 1, N_OPEN, N_SAVE, N_SAVE_AS, N_CLOSE, N_UNDO, N_CUT, N_COPY, N_PASTE, N_ALL, N_DELETE, N_FIND, N_NEXT };

static const struct entry file_entries[] = {
    { "&New", NULL, 0, N_NEW },
    { "&Open\u{2026}", "Ctrl+O", KEYS('O', MOD_CTRL), N_OPEN },
    { "&Save", "Ctrl+S", KEYS('S', MOD_CTRL), N_SAVE },
    { "Save &as\u{2026}", NULL, 0, N_SAVE_AS },
    { "-", NULL, 0, 0 },
    { "&Close", "Alt+F12", 0, N_CLOSE },
    { NULL, NULL, 0, 0 }
};
static const struct entry edit_entries[] = {
    { "&Undo", "Ctrl+Z", KEYS('Z', MOD_CTRL), N_UNDO },
    { "-", NULL, 0, 0 },
    { "Cu&t", "Ctrl+X", KEYS('X', MOD_CTRL), N_CUT },
    { "&Copy", "Ctrl+C", KEYS('C', MOD_CTRL), N_COPY },
    { "&Paste", "Ctrl+V", KEYS('V', MOD_CTRL), N_PASTE },
    { "&Delete", "Del", 0, N_DELETE },
    { "-", NULL, 0, 0 },
    { "Select &all", "Ctrl+A", KEYS('A', MOD_CTRL), N_ALL },
    { NULL, NULL, 0, 0 }
};
static const struct entry find_entries[] = {
    { "&Find\u{2026}", "Ctrl+F", KEYS('F', MOD_CTRL), N_FIND },
    { "Find &next", "F3", KEYS(KEY_F1 + 2, 0), N_NEXT },
    { NULL, NULL, 0, 0 }
};
static const struct menu menus[] = {
    { "&File", file_entries }, { "&Edit", edit_entries }, { "&Search", find_entries }, { NULL, NULL }
};

/* --- lines and columns ------------------------------------------------------------------------------------------------ */

static int line_of(struct notes *n, int place)
{
    int low = 0;
    int high = n->lines - 1;
    while (low < high) {
        int middle = (low + high + 1) / 2;
        if (n->starts[middle] <= place) {
            low = middle;
        } else {
            high = middle - 1;
        }
    }
    return low;
}

static int line_end(struct notes *n, int line)
{
    return line + 1 < n->lines ? n->starts[line + 1] - 1 : n->length;
}

/* A tab reaches to the next multiple of four. */
static int column_of(struct notes *n, int place)
{
    int column = 0;
    for (int i = n->starts[line_of(n, place)]; i < place; i++) {
        column += n->text[i] == '\t' ? TAB_STEP - column % TAB_STEP : 1;
    }
    return column;
}

static int place_at(struct notes *n, int line, int wanted)
{
    int column = 0;
    int i = n->starts[line];
    int end = line_end(n, line);
    while (i < end && column < wanted) {
        column += n->text[i++] == '\t' ? TAB_STEP - column % TAB_STEP : 1;
    }
    return i;
}

static int rows(struct window *w)
{
    int count = (w->height - STATUS - SCROLL_WIDTH - 4) / ROW;
    return count > 0 ? count : 1;
}

static int cols(struct window *w)
{
    int count = (w->width - SCROLL_WIDTH - 2 * MARGIN) / CELL_WIDTH;
    return count > MOST_COLS ? MOST_COLS : count;
}

/* --- what has to be painted --------------------------------------------------------------------------------------------- */

static void lines_changed(struct window *w, int first, int last)
{
    struct notes *n = w->data;
    first = first < n->top ? n->top : first;
    last = last >= n->top + rows(w) ? n->top + rows(w) - 1 : last;
    if (first <= last) {
        window_part(w, 0, 2 + (first - n->top) * ROW, w->width - SCROLL_WIDTH, (last - first + 1) * ROW);
    }
}

static void bars(struct window *w, struct scroll *down, struct scroll *across)
{
    struct notes *n = w->data;
    int page = rows(w);
    down->x = w->width - SCROLL_WIDTH;
    down->y = 0;
    down->length = w->height - STATUS - SCROLL_WIDTH + 1;
    down->down = 1;
    down->place = n->top;
    down->page = page;
    down->last = n->lines > page ? n->lines - page : 0;
    across->x = 0;
    across->y = w->height - STATUS - SCROLL_WIDTH;
    across->length = w->width - SCROLL_WIDTH + 1;
    across->down = 0;
    across->place = n->left;
    across->page = cols(w);
    across->last = 200;
}

static void scroll_to(struct window *w, int top, int left)
{
    struct notes *n = w->data;
    int last = n->lines - rows(w);
    top = top > last ? last : top;
    top = top < 0 ? 0 : top;
    left = left < 0 ? 0 : left > 200 ? 200 : left;
    if (left != n->left) {
        n->top = top;
        n->left = left;
        window_part(w, 0, 0, w->width, w->height - STATUS);
    } else if (top != n->top) {
        int by = (top - n->top) * ROW;
        n->top = top;
        window_scroll(w, 0, 2, w->width - SCROLL_WIDTH, rows(w) * ROW, by);
        window_part(w, w->width - SCROLL_WIDTH, 0, SCROLL_WIDTH, w->height - STATUS);
    }
}

static void status_changed(struct window *w)
{
    window_part(w, 0, w->height - STATUS, w->width, STATUS);
}

static void name_window(struct window *w)
{
    struct notes *n = w->data;
    char title[60];
    snprintf(title, sizeof(title), "%s%s", n->path[0] ? path_name(n->path) : "Notes", n->changed ? " (changed)" : "");
    window_title(w, title);
}

static void set_changed(struct window *w, int changed)
{
    struct notes *n = w->data;
    if (n->changed != changed) {
        n->changed = changed;
        name_window(w);
    }
}

/* Moves the caret. With `keep` the anchor stays, so what lies between is selected. */
static void caret_to(struct window *w, int place, int keep)
{
    struct notes *n = w->data;
    int line = line_of(n, n->caret);
    int column;
    int had = n->caret != n->anchor;
    if (had && !keep) {
        int other = line_of(n, n->anchor);
        lines_changed(w, line < other ? line : other, line < other ? other : line);
    }
    place = place < 0 ? 0 : place > n->length ? n->length : place;
    n->caret = place;
    if (!keep) {
        n->anchor = place;
    }
    n->typing = 0;
    lines_changed(w, line, line);
    if (line_of(n, place) != line) {
        int other = line_of(n, place);
        lines_changed(w, keep && line < other ? line : other, keep && line > other ? line : other);
        line = other;
    }
    column = column_of(n, place);
    n->wish = column;
    scroll_to(w, line < n->top ? line : line >= n->top + rows(w) ? line - rows(w) + 1 : n->top,
              column < n->left ? column - 8 : column >= n->left + cols(w) ? column - cols(w) + 8 : n->left);
    status_changed(w);
}

/* --- changing the text ----------------------------------------------------------------------------------------------------- */

static int make_room(struct notes *n, int length, int lines)
{
    if (length + 1 > n->room) {
        char *more = realloc(n->text, length + 1 + 2187);
        if (more == NULL) {
            return 0;
        }
        n->text = more;
        n->room = length + 1 + 2187;
    }
    if (lines > n->line_room) {
        int *more = realloc(n->starts, (lines + 243) * sizeof(int));
        if (more == NULL) {
            return 0;
        }
        n->starts = more;
        n->line_room = lines + 243;
    }
    return 1;
}

static int count_lines(const char *text, int length)
{
    int count = 0;
    for (int i = 0; i < length; i++) {
        count += text[i] == '\n';
    }
    return count;
}

/* Puts `length` characters in the place of those from `from` to `to`. Returns 0 when that is not possible. */
static int replace(struct window *w, int from, int to, const char *text, int length)
{
    struct notes *n = w->data;
    int first = line_of(n, from);
    int last = line_of(n, to);
    int more = count_lines(text, length);
    int lines = n->lines - (last - first) + more;
    int by = length - (to - from);
    int line = first + 1;
    if (n->length + by > MOST || !make_room(n, n->length + (by > 0 ? by : 0), lines)) {
        message(I_PROBLEM, "Notes", n->length + by > MOST ? "The text would be longer than 100,000 characters."
                : "There is not enough memory for more text.", "&OK");
        return 0;
    }
    memmove(n->text + from + length, n->text + to, n->length - to);
    memcpy(n->text + from, text, length);
    n->length += by;
    n->text[n->length] = 0;
    if (more != last - first) {
        memmove(n->starts + first + 1 + more, n->starts + last + 1, (n->lines - last - 1) * sizeof(int));
    }
    n->lines = lines;
    for (int i = 0; more && i < length; i++) {
        if (text[i] == '\n') {
            n->starts[line++] = from + i + 1;
        }
    }
    for (int i = first + 1 + more; i < lines; i++) {
        n->starts[i] += by;
    }
    lines_changed(w, first, more == last - first ? first + more : first + 1000);
    if (more != last - first) {
        window_part(w, w->width - SCROLL_WIDTH, 0, SCROLL_WIDTH, w->height - STATUS);
        lines_changed(w, first, MOST);
    }
    return 1;
}

/* The same, and it can be taken back. */
static void change(struct window *w, int from, int to, const char *text, int length)
{
    struct notes *n = w->data;
    int typing = n->typing && from == to && length == 1 && from == n->at + n->now && text[0] != '\n';
    char *old = NULL;
    if (!typing) {
        old = malloc(to - from + 1);
        if (old) {
            memcpy(old, n->text + from, to - from);
        }
    }
    if (!replace(w, from, to, text, length)) {
        free(old);
        return;
    }
    if (typing) {
        n->now++;
    } else {
        free(n->old);
        n->old = old;                  /* NULL when there was no memory: then there is nothing to undo */
        n->at = from;
        n->was = to - from;
        n->now = length;
    }
    set_changed(w, 1);
    caret_to(w, from + length, 0);
    n->typing = from == to && length == 1 || typing;
}

/* What it takes back is remembered in turn, so a second undo brings it again. */
static void undo(struct window *w)
{
    struct notes *n = w->data;
    char *now;
    char *old = n->old;
    int length = n->was;
    if (old == NULL) {
        return;
    }
    now = malloc(n->now + 1);
    if (now == NULL) {
        problem("Undo", E_NOMEM);
        return;
    }
    memcpy(now, n->text + n->at, n->now);
    if (!replace(w, n->at, n->at + n->now, old, length)) {
        free(now);
        return;
    }
    n->old = now;
    n->was = n->now;
    n->now = length;
    free(old);
    set_changed(w, 1);
    caret_to(w, n->at + length, 0);
}

static void sorted(struct notes *n, int *first, int *last)
{
    *first = n->caret < n->anchor ? n->caret : n->anchor;
    *last = n->caret < n->anchor ? n->anchor : n->caret;
}

/* What is typed or pasted takes the place of the selection. */
static void insert(struct window *w, const char *text, int length)
{
    int first;
    int last;
    sorted(w->data, &first, &last);
    change(w, first, last, text, length);
}

/* --- files ------------------------------------------------------------------------------------------------------------------------ */

static int store(struct notes *n, const char *path)
{
    char *copy;
    int length = 0;
    int result;
    if (!n->crlf) {
        return save_file(path, n->text, n->length);
    }
    copy = malloc(n->length + n->lines);
    if (copy == NULL) {
        return E_NOMEM;
    }
    for (int i = 0; i < n->length; i++) {
        if (n->text[i] == '\n') {
            copy[length++] = '\r';
        }
        copy[length++] = n->text[i];
    }
    result = save_file(path, copy, length);
    free(copy);
    return result;
}

/* Returns 1 when the text is safe on the disk. */
static int save(struct window *w, int other_name)
{
    struct notes *n = w->data;
    char path[PATH_MAX];
    int result;
    strcpy(path, n->path);
    if ((other_name || path[0] == 0) && !choose_file("Save the text", path, "*.TXT", 1)) {
        return 0;
    }
    pointer_shape(P_BUSY);
    result = store(n, path);
    pointer_shape(P_ARROW);
    if (result < 0) {
        problem(path, result);
        return 0;
    }
    strcpy(n->path, path);
    n->changed = 0;
    name_window(w);
    files_again(NULL);
    return 1;
}

static int may_go(struct window *w)
{
    struct notes *n = w->data;
    char text[80];
    int answer;
    if (!n->changed) {
        return 1;
    }
    window_raise(w);
    snprintf(text, sizeof(text), "%s was changed. Save it?", n->path[0] ? path_name(n->path) : "This text");
    answer = message(I_QUESTION, "Notes", text, "&Save|&Don't save|&Cancel");
    return answer == 0 ? save(w, 0) : answer == 1;
}

/* Reads a file into the window. Without memory or with an error the old text stays. */
static int read_text(struct window *w, const char *path)
{
    struct notes *n = w->data;
    char *text;
    int *starts;
    int length = load_file(path, &text, MOST);
    int lines;
    int to = 0;
    if (length < 0) {
        if (length == E_NOMEM) {
            message(I_PROBLEM, "Notes", "This file is too long for Notes, which takes 100,000 characters.", "&OK");
        } else {
            problem(path, length);
        }
        return 0;
    }
    n->crlf = 0;
    for (int i = 0; i < length; i++) {
        if (text[i] == '\r' && text[i + 1] == '\n') {
            n->crlf = 1;
        } else {
            text[to++] = text[i];
        }
    }
    text[to] = 0;
    lines = count_lines(text, to) + 1;
    starts = malloc((lines + 243) * sizeof(int));
    if (starts == NULL) {
        free(text);
        problem(path, E_NOMEM);
        return 0;
    }
    free(n->text);
    free(n->starts);
    free(n->old);
    n->old = NULL;
    n->text = text;
    n->room = length + 1;
    n->length = to;
    n->starts = starts;
    n->line_room = lines + 243;
    n->lines = 1;
    starts[0] = 0;
    for (int i = 0; i < to; i++) {
        if (text[i] == '\n') {
            starts[n->lines++] = i + 1;
        }
    }
    n->caret = n->anchor = n->top = n->left = n->wish = n->changed = 0;
    strcpy(n->path, path);
    name_window(w);
    window_changed(w);
    return 1;
}

static void open_other(struct window *w)
{
    struct notes *n = w->data;
    char path[PATH_MAX];
    strcpy(path, n->path);
    if (!choose_file("Open a text", path, "*", 0)) {
        return;
    }
    if (is_text(path) == 0) {
        message(I_NOTICE, "Notes", "This is not a text.", "&OK");
    } else if (n->path[0] == 0 && n->length == 0) {
        read_text(w, path);            /* into the empty page */
    } else {
        notes_open(path);
    }
}

/* --- searching -------------------------------------------------------------------------------------------------------------------- */

static void find_next_text(struct window *w)
{
    struct notes *n = w->data;
    int size = strlen(sought);
    int first = toupper(sought[0]);
    int at = n->caret;
    if (size == 0) {
        return;
    }
    for (int i = 0; i <= n->length; i++) {
        if (at + size > n->length) {   /* on from the beginning */
            i += n->length - at;
            at = 0;
        }
        if (toupper(n->text[at]) == first && strnicmp(n->text + at, sought, size) == 0) {
            caret_to(w, at, 0);
            caret_to(w, at + size, 1);
            return;
        }
        at++;
    }
    message(I_NOTICE, "Find", "This text is not here.", "&OK");
}

/* --- drawing ---------------------------------------------------------------------------------------------------------------------------- */

#define PLAIN  (19683 * (C_INK + 27 * C_LIGHT))
#define CHOICE (19683 * (C_LIGHT + 27 * C_TITLE))

static void paint_line(struct window *w, int line, int y)
{
    static int cells[MOST_COLS];
    struct notes *n = w->data;
    int count = cols(w);
    int column = -n->left;
    int end = line_end(n, line);
    int first;
    int last;
    int used = 0;                      /* cells up to here are filled */
    sorted(n, &first, &last);
    for (int i = n->starts[line]; i <= end && column < count; i++) {
        int c = i < end ? n->text[i] : ' ';
        int paper = i >= first && i < last ? CHOICE : PLAIN;
        int wide = 1;
        if (i == end && paper == PLAIN) {
            break;
        }
        if (c == '\t') {
            wide = TAB_STEP - (column + n->left) % TAB_STEP;
            c = ' ';
        }
        for (; wide > 0 && column < count; wide--, column++) {
            if (column >= 0) {
                cells[column] = c + paper;
                used = column + 1;
            }
        }
    }
    if (used) {
        d_cells(MARGIN, y + 1, cells, used);
    }
}

static void paint_all(struct window *w)
{
    struct notes *n = w->data;
    struct scroll down;
    struct scroll across;
    int bottom = w->height - STATUS;
    int count = rows(w);
    char text[60];
    d_fill(0, 0, w->width - SCROLL_WIDTH, bottom - SCROLL_WIDTH, C_LIGHT);
    for (int i = 0; i < count && n->top + i < n->lines; i++) {
        if (is_visible(0, 2 + i * ROW, w->width - SCROLL_WIDTH, ROW)) {
            paint_line(w, n->top + i, 2 + i * ROW);
        }
    }
    if (w == active()) {
        int line = line_of(n, n->caret) - n->top;
        int column = column_of(n, n->caret) - n->left;
        if (line >= 0 && line < count && column >= 0 && column <= cols(w)) {
            d_fill(MARGIN + column * CELL_WIDTH - 1, 2 + line * ROW, 1, ROW, C_INK);
        }
    }
    bars(w, &down, &across);
    scroll_paint(&down);
    scroll_paint(&across);
    d_fill(w->width - SCROLL_WIDTH + 1, bottom - SCROLL_WIDTH + 1, SCROLL_WIDTH, SCROLL_WIDTH - 1, C_FACE);
    if (is_visible(0, bottom, w->width, STATUS)) {
        d_fill(0, bottom, w->width, STATUS, C_FACE);
        snprintf(text, sizeof(text), "Line %d of %d, column %d", line_of(n, n->caret) + 1, n->lines, column_of(n, n->caret) + 1);
        d_text(6, bottom + 4, text, C_INK);
    }
}

/* --- the user ------------------------------------------------------------------------------------------------------------------------------ */

static int is_word(int c)
{
    return isalnum(c) || c == '_' || c > 127;
}

static int word_left(struct notes *n, int at)
{
    while (at > 0 && !is_word(n->text[at - 1])) {
        at--;
    }
    while (at > 0 && is_word(n->text[at - 1])) {
        at--;
    }
    return at;
}

static int word_right(struct notes *n, int at)
{
    while (at < n->length && is_word(n->text[at])) {
        at++;
    }
    while (at < n->length && !is_word(n->text[at])) {
        at++;
    }
    return at;
}

/* Up and down keep the column where that is possible. */
static void lines_by(struct window *w, int by, int keep)
{
    struct notes *n = w->data;
    int wish = n->wish;
    int line = line_of(n, n->caret) + by;
    line = line < 0 ? 0 : line >= n->lines ? n->lines - 1 : line;
    caret_to(w, place_at(n, line, wish), keep);
    n->wish = wish;
}

static void erase(struct window *w, int to)
{
    struct notes *n = w->data;
    int first;
    int last;
    sorted(n, &first, &last);
    if (first == last) {
        first = to < n->caret ? to : n->caret;
        last = to < n->caret ? n->caret : to;
    }
    if (first < last) {
        change(w, first, last, "", 0);
    }
}

static int key(struct window *w, int k)
{
    struct notes *n = w->data;
    int shift = HAS_SHIFT(k);
    int ctrl = HAS_CTRL(k);
    int line = line_of(n, n->caret);
    char letter = KEY_CHAR(k);
    if (HAS_ALT(k) && !ctrl) {
        return 0;
    }
    switch (KEY_CODE(k)) {
    case KEY_LEFT:  caret_to(w, ctrl ? word_left(n, n->caret) : n->caret - (n->caret > 0), shift); return 1;
    case KEY_RIGHT: caret_to(w, ctrl ? word_right(n, n->caret) : n->caret + 1, shift); return 1;
    case KEY_UP:    lines_by(w, -1, shift); return 1;
    case KEY_DOWN:  lines_by(w, 1, shift); return 1;
    case KEY_PGUP:  scroll_to(w, n->top - rows(w) + 1, n->left); lines_by(w, 1 - rows(w), shift); return 1;
    case KEY_PGDN:  scroll_to(w, n->top + rows(w) - 1, n->left); lines_by(w, rows(w) - 1, shift); return 1;
    case KEY_HOME:  caret_to(w, ctrl ? 0 : n->starts[line], shift); return 1;
    case KEY_END:   caret_to(w, ctrl ? n->length : line_end(n, line), shift); return 1;
    case KEY_BACKSPACE:
        erase(w, ctrl ? word_left(n, n->caret) : n->caret - (n->caret > 0));
        return 1;
    case KEY_DEL:
        erase(w, ctrl ? word_right(n, n->caret) : n->caret + (n->caret < n->length));
        return 1;
    case KEY_ENTER:
        insert(w, "\n", 1);
        return 1;
    case KEY_TAB:
        insert(w, "    ", TAB_STEP - column_of(n, n->caret) % TAB_STEP);
        return 1;
    }
    if (letter < ' ' || ctrl && !HAS_ALT(k)) {
        return 0;
    }
    insert(w, &letter, 1);
    return 1;
}

static void mouse(struct window *w, int what, int x, int y)
{
    static int scrolls;                /* 1 the bar at the right, 2 the one below, 0 the text */
    struct notes *n = w->data;
    struct scroll down;
    struct scroll across;
    int place;
    int line;
    int column;
    bars(w, &down, &across);
    if (what == W_DOWN || what == W_DOUBLE) {
        scrolls = x >= down.x ? 1 : y >= across.y ? 2 : 0;
        repeating = 1;
        if (y >= w->height - STATUS) {
            return;
        }
    }
    if (scrolls) {
        place = scroll_mouse(scrolls == 1 ? &down : &across, what, x, y, scrolls == 1 ? 1 : 4);
        if (place >= 0) {
            scroll_to(w, scrolls == 1 ? place : n->top, scrolls == 2 ? place : n->left);
        }
        return;
    }
    if (what == W_UP) {
        return;
    }
    line = n->top + (y < 2 ? -1 : (y - 2) / ROW);
    line = line < 0 ? 0 : line >= n->lines ? n->lines - 1 : line;
    line = line > n->top + rows(w) ? n->top + rows(w) : line;
    column = n->left + (x < MARGIN ? -1 : (x - MARGIN + CELL_WIDTH / 2) / CELL_WIDTH);
    place = place_at(n, line, column < 0 ? 0 : column);
    if (what == W_DOUBLE) {            /* the word */
        int end = place;
        while (end < n->length && is_word(n->text[end])) {
            end++;
        }
        while (place > 0 && is_word(n->text[place - 1])) {
            place--;
        }
        caret_to(w, place, 0);
        caret_to(w, end, 1);
    } else if (what == W_DOWN || place != n->caret) {
        caret_to(w, place, what == W_DRAG);
    }
}

static void command(struct window *w, int id)
{
    struct notes *n = w->data;
    int first;
    int last;
    sorted(n, &first, &last);
    switch (id) {
    case N_NEW:     notes_open(NULL); break;
    case N_OPEN:    open_other(w); break;
    case N_SAVE:    save(w, 0); break;
    case N_SAVE_AS: save(w, 1); break;
    case N_CLOSE:   window_close(w); break;
    case N_UNDO:    undo(w); break;
    case N_CUT:
    case N_COPY:
        if (first < last && clip_set(n->text + first, last - first) && id == N_CUT) {
            erase(w, 0);
        }
        break;
    case N_PASTE:   insert(w, clip_text, clip_length); break;
    case N_DELETE:  erase(w, n->caret + (n->caret < n->length)); break;
    case N_ALL:     caret_to(w, 0, 0); caret_to(w, n->length, 1); break;
    case N_FIND:
        if (ask_text("Find", "Look for this text:", sought, sizeof(sought))) {
            find_next_text(w);
        }
        break;
    case N_NEXT:    find_next_text(w); break;
    }
}

static int notes_run(struct window *w, int what, int a, int b)
{
    struct notes *n = w->data;
    switch (what) {
    case W_PAINT:
        paint_all(w);
        break;
    case W_SIZE:
        if (n->starts) {
            scroll_to(w, n->top, n->left);
        }
        break;
    case W_KEY:
        return key(w, a);
    case W_DOWN:
    case W_DOUBLE:
    case W_DRAG:
    case W_UP:
        mouse(w, what, a, b);
        break;
    case W_WHEEL:
        scroll_to(w, n->top + 3 * a, n->left);
        break;
    case W_MOVE:
        return a < w->width - SCROLL_WIDTH && b < w->height - STATUS - SCROLL_WIDTH ? P_BEAM : P_ARROW;
    case W_FOCUS:
        lines_changed(w, line_of(n, n->caret), line_of(n, n->caret));
        break;
    case W_COMMAND:
        command(w, a);
        break;
    case W_STATE:
        return a == N_UNDO && n->old == NULL || (a == N_CUT || a == N_COPY) && n->caret == n->anchor
               || a == N_PASTE && clip_text == NULL || a == N_NEXT && sought[0] == 0 ? -1 : 0;
    case W_CLOSE:
        return !may_go(w);
    case W_GONE:
        free(n->text);
        free(n->starts);
        free(n->old);
        free(n);
        break;
    }
    return 0;
}

void notes_open(const char *path)
{
    struct notes *n = calloc(1, sizeof(struct notes));
    struct window *w;
    if (n == NULL || !make_room(n, 0, 1)) {
        free(n);
        problem("Notes", E_NOMEM);
        return;
    }
    n->lines = 1;
    n->starts[0] = 0;
    n->text[0] = 0;
    w = window_open("Notes", I_NOTES, F_SIZE, 501, 279, notes_run, n);
    if (w == NULL) {
        return;
    }
    w->paper = GR_NONE;
    w->least_width = 150;
    w->least_height = 80;
    window_menus(w, menus);
    if (path && !read_text(w, path)) {
        window_drop(w);
    }
}
