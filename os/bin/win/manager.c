/* manager.c - the program manager: icons in four groups. Closing it ends WIN. */
#include "win.h"

#define TAB_HEIGHT  20
#define STATUS      18                 /* height of the line below the icons */
#define CELL_W      81                 /* room for an icon and its name */
#define CELL_H      56
#define MOST_ITEMS  81

struct program { char name[18]; char icon; char action; const char *help; const char *file; };

enum { A_FILES, A_NOTES, A_CALC, A_PAINT, A_CLOCK, A_TERMINAL, A_SYSTEM, A_COLOURS, A_DIAG, A_PROGRAM };

static const struct program own[] = {
    { "Files", I_FILES, A_FILES, "Folders and files: copy, rename, delete, open" },
    { "Notes", I_NOTES, A_NOTES, "Write and change texts" },
    { "Calculator", I_CALC, A_CALC, "Decimal and balanced ternary" },
    { "Paint", I_PAINT, A_PAINT, "Pictures in 21 colours" },
    { "Clock", I_CLOCK, A_CLOCK, "The time" },
    { "Terminal", I_TERMINAL, A_TERMINAL, "The shell, for all commands of TernDOS" },
    { "System", I_SYSTEM, A_SYSTEM, "Memory, running programs, version" },
    { "Colours", I_COLOURS, A_COLOURS, "The looks of the desktop" },
    { "Diagnostics", I_DIAG, A_DIAG, "Tests every part of the machine, round after round" },
};
#define OWN (sizeof(own) / sizeof(struct program))

/* Programs with windows (gui.h) that we know. Others in C:\BIN are shown as well, with the name of their file. */
static const struct program guests[] = {
    { "Calendar", I_CALENDAR, A_PROGRAM, "Notes for every day", "CALENDAR" },
    { "Cards", I_CARDS, A_PROGRAM, "Records with fields: search, sort", "CARDS" },
    { "Characters", I_CHARMAP, A_PROGRAM, "All letters and signs, to copy", "CHARMAP" },
    { "Chart", I_CHART, A_PROGRAM, "Draws a table as lines, bars or a pie", "CHART" },
    { "Logic", I_LOGIC, A_PROGRAM, "A laboratory for ternary gates", "LOGIC" },
    { "Music", I_MUSIC, A_PROGRAM, "Three voices, written on a grid", "MUSIC" },
    { "Tasks", I_TASKS, A_PROGRAM, "To do, unsure, done", "TASKS" },
    { "View", I_VIEW, A_PROGRAM, "Shows and changes pictures", "VIEW" },
    { "Web", I_WEB, A_PROGRAM, "Pages of the web, or of the disk", "WEB" },
};
#define GUESTS (sizeof(guests) / sizeof(struct program))

enum { G_DESKTOP, G_EXTRAS, G_TOOLS, G_SAMPLES, GROUPS };
static const char *groups[] = { "Desktop", "Extras", "Tools", "Samples" };
static const char *folders[] = { NULL, "C:\\BIN\\", "C:\\BIN\\", "C:\\SAMPLES\\" };

static struct window *window;
static struct program items[MOST_ITEMS];
static int count;
static int group;
static int chosen;
static int top;                        /* first visible row of icons */

static int compare(const void *a, const void *b)
{
    return stricmp(((struct program *)a)->name, ((struct program *)b)->name);
}

static const struct program *known_guest(const char *name)
{
    for (int i = 0; i < GUESTS; i++) {
        if (stricmp(guests[i].file, name) == 0) {
            return &guests[i];
        }
    }
    return NULL;
}

/* The icon for the windows of a program */
int program_icon(const char *name)
{
    const struct program *known = known_guest(name);
    return known ? known->icon : I_PROGRAM;
}

