/* ADDER.C - adds two numbers the way the processor does, one trit at a time, with gates.

   ADDER 25 38

   A full adder takes one trit of each number and the carry from the right. In balanced ternary the carry
   itself is a trit: -1, 0 or 1. Five gates are enough:

       half  = SUM(a, b)            the sum without carry
       c1    = CONS(a, b)           carry when both agree
       sum   = SUM(half, carry)
       c2    = CONS(half, carry)
       out   = ANY(c1, c2)          at most one of them is not 0

   Open U1 on the board, then core, execute, alu and adder to see the same five gates in the machine. */

#include <stdio.h>
#include <stdlib.h>

#define PLACES 9

/* The gates, written for single trits. The operator ^ is SUM for 18 trits at once. */
trit gate_sum(trit a, trit b)  { return a ^ b; }
trit gate_cons(trit a, trit b) { return a == b ? a : 0; }
trit gate_any(trit a, trit b)  { return a ? a : b; }

char digit(int value)
{
    return value ?? 'T' : '0' : '1';
}

int main(int argc, char **argv)
{
    int a = argc > 2 ? atoi(argv[1]) : 25;
    int b = argc > 2 ? atoi(argv[2]) : 38;
    int result = 0;
    int weight = 1;
    trit carry = 0;
    int place;

    printf("%6d = %9t\n%6d = %9t\n\n", a, a, b, b);
    printf("place    a  b  carry in    half  c1    sum  carry out\n");
    for (place = 0; place < PLACES; place++) {
        trit ta = __trit(a, place);
        trit tb = __trit(b, place);
        trit half = gate_sum(ta, tb);
        trit c1 = gate_cons(ta, tb);
        trit sum = gate_sum(half, carry);
        trit c2 = gate_cons(half, carry);
        trit out = gate_any(c1, c2);

        printf("%5d    %c  %c  %5c       %c     %c     %c    %c\n", weight,
               digit(ta), digit(tb), digit(carry), digit(half), digit(c1), digit(sum), digit(out));
        result += sum * weight;
        weight *= 3;
        carry = out;
    }
    printf("\nThe gates say %d, the processor says %d.\n", result, a + b);
    if (carry) {
        printf("The carry out is %c: the sum does not fit %d trits.\n", digit(carry), PLACES);
    }
    return 0;
}
