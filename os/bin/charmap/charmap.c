/* charmap.c - all letters and signs that the screen can draw, to look up and to copy. The letters of WIN are drawn for small
   windows and are fewer than those of a text screen, so there are two lists of groups. */
#include <stdio.h>
#include <string.h>
#include <dos.h>
#include <gui.h>

#define NAME     "Characters"
#define COLS     72
#define ROWS     21
#define ACROSS   16
#define DOWN     8
#define CELL_W   18
#define CELL_H   28

enum { GROUPS = 1, GRID, SAY, NAME_OF_FIELD, FIELD, ADD, COPY, CLEAR };
enum { M_ADD = 1, M_COPY, M_CLEAR, M_LEAVE = 5, M_HELP = 7 };

static const char menu[] =
    "&Characters\n &Add this one\tCtrl+A\n &Copy the text\tCtrl+T\n C&lear the text\n -\n L&eave\n&Help\n &Help\tF1\n";

/* Pairs: from, to. A 0 ends the list. */
static const char ascii[] = { 0x21, 0x7E, 0 };
static const char win_latin[] = { 0xA7, 0xA7, 0xA9, 0xA9, 0xAB, 0xAB, 0xB0, 0xB1, 0xB7, 0xB7, 0xBB, 0xBB, 0xC4, 0xC4, 0xC9, 0xC9,
    0xD6, 0xD7, 0xDC, 0xDC, 0xDF, 0xE2, 0xE4, 0xE4, 0xE8, 0xEF, 0xF1, 0xF4, 0xF6, 0xF7, 0xF9, 0xFC, 0 };
static const char win_signs[] = { 0x2013, 0x2014, 0x2018, 0x2019, 0x201C, 0x201D, 0x2022, 0x2022, 0x2026, 0x2026, 0x20AC, 0x20AC,
    0x2190, 0x2193, 0x2195, 0x2195, 0x2212, 0x2212, 0x221A, 0x221A, 0x131, 0x131, 0 };
static const char win_boxes[] = { 0x2500, 0x2503, 0x250C, 0x250C, 0x250F, 0x2510, 0x2513, 0x2514, 0x2517, 0x2518, 0x251B, 0x251C,
    0x2523, 0x2524, 0x252B, 0x252C, 0x2533, 0x2534, 0x253B, 0x253C, 0x254B, 0x254B, 0x2550, 0x2551, 0x2554, 0x2554, 0x2557, 0x2557,
    0x255A, 0x255A, 0x255D, 0x255D, 0x2560, 0x2560, 0x2563, 0x2563, 0x2566, 0x2566, 0x2569, 0x2569, 0x256C, 0x2570, 0 };
static const char win_blocks[] = { 0x2580, 0x2593, 0x25A0, 0x25A0, 0x25B2, 0x25B2, 0x25BA, 0x25BA, 0x25BC, 0x25BC, 0x25C4, 0x25C4, 0 };
static const char latin[] = { 0xA1, 0xFF, 0 };
static const char more_latin[] = { 0x100, 0x131, 0x134, 0x13E, 0x141, 0x148, 0x14A, 0x165, 0x168, 0x17F, 0x218, 0x21B, 0 };
static const char greek[] = { 0x386, 0x386, 0x388, 0x38A, 0x38C, 0x38C, 0x38E, 0x3A1, 0x3A3, 0x3CE, 0 };
static const char cyrillic[] = { 0x401, 0x401, 0x403, 0x408, 0x40C, 0x40C, 0x40E, 0x451, 0x453, 0x458, 0x45C, 0x45C, 0x45E, 0x45E,
    0x490, 0x491, 0 };
static const char signs[] = { 0x2013, 0x2014, 0x2018, 0x201A, 0x201C, 0x201E, 0x2022, 0x2022, 0x2026, 0x2026, 0x2030, 0x2030,
    0x2039, 0x203A, 0x20AC, 0x20AC, 0x2122, 0x2122, 0x263A, 0x263C, 0x2660, 0x2660, 0x2663, 0x2663, 0x2665, 0x2666, 0x266A, 0x266B, 0 };
