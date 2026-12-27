/* MAZE.C - digs a maze and finds the way out.

   Digging: go to a neighbour that nobody has visited, in a random direction. At a dead end go back until
   there is one again. The way back is kept on a stack.
   Searching: flood the maze from the entrance like water. Every cell remembers where its water came from, so
   the way back from the exit is the shortest path.

   Any key makes a new maze, Esc ends. */

#include <conio.h>
#include <dos.h>
#include <stdlib.h>
#include <string.h>

#define MAX  2000                       /* cells */
#define WALL ATTR(DARKCYAN, DARKBLUE)

int  wide;                              /* cells per row. A cell is two columns wide on the screen */
int  high;
char from[MAX];                         /* the direction a cell was entered from, 9 when not visited */
char open[MAX][4];                      /* is there a way to the right, down, left, up? */
int  stack[MAX];

char dx[4] = { 1, 0, -1, 0 };
char dy[4] = { 0, 1, 0, -1 };

/* Paints a cell and the gap towards direction d (or no gap when d is negative). */
void paint(int cell, int d, int color)
{
    int col = 2 + 4 * (cell % wide);
    int row = 1 + 2 * (cell / wide);

    con_paint(col, row, 2, 1, ATTR(WHITE, color));
    if (d >= 0) {
        con_paint(col + 2 * dx[d], row + dy[d], 2, 1, ATTR(WHITE, color));
    }
}

int neighbour(int cell, int d)
{
    int x = cell % wide + dx[d];
    int y = cell / wide + dy[d];

    if (x < 0 || y < 0 || x >= wide || y >= high) {
        return -1;
    }
    return y * wide + x;
}

int impatient(void)
{
    return con_keyready();
}

void dig(void)
{
    int depth = 1;
    int cell;
    int next;
    int d;
    int tries;

    con_fill(0, 0, con.cols, con.rows, ' ', ATTR(WHITE, BLACK));
    con_fill(0, 0, 4 * wide + 2, 2 * high + 1, 0x2592, WALL);
    memset(from, 9, sizeof from);
    memset(open, 0, sizeof open);
    stack[0] = 0;
    from[0] = 0;
    paint(0, -1, GREY);
    while (depth > 0) {
        cell = stack[depth - 1];
        d = abs(rand()) % 4;
        for (tries = 0; tries < 4; tries++) {
            next = neighbour(cell, d);
            if (next >= 0 && from[next] == 9) {
                break;
            }
            d = (d + 1) % 4;
        }
        if (tries == 4) {
            depth--;                    /* a dead end */
            continue;
        }
        from[next] = d;
        open[cell][d] = 1;
        open[next][(d + 2) % 4] = 1;
        stack[depth++] = next;
        paint(next, (d + 2) % 4, GREY);
        if (!impatient()) {
            dos_sleep(5);
        }
    }
}

void search(void)
{
    int first = 0;
    int last = 1;
    int cell = 0;
    int next;
    int d;
    int exit = wide * high - 1;

    memset(from, 9, sizeof from);
    from[0] = 0;
    stack[0] = 0;                       /* used as a queue this time */
    while (first < last && cell != exit) {
        cell = stack[first++];
        for (d = 0; d < 4; d++) {
            next = neighbour(cell, d);
            if (open[cell][d] && from[next] == 9) {
                from[next] = d;
                stack[last++] = next;
                paint(next, (d + 2) % 4, DARKGREEN);
            }
        }
        if (!impatient()) {
            dos_sleep(5);
        }
    }
    for (cell = exit; cell != 0; cell = next) {
        d = (from[cell] + 2) % 4;       /* back to where the water came from */
        next = neighbour(cell, d);
        paint(cell, d, ORANGE);
    }
    paint(0, -1, ORANGE);
}

int main(void)
{
    con_open();
    con_cursor(0, 0, CURSOR_HIDDEN);
    srand(dos_random());
    wide = (con.cols - 2) / 4;
    high = (con.rows - 1) / 2;
    do {
        dig();
        search();
    } while (con_getch() != 27);
    con_close();
    return 0;
}
