/* FILES - a file manager.

       FILES            shows the current directory
       FILES folder     shows this one

   It works on a whole screen as well as in a window of DESK, and follows when the window changes its size. */
#include "files.h"

int ending;

static struct mouse pointer;
static int click_time;

void paint_all(void)
{
    list_paint();
    hint_paint(con.cols >= 74 ? " &F2 Name &F3 View &F4 Edit &F5 Copy &F6 Move &F7 New &F8 Delete &F9 Drive &Esc End"
               : con.cols >= 32 ? " &F1 Keys  &Enter Open  &Esc End" : "&F1 Keys &Esc End");
}

/* --- events --- */

/* conio.h reads the size once. In a window it may be another one now. */
static int size_changed(void)
{
    struct coninfo now;
    dos_coninfo(&now);
    if (now.cols == con.cols && now.rows == con.rows) {
        return 0;
    }
    con.cols = now.cols;
    con.rows = now.rows;
    return 1;
}

static int mouse_event(struct event *e)
{
    struct mouse now;
    int down;
    int before = __trit(pointer.buttons, 0) == 1;
    dos_mouse(&now);
    down = __trit(now.buttons, 0) == 1;
    e->col = now.col;
    e->row = now.row;
    if (now.wheel) {
        e->kind = E_WHEEL;
        e->wheel = now.wheel;
    } else if (down && !before) {
        int time = dos_millis();
        int twice = time - click_time < 450 && now.col == pointer.col && now.row == pointer.row;
        e->kind = twice ? E_DOUBLE : E_CLICK;
        click_time = twice ? 0 : time;
    }
    pointer = now;
    return e->kind != 0;
}

void next_event(struct event *e)
{
    memset(e, 0, sizeof(struct event));
    for (;;) {
        int key = dos_readkey(KEY_OR_MOUSE);
        if (key < 0) {
            ending = 1;                /* there is no keyboard: end instead of asking for ever */
            e->kind = E_KEY;
            e->code = KEY_ESC;
            return;
        }
        if (key) {
            int mods = KEY_MODS(key);
            e->kind = E_KEY;
            e->code = KEY_CODE(key);
            e->ch = KEY_CHAR(key);
            e->shift = __trit(mods, 0) == 1;
            e->ctrl = __trit(mods, 1) == 1;
            e->alt = __trit(mods, 2) == 1;
            return;
        }
        if (size_changed()) {
            e->kind = E_RESIZE;
            return;
        }
        if (mouse_event(e)) {
            return;
        }
    }
}

/* --- commands --- */

static void other_drive(void)
{
    int choice = ask("Drive", "Which drive?", "&C|&H", toupper(here[0]) == 'C' ? 1 : 0);
    char path[PATH_MAX];
    int result;
    if (choice < 0) {
        return;
    }
    strcpy(path, choice ? "H:\\" : "C:\\");
    result = dos_chdir(path);
    if (result < 0) {
        problem(path, result);
        return;
    }
    strcpy(here, path);
    chosen = 0;
    result = list_read(NULL);
    paint_all();
    if (result < 0) {
        problem(here, result);
    }
}

static void go_up(void)
{
    if (item_count && strcmp(items[0].name, "..") == 0) {
        chosen = 0;
        open_item();
    }
}

static void view_item(void)
{
    char path[PATH_MAX];
    if (item_count && !items[chosen].folder) {
        item_path(path, &items[chosen]);
        view_file(path);
    }
}

static void show_keys(void)
{
    ask("Keys",
        "Enter      open: folder, program or text\n"
        "Backspace  one folder up\n"
        "A letter   next name that begins with it\n"
        "F2         give a new name\n"
        "F3  F4     view, edit\n"
        "F5  F6     copy, move\n"
        "F7  F8     new folder, delete\n"
        "F9         drive C or H\n"
        "Ctrl+R     read the folder again\n"
        "Esc        end", "&OK", 0);
}

