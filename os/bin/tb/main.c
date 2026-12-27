/* TB - BASIC with windows: writing a program, running it and looking into it while it stands still.

       TB                         an empty program
       TB HANOI.BAS               one file
       TB HANOI.BAS +12           ... at line 12
       TB /RUN HANOI.BAS          and starts it at once
       TB HANOI.BAS /CMD a b      COMMAND$ is "a b"  */
#include "tb.h"

#define ANY -1
#define KEY_MINUS 108
#define KEY_PLUS  109                  /* the key with = and + */

struct shortcut { int code; int ctrl; int shift; int alt; int command; };
static const struct shortcut shortcuts[] = {
    { KEY_F1,        0, 0, 0,   M_HELP_WORD },
    { KEY_F1,        1, ANY, 0, M_HELP_WORD },
    { KEY_F1,        0, 1, 0,   M_HELP_INDEX },
    { KEY_F1 + 1,    0, 0, 0,   M_LIST },
    { KEY_F1 + 1,    0, 1, 0,   M_NEXT_PIECE },
    { KEY_F1 + 2,    0, 0, 0,   M_REPEAT },
    { KEY_F1 + 3,    0, ANY, 0, M_OUTPUT },
    { KEY_F1 + 4,    0, 0, 0,   M_CONTINUE },
    { KEY_F1 + 4,    0, 1, 0,   M_START },
    { KEY_F1 + 4,    1, ANY, 0, M_CHECK },
    { KEY_F1 + 5,    0, ANY, 0, M_NEXT_WINDOW },
    { KEY_F1 + 6,    0, ANY, 0, M_TO_CURSOR },
    { KEY_F1 + 7,    0, ANY, 0, M_STEP },
    { KEY_F1 + 8,    0, ANY, 0, M_BREAKPOINT },
    { KEY_F1 + 9,    0, ANY, 0, M_OVER },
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
    if (view == IMMEDIATE && e->code == KEY_ENTER && !e->ctrl) {
        immediate_enter();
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
        for (int i = 0; i < 2; i++) {
            struct view *v = &views[i];
            if (v->rows > 0 && e->row >= v->row && e->row <= v->row + v->rows + 1) {
                if (v != view) {
                    view = v;
                    views[0].title = 1;
                    views[1].title = 1;
                    view_place(v);
                }
                mouse_edit(e, v);
            }
        }
        return;
    }
    mouse_edit(e, view);
}

void handle(struct event *e)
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

/* Returns 1 when the program is to start at once. */
static int read_arguments(int argc, char **argv)
{
    char path[PATH_MAX];
    int line = 0;
    int start = 0;
    int words = 0;                     /* behind /CMD: for COMMAND$ */
    path[0] = 0;
    for (int i = 1; i < argc; i++) {
        if (words) {
            engine_command_word(argv[i]);
        } else if (stricmp(argv[i], "/CMD") == 0) {
            words = 1;
        } else if (argv[i][0] == '+') {
            line = atoi(argv[i] + 1);
        } else if (stricmp(argv[i], "/RUN") == 0) {
            start = 1;
        } else {
            full_path(argv[i], path);
            if (*path_extension(path) == 0 && strlen(path) < PATH_MAX - 5) {
                strcat(path, ".BAS");
            }
        }
    }
    if (path[0] && pieces_open(path) && line > 0) {
        int piece;
        doc_free(pieces_join());       /* works out in which rows the pieces lie */
        piece = piece_at(line, &line);
        piece_show(piece);
        go_line(line);
    }
    return start && path[0];
}

int main(int argc, char **argv)
{
    int old_break;
    int skipped = 0;
    asm(".equ __stack, 32805");
    asm(".equ __trusted, 1");          /* INP, OUT, PEEK and POKE reach everywhere, as in BASIC */
    if (help_wanted(argc, argv, "TB")) {
        return 0;
    }
    con_open();
    follow_size();
    old_break = dos_breakmode(0);
    file_pattern = "*.BAS";
    load_options();
    set_scheme(options.scheme);
    syntax_start();
    shown = -1;
    if (!immediate_open() || !pieces_open("")) {
        con_close();
        fprintf(stderr, "TB: there is not enough memory\n");
        return 1;
    }
    move_border(con.rows);             /* the lower window is small at first */
    refresh();
    if (read_arguments(argc, argv)) {
        session_start(GO);
    }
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
        look_after(&e);
    }
    engine_close();
    con_close();
    dos_breakmode(old_break);
    return 0;
}
