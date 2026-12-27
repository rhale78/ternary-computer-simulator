/* check.c - looks at the lines that were changed, as soon as the cursor has left them: the words of BASIC get capitals, and
   a mistake in the form of a line is shown. What needs the whole program, such as a NEXT without FOR, waits for the start. */
#include "tb.h"

static int touched;                    /* the line with the cursor has been changed */
static struct doc *mistake_doc;        /* the last mistake; its line is doc->marked */
static char mistake[81];
static int undoing;

void forget_check(void)
{
    touched = 0;
    undoing = 1;
}

int check_shown(void)
{
    if (view == PROGRAM && mistake_doc == view->doc && view->doc->marked == view->line && mistake[0]) {
        status(mistake);
        return 1;
    }
    return 0;
}

/* Tells the interpreter which SUBs there are. Returns the number of the one in this piece. */
static int tell_routines(int piece, int without)
{
    int number = 0;
    engine_check_begin();
    session_forget();
    for (int i = 1; i < piece_count; i++) {
        char name[NAME_ROOM];
        if (i != without && piece_header(i, name) >= 0 && strlen(line_text) <= LINE_MOST) {
            int n = engine_check_routine(line_text);
            number = i == piece ? n : number;
        }
    }
    return number;
}

/* Returns 1 when the line has gone to a piece of its own. */
static int look_at(struct doc *d, int line, int entered)
{
    char text[LINE_MOST + 1];
    char better[LINE_MOST + 1];
    char name[NAME_ROOM];
    char *p = text;
    int piece = piece_with(d);
    int start = text_line_start(d->text, line);
    int count = text_end(d->text, start) - start;
    int header;
    int routine;
    if (piece < 0 || line > d->text->lines) {
        return 0;
    }
    if (count > LINE_MOST) {
        status("A line of BASIC has at most 242 characters.");
        return 0;
    }
    text[text_copy(d->text, start, text, count)] = 0;
    p += strspn(p, " \t");
    if (*p == 0 || *p == '\'') {
        return 0;
    }
    if (options.tidy && engine_tidy(text, better) && doc_change(d, start, count, better, strlen(better))) {
        strcpy(text, better);
        count = strlen(text);
    }
    header = engine_header(text, name);
    if (header > 0) {
        char other[NAME_ROOM];
        int at = piece_header(piece, other);
        if (at == line) {
            PROGRAM->title = 1;
        } else if (entered) {
            int fresh = piece_new(text);
            if (fresh >= 0) {
                int end = start + count;
                doc_change(d, start, count + (end < d->text->length), "", 0);
                doc_forget(d);
                piece_show(fresh);
                return 1;
            }
            return 0;
        }
    }
    if (!options.check) {
        return 0;
    }
    if (isdigit(*p)) {
        p += strspn(p, "0123456789");
        p += *p == ' ';
    }
    routine = tell_routines(piece, header > 0 ? piece : 0);
    if (!engine_check(p, header > 0 ? 0 : routine)) {
        if (d->marked >= 0) {
            repaint_lines(d, d->marked, d->marked);
        }
        d->marked = line;
        repaint_lines(d, line, line);
        mistake_doc = d;
        strlcpy(mistake, engine_message(), sizeof(mistake));
        status(mistake);
    }
    return 0;
}

void look_at_cursor(void)
{
    if (touched && PROGRAM->doc) {
        touched = 0;
        view_place(PROGRAM);
        look_at(PROGRAM->doc, PROGRAM->line, 0);
    }
}

void look_after(struct event *e)
{
    struct doc *d = PROGRAM->doc;
    int line;
    int position = d->position;
    int from;
    int to;
    int changed;
    view_place(PROGRAM);
    line = PROGRAM->line;
    undoing = 0;
    handle(e);
    if (leaving || piece_with(d) < 0 || view->doc == NULL) {
        touched = 0;
        return;
    }
    changed = d->position != position;
    if (changed) {
        session_changed(d, position);
    }
    if (undoing) {
        return;
    }
    if (PROGRAM->doc != d) {
        if (touched) {
            touched = 0;
            look_at(d, line, 0);
        }
        return;
    }
    view_place(PROGRAM);
    from = to = line;
    if (changed) {
        from = PROGRAM->line < line ? PROGRAM->line : line;
        to = PROGRAM->line > line ? PROGRAM->line : line;
        touched = 1;
    } else if (!touched) {
        check_shown();
        return;
    }
    if (from == to && PROGRAM->line == line) {
        return;
    }
    for (int i = from; i <= to; i++) {
        if (i != PROGRAM->line && look_at(d, i, changed && e->kind == E_KEY && e->code == KEY_ENTER)) {
            touched = 0;
            return;
        }
    }
    touched = changed;
    check_shown();
}
