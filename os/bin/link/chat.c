/* chat.c - LINK CHAT: above what is typed here, below what the other side types. */
#include "link.h"

#define A_TITLE  ATTR(WHITE, DARKCYAN)
#define A_HINT   ATTR(BLACK, GREY)
#define A_MINE   ATTR(WHITE, BLACK)
#define A_THEIRS ATTR(YELLOW, BLACK)

struct half {
    int top;                               /* first row of text; the title is above it */
    int rows;
    int col;
    int row;
    int attr;
};

static void next_line(struct half *h)
{
    h->col = 0;
    if (++h->row == h->rows) {
        h->row--;
        con_scroll(0, h->top, con.cols, h->rows, 1);
        con_fill(0, h->top + h->row, con.cols, 1, ' ', h->attr);
    }
}

static void show(struct half *h, int c)
{
    if (c == '\n' || c == '\r') {
        next_line(h);
    } else if (c == KEY_BACKSPACE) {
        if (h->col > 0) {
            con_put(--h->col, h->top + h->row, ' ', h->attr);
        }
    } else if (c >= ' ' && c < SAY_ASK) {
        con_put(h->col, h->top + h->row, c, h->attr);
        if (++h->col == con.cols) {
            next_line(h);
        }
    }
}

static void show_cable(int cable)
{
    con_field(0, con.rows - 1, con.cols, cable == CONNECTED ? " Esc ends" :
              cable == LOOPBACK ? " Esc ends    A loopback plug: you are talking to yourself" :
              " Esc ends    Nothing is plugged in: nobody can hear you", A_HINT);
}

int link_chat(void)
{
    struct half mine;
    struct half theirs;
    int middle;
    int cable = 2;
    if (line_cable() == UNPLUGGED) {
        return line_ready("CHAT") ? 0 : 1;
    }
    if (!line_open(0)) {
        return 1;
    }
    con_open();
    middle = (con.rows - 1) / 2;
    mine.top = 1;
    mine.rows = middle - 1;
    theirs.top = middle + 1;
    theirs.rows = con.rows - middle - 2;
    mine.col = mine.row = theirs.col = theirs.row = 0;
    mine.attr = A_MINE;
    theirs.attr = A_THEIRS;
    con_fill(0, 0, con.cols, con.rows, ' ', A_MINE);
    con_field(0, 0, con.cols, " You", A_TITLE);
    con_field(0, middle, con.cols, " The other side", A_TITLE);
    while (1) {
        int found = line_cable();
        if (found != cable) {
            cable = found;
            show_cable(cable);
        }
        while (line_waiting()) {
            show(&theirs, line_get(0));
        }
        con_cursor(mine.col, mine.top + mine.row, CURSOR_LINE);
        if (con_keyready()) {
            int key = con_key();
            int c = KEY_CHAR(key);
            if (key <= 0 || KEY_CODE(key) == KEY_ESC || KEY_CODE(key) == 'C' && HAS_CTRL(key)) {
                break;
            }
            if (c == '\r') {
                c = '\n';
            }
            if (c > 0 && c < SAY_ASK) {
                line_put(c);
                line_push();
                show(&mine, c);
            }
        }
        dos_sleep(TICK);
    }
    con_close();
    return 0;
}
