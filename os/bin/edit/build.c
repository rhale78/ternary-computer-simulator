/* build.c - translating and running the program, and the list of what the compiler complained about. */
#include "edit.h"

#define MOST_PROBLEMS 60
#define PANEL_ROWS    5

int problem_count;
int problem_at;
int panel_focus;
char program_arguments[162];

static struct problem problems[MOST_PROBLEMS];
static int panel_top;
static int panel_rows = PANEL_ROWS;    /* TIDE lists variables here, too: more of them, with another title */
static const char *panel_title;
static int visited;                    /* the chosen message has been looked at */
static int output[2000];               /* the last screen of the program */
static int has_output;
static int last_code;                  /* with which the program ended */

/* What works on a program: a compiler, the assembler or BASIC. In the order of the LANG_ numbers. */
static const struct { const char *name; const char *what; } tools[] = {
    { NULL }, { "CC", "C compiler" }, { "ASM", "assembler" }, { NULL }, { "BASIC", "BASIC interpreter" },
    { "TCT", "Tercet compiler" }
};

/* --- the list --- */

int panel_height(void)
{
    return problem_count ? panel_rows + 1 : 0;
}

void panel_paint(void)
{
    int top = con.rows - 1 - panel_height();
    char line[160];
    if (problem_count == 0) {
        return;
    }
    con_fill(0, top, con.cols, 1, '\u{2500}', attr[C_FRAME]);
    snprintf(line, sizeof(line), " %d %s  Enter goes to the line, Esc closes ", problem_count,
             problem_count == 1 ? "message" : "messages");
    con_text(2, top, panel_title ? panel_title : line, attr[panel_focus ? C_ACTIVE : C_TITLE]);
    if (problem_at < panel_top) {
        panel_top = problem_at;
    }
    if (problem_at >= panel_top + panel_rows) {
        panel_top = problem_at - panel_rows + 1;
    }
    for (int i = 0; i < panel_rows; i++) {
        int index = panel_top + i;
        int on = index == problem_at;
        int a = attr[on ? (panel_focus ? C_ERROR : C_ACTIVE) : C_TEXT];
        line[0] = 0;
        if (index < problem_count) {
            struct problem *p = &problems[index];
            if (p->line >= 0) {
                snprintf(line, sizeof(line), "%s(%d): %s", path_name(p->file), p->line + 1, p->text);
            } else {
                strlcpy(line, p->text, sizeof(line));
            }
        } else {
            a = attr[C_TEXT];
        }
        con_put(0, top + 1 + i, ' ', a);
        con_field(1, top + 1 + i, con.cols - 1, line, a);
    }
}

void clear_problems(void)
{
    int shown = problem_count;
    for (int i = 0; i < problem_count; i++) {
        free(problems[i].file);
        free(problems[i].text);
    }
    problem_count = 0;
    problem_at = 0;
    panel_top = 0;
    panel_rows = PANEL_ROWS;
    panel_title = NULL;
    panel_focus = 0;
    visited = 0;
    for (int i = 0; i < 2; i++) {
        if (docs[i] && docs[i]->marked >= 0) {
            int line = docs[i]->marked;
            docs[i]->marked = -1;
            repaint_lines(docs[i], line, line);
        }
    }
    if (shown) {
        layout();
    }
}

static void add_problem(const char *file, int line, const char *text)
{
    struct problem *p = &problems[problem_count];
    if (problem_count == MOST_PROBLEMS) {
        return;
    }
    p->line = line;
    p->file = strdup(file);
    p->text = strdup(text);
    if (p->file && p->text) {
        problem_count++;
    } else {
        free(p->file);
        free(p->text);
    }
}

/* Is a file of the list the one in this window? */
static int same_file(struct doc *d, const char *file)
{
    char path[PATH_MAX];
    if (d->path[0] == 0) {
        return 0;
    }
    full_path(file, path);
    return stricmp(path, d->path) == 0;
}

