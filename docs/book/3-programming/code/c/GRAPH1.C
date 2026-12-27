/* GRAPH1.C - draw in graphics, then read the picture back as text */
#include <stdio.h>
#include <graph.h>

#define ROWS 16
#define COLUMNS 56

int main(void)
{
    int x;
    int y;
    char map[ROWS][COLUMNS + 1];

    gr_open();
    gr_box(10, 8, 101, 61, GR_RED);         /* x, y, width, height: an outline */
    gr_disc(60, 38, 14, GR_RED);            /* a filled circle: centre, radius */
    for (y = 0; y < ROWS; y++) {
        for (x = 0; x < COLUMNS; x++) {
            map[y][x] = gr_get(x * 2 + 10, y * 4 + 8) == GR_RED ? '#' : '.';
        }
        map[y][COLUMNS] = 0;
    }
    gr_close();
    for (y = 0; y < ROWS; y++) {
        puts(map[y]);
    }
    return 0;
}
