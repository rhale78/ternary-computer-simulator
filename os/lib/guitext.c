/* guitext.c - the windows of gui.h on a text screen. It takes the same records as WIN and draws everything with characters.
   Nothing is drawn when a record comes. Before the program waits, the whole picture is put together in a piece of memory
   and copied to the page, so there is no list of what has changed, and nothing flickers. */
#include <string.h>
#include <stdlib.h>
#include <ctype.h>
#include <dos.h>
#include <conio.h>
#include <gui.h>
#include <guishare.h>

#define STRIDE 80
#define PAGE_ROWS 25
#define MOST_TABS 9

#define A_DESK    ATTR(DARKCYAN, DARKBLUE)
#define A_FACE    ATTR(BLACK, GREY)
#define A_OFF     ATTR(OLIVE, GREY)
#define A_FRAME   ATTR(WHITE, GREY)
#define A_TITLE   ATTR(WHITE, DARKBLUE)
#define A_IDLE    ATTR(BLACK, GREY)
#define A_BAR     ATTR(BLACK, WHITE)
#define A_CHOSEN  ATTR(WHITE, BLUE)
#define A_DIM     ATTR(BLACK, LIGHTBLUE)
#define A_FIELD   ATTR(BLACK, WHITE)
#define A_BUTTON  ATTR(BLACK, LIGHTCYAN)
#define A_FOCUS   ATTR(WHITE, BLUE)

struct control {
    int kind;
    int id;
    int x; int y; int cols; int rows;
    int value;
    int off;
    int count;                         /* rows of a list */
    int top;                           /* first visible row, or letter of a field */
    int caret; int anchor;             /* of a field; between them lies the selection */
    char *text;                        /* of a list: rows with a 0 between them */
    char **row;
    int tabs[MOST_TABS];               /* where the columns begin; negative: where they end */
    char *dots;                        /* a canvas: two colours in each cell, one above the other ... */
    int *letters;                      /* ... and the letter over them, with its colour, or 0 */
};

struct win {
    int used;
    int cols; int rows;
    int x; int y;                      /* of the frame */
    char title[60];
    char *menu;                        /* lines with a 0 between them */
    int menu_lines;
    struct control *controls;
    int count;
    int focus;
};

static const char numbers[] = GUI_NUMBERS;
static struct win wins[GUI_MOST_WINDOWS];
static char order[GUI_MOST_WINDOWS];   /* the numbers of the windows; the last one lies on top */
static int shown;
static int above;                      /* the window with a question: the others wait */
static int open_menu = -1;             /* line of the title of the menu that is open */
static int menu_line;                  /* the chosen one */
static int *picture;                   /* 80 x 25 cells */
static int cursor_col = -1;
static int cursor_row;
static char *clip;                     /* what Ctrl+C has taken */
static char *parts;                    /* of a long text */
static int parts_length;

static int limit_left;                 /* drawing changes nothing outside of these */
static int limit_top;
static int limit_right;
static int limit_bottom;

/* --- events ------------------------------------------------------------------------------------------------------------ */

#define MOST_EVENTS 27
static struct gui_event *events;
static int event_count;

static void post(int kind, int window, int id, int a, int b, const char *text)
{
    struct gui_event *e = &events[event_count];
    if (event_count && kind == GUI_MOUSE && e[-1].kind == GUI_MOUSE && e[-1].id == id && e[-1].window == window
        && text[0] == e[-1].text[0] && text[1] == 0) {
        e--;                           /* only the last place of a movement counts */
    } else if (event_count == MOST_EVENTS) {
        return;
    } else {
        event_count++;
    }
    e->kind = kind;
    e->window = window;
    e->id = id;
    e->a = a;
    e->b = b;
    memset(e->text, 0, sizeof(e->text));
    if (kind == GUI_MOUSE) {
        e->text[0] = text[0];
        e->text[1] = text[1];
    } else {
        strlcpy(e->text, text, sizeof(e->text));
    }
}

/* --- drawing into the picture --------------------------------------------------------------------------------------------- */

static void limit(int x, int y, int cols, int rows)
{
    limit_left = x > 0 ? x : 0;
    limit_top = y > 0 ? y : 0;
    limit_right = x + cols < con.cols ? x + cols : con.cols;
    limit_bottom = y + rows < con.rows ? y + rows : con.rows;
}

static void cell(int x, int y, int c, int attr)
{
    if (x >= limit_left && x < limit_right && y >= limit_top && y < limit_bottom) {
        picture[y * STRIDE + x] = c + 19683 * attr;
    }
}

static void area(int x, int y, int cols, int rows, int c, int attr)
{
    int value = c + 19683 * attr;
    int right = x + cols < limit_right ? x + cols : limit_right;
    int bottom = y + rows < limit_bottom ? y + rows : limit_bottom;
    int *first;
    x = x > limit_left ? x : limit_left;
    y = y > limit_top ? y : limit_top;
    if (x >= right || y >= bottom) {
        return;
    }
    first = picture + y * STRIDE + x;
    for (int i = right - x; i > 0; i--) {
        first[i - 1] = value;
    }
    while (++y < bottom) {
        memcpy(picture + y * STRIDE + x, first, (right - x) * sizeof(int));        /* the rows are alike */
    }
}

static void write_in(int x, int y, int cols, const char *text, int attr)
{
    while (*text && *text != '\t' && cols-- > 0) {
        cell(x++, y, *text++, attr);
    }
}

/* The letter behind & gets a line below. Returns the width. */
static int label(int x, int y, int cols, const char *text, int attr)
{
    int start = x;
    int mark = 0;
    while (*text && x - start < cols) {
        if (*text == '&' && text[1] && !mark) {
            mark = 1;
            text++;
            cell(x++, y, *text++, attr + STYLE_UNDERLINE);
        } else {
            cell(x++, y, *text++, attr);
        }
    }
    return x - start;
}

static int label_width(const char *text)
{
    return strlen(text) - (strchr(text, '&') != NULL);
}

static int label_key(const char *text)
{
    const char *mark = strchr(text, '&');
    return mark ? toupper(mark[1]) : 0;
}

/* --- finding ------------------------------------------------------------------------------------------------------------------ */

static struct win *top_window(void)
{
    return shown ? &wins[order[shown - 1] - 1] : NULL;
}

static struct control *control_of(struct win *w, int id)
{
    for (int i = 0; i < w->count; i++) {
        if (w->controls[i].kind >= 0 && w->controls[i].id == id) {
            return &w->controls[i];
        }
    }
    return NULL;
}

static int takes_keys(struct control *c)
{
    return c->kind >= 0 && !c->off && c->kind != GUI_LABEL && c->kind != GUI_BAR;
}

