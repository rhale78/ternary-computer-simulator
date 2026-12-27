/* view.c - the windows with the text, as EDIT has them, and what TIDE adds to them: words with a mistake are marked, and the
   last row says something about the place of the cursor. All of it is worked out while nobody types. */
#define text_changed view_text_changed
#define refresh      view_refresh
#define idle_work    view_idle_work
#include "../edit/view.c"
#undef text_changed
#undef refresh
#undef idle_work
#include "tide.h"
#include <time.h>

void text_changed(struct doc *d, int offset, int remove, int insert, int line, int lines_out, int lines_in);
void refresh(void);
int  idle_work(void);

#define SOON 150                       /* milliseconds without a key: then the program is read on */
#define PAUSE 700                      /* and then mistakes are shown */

static int key_time;
static struct doc *known;              /* the text that all below is about */
static int stale = -1;                 /* the only line that has changed since scan.c has seen it, or -1 */

/* --- marks --- */

struct mark { int line; int what; int other; int column; int length; };
static struct mark marks[MOST_MISTAKES];
static int mark_count;
static int marks_due;
static int marks_line;                 /* where the cursor was: that line gets no mark, it is being written */

/* --- the last row --- */

static char hint[81];
static int hint_from;                  /* the part that is marked */
static int hint_to;
static int hint_cursor = -1;           /* for which place and text it was made */
static int hint_position;

void key_seen(void)
{
    key_time = clock();
    if (hint[0] == 0 || strcmp(status_text, hint) != 0) {
        status("");                    /* a message stays until the next key; a hint until it is wrong */
    }
}

static void drop_marks(void)
{
    for (int i = 0; i < mark_count; i++) {
        repaint_lines(known, marks[i].line, marks[i].line);
    }
    mark_count = 0;
}

/* Another text has come: nothing is known any more. */
void program_forget(void)
{
    scan_forget();
    known = NULL;
    stale = -1;
    mark_count = 0;
    hint_cursor = -1;
}

static void flush(void)
{
    if (stale >= 0) {
        scan_changed(known, stale);
        stale = -1;
        marks_due = 1;
    }
}

static void follow_doc(void)
{
    if (known != view->doc) {
        drop_marks();
        known = view->doc;
        stale = -1;
        marks_due = 1;
        hint_cursor = -1;
    }
}

/* Reads what is left of the program. What stands in the line of the cursor may be new; the rest is right when this is 1. */
int know_program(int patient)
{
    words_load();
    follow_doc();
    if (stale >= 0 && stale != view->line) {
        flush();
    }
    return scan_ready(known) || scan_all(known, patient);
}

void text_changed(struct doc *d, int offset, int remove, int insert, int line, int lines_out, int lines_in)
{
    view_text_changed(d, offset, remove, insert, line, lines_out, lines_in);
    breaks_moved(d, line, lines_out, lines_in);
    if (d != known) {
        return;
    }
    for (int i = 0; i < mark_count; i++) {
        if (marks[i].line >= line && marks[i].line <= line + lines_out) {
            marks[i--] = marks[--mark_count];
        } else if (marks[i].line > line) {
            marks[i].line += lines_in - lines_out;
        }
    }
    marks_due = 1;
    if (stale >= 0 && stale != line) {
        flush();
    }
    if (lines_out || lines_in || !scan_ready(d)) {
        stale = -1;
        scan_changed(d, line);
    } else {
        stale = line;                  /* a line that grows: most of the time nothing else changes by it */
    }
}

/* What is wrong at a mark, in one line. */
static void mark_text(struct mark *m, char *to, int size)
{
    int near;
    switch (m->what) {
    case X_OPEN_TEXT:
        strlcpy(to, "This text has no \" at its end", size);
        break;
    case X_NO_END:
        snprintf(to, size, "This '%s' has no 'end %s'", block_name(blocks[m->other].kind), block_name(blocks[m->other].kind));
        break;
    case X_WRONG_END:
        snprintf(to, size, "The open block is a '%s', from line %d", block_name(blocks[m->other].kind), blocks[m->other].line + 1);
        break;
    case X_END_TOO_MANY:
        strlcpy(to, "No block is open that this could end", size);
        break;
    default:
        near = near_name(m->other);
        if (near >= 0) {
            snprintf(to, size, "%.30s is not known here. Did you mean %.30s?", name_text(m->other), name_text(near));
        } else {
            snprintf(to, size, "%.40s is not known here", name_text(m->other));
        }
    }
}

static int same_mark(struct mark *m, int count)
{
    for (int i = 0; i < count; i++) {
        if (marks[i].line == m->line && marks[i].column == m->column && marks[i].what == m->what) {
            return 1;
        }
    }
    return 0;
}

static void add_mark(struct mark *all, int *count, int line, int column, int what, int other)
{
    if (*count < MOST_MISTAKES && line != view->line) {
        struct mark *m = &all[(*count)++];
        int length = fetch_line(known, text_line_start(known->text, line));
        m->line = line;
        m->what = what;
        m->other = other;
        if (column == 0) {
            column = strspn(line_text, " \t") < length ? strspn(line_text, " \t") : 0;
        }
        m->column = column;
        m->length = 1;
        while (what != X_OPEN_TEXT && column + m->length < length && syntax_word(line_text[column + m->length])) {
            m->length++;
        }
        if (what == X_OPEN_TEXT) {
            m->length = length - column;
        }
    }
}