static const char arrows[] = { 0x2190, 0x2195, 0x21B5, 0x21B5, 0x21D0, 0x21D0, 0x21D2, 0x21D2, 0x21D4, 0x21D4, 0x2200, 0x2200,
    0x2202, 0x2203, 0x2205, 0x2206, 0x2208, 0x2209, 0x220F, 0x220F, 0x2211, 0x2212, 0x2218, 0x221A, 0x221D, 0x221E, 0x2227, 0x222B,
    0x2248, 0x2248, 0x2260, 0x2261, 0x2264, 0x2265, 0x2282, 0x2283, 0x2295, 0x2297, 0x2299, 0x2299, 0 };
static const char boxes[] = { 0x2500, 0x257F, 0 };
static const char blocks[] = { 0x2580, 0x25A1, 0x25AA, 0x25AA, 0x25B2, 0x25B3, 0x25B6, 0x25B7, 0x25BA, 0x25BA, 0x25BC, 0x25BD,
    0x25C0, 0x25C1, 0x25C4, 0x25C4, 0x25C6, 0x25C7, 0x25CB, 0x25CB, 0x25CF, 0x25CF, 0x25E6, 0x25E6, 0 };

struct group { const char *name; const char *pairs; };

static const struct group in_win[] = {
    { "Keyboard", ascii }, { "Latin", win_latin }, { "Signs", win_signs }, { "Lines", win_boxes }, { "Blocks", win_blocks }
};
static const struct group in_text[] = {
    { "Keyboard", ascii }, { "Latin", latin }, { "More Latin", more_latin }, { "Greek", greek }, { "Cyrillic", cyrillic },
    { "Signs", signs }, { "Arrows, maths", arrows }, { "Lines", boxes }, { "Blocks", blocks }
};

static const struct group *groups;
static int group_count;
static char shown[ACROSS * DOWN];
static int count;
static int chosen;
static char text[GUI_MOST_TEXT + 1];   /* what was collected */
static int window;

static void draw_cell(int number)
{
    char letter[2] = { 0, 0 };
    int x = number % ACROSS * CELL_W;
    int y = number / ACROSS * CELL_H;
    int on = number == chosen;
    letter[0] = shown[number];
    gui_fill(window, GRID, x, y, CELL_W, CELL_H, on ? DARKBLUE : WHITE);
    gui_draw(window, GRID, x + 6, y + 9, letter, on ? WHITE : BLACK);
}

static void show_chosen(void)
{
    char say[90];
    int c = shown[chosen];
    sprintf(say, "Number %d, hexadecimal %X, in a C text: ", c, c);
    if (c < 128) {
        sprintf(say + strlen(say), c == '\\' || c == '"' ? "\\%c" : "%c", c);
    } else {
        sprintf(say + strlen(say), "\\u%04X", c);
    }
    gui_text(window, SAY, say);
}

static void choose(int number)
{
    int before = chosen;
    if (number < 0 || number >= count || number == chosen) {
        return;
    }
    chosen = number;
    draw_cell(before);
    draw_cell(chosen);
    show_chosen();
}

static void show_group(int number)
{
    count = 0;
    chosen = 0;
    for (const char *p = groups[number].pairs; *p; p += 2) {
        for (int c = p[0]; c <= p[1] && count < ACROSS * DOWN; c++) {
            shown[count++] = c;
        }
    }
    gui_clear(window, GRID, WHITE);
    for (int i = 0; i < count; i++) {
        draw_cell(i);
    }
    show_chosen();
}

static void set_text(void)
{
    gui_text(window, FIELD, text);
    gui_enable(window, COPY, text[0] != 0);
    gui_enable(window, CLEAR, text[0] != 0);
}

static void add(void)
{
    int length = strlen(text);
    if (length < GUI_MOST_TEXT) {
        text[length] = shown[chosen];
        text[length + 1] = 0;
        set_text();
    }
}