static void find_focus(struct win *w)
{
    if (w->focus >= 0 && takes_keys(&w->controls[w->focus])) {
        return;
    }
    w->focus = -1;
    for (int i = 0; i < w->count && w->focus < 0; i++) {
        if (takes_keys(&w->controls[i])) {
            w->focus = i;
        }
    }
}

static int inner_top(struct win *w)
{
    return w->y + 1 + (w->menu != NULL);
}

/* A window that is larger than the screen is moved so that the control with the keys can be seen. */
static void bring_into_view(struct win *w)
{
    struct control *c = w->focus >= 0 ? &w->controls[w->focus] : NULL;
    int wide = w->cols + 2;
    int high = w->rows + 2 + (w->menu != NULL);
    int x;
    int y;
    if (c && wide > con.cols) {
        x = w->x + 1 + c->x;
        w->x -= x < 0 ? x : x + c->cols > con.cols ? x + c->cols - con.cols : 0;
        w->x = w->x > 0 ? 0 : w->x;
    }
    if (c && high > con.rows) {
        y = inner_top(w) + c->y;
        w->y -= y < 1 ? y - 1 : y + c->rows > con.rows ? y + c->rows - con.rows : 0;
        w->y = w->y > 0 ? 0 : w->y;
    }
}

static void put_in_the_middle(struct win *w)
{
    int wide = w->cols + 2;
    int high = w->rows + 2 + (w->menu != NULL);
    w->x = wide < con.cols ? (con.cols - wide) / 2 : 0;
    w->y = high < con.rows ? (con.rows - high) / 2 : 0;
}

/* --- painting ------------------------------------------------------------------------------------------------------------------ */

static void draw_list(struct control *c, int x, int y, int has_focus)
{
    int thumb = c->count > c->rows ? c->top * (c->rows - 1) / (c->count - c->rows) : -1;
    for (int i = 0; i < c->rows; i++) {
        int row = c->top + i;
        int attr = row == c->value && c->value >= 0 ? has_focus ? A_CHOSEN : A_DIM : A_FIELD;
        area(x, y + i, c->cols - 1, 1, ' ', attr);
        cell(x + c->cols - 1, y + i, thumb == i ? 0x2588 : 0x2591, A_FACE);
        if (row < c->count) {
            const char *text = c->row[row];
            int at = 0;
            int column = 0;
            for (;;) {
                int length = strcspn(text, "\t");
                if (at < 0) {
                    at = -at - length;
                }
                write_in(x + at, y + i, c->cols - 1 - at, text, attr);
                text += length;
                if (*text == 0 || column == MOST_TABS) {
                    break;
                }
                text++;
                at = c->tabs[column++];
            }
        }
    }
}

static void draw_field(struct control *c, int x, int y, int has_focus)
{
    int first = c->caret < c->anchor ? c->caret : c->anchor;
    int last = c->caret < c->anchor ? c->anchor : c->caret;
    int length = strlen(c->text);
    c->top = !has_focus ? 0 : c->caret < c->top ? c->caret : c->caret > c->top + c->cols - 1 ? c->caret - c->cols + 1 : c->top;
    for (int i = 0; i < c->cols; i++) {
        int at = c->top + i;
        int attr = c->off ? A_OFF : has_focus && at >= first && at < last ? A_CHOSEN : A_FIELD;
        cell(x + i, y, at < length ? c->text[at] : ' ', attr);
    }
    if (has_focus && open_menu < 0) {
        cursor_col = x + c->caret - c->top;
        cursor_row = y;
    }
}

static void draw_canvas(struct control *c, int x, int y)
{
    char *dots = c->dots;
    int *letter = c->letters;
    if (dots == NULL) {
        return;
    }
    /* 2027-01-01: each cell went through cell(), which compares it with all four edges. Now the edges are cut first. */
    int from = x < limit_left ? limit_left - x : 0;
    int to = x + c->cols > limit_right ? limit_right - x : c->cols;
    for (int j = 0; j < c->rows && y + j < limit_bottom; j++) {
        int *out = picture + (y + j) * STRIDE + x + from;
        int *in = letter + from;
        char *pair = dots + 2 * from;
        for (int i = y + j < limit_top ? to : from; i < to; i++) {
            int up = *pair++;
            int down = *pair++;
            int there = *in++;
            if (there) {
                *out++ = (char)there + 19683 * ATTR((there + 9841) / 19683, up);
            } else if (up == down) {
                *out++ = ' ' + 19683 * ATTR(WHITE, up);
            } else {
                *out++ = 0x2580 + 19683 * ATTR(up, down);
            }
        }
        dots += 2 * c->cols;
        letter += c->cols;
    }
}

static void draw_control(struct win *w, struct control *c, int has_focus)
{
    int x = w->x + 1 + c->x;
    int y = inner_top(w) + c->y;
    int ink = c->off ? A_OFF : A_FACE;
    int filled;
    const char *line;
    switch (c->kind) {
    case GUI_LABEL:
        line = c->text;
        for (int i = 0; i < c->rows && line; i++) {
            char part[81];
            int length = strcspn(line, "\n");
            strlcpy(part, line, length < 80 ? length + 1 : 81);
            label(x, y + i, c->cols, part, ink);
            line = line[length] ? line + length + 1 : NULL;
        }
        break;
    case GUI_BUTTON:
        ink = c->off ? A_OFF : has_focus ? A_FOCUS : A_BUTTON;
        area(x, y, c->cols, c->rows, ' ', ink);
        cell(x, y + c->rows / 2, has_focus ? 0x25BA : '[', ink);
        cell(x + c->cols - 1, y + c->rows / 2, has_focus ? 0x25C4 : ']', ink);
        label(x + (c->cols - label_width(c->text)) / 2, y + c->rows / 2, c->cols, c->text, ink);
        break;
    case GUI_CHECK:
    case GUI_CHOICE:
        write_in(x, y, 3, c->kind == GUI_CHECK ? "[ ]" : "( )", ink);
        if (c->value) {
            cell(x + 1, y, c->kind == GUI_CHECK ? 'x' : 0x2022, ink);
        }
        label(x + 4, y, c->cols - 4, c->text, has_focus ? A_FOCUS : ink);
        break;
    case GUI_FIELD:
        draw_field(c, x, y, has_focus);
        break;
    case GUI_LIST:
        draw_list(c, x, y, has_focus);
        break;
    case GUI_CANVAS:
        draw_canvas(c, x, y);
        break;
    case GUI_BAR:
        filled = c->value * c->cols / 100;
        area(x, y, filled, c->rows, 0x2588, ATTR(DARKBLUE, WHITE));
        area(x + filled, y, c->cols - filled, c->rows, 0x2591, ATTR(DARKBLUE, WHITE));
        break;
    }
}

static const char *next_line(const char *line)
{
    return line + strlen(line) + 1;
}

