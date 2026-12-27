/* tcd.c - ternary-coded decimal: three trits per decimal digit. tcd_add is in tcdsum.asm. */
#include <tcd.h>

int tcd(int number)
{
    int coded = 0;
    for (int place = 1; number; place *= 27) {
        coded += number % 10 * place;
        number /= 10;
    }
    return coded;
}

int tcd_int(int coded)
{
    int number = 0;
    for (int place = 1; coded; place *= 10) {
        int rest = coded >> 3;         /* >> goes to the nearest, so what is left over is the digit with its sign */
        number += (coded - (rest << 3)) * place;
        coded = rest;
    }
    return number;
}
