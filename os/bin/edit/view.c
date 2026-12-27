/* view.c - the windows. Painting is what costs most in an editor, so every window remembers what the screen
   shows and which rows are wrong. A key that changes one line paints one line; scrolling moves what is there. */
#include "edit.h"

struct view views[2];
struct view *view = &views[0];
char line_text[LONGEST + 2];

static char colours[LONGEST + 2];      /* the colour of each character in line_text */
static int cells[C_COUNT];             /* attributes, ready to be added to a character */
static char status_text[81];
static int status_changed;
static int bar_changed;

int fetch_line(struct doc *d, int offset)
{
    struct text *t = d->text;
    char *to = line_text;
    char *limit = line_text + LONGEST;
    while (offset < t->length && to < limit) {
        int count;
        char *from = text_after(t, offset, &count);
        char *end = from + count;
        if (count > limit - to) {
            end = from + (limit - to);
        }
        while (from < end) {
            int c = *from++;
            if (c == '\n') {
                return to - line_text;
            }
            *to++ = c;
        }
        offset += count;
    }
    return to - line_text;
}

/* --- what has to be painted --- */

static void all_dirty(struct view *v)
{
    memset(v->dirty, 1, MAX_ROWS);
    memset(v->state, -1, MAX_ROWS);
    v->title = 1;
    v->thumbs = -1;
}

void repaint(void)
{
    all_dirty(&views[0]);
    all_dirty(&views[1]);
    bar_changed = 1;
    status_changed = 1;
    screen_lost = 0;
}

static void dirty_lines(struct view *v, int from, int to)
{
    from -= v->shown_top;
    to -= v->shown_top;
    if (from < 0) {
        from = 0;
    }
    while (from <= to && from < v->rows) {
        v->dirty[from++] = 1;
    }
}

void repaint_lines(struct doc *d, int from, int to)
{
    for (int i = 0; i < 2; i++) {
        if (views[i].doc == d) {
            dirty_lines(&views[i], from, to);
        }
    }
}

/* Moves the rows from `first` on by `delta` rows, on the screen and in the tables. */
static void move_rows(struct view *v, int first, int delta)
{
    int count = delta < 0 ? -delta : delta;
    int upper = delta < 0 ? first + delta : first;         /* the rows upper .. rows-1 take part */
    int height = v->rows - upper;
    int kept = height - count;
    int fresh;
    if (height <= 0) {
        return;
    }
    if (kept < 0) {
        kept = 0;
    }
    fresh = delta < 0 ? upper + kept : upper;
    if (kept > 0) {
        con_scroll(1, v->row + 1 + upper, TEXT_COLS, height, -delta);
        memmove(v->dirty + upper + (delta > 0 ? delta : 0), v->dirty + upper + (delta < 0 ? count : 0), kept);
        memmove(v->state + upper + (delta > 0 ? delta : 0), v->state + upper + (delta < 0 ? count : 0), kept);
    }
    for (int i = 0; i < count && fresh < v->rows; i++) {
        v->dirty[fresh] = 1;
        v->state[fresh++] = -1;
    }
}

int moved_offset(int p, int offset, int remove, int insert)
{
    return p <= offset ? p : p >= offset + remove ? p + insert - remove : offset;
}

/* The text of a file has changed: `lines_out` line feeds went and `lines_in` came, in or behind `line`. */
void text_changed(struct doc *d, int offset, int remove, int insert, int line, int lines_out, int lines_in)
{
    int delta = lines_in - lines_out;
    marks_moved(d, offset, remove, insert);
    for (int i = 0; i < 2; i++) {
        struct view *v = &views[i];
        int row = line - v->shown_top;
        if (v->doc != d) {
            continue;
        }
        v->cursor = moved_offset(v->cursor, offset, remove, insert);
        v->from = moved_offset(v->from, offset, remove, insert);
        v->to = moved_offset(v->to, offset, remove, insert);
        v->match[0] = moved_offset(v->match[0], offset, remove, insert);
        v->match[1] = moved_offset(v->match[1], offset, remove, insert);
        if (v->anchor >= 0) {
            v->anchor = moved_offset(v->anchor, offset, remove, insert);
        }
        if (row >= v->rows) {
            continue;
        }
        if (row < 0) {
            if (line + lines_out < v->shown_top) {         /* all of it above the window */
                if (v->top == v->shown_top) {
                    v->top += delta;
                }
                v->shown_top += delta;
            } else {
                all_dirty(v);
            }
            continue;
        }
        if (delta) {
            move_rows(v, row + lines_out + 1, delta);
        }
        for (int r = row; r <= row + lines_in && r < v->rows; r++) {
            v->dirty[r] = 1;
            if (r > row) {
                v->state[r] = -1;
            }
        }
    }
}

