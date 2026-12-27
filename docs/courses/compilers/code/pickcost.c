/* pickcost.c - how many cycles do 100 calls of pick_if and pick_branch take, for each of the three answers? */
#include <stdio.h>

int pick_if(int a, int b);
int pick_branch(int a, int b);

int cycles;                         /* the last value of the cycle counter */
volatile int sink;

void read_cycles(void)
{
    asm("MFS A, CYC\n ST [cycles], A");
}

int measure_if(int a, int b)
{
    int start;
    int i;

    read_cycles();
    start = cycles;
    for (i = 0; i < 100; i++) {
        sink = pick_if(a, b);
    }
    read_cycles();
    return cycles - start;
}

int measure_branch(int a, int b)
{
    int start;
    int i;

    read_cycles();
    start = cycles;
    for (i = 0; i < 100; i++) {
        sink = pick_branch(a, b);
    }
    read_cycles();
    return cycles - start;
}

int main(void)
{
    printf("             less  equal  greater\n");
    printf("pick_if      %5d  %5d  %5d\n", measure_if(1, 2), measure_if(2, 2), measure_if(3, 2));
    printf("pick_branch  %5d  %5d  %5d\n", measure_branch(1, 2), measure_branch(2, 2), measure_branch(3, 2));
    return 0;
}
