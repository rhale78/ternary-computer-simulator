/* sum.c - the program sum.mini, written in Tern C */
#include <stdio.h>

int n;
int total;
int i;
int sq[6];

int main(void)
{
    n = 5;
    while (n > 0) {
        total = total + n;
        n = n - 1;
    }
    printf("%d\n", total);

    i = 0;
    while (i < 6) {
        sq[i] = i * i;
        i = i + 1;
    }
    i = 0;
    while (i < 6) {
        if (sq[i] % 2 == 0) {
            printf("%d\n", sq[i]);
        } else {
            printf("%d\n", 0 - sq[i]);
        }
        i = i + 1;
    }
    printf("%d\n", (2 + 3) * 9);
    return 0;
}