/* --- where things are --- */

int selection(struct view *v, int *from, int *to)
{
    if (v->anchor < 0 || v->anchor == v->cursor) {
        v->anchor = -1;                /* or it would select what is typed next */
        *from = -1;
        *to = -1;
        return 0;
    }
    *from = v->anchor < v->cursor ? v->anchor : v->cursor;
    *to = v->anchor < v->cursor ? v->cursor : v->anchor;
    return 1;
}

static int next_tab(int column)
{
    return column + options.tab - column % options.tab;
}

/* Works out line, start and column of the cursor. */
void view_place(struct view *v)
{
    struct text *t = v->doc->text;
    int offset;
    int column = 0;
    if (v->cursor > t->length) {
        v->cursor = t->length;
    }
    v->line = text_line_of(t, v->cursor);
    v->start = text_start(t, v->cursor);
    offset = v->start;
    while (offset < v->cursor) {
        int count;
        char *s = text_after(t, offset, &count);
        if (count > v->cursor - offset) {
            count = v->cursor - offset;
        }
        offset += count;
        while (count > 0) {
            column = *s++ == '\t' ? next_tab(column) : column + 1;
            count--;
        }
    }
    v->column = column;
}

/* The character of a line that is at a column of the screen, or the end of the line. */
int column_to_offset(struct view *v, int start, int column)
{
    int count = fetch_line(v->doc, start);
    int at = 0;
    for (int i = 0; i < count; i++) {
        at = line_text[i] == '\t' ? next_tab(at) : at + 1;
        if (at > column) {
            return start + i;
        }
    }
    return start + count;
}

static void clamp_top(struct view *v)
{
    int most = v->doc->text->lines + 1 - v->rows;
    if (v->top > most) {
        v->top = most;
    }
    if (v->top < 0) {
        v->top = 0;
    }
}

void view_center(struct view *v)
{
    view_place(v);
    if (v->line < v->top || v->line >= v->top + v->rows) {
        v->top = v->line - v->rows / 2;
        clamp_top(v);
    }
}

/* Moves the window so that the cursor is in it. */
static void follow_cursor(struct view *v)
{
    view_place(v);
    if (v->line < v->top) {
        v->top = v->line;
    }
    if (v->line >= v->top + v->rows) {
        v->top = v->line - v->rows + 1;
    }
    if (v->column < v->left || v->column >= v->left + TEXT_COLS) {
        v->left = v->column < TEXT_COLS ? 0 : v->column - TEXT_COLS * 2 / 3;
    }
}

/* --- painting --- */

/* The syntax state in front of an offset, from the state the block carries. */
static int state_before(struct doc *d, int offset)
{
    int count;
    char *s = text_before(d->text, offset, &count);
    int state = syntax_scan(d->text->at->state, s, count);
    return state == 3 || state == 4 ? STATE_COMMENT : 0;
}

/* Writes line_text to the screen. `from` and `to` are the selected characters. */
static void paint_cells(struct view *v, int row, int count, int from, int to)
{
    int *cell = con_cell(1, row);
    int *end = cell + TEXT_COLS;
    char *s = line_text;
    char *colour = colours;
    int skip = v->left;                /* columns that are to the left of the window */
    int column = 0;
    int i = 0;
    if (from < to) {
        int stop = to < count ? to : count;
        for (int k = from; k < stop; k++) {
            colours[k] = C_SELECTED;
        }
    }
    if (skip == 0) {
        while (i < count && cell < end) {
            int c = *s++;
            int a = cells[*colour++];
            i++;
            if (c >= ' ') {
                *cell++ = c + a;
                column++;
            } else if (c == '\t') {
                int stop = next_tab(column);
                while (column < stop && cell < end) {
                    *cell++ = ' ' + a;
                    column++;
                }
            } else {
                *cell++ = '\u{25A1}' + a;                  /* a control character */
                column++;
            }
        }
    } else {
        while (i < count && cell < end) {
            int c = *s++;
            int a = cells[*colour++];
            int stop = c == '\t' ? next_tab(column) : column + 1;
            i++;
            if (c < ' ') {
                c = c == '\t' ? ' ' : '\u{25A1}';
            }
            while (column < stop && cell < end) {
                if (column >= skip) {
                    *cell++ = c + a;
                }
                column++;
            }
        }
    }
    /* A selected end of line shows as one cell. */
    if (i == count && to > count && from <= count && cell < end && column >= skip) {
        *cell++ = ' ' + cells[C_SELECTED];
    }
    {
        int blank = ' ' + cells[C_TEXT];
        while (cell < end) {
            *cell++ = blank;
        }
    }
}

