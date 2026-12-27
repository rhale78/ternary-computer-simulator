/* overrun.c - writes one place too many into an array of ten.
   Compile with  CC /B overrun.c  and the program stops at the line; without /B it goes on and damages its neighbour. */
#include <stdio.h>

int main(void)
{
    int a[10];
    int i;

    for (i = 0; i <= 10; i++) {
        a[i] = i * i;
    }
    printf("done, a[9] = %d\n", a[9]);
    return 0;
}
