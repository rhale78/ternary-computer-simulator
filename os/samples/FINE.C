/* FINE.C - fine graphics: 648 x 486 pixels, three in every tryte.

   A window glides over a picture. Only the window itself is copied to its new
   place, and the strips it leaves come back from a copy of the whole picture.
   Any key ends. */

#include <conio.h>
#include <graph.h>
#include <stdio.h>

#define WIDTH  200
#define HEIGHT 120

char picture[GR_FINE_ROW * GR_FINE_HEIGHT];

/* Straight threads from side to side draw curves that nobody drew. */
void draw_picture(void)
{
    int i;

    gr_clear(GR_PEN(-1, -1, 0));
    for (i = 0; i <= 480; i += 10) {
        gr_line(0, i, i * 4 / 3, 485, GR_PEN(1, 0, -1));
        gr_line(647, 485 - i, 647 - i * 4 / 3, 0, GR_PEN(-1, 1, 1));
    }
    for (i = 0; i < 27; i++) {              /* all 27 colours */
        gr_fill(28 + i * 22, 230, 20, 26, i - 13);
    }
}

void draw_window(int x, int y)
{
    int white = GR_PEN(1, 1, 1);

    gr_fill(x, y, WIDTH, HEIGHT, GR_PEN(0, 0, 0));
    gr_box(x, y, WIDTH, HEIGHT, white);
    gr_fill(x + 3, y + 3, WIDTH - 6, 14, GR_PEN(-1, -1, 1));
    gr_print(x + 67, y + 6, "Three trits", white, GR_NONE, NULL);
    gr_print(x + 28, y + 30, "make a pixel. A tryte", white, GR_NONE, NULL);
    gr_print(x + 28, y + 42, "holds three of them.", white, GR_NONE, NULL);
    gr_disc(x + 100, y + 85, 16, GR_PEN(1, 1, -1));
    gr_circle(x + 100, y + 85, 20, white);
}

/* Shows the saved picture again in a part of the screen. */
void uncover(int x, int y, int width, int height)
{
    gr_clip(x, y, width, height);
    gr_draw(0, 0, gr_width, gr_height, picture);
    gr_noclip();
}

int main(void)
{
    int x = 60, y = 40, dx = 3, dy = 2;     /* the window's corner, and a step */

    if (gr_openfine() < 0) {
        puts("Another program has the graphics. End it first.");
        return 1;
    }
    draw_picture();
    gr_save(0, 0, gr_width, gr_height, picture);
    draw_window(x, y);
    while (!con_keyready()) {
        if (x + dx < 0 || x + dx + WIDTH > gr_width) {
            dx = -dx;
        }
        if (y + dy < 0 || y + dy + HEIGHT > gr_height) {
            dy = -dy;
        }
        gr_waitframe();
        gr_copy(x, y, WIDTH, HEIGHT, x + dx, y + dy);
        uncover(dx > 0 ? x : x + WIDTH + dx, y, 3, HEIGHT);
        uncover(x, dy > 0 ? y : y + HEIGHT + dy, WIDTH, 2);
        x += dx;
        y += dy;
    }
    con_getch();
    gr_close();
    return 0;
}