static void read_group(void)
{
    struct find f;
    char pattern[30];
    count = 0;
    chosen = 0;
    top = 0;
    if (group == G_DESKTOP) {
        memcpy(items, own, sizeof(own));
        count = OWN;
        return;
    }
    snprintf(pattern, sizeof(pattern), "%s*.EXE", folders[group]);
    for (int ok = find_first(&f, pattern); ok > 0 && count < MOST_ITEMS; ok = find_next(&f)) {
        struct program *it = &items[count];
        strlcpy(it->name, f.name, sizeof(it->name));
        *path_extension(it->name) = 0;
        it->icon = group == G_SAMPLES ? I_SAMPLE : I_PROGRAM;
        it->action = A_PROGRAM;
        it->help = NULL;
        it->file = NULL;
        if (strcmp(it->name, "DESK") == 0 || strcmp(it->name, "WIN") == 0) {
            continue;                  /* one desktop at a time */
        }
        if (group != G_SAMPLES && guest_program(f.path) != (group == G_EXTRAS)) {
            continue;
        }
        if (group == G_EXTRAS && known_guest(it->name)) {
            *it = *known_guest(it->name);
        }
        count++;
    }
    if (count) {
        qsort(items, count, sizeof(struct program), compare);
    }
}

static int across(void)
{
    int n = (window->width - SCROLL_WIDTH - 3) / CELL_W;
    return n > 0 ? n : 1;
}

static int area_height(void)
{
    return window->height - TAB_HEIGHT - STATUS;
}

static int rows_visible(void)
{
    int n = (area_height() - 3) / CELL_H;
    return n > 0 ? n : 1;
}

static void bar(struct scroll *s)
{
    int rows = (count + across() - 1) / across();
    s->x = window->width - SCROLL_WIDTH;
    s->y = TAB_HEIGHT;
    s->length = area_height();
    s->down = 1;
    s->place = top;
    s->page = rows_visible();
    s->last = rows > s->page ? rows - s->page : 0;
}

static void place_of(int number, int *x, int *y)
{
    *x = 3 + number % across() * CELL_W;
    *y = TAB_HEIGHT + 6 + (number / across() - top) * CELL_H;
}

static void item_changed(int number)
{
    int x;
    int y;
    place_of(number, &x, &y);
    if (y >= TAB_HEIGHT) {
        window_part(window, x, y, CELL_W, CELL_H);
    }
}

static void status_changed(void)
{
    window_part(window, 0, window->height - STATUS, window->width, STATUS);
}

static void scroll_to(int row)
{
    struct scroll s;
    bar(&s);
    row = row > s.last ? s.last : row < 0 ? 0 : row;
    if (row != top) {
        top = row;
        window_part(window, 0, TAB_HEIGHT, window->width, area_height());
    }
}

static void choose(int number)
{
    int row;
    number = number < 0 ? 0 : number >= count ? count - 1 : number;
    if (number < 0) {
        return;
    }
    if (number != chosen) {
        item_changed(chosen);
        chosen = number;
        item_changed(chosen);
        status_changed();
    }
    row = number / across();
    scroll_to(row < top ? row : row >= top + rows_visible() ? row - rows_visible() + 1 : top);
}

static void choose_group(int number)
{
    if (number != group) {
        group = number;
        read_group();
        window_changed(window);
    }
}

static void start(void)
{
    char path[PATH_MAX];
    if (chosen >= count) {
        return;
    }
    switch (items[chosen].action) {
    case A_FILES:    files_open(NULL); break;
    case A_NOTES:    notes_open(NULL); break;
    case A_CALC:     calc_open(); break;
    case A_PAINT:    paint_open(NULL); break;
    case A_CLOCK:    clock_open(); break;
    case A_TERMINAL: terminal_shell(); break;
    case A_SYSTEM:   system_open(); break;
    case A_COLOURS:  settings_open(); break;
    case A_DIAG:     diag_open(); break;
    case A_PROGRAM:
        snprintf(path, sizeof(path), "%s%s.EXE", folders[group], items[chosen].file ? items[chosen].file : items[chosen].name);
        terminal_program(path);
        break;
    }
}

/* --- drawing ------------------------------------------------------------------------------------------------------------ */

