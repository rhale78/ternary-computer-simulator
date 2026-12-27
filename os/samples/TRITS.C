/* TRITS.C - numbers in balanced ternary.

   TRITS          counts from -13 to 13
   TRITS 100 -7   shows these numbers

   A trit is worth 1, 3, 9, 27 ... depending on its place, and it can be taken away (T), left out (0) or
   added (1). So 1T0 means 9 - 3 = 6. The sign needs no extra place: turn every trit around and the number
   changes its sign. */

#include <stdio.h>
#include <stdlib.h>

/* Writes the sum behind a number: 6 becomes "9 - 3". */
void show_sum(int number)
{
    int place;
    int weight = 4782969;               /* 3 to the power of 14 */
    int first = 1;

    for (place = 14; place >= 0; place--) {
        branch (__trit(number, place)) {
            neg: { printf(first ? "-%d" : " - %d", weight); first = 0; }
            pos: { printf(first ? "%d" : " + %d", weight);  first = 0; }
        }
        weight /= 3;
    }
    if (first) {
        printf("0");
    }
    printf("\n");
}

void show(int number)
{
    printf("%9d  %15t  %6z   ", number, number, number);
    show_sum(number);
}

int main(int argc, char **argv)
{
    int i;

    printf("  decimal          ternary  base27   the sum\n");
    if (argc > 1) {
        for (i = 1; i < argc; i++) {
            show(atoi(argv[i]));
        }
        return 0;
    }
    for (i = -13; i <= 13; i++) {
        show(i);
    }
    return 0;
}
