/* settings.c - the colours of the desktop, the pattern and the bell, kept in C:\WIN.INI. */
#include "win.h"

#define SETTINGS_FILE "C:\\WIN.INI"
#define COLOR(r, g, b) (729 * (r) + 27 * (g) + (b))      /* each part from -13 to 13 */

struct settings settings = { 0, 0, 0, 1 };

struct shade { const char *name; int color; };
static const struct shade desks[] = {
    { "Lagoon", COLOR(-7, 0, 0) },       { "Slate", COLOR(-6, -4, -1) },    { "Moss", COLOR(-6, -1, -6) },
    { "Night", COLOR(-11, -10, -5) },    { "Plum", COLOR(-3, -8, -3) },     { "Clay", COLOR(1, -4, -7) },
    { "Sand", COLOR(5, 3, -2) },         { "Fog", COLOR(3, 4, 5) },         { "Coal", COLOR(-9, -9, -9) },
};
static const struct shade titles[] = {
    { "Ink", COLOR(-10, -4, 3) },        { "Pine", COLOR(-11, -3, -4) },    { "Wine", COLOR(1, -10, -6) },
    { "Violet", COLOR(-4, -8, 4) },      { "Rust", COLOR(5, -5, -11) },     { "Coal", COLOR(-8, -8, -8) },
};
static const char *patterns[PATTERNS] = { "Plain", "Dots", "Threads", "Carpet", "Bricks", "Waves" };
#define DESKS (sizeof(desks) / sizeof(struct shade))
#define TITLES (sizeof(titles) / sizeof(struct shade))

/* A palette entry can be changed at any time, and everything drawn in this colour changes with it at once. */
void screen_colours(void)
{
    int desk = desks[settings.desk].color;
    int blue = desk - (desk >> 3 << 3);
    int green = (desk >> 3) - (desk >> 6 << 3);
    int red = desk >> 6;
    gr_palette(C_FACE, COLOR(8, 8, 7));
    gr_palette(C_SHADE, COLOR(-2, -2, -2));
    gr_palette(C_SOFT, COLOR(11, 11, 10));
    gr_palette(C_IDLE, COLOR((red + 6) / 2, (green + 6) / 2, (blue + 6) / 2));
    gr_palette(C_DESK, desk);
    gr_palette(C_TITLE, titles[settings.title].color);
}

static int number_of(const char *text, const char *name, int count, int old)
{
    const char *at = strstr(text, name);
    int value = at ? atoi(at + strlen(name)) : old;
    return value >= 0 && value < count ? value : old;
}

void settings_load(void)
{
    char *text;
    if (load_file(SETTINGS_FILE, &text, 2000) >= 0) {
        settings.desk = number_of(text, "DESKTOP=", DESKS, 0);
        settings.title = number_of(text, "TITLE=", TITLES, 0);
        settings.pattern = number_of(text, "PATTERN=", PATTERNS, 0);
        settings.bell = number_of(text, "BELL=", 2, 1);
        free(text);
    }
}

static void save(void)
{
    char text[160];
    int length = snprintf(text, sizeof(text), "REM Settings of WIN\nDESKTOP=%d\nTITLE=%d\nPATTERN=%d\nBELL=%d\n",
                          settings.desk, settings.title, settings.pattern, settings.bell);
    int result = save_file(SETTINGS_FILE, text, length);
    if (result < 0) {
        problem(SETTINGS_FILE, result);
    }
}

/* --- the window ---------------------------------------------------------------------------------------------------- */

enum { D_DESK, D_DESKS, D_TITLE, D_TITLES, D_PATTERN, D_PATTERNS, D_BELL, D_OK, D_CANCEL, CONTROLS };

static struct control controls[CONTROLS];
static struct settings before;

static const char *desk_row(struct window *w, int number, int *picture)
{
    return desks[number].name;
}

static const char *title_row(struct window *w, int number, int *picture)
{
    return titles[number].name;
}

static const char *pattern_row(struct window *w, int number, int *picture)
{
    return patterns[number];
}

static void show(void)
{
    struct rect all;
    screen_colours();
    desktop_make();
    set_rect(&all, 0, 0, GR_FINE_WIDTH, GR_FINE_HEIGHT);
    damage(&all);
}

static int settings_run(struct window *w, int what, int a, int b)
{
    int pattern = settings.pattern;
    if (what == W_CLOSE || what == W_COMMAND && a == D_CANCEL) {
        settings = before;
        show();
        dialog_end(w, 0);
        return 1;
    }
    if (what != W_COMMAND) {
        return 0;
    }
    if (a == D_OK || b == TAKEN) {
        dialog_end(w, 1);
        return 0;
    }
    settings.desk = controls[D_DESKS].value;
    settings.title = controls[D_TITLES].value;
    settings.pattern = controls[D_PATTERNS].value;
    settings.bell = controls[D_BELL].value;
    if (settings.pattern != pattern) {
        show();
    } else {
        screen_colours();
    }
    return 0;
}

static void put(int id, int kind, char *text, int x, int y, int width, int height)
{
    struct control *c = &controls[id];
    memset(c, 0, sizeof(struct control));
    c->kind = kind;
    c->id = id;
    c->text = text;
    c->x = x;
    c->y = y;
    c->width = width;
    c->height = height;
}

static void list(int id, int count, int value, const char *(*row)(struct window *w, int number, int *picture))
{
    controls[id].count = count;
    controls[id].value = value;
    controls[id].row = row;
}

void settings_open(void)
{
    struct window *w;
    before = settings;
    put(D_DESK, C_LABEL, "&Desktop", 12, 10, 90, LINE);
    put(D_DESKS, C_LIST, NULL, 12, 25, 102, 130);
    put(D_TITLE, C_LABEL, "&Titles", 126, 10, 90, LINE);
    put(D_TITLES, C_LIST, NULL, 126, 25, 102, 130);
    put(D_PATTERN, C_LABEL, "&Pattern", 240, 10, 90, LINE);
    put(D_PATTERNS, C_LIST, NULL, 240, 25, 102, 130);
    put(D_BELL, C_CHECK, "&Sound with warnings", 12, 166, 130, 16);
    put(D_OK, C_BUTTON, "&OK", 174, 188, 78, 22);
    put(D_CANCEL, C_BUTTON, "&Cancel", 264, 188, 78, 22);
    list(D_DESKS, DESKS, settings.desk, desk_row);
    list(D_TITLES, TITLES, settings.title, title_row);
    list(D_PATTERNS, PATTERNS, settings.pattern, pattern_row);
    controls[D_BELL].value = settings.bell;
    controls[D_OK].value = 1;
    w = window_open("Colours", I_COLOURS, F_DIALOG, 354, 222, settings_run, NULL);
    if (w) {
        window_controls(w, controls, CONTROLS);
        if (dialog_run(w) == 1) {
            save();
        }
    }
}
