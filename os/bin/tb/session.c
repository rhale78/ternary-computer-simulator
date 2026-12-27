/* session.c - running the program, and everything that a stopped program has: the line that is next, breakpoints, watches. */
#include "tb.h"

int paused;

static struct doc *running_doc;        /* the line that is next */
static int running_line;
static int running_column;
static int translated;                 /* the interpreter has the program, as it was then */

/* The files of EDIT ask for these. EDIT has a list of errors at the place where TB shows its watches. */
int problem_count;
int panel_focus;

/* --- breakpoints --- */

#define MOST_STOPS 60
struct stop { struct doc *doc; int line; };
static struct stop stops[MOST_STOPS];
static int stop_count;
static int stop_rows[MOST_STOPS];      /* while the pieces are cut anew */

static int find_stop(struct doc *d, int line)
{
    for (int i = 0; i < stop_count; i++) {
        if (stops[i].doc == d && stops[i].line == line) {
            return i;
        }
    }
    return -1;
}

int has_breakpoint(struct doc *d, int line)
{
    return stop_count > 0 && find_stop(d, line) >= 0;
}

static void remove_stop(int i)
{
    stops[i] = stops[--stop_count];
}

void toggle_breakpoint(void)
{
    struct doc *d = PROGRAM->doc;
    int line;
    int i;
    view_place(PROGRAM);
    line = PROGRAM->line;
    i = find_stop(d, line);
    if (i >= 0) {
        remove_stop(i);
    } else if (stop_count == MOST_STOPS) {
        status("There are 60 breakpoints. That is all I can keep.");
    } else {
        int count = fetch_line(d, PROGRAM->start);
        char *p = line_text;
        line_text[count] = 0;
        p += strspn(p, " \t0123456789");
        if (*p == 0 || *p == '\'' || strnicmp(p, "REM ", 4) == 0 || strnicmp(p, "DATA ", 5) == 0) {
            status("No statement begins in this line.");
            return;
        }
        stops[stop_count].doc = d;
        stops[stop_count++].line = line;
    }
    repaint_lines(d, line, line);
}

void clear_breakpoints(void)
{
    stop_count = 0;
    repaint();
}

void breakpoints_forget(struct doc *d)
{
    for (int i = stop_count - 1; i >= 0; i--) {
        if (stops[i].doc == d) {
            remove_stop(i);
        }
    }
}

static int row_of(struct doc *d, int line)
{
    int piece = piece_with(d);
    return piece < 0 ? 0 : pieces[piece].row + line;
}

static int kept_stops;

void breakpoints_away(void)
{
    for (int i = 0; i < stop_count; i++) {
        stop_rows[i] = row_of(stops[i].doc, stops[i].line);
    }
    kept_stops = stop_count;
    stop_count = 0;
}

void breakpoints_back(void)
{
    for (stop_count = 0; stop_count < kept_stops; stop_count++) {
        int line;
        int piece = piece_at(stop_rows[stop_count], &line);
        stops[stop_count].doc = pieces[piece].doc;
        stops[stop_count].line = line;
    }
}

/* Lines have come or gone behind this one. */
void problems_moved(struct doc *d, int line, int delta)
{
    for (int i = stop_count - 1; i >= 0; i--) {
        if (stops[i].doc == d && stops[i].line > line) {
            stops[i].line += delta;
            if (stops[i].line < line) {                    /* its line is gone */
                remove_stop(i);
            }
        }
    }
    if (running_doc == d && running_line > line) {
        running_line += delta;
    }
}

/* --- is it still the same program? --- */

int session_current(void)
{
    if (!translated) {
        return 0;
    }
    for (int i = 0; i < piece_count; i++) {
        if (pieces[i].doc->position != pieces[i].then) {
            return 0;
        }
    }
    return 1;
}

int is_running_line(struct doc *d, int line)
{
    return paused && d == running_doc && line == running_line && session_current();
}

