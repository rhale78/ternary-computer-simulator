/* dialog.c - questions in the middle of the screen. When the window changes its size while one is open, everything
   behind it is painted again, and then the question. */
#include "files.h"

#define MOST_BUTTONS 3

struct box {
    int col;
    int row;
    int width;
    int height;
    int side;                          /* columns between the border and the text, with the border */
    int action;                        /* the row of the buttons or of the field */
    int gap;                           /* columns between two buttons */
};

/* How much of the text goes into a line of this width: up to the end of its line, or to a space. */
static int line_length(const char *text, int width)
{
    int length = strcspn(text, "\n");
    if (length <= width) {
        return length;
    }
    for (int i = width; i > 0; i--) {
        if (text[i] == ' ') {
            return i;
        }
    }
    return width;
}

static const char *next_line(const char *text, int length)
{
    text += length;
    return *text == '\n' || *text == ' ' ? text + 1 : text;
}

/* The width of the text when no line is broken, at least `width`. */
static int text_width(const char *text, int width)
{
    while (*text) {
        int length = strcspn(text, "\n");
        width = length > width ? length : width;
        text = next_line(text, length);
    }
    return width;
}

static int text_lines(const char *text, int width)
{
    int lines = 0;
    while (*text) {
        text = next_line(text, line_length(text, width));
        lines++;
    }
    return lines;
}

/* Paints the box with its text, and leaves a row for a field or for buttons. In a small window the empty space
   goes first and then the end of the text, but never that row. */
static void paint_box(struct box *b, const char *title, const char *text, int least)
{
    int width = text_width(text, least);
    int empty = 1;                     /* rows above the text and below it */
    int lines;
    b->side = width + 6 <= con.cols ? 3 : 1;
    b->width = width + 2 * b->side < con.cols ? width + 2 * b->side : con.cols;
    width = b->width - 2 * b->side;
    lines = text_lines(text, width);
    if (lines + 5 > con.rows) {
        empty = 0;
        lines = lines + 3 > con.rows ? con.rows - 3 : lines;
        lines = lines < 1 ? 1 : lines;
    }
    b->height = lines + 3 + 2 * empty;
    b->col = (con.cols - b->width) / 2;
    b->row = con.rows > b->height ? (con.rows - b->height) / 2 : 0;
    b->action = b->row + b->height - 2;
    con_paint(b->col + 2, b->row + 1, b->width, b->height, ATTR(GREY, BLACK));
    con_fill(b->col, b->row, b->width, b->height, ' ', A_BOX);
    con_box(b->col, b->row, b->width, b->height, BOX_SINGLE, A_BOX);
    con_printf(b->col + (b->width - strlen(title)) / 2 - 1, b->row, A_BOX, " %s ", title);
    for (int i = 0; i < lines; i++) {
        int length = line_length(text, width);
        con_printf(b->col + b->side, b->row + 1 + empty + i, A_BOX, "%.*s", length, text);
        text = next_line(text, length);
    }
}

/* "&Yes|&No": paints the buttons and notes where each one begins. Returns how many there are. In a narrow window
   they stand side by side without arrows. */
static int paint_buttons(struct box *b, const char *text, int focus, int *cols, int *keys)
{
    int count = 1;
    int letters = 0;
    int edge = 2;                      /* columns on each side of a word */
    int col;
    for (const char *p = text; *p; p++) {
        count += *p == '|';
        letters += *p != '|' && *p != '&';
    }
    b->gap = 2;
    if (letters + 2 * edge * count + b->gap * (count - 1) > b->width - 2) {
        edge = 1;
        b->gap = 0;
    }
    col = b->col + (b->width - letters - 2 * edge * count - b->gap * (count - 1)) / 2;
    count = 0;
    while (*text && count < MOST_BUTTONS) {
        int attr = count == focus ? A_BUTTON : A_BOX;
        cols[count] = col;
        col = con_text(col, b->action, edge > 1 ? "< " : " ", attr);
        while (*text && *text != '|') {
            int a = attr;
            if (*text == '&') {
                text++;
                a = count == focus ? A_BUTTON_KEY : A_BOX_KEY;
                keys[count] = toupper(*text);
            }
            con_put(col++, b->action, *text++, a);
        }
        text += *text == '|';
        col = con_text(col, b->action, edge > 1 ? " >" : " ", attr) + b->gap;
        count++;
    }
    cols[count] = col;
    return count;
}

