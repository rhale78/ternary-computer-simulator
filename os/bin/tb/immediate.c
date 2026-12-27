/* immediate.c - the lower window: a line is carried out when Enter is pressed in it, and what it prints appears below. */
#include "tb.h"

#define LINES_KEPT 200

static char waiting[243];              /* printed, but not yet in the window */
static int waiting_count;
static int on_screen;                  /* the line has asked for a whole screen */

int immediate_open(void)
{
    struct doc *d = doc_new();
    if (d == NULL) {
        return 0;
    }
    d->language = LANG_BAS;
    view_show(IMMEDIATE, d);
    return 1;
}

static void settle(void)
{
    struct doc *d = IMMEDIATE->doc;
    if (d->text->lines > LINES_KEPT) {
        text_delete(d->text, 0, text_line_start(d->text, d->text->lines - LINES_KEPT));
    }
    doc_forget(d);
    d->saved = d->position;
    IMMEDIATE->cursor = d->text->length;
    IMMEDIATE->anchor = -1;
    IMMEDIATE->goal = -1;
}

static void show(const char *text, int count)
{
    struct text *t = IMMEDIATE->doc->text;
    text_insert(t, t->length, text, count);
}

static void show_waiting(void)
{
    show(waiting, waiting_count);
    waiting_count = 0;
}

static void print(const char *text, int count)
{
    while (count > 0) {
        int part = sizeof(waiting) - waiting_count;
        if (part > count) {
            part = count;
        }
        memcpy(waiting + waiting_count, text, part);
        waiting_count += part;
        text += part;
        count -= part;
        if (waiting_count == sizeof(waiting)) {
            show_waiting();
            settle();
        }
    }
}

static void use_screen(void)
{
    on_screen = 1;
    output_begin(0);
}

void immediate_enter(void)
{
    struct text *t = IMMEDIATE->doc->text;
    char line[LINE_MOST + 1];
    int start = text_start(t, IMMEDIATE->cursor);
    int count = text_end(t, start) - start;
    int result;
    if (count > LINE_MOST) {
        status("A line of BASIC has at most 242 characters.");
        return;
    }
    line[text_copy(t, start, line, count)] = 0;
    if (start + count < t->length) {   /* an older line again: it is repeated at the end */
        if (text_char(t, t->length - 1) != '\n') {
            show("\n", 1);
        }
        show(line, count);
    }
    show("\n", 1);
    if (line[strspn(line, " \t")]) {
        if (!session_current()) {
            look_at_cursor();
            session_translate(0);      /* its SUBs and variables can be used when it has no mistake */
        }
        on_screen = 0;
        result = engine_immediate(line, print, use_screen);
        show_waiting();
        if (on_screen) {
            output_end(engine_graphics() ? NULL : "Press any key to go back to TB.");
        }
        if (result == R_ERROR) {
            show(engine_message(), strlen(engine_message()));
            show("\n", 1);
        } else if (result == R_STOPPED) {
            show("Stopped\n", 8);
        }
        if (paused && !engine_can_go()) {
            paused = 0;
            repaint();
        }
        watches_update();
    }
    settle();
    repaint();
}
