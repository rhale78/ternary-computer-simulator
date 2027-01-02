/* show.c - the screen: menus, address, title, the page with its scroll bar, and the last row. */
#include "ui.h"

#define BACK  DARKBLUE
#define CELL(attribute) ((attribute) * 19683)

int first_row = 3;
int rows = 21;
int marked_line;
int marked_col;
int marked_length;

static const int looks[S_STYLES] = {
    ATTR(GREY, BACK), ATTR(YELLOW, BACK), ATTR(YELLOW, BACK), ATTR(LIGHTGREEN, BACK), ATTR(BLACK, ORANGE), ATTR(WHITE, BACK), ATTR(CREAM, BACK) + STYLE_ITALIC
};
#define LOOK_LINK   (ATTR(LIGHTCYAN, BACK) + STYLE_UNDERLINE)
#define LOOK_FIELD  ATTR(WHITE, BLACK)
#define LOOK_BUTTON ATTR(BLACK, GREY)
#define LOOK_CHOSEN ATTR(BLACK, YELLOW)
#define LOOK_FOUND  ATTR(BLACK, LIGHTGREEN)

static int look_of(int spot)
{
    int kind = page.spots[spot].kind;
    return spot == chosen ? LOOK_CHOSEN : kind <= SPOT_PICTURE ? LOOK_LINK : kind <= SPOT_RESET ? LOOK_BUTTON : LOOK_FIELD;
}

/* One row of the page. The cells are written straight into the screen, because scrolling has to be quick. */
static void show_line(int row)
{
    int line = top + row;
    int *cell = con_cell(0, first_row + row);
    int *end = cell + con.cols - 1;
    int *from = cell + 1;
    int look = CELL(looks[S_TEXT]);
    int style = look;
    int blank = look + ' ';
    *cell++ = blank;
    if (line < page.count) {
        const char *t = page.text + page.lines[line].start;
        const char *last = page.text + page_end(&page, line);
        int spot = -1;
        int place = 0;
        int width = 0;
        while (t < last && cell < end) {
            int c = *t++;
            if (c >= 0) {
                if (width > 0) {
                    c = spot_letter(&page, spot, place, spot == chosen ? field_first : 0);
                    place++;
                    width--;
                }
                *cell++ = look + c;
            } else if (c >= NO_SPOT && c != NO_SPOT) {
                style = CELL(looks[STYLE_OF(c)]);
                look = spot < 0 ? style : look;
            } else if (c == NO_SPOT) {
                spot = -1;
                look = style;
            } else {
                spot = page_spot(&page, c);
                look = spot < 0 ? style : CELL(look_of(spot));
                width = spot < 0 ? 0 : page.spots[spot].width;
                place = 0;
            }
        }
    }
    while (cell < end) {
        *cell++ = blank;
    }
    if (line == marked_line && marked_length > 0 && marked_col < end - from) {     /* con_paint() cuts nothing off */
        int most = end - from - marked_col;
        con_paint(from - con_cell(0, first_row + row) + marked_col, first_row + row, marked_length < most ? marked_length : most, 1, LOOK_FOUND);
    }
}

static void show_bar(void)
{
    int a = attr[C_SCROLL];
    int side = con.cols - 1;
    int track = rows - 2;
    int most = page.count - rows;
    con_put(side, first_row, '\u{2191}', a);
    con_fill(side, first_row + 1, 1, track, '\u{2591}', a);
    con_put(side, first_row + 1 + (most > 0 ? (top < most ? top : most) * (track - 1) / most : 0), '\u{2588}', a);
    con_put(side, first_row + rows - 1, '\u{2193}', a);
}

void show_page(void)
{
    for (int i = 0; i < rows; i++) {
        show_line(i);
    }
    show_bar();
    show_field();
}

void show_scroll(int line)
{
    int most = page.count - rows;
    int step;
    line = line > most ? most : line;
    line = line < 0 ? 0 : line;
    step = line - top;
    top = line;
    if (step == 0) {
        return;
    }
    if (abs(step) >= rows) {
        show_page();
        return;
    }
    con_cursor(0, 0, CURSOR_HIDDEN);
    con_scroll(0, first_row, con.cols - 1, rows, step);
    for (int i = 0; i < abs(step); i++) {
        show_line(step > 0 ? rows - 1 - i : i);
    }
    show_bar();
    show_field();
}

/* --- the rows around it --- */

