/* bits.h - binary numbers on a ternary computer.

   A coded binary number has one bit in each trit, 0 or 1, so a word holds 18 bits and bits(5) is 0t101. For such
   numbers the ordinary instructions are the binary ones:

       a & b    and: the smaller of two trits             a << n   shift left, like * 2 n times (mind the 18 bits)
       a | b    or: the larger one                        a >> n   shift right; the bits that fall off never round up

   ^ is not: it adds modulo 3. Use bits_xor. A negative number is taken as on a binary computer, two's complement. */
#ifndef BITS_H
#define BITS_H

#define BITS(n) (193710244 >> (18 - (n)) / 2 >> (19 - (n)) / 2)   /* n ones, 1 to 18: a mask, for example a & BITS(8) */

int bits(int number);                  /* -131072 to 262143, otherwise the lowest 18 bits */
int bits_int(int coded);               /* 0 to 262143 */
int bits_signed(int coded, int count); /* the highest of count bits is the sign */
int bits_xor(int a, int b);
int bits_not(int a, int count);        /* turns the lowest count bits round; the others have to be 0 */

/* The same for ordinary numbers. They convert, which takes longer than the logic itself. */
int int_and(int a, int b);
int int_or(int a, int b);
int int_xor(int a, int b);

#endif