static const char *line_of(struct win *w, int number)
{
    const char *line = w->menu;
    while (number-- > 0) {
        line = next_line(line);
    }
    return line;
}

static int is_title(const char *line)
{
    return *line != ' ';
}

/* The key of an entry: the letter behind &, else its first one */
static int entry_key(const char *line)
{
    line += *line == ' ';
    return strchr(line, '&') ? label_key(line) : toupper(*line);
}

static void draw_entry(int x, int y, int cols, const char *line, int attr)
{
    char name[60];
    const char *keys = strchr(line, '\t');
    char *mark;
    strlcpy(name, line + 1, sizeof(name));
    mark = strchr(name, '\t');
    if (mark) {
        *mark = 0;
    }
    area(x, y, cols, 1, ' ', attr);
    label(x + 1, y, cols - 1, name, attr);
    if (keys) {
        write_in(x + cols - 1 - strlen(keys + 1), y, cols, keys + 1, attr);
    }
}

/* Where the open menu lies: its first line, how many, and its frame */
static int measure_menu(struct win *w, int *x, int *cols)
{
    int count = 0;
    *x = w->x + 1;
    *cols = 12;
    const char *line = w->menu;
    for (int i = 0; i < open_menu; i++, line = next_line(line)) {
        *x += is_title(line) ? label_width(line) + 2 : 0;
    }
    line = next_line(line);
    for (; open_menu + 1 + count < w->menu_lines && !is_title(line); line = next_line(line)) {
        int wide = strlen(line) + (strchr(line, '\t') ? 5 : 3);
        *cols = wide > *cols ? wide : *cols;
        count++;
    }
    if (*x + *cols > con.cols) {
        *x = con.cols - *cols;
    }
    return count;
}

static void frame(int x, int y, int cols, int rows, int attr)
{
    for (int i = 1; i < cols - 1; i++) {
        cell(x + i, y, 0x2500, attr);
        cell(x + i, y + rows - 1, 0x2500, attr);
    }
    for (int i = 1; i < rows - 1; i++) {
        cell(x, y + i, 0x2502, attr);
        cell(x + cols - 1, y + i, 0x2502, attr);
    }
    cell(x, y, 0x250C, attr);
    cell(x + cols - 1, y, 0x2510, attr);
    cell(x, y + rows - 1, 0x2514, attr);
    cell(x + cols - 1, y + rows - 1, 0x2518, attr);
}

static void draw_menu(struct win *w)
{
    int x = w->x + 1;
    int y = w->y + 1;
    int cols;
    int count;
    area(x, y, w->cols, 1, ' ', A_BAR);
    const char *line = w->menu;
    for (int i = 0; i < w->menu_lines; i++, line = next_line(line)) {
        if (is_title(line)) {
            int attr = i == open_menu && w == top_window() ? A_CHOSEN : A_BAR;
            int wide = label_width(line) + 2;
            area(x, y, wide, 1, ' ', attr);
            label(x + 1, y, wide, line, attr);
            if (strchr(line, '&') == NULL) {
                cell(x + 1, y, *line, attr + STYLE_UNDERLINE);
            }
            x += wide;
        }
    }
    if (open_menu < 0 || w != top_window()) {
        return;
    }
    limit(0, 0, con.cols, con.rows);
    count = measure_menu(w, &x, &cols);
    area(x, y + 1, cols, count + 2, ' ', A_BAR);
    frame(x, y + 1, cols, count + 2, A_BAR);
    line = line_of(w, open_menu + 1);
    for (int i = 0; i < count; i++, line = next_line(line)) {
        if (line[1] == '-') {
            area(x + 1, y + 2 + i, cols - 2, 1, 0x2500, A_BAR);
        } else {
            draw_entry(x + 1, y + 2 + i, cols - 2, line, open_menu + 1 + i == menu_line ? A_CHOSEN : A_BAR);
        }
    }
}

static void draw_window(struct win *w)
{
    int on_top = w == top_window();
    int high = w->rows + 2 + (w->menu != NULL);
    int attr = on_top ? A_TITLE : A_IDLE;
    int length = strlen(w->title);
    limit(0, 0, con.cols, con.rows);
    area(w->x, w->y, w->cols + 2, high, ' ', A_FACE);
    frame(w->x, w->y, w->cols + 2, high, A_FRAME);
    area(w->x + 1, w->y, w->cols, 1, ' ', attr);
    write_in(w->x + 1 + (length < w->cols - 8 ? (w->cols - length) / 2 : 1), w->y, w->cols - 5, w->title, attr);
    write_in(w->x + w->cols - 3, w->y, 3, "[x]", attr);
    limit(w->x + 1, inner_top(w), w->cols, w->rows);
    for (int i = 0; i < w->count; i++) {
        draw_control(w, &w->controls[i], on_top && i == w->focus);
    }
    if (w->menu) {
        limit(w->x + 1, w->y + 1, w->cols, 1);
        draw_menu(w);
    }
}

static int stale;                          /* something is not on the screen yet: drawing all takes long */

void __guitext_draw(void)
{
    int had_cursor = cursor_col >= 0;
    if (shown) {
        bring_into_view(top_window());
    }
    cursor_col = -1;
    limit(0, 0, con.cols, con.rows);
    area(0, 0, con.cols, con.rows, 0x2591, A_DESK);
    for (int i = 0; i < shown; i++) {
        draw_window(&wins[order[i] - 1]);
    }
    for (int y = 0; y < con.rows; y++) {
        if (memcmp(con_cell(0, y), picture + y * STRIDE, 2 * con.cols) != 0) {
            memcpy(con_cell(0, y), picture + y * STRIDE, 2 * con.cols);
        }
    }
    if (cursor_col >= 0 && cursor_col < con.cols && cursor_row < con.rows) {
        con_cursor(cursor_col, cursor_row, CURSOR_LINE);
    } else if (had_cursor) {
        dos_cursor(CURSOR_HIDDEN);
    }
}

/* --- canvases ---------------------------------------------------------------------------------------------------------------- */

/* The left, middle or right pixel of a tryte */
static int pixel_of(int three, int place)
{
    three = place == 0 ? three : three >> (place == 1 ? 3 : 6);
    return three - (three >> 3 << 3);
}

/* Half a cell is a dot of 6 x 7 pixels. */
static void dot(struct control *c, int column, int half, int color)
{
    if (column >= 0 && column < c->cols && half >= 0 && half < 2 * c->rows) {
        int at = (half / 2) * c->cols + column;
        c->dots[2 * at + half % 2] = color;
        c->letters[at] = 0;
    }
}

static int down(int n, int by)         /* divides, always to the lower side */
{
    return n >= 0 ? n / by : -((by - 1 - n) / by);
}

