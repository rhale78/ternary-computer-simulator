/* web.c - WEB, the browser with a window: a guest of WIN, and with windows of characters at the prompt.

       WEB                        the start page of BROWSE
       WEB ANNA/index.htm         a page of another computer
       WEB C:\WEB\INDEX.HTM       a file

   Addresses, HTTP, HTML and what a page may do are the parts of BROWSE; see browse/page.h. Here is only what the user sees.
   Everything but the last row is one canvas. So Tab goes from link to link, and an address may be longer than a field of WIN. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>
#include <tools.h>
#include <gui.h>
#include <image.h>
#include "../browse/page.h"

#define NAME   "Web"
#define COLS   78
#define ROWS   22
#define CW     GUI_CELL_WIDTH
#define CH     GUI_CELL_HEIGHT
#define START  "C:\\HELP\\BROWSE.HTM"
#define ADDRESS 7                      /* column where the address begins */
#define BAR    2                       /* columns of the scroll bar */

enum { CANVAS = 1, SAY };
enum { M_ADDRESS = 1, M_FILE, M_AGAIN, M_SAVE = 5, M_SAVE_TARGET, M_LEAVE = 8, M_BACK = 10, M_ON, M_HOME, M_MARKS = 14, M_MARK,
       M_FIND = 17, M_NEXT, M_BEFORE, M_SOURCE = 21, M_PICTURES = 23, M_AT_ONCE, M_HELP = 26, M_ABOUT };

static const char options_file[] = "C:\\BIN\\WEB.INI";

static const char menu[] =
    "&File\n &Address\tCtrl+L\n &Open file\u{2026}\tCtrl+O\n &Reload\tF5\n -\n &Save page\u{2026}\tCtrl+S\n Save &link\u{2026}\tCtrl+T\n -\n L&eave\tAlt+X\n"
    "&Go\n &Back\tAlt+Left\n &Forward\tAlt+Right\n &Start page\tAlt+Home\n -\n Book&marks\tCtrl+B\n &New bookmark\tCtrl+D\n"
    "&View\n &Find\u{2026}\tCtrl+F\n Find &next\tF3\n Find &previous\tShift+F3\n -\n &HTML\tCtrl+U\n -\n Show &pictures\tCtrl+P\n Pictures at &once\n"
    "&Help\n &Help\tF1\n &About Web\n";

static int where;                      /* GUI_WIN or GUI_TEXT */
static int window;
static int cols = COLS;
static int rows = ROWS - 1;            /* of the canvas */
static int first = 1;                  /* the row of the canvas where the page begins */
static int lines = ROWS - 2;           /* and how many it shows */
static int leaving;
static int at_once;                    /* pictures of the same server come with the page */
static int moved;                      /* the page has to be drawn: done when no more keys are waiting, or they would pile up */
static int written;                    /* and so has the address */
static int new_cols;                   /* the window has another size; 0: no */
static int new_rows;
static int marked_line;                /* what was found; length 0: nothing */
static int marked_col;
static int marked_length;

/* What is being written: a field of the page, or the address */
static int in_address;
static int fresh;                      /* the first letter replaces the address */
static int at;                         /* the cursor */
static int view;                       /* the first letter that is seen */
static char field[FIELD_MOST + 1];
static char address[URL_MOST];

/* --- words -------------------------------------------------------------------------------------------------------------------- */

/* In labels an & marks a key: the first one of a line has to come twice. */
static char *for_label(char *to, const char *text, int size)
{
    char *end = to + size - 2;
    int doubled = 0;
    while (*text && to < end) {
        if (*text == '&' && !doubled) {
            *to++ = '&';
            doubled = 1;
        }
        doubled = *text == '\n' ? 0 : doubled;
        *to++ = *text++;
    }
    *to = 0;
    return to;
}

static void put_say(const char *text)
{
    static char last[SAY_MOST + 80];
    char line[SAY_MOST + 80];
    for_label(line, text, sizeof(line));
    if (strcmp(line, last) != 0) {
        strcpy(last, line);
        gui_text(window, SAY, line);
    }
}

static int is_field(int spot)
{
    return spot >= 0 && spot < page.spot_count && (page.spots[spot].kind == SPOT_FIELD || page.spots[spot].kind == SPOT_SECRET);
}

