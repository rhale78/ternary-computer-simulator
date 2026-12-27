/* LIFE.C - John Conway's Game of Life, with a third state.

   A cell with three living neighbours comes to life. A living cell with two or three neighbours stays alive,
   all others die. Here a cell is a trit: 1 lives, 0 is empty, and T has just died and fades away.

   Most cells do not change from one generation to the next. So the program keeps the number of living
   neighbours for every cell and corrects it only where something happens. That is about ten times as fast as
   counting eight neighbours for each cell again and again.

   Space stops and goes on, S makes one step, R starts anew, C clears, the mouse gives life, Esc ends. */

#include <conio.h>
#include <dos.h>
#include <graph.h>
#include <stdio.h>
#include <string.h>

#define COLS  81
#define ROWS  52
#define WIDE  (COLS + 2)                /* with a border, so that no cell needs a special case */
#define CELLS (WIDE * (ROWS + 2))
#define SIZE  3                         /* pixels */

trit cell[CELLS];
char near[CELLS];                       /* living neighbours */
trit *born[CELLS];                      /* pointers into cell[]: who comes to life in this step, */
trit *dying[CELLS];                     /* who dies, */
trit *fading[CELLS];                    /* and who died in the step before */
int  generation;

void show(trit *c)
{
    int at = c - cell;
    int color = *c ?? GR_RGB(-9, -10, -2) : GR_RGB(-13, -13, -11) : GR_RGB(-4, 13, -2);
    gr_fill((at % WIDE - 1) * SIZE, (at / WIDE - 1) * SIZE, SIZE - 1, SIZE - 1, color);
}

/* Tells the eight neighbours that this cell came (1) or went (-1). */
void tell(trit *c, int by)
{
    char *n = near + (c - cell);
    n[-WIDE - 1] += by;  n[-WIDE] += by;  n[-WIDE + 1] += by;
    n[-1] += by;                          n[1] += by;
    n[WIDE - 1] += by;   n[WIDE] += by;   n[WIDE + 1] += by;
}

void step(void)
{
    int births = 0;
    int deaths = 0;
    int faded = 0;
    int row;
    int col;
    int i;
    trit *c;
    char *n;

    /* First find out who changes. Nobody may change yet, or the neighbours would see the future. */
    for (row = 1; row <= ROWS; row++) {
        c = cell + row * WIDE + 1;
        n = near + row * WIDE + 1;
        for (col = 0; col < COLS; col++) {
            branch (*c) {
                neg:  if (*n == 3) { born[births++] = c; } else { fading[faded++] = c; }
                zero: if (*n == 3) { born[births++] = c; }
                pos:  if (*n < 2 || *n > 3) { dying[deaths++] = c; }
            }
            c++;
            n++;
        }
    }
    /* Then let it happen. */
    for (i = 0; i < faded; i++) {
        *fading[i] = 0;
        show(fading[i]);
    }
    for (i = 0; i < deaths; i++) {
        *dying[i] = -1;
        tell(dying[i], -1);
        show(dying[i]);
    }
    for (i = 0; i < births; i++) {
        *born[i] = 1;
        tell(born[i], 1);
        show(born[i]);
    }
    generation++;
}

void clear(void)
{
    int i;

    memset(cell, 0, sizeof cell);
    memset(near, 0, sizeof near);
    generation = 0;
    for (i = 1; i <= ROWS; i++) {
        gr_fill(0, (i - 1) * SIZE, GR_WIDTH, SIZE, GR_RGB(-13, -13, -11));
    }
}

void give_life(int col, int row)
{
    trit *c = cell + (row + 1) * WIDE + col + 1;

    if (col >= 0 && col < COLS && row >= 0 && row < ROWS && *c != 1) {
        *c = 1;
        tell(c, 1);
        show(c);
    }
}

void random_start(void)
{
    int i;

    clear();
    for (i = 0; i < COLS * ROWS / 4; i++) {
        give_life((dos_random() % COLS + COLS) % COLS, (dos_random() % ROWS + ROWS) % ROWS);
    }
}

int main(void)
{
    struct mouse mouse;
    int running = 1;

    if (gr_open() < 0) {
        puts("Another program has the graphics. End it first.");
        return 1;
    }
    random_start();
    for (;;) {
        dos_mouse(&mouse);
        if (mouse.buttons) {
            give_life(mouse.px / SIZE, mouse.py / SIZE);
        }
        if (con_keyready() || (!running && !mouse.buttons && (dos_sleep(10), 0))) {
            switch (con_getch()) {
            case ' ': running = !running; break;
            case 's': case 'S': running = 0; step(); break;
            case 'r': case 'R': random_start(); break;
            case 'c': case 'C': clear(); running = 0; break;
            case 27:  gr_close(); return 0;
            }
        }
        if (running) {
            step();
        }
    }
}