static void paint_rows(struct view *v)
{
    struct doc *d = v->doc;
    int offset = -1;                   /* where the line of the row begins, when known */
    int coloured = options.colours && d->language != LANG_NONE;
    int has_states = coloured && d->language == LANG_C;
    for (int r = 0; r < v->rows; r++) {
        int line = v->shown_top + r;
        int count;
        int state = 0;
        int whole;                     /* the colour of the whole line, or -1 */
        if (!v->dirty[r]) {
            offset = -1;
            continue;
        }
        v->dirty[r] = 0;
        if (line > d->text->lines) {
            con_fill(1, v->row + 1 + r, TEXT_COLS, 1, ' ', attr[C_TEXT]);
            continue;
        }
        if (offset < 0) {
            offset = text_line_start(d->text, line);
        }
        if (has_states) {
            state = v->state[r];
            if (state < 0) {
                state = state_before(d, offset);
                v->state[r] = state;
            }
        }
        count = fetch_line(d, offset);
        whole = line_colour(d, line);
        if (whole >= 0) {
            memset(colours, whole, count + 1);
        } else if (coloured) {
            state = syntax_line(d->language, state, line_text, count, colours);
        } else {
            memset(colours, C_TEXT, count);
        }
        for (int i = 0; i < 2; i++) {
            int at = v->match[i] - offset;
            if (v->match[i] >= 0 && at >= 0 && at < count) {
                colours[at] = C_MATCH;
            }
        }
        paint_cells(v, v->row + 1 + r, count, v->from - offset < 0 ? 0 : v->from - offset, v->from < 0 ? 0 : v->to - offset);
        if (whole >= 0) {
            con_paint(1, v->row + 1 + r, TEXT_COLS, 1, attr[whole]);
        }
        if (has_states && r + 1 < v->rows && v->state[r + 1] != state) {
            v->state[r + 1] = state;
            v->dirty[r + 1] = 1;
        }
        offset += count + 1;
    }
}

static void paint_title(struct view *v)
{
    char text[60];
    int frame = attr[C_FRAME];
    int length;
    int col;
    int row = v->row;
    int bottom = row + v->rows + 1;
    view_title(v, text, sizeof(text));
    length = strlen(text);
    col = (con.cols - length) / 2;
    con_fill(0, row, con.cols, 1, '\u{2500}', frame);
    con_put(0, row, row == 1 ? '\u{250C}' : '\u{251C}', frame);
    con_put(con.cols - 1, row, row == 1 ? '\u{2510}' : '\u{2524}', frame);
    con_text(col, row, text, attr[v == view && !panel_focus ? C_ACTIVE : C_TITLE]);
    for (int r = row + 1; r < bottom; r++) {
        con_put(0, r, '\u{2502}', frame);
    }
    con_put(0, bottom, '\u{2514}', frame);
    con_put(con.cols - 1, bottom, '\u{2518}', frame);
}

static void paint_scroll_bars(struct view *v)
{
    int track = v->rows - 2;
    int bottom = v->row + v->rows + 1;
    int lines = v->doc->text->lines;
    int down = lines > 0 ? v->line * (track - 1) / lines : 0;
    int right = (v->left < 200 ? v->left : 200) * (con.cols - 5) / 200;
    int a = attr[C_SCROLL];
    int side = con.cols - 1;
    if (down * 81 + right == v->thumbs) {
        return;
    }
    v->thumbs = down * 81 + right;
    con_put(side, v->row + 1, '\u{2191}', a);
    con_fill(side, v->row + 2, 1, track, '\u{2591}', a);
    con_put(side, v->row + 2 + down, '\u{2588}', a);
    con_put(side, bottom - 1, '\u{2193}', a);
    con_put(1, bottom, '\u{2190}', a);
    con_fill(2, bottom, side - 3, 1, '\u{2591}', a);
    con_put(2 + right, bottom, '\u{2588}', a);
    con_put(side - 1, bottom, '\u{2192}', a);
}