void session_forget(void)
{
    if (paused && running_doc) {
        repaint();
    }
    translated = 0;
    paused = 0;
    running_doc = NULL;
}

/* Undo leads back to the program that has stopped, but not when it has led behind that program and something else was typed. */
void session_changed(struct doc *d, int before)
{
    int piece = piece_with(d);
    if (piece < 0 || !translated) {
        return;
    }
    if (before < pieces[piece].then && d->position > before) {
        pieces[piece].then = -1;
    }
    if (paused && running_doc) {
        repaint_lines(running_doc, running_line, running_line);
        if (before == pieces[piece].then) {
            status("The program has changed. Ctrl+Z takes that back; F5 starts it anew.");
        }
    }
}

/* --- places --- */

/* The interpreter does not see the line number in front of a line. */
static int number_width(struct doc *d, int line)
{
    int count = fetch_line(d, text_line_start(d->text, line));
    int at;
    line_text[count] = 0;
    at = strspn(line_text, " \t");
    if (!isdigit(line_text[at])) {
        return 0;
    }
    at += strspn(line_text + at, "0123456789");
    return at + (line_text[at] == ' ');
}

/* Shows a place that the interpreter has named, without taking the keys away from the immediate window. */
static void show_place(int row, int col)
{
    struct view *active = view;
    int line;
    int piece = piece_at(row, &line);
    struct doc *d = pieces[piece].doc;
    piece_show(piece);
    view = PROGRAM;
    go_to(text_line_start(d->text, line) + number_width(d, line) + col, 0);
    if (PROGRAM->cursor > text_end(d->text, text_line_start(d->text, line))) {
        PROGRAM->cursor = text_end(d->text, text_line_start(d->text, line));
    }
    view_center(PROGRAM);
    view = active;
    PROGRAM->title = 1;
}

static void show_mistake(const char *title)
{
    char text[260];
    strcpy(text, engine_message());
    if (engine_row > 0) {
        int line;
        int piece = piece_at(engine_row, &line);
        show_place(engine_row, engine_column);
        if (pieces[piece].doc->marked >= 0) {
            repaint_lines(pieces[piece].doc, pieces[piece].doc->marked, pieces[piece].doc->marked);
        }
        pieces[piece].doc->marked = line;
        repaint_lines(pieces[piece].doc, line, line);
        view = PROGRAM;
        IMMEDIATE->title = 1;
        view_place(PROGRAM);
    }
    refresh();
    for (int at = 60; strlen(text) > at; at += 60) {       /* a box has room for lines of this length */
        while (at > 0 && text[at] != ' ' && text[at] != '\n') {
            at--;
        }
        if (at == 0) {
            break;
        }
        text[at] = '\n';
    }
    message(title, text, "&OK");
}

/* Takes the red from the lines with mistakes. Esc does it, too. */
void clear_problems(void)
{
    for (int i = 0; i < piece_count; i++) {
        if (pieces[i].doc->marked >= 0) {
            repaint_lines(pieces[i].doc, pieces[i].doc->marked, pieces[i].doc->marked);
            pieces[i].doc->marked = -1;
        }
    }
}

/* --- translating --- */

int session_translate(int aloud)
{
    struct doc *whole;
    int offset = 0;
    int ok = 1;
    pieces_settle();
    whole = pieces_join();
    session_forget();
    if (whole == NULL) {
        return 0;
    }
    if (aloud) {
        clear_problems();
    }
    engine_begin();
    for (int line = 0; line <= whole->text->lines && ok; line++) {
        int count = fetch_line(whole, offset);
        line_text[count] = 0;
        ok = engine_line(line_text);
        offset += count + 1;
    }
    doc_free(whole);
    if (!ok || !engine_translate()) {
        if (aloud) {
            show_mistake("There is a mistake");
        }
        engine_close();
        return 0;
    }
    for (int i = 0; i < piece_count; i++) {
        pieces[i].then = pieces[i].doc->position;
    }
    translated = 1;
    return 1;
}

