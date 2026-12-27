/* view.c - F3: looking at a text without changing it. The file is read into memory as a whole; an index holds where
   every line begins, so going back is as fast as going on. */
#include "files.h"

#define LARGEST 200000

static char *text;
static int length;
static int *lines;
static int line_count;
static int top;
static int left;

static int load(const char *path)
{
    struct dirent entry;
    int handle;
    int result = dos_stat(path, &entry);
    if (result < 0) {
        return result;
    }
    length = entry.size < LARGEST ? entry.size : LARGEST;
    text = malloc(length + 1);
    handle = text ? dos_open(path, O_READ) : E_NOMEM;
    if (handle < 0) {
        return handle;
    }
    result = dos_read(handle, text, length);
    dos_close(handle);
    length = result > 0 ? result : 0;
    return result;
}

static int find_lines(void)
{
    line_count = 1;
    for (int i = 0; i < length; i++) {
        line_count += text[i] == '\n';
    }
    lines = malloc(line_count * sizeof(int));
    if (lines == NULL) {
        return E_NOMEM;
    }
    lines[0] = 0;
    for (int i = 0, line = 1; i < length; i++) {
        if (text[i] == '\n') {
            lines[line++] = i + 1;
        }
    }
    return 0;
}

static void paint_line(int row, int line)
{
    int col = -left;
    int at = line < line_count ? lines[line] : length;
    while (at < length && text[at] != '\n' && col < con.cols) {
        int c = text[at++];
        int count = c == '\t' ? 8 - (col + left) % 8 : c != '\r';
        while (count-- > 0) {
            if (col >= 0 && col < con.cols) {
                con_put(col, row, c == '\t' ? ' ' : c < 32 ? '\u{B7}' : c, A_TEXT);
            }
            col++;
        }
    }
    if (col < con.cols) {
        col = col < 0 ? 0 : col;
        con_fill(col, row, con.cols - col, 1, ' ', A_TEXT);
    }
}

static void paint_view(const char *path)
{
    int rows = con.rows - 2;
    int last = top + rows < line_count ? top + rows : line_count;
    con_field(0, 0, con.cols, "", A_HEAD);
    con_text(1, 0, path, A_HEAD);
    if (con.cols > 60) {
        con_printf(con.cols - 22, 0, A_HEAD, "lines %d-%d of %d", top + 1, last, line_count);
    }
    for (int i = 0; i < rows; i++) {
        paint_line(1 + i, top + i);
    }
    hint_paint(" &Esc Back  &PgUp &PgDn &Home &End  &Left &Right for long lines");
}

static void view_loop(const char *path)
{
    struct event e;
    top = 0;
    left = 0;
    do {
        int rows = con.rows - 2;
        paint_view(path);
        next_event(&e);
        if (e.kind == E_WHEEL) {
            top += e.wheel > 0 ? 3 : -3;
        } else if (e.kind == E_KEY) {
            switch (e.code) {
            case KEY_UP:    top--; break;
            case KEY_DOWN:
            case KEY_ENTER: top++; break;
            case KEY_PGUP:  top -= rows - 1; break;
            case KEY_SPACE:
            case KEY_PGDN:  top += rows - 1; break;
            case KEY_HOME:  top = 0; left = 0; break;
            case KEY_END:   top = line_count; break;
            case KEY_LEFT:  left -= left >= 8 ? 8 : left; break;
            case KEY_RIGHT: left += 8; break;
            }
        }
        if (top > line_count - rows) {
            top = line_count - rows;
        }
        if (top < 0) {
            top = 0;
        }
    } while (!ending && !(e.kind == E_KEY && (e.code == KEY_ESC || e.code == KEY_F1 + 2)));
}

void view_file(const char *path)
{
    int result;
    text = NULL;
    lines = NULL;
    result = load(path);
    if (result >= 0) {
        result = find_lines();
    }
    if (result >= 0) {
        view_loop(path);
    }
    free(text);
    free(lines);
    paint_all();
    if (result < 0) {
        problem(path, result);
    }
}
