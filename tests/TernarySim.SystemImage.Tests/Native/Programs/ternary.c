#include <stdio.h>
/* What only balanced ternary has: trits, masks, inverters, and rounding shifts. */
static void trits(int n, int count)
{
    while (count-- > 0) {
        putchar("T01"[__trit(n, count) + 1]);
    }
    putchar(' ');
}

int main(void)
{
    int samples[] = { 0, 1, -1, 5, -14, 9841, 9842, -193710244, 193710244, 0t1T01T0, 0z1D, 0x1F };
    int n = sizeof samples / sizeof *samples;
    trit carry = 0;
    for (int i = 0; i < n; i++) {
        int v = samples[i];
        trits(v, 18);
        trits(__nti(v), 6);
        trits(__pti(v), 6);
        trits(__cons(v, 0t111T), 6);
        printf("%d %d %d %d\n", v >> 1, v >> 2, __mulh(v, 12345), v @ 0t1T1);
    }
    for (trit a = -1; ; a++) {
        carry += a;
        printf("%d ", carry);
        if (a == 1) break;
    }
    for (int s = -20; s <= 20; s += 5) {
        printf("%d ", 1000 << (s > 13 ? 13 : s < -13 ? -13 : s));
    }
    puts("");
    return 0;
}
