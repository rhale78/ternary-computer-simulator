/* dialog.c - questions and other boxes in the middle of the screen. While one is open the windows go on, but the
   keys and the mouse belong to the box. */
#include "desk.h"

/* --- labels: & marks the letter that chooses --- */

int put_label(int col, int row, const char *text, int attr, int key_attr)
{
    while (*text) {
        int a = attr;
        if (*text == '&' && text[1]) {
            text++;
            a = key_attr;
        }
        con_put(col++, row, *text++, a);
    }
    return col;
}

int label_key(const char *text)
{
    text = strchr(text, '&');
    return text ? toupper(text[1]) : 0;
}

int label_width(const char *text)
{
    int width = 0;
    while (*text) {
        width += *text++ != '&';
    }
    return width;
}

/* --- a box with buttons --- */

struct box { int col; int row; int width; int height; };

static int open_box(struct box *b, int width, int height, const char *title)
{
    int length = strlen(title);
    b->width = width;
    b->height = height;
    b->col = (COLS - width) / 2;
    b->row = (ROWS - height) / 2;
    if (popup_open(width, height, b->col, b->row) == NULL) {
        return 0;
    }
    give_focus();
    con_fill(b->col, b->row, width, height, ' ', A_BAR);
    con_box(b->col, b->row, width, height, BOX_SINGLE, A_BAR);
    con_printf(b->col + (width - length) / 2 - 1, b->row, A_BAR, " %s ", title);
    return 1;
}

static void close_box(void)
{
    popup_close();
    give_focus();
}

#define MOST_BUTTONS 3
static char button[MOST_BUTTONS][20];
static int button_col[MOST_BUTTONS + 1];
static int button_count;

/* "&Yes|&No" becomes two buttons in the middle of the box. */
static void split_buttons(struct box *b, const char *text)
{
    int width = 0;
    button_count = 0;
    while (*text && button_count < MOST_BUTTONS) {
        int length = strcspn(text, "|");
        strlcpy(button[button_count], text, length + 1);
        text += length + (text[length] == '|');
        button_col[button_count] = width;
        width += label_width(button[button_count++]) + 6;
    }
    button_col[button_count] = width;
    for (int i = 0; i <= button_count; i++) {
        button_col[i] += b->col + (b->width - width + 2) / 2;
    }
}

static void paint_buttons(struct box *b, int focus)
{
    for (int i = 0; i < button_count; i++) {
        int attr = i == focus ? A_BAR_ON : A_BAR;
        int row = b->row + b->height - 2;
        int end;
        con_text(button_col[i], row, "< ", attr);
        end = put_label(button_col[i] + 2, row, button[i], attr, i == focus ? A_BAR_ON_KEY : A_BAR_KEY);
        con_text(end, row, " >", attr);
    }
    popup_changed();
}

static int button_at(struct box *b, struct event *e)
{
    if (e->row != b->row + b->height - 2) {
        return -1;
    }
    for (int i = 0; i < button_count; i++) {
        if (e->col >= button_col[i] && e->col < button_col[i + 1] - 2) {
            return i;
        }
    }
    return -1;
}

int message(const char *title, const char *text, const char *buttons, int first)
{
    struct box b;
    int width = strlen(title) + 8;
    int lines = 0;
    int focus = first;
    int result = -2;
    for (const char *p = text; *p; lines++) {
        int length = strcspn(p, "\n");
        if (length + 6 > width) {
            width = length + 6;
        }
        p += length + (p[length] == '\n');
    }
    if (width < 30) {
        width = 30;
    }
    if (!open_box(&b, width, lines + 5, title)) {
        return -1;
    }
    for (int i = 0; *text; i++) {
        int length = strcspn(text, "\n");
        con_printf(b.col + 3, b.row + 2 + i, A_BAR, "%.*s", length, text);
        text += length + (text[length] == '\n');
    }
    split_buttons(&b, buttons);
    while (result == -2 && !leaving) {
        struct event e;
        paint_buttons(&b, focus);
        next_event(&e);
        if (e.kind == E_DOWN || e.kind == E_DOUBLE) {
            int hit = button_at(&b, &e);
            result = hit >= 0 ? hit : -2;
        } else if (e.kind == E_KEY) {
            switch (e.code) {
            case KEY_ESC:   result = -1; break;
            case KEY_SPACE:
            case KEY_ENTER: result = focus; break;
            case KEY_LEFT:
            case KEY_UP:    focus = (focus + button_count - 1) % button_count; break;
            case KEY_TAB:
            case KEY_RIGHT:
            case KEY_DOWN:  focus = (focus + 1) % button_count; break;
            default:
                for (int i = 0; i < button_count; i++) {
                    if (label_key(button[i]) == e.code) {
                        result = i;
                    }
                }
            }
        }
    }
    close_box();
    return result;
}

