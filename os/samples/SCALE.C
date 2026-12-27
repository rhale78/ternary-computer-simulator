/* SCALE.C - a game with a balance scale.

   You have one weight each of 1, 3, 9, 27 and 81 grams. A stone lies in the left pan. Put weights into
   either pan until the scale is level. Then you know what the stone weighs, and you have written a number in
   balanced ternary: a weight in the right pan is a 1, in the left pan a T, and on the table a 0. */

#include <stdio.h>
#include <stdlib.h>
#include <conio.h>
#include <dos.h>

#define WEIGHTS 5
#define LEFT    -1                      /* beside the stone */
#define TABLE   0
#define RIGHT   1

#define DESK    ATTR(WHITE, DARKGREEN)
#define BRASS   ATTR(YELLOW, DARKGREEN)
#define QUIET   ATTR(LIGHTGREEN, DARKGREEN)

int grams[WEIGHTS] = { 81, 27, 9, 3, 1 };
trit where[WEIGHTS];
int stone;
int moves;

/* What the right pan holds more than the left pan. */
int difference(void)
{
    int sum = -stone;
    int i;

    for (i = 0; i < WEIGHTS; i++) {
        sum += where[i] * grams[i];
    }
    return sum;
}

void draw_pan(int col, int row, int side)
{
    int i;
    int at = col - 9;

    con_text(col - 11, row, "\\_____________________/", BRASS);
    if (side == LEFT) {
        at = con_text(at, row - 1, "(stone)", ATTR(CREAM, DARKGREEN)) + 1;
    }
    for (i = 0; i < WEIGHTS; i++) {
        if (where[i] == side) {
            at += con_printf(at, row - 1, ATTR(BLACK, YELLOW), "%d", grams[i]) - at + 1;
        }
    }
}

void draw(void)
{
    trit lean = difference() <=> 0;     /* which side goes down */
    int i;

    con_fill(0, 0, con.cols, con.rows, ' ', DESK);
    con_text(2, 1, "THE SCALE", BRASS);
    con_text(2, 2, "Find out what the stone weighs.", DESK);

    /* The beam has three positions, like a trit. */
    for (i = -26; i <= 26; i++) {
        con_put(40 + i, 9 + (i * lean + 13 * (i * lean <=> 0)) / 27, 0x2550, BRASS);
    }
    con_put(40, 9, 0x25B2, BRASS);
    for (i = 10; i < 17; i++) {
        con_put(40, i, 0x2551, BRASS);
    }
    con_text(34, 17, "=============", BRASS);
    draw_pan(14, 13 - lean, LEFT);
    draw_pan(66, 13 + lean, RIGHT);

    con_text(2, 20, "On the table:", QUIET);
    for (i = 0; i < WEIGHTS; i++) {
        con_printf(17 + 7 * i, 20, where[i] ? QUIET : ATTR(BLACK, YELLOW), where[i] ? "  -  " : " %2d g", grams[i]);
        con_printf(17 + 7 * i, 21, QUIET, "key %d", i + 1);
    }
    con_text(2, 23, "1-5 moves a weight: table, right pan, left pan.   N new stone   Esc ends", QUIET);
}

void solved(void)
{
    int i;
    int col;

    con_printf(2, 4, BRASS, "Level after %d moves! The stone weighs %d g, and in ternary you wrote:", moves, stone);
    col = 2;
    for (i = 0; i < WEIGHTS; i++) {
        con_printf(col, 5, DESK, " %c ", where[i] ?? 'T' : '0' : '1');
        con_printf(col, 6, QUIET, "%2d", grams[i]);
        col += 4;
    }
    dos_beep(880, 80);
    dos_beep(1320, 160);
}

void new_stone(void)
{
    int i;

    stone = 1 + rand() % 121;           /* 121 = 81 + 27 + 9 + 3 + 1 */
    moves = 0;
    for (i = 0; i < WEIGHTS; i++) {
        where[i] = TABLE;
    }
}

int main(void)
{
    int key;

    con_open();
    con_cursor(0, 0, CURSOR_HIDDEN);
    srand(dos_random());
    new_stone();
    for (;;) {
        draw();
        if (difference() == 0) {
            solved();
        }
        key = con_getch();
        if (key == 27) {
            break;
        }
        if (key == 'n' || key == 'N') {
            new_stone();
        }
        if (key >= '1' && key <= '5') {
            where[key - '1'] = where[key - '1'] ^ 1;    /* 0, 1, -1, 0 ...: SUM turns a trit in a circle */
            moves++;
        }
    }
    con_close();
    return 0;
}
