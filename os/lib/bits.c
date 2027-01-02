/* bits.c - binary numbers with one bit in each trit. Four bits at a time go through a table. */
#include <bits.h>

/* 0t0000 to 0t1111. Not static: bitfast.asm uses it */
const char __bits_four[16] = { 0, 1, 3, 4, 9, 10, 12, 13, 27, 28, 30, 31, 36, 37, 39, 40 };

/* 2027-01-01: bits and bits_int are in bitfast.asm. These are the numbers that are negative or have more than 18 bits. */
int __bits_far(int number)
{
    number %= 262144;
    return bits(number < 0 ? number + 262144 : number);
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

/* 1 where exactly one has a 1: modulo 3, 1 and 1 is -1, and the larger one of that and 0 is 0. */
int bits_xor(int a, int b)
{
    return (a ^ b) | 0;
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
    return bits_int((bits(a) ^ bits(b)) | 0);
}