static void paint_tabs(void)
{
    int x = 6;
    int width = window->width;
    if (!is_visible(0, 0, width, TAB_HEIGHT)) {
        return;
    }
    d_fill(0, 0, width, TAB_HEIGHT, C_FACE);
    d_fill(0, TAB_HEIGHT - 1, width, 1, C_INK);
    for (int i = 0; i < GROUPS; i++) {
        int wide = bold_width(groups[i]) + 24;
        int on = i == group;
        int y = on ? 2 : 4;
        d_fill(x + 1, y, wide - 2, 1, C_INK);
        d_fill(x, y + 1, 1, TAB_HEIGHT - 1 - y, C_INK);
        d_fill(x + wide - 1, y + 1, 1, TAB_HEIGHT - 1 - y, C_INK);
        d_fill(x + 1, y + 1, wide - 2, TAB_HEIGHT - 2 - y + on, on ? C_LIGHT : C_SOFT);
        if (on) {
            d_bold(x + 12, y + 3, groups[i], C_INK);
        } else {
            d_text(x + 12, y + 2, groups[i], C_INK);
        }
        x += wide + 3;
    }
}

static void paint_item(int number)
{
    struct program *it = &items[number];
    int x;
    int y;
    int width = text_width(it->name);
    place_of(number, &x, &y);
    if (!is_visible(x, y, CELL_W, CELL_H)) {
        return;
    }
    d_picture(x + 24, y, &win_icons[it->icon]);
    if (number == chosen) {
        d_fill(x + (CELL_W - width) / 2 - 3, y + 35, width + 5, LINE + 3, C_TITLE);
    }
    d_text(x + (CELL_W - width) / 2, y + 36, it->name, number == chosen ? C_LIGHT : C_INK);
}

static void paint_all(void)
{
    struct scroll s;
    int width = window->width;
    int y = window->height - STATUS;
    paint_tabs();
    d_limit(0, TAB_HEIGHT, width - SCROLL_WIDTH, area_height());
    d_fill(0, TAB_HEIGHT, width, area_height(), C_LIGHT);
    for (int i = top * across(); i < count; i++) {
        paint_item(i);
    }
    d_free();
    bar(&s);
    scroll_paint(&s);
    if (is_visible(0, y, width, STATUS)) {
        char text[60];
        d_fill(0, y, width, STATUS, C_FACE);
        d_fill(0, y, width, 1, C_INK);
        if (count) {
            if (items[chosen].help) {
                strlcpy(text, items[chosen].help, sizeof(text));
            } else {
                snprintf(text, sizeof(text), "%s%s.EXE", folders[group], items[chosen].name);
            }
            d_text_in(6, y + 4, width - 12, text, C_INK);
        }
    }
}

/* --- the window ------------------------------------------------------------------------------------------------------------- */

enum { M_OPEN = 1, M_RUN, M_LEAVE, M_BESIDE, M_BEHIND, M_COLOURS, M_ABOUT, M_KEYS };

static const struct entry program_entries[] = {
    { "&Open", "Enter", 0, M_OPEN },
    { "&Run a command\u{2026}", "Ctrl+R", KEYS('R', MOD_CTRL), M_RUN },
    { "-", NULL, 0, 0 },
    { "&Leave WIN", "Alt+F12", 0, M_LEAVE },
    { NULL, NULL, 0, 0 }
};
static const struct entry window_entries[] = {
    { "&Side by side", NULL, 0, M_BESIDE },
    { "One &behind the other", NULL, 0, M_BEHIND },
    { "-", NULL, 0, 0 },
    { "&Colours\u{2026}", NULL, 0, M_COLOURS },
    { NULL, NULL, 0, 0 }
};
static const struct entry help_entries[] = {
    { "&Keys", "F1", KEYS(KEY_F1, 0), M_KEYS },
    { "&About WIN", NULL, 0, M_ABOUT },
    { NULL, NULL, 0, 0 }
};
static const struct menu menus[] = {
    { "&Program", program_entries }, { "&Windows", window_entries }, { "&Help", help_entries }, { NULL, NULL }
};

static void show_keys(void)
{
    message(I_NOTICE, "Keys in WIN",
            "F12: this window.  Alt+F6: the next window.\n"
            "Alt+F7 moves, Alt+F8 sizes, with the arrow keys.\n"
            "Alt+F9: make an icon.  Alt+F10: large, and back.\n"
            "Alt+F12: close.  Alt+F5: the menu of the window.\n"
            "F10 or Alt with a letter: the menus.\n"
            "Tab: the next button, field or group.\n"
            "Ctrl+C, X, V: copy, cut, paste.", "&OK");
}

