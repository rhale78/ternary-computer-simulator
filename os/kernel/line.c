/* line.c - reading a line from the keyboard: insert, delete, cursor keys and history.
 *
 * The line is drawn from the place where the cursor stood when the program asked. A long line continues on
 * the next row. In a window the width can change while somebody types, so places are worked out each time.
 */
#include "kernel.h"

static int row_of(struct console *c, int i) { return c->line_row + (c->line_col + i) / c->cols; }
static int col_of(struct console *c, int i) { return (c->line_col + i) % c->cols; }

/* Makes sure character number i of the line is on the screen, scrolling if it has to. */
static void make_visible(struct console *c, int i)
{
    int below = row_of(c, i) - (c->rows - 1);
    if (below > 0) {
        con_scroll(c, 0, c->rows - 1, below);
        c->line_row -= below;
    }
}

/* Redraws the line from character `from` on, erases `extra` cells behind it and puts the cursor at pos. */
static void redraw(struct console *c, int from, int len, int extra, int pos)
{
    make_visible(c, len);
    for (int i = from; i < len + extra; ) {             /* one row of the screen after the other */
        int col = col_of(c, i);
        int row = row_of(c, i);
        int end = i + c->cols - col;
        if (row >= c->rows) break;
        for (; i < end && i < len + extra; i++) {
            if (row >= 0) put_run(c->page + 2 * (row * STRIDE + col), i < len ? &c->line[i] : " ", 1, c->attr);
            col++;
        }
        if (row >= 0) con_touch(c, row, row);
    }
    con_goto(c, col_of(c, pos), row_of(c, pos));
    con_cursor(c);
}

static char *history_line(struct console *c, int back)
{
    int i = c->hist_next - back;
    if (i < 0) i += HISTORY;
    return c->history + i * (LINEMAX + 1);
}

static int same_line(char *a, char *b)
{
    while (*a && *a == *b) {
        a++;
        b++;
    }
    return *a == *b;
}

static void remember(struct console *c)
{
    if (c->line[0] == 0) return;
    if (c->hist_count && same_line(history_line(c, 1), c->line)) return;
    scopy(history_line(c, 0), c->line, LINEMAX + 1);
    c->hist_next = (c->hist_next + 1) % HISTORY;
    if (c->hist_count < HISTORY) c->hist_count++;
}

/* Edits one line in c->line. Returns its length, E_INTR when the process must end or got Ctrl+C,
   and -99 for Ctrl+Z on an empty line, the end of input. */
static int edit(struct console *c)
{
    char *line = c->line;
    int len = 0, pos = 0, back = 0, overwrite = 0;
    line[0] = 0;
    if (c->col >= c->cols) con_puts(c, "\n");
    c->line_row = c->row;
    c->line_col = c->col;
    for (;;) {
        int cols = c->cols;
        int row = c->row;
        int col = c->col;
        int key = kbd_read(c, 1);
        if (key == E_INTR) return E_INTR;
        if (c->cols == cols && (c->row != row || c->col != col)) {
            /* Another thread has written something meanwhile. The line goes on behind it, and not on top of it. */
            if (c->col >= c->cols) con_puts(c, "\n");
            c->line_row = c->row;
            c->line_col = c->col;
            redraw(c, 0, len, 0, pos);
        }
        int code = KEY_CODE(key);
        int ch = KEY_CHAR(key);
        int old = len;
        int from = pos;
        if (HAS_CTRL(key) && !HAS_ALT(key)) {
            if (code == 'C') return E_INTR;
            if (code == 'Z' && len == 0) return -99;
            continue;
        }
        if (code == KEY_ENTER) break;
        if (code == KEY_BACKSPACE && pos > 0) {
            kcopy(&line[pos - 1], &line[pos], len - pos + 1);
            len--;
            pos--;
            from = pos;
        }
        else if (code == KEY_DEL && pos < len) {
            kcopy(&line[pos], &line[pos + 1], len - pos);
            len--;
        }
        else if (code == KEY_LEFT) { if (pos > 0) pos--; from = len; }
        else if (code == KEY_RIGHT) { if (pos < len) pos++; from = len; }
        else if (code == KEY_HOME) { pos = 0; from = len; }
        else if (code == KEY_END) { pos = len; from = len; }
        else if (code == KEY_INS) {
            overwrite = !overwrite;
            c->shape = overwrite ? 1 : 0;
            con_cursor(c);
        }
        else if (code == KEY_ESC) { len = pos = from = 0; line[0] = 0; }
        else if (code == KEY_UP || code == KEY_DOWN) {
            if (code == KEY_UP && back < c->hist_count) back++;
            else if (code == KEY_DOWN && back > 0) back--;
            if (back) scopy(line, history_line(c, back), LINEMAX + 1);
            else line[0] = 0;
            len = pos = slen(line);
            from = 0;
        }
        else if (ch >= 32) {
            if (overwrite && pos < len) line[pos++] = ch;
            else if (len < LINEMAX - 1) {
                kcopy(&line[pos + 1], &line[pos], len - pos + 1);
                line[pos++] = ch;
                len++;
            }
        }
        else continue;
        redraw(c, from, len, old > len ? old - len : 0, pos);
    }
    if (overwrite) c->shape = 0;
    redraw(c, len, len, 0, len);
    remember(c);
    return len;
}

/* A program that ends before it has read its whole line takes the rest with it. Otherwise the shell would
   read the rest as a command. */
void con_forget_line(struct console *c, int pid)
{
    if (c->line_owner == pid) c->line_pos = c->line_len = 0;
}

/* read() on a console: hands out a line with its \n, in several pieces if the buffer is small. */
int con_readline(struct console *c, char *buf, int n)
{
    if (n <= 0) return 0;
    if (current->background) return kbd_wait_in_vain();     /* before it has taken the line, or the prompt would wait, too */
    while (c->reading && c->reading != current->pid && proc_find(c->reading)) {
        if (sleep_on(&c->reading, 1) < 0) return E_INTR;
    }
    if (c->line_pos == c->line_len) {
        c->reading = current->pid;
        int len = edit(c);
        c->reading = 0;
        wakeup(&c->reading);
        c->line_pos = c->line_len = 0;
        if (len < 0) {
            if (!current->killed) con_puts(c, len == -99 ? "^Z\n" : "^C\n");      /* else it is said at the end */
            return len == -99 ? 0 : E_INTR;
        }
        con_puts(c, "\n");
        c->line[len] = '\n';
        c->line_len = len + 1;
        c->line_owner = this_program->pid;
    }
    int count = c->line_len - c->line_pos;
    if (count > n) count = n;
    kcopy(buf, &c->line[c->line_pos], count);
    c->line_pos += count;
    return count;
}