/* The last row: what was done, where the link leads, or how far down we are */
static void show_say(void)
{
    char line[SAY_MOST + 40];
    if (say[0]) {
        put_say(say);
    } else if (in_address) {
        put_say("Enter goes there, Esc leaves it. For example ANNA/index.htm or C:\\HELP\\VIEW.TXT");
    } else if (chosen_kind() >= 0 && chosen_kind() <= SPOT_PICTURE) {
        char *url = malloc(URL_MOST);
        char part[PART_MOST];
        if (url) {
            visit_target(chosen, url, part);
            if (url_kind(url) == URL_BAD) {
                strlcpy(line, url, 61);
            } else {
                url_short(line, url, cols - 2 < 60 ? 60 : cols - 2 > SAY_MOST ? SAY_MOST : cols - 2);
            }
            put_say(line);
            free(url);
        }
    } else if (is_field(chosen)) {
        put_say(spot_long(&page, chosen) ? "Write. Enter begins a new line, Tab goes on" : "Write. Enter sends the form, Tab goes on");
    } else if (page.count > lines) {
        sprintf(line, "Line %d to %d of %d", top + 1, top + lines < page.count ? top + lines : page.count, page.count);
        put_say(line);
    } else {
        put_say("Tab goes to the next link, F1 shows all keys");
    }
}

/* --- the page --------------------------------------------------------------------------------------------------------------------- */

static void letters(int x, int y, const char *text, int color)
{
    gui_draw(window, CANVAS, x, y + 2, text, color);
}

/* Before a letter: a thin line in WIN, a coloured cell between other cells */
static void cursor(int col, int y, const char *letter)
{
    char one[2];
    one[0] = known_letter(*letter);
    one[0] = one[0] ? one[0] : ' ';
    one[1] = 0;
    if (where == GUI_WIN) {
        gui_fill(window, CANVAS, col * CW - 1, y + 1, 1, CH - 1, BLACK);
    } else {
        gui_fill(window, CANVAS, col * CW, y, CW, CH, CYAN);
        letters(col * CW, y, one, BLACK);
    }
}

/* Letters that look the same */
static void show_run(int col, int y, char *run, int count, int style, int spot)
{
    static const int colors[S_STYLES] = {
        BLACK, DARKBLUE + STYLE_BOLD + STYLE_UNDERLINE, DARKBLUE + STYLE_BOLD, DARKGREEN, BLACK, BLACK + STYLE_BOLD, DARKRED
    };
    int x = col * CW;
    int blank = 1;
    int kind = spot >= 0 ? page.spots[spot].kind : 0;
    if (count == 0) {
        return;
    }
    run[count] = 0;
    for (int i = 0; i < count && blank; i++) {
        blank = run[i] == ' ';
    }
    if (kind == SPOT_PICTURE && page.spots[spot].rows > 0) {
        return;                        /* show_strip() has drawn it */
    }
    if (spot >= 0) {
        int color = spot == chosen && !in_address ? YELLOW : kind <= SPOT_PICTURE ? WHITE : kind <= SPOT_RESET ? GREY : CREAM;
        if (color != WHITE) {
            gui_fill(window, CANVAS, x, y + 1, count * CW, CH - 1, color);
        }
        letters(x, y, run, kind <= SPOT_PICTURE ? BLUE + STYLE_UNDERLINE : BLACK);
        return;
    }
    if (style == S_NOTE) {
        gui_fill(window, CANVAS, x, y + 1, count * CW, CH - 1, ORANGE);
    }
    if (!blank) {
        letters(x, y, run, colors[style]);
    }
}

/* The part of a picture that belongs to one line, or of the frame that keeps its place */
static void show_strip(int spot, int line, int x, int y)
{
    struct spot *s = &page.spots[spot];
    int from = (line - s->line) * CH;
    int count = s->high - from < CH ? s->high - from : CH;
    int row = (s->wide + 2) / 3;
    int is_chosen = spot == chosen && !in_address;
    int thick = is_chosen && s->wide > 80 ? 2 : 1;
    int color = is_chosen ? ORANGE : LIGHTCYAN;
    const char *dots = visit_dots(spot);
    if (from < 0 || count <= 0) {
        return;
    }
    if (dots) {
        for (int i = 0; i < count; i++) {
            gui_dots(window, CANVAS, x, y + i, s->wide, dots + (from + i) * row);
        }
        if (!is_chosen) {
            return;
        }
    } else if (from == 0) {
        char alt[100];
        int length = 0;
        const char *t = page.text + page.lines[line].start;
        const char *last = page.text + page_end(&page, line);
        while (t < last && *t != SPOT_CODE(spot)) {
            t++;
        }
        for (t++; t < last && *t >= 0 && length < sizeof(alt) - 1 && length < s->wide / CW - 1; t++) {
            alt[length++] = *t;
        }
        alt[length] = 0;
        letters(x + 3, y + 1, alt, BLUE);
    }
    gui_fill(window, CANVAS, x, y, thick, count, color);
    gui_fill(window, CANVAS, x + s->wide - thick, y, thick, count, color);
    if (from == 0) {
        gui_fill(window, CANVAS, x, y, s->wide, thick, color);
    }
    if (from + count == s->high) {
        gui_fill(window, CANVAS, x, y + count - thick, s->wide, thick, color);
    }
}