/* --- running --- */

static char *stops_by_row(void)
{
    static char *rows;
    struct piece *last = &pieces[piece_count - 1];
    int count = last->row + last->doc->text->lines + 2;
    free(rows);
    rows = NULL;
    if (stop_count > 0) {
        rows = calloc(count, 1);
        for (int i = 0; i < stop_count && rows; i++) {
            int row = row_of(stops[i].doc, stops[i].line);
            if (row > 0 && row < count) {
                rows[row] = 1;
            }
        }
    }
    return rows;
}

void session_show(void)
{
    if (engine_row > 0) {
        running_doc = pieces[piece_at(engine_row, &running_line)].doc;
        running_column = engine_column;
        show_place(engine_row, engine_column);
        repaint_lines(running_doc, running_line, running_line);
    }
}

/* CHAIN: the other program comes into the window and goes on with the screen of this one. */
static int chain(void)
{
    char path[PATH_MAX];
    strcpy(path, engine_chain_name());
    if (!path_exists(path) && strchr(path_name(path), '.') == NULL) {
        strlcat(path, ".BAS", sizeof(path));
    }
    if (!path_exists(path)) {
        message("CHAIN", "There is no program with this name.", "&OK");
        return 0;
    }
    if (!keep_program() || !pieces_open(path) || !session_translate(1)) {
        return 0;
    }
    output_begin(0);
    engine_start();
    if (!engine_start_common()) {
        output_end(NULL);
        show_mistake("The program has stopped");
        return 0;
    }
    return 1;
}

static void go(int how)
{
    int row = 0;
    int result;
    if (how == GO_TO) {
        view_place(PROGRAM);
        row = row_of(PROGRAM->doc, PROGRAM->line);
    }
    result = engine_go(how, row, stops_by_row());
    while (result == R_CHAIN) {
        paused = 0;
        running_doc = NULL;
        output_end(NULL);
        if (!chain()) {
            engine_chain_lost();
            return;
        }
        result = engine_go(GO, 0, NULL);
    }
    if (result == R_ENDED || result == R_LEFT) {
        paused = 0;
        running_doc = NULL;
        output_end(result == R_ENDED ? "The program has ended. Press any key to go back to it." : NULL);
        engine_no_graphics();
        watches_update();
        return;
    }
    output_end(NULL);
    paused = engine_can_go();
    session_show();
    watches_update();
    if (result == R_ERROR) {
        show_mistake("The program has stopped");
    } else if (result == R_STOPPED) {
        status("Stopped. F5 goes on.");
    }
}

void session_start(int how)
{
    look_at_cursor();
    if (!session_translate(1)) {
        return;
    }
    output_begin(1);
    engine_start();
    go(how);
}

void session_go(int how)
{
    if (!paused || !session_current()) {
        session_start(how);
        return;
    }
    clear_problems();
    output_begin(0);
    go(how);
}

void next_statement(void)
{
    if (!paused || !session_current()) {
        status("This needs a program that has stopped. F8 starts it and stops at its first statement.");
        return;
    }
    view_place(PROGRAM);
    if (!engine_next(row_of(PROGRAM->doc, PROGRAM->line))) {
        status(engine_message());
        return;
    }
    repaint_lines(running_doc, running_line, running_line);
    session_show();
}

/* --- watches --- */

#define MOST_WATCHES 6
struct watch { char text[61]; char value[81]; };
static struct watch watches[MOST_WATCHES];
int watch_count;

int panel_height(void)
{
    return watch_count;
}

void panel_paint(void)
{
    int top = con.rows - 1 - watch_count;
    for (int i = 0; i < watch_count; i++) {
        int col;
        con_fill(0, top + i, con.cols, 1, ' ', attr[C_DIALOG]);
        col = con_text(1, top + i, watches[i].text, attr[C_DIALOG_KEY]);
        col = con_text(col, top + i, watches[i].value[0] ? " = " : "", attr[C_DIALOG]);
        con_text(col, top + i, watches[i].value, attr[C_DIALOG]);
    }
}

