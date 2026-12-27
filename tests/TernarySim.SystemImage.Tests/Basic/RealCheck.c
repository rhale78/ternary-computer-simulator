/* RealCheck.c - runs the arithmetic of BASIC on numbers made by chance and leaves the results in memory, where
   RealTests.cs picks them up and compares them with doubles. Each case is five reals: a, b, the result, and for
   the last block a text instead. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <dos.h>
#include "../../../os/bin/basic/real.h"

#define TEXT_ROOM 28

static int seed = 1;
static int cycles;

void fail(const char *message)
{
    printf("FAILED: %s\n", message);
    exit(1);
}

static int chance(void)
{
    seed = seed * 48271564 + 11;
    return seed;
}

/* A number from -limit to limit */
static int below(int limit)
{
    return __mulh(chance(), 2 * limit + 1);
}

/* Any mantissa, the exponent at most `limit` away from `middle` */
static void any(struct real *r, int middle, int limit)
{
    int high = chance();
    int low = below(797161);
    if (below(9) == 0) {                /* short numbers and long runs of equal trits are where mistakes hide */
        high = __mulh(high, 243) * 531441;
        low = 0;
    } else if (below(9) == 0) {
        high = high > 0 ? 64570082 : 193710244;
        low = below(1) * 797161;
    }
    if (high == 0) {
        high = 1;
    }
    real_pack(r, high, low, 0);
    r->exp = middle + below(limit);
}

static void work(int kind, struct real *a, struct real *b, struct real *result)
{
    int start;
    any(b, 0, 300);
    switch (kind) {
    case 0:
    case 1:
        any(a, 0, 200);
        any(b, a->exp, below(1) ? 32 : 2);
        if (below(4) == 0) {            /* nearly equal: most trits cancel out */
            *b = *a;
            b->low = below(9841);
        }
        break;
    case 2: case 3: any(a, 0, 300); break;
    case 4: any(a, 0, 300); real_abs(a); break;                                 /* SQR */
    case 5: case 6: case 7: any(a, -2, 8); break;                               /* SIN COS TAN */
    case 8: any(a, 0, 18); break;                                               /* ATN */
    case 9: any(a, -3, 8); break;                                               /* EXP */
    case 10: any(a, 0, below(1) ? 300 : 1); real_abs(a); break;                 /* LOG */
    case 11: any(a, 0, 4); real_abs(a); any(b, 0, 2); break;                    /* ^ */
    case 12: any(a, 0, 4); real_from(b, below(12)); break;                      /* ^ with a whole number */
    default: any(a, 0, 40); break;
    }
    *result = *a;
    start = __syscall(SYS_MILLIS, 0, 0, 0, 0);
    switch (kind) {
    case 0: real_add(result, b); break;
    case 1: real_sub(result, b); break;
    case 2: real_mul(result, b); break;
    case 3: real_div(result, b); break;
    case 4: real_sqrt(result); break;
    case 5: real_sin(result); break;
    case 6: real_cos(result); break;
    case 7: real_tan(result); break;
    case 8: real_atan(result); break;
    case 9: real_exp(result); break;
    case 10: real_log(result); break;
    case 11:
    case 12: real_power(result, b); break;
    }
    cycles += __syscall(SYS_MILLIS, 0, 0, 0, 0) - start;
}

int main(int argc, char **argv)
{
    int kind = atoi(argv[1]);
    int count = atoi(argv[2]);
    int each = 3 * sizeof(struct real) + (kind == 13 ? TEXT_ROOM : 0);
    char *cases = malloc(count * each);
    char *p = cases;
    if (cases == NULL) {
        fail("memory");
    }
    seed = 1000 * kind + 1;
    memset(cases, 0, count * each);
    for (int i = 0; i < count; i++) {
        struct real *numbers = (struct real *)p;
        work(kind, &numbers[0], &numbers[1], &numbers[2]);
        if (kind == 13) {
            real_format(&numbers[0], (char *)&numbers[3]);
            real_parse(&numbers[2], (char *)&numbers[3]);
        }
        p += each;
    }
    printf("ready %d after %d ms.\n", (int)cases, cycles);
    getchar();
    return 0;
}