static void show_line(int row, int clean)
{
    int line = top + row;
    int y = (first + row) * CH;
    int most = cols - BAR - 1;
    char run[133];
    int count = 0;
    int col = 1;                       /* where the run begins */
    int style = S_TEXT;
    int spot = -1;
    int place = 0;
    int width = 0;
    const char *t;
    const char *last;
    if (!clean) {
        gui_fill(window, CANVAS, 0, y, (cols - BAR) * CW, CH, WHITE);
    }
    if (line >= page.count) {
        return;
    }
    if (line == marked_line && marked_length > 0) {
        gui_fill(window, CANVAS, (1 + marked_col) * CW, y + 1, marked_length * CW, CH - 1, LIGHTGREEN);
    }
    t = page.text + page.lines[line].start;
    last = page.text + page_end(&page, line);
    while (t < last) {
        int c = *t++;
        if (c >= 0) {
            if (width > 0) {
                c = spot_letter(&page, spot, place, spot == chosen && !in_address ? view : 0);
                place++;
                width--;
            }
            if (count < sizeof(run) - 1 && col + count < most) {
                run[count++] = c;
            }
            continue;
        }
        show_run(col, y, run, count, style, spot);
        col += count;
        count = 0;
        if (IS_SPOT(c)) {
            spot = page_spot(&page, c);
            width = spot < 0 ? 0 : page.spots[spot].width;
            place = 0;
            if (spot >= 0 && page.spots[spot].kind == SPOT_PICTURE && page.spots[spot].rows > 0) {
                show_strip(spot, line, col * CW, y);
            }
        } else if (c == NO_SPOT) {
            spot = -1;
        } else {
            style = STYLE_OF(c);
        }
    }
    show_run(col, y, run, count, style, spot);
}

/* The cursor in the field that is being written */
static void show_cursor(void)
{
    if (is_field(chosen) && !in_address) {
        struct spot *s = &page.spots[chosen];
        if (s->line >= top && s->line < top + lines) {
            cursor(2 + s->col + at - view, (first + s->line - top) * CH, page.spots[chosen].kind == SPOT_SECRET && field[at] ? "\u{2022}" : field + at);
        }
    }
}

static int block_height(void)
{
    int high = page.count > lines ? lines * lines * CH / page.count : lines * CH;
    return high < CH ? CH : high;
}

static void show_bar(void)
{
    int x = (cols - BAR) * CW;
    int high = lines * CH;
    int block = block_height();
    int most = page.count - lines;
    int y = most > 0 ? top * (high - block) / most : 0;
    gui_fill(window, CANVAS, x, first * CH, BAR * CW, high, LIGHTCYAN);
    if (most > 0) {
        gui_fill(window, CANVAS, x + 1, first * CH + y, BAR * CW - 2, block, DARKCYAN);
    }
}

static void show_page(void)
{
    moved = 0;
    gui_fill(window, CANVAS, 0, first * CH, (cols - BAR) * CW, lines * CH, WHITE);
    for (int i = 0; i < lines; i++) {
        show_line(i, 1);
    }
    show_bar();
    show_cursor();
}

/* Back, forward, the address, and a line below when there is something to say about the page */
static void show_head(void)
{
    int most = cols - ADDRESS - 1;
    char *text = malloc(URL_MOST);
    written = 0;
    gui_fill(window, CANVAS, 0, 0, cols * CW, CH, LIGHTCYAN);
    gui_draw(window, CANVAS, CW, 2, "\u{25C4}", visit_can(-1) ? BLACK : GREY);
    gui_draw(window, CANVAS, 4 * CW, 2, "\u{25BA}", visit_can(1) ? BLACK : GREY);
    gui_fill(window, CANVAS, ADDRESS * CW - 3, 1, most * CW + 6, CH - 2, in_address && fresh ? YELLOW : WHITE);
    if (text) {
        if (in_address) {
            int count = strlen(address + view);
            count = count < most ? count : most;
            memcpy(text, address + view, count);
            text[count] = 0;
        } else {
            url_short(text, now.url, most > 60 ? most : 60);
            text[most] = 0;
        }
        gui_draw(window, CANVAS, ADDRESS * CW, 2, text, BLACK);
        if (in_address) {
            cursor(ADDRESS + at - view, 0, address + at);
        }
        free(text);
    }
    first = 1;
    lines = rows - first;
}