static int key(int k)
{
    int n = across();
    switch (KEY_CODE(k)) {
    case KEY_LEFT:  choose(chosen - 1); return 1;
    case KEY_RIGHT: choose(chosen + 1); return 1;
    case KEY_UP:    choose(chosen >= n ? chosen - n : chosen); return 1;
    case KEY_DOWN:  choose(chosen + n < count ? chosen + n : chosen); return 1;
    case KEY_PGUP:  choose(chosen - n * rows_visible()); return 1;
    case KEY_PGDN:  choose(chosen + n * rows_visible()); return 1;
    case KEY_HOME:  choose(0); return 1;
    case KEY_END:   choose(count - 1); return 1;
    case KEY_TAB:   choose_group((group + (HAS_SHIFT(k) ? GROUPS - 1 : 1)) % GROUPS); return 1;
    case KEY_ENTER: start(); return 1;
    }
    for (int i = 1; KEY_CHAR(k) > ' ' && !HAS_ALT(k) && !HAS_CTRL(k) && i <= count; i++) {
        int at = (chosen + i) % count;
        if (toupper(items[at].name[0]) == toupper(KEY_CHAR(k))) {
            choose(at);
            return 1;
        }
    }
    return 0;
}

static void mouse(int what, int x, int y)
{
    struct scroll s;
    int place;
    bar(&s);
    place = scroll_mouse(&s, what, x, y, 1);
    if (place >= 0) {
        scroll_to(place);
        return;
    }
    if (what != W_DOWN && what != W_DOUBLE) {
        return;
    }
    if (y < TAB_HEIGHT) {
        int at = 6;
        for (int i = 0; i < GROUPS; i++) {
            int wide = bold_width(groups[i]) + 24;
            if (x >= at && x < at + wide) {
                choose_group(i);
                return;
            }
            at += wide + 3;
        }
        return;
    }
    if (y < window->height - STATUS && x < 3 + across() * CELL_W) {
        int at = (top + (y - TAB_HEIGHT - 6) / CELL_H) * across() + (x - 3) / CELL_W;
        if (at >= 0 && at < count) {
            int same = at == chosen;
            choose(at);
            if (what == W_DOUBLE && same) {
                start();
            }
        }
    }
}

static int manager_run(struct window *w, int what, int a, int b)
{
    char line[PATH_MAX];
    switch (what) {
    case W_PAINT:
        paint_all();
        break;
    case W_SIZE:
        top = 0;
        choose(chosen);
        break;
    case W_KEY:
        return key(a);
    case W_DOWN:
    case W_DOUBLE:
    case W_DRAG:
    case W_UP:
        mouse(what, a, b);
        break;
    case W_WHEEL:
        scroll_to(top + a);
        break;
    case W_COMMAND:
        switch (a) {
        case M_OPEN:    start(); break;
        case M_RUN:
            line[0] = 0;
            if (ask_text("Run a command", "A command as at the prompt, for example DIR C:\\BIN:", line, sizeof(line))) {
                terminal_command(line);
            }
            break;
        case M_LEAVE:   leave(); break;
        case M_BESIDE:  windows_arrange(1); break;
        case M_BEHIND:  windows_arrange(0); break;
        case M_COLOURS: settings_open(); break;
        case M_KEYS:    show_keys(); break;
        case M_ABOUT:   about(); break;
        }
        break;
    case W_CLOSE:
        leave();
        return !leaving;
    }
    return 0;
}

void manager_open(void)
{
    if (window == NULL) {
        read_group();
        window = window_open("Programs", I_PROGRAMS, F_SIZE, 366, 216, manager_run, NULL);
        window->paper = GR_NONE;
        window->least_width = 200;
        window->least_height = TAB_HEIGHT + STATUS + CELL_H + 6;
        window_menus(window, menus);
    } else {
        window_raise(window);
    }
}