/* All dots whose middle is covered; what is thinner than a dot still gets one. */
static void fill(struct control *c, int x, int y, int width, int height, int color)
{
    int left = down(x + 2, 6);
    int right = down(x + width + 2, 6);
    int top = down(y + 3, 7);
    int bottom = down(y + height + 3, 7);
    if (width <= 0 || height <= 0) {
        return;
    }
    if (right <= left) {
        left = down(x, 6);
        right = left + 1;
    }
    if (bottom <= top) {
        top = down(y, 7);
        bottom = top + 1;
    }
    left = left < 0 ? 0 : left;
    top = top < 0 ? 0 : top;
    right = right > c->cols ? c->cols : right;
    bottom = bottom > 2 * c->rows ? 2 * c->rows : bottom;
    for (int j = top; j < bottom; j++) {
        for (int i = left; i < right; i++) {
            dot(c, i, j, color);
        }
    }
}

static void line(struct control *c, int x1, int y1, int x2, int y2, int color)
{
    int dx;
    int dy;
    int step_x;
    int step_y;
    int error;
    x1 = down(x1, 6);
    x2 = down(x2, 6);
    y1 = down(y1, 7);
    y2 = down(y2, 7);
    dx = abs(x2 - x1);
    dy = abs(y2 - y1);
    step_x = x1 < x2 ? 1 : -1;
    step_y = y1 < y2 ? 1 : -1;
    error = dx - dy;
    for (;;) {
        int twice = 2 * error;
        dot(c, x1, y1, color);
        if (x1 == x2 && y1 == y2) {
            return;
        }
        if (twice > -dy) {
            error -= dy;
            x1 += step_x;
        }
        if (twice < dx) {
            error += dx;
            y1 += step_y;
        }
    }
}

static void circle(struct control *c, int x, int y, int radius, int color)
{
    int size = abs(radius);
    int inside = radius < 0 ? -1 : (size - 4) * (size - 4);
    if (size > 2000) {
        return;
    }
    for (int j = down(y - size, 7); j <= down(y + size, 7); j++) {
        for (int i = down(x - size, 6); i <= down(x + size, 6); i++) {
            int dx = 6 * i + 3 - x;
            int dy = 7 * j + 3 - y;
            int far = dx * dx + dy * dy;
            if (far <= size * size + size && (inside < 0 || far >= inside)) {
                dot(c, i, j, color);
            }
        }
    }
    if (size < 4) {
        dot(c, down(x, 6), down(y, 7), color);
    }
}

/* Of 6 x 7 pixels the one in the middle gives the colour. */
static void dots(struct control *c, int x, int y, int count, const char *from)
{
    if ((y - 3) % 7) {
        return;
    }
    for (int i = down(x + 2, 6); i < down(x + count + 2, 6); i++) {
        int at = 6 * i + 3 - x;
        dot(c, i, down(y, 7), pixel_of(from[at / 3], at % 3));
    }
}

static void letters(struct control *c, int x, int y, const char *text, int color)
{
    int column = down(x + 3, 6);
    int row = down(y + 5, 14);
    if (row < 0 || row >= c->rows) {
        return;
    }
    while (*text) {
        if (column >= 0 && column < c->cols && *text != ' ') {
            c->letters[row * c->cols + column] = *text + 19683 * color;
        }
        column++;
        text++;
    }
}

/* --- records -------------------------------------------------------------------------------------------------------------------- */

static char *copy_of(char *old, const char *text)
{
    free(old);
    return strdup(text);
}

static void drop_control(struct control *c)
{
    free(c->text);
    free(c->row);
    free(c->dots);
    free(c->letters);
    memset(c, 0, sizeof(struct control));
    c->kind = -1;
}

static void close_window(int number)
{
    struct win *w = &wins[number - 1];
    int at = 0;
    if (!w->used) {
        return;
    }
    for (int i = 0; i < w->count; i++) {
        drop_control(&w->controls[i]);
    }
    free(w->controls);
    free(w->menu);
    memset(w, 0, sizeof(struct win));
    while (at < shown && order[at] != number) {
        at++;
    }
    shown--;
    memmove(order + at, order + at + 1, shown - at);
    above = above == number ? 0 : above;
    open_menu = -1;
}

/* A row is a string of its own from now on. The places of the columns come from the widest entries; a column of numbers
   is set to the right. */
static void set_items(struct control *c, char *text)
{
    int widest[MOST_TABS + 1];
    char numeric[MOST_TABS + 1];
    int count = 0;
    int at = 0;
    char **row;
    for (char *p = text; *p; p++) {
        count += *p == '\n' || p[1] == 0;
    }
    count = count > GUI_MOST_ROWS ? GUI_MOST_ROWS : count;
    row = malloc((count + 1) * sizeof(char *));
    if (row == NULL) {
        free(text);
        return;
    }
    free(c->text);
    free(c->row);
    c->text = text;
    c->row = row;
    c->count = count;
    memset(widest, 0, sizeof(widest));
    memset(numeric, 1, sizeof(numeric));
    for (int i = 0; i < count; i++) {
        int length = strcspn(text, "\n");
        int column = 0;
        int width = 0;
        row[i] = text;
        for (int k = 0; k <= length; k++) {
            if (k == length || text[k] == '\t') {
                widest[column] = width > widest[column] ? width : widest[column];
                column += column < MOST_TABS;
                width = 0;
            } else {
                numeric[column] = numeric[column] && (isdigit(text[k]) || strchr("+-.,% ", text[k]));
                width++;
            }
        }
        text += length;
        if (*text) {
            *text++ = 0;
        }
    }
    for (int i = 0; i < MOST_TABS; i++) {
        at += widest[i] + 2;
        c->tabs[i] = numeric[i + 1] && widest[i + 1] ? -(at + widest[i + 1]) : at;
    }
    c->value = c->value >= count ? count - 1 : c->value;
    c->top = c->top > count - c->rows ? count > c->rows ? count - c->rows : 0 : c->top;
}

static void list_show(struct control *c, int row)
{
    c->value = row < 0 ? -1 : row >= c->count ? c->count - 1 : row;
    if (c->value >= 0) {
        c->top = c->value < c->top ? c->value : c->value >= c->top + c->rows ? c->value - c->rows + 1 : c->top;
    }
}