static void find_letter(int letter)
{
    for (int i = 1; i <= item_count; i++) {
        int index = (chosen + i) % item_count;
        if (toupper(items[index].name[0]) == letter) {
            list_choose(index);
            return;
        }
    }
}

static void key(struct event *e)
{
    switch (e->code) {
    case KEY_UP:        list_choose(chosen - 1); break;
    case KEY_DOWN:      list_choose(chosen + 1); break;
    case KEY_PGUP:      list_choose(chosen - list_rows() + 1); break;
    case KEY_PGDN:      list_choose(chosen + list_rows() - 1); break;
    case KEY_HOME:      list_choose(0); break;
    case KEY_END:       list_choose(item_count - 1); break;
    case KEY_ENTER:     open_item(); break;
    case KEY_BACKSPACE: go_up(); break;
    case KEY_DEL:       delete_item(); break;
    case KEY_ESC:       ending = 1; break;
    case KEY_F1:        show_keys(); break;
    case KEY_F1 + 1:    rename_item(); break;
    case KEY_F1 + 2:    view_item(); break;
    case KEY_F1 + 3:    edit_item(); break;
    case KEY_F1 + 4:    copy_or_move(0); break;
    case KEY_F1 + 5:    copy_or_move(1); break;
    case KEY_F1 + 6:    new_folder(); break;
    case KEY_F1 + 7:    delete_item(); break;
    case KEY_F1 + 8:    other_drive(); break;
    default:
        if (e->ctrl && e->code == 'R') {
            list_read(item_count ? items[chosen].name : NULL);
            paint_all();
        } else if (item_count && isprint(e->ch) && e->ch != ' ' && !e->ctrl) {
            find_letter(toupper(e->ch));
        }
    }
}

/* The keys in the last row are buttons as well: a click on "F5 Copy" does what F5 does. */
static void click_hint(struct event *e)
{
    int col = e->col;
    int *cell = con_cell(0, con.rows - 1);
    /* The name of a key has a colour of its own. Go back to it, and to its first letter. */
    while (col >= 0 && cell[col] != (char)cell[col] + 19683 * A_HINT_KEY) {
        col--;
    }
    while (col > 0 && cell[col - 1] == (char)cell[col - 1] + 19683 * A_HINT_KEY) {
        col--;
    }
    if (col < 0) {
        return;
    }
    if ((char)cell[col] == 'F') {
        e->code = KEY_F1 + (char)cell[col + 1] - '1';
    } else {
        e->code = (char)cell[col + 1] == 'n' ? KEY_ENTER : KEY_ESC;
    }
    key(e);
}

static void mouse(struct event *e)
{
    int index = list_at(e->row);
    if (e->kind == E_WHEEL) {
        list_scroll(e->wheel > 0 ? 3 : -3);
    } else if (e->row == con.rows - 1 && e->kind == E_CLICK) {
        click_hint(e);
    } else if (index >= 0) {
        list_choose(index);
        if (e->kind == E_DOUBLE) {
            open_item();
        }
    }
}

int main(int argc, char **argv)
{
    int result;
    asm(".equ __stack, 19683");        /* folders inside folders are copied by a function that calls itself */
    if (help_wanted(argc, argv, "FILES")) {
        return 0;
    }
    if (argc > 1 && (result = dos_chdir(argv[1])) < 0) {
        printf("%s: %s\n", argv[1], strerror(result));
        return 1;
    }
    dos_getcwd(here);
    con_open();
    dos_cursor(CURSOR_HIDDEN);
    dos_mouse(&pointer);
    result = list_read(NULL);
    paint_all();
    if (result < 0) {
        problem(here, result);
    }
    while (!ending) {
        struct event e;
        next_event(&e);
        forget_children();
        if (e.kind == E_KEY) {
            key(&e);
        } else if (e.kind == E_RESIZE) {
            paint_all();
        } else {
            mouse(&e);
        }
    }
    con_close();
    return 0;
}