/* Lines were added or removed: the messages behind that place move along. */
void problems_moved(struct doc *d, int line, int delta)
{
    for (int i = 0; i < problem_count; i++) {
        if (problems[i].line > line && same_file(d, problems[i].file)) {
            problems[i].line += delta;
        }
    }
    if (problem_count) {
        panel_paint();
    }
}

static void go_to_problem(void)
{
    struct problem *p = &problems[problem_at];
    struct view *v = view;
    int found = 0;
    visited = 1;
    if (p->line < 0) {
        return;
    }
    if (!same_file(v->doc, p->file)) {
        for (int i = 0; i < 2; i++) {
            if (views[i].doc && same_file(views[i].doc, p->file)) {
                v = &views[i];
                found = 1;
            }
        }
        if (!found) {
            char path[PATH_MAX];
            full_path(p->file, path);
            v = v == &views[0] ? &views[1] : &views[0];
            if (!open_file(v, path)) {
                return;
            }
        }
        view = v;
        repaint();
    }
    for (int i = 0; i < 2; i++) {
        if (docs[i] && docs[i]->marked >= 0) {
            repaint_lines(docs[i], docs[i]->marked, docs[i]->marked);
            docs[i]->marked = -1;
        }
    }
    v->doc->marked = p->line;
    repaint_lines(v->doc, p->line, p->line);
    go_line(p->line);
    line_text[fetch_line(v->doc, v->cursor)] = 0;
    go_to(v->cursor + strspn(line_text, " \t"), 0);
    status(p->text);
}

void next_problem(int step)
{
    if (problem_count == 0) {
        return;
    }
    /* The first F4 goes to the chosen message; the next ones go on from there. */
    if (visited) {
        problem_at = (problem_at + step + problem_count) % problem_count;
    }
    panel_focus = 0;
    go_to_problem();
    panel_paint();
    view->title = 1;
}

static void set_focus(int on)
{
    panel_focus = on;
    view->title = 1;
    panel_paint();
}

/* Keys and mouse for the list. Returns 0 for what it does not know. */
int panel_event(struct event *e)
{
    int top = con.rows - 1 - panel_height();
    if (e->kind == E_DOWN || e->kind == E_DOUBLE) {
        int row = e->row - top - 1;
        if (problem_count == 0 || row < 0 || row >= panel_rows || panel_top + row >= problem_count) {
            return 0;
        }
        problem_at = panel_top + row;
        set_focus(0);
        go_to_problem();
        return 1;
    }
    if (!panel_focus || e->kind != E_KEY || e->alt || e->ctrl) {
        return 0;
    }
    switch (e->code) {
    case KEY_UP:
        problem_at -= problem_at > 0;
        break;
    case KEY_DOWN:
        problem_at += problem_at < problem_count - 1;
        break;
    case KEY_HOME:
        visited = 0;
        problem_at = 0;
        break;
    case KEY_END:
        problem_at = problem_count - 1;
        break;
    case KEY_ENTER:
        set_focus(0);
        go_to_problem();
        return 1;
    case KEY_ESC:
        clear_problems();
        return 1;
    default:
        if (e->code >= KEY_F1 && e->code < KEY_F1 + 12) {
            return 0;
        }
        set_focus(0);                  /* somebody types: back to the text */
        return 0;
    }
    panel_paint();
    return 1;
}

/* --- reading what the compiler prints --- */

/* Takes "file(line): error: message" apart. Returns 0 when the line looks different. */
static int parse_problem(char *line)
{
    char *open = strchr(line, '(');
    char *close;
    int number;
    while (open) {
        number = strtol(open + 1, &close, 10);
        if (close > open + 1 && close[0] == ')' && close[1] == ':') {
            char *text = close + 2;
            *open = 0;
            while (*text == ' ') {
                text++;
            }
            add_problem(line, number > 0 ? number - 1 : 0, text);
            return 1;
        }
        open = strchr(open + 1, '(');
    }
    return 0;
}

