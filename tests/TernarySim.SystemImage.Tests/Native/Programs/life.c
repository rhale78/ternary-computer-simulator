#include <stdio.h>
#include <string.h>
#define W 12
#define H 8
char now[H][W], then[H][W];

static int neighbours(int r, int c)
{
    int n = 0;
    for (int dr = -1; dr <= 1; dr++) {
        for (int dc = -1; dc <= 1; dc++) {
            if (dr || dc) {
                n += now[(r + dr + H) % H][(c + dc + W) % W];
            }
        }
    }
    return n;
}

int main(void)
{
    now[0][1] = now[1][2] = now[2][0] = now[2][1] = now[2][2] = 1;
    for (int round = 0; round < 10; round++) {
        for (int r = 0; r < H; r++) {
            for (int c = 0; c < W; c++) {
                int n = neighbours(r, c);
                then[r][c] = n == 3 || n == 2 && now[r][c];
            }
        }
        memcpy(now, then, sizeof now);
    }
    for (int r = 0; r < H; r++) {
        for (int c = 0; c < W; c++) {
            putchar(now[r][c] ? '#' : '.');
        }
        putchar('\n');
    }
    return 0;
}
