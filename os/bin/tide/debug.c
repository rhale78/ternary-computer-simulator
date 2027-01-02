/* debug.c - a look into the program while it runs: breakpoints, one line after the other, variables and watches.

   TCT /D makes the program as DEBUG$$$.EXE beside the source. Before each line it asks whether it should stop, and while
   it is stopped it waits until TIDE lets it go (os/lib/tercet_debug.c). TIDE is a trusted program, so it reads and writes the
   block that both know, `__t_debug`; the .SYM file tells where that is. The program has a console of its own: in DESK and WIN
   a window beside TIDE; on a whole screen TIDE is the manager of that console and shows it, with F4 or while it is busy. */
#include "tide.h"
#include <dos.h>
#include <time.h>
#include <tercet_debug.h>

#define MOST_BREAKS 30
#define AT_ONCE 200                    /* ms: a program that stops again so soon does not make the screen flicker */

int debug_state = DEBUG_OFF;

static struct { struct doc *doc; int line; } breaks[MOST_BREAKS];
static int break_count;
static struct doc *program;            /* what runs */
static int here = -1;                  /* its line, when it is stopped */
static int child;
static int window;
static struct t_debug *block;
static char *table;                    /* its lines and how many, as they were at the start: the program can write over what it */
static int table_lines;                /* tells us, and we must not write where that leads */
static int until = -1;                 /* the line up to which it runs, and what stood in its table for it */
static int until_was;
static int changed;                    /* the text is not the one that runs any more */
static int to_the_end;                 /* nobody goes step by step: what it wrote is shown when it ends */

/* --- breakpoints --- */

static int *text_there(int *text);

static int find_break(struct doc *d, int line)
{
    for (int i = 0; i < break_count; i++) {
        if (breaks[i].doc == d && breaks[i].line == line) {
            return i;
        }
    }
    return -1;
}

int has_break(struct doc *d, int line)
{
    return find_break(d, line) >= 0;
}

/* --- a variable that is watched --- */

static char before[60];                /* its value at the last stop, as the list shows it */

/* The line "name = value" of the variable, or NULL. */
static char *value_of(const char *name)
{
    static char found[60];
    char *lines[60];
    int length = strlen(name);
    int count = text_lines(text_there(block->values), lines, 60);
    char *result = NULL;
    while (count) {
        char *s = lines[--count];
        if (strncmp(s, name, length) == 0 && strncmp(s + length, " = ", 3) == 0) {
            strlcpy(found, s + length + 3, sizeof(found));     /* those of the function stand before those of the program */
            result = found;
        }
        free(s);
    }
    return result;
}

void toggle_change(void)
{
    char name[DEBUG_NAME];
    char text[100];
    char *value;
    int from;
    int to;
    if (debug_state != DEBUG_STOPPED) {
        message("Stop when it changes", "This works while the program is stopped, because only then\nits variables are there. F8 starts it and stops at the first line.", "&OK");
        return;
    }
    if (block->wanted[0]) {
        block->wanted[0] = 0;
        status("The program does not look at a variable any more.");
        return;
    }
    word_at(view->cursor, &from, &to);
    to = to - from < DEBUG_NAME ? to : from;
    name[text_copy(view->doc->text, from, name, to - from)] = 0;
    value = name[0] ? value_of(name) : NULL;
    if (value == NULL) {
        status("There is no variable at the cursor that is known in this line.");
        return;
    }
    strcpy(before, value);
    strcpy(block->wanted, name);
    snprintf(text, sizeof(text), "The program stops when %s changes. F5 lets it run, Ctrl+F9 ends this.", name);
    status(text);
}

/* Why it stands here, when that was not a line. */
static void say_change(void)
{
    char text[55];                     /* beside it stand line and column */
    char *value;
    if (block->wanted[0] == 0) {
        return;
    }
    if (block->why == DEBUG_OVER) {
        snprintf(text, sizeof(text), "%s is over, was %s", block->wanted, before);
        block->wanted[0] = 0;
        status(text);
        return;
    }
    if (block->why == DEBUG_CHANGED) {
        snprintf(text, sizeof(text), "%s changed in line %d, was %s", block->wanted, block->made, before);
        status(text);
    }
    value = value_of(block->wanted);
    if (value) {
        strcpy(before, value);
    }
}

int is_here(struct doc *d, int line)
{
    return debug_state == DEBUG_STOPPED && d == program && line == here;
}

