/* bar.c - the first row: menus, windows and the clock; the last row: which keys do what. Both are part of the
   scenery, so a window may cover the last one. */
#include "desk.h"

#define FIRST_BUTTON 22
#define CLOCK_COL    73

char hint[COLS + 1];

static const char *menu_names[] = { "&Programs", "&Window" };
static const int menu_cols[] = { 2, 13 };
static int button_width;
static int shown_minute = -1;

static void cells(int row, int col, int end, const char *text, int attr)
{
    int *cell = scenery + row * COLS + col;
    while (col++ < end) {
        *cell++ = (*text ? *text++ : ' ') + 19683 * attr;
    }
}

int bar_menu_col(int menu)
{
    return menu_cols[menu];
}

int bar_menu_at(int col)
{
    for (int i = 0; i < 2; i++) {
        if (col >= menu_cols[i] - 1 && col <= menu_cols[i] + label_width(menu_names[i])) {
            return i;
        }
    }
    return -1;
}

static int is_large(struct win *w)
{
    return w && w->state == S_LARGE;
}

static void paint_buttons(void)
{
    int end = is_large(active()) ? CLOCK_COL - 10 : CLOCK_COL;
    int count = 0;
    int col = FIRST_BUTTON;
    char text[30];
    for (int i = 0; i < MOST; i++) {
        count += windows[i].number != 0;
    }
    button_width = count ? (end - FIRST_BUTTON) / count : 0;
    if (button_width > 14) {
        button_width = 14;
    }
    for (int i = 0; i < MOST; i++) {
        struct win *w = &windows[i];
        if (w->number) {
            int attr = w == active() ? A_BAR_ON : w->hidden ? A_BAR_DIM : A_BAR;
            /* There is little room, so the program in a terminal counts more than the word Terminal. */
            const char *name = w->front && strcmp(w->name, "COMMAND") != 0 ? w->name : w->label;
            snprintf(text, sizeof(text), " %d %.*s", i + 1, button_width > 3 ? button_width - 3 : 0, name);
            cells(0, col, col + button_width, text, attr);
            col += button_width;
        }
    }
    cells(0, col, end, "", A_BAR);
}

struct win *bar_window_at(int col)
{
    int at = FIRST_BUTTON;
    for (int i = 0; i < MOST; i++) {
        if (windows[i].number) {
            if (col >= at && col < at + button_width) {
                return &windows[i];
            }
            at += button_width;
        }
    }
    return NULL;
}

/* The buttons of a large window stand at the end of the bar, in the same order as in a title. */
void bar_paint(int menu)
{
    cells(0, 0, FIRST_BUTTON, "", A_BAR);
    for (int i = 0; i < 2; i++) {
        const char *name = menu_names[i];
        int on = i == menu;
        cells(0, menu_cols[i] - 1, menu_cols[i] + strlen(name), "", on ? A_BAR_ON : A_BAR);
        scenery[menu_cols[i]] = name[1] + 19683 * (on ? A_BAR_ON_KEY : A_BAR_KEY);
        cells(0, menu_cols[i] + 1, menu_cols[i] + strlen(name) - 1, name + 2, on ? A_BAR_ON : A_BAR);
    }
    scenery[FIRST_BUTTON - 1] = '\u{2502}' + 19683 * A_BAR;
    paint_buttons();
    shown_minute = -1;
    damage(0, 0, COLS, 1);
}

int bar_clock(void)
{
    struct datetime now;
    char text[8];
    dos_gettime(&now);
    if (now.minute != shown_minute) {
        int large = is_large(active());
        int col = large ? CLOCK_COL - 10 : CLOCK_COL;
        shown_minute = now.minute;
        snprintf(text, sizeof(text), " %02d:%02d", now.hour, now.minute);
        cells(0, col, COLS, text, A_BAR);
        if (large) {
            cells(0, COLS - 9, COLS, " \u{2193}  \u{2195}  \u{D7} ", A_BAR);
        }
        damage(col, 0, COLS, 1);
    }
    return (60 - now.second) * 1000 - now.millis + 10;
}

/* The words in the last row are buttons as well. Returns the number of the function key at this column, or 0. */
int hint_key_at(int col)
{
    int *row = scenery + (ROWS - 1) * COLS;
    if (hint[0]) {
        return 0;
    }
    while (col > 0 && !((char)row[col] == 'F' && isdigit((char)row[col + 1]))) {
        col--;
    }
    if (col == 0) {
        return 0;
    }
    return isdigit((char)row[col + 2]) ? 10 + (char)row[col + 2] - '0' : (char)row[col + 1] - '0';
}

void hint_paint(void)
{
    /* A word with an & in front is a key. */
    static const char *keys = " &F12 Menu   Alt with  &F6 Next  &F7 Move  &F8 Size  &F9 Hide  &F10 Large  &F12 Close";
    const char *p = hint[0] ? hint : keys;
    int *cell = scenery + (ROWS - 1) * COLS;
    int *end = cell + COLS;
    int attr = A_HINT;
    while (cell < end) {
        if (*p == '&') {
            attr = A_HINT_KEY;
            p++;
        } else if (*p == ' ') {
            attr = A_HINT;
        }
        *cell++ = (*p ? *p++ : ' ') + 19683 * attr;
    }
    damage(0, ROWS - 1, COLS, ROWS);
}
