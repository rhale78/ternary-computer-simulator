/* FLOATS.C - what is inside a float, and how fast the math chip is.

   A float is one word of 18 trits. The upper 4 are the exponent e, the lower 14 the mantissa m, a number
   between a half and one and a half with its sign in its own trits:

       value = m * 3^e

   FLOATS            shows a few numbers
   FLOATS 0.2 -1e6   shows those
   FLOATS /T         the same sums with the math chip U25 and without it, and their times

   Look at 0.5: it has no end in base 3 (0.1111...), as 0.1 has none in base 2. A third is exact here. */

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>

#define MANTISSA 14

/* A float and an int are both one word, so the trits can be looked at through a pointer. */
int trits_of(float x)
{
    return *(int *)&x;
}

void show_trits(int number, int count)
{
    while (count--) {
        trit t = __trit(number, count);
        putchar(t ?? 'T' : '0' : '1');
    }
}

void show(const char *name, float x)
{
    int word = trits_of(x);
    int exponent = word >> MANTISSA;            /* the lower trits round away, they are no more than a half */
    float mantissa = x / pow(3, exponent);
    printf("%-10s ", name);
    show_trits(exponent, 4);
    putchar(' ');
    show_trits(word, MANTISSA);
    printf(" %10.6f * 3^%-3d = %.8g\n", mantissa, exponent, x);
}

/* The same sum in two ways. Ten times a tenth is only 1 when the rounding is lucky. */
void add_tenths(void)
{
    float sum = 0;
    int i;
    for (i = 0; i < 10; i++) {
        sum += 0.1;
    }
    printf("\n0.1 added ten times: %.8g, which is %s\n", sum, sum == 1 ? "exactly 1" : "not 1");
    sum = 0;
    for (i = 0; i < 3; i++) {
        sum += 1.0 / 3;
    }
    printf("1/3 added three times: %.8g, which is %s\n", sum, sum == 1 ? "exactly 1" : "not 1");
}

#define TIMES 200

int cycles;                             /* the cycle counter of the processor */

void read_cycles(void)
{
    asm("MFS A, CYC\n ST [cycles], A");
}

/* Clock cycles for one operation: the best of three rounds, for the timer interrupts now and then.
   Operation 0 does nothing but the loop. */
int time_of(int operation)
{
    float a = 10.0 / 3;
    float b = 0.7;
    float c = 0;
    int best = 0;
    int round;
    int i;
    for (round = 0; round < 3; round++) {
        int start;
        read_cycles();
        start = cycles;
        switch (operation) {
        case 0: for (i = 0; i < TIMES; i++) { c = a; } break;
        case 1: for (i = 0; i < TIMES; i++) { c = a + b; } break;
        case 2: for (i = 0; i < TIMES; i++) { c = a - b; } break;
        case 3: for (i = 0; i < TIMES; i++) { c = a * b; } break;
        case 4: for (i = 0; i < TIMES; i++) { c = a / b; } break;
        }
        read_cycles();
        if (round == 0 || cycles - start < best) {
            best = cycles - start;
        }
    }
    return best / TIMES;
}

/* 1 + 1/4 + 1/9 + 1/16 + ... comes close to pi * pi / 6. Three operations for each step. */
float add_squares(int count)
{
    float sum = 0;
    float n;
    for (n = count; n > 0; n = n - 1) {
        sum += 1 / (n * n);
    }
    return sum;
}

void compare(void)
{
    static const char *names[] = { "", "a + b", "a - b", "a * b", "a / b" };
    int chip[5];
    int time[2];
    float sum[2];
    int i;
    int there = math_chip(1);           /* 1: the chip is in its socket, and the operators use it */
    for (i = 0; i < 5; i++) {
        chip[i] = time_of(i);
    }
    math_chip(0);                       /* from here on the library calculates by itself */
    printf("Clock cycles       chip  software\n");
    for (i = 1; i < 5; i++) {
        int soft = time_of(i) - chip[0];
        if (there) {
            printf("  %-14s %6d %9d\n", names[i], chip[i] - chip[0], soft);
        } else {
            printf("  %-14s      - %9d\n", names[i], soft);
        }
    }
    for (i = 0; i < 2; i++) {
        int start;
        math_chip(i);
        read_cycles();
        start = cycles;
        sum[i] = add_squares(1000);
        read_cycles();
        time[i] = cycles - start;
    }
    printf("\n1/1000^2 + 1/999^2 + ... + 1/4 + 1\n");
    printf("  software  %.8g  %7d cycles\n", sum[0], time[0]);
    if (there) {
        printf("  chip      %.8g  %7d cycles, %.2g times as fast\n", sum[1], time[1], (float)time[0] / time[1]);
        printf("The results are %s.\n", trits_of(sum[0]) == trits_of(sum[1]) ? "the same in every trit" : "DIFFERENT");
    } else {
        printf("The socket of the math chip is empty. Switch it on under Hardware.\n");
    }
}

int main(int argc, char **argv)
{
    int i;
    if (argc == 2 && stricmp(argv[1], "/t") == 0) {
        compare();
        return 0;
    }
    printf("number     exp. mantissa\n");
    if (argc > 1) {
        for (i = 1; i < argc; i++) {
            show(argv[i], atof(argv[i]));
        }
        return 0;
    }
    show("1", 1);
    show("-1", -1);
    show("3", 3);
    show("1/3", 1.0 / 3);
    show("0.5", 0.5);
    show("0.1", 0.1);
    show("pi", PI);
    show("sqrt(2)", sqrt(2));
    show("1000000", 1e6);
    add_tenths();
    return 0;
}
