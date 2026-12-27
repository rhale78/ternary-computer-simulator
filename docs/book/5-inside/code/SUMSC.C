/* SUMSC.C - the function scale_sum of the compiler chapter, timed with the cycle counter. */
#include <stdio.h>

asm(".equ __trusted, 1");

#define N 243

int cycles;
int data[N];

void read_cycles(void) { asm("MFS A, CYC\n ST [cycles], A"); }

int scale_sum(int *v, int n, int k)
{
    int total = 0;
    for (int i = 0; i < n; i++) {
        total += v[i] * 9 + k * 4;
    }
    return total;
}

int main(void)
{
    int i;
    int start;
    int result;

    for (i = 0; i < N; i++) {
        data[i] = i;
    }
    read_cycles();
    start = cycles;
    result = scale_sum(data, N, 5);
    read_cycles();
    printf("scale_sum(data, %d, 5) = %d in %d cycles\n", N, result, cycles - start);
    return 0;
}
