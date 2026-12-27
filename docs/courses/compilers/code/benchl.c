/* benchl.c - the same as benchc.c, but with local variables */
#include <stdio.h>

int cycles;                         /* the last value of the cycle counter */

void read_cycles(void)
{
    asm("MFS A, CYC\n ST [cycles], A");
}

int main(void)
{
    int start;
    int i;
    int s = 0;
    int t[8];

    read_cycles();
    start = cycles;
    i = 0;
    while (i < 8) {
        t[i] = i * 3 + 1;
        i = i + 1;
    }
    i = 0;
    while (i < 2000) {
        s = s + t[i % 8] * 9 + (i * 3) % 7;
        i = i + 1;
    }
    read_cycles();
    printf("%d\n", s);
    printf("cycles: %d\n", cycles - start);
    return 0;
}
