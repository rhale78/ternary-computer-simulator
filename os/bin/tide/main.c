/* TIDE - the editor for programs in Tercet: help, and a look into the program while it runs.

       TIDE                       an empty program
       TIDE JAR.TCT               one file; .TCT may be left out
       TIDE JAR.TCT +12           ... at line 12
       TIDE A.TCT B.TCT           two files in two windows  */
#include "tide.h"

asm("        .equ __trusted, 1");         /* debug.c looks into the program that it runs */

#define ANY -1
#define KEY_MINUS 108
#define KEY_PLUS  109                  /* the key with = and + */

struct shortcut { int code; int ctrl; int shift; int alt; int command; };
static const struct shortcut shortcuts[] = {
    { KEY_F1,        ANY, 0, 0, M_HELP_WORD },
    { KEY_F1,        0, 1, 0,   M_HELP_INDEX },
    { KEY_F1 + 1,    0, ANY, 0, M_OUTLINE },
    { KEY_F1 + 2,    0, 0, 0,   M_REPEAT },
    { KEY_F1 + 6,    0, 1, 0,   M_TESTS },
    { KEY_F1 + 4,    0, 0, 0,   M_BUILD_RUN },
    { KEY_F1 + 4,    0, 1, 0,   M_END },
    { KEY_F1 + 7,    0, ANY, 0, M_STEP },
    { KEY_F1 + 8,    0, 0, 0,   M_BREAK },
    { KEY_F1 + 8,    0, 1, 0,   M_WATCHES },
    { KEY_F1 + 8,    1, 0, 0,   M_CHANGES },
    { KEY_F1 + 9,    0, 0, 0,   M_OVER },
    { KEY_F1 + 9,    1, 0, 0,   M_TO_CURSOR },
    { KEY_F1 + 4,    1, 0, 0,   M_RUN },
    { KEY_F1 + 4,    0, ANY, 1, M_OUTPUT },
    { KEY_F1 + 5,    0, ANY, 0, M_NEXT_WINDOW },
    { KEY_F1 + 6,    0, 0, 0,   M_COMPILE },
    { KEY_SPACE,     1, ANY, 0, M_COMPLETE },
    { KEY_ENTER,     1, ANY, 0, M_COMPLETE },              /* some keyboards of Windows keep Ctrl+Space for themselves */
    { KEY_PLUS,      0, ANY, 1, M_GROW },
    { KEY_MINUS,     0, ANY, 1, M_SHRINK },
    { KEY_BACKSPACE, 0, 0, 1,   M_UNDO },
    { KEY_BACKSPACE, 0, 1, 1,   M_REDO },
    { KEY_INS,       1, 0, 0,   M_COPY },
    { KEY_INS,       0, 1, 0,   M_PASTE },
    { KEY_DEL,       0, 1, 0,   M_CUT },
    { 'Z',           1, 0, 0,   M_UNDO },
    { 'Z',           1, 1, 0,   M_REDO },
    { 'X',           1, ANY, 0, M_CUT },
    { 'C',           1, ANY, 0, M_COPY },
    { 'V',           1, ANY, 0, M_PASTE },
    { 'A',           1, ANY, 0, M_SELECT_ALL },
    { 'F',           1, ANY, 0, M_FIND },
    { 'L',           1, 0, 0,   M_REPEAT },
    { 'G',           1, ANY, 0, M_GOTO },
    { 'S',           1, ANY, 0, M_SAVE },
    { 'O',           1, ANY, 0, M_OPEN },
    { 'X',           0, ANY, 1, M_EXIT },
};

struct event kept_event;               /* came while the list was open, and is not for the list */

static int shortcut_for(struct event *e)
{
    for (int i = 0; i < sizeof(shortcuts) / sizeof(struct shortcut); i++) {
        const struct shortcut *s = &shortcuts[i];
        if (s->code == e->code && (s->ctrl == ANY || s->ctrl == e->ctrl) && s->alt == e->alt
            && (s->shift == ANY || s->shift == e->shift)) {
            return s->command;
        }
    }
    return 0;
}

static void open_menu(int menu, int by_mouse)
{
    int command;
    refresh();                         /* the text behind the menu must be right */
    command = menu_run(menu, by_mouse);
    if (command) {
        do_command(command);
    }
}

