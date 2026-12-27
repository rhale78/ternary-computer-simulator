/* DESK - windows for TernDOS.

       DESK            opens with a terminal
       DESK command    opens with this command in a window

   Every window is a console of the kernel with a program in it, usually a shell. The programs do not know about
   windows. DESK copies what they show to the screen, and the kernel sends keys and the mouse straight to the
   program in the window that is on top. */
#include "desk.h"

int leaving;

/* Keys that DESK keeps for itself; the kernel gives all others to the active window. */
struct shortcut { int code; int mods; int command; };
static const struct shortcut shortcuts[] = {
    { KEY_F1 + 11, 0,                   0 },               /* F12: the menu */
    { KEY_TAB,     MOD_ALT,             M_NEXT },
    { KEY_TAB,     MOD_ALT + MOD_SHIFT, -M_NEXT },         /* backwards */
    { KEY_F1 + 5,  MOD_ALT,             M_NEXT },
    { KEY_F1 + 5,  MOD_ALT + MOD_SHIFT, -M_NEXT },
    { KEY_F1 + 6,  MOD_ALT,             M_MOVE },
    { KEY_F1 + 7,  MOD_ALT,             M_SIZE },
    { KEY_F1 + 8,  MOD_ALT,             M_HIDE },
    { KEY_F1 + 9,  MOD_ALT,             M_LARGE },
    { KEY_ENTER,   MOD_ALT,             M_WHOLE },
    { KEY_F1 + 11, MOD_ALT,             M_CLOSE },
    { KEY_F1 + 3,  MOD_ALT,             M_CLOSE },         /* Alt+F4; a browser may keep this one */
};
#define SHORTCUTS (sizeof(shortcuts) / sizeof(struct shortcut))

static void reserve_keys(void)
{
    int keys[SHORTCUTS + MOST];
    for (int i = 0; i < SHORTCUTS; i++) {
        keys[i] = WIN_KEY(shortcuts[i].code, shortcuts[i].mods);
    }
    for (int i = 0; i < MOST; i++) {   /* Alt+1 to Alt+9 */
        keys[SHORTCUTS + i] = WIN_KEY('1' + i, MOD_ALT);
    }
    dos_winkeys(keys, SHORTCUTS + MOST);
}

static void leave(void)
{
    int busy = 0;
    char text[120];
    windows_look(1);
    for (int i = 0; i < MOST; i++) {
        busy += windows[i].number && window_busy(&windows[i]);
    }
    if (busy) {
        snprintf(text, sizeof(text), busy == 1 ? "A program is still running. It will be ended,\nand what it has not saved is lost."
                 : "%d programs are still running. They will be ended,\nand what they have not saved is lost.", busy);
        if (message("Leave DESK", text, "&Leave|&Stay", 1) != 0) {
            return;
        }
    }
    leaving = 1;
}

/* The commands of the window menu. */
static void window_command(int command)
{
    struct win *w = active();
    if (command == M_NEXT || command == -M_NEXT) {
        window_next(command);
        return;
    }
    if (command == M_ARRANGE) {
        windows_arrange();
        return;
    }
    if (w == NULL) {
        return;
    }
    switch (command) {
    case M_MOVE:
    case M_SIZE:
        if (w->state == S_NORMAL) {
            move_by_keys(w, command == M_SIZE);
        }
        break;
    case M_HIDE:  window_hide(w); break;
    case M_LARGE: window_state(w, w->state == S_LARGE ? S_NORMAL : S_LARGE); break;
    case M_WHOLE: window_state(w, w->state == S_WHOLE ? S_NORMAL : S_WHOLE); break;
    case M_CLOSE: window_close(w); break;
    }
}

void do_command(int command)
{
    switch (command) {
    case M_NONE:     break;
    case M_TERMINAL: start_terminal(); break;
    case M_EDITOR:   start_named("EDIT", S_LARGE); break;
    case M_FILES:    start_named("FILES", S_NORMAL); break;
    case M_RUN:      run_dialog(); break;
    case M_ABOUT:    about(); break;
    case M_LEAVE:    leave(); break;
    default:
        if (command >= M_PROGRAM) {
            start_program(command - M_PROGRAM);
        } else {
            window_command(command);
        }
    }
}

static void key(struct event *e)
{
    struct win *w = active();
    for (int i = 0; i < SHORTCUTS; i++) {
        if (KEY_HIGH(e->key) == WIN_KEY(shortcuts[i].code, shortcuts[i].mods)) {
            do_command(shortcuts[i].command ? shortcuts[i].command : menu_run(0));
            return;
        }
    }
    if (e->alt && e->code >= '1' && e->code <= '9') {
        w = &windows[e->code - '1'];
        if (w->number) {
            window_raise(w);
        }
        return;
    }
    if (w && w->ended && (e->code == KEY_ENTER || e->code == KEY_ESC || e->code == KEY_SPACE)) {
        window_drop(w);
    }
}

int main(int argc, char **argv)
{
    struct coninfo here;
    int first;
    if (help_wanted(argc, argv, "DESK")) {
        return 0;
    }
    dos_coninfo(&here);
    if (here.console >= FIRST_WINDOW) {
        puts("DESK is running already. Press F12 for its menu.");
        return 1;
    }
    /* The first window makes us the window manager of this screen. */
    first = dos_winopen(1, 1);
    if (first < 0) {
        puts(first == E_DENIED ? "DESK needs a screen of its own: not in the background, and only once."
             : first == E_MANYOPEN ? "All nine windows are in use by a desktop on another screen."
             : "There is not enough memory for a desktop.");
        return 1;
    }
    dos_winclose(first);
    dos_breakmode(0);
    con_open();
    scenery_start();
    reserve_keys();
    hint_paint();
    bar_paint(-1);
    damage(0, 0, COLS, ROWS);
    if (argc > 1) {
        char line[162];
        line[0] = 0;
        for (int i = 1; i < argc; i++) {
            strlcat(line, argv[i], sizeof(line));
            strlcat(line, i < argc - 1 ? " " : "", sizeof(line));
        }
        start_command(line);
    } else {
        start_terminal();
    }
    while (!leaving) {
        struct event e;
        next_event(&e);
        if (e.kind == E_KEY) {
            key(&e);
        } else {
            mouse(&e);
        }
    }
    return 0;                          /* the kernel closes the windows and clears the screen */
}