static void show_head(void)
{
    int a = attr[C_STATUS];
    int most = con.cols - 6 > 60 ? con.cols - 6 : 60;          /* url_short() needs room for 60 letters also in a narrow window */
    char *text = malloc(most + 1);     /* 2026-12-26: was con.cols + 1, too little below 65 columns */
    const char *title = page.title[0] ? page.title : "";
    int length;
    con_fill(0, 1, con.cols, 1, ' ', a);
    con_text(1, 1, "\u{25C4}", visit_can(-1) ? attr[C_STATUS_KEY] : a);
    con_text(3, 1, "\u{25BA}", visit_can(1) ? attr[C_STATUS_KEY] : a);
    if (text) {
        con_field(5, 1, con.cols - 6, now.url[0] ? url_short(text, now.url, most) : "", ATTR(WHITE, BLACK));
        free(text);
    }
    con_fill(0, 2, con.cols, 1, '\u{2500}', attr[C_FRAME]);
    title = visit_shows_source() ? "HTML of the page" : title;
    length = strlen(title);
    length = length < con.cols - 8 ? length : con.cols - 8;
    if (length > 0) {
        int col = (con.cols - length) / 2;
        con_put(col - 1, 2, ' ', attr[C_FRAME]);
        con_field(col, 2, length, title, ATTR(WHITE, BACK));
        con_put(col + length, 2, ' ', attr[C_FRAME]);
    }
    first_row = 3;
    rows = con.rows - 1 - first_row;
}

void show_all(void)
{
    con_cursor(0, 0, CURSOR_HIDDEN);
    menu_bar(-1);
    show_head();
    show_page();
    show_status();
}

static char message_text[161];         /* status() has said this */

void status(const char *text)
{
    strlcpy(message_text, text, sizeof(message_text));
    show_status();
}

void show_status(void)
{
    static const char *const hints[] = { "F1", "Help", "Tab", "Links", "Enter", "Go", "Backspace", "Back", "Ctrl+L", "Address", "F10", "Menu", NULL };
    int row = con.rows - 1;
    int most = con.cols - 2 > 60 ? con.cols - 2 : 60;
    char *text = malloc(URL_MOST + most + 2);
    char part[PART_MOST];
    int col = 1;
    con_fill(0, row, con.cols, 1, ' ', attr[C_STATUS]);
    if (text == NULL) {
        return;
    }
    if (message_text[0] || say[0]) {
        con_field(1, row, con.cols - 2, message_text[0] ? message_text : say, attr[C_STATUS]);
    } else if (chosen_kind() >= 0 && chosen_kind() <= SPOT_PICTURE) {
        char *shown = text + URL_MOST;
        visit_target(chosen, text, part);
        if (url_kind(text) == URL_BAD) {
            strlcpy(shown, text, 61);
        } else {
            url_short(shown, text, most);
        }
        con_field(1, row, con.cols - 2, shown, attr[C_STATUS]);
    } else if (is_field(chosen)) {
        con_field(1, row, con.cols - 2, spot_long(&page, chosen) ? "Write. Enter begins a new line, Tab goes on"
            : "Write. Enter sends the form, Tab goes on", attr[C_STATUS]);
    } else {
        for (int i = 0; hints[i] && col + strlen(hints[i]) + strlen(hints[i + 1]) < con.cols - 8; i += 2) {
            col = con_text(col, row, hints[i], attr[C_STATUS_KEY]);
            col = con_text(col + 1, row, hints[i + 1], attr[C_STATUS]) + 2;
        }
        if (page.count > rows) {
            int most = page.count - rows;
            con_printf(con.cols - 5, row, attr[C_STATUS], "%3d%%", (top < most ? top : most) * 100 / most);
        }
    }
    free(text);
}

/* --- spots --- */

void show_field(void)
{
    struct spot *s = is_field(chosen) ? &page.spots[chosen] : NULL;
    if (s && s->line >= top && s->line < top + rows) {
        con_cursor(1 + s->col + 1 + field_at - field_first, first_row + s->line - top, CURSOR_LINE);
    } else {
        con_cursor(0, 0, CURSOR_HIDDEN);
    }
}

void show_choice(int spot)
{
    int old = chosen;
    int line;
    chosen = spot;
    if (spot >= 0) {
        line = page.spots[spot].line;
        if (line < top || line >= top + rows) {
            show_scroll(line - rows / 3);
        }
    }
    for (int i = 0; i < 2; i++) {      /* a link may go on for some lines */
        int n = i ? spot : old;
        if (n >= 0 && n < page.spot_count) {
            for (line = page.spots[n].line; line < page.count && line < page.spots[n].line + 9; line++) {
                if (line >= top && line < top + rows) {
                    show_line(line - top);
                }
            }
        }
    }
    show_field();
    show_status();
}

int spot_at(int col, int row)
{
    int line = top + row - first_row;
    int at = 1;
    int spot = -1;
    if (row < first_row || row >= first_row + rows || line >= page.count) {
        return -1;
    }
    for (int k = page.lines[line].start; k < page_end(&page, line); k++) {
        int c = page.text[k];
        if (c >= 0) {
            if (at++ == col) {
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