static const char *extra_switch;       /* TIDE: one more for the compiler ... */
static int (*other_line)(char *line);  /* ... and who reads the lines that are no messages. EDIT has neither */

/* A line that a tool has written. */
static void take_line(char *line)
{
    if (!parse_problem(line) && other_line) {
        other_line(line);
    }
}

/* Runs a tool, with its output coming through a pipe to us. Returns its exit code. */
static int run_tool(const char *path, char **argv)
{
    char line[240];
    char last[240];
    char buffer[243];
    int ends[2];
    int handles[3];
    int length = 0;
    int pid;
    int count;
    int code;
    last[0] = 0;
    code = dos_pipe(ends);
    if (code < 0) {
        return code;
    }
    handles[0] = dos_open("NUL", O_READ);
    handles[1] = ends[1];
    handles[2] = ends[1];
    pid = spawn_with(path, argv, SPAWN_FOREGROUND, handles);
    dos_close(ends[1]);                /* or we would never see the end */
    if (handles[0] >= 0) {
        dos_close(handles[0]);
    }
    if (pid < 0) {
        dos_close(ends[0]);
        return pid;
    }
    while ((count = dos_read(ends[0], buffer, sizeof(buffer))) > 0) {
        for (int i = 0; i < count; i++) {
            int c = buffer[i];
            if (c == '\n') {
                line[length] = 0;
                if (length) {
                    strcpy(last, line);
                    take_line(line);
                }
                length = 0;
            } else if (c >= ' ' && length < sizeof(line) - 1) {
                line[length++] = c;
            }
        }
    }
    line[length] = 0;
    if (length) {
        strcpy(last, line);
        take_line(line);
    }
    dos_close(ends[0]);
    code = dos_wait(pid);
    if (code == E_INTR) {
        add_problem("", -1, "The translation was stopped.");
    } else if (code != 0 && problem_count == 0) {
        add_problem("", -1, last[0] ? last : "The translation failed.");
    }
    return code;
}

/* The file that F5 is about: the active one, or the other one when this is a header or a text. */
static struct doc *program_doc(void)
{
    if (view->doc->language == LANG_NONE || stricmp(path_extension(view->doc->path), ".H") == 0) {
        for (int i = 0; i < 2; i++) {
            if (docs[i] && docs[i]->language != LANG_NONE && stricmp(path_extension(docs[i]->path), ".H") != 0) {
                return docs[i];
            }
        }
    }
    return view->doc;
}

static void exe_name(const char *source, char *exe)
{
    strlcpy(exe, source, PATH_MAX - 4);
    strcpy(path_extension(exe), ".EXE");
}

/* Saves and checks. Returns the file, or NULL after a message. */
static struct doc *prepare(void)
{
    struct doc *d = program_doc();
    if (d->path[0] == 0) {
        if (message("Run", "The program needs a name first, such as HELLO.C or HELLO.BAS.", "&OK|&Cancel") != 0 || !save_doc(d, 1)) {
            return NULL;
        }
    }
    if (d->language == LANG_NONE || stricmp(path_extension(d->path), ".H") == 0) {
        char text[200];
        snprintf(text, sizeof(text), "%s can run C (.C), BASIC (.BAS), Tercet (.TCT),\nassembly (.ASM) and batch files (.BAT).\n"
                 "This file is something else.", editor_name);
        message("Run", text, "&OK");
        return NULL;
    }
    for (int i = 0; i < 2; i++) {
        if (docs[i] && docs[i]->path[0] && doc_modified(docs[i]) && !save_doc(docs[i], 0)) {
            return NULL;
        }
    }
    return d;
}