/* In the head of a function or watch it means: when that runs. A line where nothing is done hands it to the next one. */
static int real_line(int line)
{
    char text[TEXT_SIZE];
    char *s = text;
    if (block == NULL || line < 0 || line >= table_lines) {
        return line;
    }
    copy_line(program, line, text);
    s += strspn(s, " \t");
    if (strncmp(s, "fun ", 4) == 0 || strncmp(s, "hidden fun ", 11) == 0 || strncmp(s, "prop ", 5) == 0 || strncmp(s, "new(", 4) == 0) {
        return line;
    }
    for (int i = line; i < table_lines; i++) {
        if (table[i + 1]) {
            return i;
        }
    }
    return line;
}

static void set_in_program(int line, int on)
{
    if (block && line >= 0 && line < table_lines) {
        table[line + 1] = on ? 1 : -1;
    }
}

void toggle_break(int line)
{
    struct doc *d = view->doc;
    int i;
    if (d->language != LANG_TCT || line < 0 || line > d->text->lines) {
        return;
    }
    if (debug_state && d == program) {
        line = real_line(line);
    }
    i = find_break(d, line);
    if (i >= 0) {
        breaks[i] = breaks[--break_count];
    } else if (break_count == MOST_BREAKS) {
        status("There are 30 breakpoints already.");
        return;
    } else {
        breaks[break_count].doc = d;
        breaks[break_count++].line = line;
    }
    if (d == program) {
        set_in_program(line, i < 0);
    }
    repaint_lines(d, line, line);
}

void drop_breaks(struct doc *d)
{
    for (int i = break_count - 1; i >= 0; i--) {
        if (d == NULL || breaks[i].doc == d) {
            int line = breaks[i].line;
            struct doc *of = breaks[i].doc;
            breaks[i] = breaks[--break_count];
            if (of == program) {
                set_in_program(line, 0);
            }
            repaint_lines(of, line, line);
        }
    }
}

/* The text of a program has changed: breakpoints stay at their lines, and a program that runs is another one now. */
void breaks_moved(struct doc *d, int line, int lines_out, int lines_in)
{
    for (int i = break_count - 1; i >= 0; i--) {
        if (breaks[i].doc == d && breaks[i].line > line) {
            if (breaks[i].line <= line + lines_out) {
                breaks[i] = breaks[--break_count];
            } else {
                breaks[i].line += lines_in - lines_out;
            }
        }
    }
    if (debug_state && d == program) {
        changed = 1;
    }
}

int wants_debugger(struct doc *d)
{
    for (int i = 0; i < break_count; i++) {
        if (breaks[i].doc == d) {
            return 1;
        }
    }
    return 0;
}

/* --- the program --- */

/* Finds the program in the list of the system. 0: it is over, or it is not there at all. */
static int look_for_child(struct procinfo *p)
{
    for (int i = 0; dos_procinfo(i, p) > 0; i++) {
        if (p->pid == child) {
            return p->state != PROC_ENDED;
        }
    }
    return 0;
}

static int alive(void)
{
    struct procinfo p;
    return look_for_child(&p);
}

static void file_beside(char *to, const char *ending)
{
    strcpy(to, program->path);         /* begin() has seen that there is room */
    strcpy(path_name(to), "DEBUG$$$.");
    strcat(to, ending);
}

/* A text of the program, which has its length in front, or an empty one when the address or the length is nonsense. */
static int *text_there(int *text)
{
    static int nothing[2];
    int at = (int)text;
    int end = at < UPPER_RAM ? 797000 : 7174000;               /* of the RAM, or of the upper RAM */
    return at > 0 && at < end && text[0] >= 0 && text[0] < end - at ? text : nothing;
}

/* The place of a name in the .SYM file, or -1: "S 1234 name". */
static int find_symbol(const char *path, const char *name)
{
    char line[200];
    int at = -1;
    FILE *f = fopen(path, "r");
    if (f == NULL) {
        return -1;
    }
    while (at < 0 && fgets(line, sizeof(line), f)) {
        if (line[0] == 'S' && line[1] == ' ') {
            char *space = strchr(line + 2, ' ');
            if (space && strncmp(space + 1, name, strlen(name)) == 0 && space[1 + strlen(name)] <= ' ') {
                at = atoi(line + 2);
            }
        }
    }
    fclose(f);
    return at;
}

/* It is over, or has to be. The screen of it is kept for F4. */
static void end_program(int kill, const char *why)
{
    char path[PATH_MAX];
    char text[100];
    struct wininfo info;
    struct doc *ended;
    int code;
    int seen;
    int old = here;
    if (kill) {
        dos_kill(child);
    }
    code = dos_wait(child);
    seen = dos_wininfo(window, &info, 0) >= 0;
    if (seen) {
        keep_output((int *)info.page);
        dos_winclose(window);
    }
    debug_state = DEBUG_OFF;
    block = NULL;
    here = -1;
    until = -1;
    changed = 0;
    repaint_lines(program, old, old);
    file_beside(path, "EXE");
    remove(path);
    file_beside(path, "SYM");
    remove(path);
    ended = program;
    program = NULL;
    clear_problems();
    if (why) {
        status(why);
    } else {
        snprintf(text, sizeof(text), "The program has ended with code %d.%s", code, seen ? " F4 shows its screen." : "");
        if (seen && to_the_end) {
            show_output(ended, code);
        }
        status(text);
        if (seen) {
            find_failure(code);
        }
    }
}

