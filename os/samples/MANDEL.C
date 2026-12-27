/* MANDEL.C - the Mandelbrot set, without floating point.

   Numbers are stored as multiples of 1/6561, which is 3 to the power of -8. After a multiplication a shift by
   eight trits puts the point back in place, and in balanced ternary a shift rounds correctly by itself.

   The picture gets sharper in steps of three: first every 27th pixel, then every 9th, every 3rd, and all.

   Arrows move, + and - zoom (always by three), Esc ends. A click zooms in on that place. */

#include <conio.h>
#include <dos.h>
#include <graph.h>
#include <stdio.h>

#define ONE   6561
#define LIMIT 81                        /* how long a point may stay before we call it black */

int left = -2 * ONE - ONE / 5;          /* the corner of the picture */
int top  = -ONE;
int step = 81;                          /* the distance between two pixels: 81, 27, 9, 3 or 1 */

int iterate(int cx, int cy)
{
    int x = 0;
    int y = 0;
    int xx;
    int yy;
    int xy;
    int n;

    for (n = 0; n < LIMIT; n++) {
        if (x > 2 * ONE || x < -2 * ONE || y > 2 * ONE || y < -2 * ONE) {
            break;                      /* gone, and squaring it would not fit a word any more */
        }
        xx = x * x >> 8;
        yy = y * y >> 8;
        if (xx + yy > 4 * ONE) {
            break;
        }
        xy = x * y >> 8;
        x = xx - yy + cx;
        y = xy + xy + cy;
    }
    return n;
}

int color_of(int n)
{
    if (n == LIMIT) {
        return GR_BLACK;
    }
    return gr_hue(108 + 5 * n);
}

struct mouse mouse;

/* 1 when the user wants something else. */
int interrupted(void)
{
    if (con_keyready()) {
        return 1;
    }
    dos_mouse(&mouse);
    return mouse.buttons != 0;
}

void draw(void)
{
    int grid;
    int x;
    int y;

    for (grid = 27; grid > 0; grid /= 3) {
        for (y = 0; y < GR_HEIGHT; y += grid) {
            for (x = 0; x < GR_WIDTH; x += grid) {
                if (grid < 27 && x % (3 * grid) == 0 && y % (3 * grid) == 0) {
                    continue;           /* known from the round before */
                }
                gr_fill(x, y, grid, grid, color_of(iterate(left + x * step, top + y * step)));
            }
            if (interrupted()) {
                return;
            }
        }
    }
}

/* Zooms so that the pixel x, y ends up in the middle. */
void zoom(int x, int y, int new_step)
{
    int cx = left + x * step;
    int cy = top + y * step;

    if (new_step < 1 || new_step > 81) {
        return;
    }
    step = new_step;
    left = cx - GR_WIDTH / 2 * step;
    top = cy - GR_HEIGHT / 2 * step;
}

int main(void)
{
    int key;

    if (gr_open() < 0) {
        puts("Another program has the graphics. End it first.");
        return 1;
    }
    for (;;) {
        draw();
        while (!interrupted()) {
            dos_sleep(20);
        }
        if (mouse.buttons) {
            zoom(mouse.px, mouse.py, step / 3);
            while (mouse.buttons) {     /* wait until the button is up again */
                dos_sleep(20);
                dos_mouse(&mouse);
            }
            continue;
        }
        key = con_key();
        switch (KEY_CODE(key)) {
        case KEY_LEFT:  left -= 60 * step; break;
        case KEY_RIGHT: left += 60 * step; break;
        case KEY_UP:    top -= 40 * step; break;
        case KEY_DOWN:  top += 40 * step; break;
        case KEY_ESC:   gr_close(); return 0;
        default:
            if (KEY_CHAR(key) == '+' || KEY_CHAR(key) == '=') { zoom(GR_WIDTH / 2, GR_HEIGHT / 2, step / 3); }
            if (KEY_CHAR(key) == '-') { zoom(GR_WIDTH / 2, GR_HEIGHT / 2, step * 3); }
        }
    }
}
