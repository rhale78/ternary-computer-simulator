/* float.c - the arithmetic behind + - * / on float. The T18 only knows whole numbers, so the compiler turns
   every operator on floats into a call of one of these functions.

   A float is one word:

       +-----------+---------------------------+
       | exponent  |         mantissa          |        value = mantissa / 3^13 * 3^exponent
       |  4 trits  |         14 trits          |
       +-----------+---------------------------+

   The first trit of the mantissa is never 0, so that no trit is wasted and every value is written in one way only.
   The number 0 is the word 0. There is no sign trit: the mantissa has its sign inside, and so has the exponent.

   Rounding is the easy part in balanced ternary: cutting trits off gives the nearest number, because what is cut
   off is always less than a half. A binary computer needs three extra bits and a rule for that.

   A result that is too large becomes the largest number, one that is too small becomes 0, and dividing by zero
   gives the largest number. There is no "infinity" and no "not a number".

   Here floats travel as int, because this file works on their trits.

   The four functions called _soft do their work without the math chip. The compiler calls __fadd, __fsub, __fmul and
   __fdiv in mathchip.asm, which ask the chip and come here when the machine has none. */
#include "internal.h"

#define MOST    2391484                /* the largest mantissa: 14 trits, all + */
#define LEAST   797162                 /* the smallest one */
#define LARGEST 193710244              /* the largest float: all trits + */
#define LOWEST  188927276              /* and with a minus: only the mantissa is turned round */

#define MANTISSA(x) ((x) @ MOST)       /* the mask keeps the low 14 trits */
#define EXPONENT(x) ((x) >> 14)        /* the shift drops them */

int __math_chip;                       /* for mathchip.asm: 1 there is one, -1 there is none, 0 nobody has asked yet */

void __math_found(int how)
{
    __math_chip = how;
}

/* The float nearest to m * 3^(e - 13), for any word m. */
int __fpack(int m, int e)
{
    int size = m < 0 ? -m : m;
    if (size == 0) {
        return 0;
    }
    while (size > MOST) {
        size >>= 1;
        e++;
    }
    while (size < 1094) {
        size <<= 6;
        e -= 6;
    }
    while (size < LEAST) {
        size <<= 1;
        e--;
    }
    if (e > 40) {
        return m < 0 ? LOWEST : LARGEST;
    }
    if (e < -40) {
        return 0;
    }
    return (e << 14) + (m < 0 ? -size : size);
}

int __fadd_soft(int a, int b)
{
    int m = MANTISSA(a);
    int n = MANTISSA(b);
    int e = EXPONENT(a);
    int distance = e - EXPONENT(b);
    if (m == 0) {
        return b;
    }
    if (n == 0) {
        return a;
    }
    if (distance < 0) {                /* the first one shall have the larger exponent */
        int swap = m;
        m = n;
        n = swap;
        swap = a;
        a = b;
        b = swap;
        e -= distance;
        distance = -distance;
    }
    if (distance > 13) {               /* the smaller one is less than half of the last trit */
        return a;
    }
    /* Put the points above each other. Three trits more keep what a subtraction brings to the front. */
    return __fpack((m << 3) + (n << 3 >> distance), e - 3);
}

int __fneg(int a)
{
    return a - 2 * MANTISSA(a);
}

int __fsub_soft(int a, int b)
{
    return __fadd_soft(a, __fneg(b));
}

/* 14 trits times 14 trits are 28: MULH gives the upper ones, MUL the lower 18. The lowest 11 are not needed. */
int __fmul_soft(int a, int b)
{
    int m = MANTISSA(a);
    int n = MANTISSA(b);
    return __fpack((__mulh(m, n) << 7) + (m * n >> 11), EXPONENT(a) + EXPONENT(b) - 2);
}

/* Long division as on paper, four trits at a time. */
int __fdiv_soft(int a, int b)
{
    int m = MANTISSA(a);
    int n = MANTISSA(b);
    int left = m < 0 ? -m : m;
    int by = n < 0 ? -n : n;
    int quotient = 0;
    if (n == 0) {
        return m < 0 ? LOWEST : m ? LARGEST : 0;
    }
    for (int i = 0; i < 4; i++) {
        int digits;
        left <<= 4;
        digits = left / by;
        left -= digits * by;
        quotient = (quotient << 4) + digits;
    }
    if (2 * left > by) {               /* DIV cuts towards zero, but the nearest is wanted */
        quotient++;
    }
    return __fpack((m < 0) == (n < 0) ? quotient : -quotient, EXPONENT(a) - EXPONENT(b) - 3);
}

/* -1, 0 or 1. The exponent stands in front of the mantissa, so positive floats sort like the words they are stored in. */
int __fcmp(int a, int b)
{
    int m = MANTISSA(a);
    int n = MANTISSA(b);
    int sign = m <=> 0;
    if (sign <= 0 || n <= 0) {
        if (sign >= 0 || n >= 0) {
            return sign <=> (n <=> 0);
        }
        return b - 2 * n <=> a - 2 * m;
    }
    return a <=> b;
}

/* (float)n */
int __ffrom(int n)
{
    return __fpack(n, 13);
}

/* (int)a: cuts the fraction off. */
int __fint(int a)
{
    int m = MANTISSA(a);
    int shift = 13 - EXPONENT(a);
    int whole;
    int rest;
    if (shift <= 0) {
        return shift < -4 ? (m < 0 ? -LARGEST : LARGEST) : m << -shift;
    }
    if (shift > 13) {
        return 0;
    }
    whole = m >> shift;                /* the nearest one, */
    rest = m - (whole << shift);
    if (m > 0 && rest < 0) {           /* which may be one too far from zero */
        whole--;
    } else if (m < 0 && rest > 0) {
        whole++;
    }
    return whole;
}
