/* TERN.C - the three-way features of Tern C */
#include <stdio.h>

void compare(int a, int b)
{
    branch (a <=> b) {
        neg:  printf("%d is less than %d\n", a, b);
        zero: printf("%d equals %d\n", a, b);
        pos:  printf("%d is greater than %d\n", a, b);
    }
}

int main(void)
{
    trit t = 5;
    int n = 2026;

    compare(3, 5);
    compare(5, 5);
    compare(9, 5);
    printf("trit t = 5 holds %d\n", t);
    printf("%d in trits: %t, in base 27: %z\n", n, n, n);
    printf("sign of -50, 0, 77: %d %d %d\n", -50 ?? -1 : 0 : 1, 0 ?? -1 : 0 : 1, 77 ?? -1 : 0 : 1);
    printf("the biggest int plus one: %d\n", 193710244 + 1);
    return 0;
}