static void show_all(void)
{
    char title[TITLE_MOST + 20];
    if (visit_shows_source()) {
        strcpy(title, "HTML of the page - " NAME);
    } else {
        snprintf(title, sizeof(title), page.title[0] ? "%s - " NAME : NAME, page.title);
    }
    title[80] = 0;
    gui_title(window, title);
    show_head();
    show_page();
    show_say();
}

static void scroll(int line)
{
    int most = page.count - lines;
    line = line > most ? most : line;
    line = line < 0 ? 0 : line;
    if (line != top) {
        top = line;
        moved = 1;
    }
    show_say();
}

/* --- while a page is loaded ----------------------------------------------------------------------------------------------------- */

void ui_wait(const char *what, int bytes, int all)
{
    static int told_at;
    static char last[81];
    char text[SAY_MOST];
    if (strcmp(last, what) == 0 && bytes > 0 && dos_millis() - told_at < 250) {
        return;
    }
    strlcpy(last, what, sizeof(last));
    told_at = dos_millis();
    if (bytes >= 1000 && all > 0) {
        snprintf(text, sizeof(text), "%s: %d of %d KB. Esc stops it", what, bytes / 1000, (all + 999) / 1000);
    } else if (bytes >= 1000) {
        snprintf(text, sizeof(text), "%s: %d KB. Esc stops it", what, bytes / 1000);
    } else {
        snprintf(text, sizeof(text), "%s. Esc stops it", what);
    }
    put_say(text);
}

/* Only Esc, a new size and the end of the window count now. Anything else was meant for a page that is about to go. */
int ui_stop(void)
{
    struct gui_event e;
    int result;
    while ((result = gui_wait(&e, 0)) > 0) {
        if (e.kind == GUI_SIZE) {
            new_cols = e.a;
            new_rows = e.b;
        } else if (e.kind == GUI_CLOSE) {
            leaving = 1;
        } else if (e.kind == GUI_KEY && KEY_CODE(e.a) == KEY_ESC) {
            return 1;
        }
    }
    leaving = result < 0 ? 1 : leaving;
    return leaving;
}

void ui_early(void)
{
    marked_length = 0;
    show_all();
}

/* --- questions ---------------------------------------------------------------------------------------------------------------------- */

/* gui_message() breaks lines after 54 letters; here they are broken before, so that the & are counted for each line. */
int ui_ask(const char *title, const char *text, const char *buttons)
{
    char *broken = malloc(3 * strlen(text) + 10);
    char *all = malloc(6 * strlen(text) + 30);
    char *to = broken;
    int last = 0;
    int answer;
    int length = 0;
    char *space = NULL;
    for (const char *b = buttons; *b; b++) {
        last += *b == '|';
    }
    if (broken == NULL || all == NULL) {
        free(broken);
        free(all);
        return last;                   /* a question that cannot be asked is answered with no */
    }
    for (; *text; text++) {
        if (*text == '\n') {
            length = -1;
            space = NULL;
        } else if (length == 52) {
            if (space) {
                *space = '\n';
                length = to - space - 1;
                space = NULL;
            } else {
                *to++ = '\n';
                length = 0;
            }
        }
        if (*text == ' ') {
            space = to;
        }
        *to++ = *text;
        length++;
    }
    *to = 0;
    for_label(all, broken, 2 * (to - broken) + 3);
    answer = gui_message(title, all, buttons);
    free(broken);
    free(all);
    return answer < 0 ? last : answer;
}

int ui_name(char *path, const char *title)
{
    return gui_file(title, path, "*.*", 1) == 1;               /* it asks before it replaces a file */
}

/* The options in a window of their own */
int ui_choose(int spot)
{
    enum { C_LIST = 1, C_OK, C_CANCEL };
    struct gui_event e;
    char text[61];
    char *all = malloc(GUI_MOST_ITEMS);
    int length = 0;
    int count = 0;
    int row = page.spots[spot].on;
    int done = 0;
    int w;
    if (all == NULL) {
        return 0;
    }
    all[0] = 0;
    while (count < GUI_MOST_ROWS && length < GUI_MOST_ITEMS - 70 && choice_option(&page, spot, count, text, sizeof(text), NULL, 0)) {
        for (char *p = text; *p; p++) {
            *p = *p < ' ' ? ' ' : *p;  /* a tab would begin a column */
        }
        length += sprintf(all + length, "%s\n", text);
        count++;
    }
    /* 2026-12-26: count was looked at behind gui_window(). The empty window stayed and had the keys. */
    w = count > 0 ? gui_window("Choose", 48, 14) : -1;
    if (w < 0) {
        free(all);
        return 0;
    }
    gui_control(w, C_LIST, GUI_LIST, 2, 1, 44, 10, all);
    gui_control(w, C_OK, GUI_BUTTON, 12, 12, 10, 1, "&OK");
    gui_control(w, C_CANCEL, GUI_BUTTON, 26, 12, 10, 1, "Cancel");
    gui_value(w, C_LIST, row);
    gui_focus(w, C_LIST);
    free(all);
    while (!done) {
        if (gui_wait(&e, -1) < 0) {
            leaving = 1;
            row = -1;
            break;
        }
        if (e.window != w) {
            if (e.kind == GUI_SIZE) {
                new_cols = e.a;
                new_rows = e.b;
            }
            continue;                  /* the page waits until something is chosen */
        }
        if (e.id == C_LIST && (e.kind == GUI_CHANGE || e.kind == GUI_TAKEN)) {
            row = e.a;
            done = e.kind == GUI_TAKEN;
        } else if (e.kind == GUI_CLICK && e.id == C_OK) {
            done = 1;
        } else if (e.kind == GUI_CLOSE || e.kind == GUI_CLICK || e.kind == GUI_KEY && KEY_CODE(e.a) == KEY_ESC) {
            row = -1;
            done = 1;
        }
    }
    gui_close(w);
    if (row < 0 || row >= count) {
        return 0;
    }
    spot_choose(&page, spot, row);
    return 1;
}

