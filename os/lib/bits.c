/* bits.c - binary numbers with one bit in each trit. Four bits at a time go through a table. */
#include <bits.h>

/* 0t0000 to 0t1111 */
static const char coded[16] = { 0, 1, 3, 4, 9, 10, 12, 13, 27, 28, 30, 31, 36, 37, 39, 40 };

int bits(int number)
{
    int result = 0;
    number %= 262144;
    if (number < 0) {
        number += 262144;
    }
    for (int place = 1; number; place *= 81) {
        result += coded[number % 16] * place;
        number /= 16;
    }
    return result;
}

int bits_int(int b)
{
    int number = 0;
    for (int place = 1; b; place *= 2) {
        int rest = b >> 1;
        number += (b - rest * 3) * place;
        b = rest;
    }
    return number;
}

int bits_signed(int b, int count)
{
    int number = bits_int(b);
    int range = 1;
    while (count--) {
        range *= 2;
    }
    return 2 * number >= range ? number - range : number;
}

/* 1 where exactly one has a 1. The smaller trit is never above the larger one, so nothing is borrowed. */
int bits_xor(int a, int b)
{
    return (a | b) - (a & b);
}

int bits_not(int a, int count)
{
    return BITS(count) - a;
}

int int_and(int a, int b)
{
    return bits_int(bits(a) & bits(b));
}

int int_or(int a, int b)
{
    return bits_int(bits(a) | bits(b));
}

int int_xor(int a, int b)
{
    return bits_int(bits_xor(bits(a), bits(b)));
}
