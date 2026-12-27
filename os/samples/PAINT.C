/* PAINT.C - draw with the mouse.

   The left button draws, the right one rubs out. Choose one of 27 colours at the bottom: red, green and blue
   are one trit each, off, half or full. 1, 2 and 3 set the size of the brush, C clears, Esc ends. */

#include <conio.h>
#include <dos.h>
#include <graph.h>
#include <stdio.h>

#define PALETTE (GR_HEIGHT - 9)         /* the first line of the colours */

int color_number = 13;                  /* -13 .. 13 */
int size = 1;

int color_of(int number)
{
    /* Each trit becomes the three trits that this part of a pixel has: T is -13, 0 is 0, 1 is 13. */
    return GR_RGB(13 * __trit(number, 2), 13 * __trit(number, 1), 13 * __trit(number, 0));
}

void draw_palette(void)
{
    int i;

    for (i = -13; i <= 13; i++) {
        gr_fill(9 * (i + 13), PALETTE, 9, 9, color_of(i));
    }
    gr_box(9 * (color_number + 13), PALETTE, 9, 9, color_number > 0 ? GR_BLACK : GR_WHITE);
}

void dab(int x, int y, int color)
{
    int left = x - size;
    int top = y - size;
    int width = 2 * size + 1;
    int height = width;

    if (left < 0) { width += left; left = 0; }
    if (top < 0) { height += top; top = 0; }
    if (left + width > GR_WIDTH) { width = GR_WIDTH - left; }
    if (top + height > PALETTE) { height = PALETTE - top; }
    if (width > 0 && height > 0) {
        gr_fill(left, top, width, height, color);
    }
}

/* The mouse jumps when it is fast, so fill the way between two places. */
void stroke(int x1, int y1, int x2, int y2, int color)
{
    int dx = x2 - x1;
    int dy = y2 - y1;
    int steps = (dx < 0 ? -dx : dx) > (dy < 0 ? -dy : dy) ? (dx < 0 ? -dx : dx) : (dy < 0 ? -dy : dy);
    int i;

    for (i = 0; i <= steps; i++) {
        dab(x1 + (steps ? dx * i / steps : 0), y1 + (steps ? dy * i / steps : 0), color);
    }
}

int main(void)
{
    struct mouse now;
    int x = 0;
    int y = 0;
    int down = 0;                       /* was a button down the last time? */

    if (gr_open() < 0) {
        puts("Another program has the graphics. End it first.");
        return 1;
    }
    draw_palette();
    for (;;) {
        dos_mouse(&now);
        if (now.buttons && now.py >= PALETTE && !down) {
            color_number = now.px / 9 - 13;
            draw_palette();
        } else if (now.buttons) {
            if (!down) {
                x = now.px;
                y = now.py;
            }
            stroke(x, y, now.px, now.py, now.buttons % 3 == 1 ? color_of(color_number) : GR_BLACK);
        }
        down = now.buttons != 0;
        x = now.px;
        y = now.py;
        if (con_keyready()) {
            switch (con_getch()) {
            case '1': size = 0; break;
            case '2': size = 1; break;
            case '3': size = 4; break;
            case 'c': case 'C': gr_clear(GR_BLACK); draw_palette(); break;
            case 27:  gr_close(); return 0;
            }
        }
        dos_sleep(10);
    }
}