static void set_control(struct win *w, int id, const char *n, const char *text)
{
    struct control *c = control_of(w, id);
    int kind = n[0];
    if (c == NULL && w->count < GUI_MOST_CONTROLS) {
        if (n[3] == 0) {
            return;
        }
        for (int i = 0; i < w->count && c == NULL; i++) {
            c = w->controls[i].kind < 0 ? &w->controls[i] : NULL;
        }
        c = c ? c : &w->controls[w->count++];
        memset(c, 0, sizeof(struct control));
        c->value = kind == GUI_LIST ? -1 : 0;
    } else if (c && c->kind != kind) {
        drop_control(c);
        c->value = kind == GUI_LIST ? -1 : 0;
    }
    if (c == NULL) {
        return;
    }
    if (n[3] == 0) {
        drop_control(c);
        find_focus(w);
        return;
    }
    c->kind = kind;
    c->id = id;
    c->x = n[1];
    c->y = n[2];
    c->cols = n[3];
    c->rows = n[4];
    if (kind == GUI_CANVAS) {
        free(c->dots);
        free(c->letters);
        c->dots = malloc(2 * c->cols * c->rows + 2);
        c->letters = calloc(c->cols * c->rows + 1, sizeof(int));
        if (c->dots == NULL || c->letters == NULL) {
            free(c->dots);
            c->dots = NULL;
        } else {
            memset(c->dots, WHITE, 2 * c->cols * c->rows);
        }
    } else if (kind == GUI_FIELD) {
        if (c->text == NULL) {
            c->text = malloc(GUI_MOST_TEXT + 1);
        }
        strlcpy(c->text, text, GUI_MOST_TEXT + 1);
        c->caret = strlen(c->text);
        c->anchor = 0;
        c->top = 0;
    } else if (kind != GUI_LIST) {
        c->text = copy_of(c->text, text);
    }
    find_focus(w);
}

static void add_part(int flags, const char *text)
{
    int length = strlen(text);
    char *more;
    if (__trit(flags, 0) == 1) {
        free(parts);
        parts = NULL;
        parts_length = 0;
    }
    more = realloc(parts, parts_length + length + 2);
    if (more == NULL) {
        return;
    }
    parts = more;
    strcpy(parts + parts_length, text);
    parts_length += length;
}

static char *whole(void)
{
    char *text = parts;
    parts = NULL;
    return text;
}

static void set_menu(struct win *w, char *text)
{
    int had = w->menu != NULL;
    free(w->menu);
    w->menu = text;
    w->menu_lines = 0;
    for (char *p = text; *p; p++) {
        if (*p == '\n' || p[1] == 0) {
            w->menu_lines++;
        }
        if (*p == '\n') {
            *p = 0;
            if (p[1] == 0) {
                break;
            }
        }
    }
    if (!had) {
        put_in_the_middle(w);
    }
}

static void select_choice(struct win *w, struct control *c)
{
    struct control *first = c;
    while (first > w->controls && first[-1].kind == GUI_CHOICE) {
        first--;
    }
    for (; first < w->controls + w->count && first->kind == GUI_CHOICE; first++) {
        first->value = first == c;
    }
}

static void for_control(struct win *w, struct control *c, int what, const char *n, const char *text)
{
    int value;
    int is_canvas = c->kind == GUI_CANVAS && c->dots != NULL;
    switch (what) {
    case R_TEXT:
        if (c->kind == GUI_FIELD) {
            strlcpy(c->text, text, GUI_MOST_TEXT + 1);
            c->caret = strlen(c->text);
            c->anchor = 0;
            c->top = 0;
        } else if (c->kind != GUI_LIST && c->kind != GUI_CANVAS) {
            c->text = copy_of(c->text, text);
        }
        break;
    case R_VALUE:
        value = n[0] + 19683 * n[1];
        if (c->kind == GUI_LIST) {
            list_show(c, value);
        } else if (c->kind == GUI_CHOICE && value) {
            select_choice(w, c);
        } else {
            c->value = c->kind != GUI_BAR ? value != 0 : value < 0 ? 0 : value > 100 ? 100 : value;
        }
        break;
    case R_FOCUS:
        if (takes_keys(c)) {
            w->focus = c - w->controls;
            c->caret = c->kind == GUI_FIELD ? strlen(c->text) : 0;
            c->anchor = 0;
        }
        break;
    case R_ENABLE:
        c->off = !n[0];
        find_focus(w);
        break;
    case R_CLEAR:
        if (is_canvas) {
            memset(c->dots, n[0], 2 * c->cols * c->rows);
            memset(c->letters, 0, c->cols * c->rows * sizeof(int));
        }
        break;
    case R_LINE:
        if (is_canvas) {
            line(c, n[0], n[1], n[2], n[3], n[4]);
        }
        break;
    case R_FILL:
        if (is_canvas) {
            fill(c, n[0], n[1], n[2], n[3], n[4]);
        }
        break;
    case R_CIRCLE:
        if (is_canvas) {
            circle(c, n[0], n[1], n[2], n[3]);
        }
        break;
    case R_DOTS:
        if (is_canvas) {
            dots(c, n[0], n[1], n[2], text);
        }
        break;
    case R_DRAW:
        if (is_canvas) {
            letters(c, n[0], n[1], text, n[2]);
        }
        break;
    }
}

static void new_window(int number, int cols, int rows, const char *title)
{
    struct win *w = &wins[number - 1];
    close_window(number);
    cols = cols > GUI_GROWS / 2 ? cols - GUI_GROWS : cols;
    w->controls = calloc(GUI_MOST_CONTROLS, sizeof(struct control));
    if (w->controls == NULL) {
        return;
    }
    w->used = 1;
    w->cols = cols < 8 ? 8 : cols;
    w->rows = rows < 1 ? 1 : rows;
    w->focus = -1;
    strlcpy(w->title, title, sizeof(w->title));
    put_in_the_middle(w);
    order[shown++] = number;
}

void __guitext_take(const char *record)
{
    stale = 1;
    int what = record[1];
    int number = record[2];
    const char *n = record + GUI_HEAD;
    const char *text = n + numbers[what];
    struct win *w = &wins[number - 1];
    struct control *c;
    switch (what) {
    case R_WINDOW:
        new_window(number, n[0], n[1], text);
        return;
    case R_CLOSE:
        close_window(number);
        return;
    case R_COPY:
        add_part(n[0], text);
        if (__trit(n[0], 1) == 1) {
            free(clip);
            clip = whole();
        }
        return;
    }
    if (!w->used) {
        return;
    }
    switch (what) {
    case R_TITLE:
        strlcpy(w->title, text, sizeof(w->title));
        break;
    case R_ABOVE:
        above = number;
        break;
    case R_CONTROL:
        set_control(w, record[3], n, text);
        break;
    case R_ITEMS:
    case R_MENU:
        add_part(n[0], text);
        if (__trit(n[0], 1) != 1 || parts == NULL) {
            break;
        }
        if (what == R_MENU) {
            set_menu(w, whole());
            break;
        }
        c = control_of(w, record[3]);
        if (c && c->kind == GUI_LIST) {
            set_items(c, whole());
        }
        break;
    default:
        c = control_of(w, record[3]);
        if (c) {
            for_control(w, c, what, n, text);
        }
    }
}

/* --- using the controls ------------------------------------------------------------------------------------------------------------ */

