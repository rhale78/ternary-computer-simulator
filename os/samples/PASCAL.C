/* PASCAL.C - a triangle full of triangles, made with one kind of gate.

   Every pixel is the SUM, modulo 3, of the three pixels above it: left, middle and right. The operator ^ is
   that gate for 18 trits at once, so 14 words hold a whole line of 243 pixels and one line takes a few dozen
   instructions. A binary computer draws a similar picture with XOR, but only in two colours.

   Space starts with a random line, any other key ends. */

#include <conio.h>
#include <dos.h>
#include <graph.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define WORDS 14                        /* 14 * 18 = 252 trits, a little more than a line */

int line[WORDS];
int next[WORDS];

void draw_line(int y)
{
    char *pixel = gr_address(0, y);
    char *end = pixel + GR_WIDTH;
    int *word = line;
    int trits;
    int i;

    while (pixel < end) {
        trits = *word++;
        for (i = 0; i < 18 && pixel < end; i++) {
            *pixel++ = (trits @ 1) ?? GR_RGB(-13, -2, 13) : GR_RGB(-13, -11, -11) : GR_RGB(13, -2, -10);
            trits >>= 1;                /* the lowest trit falls out */
        }
    }
}

void next_line(void)
{
    int i;
    int left;
    int right;

    for (i = 0; i < WORDS; i++) {
        /* Moving a line by one pixel is a shift. The trit that leaves one word enters the next. */
        left  = line[i] << 1;
        right = line[i] >> 1;
        if (i > 0) {
            left += __trit(line[i - 1], 17);
        }
        if (i < WORDS - 1) {
            right += __trit(line[i + 1], 0) * 129140163;    /* 3 to the power of 17: the highest trit */
        }
        next[i] = left ^ line[i] ^ right;
    }
    memcpy(line, next, sizeof line);
}

int main(void)
{
    int y;
    int i;

    if (gr_open() < 0) {
        puts("Another program has the graphics. End it first.");
        return 1;
    }
    memset(line, 0, sizeof line);
    line[6] = 0t10000000000000;         /* one pixel in the middle */
    do {
        for (y = 0; y < GR_HEIGHT; y++) {
            draw_line(y);
            next_line();
        }
        for (i = 0; i < WORDS; i++) {
            line[i] = dos_random() ^ (dos_random() << 9);
        }
    } while (con_getch() == ' ');
    gr_close();
    return 0;
}