static void copy(void)
{
    if (text[0] && gui_copy(text) >= 0) {
        gui_text(window, SAY, "The text is in the clipboard. Ctrl+V puts it into a field or a text.");
    }
}

static void clear(void)
{
    text[0] = 0;
    set_text();
}

static void build(int where)
{
    char names[160] = "";
    groups = where == GUI_WIN ? in_win : in_text;
    group_count = where == GUI_WIN ? sizeof(in_win) / sizeof(in_win[0]) : sizeof(in_text) / sizeof(in_text[0]);
    for (int i = 0; i < group_count; i++) {
        strcat(names, groups[i].name);
        strcat(names, "\n");
    }
    window = gui_window(NAME, COLS, ROWS);
    gui_menu(window, menu);
    gui_control(window, GROUPS, GUI_LIST, 2, 0, 18, 16, names);
    gui_control(window, GRID, GUI_CANVAS, 22, 0, ACROSS * CELL_W / GUI_CELL_WIDTH, DOWN * CELL_H / GUI_CELL_HEIGHT, "");
    gui_control(window, SAY, GUI_LABEL, 2, 17, COLS - 3, 1, "");
    gui_control(window, NAME_OF_FIELD, GUI_LABEL, 2, 19, 5, 1, "&Text");
    gui_control(window, FIELD, GUI_FIELD, 8, 19, 28, 1, "");
    gui_control(window, ADD, GUI_BUTTON, 38, 19, 10, 1, "&Add");
    gui_control(window, COPY, GUI_BUTTON, 49, 19, 10, 1, "C&opy");
    gui_control(window, CLEAR, GUI_BUTTON, 60, 19, 10, 1, "C&lear");
    gui_value(window, GROUPS, 0);
    set_text();
    show_group(0);
}

static void take_key(int key)
{
    switch (KEY_CODE(key)) {
    case KEY_LEFT:  choose(chosen - 1); break;
    case KEY_RIGHT: choose(chosen + 1); break;
    case KEY_UP:    choose(chosen - ACROSS); break;
    case KEY_DOWN:  choose(chosen + ACROSS); break;
    case KEY_ENTER:
    case KEY_SPACE: add(); break;
    }
}

static void take_mouse(struct gui_event *e)
{
    static int was_down;
    int down = e->text[0] != 0;
    int number = e->b / CELL_H * ACROSS + e->a / CELL_W;
    if (down && !was_down && e->a >= 0 && e->b >= 0 && e->a < ACROSS * CELL_W && number < count) {
        if (number == chosen) {
            add();                     /* the second click takes it */
        } else {
            choose(number);
        }
    }
    was_down = down;
}

static void take_command(int what)
{
    switch (what) {
    case ADD:   add(); break;
    case COPY:  copy(); break;
    case CLEAR: clear(); break;
    }
}

int main(int argc, char **argv)
{
    struct gui_event e;
    int where;
    if (help_wanted(argc, argv, "CHARMAP")) {
        return 0;
    }
    where = gui_start();
    if (where < 0) {
        return 1;
    }
    build(where);
    while (gui_wait(&e, -1) > 0 && e.kind != GUI_CLOSE && !(e.kind == GUI_MENU && e.a == M_LEAVE)) {
        switch (e.kind) {
        case GUI_CLICK: take_command(e.id); break;
        case GUI_CHANGE:
            if (e.id == GROUPS && e.a >= 0 && e.a < group_count) {
                show_group(e.a);
            } else if (e.id == FIELD) {
                strlcpy(text, e.text, sizeof(text));
                gui_enable(window, COPY, text[0] != 0);
                gui_enable(window, CLEAR, text[0] != 0);
            }
            break;
        case GUI_KEY:
            if (e.id == GRID) {
                take_key(e.a);
            }
            break;
        case GUI_MOUSE: take_mouse(&e); break;
        case GUI_MENU:
            if (e.a == M_HELP) {
                gui_help("CHARMAP");
            } else {
                take_command(e.a == M_ADD ? ADD : e.a == M_COPY ? COPY : CLEAR);
            }
            break;
        }
    }
    gui_end();
    return 0;
}