static void key(struct event *e)
{
    struct event later;
    int command;
    int menu;
    if (edit_pending()) {
        edit_key(e);
        return;
    }
    key_seen();
    if (panel_event(e)) {
        return;
    }
    if (e->code == KEY_F1 + 3 && !e->alt) {                /* F4: the next message or mark; without any the screen of the program */
        if (debug_state) {
            do_command(M_OUTPUT);
        } else if (problem_count) {
            next_problem(e->shift ? -1 : 1);
        } else if (next_mark(1) >= 0) {
            go_to(next_mark(e->shift ? -1 : 1), 0);
        } else {
            do_command(M_OUTPUT);
        }
        return;
    }
    if (e->code == KEY_F1 + 2 && e->shift || e->code == 'L' && e->ctrl && e->shift) {
        find_again(1);
        return;
    }
    command = shortcut_for(e);
    if (command) {
        do_command(command);
        return;
    }
    if (e->alt && !e->ctrl) {
        menu = menu_for_key(e->code);
        if (menu >= 0) {
            open_menu(menu, 0);
        }
        return;
    }
    edit_key(e);
    if (e->ch == '.' && options.after_point && !event_waiting() && complete(&later, 0)) {
        kept_event = later;
    }
}

static void mouse(struct event *e)
{
    if (e->kind == E_DOWN || e->kind == E_DOUBLE) {
        status("");
        if (e->row == 0) {
            int menu = menu_at(e->col);
            if (menu >= 0) {
                open_menu(menu, 1);
            }
            return;
        }
        if (panel_event(e)) {
            return;
        }
        for (int i = 0; i < 2; i++) {
            struct view *v = &views[i];
            if (v->rows > 0 && e->row >= v->row && e->row <= v->row + v->rows + 1) {
                if (v != view || panel_focus) {
                    panel_focus = 0;
                    view = v;
                    views[0].title = 1;
                    views[1].title = 1;
                    panel_paint();
                    view_place(v);
                }
                mouse_edit(e, v);
            }
        }
        return;
    }
    mouse_edit(e, view);
}

static void handle(struct event *e)
{
    if (e->kind == E_KEY) {
        key(e);
    } else if (e->kind == E_ALT) {
        open_menu(0, -1);
    } else if (e->kind == E_SIZE) {
        layout();
    } else {
        mouse(e);
    }
}

static void read_arguments(int argc, char **argv)
{
    char path[PATH_MAX];
    int files = 0;
    int line = 0;                      /* given in front of the name */
    for (int i = 1; i < argc; i++) {
        if (argv[i][0] == '+') {
            line = atoi(argv[i] + 1);
        } else if (files < 2) {
            full_path(argv[i], path);
            if (*path_extension(path) == 0 && strlen(path) < PATH_MAX - 5) {
                strcat(path, ".TCT");
            }
            view = &views[files];
            files += open_file(view, path);
            view = &views[files > 1];
        }
        if (files && line) {
            go_line(line - 1);
            line = 0;
        }
    }
    view = &views[0];
}

int main(int argc, char **argv)
{
    int old_break;
    int skipped = 0;
    asm(".equ __stack, 19683");
    if (help_wanted(argc, argv, "TIDE")) {
        return 0;
    }
    con_open();
    follow_size();
    old_break = dos_breakmode(0);
    file_pattern = "*.TCT";
    load_options();
    set_scheme(options.scheme);
    syntax_start();
    view_show(&views[1], NULL);
    if (!open_file(view, "")) {
        con_close();
        fprintf(stderr, "TIDE: there is not enough memory\n");
        return 1;
    }
    view->doc->language = LANG_TCT;    /* a new text here is a program */
    refresh();
    read_arguments(argc, argv);
    while (!leaving) {
        struct event e;
        if (kept_event.kind) {
            e = kept_event;
            kept_event.kind = 0;
            handle(&e);
            continue;
        }
        /* When keys come faster than the screen can follow, the text goes first. */
        if (!event_waiting() || skipped > 5) {
            refresh();
            skipped = 0;
        } else {
            skipped++;
        }
        next_event(&e);
        handle(&e);
    }
    con_close();
    dos_breakmode(old_break);
    return 0;
}