/* Finds out what the selection and the bracket pair have changed, and marks those lines. */
static void compare_marks(struct view *v)
{
    struct text *t = v->doc->text;
    int from;
    int to;
    int match[2];
    selection(v, &from, &to);
    if (from != v->from || to != v->to) {
        if (from < 0 || v->from < 0) {
            int a = from < 0 ? v->from : from;
            int b = from < 0 ? v->to : to;
            dirty_lines(v, text_line_of(t, a), text_line_of(t, b));
        } else {
            if (from != v->from) {
                dirty_lines(v, text_line_of(t, from < v->from ? from : v->from), text_line_of(t, from > v->from ? from : v->from));
            }
            if (to != v->to) {
                dirty_lines(v, text_line_of(t, to < v->to ? to : v->to), text_line_of(t, to > v->to ? to : v->to));
            }
        }
        v->from = from;
        v->to = to;
    }
    match[0] = -1;
    match[1] = -1;
    if (v == view && v->doc->language != LANG_NONE) {
        int at = v->cursor;
        match[1] = matching_bracket(v->doc, at, 1500);
        if (match[1] < 0 && at > v->start) {
            match[1] = matching_bracket(v->doc, --at, 1500);
        }
        match[0] = match[1] < 0 ? -1 : at;
    }
    for (int i = 0; i < 2; i++) {
        if (match[i] != v->match[i]) {
            for (int k = 0; k < 2; k++) {
                int offset = k ? match[i] : v->match[i];
                if (offset >= 0) {
                    int line = text_line_of(t, offset);
                    dirty_lines(v, line, line);
                }
            }
            v->match[i] = match[i];
        }
    }
}

static void bring_up_to_date(struct view *v)
{
    static int modified[2];
    int index = v - views;
    int delta;
    if (v->rows == 0) {
        return;
    }
    clamp_top(v);
    delta = v->top - v->shown_top;
    v->shown_top = v->top;
    if (delta >= v->rows || delta <= -v->rows) {
        memset(v->dirty, 1, MAX_ROWS);
        memset(v->state, -1, MAX_ROWS);
    } else if (delta) {
        move_rows(v, delta > 0 ? delta : 0, -delta);
    }
    if (v->left != v->shown_left) {
        v->shown_left = v->left;
        memset(v->dirty, 1, MAX_ROWS);
    }
    compare_marks(v);
    paint_rows(v);
    if (modified[index] != doc_modified(v->doc)) {
        modified[index] = doc_modified(v->doc);
        v->title = 1;
    }
    if (v->title) {
        v->title = 0;
        v->thumbs = -1;
        paint_title(v);
    }
    paint_scroll_bars(v);
}

/* --- the last row --- */

void status(const char *text)
{
    if (strcmp(text, status_text) != 0) {
        strlcpy(status_text, text, sizeof(status_text));
        status_changed = 1;
        paint_status();
    }
}

static char *put_number(char *to, int n)
{
    char digits[12];
    int count = 0;
    do {
        digits[count++] = '0' + n % 10;
        n /= 10;
    } while (n);
    while (count > 0) {
        *to++ = digits[--count];
    }
    return to;
}

void paint_status(void)
{
    int row = con.rows - 1;
    char right[40];
    char *p = right;
    if (status_changed) {
        status_changed = 0;
        con_fill(0, row, con.cols, 1, ' ', attr[C_STATUS]);
        if (status_text[0]) {
            con_text(1, row, status_text, attr[C_STATUS]);
        } else {
            const char *const *hints = status_hints();
            int col = 1;
            for (int i = 0; hints[i]; i += 2) {
                if (con.cols < 80 && col + strlen(hints[i]) + strlen(hints[i + 1]) + 1 > con.cols - 32) {
                    break;             /* a narrow window has no room for all of them */
                }
                col = con_text(col, row, hints[i], attr[C_STATUS_KEY]) + 1;
                col = con_text(col, row, hints[i + 1], attr[C_STATUS]) + 2;
            }
        }
    }
    if (view->doc == NULL) {
        return;
    }
    if (strlen(status_text) > 48) {
        return;
    }
    strcpy(p, doc_modified(view->doc) ? "Modified  " : "          ");
    strcpy(p + 10, overwrite ? "OVR  Ln " : "INS  Ln ");
    p = put_number(p + 18, view->line + 1);
    strcpy(p, " Col ");
    p = put_number(p + 5, view->column + 1);
    while (p < right + 32) {
        *p++ = ' ';
    }
    *p = 0;
    con_text(con.cols - 32, row, right, attr[C_STATUS]);
}

