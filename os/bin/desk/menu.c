/* menu.c - the two menus of the bar, and the lists of programs that open beside the first one. */
#include "desk.h"

struct item { const char *text; const char *keys; int command; };
struct menu { const struct item *items; int count; int width; };

static const struct item program_items[] = {
    { "&Terminal", "", M_TERMINAL },
    { "&Editor", "", M_EDITOR },
    { "&Files", "", M_FILES },
    { NULL },
    { "T&ools", "\u{25BA}", M_TOOLS },
    { "&Samples", "\u{25BA}", M_SAMPLES },
    { "&Run a command...", "", M_RUN },
    { NULL },
    { "&About DESK", "", M_ABOUT },
    { "&Leave DESK", "", M_LEAVE },
};
static const struct item window_items[] = {
    { "&Next", "Alt+F6", M_NEXT },
    { "&Move", "Alt+F7", M_MOVE },
    { "&Size", "Alt+F8", M_SIZE },
    { "&Hide", "Alt+F9", M_HIDE },
    { "&Large, and back", "Alt+F10", M_LARGE },
    { "&Whole screen, and back", "Alt+Enter", M_WHOLE },
    { "&Close", "Alt+F12", M_CLOSE },
    { NULL },
    { "&Arrange all", "", M_ARRANGE },
};

#define ITEMS(a) a, sizeof(a) / sizeof(struct item)
static const struct menu menus[] = {
    { ITEMS(program_items), 23 },
    { ITEMS(window_items), 38 },
};

#define LIST_WIDTH 16
#define LIST_ROWS  18

static int open_now;                   /* the menu */
static int item;                       /* the chosen line of it */
static int list;                       /* M_TOOLS or M_SAMPLES while that list is open, or 0 */
static int list_item;
static int list_top;

static int left_of(int menu)
{
    return bar_menu_col(menu) - 2;
}

static int enabled(int command)
{
    struct win *w = active();
    if (command == M_ARRANGE || command == M_NEXT) {
        for (int i = 0; i < MOST; i++) {
            if (windows[i].number) {
                return 1;
            }
        }
        return 0;
    }
    if (command == M_MOVE || command == M_SIZE) {
        return w && w->state == S_NORMAL;
    }
    return command < M_NEXT || command > M_CLOSE || w != NULL;
}

/* --- the menu itself --- */

static void paint_menu(void)
{
    const struct menu *m = &menus[open_now];
    int col = left_of(open_now);
    con_fill(col, 1, m->width, m->count + 2, ' ', A_BAR);
    con_box(col, 1, m->width, m->count + 2, BOX_SINGLE, A_BAR);
    for (int i = 0; i < m->count; i++) {
        const struct item *it = &m->items[i];
        int row = 2 + i;
        int on = i == item;
        int attr = on ? A_BAR_ON : A_BAR;
        int key = on ? A_BAR_ON_KEY : A_BAR_KEY;
        if (it->text == NULL) {
            con_put(col, row, '\u{251C}', A_BAR);
            con_fill(col + 1, row, m->width - 2, 1, '\u{2500}', A_BAR);
            con_put(col + m->width - 1, row, '\u{2524}', A_BAR);
            continue;
        }
        if (!enabled(it->command)) {
            attr = on ? ATTR(GREY, BLACK) : A_BAR_DIM;
            key = attr;
        }
        con_fill(col + 1, row, m->width - 2, 1, ' ', attr);
        put_label(col + 2, row, it->text, attr, key);
        con_text(col + m->width - 2 - strlen(it->keys), row, it->keys, attr);
    }
    popup_changed();
}

static int open_menu(int menu)
{
    open_now = menu;
    item = 0;
    if (popup_open(menus[menu].width, menus[menu].count + 2, left_of(menu), 1) == NULL) {
        return 0;
    }
    bar_paint(menu);
    paint_menu();
    return 1;
}

static int menu_line_at(struct event *e)
{
    const struct menu *m = &menus[open_now];
    int col = left_of(open_now);
    int line = e->row - 2;
    if (e->col <= col || e->col >= col + m->width - 1 || line < 0 || line >= m->count || m->items[line].text == NULL) {
        return -1;
    }
    return line;
}

static void step_item(int step)
{
    int count = menus[open_now].count;
    do {
        item = (item + step + count) % count;
    } while (menus[open_now].items[item].text == NULL);
}

/* --- the list of programs beside it --- */

static int list_rows(void)
{
    return program_count < LIST_ROWS ? program_count : LIST_ROWS;
}

static int list_col(void)
{
    return left_of(0) + menus[0].width;
}

static void paint_list(void)
{
    int col = list_col();
    int rows = list_rows();
    if (list_item < list_top) {
        list_top = list_item;
    }
    if (list_item >= list_top + rows) {
        list_top = list_item - rows + 1;
    }
    con_box(col, 2, LIST_WIDTH, rows + 2, BOX_SINGLE, A_BAR);
    for (int i = 0; i < rows; i++) {
        char text[20];
        int index = list_top + i;
        snprintf(text, sizeof(text), " %s", programs[index].name);
        con_field(col + 1, 3 + i, LIST_WIDTH - 2, text, index == list_item ? A_BAR_ON : A_BAR);
    }
    if (list_top > 0) {
        con_put(col + LIST_WIDTH - 3, 2, '\u{2191}', A_BAR);
    }
    if (list_top + rows < program_count) {
        con_put(col + LIST_WIDTH - 3, 3 + rows, '\u{2193}', A_BAR);
    }
    popup_changed();
}

