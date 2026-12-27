/* OPS.C - the operators that work on trits */
#include <stdio.h>

int main(void)
{
    int a = 100;
    int b = -40;

    printf("a      = %4d  %t\n", a, a);
    printf("b      = %4d  %t\n", b, b);
    printf("a & b  = %4d  %t   smaller trit of each pair\n", a & b, a & b);
    printf("a | b  = %4d  %t   larger trit of each pair\n", a | b, a | b);
    printf("a ^ b  = %4d  %t   sum of each pair, no carry\n", a ^ b, a ^ b);
    printf("~a     = %4d  %t   every trit turned around\n", ~a, ~a);
    printf("a << 2 = %4d  %t   shifted two trits up\n", a << 2, a << 2);
    printf("a >> 2 = %4d  %t   shifted two trits down\n", a >> 2, a >> 2);
    printf("-a == ~a: %d\n", -a == ~a);
    return 0;
}
