/* rt.c - the run-time part for programs made by mini: main, print, and the message of a failed index check.
   A program started with any argument (for example  prog time) also says how many cycles mini_main took. */
#include <stdio.h>
#include <stdlib.h>

int mini_main(void);

int cycles;                         /* the last value of the cycle counter */

void read_cycles(void)
{
    asm("MFS A, CYC\n ST [cycles], A");
}

void mini_print(int value)
{
    printf("%d\n", value);
}

void mini_bounds(int line, int index, int size)
{
    printf("line %d: index %d is outside of the array: it has %d elements, 0 to %d\n", line, index, size, size - 1);
    exit(1);
}

int main(int argc, char **argv)
{
    int start;
    int result;

    read_cycles();
    start = cycles;
    result = mini_main();
    read_cycles();
    if (argc > 1) {
        printf("cycles: %d\n", cycles - start);
    }
    return result;
}