static void find_marks(void)
{
    static struct mark now[MOST_MISTAKES];
    int count = 0;
    int name;
    int line;
    int column;
    if (options.check) {
        for (int i = 0; i < mistake_count; i++) {
            add_mark(now, &count, mistakes[i].line, mistakes[i].column, mistakes[i].what, mistakes[i].other);
        }
        for (int i = outside_file ? -1 : unknown_use(0, &name, &line, &column); i >= 0 && count < MOST_MISTAKES;
             i = unknown_use(i + 1, &name, &line, &column)) {
            add_mark(now, &count, line, column, X_UNKNOWN, name);
        }
    }
    for (int i = 0; i < mark_count; i++) {                 /* those that are gone */
        repaint_lines(known, marks[i].line, marks[i].line);
    }
    for (int i = 0; i < count; i++) {
        if (!same_mark(&now[i], mark_count)) {
            repaint_lines(known, now[i].line, now[i].line);
        }
    }
    memcpy(marks, now, sizeof(marks));
    mark_count = count;
    marks_due = 0;
    marks_line = view->line;
}

static void paint_marks(void)
{
    for (int i = 0; i < 2; i++) {
        struct view *v = &views[i];
        if (v->doc != known || v->rows == 0) {
            continue;
        }
        for (int k = 0; k < mark_count; k++) {
            int row = marks[k].line - v->top;
            int count;
            int column = 0;
            if (row < 0 || row >= v->rows) {
                continue;
            }
            count = fetch_line(known, text_line_start(known->text, marks[k].line));
            for (int c = 0; c < count && c < marks[k].column + marks[k].length; c++) {
                int at = 1 + column - v->left;
                if (c >= marks[k].column && at >= 1 && at <= TEXT_COLS) {
                    int *cell = con_cell(at, v->row + 1 + row);
                    *cell = *(char *)cell + 19683 * attr[C_ERROR];
                }
                column = line_text[c] == '\t' ? column + options.tab - column % options.tab : column + 1;
            }
        }
    }
}

static void paint_hint(void)
{
    if (hint_from < hint_to && hint[0] && strcmp(hint, status_text) == 0) {
        for (int i = hint_from; i < hint_to && 1 + i < con.cols; i++) {
            con_put(1 + i, con.rows - 1, hint[i], attr[C_STATUS_KEY]);
        }
    }
}

/* Says something about the place of the cursor, or takes back what was said about another one. */
static void find_hint(void)
{
    char form[81];
    char meaning[81];
    int from = 0;
    int to = 0;
    int said = hint[0] && strcmp(hint, status_text) == 0;
    hint_cursor = view->cursor;
    hint_position = known->position;
    form[0] = 0;
    if (call_hint(form, sizeof(form), meaning, sizeof(meaning), &from, &to)) {
        if (meaning[0] && strlen(form) + strlen(meaning) < 46) {
            strcat(form, "  ");
            strcat(form, meaning);
        }
    } else {
        for (int i = 0; i < mark_count; i++) {
            if (marks[i].line == view->line) {
                mark_text(&marks[i], form, sizeof(form));
                from = 0;
                to = 0;
                break;
            }
        }
    }
    if (form[0] ? !said && status_text[0] : !said) {
        hint[0] = 0;                   /* somebody else's message stands there */
        return;
    }
    strcpy(hint, form);
    hint_from = from;
    hint_to = to;
    status_changed = 1;                /* the marked part may be another one in the same words */
    strcpy(status_text, hint);
    paint_status();
    paint_hint();
}

void refresh(void)
{
    view_refresh();
    if (mark_count) {
        paint_marks();
    }
    paint_hint();
}

int idle_work(void)
{
    if (debug_look()) {
        refresh();
        return 1;
    }
    int quiet;
    if (view_idle_work()) {
        return 1;
    }
    if (covered || view->doc == NULL || view->doc->language != LANG_TCT) {
        return 0;
    }
    if (!words_some()) {
        return 1;
    }
    follow_doc();
    view_place(view);
    if (view->cursor != hint_cursor || known->position != hint_position) {
        find_hint();
        return 1;
    }
    quiet = clock() - key_time;
    if (stale >= 0 && (stale != view->line || quiet > PAUSE)) {
        flush();
    }
    if (stale < 0 && !scan_ready(known)) {
        if (quiet < SOON) {
            dos_sleep(10);
        } else if (scan_some(known, 2)) {
            if (!scan_ready(known)) {
                return 0;              /* no memory: then without all this */
            }
            hint_cursor = -1;          /* the hint may have been made before the names of the program were there */
        }
        return 1;
    }
    if (marks_due || marks_line != view->line && (mark_count || mistake_count || marks_line >= 0)) {
        if (quiet < PAUSE) {
            dos_sleep(10);
            return 1;
        }
        find_marks();
        hint_cursor = -1;
        refresh();
        return 1;
    }
    return (stale >= 0 || debug_state == DEBUG_RUNNING) && (dos_sleep(10), 1);        /* a program that runs may stop at any time */
}

/* The place of the next mark behind the cursor, or in front of it; -1 without any. */
int next_mark(int step)
{
    int best = -1;
    int most = known ? known->text->lines + 1 : 1;
    int least = most + 1;
    for (int i = 0; i < mark_count; i++) {
        int way = step * (marks[i].line - view->line);
        way += way <= 0 ? most : 0;
        if (way < least) {
            least = way;
            best = i;
        }
    }
    return best < 0 ? -1 : text_line_start(known->text, marks[best].line) + marks[best].column;
}

const char *mark_page(void)
{
    static const char *const pages[] = { "e_opentext", "e_noend", "e_wrongend", "e_toomany", "e_unknown" };
    int column = view->cursor - view->start;
    for (int i = 0; i < mark_count; i++) {
        if (known == view->doc && marks[i].line == view->line) {
            if (marks[i].what != X_UNKNOWN || column >= marks[i].column && column <= marks[i].column + marks[i].length) {
                return pages[marks[i].what];
            }
        }
    }
    return NULL;
}
