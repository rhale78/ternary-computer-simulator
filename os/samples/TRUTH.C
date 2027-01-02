/* TRUTH.C - prints the truth table of a circuit that you have built.

   Open "Lab" on the page. Put parts "From pin" and "To pin" on the board:

       A0, A1, ...   your program gives these trits to the circuit
       B0, B1, ...   the circuit answers here

   and wire up what you like between them. Then, with the lab still open:

       TRUTH           two inputs, one output
       TRUTH 3 2       three inputs A0 to A2, two outputs B0 and B1

   The lab in the browser looks at the pins about 30 times in a second, so the
   program gives it a tenth of a second for each row. */

#include <stdio.h>
#include <stdlib.h>
#include <conio.h>
#include <dos.h>
#include <pins.h>

#define WAIT 100                        /* milliseconds */
#define MOST 4                          /* 3 to the power of 4 is 81 rows */

static const char signs[] = "-0+";

/* The trits of a number, the highest first, as wide as the headings */
static void print_trits(int number, int count)
{
    for (int i = count - 1; i >= 0; i--) {
        /* Shift out what is below, then take the lowest trit. */
        int sign = (number >> i) - (number >> i + 1) * 3;
        printf("  %c ", signs[sign + 1]);
    }
}

int main(int argc, char **argv)
{
    int inputs = argc > 1 ? atoi(argv[1]) : 2;
    int outputs = argc > 2 ? atoi(argv[2]) : 1;
    int bank_a = 0;                     /* a trit for each pin we write */
    int half;

    if (inputs < 1 || inputs > MOST || outputs < 1 || outputs > 9) {
        printf("TRUTH [inputs 1 to %d] [outputs 1 to 9]\n", MOST);
        return 1;
    }
    for (int i = 0; i < inputs; i++) {
        bank_a += PIN_TRIT(PIN_A(i));
    }
    if (pins_mode(bank_a) < 0) {
        puts("Another program uses these pins.");
        return 1;
    }

    for (int i = inputs - 1; i >= 0; i--) {
        printf(" A%d ", i);
    }
    printf("|");
    for (int i = outputs - 1; i >= 0; i--) {
        printf(" B%d ", i);
    }
    printf("\n");

    /* All rows in one count: from ---, which is the lowest number, to +++.
       And bank_a, a + for each input, is just the highest number. */
    half = bank_a;
    for (int row = -half; row <= half && !kbhit(); row++) {
        int answer;
        pins_write(bank_a, row);
        dos_sleep(WAIT);
        answer = pins_read() >> 9;      /* bank B: the upper nine trits */
        print_trits(row, inputs);
        printf("|");
        print_trits(answer, outputs);
        printf("\n");
    }
    return 0;
}