static void close_list(void)
{
    if (list) {
        list = 0;
        popup_close();
    }
}

static void open_list(int command)
{
    close_list();
    list_programs(command == M_SAMPLES);
    if (program_count == 0 || popup_open(LIST_WIDTH, list_rows() + 2, list_col(), 2) == NULL) {
        return;
    }
    list = command;
    list_item = 0;
    list_top = 0;
    paint_list();
}

static int list_line_at(struct event *e)
{
    int col = list_col();
    if (!list || e->col <= col || e->col >= col + LIST_WIDTH - 1 || e->row < 3 || e->row >= 3 + list_rows()) {
        return -1;
    }
    return list_top + e->row - 3;
}

static void choose_in_list(int line)
{
    if (line < 0) {
        line = 0;
    }
    if (line >= program_count) {
        line = program_count - 1;
    }
    list_item = line;
    paint_list();
}

/* --- running --- */

/* Uses the chosen line. Returns its command, or M_NONE when the menu stays open. */
static int use_item(void)
{
    int command = menus[open_now].items[item].command;
    if (command == M_TOOLS || command == M_SAMPLES) {
        if (list != command) {
            open_list(command);
        }
        return M_NONE;
    }
    return enabled(command) ? command : M_NONE;
}

static void other_menu(int menu)
{
    close_list();
    popup_close();
    open_menu(menu);
}

/* The next program that begins with this letter. */
static void find_letter(int letter)
{
    for (int i = 1; i <= program_count; i++) {
        int line = (list_item + i) % program_count;
        if (programs[line].name[0] == letter) {
            choose_in_list(line);
            return;
        }
    }
}

static int list_key(struct event *e)
{
    switch (e->code) {
    case KEY_UP:    choose_in_list(list_item ? list_item - 1 : program_count - 1); break;
    case KEY_DOWN:  choose_in_list(list_item < program_count - 1 ? list_item + 1 : 0); break;
    case KEY_PGUP:  choose_in_list(list_item - LIST_ROWS + 1); break;
    case KEY_PGDN:  choose_in_list(list_item + LIST_ROWS - 1); break;
    case KEY_HOME:  choose_in_list(0); break;
    case KEY_END:   choose_in_list(program_count - 1); break;
    case KEY_LEFT:
    case KEY_ESC:   close_list(); break;
    case KEY_ENTER:
    case KEY_SPACE: return M_PROGRAM + list_item;
    default:        find_letter(toupper(e->ch));
    }
    return M_NONE;
}

/* Returns a command, M_NONE to go on, or -1 to close the menu. */
static int menu_key(struct event *e)
{
    if (e->code == KEY_F1 + 11) {
        return -1;
    }
    if (list) {
        return list_key(e);
    }
    switch (e->code) {
    case KEY_ESC:
        return -1;
    case KEY_UP:
        step_item(-1);
        break;
    case KEY_DOWN:
        step_item(1);
        break;
    case KEY_LEFT:
        other_menu(1 - open_now);
        return M_NONE;
    case KEY_RIGHT:
        if (open_now == 0 && menus[0].items[item].command >= M_TOOLS && menus[0].items[item].command <= M_SAMPLES) {
            return use_item();
        }
        other_menu(1 - open_now);
        return M_NONE;
    case KEY_ENTER:
    case KEY_SPACE:
        return use_item();
    default:
        for (int i = 0; i < menus[open_now].count; i++) {
            const struct item *it = &menus[open_now].items[i];
            if (it->text && label_key(it->text) == e->code) {
                item = i;
                paint_menu();
                return use_item();
            }
        }
        return M_NONE;
    }
    paint_menu();
    return M_NONE;
}

/* A click chooses; so does pressing on the bar, pulling down, and letting go on a line. */
static int menu_mouse(struct event *e)
{
    int line = list_line_at(e);
    if (e->kind == E_WHEEL) {
        if (list) {
            choose_in_list(list_item + (e->wheel > 0 ? 3 : -3));
        }
        return M_NONE;
    }
    if (line >= 0) {
        if (line != list_item) {
            choose_in_list(line);
        }
        return e->kind == E_UP ? M_PROGRAM + line : M_NONE;
    }
    line = menu_line_at(e);
    if (line >= 0) {
        if (line != item || list && menus[open_now].items[line].command != list) {
            close_list();
            item = line;
            paint_menu();
        }
        return e->kind == E_UP || menus[open_now].items[line].command == M_TOOLS
            || menus[open_now].items[line].command == M_SAMPLES ? use_item() : M_NONE;
    }
    if (e->row == 0) {
        int menu = bar_menu_at(e->col);
        if (menu == open_now && e->kind != E_DOWN && e->kind != E_DOUBLE || menu < 0 && e->kind == E_UP) {
            return M_NONE;
        }
        if (menu >= 0 && menu != open_now) {
            other_menu(menu);
            return M_NONE;
        }
        return -1;
    }
    return e->kind == E_DOWN || e->kind == E_DOUBLE ? -1 : M_NONE;
}

int menu_run(int menu)
{
    int result = M_NONE;
    list = 0;
    if (!open_menu(menu)) {
        return M_NONE;
    }
    give_focus();                      /* popups are open, so all input comes to us */
    while (result == M_NONE && !leaving) {
        struct event e;
        next_event(&e);
        result = e.kind == E_KEY ? menu_key(&e) : menu_mouse(&e);
    }
    close_list();
    popup_close();
    bar_paint(-1);
    give_focus();
    return result < 0 ? M_NONE : result;
}
