/* arithmetic.c - what does an operator cost? On this machine powers of three are cheap, as powers of two are elsewhere.   tern cc arithmetic.c */
#include "measure.h"

#define TIMES 200

static int result;
static volatile int ten = 10;          /* volatile: the compiler must not know it */
static volatile int nine = 9;

#define LOOP(expression) do { int sum = 0, d = ten, e = nine; for (int i = 1; i <= TIMES; i++) { sum += expression; } result = sum + d + e; } while (0)

int main(void)
{
    printf("%d rounds of a loop                     cycles   each round\n", TIMES);
    MEASURE(LOOP(i));
    report("nothing but the loop", TIMES);
    MEASURE(LOOP(i * 9));
    report("i * 9, a shift", TIMES);
    MEASURE(LOOP(i * 10));
    report("i * 10, nine times and once", TIMES);
    MEASURE(LOOP(i * d));
    report("i * d, the multiplier", TIMES);
    MEASURE(LOOP(i / 9));
    report("i / 9, known to the compiler", TIMES);
    MEASURE(LOOP(i / e));
    report("i / e, the divider", TIMES);
    MEASURE(LOOP(i / 10 + i % 10));
    report("i / 10 and i % 10, one division", TIMES);
    MEASURE(LOOP(i / d + i % d));
    report("i / d and i % d", TIMES);
    return result == 1;
}
