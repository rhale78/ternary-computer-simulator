/* IPSUM - the check sum of an IP header (RFC 1071): the words are added, the carries are added back, the result is turned round.
   IPSUM word word ...    the words in hexadecimal, 16 bits each, with 0000 where the sum itself stands.
   A header whose sum is right gives 0000 when it is checked with its sum in it. */
#include <stdio.h>
#include <stdlib.h>

int main(int argc, char **argv)
{
    long sum = 0;
    int i;

    for (i = 1; i < argc; i++) {
        sum += strtol(argv[i], NULL, 16);
    }
    printf("sum of the words: %lx\n", sum);
    while (sum > 65535) {
        sum = sum % 65536 + sum / 65536;      /* no & and >> here: they work on trits, not on bits */
    }
    printf("after adding the carries: %lx\n", sum);
    printf("turned round: %04lx\n", 65535 - sum);
    return 0;
}
