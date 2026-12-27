/* CARPET.C - a carpet of nine squares, each of them a carpet of nine squares, and so on. It writes the picture file
   CARPET.PIC for VIEW or Paint. In balanced ternary the place of a pixel says it all: a square is a middle one when a
   trit of x and the same trit of y are both 0. */

#include <stdio.h>
#include <sys.h>                        /* the colours */

#define SIZE 243                        /* 3 to the power of 5 */

int colors[5] = { YELLOW, ORANGE, RED, PURPLE, DARKBLUE };

int color_at(int x, int y)
{
    int i;

    for (i = 4; i >= 0; i--) {
        if (__trit(x, i) == 0 && __trit(y, i) == 0) {
            return colors[i];            /* the largest squares have the last colour */
        }
    }
    return WHITE;
}

int main(void)
{
    FILE *f = fopen("CARPET.PIC", "wb");
    char row[SIZE / 3];
    int x;
    int y;

    if (f == NULL) {
        perror("CARPET.PIC");
        return 1;
    }
    fputc('P', f);                      /* six trytes: P I C, version 1, width, height */
    fputc('I', f);
    fputc('C', f);
    fputc(1, f);
    fputc(SIZE, f);
    fputc(SIZE, f);
    for (y = -121; y <= 121; y++) {     /* three pixels in a tryte, the left one in the lowest trits */
        for (x = -121; x <= 121; x += 3) {
            row[(x + 121) / 3] = color_at(x, y) + 27 * color_at(x + 1, y) + 729 * color_at(x + 2, y);
        }
        fwrite(row, 1, sizeof(row), f);
    }
    if (fclose(f) != 0) {
        perror("CARPET.PIC");
        return 1;
    }
    printf("CARPET.PIC is written. Look at it with VIEW CARPET.PIC.\n");
    return 0;
}