/* --- all of it --- */

#define LEAST_ROWS 6                   /* of a window with its frame, so that the scroll bar has a track */

static int upper_rows;                 /* what the user wants the upper window to have, 0 for one half */

static int allowed_rows(int rows, int free_rows)
{
    return rows < LEAST_ROWS ? LEAST_ROWS : rows > free_rows - LEAST_ROWS ? free_rows - LEAST_ROWS : rows;
}

void layout(void)
{
    int free_rows = con.rows - 2 - panel_height();         /* without the menu bar and the last row */
    int split = views[1].doc != NULL;
    int first = split ? allowed_rows(upper_rows ? upper_rows : free_rows / 2, free_rows) : free_rows;
    if (!split) {
        upper_rows = 0;
    }
    views[0].row = 1;
    views[0].rows = first - 2;
    views[1].row = 1 + first;
    views[1].rows = split ? free_rows - first - 2 : 0;
    repaint();
}

/* Puts the title of the lower window into this row, as far as both windows allow it. */
void move_border(int row)
{
    int rows;
    if (views[1].doc == NULL) {
        return;
    }
    rows = allowed_rows(row - 1, con.rows - 2 - panel_height());
    if (rows != views[1].row - 1) {
        upper_rows = rows;
        layout();
    }
}

void view_show(struct view *v, struct doc *d)
{
    v->doc = d;
    v->top = 0;
    v->left = 0;
    v->cursor = 0;
    v->anchor = -1;
    v->goal = -1;
    v->from = -1;
    v->to = -1;
    v->match[0] = -1;
    v->match[1] = -1;
    v->shown_top = 0;
    all_dirty(v);
}

void refresh(void)
{
    if (screen_lost) {
        repaint();
    }
    if (bar_changed) {
        bar_changed = 0;
        for (int i = 0; i < C_COUNT; i++) {
            cells[i] = 19683 * attr[i];
        }
        menu_bar(-1);
        panel_paint();
    }
    follow_cursor(view);
    for (int i = 0; i < 2; i++) {
        if (views[i].doc) {
            if (&views[i] != view) {
                view_place(&views[i]);
            }
            bring_up_to_date(&views[i]);
        }
    }
    paint_status();
    if (panel_focus) {
        con_cursor(0, 0, CURSOR_HIDDEN);
    } else {
        con_cursor(1 + view->column - view->left, view->row + 1 + view->line - view->top, overwrite ? CURSOR_BLOCK : CURSOR_LINE);
    }
}

/* --- using the time between two keys --- */

static int shows_block(struct view *v, struct block *b)
{
    struct text *t = v->doc->text;
    int count;
    int last;
    if (v->rows == 0) {
        return 0;
    }
    last = text_line_start(t, v->shown_top + v->rows);
    text_after(t, text_line_start(t, v->shown_top), &count);
    while (t->at != b && t->at->next && t->at_offset + t->at->used <= last) {
        text_after(t, t->at_offset + t->at->used, &count);
    }
    return t->at == b;
}

/* Follows C comments through the text, one block at a time, starting where something changed. The windows
   paint with what the blocks know so far, and are painted again when it turns out to be wrong. */
static int follow_comments(struct doc *d)
{
    struct block *b = d->text->first;
    int state;
    if (!d->text->changed || d->language != LANG_C) {
        return 0;
    }
    while (b && !b->changed) {
        b = b->next;
    }
    if (b == NULL) {
        d->text->changed = 0;
        return 0;
    }
    state = syntax_scan(b->state, b->text, b->used);
    b->changed = 0;
    b = b->next;
    if (b && b->state != state) {
        b->state = state;
        b->changed = 1;
        for (int i = 0; i < 2; i++) {
            struct view *v = &views[i];
            if (v->doc == d && shows_block(v, b)) {
                memset(v->state, -1, MAX_ROWS);
                memset(v->dirty, 1, MAX_ROWS);
                bring_up_to_date(v);
            }
        }
    }
    return 1;
}

int idle_work(void)
{
    if (covered) {                     /* a dialog or a menu lies on top */
        return 0;
    }
    for (int i = 0; i < 2; i++) {
        if (docs[i] && follow_comments(docs[i])) {
            return 1;
        }
    }
    return 0;
}