int ask(const char *title, const char *text, const char *buttons, int first)
{
    struct box b;
    int cols[MOST_BUTTONS + 1];
    int keys[MOST_BUTTONS];
    int focus = first;
    int result = -2;
    paint_box(&b, title, text, 24);
    con_cursor(0, 0, CURSOR_HIDDEN);
    while (result == -2) {
        struct event e;
        int count = paint_buttons(&b, buttons, focus, cols, keys);
        next_event(&e);
        if (e.kind == E_RESIZE) {
            paint_all();
            paint_box(&b, title, text, 24);
        }
        for (int i = 0; i < count; i++) {
            if (e.kind == E_KEY && e.code == keys[i]
                || e.kind == E_CLICK && e.row == b.action && e.col >= cols[i] && e.col < cols[i + 1] - b.gap) {
                result = i;
            }
        }
        if (e.kind == E_KEY) {
            switch (e.code) {
            case KEY_ESC:   result = -1; break;
            case KEY_ENTER:
            case KEY_SPACE: result = focus; break;
            case KEY_LEFT:  focus = (focus + count - 1) % count; break;
            case KEY_TAB:
            case KEY_RIGHT: focus = (focus + 1) % count; break;
            }
        }
    }
    paint_all();
    return result;
}

static int edit_key(char *text, int size, int at, struct event *e)
{
    int length = strlen(text);
    switch (e->code) {
    case KEY_LEFT:  return at > 0 ? at - 1 : 0;
    case KEY_RIGHT: return at < length ? at + 1 : at;
    case KEY_HOME:  return 0;
    case KEY_END:   return length;
    case KEY_BACKSPACE:
        if (at > 0) {
            at--;
            memmove(text + at, text + at + 1, length - at);
        }
        return at;
    case KEY_DEL:
        if (at < length) {
            memmove(text + at, text + at + 1, length - at);
        }
        return at;
    }
    if (isprint(e->ch) && !e->ctrl && !e->alt && length < size - 1) {
        memmove(text + at + 1, text + at, length - at + 1);
        text[at++] = e->ch;
    }
    return at;
}

int ask_name(const char *title, const char *text, char *name, int size)
{
    struct box b;
    int at = strlen(name);
    int result = -1;
    paint_box(&b, title, text, 44);
    while (result < 0) {
        struct event e;
        int width = b.width - 2 * b.side;
        int first = at < width ? 0 : at - width + 1;
        con_field(b.col + b.side, b.action, width, name + first, A_FIELD);
        con_cursor(b.col + b.side + at - first, b.action, CURSOR_LINE);
        next_event(&e);
        if (e.kind == E_RESIZE) {
            paint_all();
            paint_box(&b, title, text, 44);
        } else if (e.kind == E_KEY && e.code == KEY_ENTER) {
            result = 1;
        } else if (e.kind == E_KEY && e.code == KEY_ESC) {
            result = 0;
        } else if (e.kind == E_KEY) {
            at = edit_key(name, size, at, &e);
        }
    }
    con_cursor(0, 0, CURSOR_HIDDEN);
    paint_all();
    return result && name[0] != 0;
}

void problem(const char *what, int error)
{
    char text[PATH_MAX + 80];
    snprintf(text, sizeof(text), error == E_DENIED ? "%.60s\n%s: it is write-protected, or a program uses it."
             : "%.60s\n%s.", what, strerror(error));
    ask("Problem", text, "&OK", 0);
}

void busy(const char *text)
{
    con_field(0, con.rows - 1, con.cols, "", A_HINT);
    con_printf(1, con.rows - 1, A_HINT, "%.*s", con.cols - 2, text);
}
