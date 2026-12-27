/* sum.c - a cyclic redundancy check with trits.
   The data is a long polynomial with a coefficient of T, 0 or 1 for each trit. The sum is the rest of its division by
   x^18 - R(x), and ^, the sum without carry, is the addition of such polynomials. R was chosen so that x runs through all
   387,420,488 rests before it comes back to 1. So one wrong trit, two wrong ones, or any damage that lies within 18 trits
   always changes the sum. */
#include "pack.h"

#define REST 0t110TT0T10100T01T11

static int table[27];                      /* what the three trits that are shifted out come back as; index + 13 */

static void fill_table(void)
{
    for (int i = -13; i <= 13; i++) {
        int sum = i << 13 << 2;
        for (int k = 0; k < 3; k++) {
            int out = sum >> 13 >> 4;
            sum <<= 1;
            sum = sum ^ (out ?? -REST : 0 : REST);
        }
        table[i + 13] = sum;
    }
}

int sum_add(int sum, const char *data, int length)
{
    const int *t = table + 13;
    const char *end = data + length;
    if (table[0] == 0) {
        fill_table();
    }
    while (data < end) {
        sum = sum ^ *data++ << 9;
        sum = sum << 3 ^ t[sum >> 13 >> 2];
        sum = sum << 3 ^ t[sum >> 13 >> 2];
        sum = sum << 3 ^ t[sum >> 13 >> 2];
    }
    return sum;
}