int panel_event(struct event *e)
{
    return 0;
}

void watches_update(void)
{
    for (int i = 0; i < watch_count; i++) {
        watches[i].value[0] = 0;
        if (translated && session_current()) {
            engine_watch(watches[i].text, watches[i].value, sizeof(watches[i].value));
        }
    }
    panel_paint();
}

void watch_dialog(void)
{
    static char text[61];
    static struct control controls[] = {
        { D_FIELD, 3, 2, 40, 0, "&Expression:", text, sizeof(text) },
        { D_TEXT, 3, 4, 0, 0, "A variable, or something like LEN(a$) + 1." },
        { D_BUTTON, 3, 6, 0, 0, "OK" },
        { D_BUTTON, 12, 6, 0, 0, "Cancel" },
    };
    static struct dialog dialog = { "Add a watch", 60, 8, controls, 4 };
    int from;
    int to;
    if (watch_count == MOST_WATCHES) {
        status("There are six watches already. Delete one first.");
        return;
    }
    text[0] = 0;
    if (selection(view, &from, &to) && to - from < sizeof(text)) {
        text[text_copy(view->doc->text, from, text, to - from)] = 0;
        text[strcspn(text, "\n")] = 0;
    }
    controls[0].at = strlen(text);
    controls[0].fresh = 1;
    dialog.focus = 0;
    if (dialog_run(&dialog) == 2 && text[strspn(text, " ")]) {
        strcpy(watches[watch_count++].text, text);
        watches_update();
        layout();
    }
}

static char *watch_item(int index)
{
    return watches[index].text;
}

void unwatch_dialog(void)
{
    static struct control controls[] = {
        { D_LIST, 3, 2, 50, MOST_WATCHES, "&Watches", NULL, 0, 0, 0, watch_item },
        { D_BUTTON, 3, 9, 0, 0, "&Delete" },
        { D_BUTTON, 16, 9, 0, 0, "Delete &all" },
        { D_BUTTON, 33, 9, 0, 0, "Cancel" },
    };
    static struct dialog dialog = { "Delete a watch", 56, 11, controls, 4 };
    int button;
    int chosen;
    controls[0].count = watch_count;
    controls[0].value = 0;
    controls[0].at = 0;
    dialog.focus = 0;
    button = dialog_run(&dialog);
    chosen = controls[0].value;
    if (button == 1 && chosen >= 0 && chosen < watch_count) {
        watch_count--;
        memmove(&watches[chosen], &watches[chosen + 1], (watch_count - chosen) * sizeof(struct watch));
    } else if (button == 2) {
        watch_count = 0;
    }
    layout();
}

/* --- who has called whom --- */

/* 2026-12-26: there was room for 600 characters, and with long names the dots were written behind them. */
#define MOST_CALLS 12
#define CALL_LINE (sizeof("\ncalled by , line 1234567890123") + NAME_ROOM)

void calls_box(void)
{
    char text[MOST_CALLS * CALL_LINE + 5];
    int depth = 0;
    const char *name;
    if (!paused || !session_current()) {
        status("This needs a program that has stopped.");
        return;
    }
    text[0] = 0;
    while ((name = engine_routine(depth)) != NULL && depth < MOST_CALLS) {
        int used = strlen(text);
        int row = depth ? engine_call_row(depth - 1) : engine_row;
        int line = 0;
        if (row) {
            piece_at(row, &line);
        }
        snprintf(text + used, sizeof(text) - used, "%s%s, line %d", depth ? "\ncalled by " : "", *name ? name : "the main program", line + 1);
        depth++;
    }
    if (name) {
        strlcat(text, "\n...", sizeof(text));
    }
    message("Calls", text, "&OK");
}