/* --- links and fields ------------------------------------------------------------------------------------------------------------------ */

/* The cursor stays in view, in so many columns. */
static void keep_view(int width)
{
    view = at < view ? at : view;
    view = at >= view + width ? at - width + 1 : view;
}

/* `at` and `view` belong to the address or to the chosen field. Whoever changes in_address or `chosen` calls this, so that they
   never point into the text that was written before.
   2026-12-26: the cursor of a long address stayed when it led nowhere, and the next key was written far behind the field. */
static void write_to(int to_address, int spot)
{
    in_address = to_address;
    chosen = spot;
    at = 0;
    view = 0;
    field[0] = 0;
    if (is_field(spot)) {
        spot_value(&page, spot, field, sizeof(field));
    }
    if (in_address) {
        at = strlen(address);
        keep_view(cols - ADDRESS - 1);
    } else if (is_field(spot)) {
        at = strlen(field);
        keep_view(page.spots[spot].width - 2);
    }
}

/* A link may go on for some lines, and a picture for many. */
static void show_spot(int spot)
{
    if (spot >= 0 && spot < page.spot_count && page.spots[spot].line >= 0) {
        int most = page.spots[spot].rows > 9 ? page.spots[spot].rows : 9;
        for (int line = page.spots[spot].line; line < page.count && line < page.spots[spot].line + most; line++) {
            if (line >= top && line < top + lines) {
                show_line(line - top, 0);
            }
        }
    }
}

static void choose(int spot)
{
    int old = chosen;
    write_to(0, spot);
    if (spot >= 0 && (page.spots[spot].line < top || page.spots[spot].line >= top + lines)) {
        int most = page.count - lines;
        top = page.spots[spot].line - lines / 3;
        top = top > most ? most : top;
        top = top < 0 ? 0 : top;
        show_page();
    } else {
        show_spot(old);
        show_spot(spot);
        show_cursor();
    }
    show_say();
}

static void leave_address(void)
{
    if (in_address) {
        write_to(0, chosen);
        show_head();
        show_spot(chosen);
        show_cursor();
    }
}

/* visit...() has returned: 1 when there is another page */
static void changed(int another)
{
    write_to(0, chosen);
    if (another) {
        marked_length = 0;
    }
    show_all();
    if (another && at_once && !leaving && visit_pictures(1)) {
        write_to(0, chosen);
        show_all();
    }
}

static void use(int spot)
{
    if (page.spots[spot].kind >= SPOT_CHECK) {
        visit_spot(spot);
        show_page();
        show_say();
    } else if (!is_field(spot)) {
        changed(visit_spot(spot));
    }
}

/* The next link or field that can be seen, from the chosen one, or from the first line in view */
static void step(int by)
{
    int spot = chosen_kind() < 0 ? -1 : chosen;
    int count = page.spot_count;
    if (spot < 0 || page.spots[spot].line < top || page.spots[spot].line >= top + lines) {
        spot = by > 0 ? -1 : count;
        if (by > 0) {
            while (spot + 1 < count && page.spots[spot + 1].line < top) {
                spot++;
            }
        } else {
            while (spot - 1 >= 0 && (page.spots[spot - 1].line < 0 || page.spots[spot - 1].line >= top + lines)) {
                spot--;
            }
        }
    }
    for (int i = 0; i <= count && count > 0; i++) {
        spot += by;
        spot = spot < 0 ? count - 1 : spot >= count ? 0 : spot;
        if (page.spots[spot].line >= 0) {
            choose(spot);
            return;
        }
    }
    put_say("The page has no links.");
}