void stop_debugging(const char *why)
{
    if (debug_state) {
        end_program(1, why);
    }
}

static void has_stopped(void)
{
    int old = here;
    debug_state = DEBUG_STOPPED;
    here = block->line - 1;
    here = here < 0 ? 0 : here > program->text->lines ? program->text->lines : here;
    if (until >= 0) {
        table[until + 1] = until_was;
        until = -1;
    }
    if (view->doc != program) {
        for (int i = 0; i < 2; i++) {
            if (views[i].rows > 0 && views[i].doc == program) {
                view = &views[i];
                views[0].title = views[1].title = 1;
            }
        }
    }
    clear_problems();
    list_values(text_there(block->values));
    go_line(here);
    repaint_lines(program, old, old);
    repaint_lines(program, here, here);
    status("");                        /* the keys of the debugger stand there */
    say_change();
}

/* Something may have happened while the editor was busy with other things. Returns 0 when the program goes on. */
int debug_look(void)
{
    if (debug_state == DEBUG_OFF) {
        return 0;
    }
    if (changed) {
        stop_debugging("The program was changed, so it does not run any more.");
        return 1;
    }
    if (!alive()) {
        end_program(0, NULL);
        return 1;
    }
    if (debug_state == DEBUG_RUNNING && block->state == DEBUG_WAITS) {
        has_stopped();
        return 1;
    }
    return 0;
}

/* The console of the program on our screen, until it stops, ends, or somebody wants the editor back with F4. */
void show_program(void)
{
    static const int keys[] = { WIN_KEY(KEY_F1 + 3, 0), WIN_KEY(KEY_F1 + 4, MOD_SHIFT) };
    struct wininfo info;
    int wish = 0;
    int stopped = debug_state == DEBUG_STOPPED;
    if (debug_state == DEBUG_OFF) {
        output_screen();
        return;
    }
    if (dos_wininfo(window, &info, 0) < 0) {
        status("The program has a window of its own.");
        return;
    }
    covered++;
    dos_winkeys(keys, 2);
    if (!stopped) {
        dos_winfocus(window, 0, 0);
    }
    while (!wish && alive() && (stopped || block->state != DEBUG_WAITS)) {
        if (dos_wininfo(window, &info, 0) >= 0) {
            memcpy(con_cell(0, 0), (int *)info.page, 2000 * sizeof(int));
            dos_gotoxy(info.col, info.row);
            dos_cursor(info.shape < 0 ? CURSOR_HIDDEN : info.shape);
        }
        while (!wish && con_keyready()) {
            int key = con_key();
            wish = stopped ? 1 : KEY_CODE(key) == KEY_F1 + 3 ? 1 : KEY_CODE(key) == KEY_F1 + 4 ? 2 : wish;
        }
        if (!wish) {
            dos_winwait(30);
        }
    }
    dos_winfocus(0, 0, 0);
    dos_winkeys(keys, 0);
    dos_cursor(CURSOR_HIDDEN);
    covered--;
    repaint();
    refresh();
    if (wish == 2) {
        stop_debugging("The program was ended.");
    } else if (!stopped && !debug_look()) {
        status("The program runs. F4 shows it, F9 sets a breakpoint, Shift+F5 ends it.");
    }
}

/* Lets it go, up to a line in a frame that is not below the limit. */
static void go(int limit)
{
    int old = here;
    int begun;
    to_the_end = limit == DEBUG_NEVER;
    debug_state = DEBUG_RUNNING;
    here = -1;
    repaint_lines(program, old, old);
    block->limit = limit;
    block->state = DEBUG_RUNS;
    begun = clock();
    while (clock() - begun < AT_ONCE) {
        if (debug_look()) {
            return;
        }
        dos_sleep(5);
    }
    clear_problems();
    refresh();
    show_program();
}

static int too_long(struct doc *d)
{
    if (path_name(d->path) - d->path + 13 <= PATH_MAX) {   /* DEBUG$$$.EXE */
        return 0;
    }
    message("Debug", "The path of this program is too long for the debugger.", "&OK");
    return 1;
}

