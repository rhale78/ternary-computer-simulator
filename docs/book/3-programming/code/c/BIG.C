/* BIG.C - 2 to the power 100 and 30 factorial, with numbers of 4 words */
#include <stdio.h>
#include <wide.h>

#define WORDS 4

int main(void)
{
    int power[WORDS];
    int two[WORDS];
    int fact[WORDS];
    int k[WORDS];
    char text[40];
    int i;

    wide_set(power, 1, WORDS);
    wide_set(two, 2, WORDS);
    for (i = 0; i < 100; i++) {
        wide_mul(power, power, two, WORDS);
    }
    printf("2^100 = %s\n", wide_text(text, power, WORDS));

    wide_set(fact, 1, WORDS);
    for (i = 2; i <= 30; i++) {
        wide_set(k, i, WORDS);
        wide_mul(fact, fact, k, WORDS);
    }
    printf("30! = %s\n", wide_text(text, fact, WORDS));
    return 0;
}