/* --- the command line --- */

#define FIELD 50

static void field_key(char *text, int size, int *at, struct event *e)
{
    int length = strlen(text);
    int i = *at;
    switch (e->code) {
    case KEY_LEFT:  i -= i > 0; break;
    case KEY_RIGHT: i += i < length; break;
    case KEY_HOME:  i = 0; break;
    case KEY_END:   i = length; break;
    case KEY_BACKSPACE:
        if (i > 0) {
            i--;
            memmove(text + i, text + i + 1, length - i);
        }
        break;
    case KEY_DEL:
        if (i < length) {
            memmove(text + i, text + i + 1, length - i);
        }
        break;
    default:
        if (isprint(e->ch) && !e->ctrl && length < size - 1) {
            memmove(text + i + 1, text + i, length - i + 1);
            text[i++] = e->ch;
        }
    }
    *at = i;
}

/* Anything the shell understands may be typed here. It gets a window of its own. */
void run_dialog(void)
{
    static char line[162];
    struct box b;
    int fresh = 1;                     /* typing replaces the command of the last time */
    int at = strlen(line);
    int done = 0;
    if (!open_box(&b, FIELD + 6, 9, "Run a command")) {
        return;
    }
    con_text(b.col + 3, b.row + 2, "Command, for example  DIR C:\\SAMPLES", A_BAR);
    split_buttons(&b, "&OK|&Cancel");
    paint_buttons(&b, 0);
    while (!done && !leaving) {
        struct event e;
        int first = at < FIELD ? 0 : at - FIELD + 1;
        con_field(b.col + 3, b.row + 4, FIELD, line + first, A_FIELD);
        if (fresh) {
            con_paint(b.col + 3, b.row + 4, at < FIELD ? at : FIELD, 1, ATTR(BLACK, LIGHTCYAN));
        }
        popup_changed();
        con_cursor(b.col + 3 + at - first, b.row + 4, CURSOR_LINE);
        next_event(&e);
        if (e.kind == E_DOWN || e.kind == E_DOUBLE) {
            int hit = button_at(&b, &e);
            done = hit == 0 ? 1 : hit == 1 ? -1 : 0;
        } else if (e.kind == E_KEY && e.code == KEY_ENTER) {
            done = 1;
        } else if (e.kind == E_KEY && e.code == KEY_ESC) {
            done = -1;
        } else if (e.kind == E_KEY && !e.alt) {
            if (fresh && (isprint(e.ch) || e.code == KEY_BACKSPACE || e.code == KEY_DEL)) {
                line[0] = 0;
                at = 0;
            }
            fresh = 0;
            field_key(line, sizeof(line), &at, &e);
        }
    }
    close_box();
    if (done == 1 && line[strspn(line, " ")]) {
        start_command(line);
    }
}

void about(void)
{
    struct meminfo memory;
    struct procinfo p;
    char text[320];
    int running = 0;
    for (int i = 0; dos_procinfo(i, &p) > 0; i++) {
        running += p.base != 0 && p.state != PROC_ENDED;   /* the two processes of the kernel do not count */
    }
    dos_meminfo(&memory);
    snprintf(text, sizeof(text),
             "DESK, the desktop of TernDOS\n\n"
             "Programs running:  %d\n"
             "Free memory:       %d of %d trytes\n\n"
             "The pattern behind the windows is Pascal's triangle\n"
             "counted in balanced ternary: zeros stay dark.",
             running, memory.free, memory.total);
    message("About DESK", text, "&OK", 0);
}