static void use(struct win *w, int number, struct control *c)
{
    if (c->kind == GUI_BUTTON) {
        post(GUI_CLICK, number, c->id, 0, 0, "");
    } else if (c->kind == GUI_CHECK) {
        c->value = !c->value;
        post(GUI_CHANGE, number, c->id, c->value, 0, "");
    } else if (c->kind == GUI_CHOICE) {
        select_choice(w, c);
        post(GUI_CHANGE, number, c->id, 1, 0, "");
    }
}

static void list_choose(struct control *c, int number, int row)
{
    int before = c->value;
    list_show(c, row < 0 ? 0 : row);
    if (c->value != before) {
        post(GUI_CHANGE, number, c->id, c->value, 0, "");
    }
}

static int list_key(struct control *c, int number, int key)
{
    int letter = KEY_CHAR(key);
    switch (KEY_CODE(key)) {
    case KEY_UP:   list_choose(c, number, c->value - 1); return 1;
    case KEY_DOWN: list_choose(c, number, c->value + 1); return 1;
    case KEY_PGUP: list_choose(c, number, c->value - c->rows + 1); return 1;
    case KEY_PGDN: list_choose(c, number, c->value + c->rows - 1); return 1;
    case KEY_HOME: list_choose(c, number, 0); return 1;
    case KEY_END:  list_choose(c, number, c->count - 1); return 1;
    case KEY_ENTER:
        if (c->value >= 0) {
            post(GUI_TAKEN, number, c->id, c->value, 0, "");
        }
        return 1;
    }
    if (letter <= 32 || HAS_ALT(key) || HAS_CTRL(key)) {
        return 0;
    }
    for (int i = 1; i <= c->count; i++) {
        int row = (c->value + i) % c->count;
        if (toupper(*c->row[row]) == toupper(letter)) {
            list_choose(c, number, row);
            break;
        }
    }
    return 1;
}

static void field_delete(struct control *c)
{
    int first = c->caret < c->anchor ? c->caret : c->anchor;
    int last = c->caret < c->anchor ? c->anchor : c->caret;
    memmove(c->text + first, c->text + last, strlen(c->text) - last + 1);
    c->caret = c->anchor = first;
}

static void field_insert(struct control *c, const char *text)
{
    field_delete(c);
    while (*text >= ' ' && strlen(c->text) < GUI_MOST_TEXT) {
        memmove(c->text + c->caret + 1, c->text + c->caret, strlen(c->text) - c->caret + 1);
        c->text[c->caret++] = *text++;
    }
    c->anchor = c->caret;
}

static int field_clip(struct control *c, int code)
{
    int first = c->caret < c->anchor ? c->caret : c->anchor;
    int length = c->caret + c->anchor - 2 * first;
    if (code == 'A') {
        c->anchor = 0;
        c->caret = strlen(c->text);
    } else if (code == 'V') {
        if (clip) {
            field_insert(c, clip);
        }
    } else if (code == 'C' || code == 'X') {
        if (length) {
            free(clip);
            clip = malloc(length + 1);
            if (clip) {
                strlcpy(clip, c->text + first, length + 1);
                if (code == 'X') {
                    field_delete(c);
                }
            }
        }
    } else {
        return 0;
    }
    return 1;
}

static int field_key(struct control *c, int number, int key)
{
    char before[GUI_MOST_TEXT + 1];
    char typed[2];
    int length = strlen(c->text);
    int moves = 0;
    strcpy(before, c->text);
    if (HAS_CTRL(key) && !HAS_ALT(key)) {
        if (!field_clip(c, KEY_CODE(key))) {
            return 0;
        }
    } else {
        switch (KEY_CODE(key)) {
        case KEY_LEFT:  c->caret -= c->caret > 0; moves = 1; break;
        case KEY_RIGHT: c->caret += c->caret < length; moves = 1; break;
        case KEY_HOME:  c->caret = 0; moves = 1; break;
        case KEY_END:   c->caret = length; moves = 1; break;
        case KEY_BACKSPACE:
            c->anchor -= c->caret == c->anchor && c->anchor > 0;
            field_delete(c);
            break;
        case KEY_DEL:
            c->anchor += c->caret == c->anchor && c->anchor < length;
            field_delete(c);
            break;
        default:
            typed[0] = KEY_CHAR(key);
            typed[1] = 0;
            if (typed[0] < ' ' || HAS_ALT(key)) {
                return 0;
            }
            field_insert(c, typed);
        }
        if (moves && !HAS_SHIFT(key)) {
            c->anchor = c->caret;
        }
    }
    if (strcmp(before, c->text) != 0) {
        post(GUI_CHANGE, number, c->id, 0, 0, c->text);
    }
    return 1;
}

/* --- keys ---------------------------------------------------------------------------------------------------------------------------- */

static int next_control(struct win *w, int step)
{
    int number = w->focus;
    int old = number;
    for (int i = 0; i < w->count; i++) {
        number = (number + step + w->count) % w->count;
        if (takes_keys(&w->controls[number])) {
            struct control *c = &w->controls[number];
            w->focus = number;
            if (c->kind == GUI_FIELD) {
                c->anchor = 0;
                c->caret = strlen(c->text);
            }
            return number != old;
        }
    }
    return 0;
}

static int control_key(struct win *w, int number, int key)
{
    struct control *c = w->focus >= 0 ? &w->controls[w->focus] : NULL;
    int code = KEY_CODE(key);
    int letter = toupper(KEY_CHAR(key));
    int types = c && (c->kind == GUI_FIELD || c->kind == GUI_LIST || c->kind == GUI_CANVAS);       /* letters are for it */
    if (code == KEY_TAB && !HAS_CTRL(key) && !HAS_ALT(key)) {
        /* 2026-12-26: a canvas that is alone hears Tab itself, see control.c of WIN */
        return next_control(w, HAS_SHIFT(key) ? -1 : 1) || c == NULL || c->kind != GUI_CANVAS;
    }
    if (c && (c->kind == GUI_FIELD && field_key(c, number, key) || c->kind == GUI_LIST && list_key(c, number, key))) {
        return 1;
    }
    if (c && !types && !HAS_ALT(key)) {
        if (code == KEY_SPACE || code == KEY_ENTER && c->kind == GUI_BUTTON) {
            use(w, number, c);
            return 1;
        }
        if ((c->kind == GUI_CHOICE || c->kind == GUI_BUTTON) && code >= KEY_LEFT && code <= KEY_DOWN) {
            next_control(w, code == KEY_LEFT || code == KEY_UP ? -1 : 1);
            if (w->controls[w->focus].kind == GUI_CHOICE) {
                use(w, number, &w->controls[w->focus]);
            }
            return 1;
        }
    }
    if (HAS_ALT(key)) {
        letter = toupper(code);
    } else if (types || HAS_CTRL(key)) {
        return 0;
    }
    for (int i = 0; i < w->count && letter > ' '; i++) {
        struct control *this = &w->controls[i];
        if (this->kind < 0 || this->kind > GUI_CHOICE || this->off || label_key(this->text) != letter) {
            continue;
        }
        if (this->kind == GUI_LABEL) {         /* the name of the control that follows */
            w->focus = i;
            next_control(w, 1);
        } else {
            w->focus = i;
            use(w, number, this);
        }
        return 1;
    }
    return 0;
}

