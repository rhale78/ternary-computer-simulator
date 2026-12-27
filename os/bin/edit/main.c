/* EDIT - the editor and programming environment of TernDOS.

       EDIT                       an empty text
       EDIT HELLO.C               one file
       EDIT HELLO.C +12           ... at line 12
       EDIT HELLO.C HELLO.H       two files in two windows  */
#include "edit.h"

#define ANY -1
#define KEY_MINUS 108
#define KEY_PLUS  109                  /* the key with = and + */

/* Keys that stand for a command, wherever the cursor is. */
struct shortcut { int code; int ctrl; int shift; int alt; int command; };
static const struct shortcut shortcuts[] = {
    { KEY_F1,        0, 0, 0,   M_HELP },
    { KEY_F1,        0, 1, 0,   M_HELP_KEYS },
    { KEY_F1,        1, ANY, 0, M_HELP_WORD },
    { KEY_F1 + 1,    0, 0, 0,   M_SAVE },
    { KEY_F1 + 1,    0, 1, 0,   M_SAVE_AS },
    { KEY_F1 + 2,    0, 0, 0,   M_REPEAT },
    { KEY_F1 + 4,    0, ANY, 0, M_BUILD_RUN },
    { KEY_F1 + 4,    1, ANY, 0, M_RUN },
    { KEY_F1 + 4,    0, ANY, 1, M_OUTPUT },
    { KEY_F1 + 5,    0, ANY, 0, M_NEXT_WINDOW },
    { KEY_F1 + 6,    0, ANY, 0, M_COMPILE },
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

static int shortcut_for(struct event *e)
{
    for (int i = 0; i < sizeof(shortcuts) / sizeof(struct shortcut); i++) {
        const struct shortcut *s = &shortcuts[i];
        if (s->code == e->code && s->ctrl == e->ctrl && s->alt == e->alt && (s->shift == ANY || s->shift == e->shift)) {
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
    int command;
    int menu;
    if (edit_pending()) {
        edit_key(e);
        return;
    }
    status("");
    if (panel_event(e)) {
        return;
    }
    if (e->code == KEY_F1 + 3) {       /* F4: the next error; without errors the screen of the program */
        if (problem_count) {
            next_problem(e->shift ? -1 : 1);
        } else {
            output_screen();
        }
        return;
    }
    if (e->code == KEY_F1 + 2 && e->shift || e->code == 'L' && e->ctrl && e->shift) {
        find_again(1);
        return;
    }
    if (e->code == KEY_F1 + 9) {
        open_menu(0, -1);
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

static void read_arguments(int argc, char **argv)
{
    char path[PATH_MAX];
    int files = 0;
    int line = 0;                      /* given in front of the name */
    int waiting = 0;
    for (int i = 1; i < argc; i++) {
        if (argv[i][0] == '+') {
            line = atoi(argv[i] + 1);
        } else if (stricmp(argv[i], "/B") == 0) {
            waiting = 1;
        } else if (files < 2) {
            full_path(argv[i], path);
            view = &views[files];
            files += open_file(view, path);
            if (waiting) {
                strcpy(waiting_program, path);
                waiting = 0;
            }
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
    if (help_wanted(argc, argv, "EDIT")) {
        return 0;
    }
    con_open();
    follow_size();
    old_break = dos_breakmode(0);
    load_options();
    set_scheme(options.scheme);
    syntax_start();
    view_show(&views[1], NULL);
    if (!open_file(view, "")) {
        con_close();
        fprintf(stderr, "EDIT: there is not enough memory\n");
        return 1;
    }
    refresh();
    read_arguments(argc, argv);
    while (!leaving) {
        struct event e;
        /* When keys come faster than the screen can follow, the text goes first. */
        if (!event_waiting() || skipped > 5) {
            refresh();
            skipped = 0;
        } else {
            skipped++;
        }
        next_event(&e);
        if (e.kind == E_KEY) {
            key(&e);
        } else if (e.kind == E_ALT) {
            open_menu(0, -1);
        } else if (e.kind == E_SIZE) {
            layout();
        } else {
            mouse(&e);
        }
    }
    con_close();
    dos_breakmode(old_break);
    return exit_code;
}