static int begin(void)
{
    char path[PATH_MAX];
    struct procinfo p;
    int offset;
    int begun;
    struct doc *d = view->doc;
    if (too_long(d)) {
        return 0;
    }
    d = debug_translate();
    if (d == NULL || too_long(d)) {    /* a new text gets its name only now */
        return 0;
    }
    program = d;
    file_beside(path, "SYM");
    offset = find_symbol(path, "__t_debug");
    file_beside(path, "EXE");
    window = offset < 0 ? -1 : con.console > 2 ? dos_winopen(60, 12) : dos_winopen(80, 25);        /* TIDE should stay visible beside it */
    if (window < 0) {
        message("Debug", offset < 0 ? "The compiler has not written what the debugger needs." :
                "There is no free console for the program.", "&OK");
        program = NULL;
        return 0;
    }
    child = start_in_window(path, window);
    if (child < 0) {
        dos_winclose(window);
        message("Debug", "The program could not be started.", "&OK");
        program = NULL;
        return 0;
    }
    debug_state = DEBUG_RUNNING;
    changed = 0;
    to_the_end = 1;
    begun = clock();
    for (;;) {
        if (!look_for_child(&p) || clock() - begun > 4000) {
            end_program(1, "The program did not answer.");
            return 0;
        }
        if (p.base) {
            block = (struct t_debug *)(p.base + offset);
            if (block->state == DEBUG_BEGINS) {
                break;
            }
        }
        dos_sleep(5);
    }
    table = block->lines;
    table_lines = block->count;
    if (table_lines < 0 || table_lines > p.size || (int)table < p.base || (int)table + table_lines + 1 > p.base + p.size) {
        end_program(1, "The program did not answer as it should.");
        return 0;
    }
    for (int i = 0; i < break_count; i++) {
        if (breaks[i].doc == program) {
            int line = real_line(breaks[i].line);
            if (line != breaks[i].line) {
                repaint_lines(program, breaks[i].line, breaks[i].line);
                breaks[i].line = line;
                repaint_lines(program, line, line);
            }
            set_in_program(line, 1);
        }
    }
    return 1;
}

/* F5, F8, F10 and Ctrl+F10. The first of them starts the program. */
void debug_go(int how)
{
    int line;
    int first = debug_state == DEBUG_OFF;
    view_place(view);
    line = view->line;
    if (debug_state == DEBUG_RUNNING) {
        show_program();
        return;
    }
    if (first && !begin()) {
        return;
    }
    if (how == M_TO_CURSOR) {
        line = real_line(line);
        if (line >= 0 && line < table_lines && table[line + 1] == -1) {
            until = line;
            until_was = -1;
            table[line + 1] = 1;
        }
    }
    go(how == M_GO || how == M_TO_CURSOR ? DEBUG_NEVER : how == M_STEP || first ? 0 : block->frame);
}

/* --- all watches --- */

#define MOST_WATCHES 100
static char *watch_lines[MOST_WATCHES];                    /* line, state, how often, text */
static int watch_count;

static char *watch_item(int index)
{
    static char text[90];
    char *part[4];
    char copy[200];
    strlcpy(copy, watch_lines[index], sizeof(copy));
    part[0] = copy;
    for (int i = 1; i < 4; i++) {
        part[i] = strchr(part[i - 1], '\t');
        if (part[i] == NULL) {
            return "";
        }
        *part[i]++ = 0;
    }
    snprintf(text, sizeof(text), "%c%5s  %-9s %6s  %.50s", has_break(program, atoi(part[0]) - 1) ? '*' : ' ', part[0], part[1], part[2], part[3]);
    return text;
}

void show_watches(void)
{
    static struct control controls[] = {
        { D_LIST, 3, 2, 70, 13, "&Line    State       Runs  Watch", NULL, 0, 0, 0, watch_item },
        { D_BUTTON, 3, 16, 0, 0, "&Go there" },
        { D_BUTTON, 17, 16, 0, 0, "&Stop when it runs" },
        { D_BUTTON, 40, 16, 0, 0, "Cancel" },
    };
    static struct dialog dialog = { "Watches", 76, 18, controls, 4 };
    int button;
    if (debug_state != DEBUG_STOPPED) {
        message("Watches", "The list is there while the program is stopped:\nF8 starts it and stops at the first line.", "&OK");
        return;
    }
    watch_count = text_lines(text_there(block->watches), watch_lines, MOST_WATCHES);
    if (watch_count == 0) {
        message("Watches", "This program has no watches.", "&OK");
        return;
    }
    controls[0].count = watch_count;
    controls[0].value = 0;
    controls[0].at = 0;
    dialog.focus = 0;
    do {
        button = dialog_run(&dialog);
        if (button == 2) {
            toggle_break(atoi(watch_lines[controls[0].value]) - 1);
            refresh();
        }
    } while (button == 2);
    if (button == 1) {
        go_line(atoi(watch_lines[controls[0].value]) - 1);
    }
    while (watch_count) {
        free(watch_lines[--watch_count]);
    }
}