/* The next line of the open menu that can be chosen, or the title of the next menu */
static void menu_step(struct win *w, int step)
{
    int x;
    int cols;
    int count = measure_menu(w, &x, &cols);
    int at = menu_line - open_menu - 1;
    for (int i = 0; i < count; i++) {
        at = (at + step + count) % count;
        if (line_of(w, open_menu + 1 + at)[1] != '-') {
            menu_line = open_menu + 1 + at;
            return;
        }
    }
}

static void open_the_menu(struct win *w, int line, int by_key)
{
    open_menu = line;
    menu_line = line;
    if (by_key) {
        menu_step(w, 1);
    }
}

static void next_menu(struct win *w, int step)
{
    int line = open_menu;
    do {
        line = (line + step + w->menu_lines) % w->menu_lines;
    } while (!is_title(line_of(w, line)));
    open_the_menu(w, line, 1);
}

static void menu_taken(int number, int line)
{
    open_menu = -1;
    post(GUI_MENU, number, 0, line, 0, "");
}

static void key_in_menu(struct win *w, int number, int key)
{
    int letter = toupper(KEY_CHAR(key));
    switch (KEY_CODE(key)) {
    case KEY_UP:    menu_step(w, -1); return;
    case KEY_DOWN:  menu_step(w, 1); return;
    case KEY_LEFT:  next_menu(w, -1); return;
    case KEY_RIGHT: next_menu(w, 1); return;
    case KEY_ESC:
    case KEY_F1 + 9:
        open_menu = -1;
        return;
    case KEY_ENTER:
        if (menu_line > open_menu) {
            menu_taken(number, menu_line);
        }
        return;
    }
    for (int i = open_menu + 1; letter > ' ' && i < w->menu_lines && !is_title(line_of(w, i)); i++) {
        if (line_of(w, i)[1] != '-' && entry_key(line_of(w, i)) == letter) {
            menu_taken(number, i);
            return;
        }
    }
}

static int menu_key(struct win *w, int number, int key)
{
    int high = KEY_HIGH(key);
    if (w->menu == NULL) {
        return 0;
    }
    if (high == KEY_F1 + 9) {
        open_the_menu(w, 0, 1);
        return 1;
    }
    for (int i = 0; i < w->menu_lines; i++) {
        const char *line = line_of(w, i);
        const char *keys = strchr(line, '\t');
        if (is_title(line)) {
            if (HAS_ALT(key) && !HAS_CTRL(key) && entry_key(line) == toupper(KEY_CODE(key))) {
                open_the_menu(w, i, 1);
                return 1;
            }
        } else if (keys && __gui_key(keys + 1) == high) {
            menu_taken(number, i);
            return 1;
        }
    }
    return 0;
}

static void take_key(int key)
{
    stale = 1;
    struct win *w = top_window();
    int number = shown ? order[shown - 1] : 0;
    int code = KEY_CODE(key);
    if (w == NULL) {
        return;
    }
    if (open_menu >= 0) {
        key_in_menu(w, number, key);
    } else if (HAS_ALT(key) && (code == KEY_F1 + 3 || code == KEY_F1 + 11)) {
        post(GUI_CLOSE, number, 0, 0, 0, "");
    } else if (code == KEY_F1 + 5 && HAS_ALT(key) && shown > 1 && above == 0) {
        memmove(order + 1, order, shown - 1);          /* the one on top goes to the back */
        order[0] = number;
    } else if (!menu_key(w, number, key) && !control_key(w, number, key)) {
        post(GUI_KEY, number, w->focus >= 0 ? w->controls[w->focus].id : 0, key, 0, "");
    }
}

/* --- the mouse -------------------------------------------------------------------------------------------------------------------------- */

static struct control *held;           /* the button went down on this one */
static int held_bar;                   /* on the scroll bar of the list */
static int moving;                     /* on the title of the window on top: so far from its left end, + 1 */
static int last_row = -1;              /* for double clicks: what was clicked last, and when */
static struct control *last_control;
static int last_time;

static void canvas_mouse(struct win *w, int number, struct control *c, struct mouse *m, int buttons)
{
    char state[2];
    int x = m->col - w->x - 1 - c->x;
    int y = m->row - inner_top(w) - c->y;
    x = x < 0 ? 0 : x >= c->cols ? c->cols - 1 : x;
    y = y < 0 ? 0 : y >= c->rows ? c->rows - 1 : y;
    state[0] = buttons;
    state[1] = m->wheel;
    post(GUI_MOUSE, number, c->id, x * 6 + 3, y * 14 + 7, state);
}

static void list_mouse(struct win *w, int number, struct control *c, struct mouse *m, int pressed)
{
    int row = m->row - inner_top(w) - c->y;
    int now = dos_millis();
    if (held_bar) {
        int most = c->count - c->rows;
        row = row < 0 ? 0 : row >= c->rows ? c->rows - 1 : row;
        c->top = most > 0 && c->rows > 1 ? row * most / (c->rows - 1) : 0;
        return;
    }
    row += c->top;
    if (row < 0 || row >= c->count) {
        return;
    }
    if (pressed && last_control == c && last_row == row && now - last_time < 500) {
        last_control = NULL;
        post(GUI_TAKEN, number, c->id, row, 0, "");
        return;
    }
    if (pressed) {
        last_control = c;
        last_row = row;
        last_time = now;
    }
    list_choose(c, number, row);
}

static struct control *control_at(struct win *w, struct mouse *m)
{
    int x = m->col - w->x - 1;
    int y = m->row - inner_top(w);
    if (x < 0 || y < 0 || x >= w->cols || y >= w->rows) {
        return NULL;
    }
    for (int i = w->count - 1; i >= 0; i--) {
        struct control *c = &w->controls[i];
        if (takes_keys(c) && x >= c->x && x < c->x + c->cols && y >= c->y && y < c->y + c->rows) {
            return c;
        }
    }
    return NULL;
}