/* --- writing --- */

enum { NOT_USED, MOVED, WRITTEN, ENTERED, FULL };

/* A key for a line that is being written */
static int write_key(char *text, int size, int key, int several)
{
    int length = strlen(text);
    int c = KEY_CHAR(key);
    at = at < 0 ? 0 : at > length ? length : at;
    if (HAS_CTRL(key) != HAS_ALT(key)) {                       /* both together make letters on some keyboards */
        return NOT_USED;
    }
    switch (KEY_CODE(key)) {
    case KEY_LEFT:
        at -= at > 0;
        return MOVED;
    case KEY_RIGHT:
        at += at < length;
        return MOVED;
    case KEY_HOME:
        at = 0;
        return MOVED;
    case KEY_END:
        at = length;
        return MOVED;
    case KEY_BACKSPACE:
        if (at > 0) {
            at--;
            memmove(text + at, text + at + 1, length - at);
        }
        return WRITTEN;
    case KEY_DEL:
        if (at < length) {
            memmove(text + at, text + at + 1, length - at);
        }
        return WRITTEN;
    case KEY_ENTER:
        if (!several) {
            return ENTERED;
        }
        c = '\n';
    }
    if (c < ' ' && c != '\n') {
        return NOT_USED;
    }
    if (length >= size - 1) {
        return FULL;
    }
    memmove(text + at + 1, text + at, length - at + 1);
    text[at++] = c;
    return WRITTEN;
}

static void to_address(void)
{
    strcpy(address, url_kind(now.url) >= URL_HTTP ? now.url : "");
    write_to(1, chosen);
    show_spot(chosen);
    fresh = address[0] != 0;
    show_head();
    show_say();
}

static void address_key(int key)
{
    int done;
    if (KEY_CODE(key) == KEY_ESC || KEY_CODE(key) == KEY_TAB) {
        leave_address();
        show_say();
        return;
    }
    if (fresh && (KEY_CHAR(key) >= ' ' && HAS_CTRL(key) == HAS_ALT(key) || KEY_CODE(key) == KEY_DEL || KEY_CODE(key) == KEY_BACKSPACE)) {
        address[0] = 0;
        at = 0;
    }
    done = write_key(address, sizeof(address), key, 0);
    if (done == ENTERED) {
        if (address[0]) {
            write_to(0, chosen);       /* the first lines may be shown while the others are on their way */
            changed(visit_typed(address));
        }
    } else if (done == FULL) {
        put_say("An address cannot be longer.");
    } else if (done != NOT_USED) {
        fresh = 0;
        keep_view(cols - ADDRESS - 1);
        written = 1;
    }
}

static int page_field_key(int key)
{
    struct spot *s = &page.spots[chosen];
    int done = write_key(field, FIELD_MOST, key, spot_long(&page, chosen));
    if (done == NOT_USED) {
        return 0;
    }
    if (done == ENTERED) {
        changed(visit_submit(s->form, -1));
        return 1;
    }
    keep_view(s->width - 2);
    if (done == FULL) {
        put_say("There is no more room in this field.");
    } else if (done == WRITTEN && !spot_set(&page, chosen, field)) {
        put_say("There is not enough memory.");
    }
    if (s->line < top || s->line >= top + lines) {
        scroll(s->line - lines / 3);
    } else {
        show_line(s->line - top, 0);
        show_cursor();
    }
    return 1;
}

/* --- commands ----------------------------------------------------------------------------------------------------------------------------- */

static void find(int by)
{
    static char wanted[61];
    int line;
    int col;
    if (by == 0 || wanted[0] == 0) {
        if (gui_ask("Find", "Find on this page, small or capital letters:", wanted, sizeof(wanted)) != 1) {
            return;
        }
        marked_length = 0;
        by = 1;
    }
    line = marked_length ? marked_line : by > 0 ? top : top + lines - 1;
    col = marked_length ? marked_col : -1;
    line = page_find(&page, wanted, line, by, &col);
    marked_length = line < 0 ? 0 : strlen(wanted);
    if (line >= 0) {
        int most = page.count - lines;
        marked_line = line;
        marked_col = col;
        if (line < top || line >= top + lines) {
            top = line - lines / 3;
            top = top > most ? most : top;
            top = top < 0 ? 0 : top;
        }
    }
    show_page();
    show_say();
    if (line < 0) {
        put_say("This text is not on the page.");
    }
}

static void read_options(void)
{
    char line[40];
    FILE *f = fopen(options_file, "r");
    if (f) {
        while (fgets(line, sizeof(line), f)) {
            if (strncmp(line, "PICTURES=", 9) == 0) {
                at_once = line[9] == '1';
            }
        }
        fclose(f);
    }
}