/* Looks for the tool that this file needs. Returns 0 after a message. */
static int find_tool(struct doc *d, char *found)
{
    const char *tool = tools[d->language].name;
    char text[200];
    if (path_program(tool, found)) {
        return 1;
    }
    snprintf(found, PATH_MAX, "C:\\BIN\\%s.EXE", tool);
    if (path_exists(found)) {
        return 1;
    }
    snprintf(text, sizeof(text), "The %s, %s.EXE, is not on this disk yet.\nWithout it %s can write programs but not run them.",
             tools[d->language].what, tool, editor_name);
    message("Run", text, "&OK");
    return 0;
}

char waiting_program[PATH_MAX];
int exit_code;

/* Leaves the work to the BASIC that waits for us. Returns 0 when this program is not the one it has. */
static int hand_over(struct doc *d, int code)
{
    if (waiting_program[0] == 0 || stricmp(d->path, waiting_program) != 0) {
        return 0;
    }
    do_command(M_EXIT);                /* asks about a text without a name; all others are saved */
    exit_code = leaving ? code : 0;
    return 1;
}

/* A tool or a program did not start. When the prompt of BASIC has started EDIT, there is no room for a second BASIC. */
static void not_started(struct doc *d, const char *path, int error)
{
    if (error == E_NOMEM && d->language == LANG_BAS) {
        message("Run", "There is not enough memory for BASIC. If its prompt has started\n"
                       "EDIT, go back there with Alt+X, and RUN starts the program.", "&OK");
    } else {
        complain(path, error);
    }
}

/* Makes the .EXE. BASIC makes none: it runs the text itself, and with /C it only looks for mistakes. */
static int translate(struct doc *d)
{
    const char *tool = tools[d->language].name;
    int basic = d->language == LANG_BAS;
    char found[PATH_MAX];
    char text[200];
    char exe[PATH_MAX];
    char *argv[5];
    int count = 0;
    int col;
    int row;
    int code;
    int width = seen_cols < 44 ? seen_cols : 44;
    clear_problems();
    if (d->language == LANG_BAT) {
        return 1;                      /* nothing to translate */
    }
    if (!find_tool(d, found)) {
        return 0;
    }
    refresh();
    open_box(width, 5, NULL, &col, &row);
    snprintf(text, sizeof(text), "%s is %s %s ...", tool, basic ? "checking" : "translating", path_name(d->path));
    con_field(col + 2, row + 2, width - 4, text, attr[C_DIALOG]);
    con_cursor(0, 0, CURSOR_HIDDEN);
    status(basic ? "Ctrl+C stops the check." : "Ctrl+C stops the translation.");
    argv[count++] = tool;
    if (basic) {
        argv[count++] = "/C";
    }
    if (extra_switch) {
        argv[count++] = extra_switch;
    }
    argv[count++] = d->path;
    argv[count] = NULL;
    code = run_tool(found, argv);
    uncover();
    status("");
    if (code < 0 && problem_count == 0) {
        not_started(d, found, code);
        return 0;
    }
    if (problem_count) {
        layout();
    }
    if (code != 0) {
        problem_at = 0;
        dos_beep(220, 60);
        panel_focus = 1;
        view->title = 1;
        status(problem_count == 1 ? "There is 1 message. Enter or F4 goes to the line." : "Enter or F4 goes to the line.");
        return 0;
    }
    if (basic || extra_switch) {       /* TIDE looks for what it wanted itself */
        return 1;
    }
    exe_name(d->path, exe);
    if (!path_exists(exe)) {
        snprintf(text, sizeof(text), "%s has not made %.60s.", tool, path_name(exe));
        message("Run", text, "&OK");
        return 0;
    }
    return 1;
}

int compile(void)
{
    struct doc *d = prepare();
    if (d == NULL || hand_over(d, BASIC_CHECKS) || !translate(d)) {
        return 0;
    }
    status(d->language == LANG_BAT ? "A batch file needs no translation."
         : d->language == LANG_BAS ? "BASIC has found no mistakes." : "The translation is complete.");
    return 1;
}

/* --- running --- */