/* Title and menu bar. Returns 1 when the press is used up. */
static int press_head(struct win *w, int number, struct mouse *m)
{
    int x = w->x + 1;
    if (m->row == w->y) {
        if (m->col >= w->x + w->cols - 3 && m->col < w->x + w->cols) {
            post(GUI_CLOSE, number, 0, 0, 0, "");
        } else {
            moving = m->col - w->x + 1;
        }
        return 1;
    }
    if (w->menu == NULL || m->row != w->y + 1) {
        return 0;
    }
    for (int i = 0; i < w->menu_lines; i++) {
        const char *line = line_of(w, i);
        if (is_title(line)) {
            int wide = label_width(line) + 2;
            if (m->col >= x && m->col < x + wide) {
                open_the_menu(w, i, 0);
                return 1;
            }
            x += wide;
        }
    }
    return 1;
}

/* A menu is open: the press takes an entry, opens another menu, or closes this one. */
static void press_menu(struct win *w, int number, struct mouse *m)
{
    int x;
    int cols;
    int title = open_menu;
    int count = measure_menu(w, &x, &cols);
    int row = m->row - w->y - 3;
    if (m->row == w->y + 1) {
        open_menu = -1;
        press_head(w, number, m);
        open_menu = open_menu == title ? -1 : open_menu;       /* a second click closes it */
    } else if (m->col > x && m->col < x + cols - 1 && row >= 0 && row < count) {
        if (line_of(w, title + 1 + row)[1] != '-') {
            menu_taken(number, title + 1 + row);
        }
    } else {
        open_menu = -1;
    }
}

static int window_at(struct mouse *m)
{
    for (int i = shown - 1; i >= 0; i--) {
        struct win *w = &wins[order[i] - 1];
        if (m->col >= w->x && m->col < w->x + w->cols + 2 && m->row >= w->y
            && m->row < w->y + w->rows + 2 + (w->menu != NULL)) {
            return i;
        }
    }
    return -1;
}

static void press(struct mouse *m, int buttons)
{
    int at = window_at(m);
    int number;
    struct win *w;
    struct control *c;
    held = NULL;
    held_bar = 0;
    moving = 0;
    if (shown && open_menu >= 0) {
        press_menu(top_window(), order[shown - 1], m);
        return;
    }
    if (at < 0) {
        return;
    }
    number = order[at];
    if (above && number != above) {
        return;                        /* the question wants its answer first */
    }
    w = &wins[number - 1];
    memmove(order + at, order + at + 1, shown - at - 1);
    order[shown - 1] = number;
    if (press_head(w, number, m)) {
        return;
    }
    c = control_at(w, m);
    if (c == NULL) {
        return;
    }
    held = c;
    w->focus = c - w->controls;
    if (c->kind == GUI_CANVAS) {
        canvas_mouse(w, number, c, m, buttons);
    } else if (c->kind == GUI_LIST) {
        held_bar = m->col == w->x + c->x + c->cols;
        list_mouse(w, number, c, m, 1);
    } else if (c->kind == GUI_FIELD) {
        int place = c->top + m->col - w->x - 1 - c->x;
        c->caret = c->anchor = place > strlen(c->text) ? strlen(c->text) : place;
    }
}

static void take_mouse(struct mouse *m)
{
    static int buttons;
    static int col;
    static int row;
    struct win *w = top_window();
    int number = shown ? order[shown - 1] : 0;
    int moved = m->col != col || m->row != row;
    struct control *c;
    if (m->buttons && !buttons) {
        press(m, m->buttons);
    } else if (w && moving && m->buttons) {
        w->x = m->col - moving + 1;
        w->y = m->row < con.rows ? m->row : con.rows - 1;
    } else if (w && held && (moved || m->buttons != buttons)) {
        if (held->kind == GUI_CANVAS) {
            canvas_mouse(w, number, held, m, m->buttons);
        } else if (held->kind == GUI_LIST && m->buttons) {
            list_mouse(w, number, held, m, 0);
        } else if (!m->buttons && held->kind <= GUI_CHOICE && control_at(w, m) == held) {
            use(w, number, held);
        }
    } else if (w && open_menu < 0 && (moved || m->wheel) && !m->buttons && window_at(m) == shown - 1) {
        c = control_at(w, m);
        if (c && c->kind == GUI_CANVAS) {
            canvas_mouse(w, number, c, m, 0);
        } else if (c && c->kind == GUI_LIST && m->wheel) {
            int most = c->count > c->rows ? c->count - c->rows : 0;
            c->top += 3 * m->wheel;
            c->top = c->top < 0 ? 0 : c->top > most ? most : c->top;
        }
    }
    if (!m->buttons) {
        held = NULL;
        moving = 0;
    }
    buttons = m->buttons;
    col = m->col;
    row = m->row;
}

/* --- start, waiting, end ------------------------------------------------------------------------------------------------------- */

int __guitext_start(void)
{
    int result = con_open();
    if (result < 0) {
        return result;
    }
    picture = malloc(STRIDE * PAGE_ROWS * sizeof(int));
    events = malloc(MOST_EVENTS * sizeof(struct gui_event));
    if (picture == NULL || events == NULL) {
        return E_NOMEM;
    }
    dos_breakmode(0);                  /* Ctrl+C copies */
    dos_cursor(CURSOR_HIDDEN);
    return 0;
}

static int something_new(void)
{
    struct coninfo now;
    struct mouse m;
    if (con_mouse(&m)) {
        take_mouse(&m);
        return 1;
    }
    dos_coninfo(&now);
    if (now.cols != con.cols || now.rows != con.rows) {        /* somebody has sized the window that we run in */
        con = now;
        for (int i = 0; i < shown; i++) {
            put_in_the_middle(&wins[order[i] - 1]);
        }
        return 1;
    }
    return 0;
}

int __guitext_wait(struct gui_event *e, int until, int forever)
{
    for (;;) {
        int key;
        while (event_count == 0 && con_keyready()) {
            take_key(con_key());
        }
        if (event_count == 0 && something_new()) {
            stale = 1;
        }
        if (event_count) {
            *e = events[0];
            event_count--;
            memmove(events, events + 1, event_count * sizeof(struct gui_event));
            return 1;
        }
        if (con_keyready()) {
            continue;
        }
        if (__gui_woken) {
            __gui_woken = 0;
            return 0;
        }
        if (stale) {
            stale = 0;
            __guitext_draw();
        }
        if (forever) {
            key = dos_readkey(KEY_OR_MOUSE);
            if (key == E_INTR) {
                return key;
            }
            if (key > 0) {
                take_key(key);
            }
        } else {
            int left = until - dos_millis();
            if (left <= 0) {
                return 0;
            }
            dos_sleep(left < 20 ? left : 20);
        }
    }
}

void __guitext_end(void)
{
    for (int i = 0; i < GUI_MOST_WINDOWS; i++) {
        close_window(i + 1);
    }
    free(picture);
    free(events);
    picture = NULL;
    events = NULL;
    event_count = 0;
    con_close();
    dos_breakmode(1);
}