static void keep_options(void)
{
    FILE *f = fopen(options_file, "w");
    if (f == NULL || fprintf(f, "PICTURES=%d\n", at_once) < 0 | fclose(f) != 0) {
        strcpy(say, "This holds only until you leave: C:\\BIN\\WEB.INI cannot be written.");
    }
}

static void command(int line)
{
    char path[PATH_MAX];
    say[0] = 0;
    if (line != M_ADDRESS) {
        leave_address();
    }
    if (page.source == NULL && (line == M_AGAIN || line == M_SAVE || line == M_FIND || line == M_NEXT || line == M_BEFORE
        || line == M_SOURCE || line == M_MARK || line == M_PICTURES)) {
        put_say("There is no page.");
        return;
    }
    switch (line) {
    case M_ADDRESS:
        to_address();
        return;
    case M_FILE:
        strcpy(path, "C:\\");
        if (gui_file("Open a file", path, "*.HTM", 0) == 1) {
            changed(visit_typed(path));
        }
        return;
    case M_AGAIN:
        changed(visit_again());
        return;
    case M_SAVE:
        visit_save_page();
        break;
    case M_SAVE_TARGET:
        if (chosen_kind() < 0 || chosen_kind() > SPOT_PICTURE) {
            put_say("Choose a link first, with Tab.");
            return;
        }
        visit_save_target(chosen);
        break;
    case M_LEAVE:
        leaving = 1;
        return;
    case M_BACK:
    case M_ON:
        if (visit_can(line == M_BACK ? -1 : 1)) {
            changed(visit_back(line == M_BACK ? -1 : 1));
        }
        return;
    case M_HOME:
        changed(visit(START, "", NULL));
        return;
    case M_MARKS:
        changed(visit_marks());
        return;
    case M_MARK:
        visit_mark();
        break;
    case M_FIND:
        find(0);
        return;
    case M_NEXT:
    case M_BEFORE:
        find(line == M_NEXT ? 1 : -1);
        return;
    case M_SOURCE:
        visit_source();
        changed(1);
        return;
    case M_PICTURES:
        visit_pictures(0);
        changed(0);
        return;
    case M_AT_ONCE:
        at_once = !at_once;
        keep_options();
        changed(at_once);
        if (say[0] == 0) {
            strcpy(say, at_once ? "Pictures of the same server come with the page now." : "A picture comes when you click on it now.");
        }
        break;
    case M_HELP:
        gui_help("WEB");
        break;
    case M_ABOUT:
        gui_message("About Web", "Web is BROWSE with a window.\n \nA server is told the address you want, \"BROWSE/1.0 (TernDOS)\" and what "
            "you write into a form. Nothing else: no cookies, and not where you come from.\n \n"
            "Each picture is asked for on its own, perhaps from another server. It learns your address and when you read the page. "
            "So pictures come only when you want them.\n \n"
            "Only bookmarks and what you save go to the disk.\n \n"
            "This version reads http only, not https.", "&OK");
        break;
    }
    show_say();
}

/* --- keys and mouse ------------------------------------------------------------------------------------------------------------------------- */

static void take_key(int key)
{
    say[0] = 0;
    if (in_address) {
        address_key(key);
        return;
    }
    if (is_field(chosen) && KEY_CODE(key) != KEY_TAB && page_field_key(key)) {
        return;
    }
    switch (KEY_CODE(key)) {
    case KEY_TAB:
        step(HAS_SHIFT(key) ? -1 : 1);
        return;
    case KEY_ENTER:
        if (chosen_kind() >= 0) {
            use(chosen);
        }
        return;
    case KEY_SPACE:
        if (chosen_kind() >= SPOT_CHECK) {
            use(chosen);
            return;
        }
    case KEY_PGDN: scroll(top + lines - 1); break;
    case KEY_PGUP: scroll(top - lines + 1); break;
    case KEY_UP:   scroll(top - 1); break;
    case KEY_DOWN: scroll(top + 1); break;
    case KEY_HOME: scroll(0); break;
    case KEY_END:  scroll(page.count); break;
    case KEY_BACKSPACE:
        command(M_BACK);
        break;
    case KEY_ESC:
        if (chosen >= 0) {
            choose(-1);
        }
        break;
    }
}

static int spot_at(int col, int line)
{
    int here = 1;
    int spot = -1;
    if (line < 0 || line >= page.count) {
        return -1;
    }
    for (int i = 0; i < page.spot_count; i++) {
        struct spot *s = &page.spots[i];
        if (s->rows > 0 && line >= s->line && line < s->line + s->rows && col > s->col && col <= s->col + (s->wide + CW - 1) / CW) {
            return i;                  /* anywhere on a picture */
        }
    }
    for (int i = page.lines[line].start; i < page_end(&page, line); i++) {
        int c = page.text[i];
        if (c >= 0) {
            if (here++ == col) {
                return spot;
            }
        } else if (c == NO_SPOT) {
            spot = -1;
        } else if (IS_SPOT(c)) {
            spot = page_spot(&page, c);
        }
    }
    return -1;
}