/* Cuts program_arguments into words; quotes keep blanks together. */
static int split_arguments(char **argv, int most, char *text)
{
    int count = 0;
    strcpy(text, program_arguments);
    while (count < most) {
        char *to;
        int quoted = 0;
        while (*text == ' ') {
            text++;
        }
        if (*text == 0) {
            break;
        }
        argv[count++] = text;
        to = text;
        while (*text && (quoted || *text != ' ')) {
            if (*text == '"') {
                quoted = !quoted;
            } else {
                *to++ = *text;
            }
            text++;
        }
        if (*text) {
            text++;
        }
        *to = 0;
    }
    return count;
}

static void wait_for_key(void)
{
    struct event e;
    covered++;                         /* our windows are not on the screen, so nobody may paint them */
    do {
        next_event(&e);
    } while (e.kind != E_KEY && e.kind != E_DOWN);
    covered--;
    while (event_waiting()) {
        con_key();
    }
}

/* The screen of the program that has ended is there; the last row tells it. */
static void show_end(struct doc *d, int code)
{
    last_code = code;
    con_fill(0, con.rows - 1, con.cols, 1, ' ', attr[C_STATUS]);
    if (code == E_INTR) {
        con_printf(1, con.rows - 1, attr[C_STATUS], "%s was stopped. Press any key to return to %s.", path_name(d->path), editor_name);
    } else {
        con_printf(1, con.rows - 1, attr[C_STATUS], "%s has ended with code %d. Press any key to return to %s.", path_name(d->path), code,
                   editor_name);
    }
    dos_cursor(CURSOR_HIDDEN);
    wait_for_key();
    repaint();
}

static void run_file(struct doc *d)
{
    char path[PATH_MAX];
    char words[162];
    char line[PATH_MAX + 170];
    char *argv[40];
    char *shell = getenv("COMSPEC");
    struct coninfo now;
    int pid;
    int code;
    int count = 1;
    if (d->language == LANG_BAT) {
        strcpy(path, shell ? shell : "C:\\COMMAND.EXE");
        snprintf(line, sizeof(line), "%s %s", d->path, program_arguments);
        argv[0] = "COMMAND";
        argv[1] = "/C";
        argv[2] = line;
        count = 3;
    } else if (d->language == LANG_BAS) {
        if (!find_tool(d, path)) {
            return;
        }
        argv[0] = "BASIC";
        argv[1] = d->path;             /* and no arguments: BASIC takes one file, and its programs have no argv */
        count = 2;
    } else {
        exe_name(d->path, path);
        argv[0] = path;
        count += split_arguments(argv + 1, 38, words);
    }
    argv[count] = NULL;
    dos_setcolor(ATTR(GREY, BLACK));
    dos_clear();
    dos_cursor(CURSOR_LINE);
    pid = spawn_with(path, argv, SPAWN_FOREGROUND, NULL);
    if (pid < 0) {
        repaint();
        refresh();
        not_started(d, path, pid);
        return;
    }
    code = dos_wait(pid);
    dos_coninfo(&now);
    memcpy(output, con_cell(0, 0), sizeof(output));
    has_output = 1;
    show_end(d, code);
}

void run_program(int always_compile)
{
    struct doc *d = prepare();
    char exe[PATH_MAX];
    if (d == NULL || hand_over(d, BASIC_RUNS)) {
        return;
    }
    exe_name(d->path, exe);
    if (always_compile || (d->language == LANG_C || d->language == LANG_ASM || d->language == LANG_TCT) && !path_exists(exe)) {
        if (!translate(d)) {
            return;
        }
    }
    run_file(d);
}

void output_screen(void)
{
    if (!has_output) {
        message("Output screen", "No program has run yet. F5 starts yours.", "&OK");
        return;
    }
    memcpy(con_cell(0, 0), output, sizeof(output));
    dos_cursor(CURSOR_HIDDEN);
    wait_for_key();
    repaint();
}