static void take_mouse(int x, int y, int down, int wheel)
{
    static int held;
    static int pulls;                  /* the block of the scroll bar */
    int pressed = down && !held;
    int col = x / CW;
    int row = y / CH;
    held = down;
    if (wheel) {
        scroll(top + 3 * wheel);
    }
    if (!down) {
        pulls = 0;
        return;
    }
    if (pressed) {
        say[0] = 0;
        if (row == 0) {
            if (col < ADDRESS - 1) {
                command(col < 3 ? M_BACK : M_ON);
            } else if (in_address) {
                at = view + col - ADDRESS;
                at = at < 0 ? 0 : at > strlen(address) ? strlen(address) : at;
                fresh = 0;
                show_head();
            } else {
                to_address();
            }
            return;
        }
        leave_address();
        pulls = col >= cols - BAR && row >= first;
    }
    if (pulls) {
        int track = lines * CH - block_height();
        int place = y - first * CH - block_height() / 2;
        if (page.count > lines && track > 0) {
            place = place < 0 ? 0 : place > track ? track : place;
            scroll((place * (page.count - lines) + track / 2) / track);
        }
    } else if (pressed && row >= first) {
        int spot = spot_at(col, top + row - first);
        if (spot >= 0) {
            choose(spot);
            if (is_field(spot)) {
                at = view + col - page.spots[spot].col - 2;
                at = at < 0 ? 0 : at > strlen(field) ? strlen(field) : at;
                show_spot(spot);
                show_cursor();
            } else {
                use(spot);
            }
        } else if (is_field(chosen)) {
            choose(-1);                /* so that keys move the page again */
        }
    }
}

static void take_size(void)
{
    if (new_cols < 30 || new_rows < 6) {
        new_cols = new_cols < 30 ? 30 : new_cols;              /* the rest is cut off by the window */
        new_rows = new_rows < 6 ? 6 : new_rows;
    }
    cols = new_cols;
    rows = new_rows - 1;
    new_cols = 0;
    gui_control(window, CANVAS, GUI_CANVAS, 0, 0, cols, rows, "");
    gui_control(window, SAY, GUI_LABEL, 1, rows, cols - 2, 1, "");
    put_say(" ");
    show_head();
    page_early = lines;
    visit_layout(cols - BAR - 2);
    changed(1);
}

int main(int argc, char **argv)
{
    struct gui_event e;
    int result;
    asm(".equ __stack, 19683");
    if (help_wanted(argc, argv, "WEB")) {
        return 0;
    }
    if (argc > 2) {
        fprintf(stderr, "WEB [address | file], for example WEB ANNA/index.htm\n");
        return 2;
    }
    where = gui_start();
    if (where < 0) {
        return 1;
    }
    window = gui_window(NAME, COLS + GUI_GROWS, ROWS);
    if (window < 0) {
        gui_end();
        return 1;
    }
    gui_menu(window, menu);
    gui_control(window, CANVAS, GUI_CANVAS, 0, 0, cols, rows, "");
    gui_control(window, SAY, GUI_LABEL, 1, rows, cols - 2, 1, "");
    page_width = cols - BAR - 2;
    page_early = lines;
    page.pictures = PICTURES_DOTS;
    read_options();
    ui_wait("Loading", 0, -1);
    if (argc > 1) {
        visit_typed(argv[1]);
    }
    if (page.source == NULL && !leaving && path_exists(START)) {
        char why[SAY_MOST];
        strcpy(why, say);
        visit(START, "", NULL);
        strcpy(say, why);
    }
    changed(1);
    while (!leaving) {
        if (new_cols) {
            take_size();
        }
        result = gui_wait(&e, moved || written ? 0 : -1);
        if (result < 0) {
            break;
        }
        if (result == 0) {
            if (written) {
                show_head();
            }
            if (moved) {
                show_page();
            }
            continue;
        }
        switch (e.kind) {
        case GUI_CLOSE:
            leaving = 1;
            break;
        case GUI_SIZE:
            new_cols = e.a;
            new_rows = e.b;
            break;
        case GUI_MENU:
            command(e.a);
            break;
        case GUI_KEY:
            take_key(e.a);
            break;
        case GUI_MOUSE:
            take_mouse(e.a, e.b, e.text[0] != 0, e.text[1]);
            break;
        }
    }
    visit_end();
    gui_end();
    return 0;
}
